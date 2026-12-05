// DualArrow - el "motor": lee cada mouse y teclado por separado (Raw Input),
// mueve las flechitas de cada usuario y decide a quien le toca el clic.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DualArrow
{
    internal sealed class User
    {
        public int Number;
        public Color Color;
        public double X;
        public double Y;
        public readonly List<IntPtr> Mice = new List<IntPtr>();
        public readonly List<IntPtr> Keyboards = new List<IntPtr>();
        // Ruta de cada aparato: después de hibernar, Windows les cambia el "número" (handle)
        // pero la ruta sigue igual, así reconocemos que es el mismo mouse o teclado.
        public readonly List<string> MousePaths = new List<string>();
        public readonly List<string> KeyboardPaths = new List<string>();
        public int ButtonsHeld;                 // botones que este usuario tiene apretados en Windows
        public readonly HashSet<int> KeysHeld = new HashSet<int>();
        public IntPtr TargetWindow;             // ultima ventana donde hizo clic (para el teclado)
        public int LastMouseTick;               // ultimo movimiento/boton de su mouse
        public int LastKeyTick;                 // ultima tecla de su teclado
        public CursorWindow Cursor;
        public bool Dirty = true;
        public int LastDrawTick;
        public double Speed = 1.0;              // velocidad propia de este cursor
        public double Size = 1.0;               // tamaño propio de este cursor
        // Modo Simultáneo: clics enviados directo a una ventana (sin usar el cursor real)
        public IntPtr PostTarget;
        public int PostedButtons;
        public readonly int[] LastDownTick = new int[3];
        public readonly int[] LastDownX = new int[3];
        public readonly int[] LastDownY = new int[3];
    }

    internal sealed class PlayerInfo
    {
        public User Ref;
        public int Number;
        public Color Color;
        public double Speed;
        public double Size;
        public string Devices;
    }

    internal sealed class Snapshot
    {
        public bool Enabled;
        public bool KeyboardMode;
        public int ExternalMice;      // mouse USB / inalámbricos / Bluetooth
        public int IntegratedPointers; // touchpad de la notebook
        public int Keyboards;
        public bool Simultaneous;
        public bool AutoPauseGames;
        public bool AutoPaused;
        public bool UseGeneralSpeed;
        public double GeneralSpeed;
        public List<string> DeviceReport = new List<string>();
        public List<string> Lines = new List<string>();
        public readonly List<PlayerInfo> Players = new List<PlayerInfo>();
    }

    internal sealed class Engine
    {
        public const int MaxUsers = 4;

        private static readonly Color[] UserColors =
        {
            Color.FromArgb(0, 229, 255),    // cian neón
            Color.FromArgb(255, 45, 149),   // rosa neón
            Color.FromArgb(118, 255, 3),    // verde lima
            Color.FromArgb(255, 214, 0)     // amarillo
        };

        // Botones: izquierdo, derecho, medio, lateral 1, lateral 2
        private static readonly int[] RawDown = { 0x0001, 0x0004, 0x0010, 0x0040, 0x0100 };
        private static readonly int[] RawUp = { 0x0002, 0x0008, 0x0020, 0x0080, 0x0200 };
        private static readonly uint[] SendDown =
        {
            Native.MOUSEEVENTF_LEFTDOWN, Native.MOUSEEVENTF_RIGHTDOWN, Native.MOUSEEVENTF_MIDDLEDOWN,
            Native.MOUSEEVENTF_XDOWN, Native.MOUSEEVENTF_XDOWN
        };
        private static readonly uint[] SendUp =
        {
            Native.MOUSEEVENTF_LEFTUP, Native.MOUSEEVENTF_RIGHTUP, Native.MOUSEEVENTF_MIDDLEUP,
            Native.MOUSEEVENTF_XUP, Native.MOUSEEVENTF_XUP
        };
        private static readonly uint[] XData = { 0, 0, 0, 1, 2 };
        private const int RawWheel = 0x0400;
        private const int RawHWheel = 0x0800;

        private static readonly IntPtr Signature = new IntPtr(0x44415257); // marca de nuestros eventos

        private readonly List<User> users = new List<User>();
        private readonly Dictionary<IntPtr, User> mouseMap = new Dictionary<IntPtr, User>();
        private readonly Dictionary<IntPtr, User> keyboardMap = new Dictionary<IntPtr, User>();
        private readonly Dictionary<IntPtr, string> deviceNames = new Dictionary<IntPtr, string>();
        private readonly uint headerSize = (uint)(8 + 2 * IntPtr.Size);
        private readonly uint myPid = (uint)Process.GetCurrentProcess().Id;
        private readonly float scale;

        private User active;          // el que maneja el cursor real de Windows (y hace clic)
        private User keyboardOwner;   // el que esta escribiendo ahora
        private User lastMoved;
        private bool enabled;
        private bool keyboardMode;
        private IntPtr buffer = IntPtr.Zero;
        private int bufferSize;
        private int rawMouseEvents;
        private int rawKeyEvents;
        private int lastWatchdog;
        private int lastTopmost;
        private int lastFullscreenCheck;
        private bool autoPaused;          // pausado solo por un juego en pantalla completa
        private int hookRepairs;          // reparaciones del control del mouse en el último minuto
        private int hookRepairWindow;
        private int lastCursorRestoreTry;
        private readonly int[] stuckChecks = new int[3];
        private int lastCursorCheck;
        private int letRealMouseUntil;    // hasta cuándo dejamos pasar el mouse real (para "despertar" la flecha) // controles seguidos con un botón "trabado"
        // Después de hibernar / suspender / cambiar la pantalla, Windows a veces deja de dibujar
        // las flechas de color (quedan "puestas" pero invisibles). Las rehacemos de cero varias
        // veces durante los primeros segundos, porque la pantalla tarda en acomodarse.
        private static readonly int[] RedrawDelays = { 0, 1500, 4000, 10000, 25000 };
        private int redrawStart;
        private int redrawStep = RedrawDelays.Length; // = nada pendiente

        public volatile int LastTickTime = Environment.TickCount; // "latido": el panel lo vigila
        public bool AutoPauseGames;       // Pausa automática en juegos (pantalla completa)
        public bool UseGeneralSpeed;      // una sola velocidad para todos los cursores
        public double GeneralSpeed = 1.0;
        private int externalMice;
        private int integratedPointers;
        private int keyboardCount;
        private bool devicesDirty;
        private int devicesDirtyTick;

        public bool Acceleration = true;
        public bool SimultaneousMode;   // Modo Simultáneo (experimental)
        public bool OwnColors = true;   // cada uno siempre con su color (oculta la flecha blanca de Windows)

        public event EventHandler Changed;
        public event Action<string> Warning;

        public Engine(float scale)
        {
            this.scale = scale;
        }

        public bool Enabled { get { return enabled; } }
        public bool KeyboardMode { get { return keyboardMode; } }
        public List<User> Users { get { return users; } }

        // ------------------------------------------------------------------
        // Encender / apagar
        // ------------------------------------------------------------------

        public void Enable()
        {
            if (enabled) return;
            enabled = true;
            if (active != null)
            {
                Native.POINT p;
                Native.GetCursorPos(out p);
                active.X = p.X;
                active.Y = p.Y;
                active.Dirty = true;
            }
            Interlocked.Exchange(ref Hooks.PhysicalMouseEvents, 0);
            Interlocked.Exchange(ref Hooks.PhysicalKeyEvents, 0);
            rawMouseEvents = 0;
            rawKeyEvents = 0;
            lastWatchdog = Environment.TickCount;
            Hooks.BlockMouse = true;
            Hooks.BlockKeyboard = keyboardMode;
            RaiseChanged();
        }

        public void Disable()
        {
            if (!enabled) return;
            Hooks.BlockMouse = false;
            Hooks.BlockKeyboard = false;
            ReleaseEverything();
            enabled = false;
            SystemCursor.Restore();
            RaiseChanged();
        }

        public void SetKeyboardMode(bool on)
        {
            if (keyboardMode == on) return;
            if (!on)
            {
                foreach (User u in users) ReleaseKeys(u);
                keyboardOwner = null;
            }
            keyboardMode = on;
            Interlocked.Exchange(ref Hooks.PhysicalKeyEvents, 0);
            rawKeyEvents = 0;
            Hooks.BlockKeyboard = enabled && on;
            RaiseChanged();
        }

        public void ResetAssignments()
        {
            ReleaseEverything();
            foreach (User u in users)
            {
                u.Cursor.Close();
                u.Cursor.Dispose();
            }
            users.Clear();
            mouseMap.Clear();
            keyboardMap.Clear();
            active = null;
            keyboardOwner = null;
            lastMoved = null;
            RaiseChanged();
        }

        public void Shutdown()
        {
            Disable();
            foreach (User u in users)
            {
                u.Cursor.Close();
                u.Cursor.Dispose();
            }
            users.Clear();
            SystemCursor.Restore();
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
            }
        }

        // ------------------------------------------------------------------
        // Lectura de Raw Input (llamado desde la ventana principal con WM_INPUT)
        // ------------------------------------------------------------------

        public void ProcessRawInput(IntPtr hRawInput)
        {
            uint size = 0;
            Native.GetRawInputData(hRawInput, Native.RID_INPUT, IntPtr.Zero, ref size, headerSize);
            if (size == 0) return;
            if ((int)size > bufferSize)
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal((int)size);
                bufferSize = (int)size;
            }
            uint read = Native.GetRawInputData(hRawInput, Native.RID_INPUT, buffer, ref size, headerSize);
            if (read == 0 || read == uint.MaxValue) return;

            int type = Marshal.ReadInt32(buffer, 0);
            IntPtr device = Marshal.ReadIntPtr(buffer, 8);
            if (device == IntPtr.Zero) return; // evento simulado (nuestro o de otro programa)
            int o = (int)headerSize;

            if (type == Native.RIM_TYPEMOUSE)
            {
                int usFlags = (ushort)Marshal.ReadInt16(buffer, o);
                int buttonFlags = (ushort)Marshal.ReadInt16(buffer, o + 4);
                short buttonData = Marshal.ReadInt16(buffer, o + 6);
                int lastX = Marshal.ReadInt32(buffer, o + 12);
                int lastY = Marshal.ReadInt32(buffer, o + 16);
                rawMouseEvents++;
                OnMouse(device, usFlags, buttonFlags, buttonData, lastX, lastY);
            }
            else if (type == Native.RIM_TYPEKEYBOARD)
            {
                int make = (ushort)Marshal.ReadInt16(buffer, o);
                int keyFlags = (ushort)Marshal.ReadInt16(buffer, o + 2);
                int vkey = (ushort)Marshal.ReadInt16(buffer, o + 6);
                if (!Hooks.IsPassThroughKey(vkey)) rawKeyEvents++;
                OnKey(device, make, keyFlags, vkey);
            }
        }

        // ------------------------------------------------------------------
        // Mouse
        // ------------------------------------------------------------------

        private void OnMouse(IntPtr device, int usFlags, int buttonFlags, short buttonData, int lastX, int lastY)
        {
            if (!enabled) return;
            User u = UserForMouse(device);
            u.LastMouseTick = Environment.TickCount;
            bool moved = false;

            if ((usFlags & 0x01) != 0)
            {
                // Dispositivo absoluto (tableta, escritorio remoto): coordenadas de 0 a 65535
                Rectangle area = (usFlags & 0x02) != 0 ? SystemInformation.VirtualScreen : Screen.PrimaryScreen.Bounds;
                u.X = area.Left + lastX / 65535.0 * (area.Width - 1);
                u.Y = area.Top + lastY / 65535.0 * (area.Height - 1);
                moved = true;
            }
            else if (lastX != 0 || lastY != 0)
            {
                double speed = UseGeneralSpeed ? GeneralSpeed : u.Speed;
                double dx = lastX * speed;
                double dy = lastY * speed;
                if (Acceleration)
                {
                    double magnitude = Math.Sqrt((double)lastX * lastX + (double)lastY * lastY);
                    double factor = 1.0 + Math.Min(magnitude, 16.0) / 8.0;
                    dx *= factor;
                    dy *= factor;
                }
                u.X += dx;
                u.Y += dy;
                moved = true;
            }

            if (moved)
            {
                Clamp(u);
                lastMoved = u;
                u.Dirty = true;
                if (active == null) active = u;
                if (u == active) MoveSystemCursor(u);
                if (u.PostedButtons != 0) Post(u, Native.WM_MOUSEMOVE, ScreenPoint(u));
                // Dibujamos la flecha enseguida (como mucho cada 4 ms) para que no se sienta "atrasada".
                int now = Environment.TickCount;
                if (u.Cursor.Visible && now - u.LastDrawTick >= 4)
                {
                    u.Cursor.MoveTo((int)u.X, (int)u.Y);
                    u.LastDrawTick = now;
                    u.Dirty = false;
                }
            }

            if (buttonFlags != 0) HandleButtons(u, buttonFlags, buttonData);
        }

        private void HandleButtons(User u, int flags, short data)
        {
            for (int i = 0; i < 5; i++)
            {
                int bit = 1 << i;
                if ((flags & RawDown[i]) != 0)
                {
                    if (UsePosted(u))
                    {
                        if (i < 3) PostButton(u, i, true);   // Modo Simultáneo
                    }
                    else if (TakeControl(u))
                    {
                        MoveSystemCursor(u);
                        SendMouse(SendDown[i], XData[i]);
                        u.ButtonsHeld |= bit;
                        if (i < 3) RememberTarget(u);
                    }
                    // si no puede tomar el control (otro esta arrastrando), el clic se ignora
                }
                if ((flags & RawUp[i]) != 0)
                {
                    if ((u.PostedButtons & bit) != 0)
                    {
                        PostButton(u, i, false);
                    }
                    else if ((u.ButtonsHeld & bit) != 0)
                    {
                        MoveSystemCursor(u);
                        SendMouse(SendUp[i], XData[i]);
                        u.ButtonsHeld &= ~bit;
                    }
                }
            }
            if ((flags & (RawWheel | RawHWheel)) != 0 && UsePosted(u))
            {
                PostWheel(u, (flags & RawHWheel) != 0, data);
                return;
            }
            if ((flags & RawWheel) != 0 && TakeControl(u))
            {
                MoveSystemCursor(u);
                SendMouse(Native.MOUSEEVENTF_WHEEL, unchecked((uint)(int)data));
            }
            if ((flags & RawHWheel) != 0 && TakeControl(u))
            {
                MoveSystemCursor(u);
                SendMouse(Native.MOUSEEVENTF_HWHEEL, unchecked((uint)(int)data));
            }
        }

        // ------------------------------------------------------------------
        // Modo Simultáneo (experimental)
        // Si el cursor real está ocupado (otro usuario tiene un botón apretado), los clics
        // de este usuario se mandan directo a la ventana que tiene debajo, sin usar el cursor real.
        // Funciona con muchos programas clásicos; algunos (navegadores, apps modernas) lo ignoran.
        // ------------------------------------------------------------------

        private static readonly uint[] PostDown = { Native.WM_LBUTTONDOWN, Native.WM_RBUTTONDOWN, Native.WM_MBUTTONDOWN };
        private static readonly uint[] PostUp = { Native.WM_LBUTTONUP, Native.WM_RBUTTONUP, Native.WM_MBUTTONUP };
        private static readonly uint[] PostDouble = { Native.WM_LBUTTONDBLCLK, Native.WM_RBUTTONDBLCLK, Native.WM_MBUTTONDBLCLK };

        private bool UsePosted(User u)
        {
            if (u.PostedButtons != 0) return true; // ya está arrastrando en modo simultáneo
            if (!SimultaneousMode) return false;
            return active != null && active != u && active.ButtonsHeld != 0;
        }

        private static Native.POINT ScreenPoint(User u)
        {
            Native.POINT p;
            p.X = (int)u.X;
            p.Y = (int)u.Y;
            return p;
        }

        private void PostButton(User u, int i, bool down)
        {
            int bit = 1 << i;
            Native.POINT screen = ScreenPoint(u);
            if (down)
            {
                if (u.PostedButtons == 0)
                {
                    IntPtr target = PostTargetAt(screen);
                    if (target == IntPtr.Zero) return;
                    u.PostTarget = target;
                }
                int now = Environment.TickCount;
                bool isDouble = now - u.LastDownTick[i] <= (int)Native.GetDoubleClickTime() &&
                                Math.Abs(screen.X - u.LastDownX[i]) <= Native.GetSystemMetrics(Native.SM_CXDOUBLECLK) / 2 &&
                                Math.Abs(screen.Y - u.LastDownY[i]) <= Native.GetSystemMetrics(Native.SM_CYDOUBLECLK) / 2;
                u.LastDownTick[i] = isDouble ? now - 100000 : now;
                u.LastDownX[i] = screen.X;
                u.LastDownY[i] = screen.Y;
                u.PostedButtons |= bit;
                Post(u, isDouble ? PostDouble[i] : PostDown[i], screen);
                IntPtr root = Native.GetAncestor(u.PostTarget, Native.GA_ROOT);
                u.TargetWindow = root != IntPtr.Zero ? root : u.PostTarget;
                if (keyboardMode) keyboardOwner = u;
            }
            else
            {
                if ((u.PostedButtons & bit) == 0) return;
                u.PostedButtons &= ~bit;
                Post(u, PostUp[i], screen);
                if (u.PostedButtons == 0) u.PostTarget = IntPtr.Zero;
            }
        }

        private void PostWheel(User u, bool horizontal, short delta)
        {
            Native.POINT screen = ScreenPoint(u);
            IntPtr target = u.PostTarget != IntPtr.Zero ? u.PostTarget : PostTargetAt(screen);
            if (target == IntPtr.Zero) return;
            int wParam = (delta << 16) | (PostedKeys(u.PostedButtons) & 0xFFFF);
            // La rueda usa coordenadas de pantalla
            Native.PostMessage(target, horizontal ? Native.WM_MOUSEHWHEEL : Native.WM_MOUSEWHEEL,
                new IntPtr(wParam), MakeLParam(screen.X, screen.Y));
        }

        // Ventana debajo del punto (solo su zona interna, y nunca una de DualArrow).
        private IntPtr PostTargetAt(Native.POINT screen)
        {
            IntPtr h = Native.WindowFromPoint(screen);
            if (h == IntPtr.Zero) return IntPtr.Zero;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == myPid) return IntPtr.Zero;
            Native.POINT client = screen;
            Native.ScreenToClient(h, ref client);
            Native.RECT r;
            if (!Native.GetClientRect(h, out r)) return IntPtr.Zero;
            if (client.X < 0 || client.Y < 0 || client.X >= r.Right || client.Y >= r.Bottom) return IntPtr.Zero;
            return h;
        }

        private static void Post(User u, uint msg, Native.POINT screen)
        {
            if (u.PostTarget == IntPtr.Zero) return;
            Native.POINT client = screen;
            Native.ScreenToClient(u.PostTarget, ref client);
            Native.PostMessage(u.PostTarget, msg, new IntPtr(PostedKeys(u.PostedButtons)), MakeLParam(client.X, client.Y));
        }

        private static int PostedKeys(int buttons)
        {
            int keys = 0;
            if ((buttons & 1) != 0) keys |= 0x0001; // MK_LBUTTON
            if ((buttons & 2) != 0) keys |= 0x0002; // MK_RBUTTON
            if ((buttons & 4) != 0) keys |= 0x0010; // MK_MBUTTON
            return keys;
        }

        private static IntPtr MakeLParam(int x, int y)
        {
            uint value = ((uint)(ushort)(short)y << 16) | (uint)(ushort)(short)x;
            return new IntPtr((int)value);
        }

        // Modo "por turnos": el cursor real pasa al usuario que hace clic,
        // salvo que el otro tenga un boton apretado (por ejemplo, arrastrando algo).
        private bool TakeControl(User u)
        {
            if (active == u) return true;
            if (u.PostedButtons != 0) return false;
            if (active != null && active.ButtonsHeld != 0)
            {
                // Si el otro tiene un boton apretado y se esta moviendo, esta arrastrando: esperamos.
                // Si hace mas de 3 segundos que no hace nada, asumimos que el boton quedo "trabado" y lo soltamos.
                if (Environment.TickCount - active.LastMouseTick < 3000) return false;
                for (int i = 0; i < 5; i++)
                {
                    if ((active.ButtonsHeld & (1 << i)) != 0) SendMouse(SendUp[i], XData[i]);
                }
                active.ButtonsHeld = 0;
            }
            if (active != null) active.Dirty = true;
            active = u;
            u.Dirty = true;
            return true;
        }

        private void RememberTarget(User u)
        {
            Native.POINT p;
            p.X = (int)u.X;
            p.Y = (int)u.Y;
            IntPtr h = Native.WindowFromPoint(p);
            if (h == IntPtr.Zero) return;
            IntPtr root = Native.GetAncestor(h, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = h;
            uint pid;
            Native.GetWindowThreadProcessId(root, out pid);
            if (pid == myPid) return; // no cuenta el panel de DualArrow
            u.TargetWindow = root;
            if (keyboardMode) keyboardOwner = u;
        }

        private User UserForMouse(IntPtr device)
        {
            User u;
            if (mouseMap.TryGetValue(device, out u)) return u;
            string path = DevicePath(device);
            // ¿Es un mouse que ya conocíamos (por ejemplo, después de hibernar)? Sigue siendo del mismo usuario.
            if (path.Length > 0)
            {
                foreach (User known in users)
                {
                    int index = known.MousePaths.IndexOf(path);
                    if (index < 0) continue;
                    mouseMap.Remove(known.Mice[index]);
                    known.Mice[index] = device;
                    mouseMap[device] = known;
                    RaiseChanged();
                    return known;
                }
            }
            u = users.Count < MaxUsers ? CreateUser(device) : users[users.Count - 1];
            u.Mice.Add(device);
            u.MousePaths.Add(path);
            mouseMap[device] = u;
            RaiseChanged();
            return u;
        }

        private User CreateUser(IntPtr device)
        {
            int i = users.Count;
            User u = new User();
            u.Number = i + 1;
            Profile profile = PickProfile(device);
            u.Color = profile.Color;
            u.Speed = profile.Speed;
            u.Size = profile.Size;
            if (i == 0)
            {
                Native.POINT p;
                Native.GetCursorPos(out p);
                u.X = p.X;
                u.Y = p.Y;
            }
            else
            {
                Rectangle b = Screen.PrimaryScreen.Bounds;
                u.X = b.Left + b.Width / 2 + 40 * (i - 1);
                u.Y = b.Top + b.Height / 2;
            }
            u.Cursor = new CursorWindow(u.Color, u.Number, scale, u.Size);
            users.Add(u);
            return u;
        }

        // Perfil guardado para este mouse (color, velocidad, tamaño).
        // Si su color ya lo usa otro, se elige el primero libre de la paleta.
        private Profile PickProfile(IntPtr device)
        {
            string path = DevicePath(device);
            Profile result = new Profile();
            Profile saved;
            bool found = ProfileStore.TryGet(path, out saved) || ProfileStore.TryGet(VidPidKey(path), out saved);
            if (found)
            {
                result.Speed = Math.Max(0.2, Math.Min(3.0, saved.Speed));
                result.Size = Math.Max(0.5, Math.Min(3.0, saved.Size));
                if (!saved.Color.IsEmpty && !ColorInUse(saved.Color)) result.Color = saved.Color;
            }
            if (result.Color.IsEmpty)
            {
                foreach (Color c in UserColors)
                {
                    if (!ColorInUse(c))
                    {
                        result.Color = c;
                        break;
                    }
                }
            }
            if (result.Color.IsEmpty) result.Color = UserColors[users.Count % UserColors.Length];
            return result;
        }

        private bool ColorInUse(Color c)
        {
            foreach (User u in users)
            {
                if (u.Color.ToArgb() == c.ToArgb()) return true;
            }
            return false;
        }

        // Cambia el color de un usuario y lo recuerda para sus mouse.
        public void SetUserColor(User u, Color c)
        {
            c = CursorWindow.SafeColor(c);
            u.Color = c;
            u.Cursor.SetColor(c);
            SaveProfile(u);
            RaiseChanged();
        }

        // Velocidad propia de un cursor (0.2x a 3.0x).
        public void SetUserSpeed(User u, double speed)
        {
            u.Speed = Math.Round(Math.Max(0.2, Math.Min(3.0, speed)), 1);
            SaveProfile(u);
            RaiseChanged();
        }

        // Velocidad general (la misma para todos), si está activada.
        public void SetGeneralSpeed(double speed)
        {
            GeneralSpeed = Math.Round(Math.Max(0.2, Math.Min(3.0, speed)), 1);
            RaiseChanged();
        }

        public void SetUseGeneralSpeed(bool on)
        {
            UseGeneralSpeed = on;
            RaiseChanged();
        }

        // Tamaño propio de un cursor (50% a 300%).
        public void SetUserSize(User u, double size)
        {
            u.Size = Math.Round(Math.Max(0.5, Math.Min(3.0, size)), 2);
            u.Cursor.SetSizeFactor(u.Size);
            u.Dirty = true;
            SaveProfile(u);
            RaiseChanged();
        }

        private void SaveProfile(User u)
        {
            Profile p = new Profile();
            p.Color = u.Color;
            p.Speed = u.Speed;
            p.Size = u.Size;
            foreach (IntPtr m in u.Mice)
            {
                string path = DevicePath(m);
                ProfileStore.Set(path, p);
                ProfileStore.Set(VidPidKey(path), p);
            }
            ProfileStore.Save();
        }

        private static void Clamp(User u)
        {
            Rectangle v = SystemInformation.VirtualScreen;
            if (u.X < v.Left) u.X = v.Left;
            if (u.X > v.Right - 1) u.X = v.Right - 1;
            if (u.Y < v.Top) u.Y = v.Top;
            if (u.Y > v.Bottom - 1) u.Y = v.Bottom - 1;
            // Con varios monitores puede haber "huecos": lo llevamos a la pantalla mas cercana
            Point p = new Point((int)u.X, (int)u.Y);
            Rectangle s = Screen.FromPoint(p).Bounds;
            if (!s.Contains(p))
            {
                if (u.X < s.Left) u.X = s.Left;
                if (u.X > s.Right - 1) u.X = s.Right - 1;
                if (u.Y < s.Top) u.Y = s.Top;
                if (u.Y > s.Bottom - 1) u.Y = s.Bottom - 1;
            }
        }

        private static void MoveSystemCursor(User u)
        {
            Native.SetCursorPos((int)u.X, (int)u.Y);
        }

        private static void SendMouse(uint flags, uint data)
        {
            Native.INPUT[] input = new Native.INPUT[1];
            input[0].type = Native.INPUT_MOUSE;
            input[0].U.mi.dwFlags = flags;
            input[0].U.mi.mouseData = data;
            input[0].U.mi.dwExtraInfo = Signature;
            Native.SendInput(1, input, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        // ------------------------------------------------------------------
        // Teclado doble
        // ------------------------------------------------------------------

        private void OnKey(IntPtr device, int make, int keyFlags, int vkey)
        {
            if (!enabled || !keyboardMode) return; // sin modo teclado, Windows maneja el teclado normal
            if (vkey == 0xFF || Hooks.IsPassThroughKey(vkey)) return;

            bool up = (keyFlags & 0x01) != 0;
            bool e0 = (keyFlags & 0x02) != 0;
            bool e1 = (keyFlags & 0x04) != 0;
            bool useVk = make == 0 || e1;
            int key = (make & 0xFF) | (e0 ? 0x100 : 0) | (e1 ? 0x200 : 0) | (useVk ? (vkey & 0xFF) << 16 : 0);

            User u = UserForKeyboard(device);

            if (up)
            {
                if (u != null)
                {
                    u.KeysHeld.Remove(key);
                    u.LastKeyTick = Environment.TickCount;
                }
                SendKey(key, true);
                return;
            }

            if (u != null)
            {
                u.LastKeyTick = Environment.TickCount;
                if (keyboardOwner != u)
                {
                    if (keyboardOwner != null && keyboardOwner.KeysHeld.Count > 0)
                    {
                        // Si el otro esta en medio de un atajo (por ejemplo Ctrl apretado), esperamos.
                        if (Environment.TickCount - keyboardOwner.LastKeyTick < 1500) return;
                        ReleaseKeys(keyboardOwner); // quedo una tecla "trabada": la soltamos
                    }
                    keyboardOwner = u;
                    FocusTarget(u);
                }
                u.KeysHeld.Add(key);
            }
            SendKey(key, false);
        }

        // Un teclado nuevo se empareja con el ultimo mouse que se movio.
        private User UserForKeyboard(IntPtr device)
        {
            User u;
            if (keyboardMap.TryGetValue(device, out u)) return u;
            string path = DevicePath(device);
            if (path.Length > 0)
            {
                foreach (User known in users)
                {
                    int index = known.KeyboardPaths.IndexOf(path);
                    if (index < 0) continue;
                    keyboardMap.Remove(known.Keyboards[index]);
                    known.Keyboards[index] = device;
                    keyboardMap[device] = known;
                    RaiseChanged();
                    return known;
                }
            }
            u = lastMoved;
            if (u == null) u = active;
            if (u == null && users.Count > 0) u = users[0];
            if (u == null) return null;
            u.Keyboards.Add(device);
            u.KeyboardPaths.Add(path);
            keyboardMap[device] = u;
            RaiseChanged();
            return u;
        }

        private void FocusTarget(User u)
        {
            IntPtr h = u.TargetWindow;
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == h) return;
            uint dummy;
            uint fgThread = fg == IntPtr.Zero ? 0 : Native.GetWindowThreadProcessId(fg, out dummy);
            uint me = Native.GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && Native.AttachThreadInput(me, fgThread, true);
            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
            Native.BringWindowToTop(h);
            Native.SetForegroundWindow(h);
            if (attached) Native.AttachThreadInput(me, fgThread, false);
        }

        private static void SendKey(int key, bool up)
        {
            int make = key & 0xFF;
            bool e0 = (key & 0x100) != 0;
            bool e1 = (key & 0x200) != 0;
            int vkey = (key >> 16) & 0xFF;

            Native.INPUT[] input = new Native.INPUT[1];
            input[0].type = Native.INPUT_KEYBOARD;
            uint flags = up ? Native.KEYEVENTF_KEYUP : 0;
            if (make != 0 && !e1)
            {
                // Mandamos el codigo fisico de la tecla: respeta la distribucion (es-AR, es-ES, etc.)
                input[0].U.ki.wScan = (ushort)make;
                flags |= Native.KEYEVENTF_SCANCODE;
            }
            else
            {
                input[0].U.ki.wVk = (ushort)vkey;
            }
            if (e0) flags |= Native.KEYEVENTF_EXTENDEDKEY;
            input[0].U.ki.dwFlags = flags;
            input[0].U.ki.dwExtraInfo = Signature;
            Native.SendInput(1, input, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        // ------------------------------------------------------------------
        // Soltar todo (al pausar o cerrar), para que no quede nada "trabado"
        // ------------------------------------------------------------------

        private void ReleaseEverything()
        {
            foreach (User u in users)
            {
                for (int i = 0; i < 5; i++)
                {
                    if ((u.ButtonsHeld & (1 << i)) != 0) SendMouse(SendUp[i], XData[i]);
                }
                u.ButtonsHeld = 0;
                for (int i = 0; i < 3; i++)
                {
                    if ((u.PostedButtons & (1 << i)) != 0) Post(u, PostUp[i], ScreenPoint(u));
                }
                u.PostedButtons = 0;
                u.PostTarget = IntPtr.Zero;
                ReleaseKeys(u);
            }
            keyboardOwner = null;
        }

        private static void ReleaseKeys(User u)
        {
            foreach (int key in u.KeysHeld) SendKey(key, true);
            u.KeysHeld.Clear();
        }

        // ------------------------------------------------------------------
        // Se llama ~60 veces por segundo: dibuja las flechitas y controla la seguridad
        // ------------------------------------------------------------------

        public void Tick()
        {
            int now = Environment.TickCount;
            int previousTick = LastTickTime;
            LastTickTime = now;
            // Si pasaron varios segundos sin "latido", la PC estuvo dormida aunque Windows no haya avisado.
            if (now - previousTick > 5000) OnResume();
            if (redrawStep < RedrawDelays.Length && now - redrawStart >= RedrawDelays[redrawStep])
            {
                redrawStep++;
                RebuildCursorWindows();
                if (SystemCursor.Hidden) SystemCursor.Restore(); // se vuelve a ocultar enseguida si corresponde
            }
            if (devicesDirty && now - devicesDirtyTick >= 300) RefreshDevices();
            if (now - lastWatchdog >= 700)
            {
                lastWatchdog = now;
                Watchdog();
            }
            if (now - lastFullscreenCheck >= 1000)
            {
                lastFullscreenCheck = now;
                CheckFullscreen();
            }

            bool show = enabled && users.Count >= 2;
            bool reassertTopmost = now - lastTopmost >= 1000;
            if (reassertTopmost) lastTopmost = now;

            bool hideWindowsCursor = show && OwnColors;
            if (now - lastCursorCheck >= 500)
            {
                lastCursorCheck = now;
                CheckWindowsCursor(hideWindowsCursor);
            }
            if (letRealMouseUntil != 0 && now - letRealMouseUntil >= 0)
            {
                letRealMouseUntil = 0;
                Hooks.BlockMouse = enabled;
            }
            if (hideWindowsCursor && !SystemCursor.Hidden) SystemCursor.Hide();
            else if (!hideWindowsCursor && SystemCursor.Hidden && now - lastCursorRestoreTry >= 250)
            {
                lastCursorRestoreTry = now;
                SystemCursor.Restore();
            }

            foreach (User u in users)
            {
                CursorWindow c = u.Cursor;
                if (!show)
                {
                    if (c.Visible) c.Hide();
                    continue;
                }
                // Sin "colores fijos", el que tiene el clic usa la flecha blanca de Windows y solo mostramos su número.
                bool compact = !OwnColors && u == active;
                if (c.Compact != compact)
                {
                    c.Compact = compact;
                    c.Invalidate();
                }
                if (!c.Visible)
                {
                    c.Show();
                    u.Dirty = true;
                }
                if (u.Dirty || reassertTopmost)
                {
                    c.MoveTo((int)u.X, (int)u.Y);
                    u.Dirty = false;
                }
            }
        }

        // Si Windows no nos deja leer los dispositivos por separado, apagamos el bloqueo
        // para que nunca te quedes sin mouse o sin teclado.
        private void Watchdog()
        {
            if (enabled) FixStuckButtons();
            int physicalMouse = Interlocked.Exchange(ref Hooks.PhysicalMouseEvents, 0);
            int physicalKeys = Interlocked.Exchange(ref Hooks.PhysicalKeyEvents, 0);
            int rawMouse = rawMouseEvents;
            int rawKeys = rawKeyEvents;
            rawMouseEvents = 0;
            rawKeyEvents = 0;

            // Los mouse se mueven (Raw Input lo ve) pero el control del cursor no ve nada:
            // Windows lo quitó. Lo reinstalamos al instante para que el cursor no quede "suelto".
            bool mouseHookLost = enabled && rawMouse >= 8 && physicalMouse == 0;
            bool keyboardHookLost = enabled && keyboardMode && rawKeys >= 2 && physicalKeys == 0;
            if (mouseHookLost || keyboardHookLost)
            {
                int now = Environment.TickCount;
                if (now - hookRepairWindow > 60000)
                {
                    hookRepairWindow = now;
                    hookRepairs = 0;
                }
                hookRepairs++;
                if (hookRepairs <= 5)
                {
                    Hooks.Reinstall();
                }
                else
                {
                    Disable();
                    RaiseWarning("Windows desactivó varias veces el control del mouse (suele pasar con la PC muy ocupada), " +
                                 "así que pausé DualArrow para que no te quedes sin cursor.\n\nTocá \"ACTIVAR\" para seguir.");
                }
                return;
            }

            if (enabled && physicalMouse >= 20 && rawMouse == 0)
            {
                Disable();
                RaiseWarning("Detecté movimiento de un dispositivo que DualArrow no puede leer por separado " +
                             "(por ejemplo, el touchpad de la notebook) y pausé la app para que no te quedes sin cursor.\n\n" +
                             "Usá mouse USB o inalámbricos y tocá \"Activar\" otra vez.");
            }
            if (enabled && keyboardMode && physicalKeys >= 3 && rawKeys == 0)
            {
                SetKeyboardMode(false);
                RaiseWarning("No pude leer los teclados por separado, así que desactivé el teclado doble.");
            }
        }

        // ------------------------------------------------------------------
        // Pausa automática en juegos (pantalla completa)
        // ------------------------------------------------------------------

        private void CheckFullscreen()
        {
            if (!AutoPauseGames)
            {
                if (autoPaused)
                {
                    autoPaused = false;
                    Enable();
                }
                return;
            }
            bool fullscreen = IsFullscreenAppActive();
            if (fullscreen && enabled)
            {
                Disable();
                autoPaused = true;
                RaiseChanged();
            }
            else if (!fullscreen && autoPaused)
            {
                autoPaused = false;
                Enable();
            }
        }

        // Si el usuario toca PAUSAR / ACTIVAR, manda él: dejamos de reactivar solos.
        public void ClearAutoPause()
        {
            autoPaused = false;
        }

        private bool IsFullscreenAppActive()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (pid == myPid) return false;
            StringBuilder cls = new StringBuilder(64);
            Native.GetClassName(fg, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
                return false; // el escritorio y la barra de tareas no cuentan
            int state;
            if (Native.SHQueryUserNotificationState(out state) == 0 && state == 3) return true; // juego DirectX a pantalla completa
            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return false;
            Rectangle screen = Screen.FromHandle(fg).Bounds;
            return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
        }

        // ------------------------------------------------------------------
        // Información para el panel
        // ------------------------------------------------------------------

        public List<string> Describe()
        {
            List<string> lines = new List<string>();
            if (users.Count == 0)
            {
                lines.Add("Todavía no se detectó ningún mouse.");
                lines.Add("Mové cada mouse para asignarlo a un jugador.");
                return lines;
            }
            foreach (User u in users)
            {
                lines.Add("Jugador " + u.Number);
                foreach (IntPtr m in u.Mice) lines.Add("     Mouse: " + DeviceName(m));
                foreach (IntPtr k in u.Keyboards) lines.Add("     Teclado: " + DeviceName(k));
                if (keyboardMode && u.Keyboards.Count == 0)
                    lines.Add("     Teclado: (mové este mouse y tocá una tecla de tu teclado)");
            }
            return lines;
        }

        // Ruta interna del dispositivo según Windows (sirve para reconocer el mismo mouse otro día).
        private string DevicePath(IntPtr device)
        {
            string path;
            if (deviceNames.TryGetValue(device, out path)) return path;
            path = "";
            try
            {
                uint chars = 0;
                Native.GetRawInputDeviceInfo(device, Native.RIDI_DEVICENAME, null, ref chars);
                if (chars > 0)
                {
                    StringBuilder sb = new StringBuilder((int)chars + 1);
                    if ((int)Native.GetRawInputDeviceInfo(device, Native.RIDI_DEVICENAME, sb, ref chars) > 0)
                        path = sb.ToString().ToUpperInvariant();
                }
            }
            catch { }
            deviceNames[device] = path;
            return path;
        }

        private static string VidPidKey(string path)
        {
            string vid = Extract(path, "VID_");
            string pid = Extract(path, "PID_");
            if (vid == null || pid == null) return "";
            return "MODELO:" + vid + ":" + pid;
        }

        private string DeviceName(IntPtr device)
        {
            string path = DevicePath(device);
            string vid = Extract(path, "VID_");
            string pid = Extract(path, "PID_");
            if (vid != null && pid != null) return "USB/BT  VID " + vid + "  PID " + pid;
            if (path.Contains("ACPI") || path.Contains("I8042")) return "integrado de la notebook";
            return "dispositivo " + device.ToInt64().ToString("X");
        }

        private static string Extract(string text, string tag)
        {
            int i = text.IndexOf(tag, StringComparison.Ordinal);
            if (i < 0 || i + tag.Length + 4 > text.Length) return null;
            return text.Substring(i + tag.Length, 4);
        }

        // ------------------------------------------------------------------
        // Cuántos mouse y teclados hay conectados
        // ------------------------------------------------------------------

        // Windows avisa cada vez que se enchufa o desenchufa algo; esperamos un momento y recontamos.
        public void DeviceChanged(int change, IntPtr device)
        {
            if (change == Native.GIDC_REMOVAL) deviceNames.Remove(device);
            devicesDirty = true;
            devicesDirtyTick = Environment.TickCount;
        }

        private sealed class DeviceEntry
        {
            public IntPtr Handle;
            public int Type;          // 0 = mouse, 1 = teclado, 2 = otro HID
            public string Path;
            public string Physical;   // el aparato físico al que pertenece
            public int UsagePage;
            public int Usage;
        }

        private readonly Dictionary<string, string> physicalCache = new Dictionary<string, string>();
        private List<string> deviceReport = new List<string>();

        // Cuenta los APARATOS físicos: un mismo mouse puede aparecer varias veces en Windows
        // (por ejemplo, los inalámbricos con receptor USB), y lo contamos una sola vez.
        public void RefreshDevices()
        {
            devicesDirty = false;
            List<DeviceEntry> devices = EnumerateDevices();

            // El touchpad se reconoce porque su aparato también se presenta como "panel táctil" (HID 0x0D/0x05).
            HashSet<string> touchpadDevices = new HashSet<string>();
            foreach (DeviceEntry d in devices)
            {
                if (d.Type == Native.RIM_TYPEHID && d.UsagePage == 0x0D && d.Usage == 0x05) touchpadDevices.Add(d.Physical);
            }

            HashSet<string> mice = new HashSet<string>();
            HashSet<string> pads = new HashSet<string>();
            HashSet<string> keyboards = new HashSet<string>();
            List<string> report = new List<string>();
            foreach (DeviceEntry d in devices)
            {
                if (d.Type != Native.RIM_TYPEMOUSE && d.Type != Native.RIM_TYPEKEYBOARD) continue;
                string kind = d.Type == Native.RIM_TYPEMOUSE ? "Mouse" : "Teclado";
                string verdict;
                if (IsVirtual(d.Path))
                {
                    verdict = "virtual (no cuenta)";
                }
                else if (d.Type == Native.RIM_TYPEKEYBOARD)
                {
                    keyboards.Add(d.Physical);
                    verdict = "teclado";
                }
                else if (touchpadDevices.Contains(d.Physical) || IsIntegrated(d.Path, d.Physical))
                {
                    pads.Add(d.Physical);
                    verdict = "touchpad / integrado (no cuenta como cursor)";
                }
                else
                {
                    mice.Add(d.Physical);
                    verdict = "mouse";
                }
                report.Add(kind + "  ·  " + HardwareLabel(d.Path) + "  →  " + verdict + "\n      aparato: " + ShortId(d.Physical));
            }
            externalMice = mice.Count;
            integratedPointers = pads.Count;
            keyboardCount = keyboards.Count;
            deviceReport = report;
            RaiseChanged();
        }

        private List<DeviceEntry> EnumerateDevices()
        {
            List<DeviceEntry> result = new List<DeviceEntry>();
            uint count = 0;
            uint itemSize = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICELIST));
            Native.GetRawInputDeviceList(null, ref count, itemSize);
            if (count == 0) return result;
            Native.RAWINPUTDEVICELIST[] list = new Native.RAWINPUTDEVICELIST[count];
            uint got = Native.GetRawInputDeviceList(list, ref count, itemSize);
            if (got == uint.MaxValue) return result;
            for (int i = 0; i < (int)got; i++)
            {
                DeviceEntry d = new DeviceEntry();
                d.Handle = list[i].hDevice;
                d.Type = (int)list[i].dwType;
                d.Path = DevicePath(d.Handle);
                if (string.IsNullOrEmpty(d.Path)) continue;
                d.Physical = PhysicalId(d.Path);
                if (d.Type == Native.RIM_TYPEHID) ReadUsage(d);
                result.Add(d);
            }
            return result;
        }

        private static void ReadUsage(DeviceEntry d)
        {
            byte[] info = new byte[32];
            BitConverter.GetBytes(32).CopyTo(info, 0);
            uint size = 32;
            if ((int)Native.GetRawInputDeviceInfoBytes(d.Handle, Native.RIDI_DEVICEINFO, info, ref size) <= 0) return;
            d.UsagePage = BitConverter.ToUInt16(info, 20);
            d.Usage = BitConverter.ToUInt16(info, 22);
        }

        // Sube por el árbol de dispositivos de Windows hasta el aparato USB / Bluetooth / integrado.
        private string PhysicalId(string path)
        {
            string instance = InstanceId(path);
            if (instance == null) return path;
            string cached;
            if (physicalCache.TryGetValue(instance, out cached)) return cached;
            string result = instance;
            try
            {
                if (!instance.StartsWith("ACPI\\", StringComparison.Ordinal))
                {
                    uint node;
                    if (Native.CM_Locate_DevNodeW(out node, instance, 0) == 0)
                    {
                        for (int level = 0; level < 6; level++)
                        {
                            uint parent;
                            if (Native.CM_Get_Parent(out parent, node, 0) != 0) break;
                            node = parent;
                            string id = NodeId(node);
                            if (id == null) break;
                            id = id.ToUpperInvariant();
                            if (id.StartsWith("USB\\", StringComparison.Ordinal) && !id.Contains("&MI_")) { result = id; break; }
                            if (id.StartsWith("BTH", StringComparison.Ordinal)) { result = id; break; }
                            if (id.StartsWith("ACPI\\", StringComparison.Ordinal)) { result = id; break; }
                            if (id.StartsWith("ROOT\\", StringComparison.Ordinal) || id.StartsWith("HTREE\\", StringComparison.Ordinal)) break;
                        }
                    }
                }
            }
            catch { }
            physicalCache[instance] = result;
            return result;
        }

        // "\\?\HID#VID_046D&PID_C52B&MI_01&COL01#8&2A..&0&0000#{guid}"  →  "HID\VID_046D&PID_C52B&MI_01&COL01\8&2A..&0&0000"
        private static string InstanceId(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string p = path;
            if (p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\??\", StringComparison.Ordinal)) p = p.Substring(4);
            int guid = p.LastIndexOf("#{", StringComparison.Ordinal);
            if (guid > 0) p = p.Substring(0, guid);
            return p.Replace('#', '\\');
        }

        private static string NodeId(uint node)
        {
            StringBuilder sb = new StringBuilder(512);
            if (Native.CM_Get_Device_IDW(node, sb, sb.Capacity, 0) != 0) return null;
            return sb.ToString();
        }

        private static bool IsVirtual(string path)
        {
            return path.Contains("RDP_") || path.Contains("#ROOT#") ||
                   path.StartsWith(@"\\?\ROOT#", StringComparison.Ordinal) || path.StartsWith(@"\??\ROOT#", StringComparison.Ordinal);
        }

        private static bool IsBluetooth(string path, string physical)
        {
            return path.Contains("{00001124") || path.Contains("{00001812") || physical.StartsWith("BTH", StringComparison.Ordinal);
        }

        private static bool IsIntegrated(string path, string physical)
        {
            if (path.Contains("I8042") || path.Contains("ACPI#") || path.Contains("HID#VEN_")) return true;
            if (physical.StartsWith("ACPI\\", StringComparison.Ordinal)) return true;
            return !path.Contains("VID_") && !IsBluetooth(path, physical);
        }

        private static string HardwareLabel(string path)
        {
            string vid = Extract(path, "VID_");
            string pid = Extract(path, "PID_");
            if (vid != null && pid != null) return "VID " + vid + " PID " + pid;
            if (path.Contains("I8042") || path.Contains("ACPI#")) return "integrado (notebook)";
            string id = InstanceId(path);
            return id == null ? "desconocido" : ShortId(id);
        }

        private static string ShortId(string id)
        {
            int first = id.IndexOf('\\');
            if (first < 0) return id;
            int second = id.IndexOf('\\', first + 1);
            return second < 0 ? id : id.Substring(0, second);
        }

        // La PC volvió de hibernar / suspender / bloqueo: reinstalamos el control del mouse,
        // volvemos a contar dispositivos y a aplicar la flecha de color desde cero.
        public void OnResume()
        {
            ReleaseEverything();
            Hooks.Reinstall();
            deviceNames.Clear();
            physicalCache.Clear();
            devicesDirty = true;
            devicesDirtyTick = Environment.TickCount;
            if (SystemCursor.Hidden) SystemCursor.Restore(); // el próximo "latido" la vuelve a ocultar si corresponde
            ScheduleRedraw();
            if (active != null)
            {
                Native.POINT p;
                Native.GetCursorPos(out p);
                active.X = p.X;
                active.Y = p.Y;
                active.Dirty = true;
            }
            Interlocked.Exchange(ref Hooks.PhysicalMouseEvents, 0);
            Interlocked.Exchange(ref Hooks.PhysicalKeyEvents, 0);
            rawMouseEvents = 0;
            rawKeyEvents = 0;
            hookRepairs = 0;
            RaiseChanged();
        }

        // Si Windows quedó creyendo que un botón del mouse sigue apretado pero ningún usuario
        // lo tiene apretado (por ejemplo, porque Windows quitó el control del mouse justo en
        // medio de un clic), ningún clic más funciona. Lo soltamos.
        private void FixStuckButtons()
        {
            bool swapped = Native.GetSystemMetrics(Native.SM_SWAPBUTTON) != 0;
            for (int i = 0; i < 3; i++)
            {
                int bit = 1 << i;
                bool ours = false;
                foreach (User u in users)
                {
                    if ((u.ButtonsHeld & bit) != 0) ours = true;
                }
                int vk = i == 2 ? 0x04 : ((i == 0) != swapped ? 0x01 : 0x02); // izquierdo / derecho / medio
                bool down = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
                if (down && !ours)
                {
                    stuckChecks[i]++;
                    if (stuckChecks[i] >= 2)
                    {
                        SendMouse(SendUp[i], XData[i]);
                        stuckChecks[i] = 0;
                    }
                }
                else
                {
                    stuckChecks[i] = 0;
                }
            }
        }

        // Red de seguridad para la flecha de Windows, cada medio segundo:
        // 1) Si Windows la "escondió" (pasa al prender la pantalla o al usar la pantalla táctil:
        //    solo vuelve con un movimiento del mouse REAL, que DualArrow bloquea), dejamos pasar
        //    el mouse real un instante para que vuelva a aparecer.
        // 2) Si tiene que verse pero quedó transparente (nuestra flecha "invisible"), la restauramos.
        private void CheckWindowsCursor(bool shouldHide)
        {
            Native.CURSORINFO ci = new Native.CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO));
            if (!Native.GetCursorInfo(ref ci)) return;

            if (enabled && (ci.flags & Native.CURSOR_SUPPRESSED) != 0 && letRealMouseUntil == 0)
            {
                Hooks.BlockMouse = false;
                letRealMouseUntil = Environment.TickCount + 400;
            }

            if (!shouldHide && SystemCursor.EverHidden && (ci.flags & Native.CURSOR_SHOWING) != 0 && IsBlankCursor(ci.hCursor))
            {
                SystemCursor.Restore();
            }
        }

        // ¿Es una flecha 100% transparente (como la que usa DualArrow para ocultar la de Windows)?
        private static bool IsBlankCursor(IntPtr cursor)
        {
            if (cursor == IntPtr.Zero) return false;
            Native.ICONINFO ii;
            if (!Native.GetIconInfo(cursor, out ii)) return false;
            try
            {
                if (ii.hbmColor != IntPtr.Zero || ii.hbmMask == IntPtr.Zero) return false; // las de color no son nuestras
                using (Bitmap mask = Image.FromHbitmap(ii.hbmMask))
                {
                    int half = mask.Height / 2; // arriba: máscara AND; abajo: máscara XOR
                    for (int y = 0; y < half; y++)
                    {
                        for (int x = 0; x < mask.Width; x++)
                        {
                            if (mask.GetPixel(x, y).R < 128) return false;        // AND en 0: se dibuja algo
                            if (mask.GetPixel(x, y + half).R >= 128) return false; // XOR en 1: se invierte algo
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
            }
        }

        // Pide rehacer las flechas de color ahora y unas veces más en los próximos segundos.
        public void ScheduleRedraw()
        {
            redrawStart = Environment.TickCount;
            redrawStep = 0;
        }

        // Crea ventanas nuevas para las flechas de color y descarta las viejas
        // (es lo mismo que pasaba al tocar PAUSAR y ACTIVAR, pero automático).
        private void RebuildCursorWindows()
        {
            foreach (User u in users)
            {
                CursorWindow old = u.Cursor;
                CursorWindow fresh = new CursorWindow(u.Color, u.Number, scale, u.Size);
                fresh.Compact = old != null && old.Compact;
                u.Cursor = fresh;
                u.Dirty = true;
                if (old != null)
                {
                    try
                    {
                        old.Hide();
                        old.Close();
                        old.Dispose();
                    }
                    catch { }
                }
            }
        }

        // Un error inesperado: soltamos todo, pausamos y avisamos.
        public void Fail(string message)
        {
            Hooks.BlockMouse = false;
            Hooks.BlockKeyboard = false;
            try { Disable(); } catch { }
            SystemCursor.Restore();
            RaiseWarning("Ocurrió un error y DualArrow se pausó:\n\n" + message);
        }

        // Copia del estado para el panel (el panel corre en otro hilo).
        public Snapshot TakeSnapshot()
        {
            Snapshot snap = new Snapshot();
            snap.Enabled = enabled;
            snap.KeyboardMode = keyboardMode;
            snap.ExternalMice = externalMice;
            snap.IntegratedPointers = integratedPointers;
            snap.Keyboards = keyboardCount;
            snap.Simultaneous = SimultaneousMode;
            snap.AutoPauseGames = AutoPauseGames;
            snap.AutoPaused = autoPaused;
            snap.UseGeneralSpeed = UseGeneralSpeed;
            snap.GeneralSpeed = GeneralSpeed;
            snap.DeviceReport = new List<string>(deviceReport);
            snap.Lines = Describe();
            foreach (User u in users)
            {
                PlayerInfo p = new PlayerInfo();
                p.Ref = u;
                p.Number = u.Number;
                p.Color = u.Color;
                p.Speed = u.Speed;
                p.Size = u.Size;
                p.Devices = DevicesText(u);
                snap.Players.Add(p);
            }
            return snap;
        }

        private string DevicesText(User u)
        {
            List<string> parts = new List<string>();
            foreach (IntPtr m in u.Mice) parts.Add("Mouse " + KindLabel(m));
            foreach (IntPtr k in u.Keyboards) parts.Add("Teclado " + KindLabel(k));
            if (keyboardMode && u.Keyboards.Count == 0) parts.Add("sin teclado (mové tu mouse y tocá una tecla)");
            return string.Join("  ·  ", parts.ToArray());
        }

        private string KindLabel(IntPtr device)
        {
            string path = DevicePath(device);
            string physical = PhysicalId(path);
            if (IsBluetooth(path, physical)) return "Bluetooth";
            if (IsIntegrated(path, physical)) return "de la notebook";
            return "USB";
        }

        private void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseWarning(string text)
        {
            Action<string> h = Warning;
            if (h != null) h(text);
        }
    }
}

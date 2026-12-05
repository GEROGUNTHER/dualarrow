// DualArrow - hooks de bajo nivel.
// Bloquean el movimiento "fisico" del cursor de Windows para que cada mouse
// maneje solo su propia flechita. Corren en un hilo propio para responder
// siempre rapido (si tardan, Windows los desactiva).
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DualArrow
{
    internal static class Hooks
    {
        public static volatile bool BlockMouse;
        public static volatile bool BlockKeyboard;
        public static int PhysicalMouseEvents;   // contador para el control de seguridad
        public static int PhysicalKeyEvents;
        public static Action EmergencyExit;      // Ctrl + Alt + Esc
        public static bool Installed;
        public static int Reinstalls;            // cuántas veces hubo que volver a instalarlos

        // Mensaje interno para pedirle al hilo de los hooks que los vuelva a instalar.
        private const uint WM_REHOOK = 0x8001;

        private const int VK_ESCAPE = 0x1B;
        private const int VK_LCONTROL = 0xA2;
        private const int VK_RCONTROL = 0xA3;
        private const int VK_LMENU = 0xA4;
        private const int VK_RMENU = 0xA5;

        private static Thread thread;
        private static uint threadId;
        private static IntPtr mouseHook = IntPtr.Zero;
        private static IntPtr keyboardHook = IntPtr.Zero;
        // Guardamos los delegados en campos para que el recolector de basura no los borre.
        private static readonly Native.LowLevelProc mouseProc = MouseProc;
        private static readonly Native.LowLevelProc keyboardProc = KeyboardProc;
        private static readonly ManualResetEvent started = new ManualResetEvent(false);
        private static bool lCtrl, rCtrl, lAlt, rAlt;
        private static int modifierTick; // si Ctrl+Alt+Supr nos "esconde" las teclas soltadas, esto evita falsos cierres

        public static void Start()
        {
            if (thread != null) return;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.Highest;
            thread.Name = "DualArrow hooks";
            thread.Start();
            started.WaitOne(3000);
        }

        public static void Stop()
        {
            BlockMouse = false;
            BlockKeyboard = false;
            if (thread != null && threadId != 0)
            {
                Native.PostThreadMessage(threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                thread.Join(1000);
            }
            thread = null;
        }

        // Windows quita en silencio un hook si alguna vez tarda en responder (por ejemplo, con la PC
        // muy ocupada). Si pasa, el cursor queda "suelto". Con esto se vuelve a instalar al instante.
        public static void Reinstall()
        {
            if (threadId != 0) Native.PostThreadMessage(threadId, WM_REHOOK, IntPtr.Zero, IntPtr.Zero);
        }

        // Teclas multimedia (volumen, play, etc.) se dejan pasar siempre.
        public static bool IsPassThroughKey(int vk)
        {
            return vk >= 0xA6 && vk <= 0xB7;
        }

        private static void Run()
        {
            threadId = Native.GetCurrentThreadId();
            Native.MSG msg;
            Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, 0); // crea la cola de mensajes
            InstallHooks();
            started.Set();

            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.hwnd == IntPtr.Zero && msg.message == WM_REHOOK)
                {
                    InstallHooks();
                    Interlocked.Increment(ref Reinstalls);
                    continue;
                }
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }

            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            if (keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboardHook);
            mouseHook = IntPtr.Zero;
            keyboardHook = IntPtr.Zero;
            Installed = false;
        }

        private static void InstallHooks()
        {
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            if (keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboardHook);
            IntPtr hMod = Native.GetModuleHandle(null);
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, hMod, 0);
            keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, keyboardProc, hMod, 0);
            Installed = mouseHook != IntPtr.Zero && keyboardHook != IntPtr.Zero;
        }

        private static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                // MSLLHOOKSTRUCT.flags esta en el byte 12. 0x1 / 0x2 = evento simulado por un programa.
                int flags = Marshal.ReadInt32(lParam, 12);
                if ((flags & 0x3) == 0)
                {
                    Interlocked.Increment(ref PhysicalMouseEvents);
                    if (BlockMouse) return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }

        private static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                // KBDLLHOOKSTRUCT: vkCode en 0, flags en 8. 0x10 / 0x02 = simulado, 0x80 = tecla soltada.
                int vk = Marshal.ReadInt32(lParam, 0);
                int flags = Marshal.ReadInt32(lParam, 8);
                bool injected = (flags & 0x12) != 0;
                bool up = (flags & 0x80) != 0;
                if (!injected)
                {
                    TrackModifier(vk, up);
                    if (!up && vk == VK_ESCAPE && (lCtrl || rCtrl) && (lAlt || rAlt) &&
                        Environment.TickCount - modifierTick < 10000)
                    {
                        BlockMouse = false;
                        BlockKeyboard = false;
                        Action exit = EmergencyExit;
                        if (exit != null)
                        {
                            try { exit(); } catch { }
                        }
                        return new IntPtr(1);
                    }
                    if (!IsPassThroughKey(vk))
                    {
                        Interlocked.Increment(ref PhysicalKeyEvents);
                        if (BlockKeyboard) return new IntPtr(1);
                    }
                }
            }
            return Native.CallNextHookEx(keyboardHook, nCode, wParam, lParam);
        }

        private static void TrackModifier(int vk, bool up)
        {
            bool down = !up;
            if (down && vk >= VK_LCONTROL && vk <= VK_RMENU) modifierTick = Environment.TickCount;
            if (vk == VK_LCONTROL) lCtrl = down;
            else if (vk == VK_RCONTROL) rCtrl = down;
            else if (vk == VK_LMENU) lAlt = down;
            else if (vk == VK_RMENU) rAlt = down;
        }
    }
}

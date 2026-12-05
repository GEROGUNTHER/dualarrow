// DualArrow - hilo de entrada.
// Lee los mouse y teclados y dibuja las flechas en un hilo PROPIO, separado del panel.
// Así, aunque el panel esté ocupado (por ejemplo, Windows esperando que sueltes el botón
// de minimizar o de cerrar, o mientras movés la ventana), los mouse nunca se congelan.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DualArrow
{
    internal sealed class InputHost : Form
    {
        public readonly Engine Engine;
        public bool RawInputOk;
        private readonly System.Windows.Forms.Timer timer;
        private Thread thread;

        private InputHost(float scale)
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            Engine = new Engine(scale);
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 10;
            timer.Tick += delegate
            {
                try
                {
                    Engine.Tick();
                }
                catch (Exception ex)
                {
                    Engine.Fail(ex.Message);
                }
            };
        }

        // Crea el hilo, la ventana invisible que recibe Raw Input y arranca su propio bucle de mensajes.
        public static InputHost StartThread(float scale)
        {
            InputHost host = null;
            ManualResetEvent ready = new ManualResetEvent(false);
            Thread t = new Thread(delegate()
            {
                host = new InputHost(scale);
                IntPtr handle = host.Handle; // crea la ventana (invisible) y registra Raw Input
                try { host.Engine.RefreshDevices(); } catch { }
                host.timer.Start();
                ready.Set();
                Application.Run();           // bucle de mensajes de este hilo
                host.timer.Stop();
                host.Dispose();
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Priority = ThreadPriority.AboveNormal;
            t.Name = "DualArrow entrada";
            t.Start();
            if (!ready.WaitOne(5000) || host == null) return null;
            host.thread = t;
            return host;
        }

        public void StopThread()
        {
            try
            {
                // BeginInvoke (no Invoke): si este hilo estuviera trabado, el panel igual se puede cerrar.
                BeginInvoke(new MethodInvoker(delegate
                {
                    try { Engine.Shutdown(); } catch { }
                    timer.Stop();
                    Application.ExitThread();
                }));
            }
            catch { }
            if (thread != null) thread.Join(2000);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW; // nunca aparece en Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RAWINPUTDEVICE[] devices = new Native.RAWINPUTDEVICE[2];
            devices[0].usUsagePage = 0x01;
            devices[0].usUsage = 0x02;      // mouse
            devices[0].dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY;
            devices[0].hwndTarget = Handle;
            devices[1].usUsagePage = 0x01;
            devices[1].usUsage = 0x06;      // teclado
            devices[1].dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY;
            devices[1].hwndTarget = Handle;
            RawInputOk = Native.RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
            try { Native.WTSRegisterSessionNotification(Handle, 0); } catch { } // avisos de bloqueo/desbloqueo
            try
            {
                // Avisos de pantalla apagada / prendida (sin que la PC se suspenda).
                Guid display = Native.GUID_CONSOLE_DISPLAY_STATE;
                Native.RegisterPowerSettingNotification(Handle, ref display, 0);
            }
            catch { }
        }

        private void SafeResume()
        {
            try
            {
                Engine.OnResume();
            }
            catch (Exception ex)
            {
                Engine.Fail(ex.Message);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_POWERBROADCAST)
            {
                int ev = m.WParam.ToInt32();
                if (ev == Native.PBT_APMRESUMESUSPEND || ev == Native.PBT_APMRESUMEAUTOMATIC) SafeResume();
                else if (ev == Native.PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
                {
                    // POWERBROADCAST_SETTING: Guid (16 bytes), largo (4), dato (4). 0 = apagada, 1 = prendida, 2 = atenuada.
                    try
                    {
                        byte[] g = new byte[16];
                        Marshal.Copy(m.LParam, g, 0, 16);
                        if (new Guid(g) == Native.GUID_CONSOLE_DISPLAY_STATE && Marshal.ReadInt32(m.LParam, 20) == 1) SafeResume();
                    }
                    catch { }
                }
            }
            else if (m.Msg == Native.WM_WTSSESSION_CHANGE)
            {
                int ev = m.WParam.ToInt32();
                if (ev == Native.WTS_SESSION_UNLOCK || ev == Native.WTS_CONSOLE_CONNECT) SafeResume();
            }
            else if (m.Msg == Native.WM_DISPLAYCHANGE || m.Msg == Native.WM_DWMCOMPOSITIONCHANGED)
            {
                // Cambió la pantalla (o Windows reinició el dibujo de ventanas): rehacemos las flechas.
                Engine.ScheduleRedraw();
            }
            else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE)
            {
                Engine.DeviceChanged(m.WParam.ToInt32(), m.LParam);
            }
            else if (m.Msg == Native.WM_INPUT)
            {
                try
                {
                    Engine.ProcessRawInput(m.LParam);
                }
                catch (Exception ex)
                {
                    Engine.Fail(ex.Message);
                }
            }
            base.WndProc(ref m);
        }
    }
}

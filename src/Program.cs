// DualArrow - varios cursores en una misma PC con Windows.
using System;
using System.Runtime;
using System.Threading;
using System.Windows.Forms;

namespace DualArrow
{
    internal static class App
    {
        public const string Name = "DualArrow";
        public const string Version = "0.7";
        // Sitio desde donde se descarga y se actualiza la app (sin barra al final).
        public const string Site = "https://apphub-remoto.apphubcloud.workers.dev";
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool restoreOnly = false;
            bool silent = false;
            bool restarted = false;
            foreach (string a in args)
            {
                string arg = a.ToLowerInvariant();
                if (arg == "/restaurar") restoreOnly = true;
                if (arg == "/silencioso") silent = true;
                if (arg == "/reinicio") restarted = true;
            }
            if (restoreOnly)
            {
                SystemCursor.Restore();
                if (!silent) MessageBox.Show("Listo: la flecha del mouse de Windows volvió a la normalidad.", App.Name);
                return;
            }

            MakeDpiAware();

            // Menos pausas del recolector de memoria = el control del mouse nunca "llega tarde".
            try { GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency; } catch { }

            using (Mutex mutex = new Mutex(false, "Local\\DualArrow-una-sola-instancia"))
            {
                bool owned;
                try
                {
                    // Si se está reiniciando, espera a que la copia anterior termine de cerrarse.
                    owned = mutex.WaitOne(restarted ? 8000 : 0);
                }
                catch (AbandonedMutexException)
                {
                    owned = true;
                }
                if (!owned)
                {
                    // Ya está abierto: no tocamos nada (ni la flecha ni el mouse) y le pedimos
                    // a la copia abierta que muestre su panel.
                    try
                    {
                        Native.AllowSetForegroundWindow(-1);
                        using (EventWaitHandle show = EventWaitHandle.OpenExisting(ShowEventName))
                        {
                            show.Set();
                        }
                    }
                    catch { }
                    return;
                }

                // Por si la app se cerró de golpe la vez anterior: la flecha de Windows vuelve siempre al abrir.
                SystemCursor.Restore();
                MainForm.RestartedAfterHang = restarted;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    SafeStop();
                    MessageBox.Show("DualArrow tuvo un error y se va a cerrar:\n\n" + e.Exception.Message, App.Name);
                    Application.Exit();
                };
                AppDomain.CurrentDomain.UnhandledException += delegate { SafeStop(); };
                AppDomain.CurrentDomain.ProcessExit += delegate { SafeStop(); };

                Native.timeBeginPeriod(1);
                try
                {
                    MainForm form = new MainForm();
                    ListenForShowRequests(form);
                    Application.Run(form);
                }
                finally
                {
                    SafeStop();
                    Native.timeEndPeriod(1);
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
        }

        private const string ShowEventName = "Local\\DualArrow-mostrar-panel";

        // Espera los pedidos de "mostrar el panel" de una segunda copia de DualArrow.
        private static void ListenForShowRequests(MainForm form)
        {
            EventWaitHandle show;
            try
            {
                show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            }
            catch
            {
                return;
            }
            Thread t = new Thread(delegate()
            {
                try
                {
                    while (show.WaitOne())
                    {
                        try { form.BeginInvoke(new MethodInvoker(form.ShowPanel)); }
                        catch { }
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "DualArrow mostrar panel";
            t.Start();
        }

        // Suelta el mouse y el teclado y devuelve la flecha normal de Windows.
        private static void SafeStop()
        {
            Hooks.BlockMouse = false;
            Hooks.BlockKeyboard = false;
            SystemCursor.Restore();
        }

        // Para que las coordenadas sean reales aunque Windows tenga el zoom en 125% o 150%.
        private static void MakeDpiAware()
        {
            try
            {
                if (Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) return; // por monitor (v2)
            }
            catch (EntryPointNotFoundException) { }
            try
            {
                Native.SetProcessDPIAware();
            }
            catch { }
        }
    }
}

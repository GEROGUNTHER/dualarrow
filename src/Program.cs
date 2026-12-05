// DualArrow - varios cursores en una misma PC con Windows.
using System;
using System.Threading;
using System.Windows.Forms;

namespace DualArrow
{
    internal static class App
    {
        public const string Name = "DualArrow";
        public const string Version = "0.4";
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // Por si la app se cerró de golpe la vez anterior: la flecha de Windows vuelve siempre al abrir.
            SystemCursor.Restore();

            bool restoreOnly = false;
            bool silent = false;
            foreach (string a in args)
            {
                string arg = a.ToLowerInvariant();
                if (arg == "/restaurar") restoreOnly = true;
                if (arg == "/silencioso") silent = true;
            }
            if (restoreOnly)
            {
                if (!silent) MessageBox.Show("Listo: la flecha del mouse de Windows volvió a la normalidad.", App.Name);
                return;
            }

            MakeDpiAware();

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\DualArrow-una-sola-instancia", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("DualArrow ya está abierto.", App.Name);
                    return;
                }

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
                    Application.Run(new MainForm());
                }
                finally
                {
                    SafeStop();
                    Native.timeEndPeriod(1);
                }
            }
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

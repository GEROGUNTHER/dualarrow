// DualArrow - registro de uso: una vez por día avisa que la app se usó.
// Manda la versión y la fecha del aviso anterior; nada de la persona, de la computadora ni de sus mouse.
// Se apaga desde el panel. Se guarda en %APPDATA%\DualArrow\uso.txt
using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace DualArrow
{
    internal static class Usage
    {
        // Fecha del último aviso, con "no" adelante si la persona lo apagó.
        private static string FilePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DualArrow", "uso.txt");
            }
        }

        private static string Read()
        {
            try { return File.ReadAllText(FilePath).Trim(); }
            catch { return ""; }
        }

        private static void Write(bool enabled, string day)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, (enabled ? "" : "no ") + day);
            }
            catch { }
        }

        private static string LastDay
        {
            get { return Regex.Match(Read(), "[0-9]{4}-[0-9]{2}-[0-9]{2}").Value; }
        }

        public static bool Enabled
        {
            get { return !Read().StartsWith("no", StringComparison.Ordinal); }
            set { Write(value, LastDay); }
        }

        public static void ReportAsync()
        {
            string last = LastDay;
            // El día del servicio cambia a la medianoche de Argentina.
            string today = DateTime.UtcNow.AddHours(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!Enabled || last == today || Environment.GetEnvironmentVariable("APPHUB_SIN_USO") != null) return;
            Thread t = new Thread(delegate()
            {
                try
                {
                    Updater.EnableTls12();
                    using (WebClient web = Updater.NewClient())
                    {
                        web.Headers[HttpRequestHeader.ContentType] = "application/json";
                        string answer = web.UploadString(App.Site + "/uso",
                            "{\"app\":\"dualarrow\",\"version\":\"" + App.Version + "\",\"plataforma\":\"windows\",\"antes\":" +
                            (last == "" ? "null" : "\"" + last + "\"") + "}");
                        Match m = Regex.Match(answer, "\"dia\":\"([0-9-]{10})\"");
                        if (m.Success) Write(Enabled, m.Groups[1].Value);
                    }
                }
                catch { } // sin internet: avisa la próxima vez que se abra
            });
            t.IsBackground = true;
            t.Name = "DualArrow registro de uso";
            t.Start();
        }
    }
}

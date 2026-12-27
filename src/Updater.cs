// DualArrow - actualizaciones automáticas.
// Al abrir, pregunta al sitio de la app (App.Site) cuál es la última versión publicada.
// Si hay una más nueva, el panel muestra el botón "Actualizar"; al tocarlo, descarga
// el instalador DualArrow-Setup.exe y lo ejecuta en silencio (la app se vuelve a abrir sola).
// Si esa versión no trae instalador, usa el ZIP y su instalar.bat, como antes.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DualArrow
{
    internal sealed class UpdateInfo
    {
        public string Tag;
        public Version Version;
        public string ZipUrl;
        public string SetupUrl;   // DualArrow-Setup.exe (desde la 0.6)
    }

    internal static class Updater
    {
        public const string AssetName = "DualArrow.zip";
        public const string SetupName = "DualArrow-Setup.exe";

        public static Version Current
        {
            get { return ParseVersion(App.Version) ?? new Version(0, 0); }
        }

        // Dirección que consulta la app para saber cuál es la última versión.
        public static string CheckUrl
        {
            get { return App.Site + "/dualarrow/actualizacion.json"; }
        }

        // Revisa en segundo plano (los avisos llegan desde otro hilo):
        // onNewer si hay una versión más nueva; si no, onNoUpdate(true) = está al día,
        // onNoUpdate(false) = no se pudo consultar (sin internet, sitio caído...).
        public static void CheckAsync(Action<UpdateInfo> onNewer, Action<bool> onNoUpdate)
        {
            Thread t = new Thread(delegate()
            {
                UpdateInfo info = null;
                bool reached = false;
                try
                {
                    info = GetLatest();
                    reached = info != null;
                }
                catch { }
                try
                {
                    if (info != null && info.Version > Current) onNewer(info);
                    else if (onNoUpdate != null) onNoUpdate(reached);
                }
                catch { }
            });
            t.IsBackground = true;
            t.Name = "DualArrow actualizaciones";
            t.Start();
        }

        private static UpdateInfo GetLatest()
        {
            EnableTls12();
            using (WebClient web = NewClient())
            {
                web.Headers[HttpRequestHeader.Accept] = "application/json";
                string json = web.DownloadString(CheckUrl);

                string tag = JsonString(json, "tag");
                Version version = ParseVersion(tag);
                if (version == null) return null;

                string zipUrl = OurUrl(JsonString(json, "zip"), AssetName);
                string setupUrl = OurUrl(JsonString(json, "setup"), SetupName);
                if (zipUrl == null && setupUrl == null) return null;

                UpdateInfo info = new UpdateInfo();
                info.Tag = tag;
                info.Version = version;
                info.ZipUrl = zipUrl;
                info.SetupUrl = setupUrl;
                return info;
            }
        }

        // Valor de texto de un campo del JSON (o null si no está o es null).
        private static string JsonString(string json, string field)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(field) + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\/", "/") : null;
        }

        // Enlace de descarga, solo si es de NUESTRO sitio y del archivo esperado.
        private static string OurUrl(string value, string name)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string allowed = App.Site + "/dualarrow/descargar/";
            if (!value.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) return null;
            if (!value.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)) return null;
            return value;
        }

        // Descarga, descomprime y ejecuta el instalador de la versión nueva.
        // Devuelve null si salió bien, o el texto del error.
        public static string DownloadAndInstall(UpdateInfo info)
        {
            try
            {
                EnableTls12();
                string work = Path.Combine(Path.GetTempPath(), "DualArrow-actualizacion");
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);

                if (info.SetupUrl != null)
                {
                    // Instalador directo: se instala en silencio y vuelve a abrir DualArrow.
                    string setup = Path.Combine(work, SetupName);
                    using (WebClient web = NewClient())
                    {
                        web.DownloadFile(info.SetupUrl, setup);
                    }
                    ProcessStartInfo run = new ProcessStartInfo(setup,
                        "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS");
                    run.UseShellExecute = true;
                    Process.Start(run);
                    return null;
                }

                string zip = Path.Combine(work, AssetName);
                using (WebClient web = NewClient())
                {
                    web.DownloadFile(info.ZipUrl, zip);
                }

                string folder = Path.Combine(work, "archivos");
                ZipFile.ExtractToDirectory(zip, folder);
                string[] found = Directory.GetFiles(folder, "instalar.bat", SearchOption.AllDirectories);
                if (found.Length == 0) return "El archivo descargado no tiene instalar.bat.";

                string bat = found[0];
                ProcessStartInfo start = new ProcessStartInfo("cmd.exe", "/c \"\"" + bat + "\"\"");
                start.WorkingDirectory = Path.GetDirectoryName(bat);
                start.UseShellExecute = true;
                Process.Start(start);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        internal static WebClient NewClient()
        {
            WebClient web = new WebClient();
            web.Encoding = Encoding.UTF8;
            web.Headers[HttpRequestHeader.UserAgent] = "DualArrow-Updater/" + App.Version;
            return web;
        }

        internal static void EnableTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            }
            catch { }
        }

        private static Version ParseVersion(string text)
        {
            if (text == null) return null;
            Match m = Regex.Match(text.Trim().TrimStart('v', 'V'), @"^\d+(\.\d+){1,3}");
            if (!m.Success) return null;
            return new Version(m.Value);
        }
    }
}

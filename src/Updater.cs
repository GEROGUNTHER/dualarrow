// DualArrow - actualizaciones automáticas desde GitHub.
// Al abrir, pregunta a GitHub cuál es la última versión publicada (Releases).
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
        public const string Owner = "GEROGUNTHER";
        public const string Repo = "dualarrow";
        public const string AssetName = "DualArrow.zip";
        public const string SetupName = "DualArrow-Setup.exe";

        public static Version Current
        {
            get { return ParseVersion(App.Version) ?? new Version(0, 0); }
        }

        // Revisa en segundo plano; si hay una versión más nueva, llama a onNewer (desde otro hilo).
        public static void CheckAsync(Action<UpdateInfo> onNewer)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    UpdateInfo info = GetLatest();
                    if (info != null && info.Version > Current) onNewer(info);
                }
                catch { } // sin internet o sin publicaciones: no mostramos nada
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
                web.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                string json = web.DownloadString("https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest");

                Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                if (!tag.Success) return null;
                Version version = ParseVersion(tag.Groups[1].Value);
                if (version == null) return null;

                string zipUrl = AssetUrl(json, AssetName);
                string setupUrl = AssetUrl(json, SetupName);
                if (zipUrl == null && setupUrl == null) return null;

                UpdateInfo info = new UpdateInfo();
                info.Tag = tag.Groups[1].Value;
                info.Version = version;
                info.ZipUrl = zipUrl;
                info.SetupUrl = setupUrl;
                return info;
            }
        }

        // Enlace de descarga de un archivo del release, solo si es de NUESTRO repositorio.
        private static string AssetUrl(string json, string name)
        {
            Match url = Regex.Match(json,
                "\"browser_download_url\"\\s*:\\s*\"([^\"]*/" + Regex.Escape(name) + ")\"",
                RegexOptions.IgnoreCase);
            if (!url.Success) return null;
            string value = url.Groups[1].Value;
            string allowed = "https://github.com/" + Owner + "/" + Repo + "/releases/download/";
            return value.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) ? value : null;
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

        private static WebClient NewClient()
        {
            WebClient web = new WebClient();
            web.Encoding = Encoding.UTF8;
            web.Headers[HttpRequestHeader.UserAgent] = "DualArrow-Updater/" + App.Version;
            return web;
        }

        private static void EnableTls12()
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

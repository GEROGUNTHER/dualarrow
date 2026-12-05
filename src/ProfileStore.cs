// DualArrow - recuerda el color, la velocidad y el tamaño de cada mouse
// (aunque cierres la app o apagues la PC). Se guarda en %APPDATA%\DualArrow\perfiles.txt
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace DualArrow
{
    internal sealed class Profile
    {
        public Color Color = Color.Empty;
        public double Speed = 1.0;
        public double Size = 1.0;

        public Profile Copy()
        {
            Profile p = new Profile();
            p.Color = Color;
            p.Speed = Speed;
            p.Size = Size;
            return p;
        }
    }

    internal static class ProfileStore
    {
        private static readonly Dictionary<string, Profile> profiles =
            new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase);
        private static bool loaded;

        private static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DualArrow"); }
        }

        public static bool TryGet(string key, out Profile profile)
        {
            Load();
            Profile p;
            if (!string.IsNullOrEmpty(key) && profiles.TryGetValue(key, out p))
            {
                profile = p.Copy();
                return true;
            }
            profile = null;
            return false;
        }

        public static void Set(string key, Profile profile)
        {
            if (string.IsNullOrEmpty(key)) return;
            Load();
            profiles[key] = profile.Copy();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, Profile> pair in profiles)
                {
                    Profile p = pair.Value;
                    string color = p.Color.IsEmpty ? "------" :
                        p.Color.R.ToString("X2") + p.Color.G.ToString("X2") + p.Color.B.ToString("X2");
                    sb.Append(color).Append('\t')
                      .Append(p.Speed.ToString("0.0#", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(p.Size.ToString("0.0#", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(pair.Key).Append("\r\n");
                }
                File.WriteAllText(Path.Combine(Folder, "perfiles.txt"), sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                string path = Path.Combine(Folder, "perfiles.txt");
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string[] parts = line.Split(new char[] { '\t' }, 4);
                        if (parts.Length != 4) continue;
                        Profile p = new Profile();
                        p.Color = ParseColor(parts[0]);
                        double v;
                        if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) p.Speed = v;
                        if (double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) p.Size = v;
                        profiles[parts[3]] = p;
                    }
                    return;
                }
                // Versión 0.2 / 0.3: solo colores, en colores.txt
                string old = Path.Combine(Folder, "colores.txt");
                if (!File.Exists(old)) return;
                foreach (string line in File.ReadAllLines(old, Encoding.UTF8))
                {
                    int tab = line.IndexOf('\t');
                    if (tab != 6) continue;
                    Profile p = new Profile();
                    p.Color = ParseColor(line.Substring(0, 6));
                    profiles[line.Substring(7)] = p;
                }
            }
            catch { }
        }

        private static Color ParseColor(string hex)
        {
            int rgb;
            if (hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return Color.FromArgb(255, Color.FromArgb(rgb));
            return Color.Empty;
        }
    }
}

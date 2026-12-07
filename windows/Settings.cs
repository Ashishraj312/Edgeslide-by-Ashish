using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace EdgeSlide
{
    internal enum EdgeAction { Off, Volume, Brightness }

    internal sealed class Settings
    {
        public bool Enabled { get; set; } = true;
        public double EdgePercent { get; set; } = 8;
        public double Sensitivity { get; set; } = 1.0;
        public bool RequireAlt { get; set; } = false;
        public bool ShowHud { get; set; } = true;
        public EdgeAction LeftAction { get; set; } = EdgeAction.Brightness;
        public EdgeAction RightAction { get; set; } = EdgeAction.Volume;
        public EdgeAction BottomAction { get; set; } = EdgeAction.Off;

        // ---- launch at login (stored in the per-user Run registry key) ----
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "EdgeSlide";

        [JsonIgnore]
        public bool LaunchAtLogin
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                        return k != null && k.GetValue(RunName) != null;
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue(RunName, "\"" + Environment.ProcessPath + "\"");
                        else k.DeleteValue(RunName, false);
                    }
                }
                catch (Exception ex) { Log.Write("login item error: " + ex.Message); }
            }
        }

        // ---- load / save ----
        public static event Action Changed;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeSlide");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }

        public static Settings Current { get; } = Load();

        private static Settings Load()
        {
            try
            {
                string p = FilePath;
                if (File.Exists(p))
                {
                    var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p), Json);
                    if (s != null)
                    {
                        s.EdgePercent = Math.Max(2, Math.Min(30, s.EdgePercent));
                        s.Sensitivity = Math.Max(0.5, Math.Min(2.5, s.Sensitivity));
                        return s;
                    }
                }
            }
            catch (Exception ex) { Log.Write("settings load error: " + ex.Message); }
            return new Settings();
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json)); }
            catch (Exception ex) { Log.Write("settings save error: " + ex.Message); }
            Changed?.Invoke();
        }

        public EdgeAction ActionFor(TouchEngine.Zone zone)
        {
            switch (zone)
            {
                case TouchEngine.Zone.Left: return LeftAction;
                case TouchEngine.Zone.Right: return RightAction;
                default: return BottomAction;
            }
        }
    }

    internal static class Log
    {
        private static readonly object Lock = new object();
        private static string path;
        public static bool Verbose;

        private static string Path_()
        {
            if (path == null)
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeSlide");
                Directory.CreateDirectory(dir);
                path = System.IO.Path.Combine(dir, "log.txt");
                try { if (File.Exists(path) && new FileInfo(path).Length > 200 * 1024) File.Delete(path); } catch { }
            }
            return path;
        }

        public static string FilePath { get { return Path_(); } }

        public static void Write(string msg)
        {
            try
            {
                lock (Lock) File.AppendAllText(Path_(), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }

        public static void Debug(string msg) { if (Verbose) Write(msg); }
    }
}

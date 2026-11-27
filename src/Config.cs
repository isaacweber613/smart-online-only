using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SmartOnlineOnly
{
    public sealed class AppConfig
    {
        public int SmallFileLimitMB { get; set; }
        public int MediumFileLimitMB { get; set; }
        public int MediumKeepHours { get; set; }
        public int LargeKeepHours { get; set; }
        public int CheckIntervalHours { get; set; }
        public bool Enabled { get; set; }
        public HashSet<string> DisabledRoots { get; set; }
        public long TotalFreedBytes { get; set; }
        public string LastRunSummary { get; set; }
        public string LastRunLocalTime { get; set; }

        public AppConfig()
        {
            SmallFileLimitMB = 50;
            MediumFileLimitMB = 500;
            MediumKeepHours = 24;
            LargeKeepHours = 12;
            CheckIntervalHours = 2;
            Enabled = true;
            DisabledRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            TotalFreedBytes = 0;
            LastRunSummary = "Not run yet";
            LastRunLocalTime = "";
        }

        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SmartOnlineOnly");
            }
        }

        public static string ConfigPath { get { return Path.Combine(DataDir, "config.ini"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "activity.log"); } }

        public static AppConfig Load()
        {
            var cfg = new AppConfig();
            try
            {
                if (!File.Exists(ConfigPath)) return cfg;
                foreach (string raw in File.ReadAllLines(ConfigPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string key = line.Substring(0, idx).Trim();
                    string val = line.Substring(idx + 1).Trim();
                    int n;
                    long l;
                    bool b;
                    switch (key)
                    {
                        case "SmallFileLimitMB":
                            if (int.TryParse(val, out n) && n >= 1 && n <= 10000) cfg.SmallFileLimitMB = n;
                            break;
                        case "MediumFileLimitMB":
                            if (int.TryParse(val, out n) && n >= 10 && n <= 50000) cfg.MediumFileLimitMB = n;
                            break;
                        case "MediumKeepHours":
                            if (int.TryParse(val, out n) && n >= 1 && n <= 8760) cfg.MediumKeepHours = n;
                            break;
                        case "LargeKeepHours":
                            if (int.TryParse(val, out n) && n >= 1 && n <= 8760) cfg.LargeKeepHours = n;
                            break;
                        case "CheckIntervalHours":
                            if (int.TryParse(val, out n) && n >= 1 && n <= 168) cfg.CheckIntervalHours = n;
                            break;
                        case "Enabled":
                            if (bool.TryParse(val, out b)) cfg.Enabled = b;
                            break;
                        case "DisabledRoots":
                            cfg.DisabledRoots.Clear();
                            foreach (string p in val.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                                cfg.DisabledRoots.Add(p.Trim());
                            break;
                        case "TotalFreedBytes":
                            if (long.TryParse(val, out l) && l >= 0) cfg.TotalFreedBytes = l;
                            break;
                        case "LastRunSummary":
                            cfg.LastRunSummary = val;
                            break;
                        case "LastRunLocalTime":
                            cfg.LastRunLocalTime = val;
                            break;
                    }
                }
                if (cfg.MediumFileLimitMB < cfg.SmallFileLimitMB)
                    cfg.MediumFileLimitMB = cfg.SmallFileLimitMB;
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            Directory.CreateDirectory(DataDir);
            var lines = new List<string>
            {
                "# Smart Online-Only configuration",
                "SmallFileLimitMB=" + SmallFileLimitMB,
                "MediumFileLimitMB=" + MediumFileLimitMB,
                "MediumKeepHours=" + MediumKeepHours,
                "LargeKeepHours=" + LargeKeepHours,
                "CheckIntervalHours=" + CheckIntervalHours,
                "Enabled=" + Enabled,
                "DisabledRoots=" + string.Join("|", DisabledRoots.ToArray()),
                "TotalFreedBytes=" + TotalFreedBytes,
                "LastRunSummary=" + (LastRunSummary ?? ""),
                "LastRunLocalTime=" + (LastRunLocalTime ?? "")
            };
            File.WriteAllLines(ConfigPath, lines.ToArray());
        }

        public static void AppendLog(string message)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                var lines = File.Exists(LogPath)
                    ? new List<string>(File.ReadAllLines(LogPath))
                    : new List<string>();
                lines.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + message);
                if (lines.Count > 300) lines.RemoveRange(0, lines.Count - 300);
                File.WriteAllLines(LogPath, lines.ToArray());
            }
            catch { }
        }
    }
}

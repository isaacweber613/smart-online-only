using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace SmartOnlineOnly
{
    public static class Installer
    {
        public const string AppName = "Smart Online-Only";
        public const string AppVersion = "1.0.0";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SmartOnlineOnly";
        private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SmartOnlineOnly";

        public static string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "SmartOnlineOnly");
            }
        }

        public static string InstalledExePath
        {
            get { return Path.Combine(InstallDir, "SmartOnlineOnly.exe"); }
        }

        public static string CurrentExePath
        {
            get { return Process.GetCurrentProcess().MainModule.FileName; }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    if (key == null) return false;
                    object v = key.GetValue(RunValueName);
                    return v != null && !string.IsNullOrEmpty(v.ToString());
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable)
        {
            if (enable)
            {
                string targetExe = EnsureInstalledCopy();
                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    key.SetValue(RunValueName, "\"" + targetExe + "\" --background");
                }
                RegisterUninstallEntry(targetExe);
            }
            else
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key != null) key.DeleteValue(RunValueName, false);
                }
            }
        }

        public static string EnsureInstalledCopy()
        {
            string cur = CurrentExePath;
            string dest = InstalledExePath;
            if (string.Equals(Path.GetFullPath(cur), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                return dest;

            Directory.CreateDirectory(InstallDir);
            File.Copy(cur, dest, true);
            return dest;
        }

        private static void RegisterUninstallEntry(string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
                {
                    key.SetValue("DisplayName", AppName);
                    key.SetValue("DisplayVersion", AppVersion);
                    key.SetValue("Publisher", "Isaac Weber");
                    key.SetValue("DisplayIcon", exePath);
                    key.SetValue("InstallLocation", InstallDir);
                    key.SetValue("UninstallString", "\"" + exePath + "\" --uninstall");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static void UninstallSelf()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    if (key != null) key.DeleteValue(RunValueName, false);
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, false);
            }
            catch { }

            try
            {
                if (Directory.Exists(AppConfig.DataDir))
                    Directory.Delete(AppConfig.DataDir, true);
            }
            catch { }

            try
            {
                string targetDir = InstallDir;
                if (Directory.Exists(targetDir))
                {
                    // Remove only the fixed per-user install folder after process exits
                    var psi = new ProcessStartInfo
                    {
                        FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                        Arguments = "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + targetDir + "\"",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    Process.Start(psi);
                }
            }
            catch { }
        }
    }
}

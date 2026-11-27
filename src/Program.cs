using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SmartOnlineOnly
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
            catch { try { SetProcessDPIAware(); } catch { } }

            bool startBackground = args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));
            bool runOnce = args.Any(a => a.Equals("--run-once", StringComparison.OrdinalIgnoreCase));
            bool dryRun = args.Any(a => a.Equals("--dry-run", StringComparison.OrdinalIgnoreCase));
            bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));

            string screenshotPath = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals("--screenshot", StringComparison.OrdinalIgnoreCase))
                    screenshotPath = args[i + 1];
            }

            if (uninstall)
            {
                var confirm = MessageBox.Show(
                    "Remove Smart Online-Only from startup and delete its settings?\n\nYour cloud files and folders will NOT be touched.",
                    "Uninstall Smart Online-Only",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm == DialogResult.Yes)
                {
                    Installer.UninstallSelf();
                    MessageBox.Show("Smart Online-Only has been uninstalled.", "Uninstall Complete",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }

            if (runOnce || dryRun)
            {
                var cfg = AppConfig.Load();
                var report = OffloadEngine.Execute(cfg, dryRun, null);
                string summary = string.Format(
                    "Mode={0} | Roots={1} | Local={2} | Eligible={3} ({4}) | Offloaded={5} ({6}) | Failed={7}",
                    dryRun ? "DryRun" : "RunOnce",
                    report.Roots.Count,
                    OffloadEngine.FormatBytes(report.TotalLocalBytes),
                    report.TotalEligibleCount,
                    OffloadEngine.FormatBytes(report.TotalEligibleBytes),
                    report.TotalEvictedCount,
                    OffloadEngine.FormatBytes(report.TotalEvictedBytes),
                    report.TotalFailedCount);
                AppConfig.AppendLog(summary);
                string outFile = null;
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i].Equals("--out", StringComparison.OrdinalIgnoreCase)) outFile = args[i + 1];
                if (!string.IsNullOrEmpty(outFile))
                    File.WriteAllText(outFile, summary + Environment.NewLine);
                return report.TotalFailedCount > 0 ? 2 : 0;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\SmartOnlineOnly_SingleInstance", out createdNew))
            {
                if (!createdNew && string.IsNullOrEmpty(screenshotPath))
                {
                    if (!startBackground)
                    {
                        MessageBox.Show(
                            "Smart Online-Only is already running in the system tray (near the clock).",
                            Installer.AppName,
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(startBackground, screenshotPath));
                return 0;
            }
        }
    }
}

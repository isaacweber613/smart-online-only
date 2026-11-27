using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SmartOnlineOnly
{
    public sealed class RootScanResult
    {
        public SyncRootInfo Root { get; set; }
        public bool Enabled { get; set; }
        public bool ProviderRunning { get; set; }
        public int LocalFileCount { get; set; }
        public long LocalBytes { get; set; }
        public int SmallKeptCount { get; set; }
        public long SmallKeptBytes { get; set; }
        public int RecentKeptCount { get; set; }
        public long RecentKeptBytes { get; set; }
        public int PinnedKeptCount { get; set; }
        public int UnsyncedSkippedCount { get; set; }
        public List<string> EligiblePaths { get; set; }
        public long EligibleBytes { get; set; }
        public int EvictedCount { get; set; }
        public long EvictedBytes { get; set; }
        public int FailedCount { get; set; }

        public RootScanResult()
        {
            EligiblePaths = new List<string>();
        }
    }

    public sealed class RunReport
    {
        public bool DryRun { get; set; }
        public DateTime CompletedLocal { get; set; }
        public List<RootScanResult> Roots { get; set; }
        public long TotalLocalBytes { get; set; }
        public long TotalEligibleBytes { get; set; }
        public int TotalEligibleCount { get; set; }
        public long TotalEvictedBytes { get; set; }
        public int TotalEvictedCount { get; set; }
        public int TotalFailedCount { get; set; }

        public RunReport()
        {
            Roots = new List<RootScanResult>();
        }
    }

    public static class OffloadEngine
    {
        private const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003;
        private const uint IO_REPARSE_TAG_SYMLINK = 0xA000000C;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0; // reparse tag when FILE_ATTRIBUTE_REPARSE_POINT is set
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATA lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        private static bool IsSymlinkOrJunction(string dirPath)
        {
            WIN32_FIND_DATA data;
            IntPtr h = FindFirstFileW(dirPath.TrimEnd('\\'), out data);
            if (h == new IntPtr(-1)) return false;
            FindClose(h);
            return data.dwReserved0 == IO_REPARSE_TAG_MOUNT_POINT || data.dwReserved0 == IO_REPARSE_TAG_SYMLINK;
        }

        public static RunReport Execute(AppConfig cfg, bool dryRun, Action<string> onProgress)
        {
            var report = new RunReport
            {
                DryRun = dryRun,
                CompletedLocal = DateTime.Now
            };

            var roots = CloudInterop.DiscoverSyncRoots();
            long smallBytes = (long)cfg.SmallFileLimitMB * 1024L * 1024L;
            long mediumBytes = (long)Math.Max(cfg.SmallFileLimitMB, cfg.MediumFileLimitMB) * 1024L * 1024L;
            DateTime nowUtc = DateTime.UtcNow;

            foreach (var root in roots)
            {
                bool enabled = !cfg.DisabledRoots.Contains(root.LocalPath);
                bool running = CloudInterop.IsProviderRunning(root.Kind);
                var rr = new RootScanResult
                {
                    Root = root,
                    Enabled = enabled,
                    ProviderRunning = running
                };

                if (onProgress != null) onProgress("Scanning " + root.DisplayName + "...");
                ScanRoot(root.LocalPath, smallBytes, mediumBytes, cfg.MediumKeepHours, cfg.LargeKeepHours, nowUtc, rr);

                report.TotalLocalBytes += rr.LocalBytes;
                if (enabled)
                {
                    report.TotalEligibleBytes += rr.EligibleBytes;
                    report.TotalEligibleCount += rr.EligiblePaths.Count;
                }

                if (!dryRun && enabled && running && rr.EligiblePaths.Count > 0)
                {
                    if (onProgress != null)
                        onProgress(string.Format("Offloading {0} files ({1}) from {2}...",
                            rr.EligiblePaths.Count, FormatBytes(rr.EligibleBytes), root.DisplayName));

                    int evicted = 0;
                    int failed = 0;

                    if (root.Kind == CloudProviderKind.Dropbox && root.EvictCommandClsid.HasValue)
                    {
                        Guid clsid = root.EvictCommandClsid.Value;
                        var pathsCopy = new List<string>(rr.EligiblePaths);
                        Exception staEx = null;
                        var staThread = new Thread(() =>
                        {
                            try
                            {
                                evicted = CloudInterop.EvictDropboxFiles(clsid, pathsCopy, 15, out failed);
                            }
                            catch (Exception ex) { staEx = ex; }
                        });
                        staThread.SetApartmentState(ApartmentState.STA);
                        staThread.Start();
                        staThread.Join();
                        if (staEx != null)
                        {
                            AppConfig.AppendLog("ERROR evicting " + root.DisplayName + ": " + staEx.Message);
                            failed = pathsCopy.Count - evicted;
                        }
                    }
                    else
                    {
                        foreach (string path in rr.EligiblePaths)
                        {
                            if (CloudInterop.SetUnpinnedNative(path)) evicted++;
                            else failed++;
                        }
                    }

                    rr.EvictedCount = evicted;
                    rr.FailedCount = failed;
                    if (rr.EligiblePaths.Count > 0)
                    {
                        double ratio = (double)evicted / rr.EligiblePaths.Count;
                        rr.EvictedBytes = (long)(rr.EligibleBytes * ratio);
                    }
                    report.TotalEvictedCount += rr.EvictedCount;
                    report.TotalEvictedBytes += rr.EvictedBytes;
                    report.TotalFailedCount += rr.FailedCount;
                }

                report.Roots.Add(rr);
            }

            report.CompletedLocal = DateTime.Now;
            if (!dryRun)
            {
                cfg.TotalFreedBytes += report.TotalEvictedBytes;
                cfg.LastRunLocalTime = report.CompletedLocal.ToString("yyyy-MM-dd h:mm tt");
                cfg.LastRunSummary = report.TotalEvictedCount > 0
                    ? string.Format("Offloaded {0} files ({1})", report.TotalEvictedCount, FormatBytes(report.TotalEvictedBytes))
                    : "All clear (nothing ready to offload)";
                cfg.Save();
                AppConfig.AppendLog(string.Format(
                    "RUN: roots={0} local={1} offloaded={2} ({3}) failed={4}",
                    report.Roots.Count, FormatBytes(report.TotalLocalBytes),
                    report.TotalEvictedCount, FormatBytes(report.TotalEvictedBytes), report.TotalFailedCount));
            }

            return report;
        }

        private static void ScanRoot(
            string rootPath, long smallBytes, long mediumBytes,
            double mediumKeepHours, double largeKeepHours,
            DateTime nowUtc, RootScanResult rr)
        {
            var stack = new Stack<string>();
            stack.Push(rootPath);

            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(dir);
                    foreach (FileInfo fi in di.EnumerateFiles())
                    {
                        long onDisk = CloudInterop.GetOnDiskBytes(fi.FullName);
                        if (onDisk <= 0) continue;

                        rr.LocalFileCount++;
                        rr.LocalBytes += onDisk;

                        int pin, inSync;
                        if (!CloudInterop.TryGetPlaceholderState(fi.FullName, out pin, out inSync))
                        {
                            rr.UnsyncedSkippedCount++;
                            continue;
                        }
                        if (pin == 1)
                        {
                            rr.PinnedKeptCount++;
                            continue;
                        }
                        if (inSync != 1)
                        {
                            rr.UnsyncedSkippedCount++;
                            continue;
                        }

                        if (onDisk < smallBytes)
                        {
                            rr.SmallKeptCount++;
                            rr.SmallKeptBytes += onDisk;
                            continue;
                        }

                        DateTime lastTouch = fi.LastWriteTimeUtc > fi.LastAccessTimeUtc
                            ? fi.LastWriteTimeUtc
                            : fi.LastAccessTimeUtc;
                        double ageHours = (nowUtc - lastTouch).TotalHours;
                        double requiredHours = (onDisk >= mediumBytes) ? largeKeepHours : mediumKeepHours;

                        if (ageHours >= requiredHours)
                        {
                            rr.EligiblePaths.Add(fi.FullName);
                            rr.EligibleBytes += onDisk;
                        }
                        else
                        {
                            rr.RecentKeptCount++;
                            rr.RecentKeptBytes += onDisk;
                        }
                    }

                    foreach (DirectoryInfo sub in di.EnumerateDirectories())
                    {
                        string name = sub.Name;
                        if (string.Equals(name, ".dropbox.cache", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0 && IsSymlinkOrJunction(sub.FullName))
                            continue;

                        stack.Push(sub.FullName);
                    }
                }
                catch { }
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            const double KB = 1024.0;
            const double MB = KB * 1024.0;
            const double GB = MB * 1024.0;
            const double TB = GB * 1024.0;
            if (bytes >= TB) return (bytes / TB).ToString("0.00") + " TB";
            if (bytes >= GB) return (bytes / GB).ToString("0.00") + " GB";
            if (bytes >= MB) return (bytes / MB).ToString("0.0") + " MB";
            if (bytes >= KB) return (bytes / KB).ToString("0") + " KB";
            return bytes + " B";
        }
    }
}

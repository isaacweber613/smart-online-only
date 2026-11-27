using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace SmartOnlineOnly
{
    public enum CloudProviderKind
    {
        Dropbox,
        OneDrive,
        OtherCfApi
    }

    public sealed class SyncRootInfo
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string LocalPath { get; set; }
        public CloudProviderKind Kind { get; set; }
        public Guid? EvictCommandClsid { get; set; }
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    internal interface IShellItem { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
    internal interface IShellItemArray { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9")]
    internal interface IExplorerCommand
    {
        [PreserveSig] int GetTitle(IShellItemArray psiItemArray, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
        [PreserveSig] int GetIcon(IShellItemArray psiItemArray, [MarshalAs(UnmanagedType.LPWStr)] out string ppszIcon);
        [PreserveSig] int GetToolTip(IShellItemArray psiItemArray, [MarshalAs(UnmanagedType.LPWStr)] out string ppszInfotip);
        [PreserveSig] int GetCanonicalName(out Guid pguidCommandName);
        [PreserveSig] int GetState(IShellItemArray psiItemArray, bool fOkToBeSlow, out uint pCmdState);
        [PreserveSig] int Invoke(IShellItemArray psiItemArray, IntPtr pbc);
        [PreserveSig] int GetFlags(out uint pFlags);
        [PreserveSig] int EnumSubCommands(out IntPtr ppEnum);
    }

    public static class CloudInterop
    {
        private static readonly Guid DefaultDropboxEvictClsid = new Guid("0430E2DE-632B-4AD1-8F62-A53D61AE9C63");
        private static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        private static readonly Guid IID_IShellItemArray = new Guid("b63ea76d-1f85-456f-a19c-48159efa858b");

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetCompressedFileSizeW(string lpFileName, out uint lpFileSizeHigh);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFileW(
            string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition,
            uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("cldapi.dll", SetLastError = true)]
        private static extern int CfGetPlaceholderInfo(
            SafeFileHandle FileHandle, int InfoClass,
            IntPtr InfoBuffer, uint InfoBufferLength, out uint ReturnedLength);

        [DllImport("cldapi.dll", SetLastError = true)]
        private static extern int CfSetPinState(
            SafeFileHandle FileHandle, int PinState, int PinFlags, IntPtr Overlapped);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll")]
        private static extern int SHCreateShellItemArrayFromIDLists(uint cidl, IntPtr[] rgpidl, out IShellItemArray ppsiItemArray);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IShellItem ppv);

        [DllImport("shell32.dll")]
        private static extern int SHCreateShellItemArrayFromShellItem(IShellItem psi, ref Guid riid, out IShellItemArray ppv);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        [StructLayout(LayoutKind.Sequential)]
        private struct CF_PLACEHOLDER_BASIC_INFO
        {
            public int PinState;
            public int InSyncState;
        }

        public static long GetOnDiskBytes(string path)
        {
            uint high;
            uint low = GetCompressedFileSizeW(path, out high);
            if (low == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0) return -1;
            return ((long)high << 32) | low;
        }

        public static bool TryGetPlaceholderState(string path, out int pinState, out int inSyncState)
        {
            pinState = -1;
            inSyncState = -1;
            // FILE_READ_ATTRIBUTES (0x80), share all (7), OPEN_EXISTING (3), FILE_FLAG_OPEN_NO_RECALL (0x00100000)
            using (var h = CreateFileW(path, 0x80, 7, IntPtr.Zero, 3, 0x00100000, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                IntPtr buf = Marshal.AllocHGlobal(4096);
                try
                {
                    uint retLen;
                    int hr = CfGetPlaceholderInfo(h, 0, buf, 4096, out retLen);
                    if (hr != 0) return false;
                    var info = (CF_PLACEHOLDER_BASIC_INFO)Marshal.PtrToStructure(buf, typeof(CF_PLACEHOLDER_BASIC_INFO));
                    pinState = info.PinState;
                    inSyncState = info.InSyncState;
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }

        public static bool SetUnpinnedNative(string path)
        {
            // FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | SYNCHRONIZE = 0x00100180
            using (var h = CreateFileW(path, 0x00100180, 7, IntPtr.Zero, 3, 0x00100000, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                // CF_PIN_STATE_UNPINNED = 2
                int hr = CfSetPinState(h, 2, 0, IntPtr.Zero);
                return hr == 0;
            }
        }

        public static List<SyncRootInfo> DiscoverSyncRoots()
        {
            var results = new List<SyncRootInfo>();
            string currentSid = WindowsIdentity.GetCurrent().User.Value;
            Guid? discoveredDropboxEvict = DiscoverDropboxEvictClsid();

            try
            {
                using (var baseKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager"))
                {
                    if (baseKey == null) return results;
                    foreach (string subName in baseKey.GetSubKeyNames())
                    {
                        using (var rootKey = baseKey.OpenSubKey(subName))
                        {
                            if (rootKey == null) continue;
                            using (var userRoots = rootKey.OpenSubKey("UserSyncRoots"))
                            {
                                if (userRoots == null) continue;
                                object rawPath = userRoots.GetValue(currentSid);
                                if (rawPath == null) continue;
                                string localPath = rawPath.ToString().Trim();
                                if (string.IsNullOrEmpty(localPath) || !Directory.Exists(localPath)) continue;

                                string display = (rootKey.GetValue("DisplayNameResource") ?? "").ToString().Trim();
                                if (string.IsNullOrEmpty(display) || display.StartsWith("@"))
                                    display = Path.GetFileName(localPath.TrimEnd('\\'));

                                CloudProviderKind kind = CloudProviderKind.OtherCfApi;
                                Guid? evictClsid = null;
                                if (subName.StartsWith("Dropbox!", StringComparison.OrdinalIgnoreCase))
                                {
                                    kind = CloudProviderKind.Dropbox;
                                    evictClsid = discoveredDropboxEvict ?? DefaultDropboxEvictClsid;
                                }
                                else if (subName.StartsWith("OneDrive!", StringComparison.OrdinalIgnoreCase))
                                {
                                    kind = CloudProviderKind.OneDrive;
                                }

                                results.Add(new SyncRootInfo
                                {
                                    Id = subName,
                                    DisplayName = display,
                                    LocalPath = localPath,
                                    Kind = kind,
                                    EvictCommandClsid = evictClsid
                                });
                            }
                        }
                    }
                }
            }
            catch { }

            return results;
        }

        private static Guid? DiscoverDropboxEvictClsid()
        {
            try
            {
                string winApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
                if (!Directory.Exists(winApps)) return null;
                foreach (string dir in Directory.GetDirectories(winApps, "DropboxInc.Dropbox_*"))
                {
                    string manifest = Path.Combine(dir, "AppxManifest.xml");
                    if (!File.Exists(manifest)) continue;
                    string xml = File.ReadAllText(manifest);
                    var m = Regex.Match(xml, @"Id=""Dropbox\d*EvictCommand\d*""\s+Clsid=""([0-9A-Fa-f\-]+)""");
                    Guid g;
                    if (m.Success && Guid.TryParse(m.Groups[1].Value, out g)) return g;
                }
            }
            catch { }
            return null;
        }

        public static bool IsProviderRunning(CloudProviderKind kind)
        {
            if (kind == CloudProviderKind.Dropbox)
                return Process.GetProcessesByName("Dropbox").Length > 0;
            if (kind == CloudProviderKind.OneDrive)
                return Process.GetProcessesByName("OneDrive").Length > 0;
            return true;
        }

        public static int EvictDropboxFiles(Guid evictClsid, List<string> paths, int batchSize, out int failedCount)
        {
            int evicted = 0;
            failedCount = 0;
            if (paths.Count == 0) return 0;

            Type t = Type.GetTypeFromCLSID(evictClsid);
            var cmd = (IExplorerCommand)Activator.CreateInstance(t);

            for (int i = 0; i < paths.Count; i += batchSize)
            {
                int count = Math.Min(batchSize, paths.Count - i);
                var batch = paths.GetRange(i, count);
                if (EvictBatch(cmd, batch))
                {
                    evicted += batch.Count;
                }
                else
                {
                    foreach (string file in batch)
                    {
                        if (EvictSingle(cmd, file)) evicted++;
                        else failedCount++;
                    }
                }
                System.Threading.Thread.Sleep(200);
            }
            return evicted;
        }

        private static bool EvictBatch(IExplorerCommand cmd, List<string> paths)
        {
            var pidls = new List<IntPtr>(paths.Count);
            try
            {
                foreach (string p in paths)
                {
                    IntPtr pidl;
                    uint sfgao;
                    if (SHParseDisplayName(p, IntPtr.Zero, out pidl, 0, out sfgao) == 0 && pidl != IntPtr.Zero)
                        pidls.Add(pidl);
                }
                if (pidls.Count == 0) return false;
                IShellItemArray arr;
                if (SHCreateShellItemArrayFromIDLists((uint)pidls.Count, pidls.ToArray(), out arr) != 0 || arr == null)
                    return false;
                uint state;
                if (cmd.GetState(arr, true, out state) != 0 || state != 0)
                    return false;
                return cmd.Invoke(arr, IntPtr.Zero) == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                foreach (IntPtr pidl in pidls) CoTaskMemFree(pidl);
            }
        }

        private static bool EvictSingle(IExplorerCommand cmd, string path)
        {
            try
            {
                Guid gItem = IID_IShellItem;
                Guid gArr = IID_IShellItemArray;
                IShellItem item;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref gItem, out item) != 0 || item == null)
                    return false;
                IShellItemArray arr;
                if (SHCreateShellItemArrayFromShellItem(item, ref gArr, out arr) != 0 || arr == null)
                    return false;
                uint state;
                if (cmd.GetState(arr, true, out state) != 0 || state != 0)
                    return false;
                return cmd.Invoke(arr, IntPtr.Zero) == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}

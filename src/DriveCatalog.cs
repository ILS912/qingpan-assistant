using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QingPan
{
    /// <summary>
    /// Discovers the local disks that can actually be scanned right now. The list is
    /// built from the machine at runtime; no drive letters are hard-coded.
    /// </summary>
    public static class DriveCatalog
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeNameForVolumeMountPoint(string volumeMountPoint,
            StringBuilder volumeName, int bufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeInformation(string rootPathName,
            StringBuilder volumeName, int volumeNameSize, out uint volumeSerialNumber,
            out uint maximumComponentLength, out uint fileSystemFlags,
            StringBuilder fileSystemName, int fileSystemNameSize);

        public static List<DriveSnapshot> GetAvailableDrives()
        {
            List<DriveSnapshot> result = new List<DriveSnapshot>();
            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                return result;
            }

            string systemRoot = GetSystemDriveRoot();
            foreach (DriveInfo info in drives)
            {
                if (info == null) continue;
                try
                {
                    if (!info.IsReady) continue;
                    if (!IsSelectableDriveType(info.DriveType)) continue;

                    DriveSnapshot snapshot = new DriveSnapshot();
                    snapshot.Root = info.RootDirectory.FullName;
                    snapshot.Name = snapshot.Root.TrimEnd('\\').ToUpperInvariant();
                    snapshot.Exists = true;
                    snapshot.Kind = info.DriveType;
                    snapshot.TotalBytes = info.TotalSize;
                    snapshot.FreeBytes = info.AvailableFreeSpace;
                    try { snapshot.VolumeLabel = info.VolumeLabel ?? string.Empty; }
                    catch { snapshot.VolumeLabel = string.Empty; }
                    try { snapshot.FileSystem = info.DriveFormat ?? string.Empty; }
                    catch { snapshot.FileSystem = string.Empty; }
                    snapshot.VolumeIdentity = GetVolumeIdentity(snapshot.Root);
                    snapshot.IsSystem = SameRoot(snapshot.Root, systemRoot);
                    result.Add(snapshot);
                }
                catch
                {
                    // A disk can disappear or become locked while it is being inspected.
                    // Keep enumerating the remaining disks.
                }
            }

            result.Sort(delegate(DriveSnapshot left, DriveSnapshot right)
            {
                return string.Compare(left.Root, right.Root, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static bool IsSelectableDriveType(DriveType type)
        {
            return type == DriveType.Fixed
                || type == DriveType.Removable
                || type == DriveType.Ram;
        }

        /// <summary>
        /// Produces the same snapshot shape for a real drive root or for the guarded
        /// sandbox directory used by development tests.
        /// </summary>
        public static DriveSnapshot CreateSnapshot(string root, bool isSandbox)
        {
            if (string.IsNullOrEmpty(root)) return null;
            try
            {
                string full = Path.GetFullPath(root);
                DriveSnapshot snapshot = new DriveSnapshot();
                snapshot.Root = full;
                snapshot.IsSandbox = isSandbox;
                if (isSandbox)
                {
                    snapshot.Name = "沙盒";
                }
                else if (full.Length == 3 && full[1] == ':')
                {
                    snapshot.Name = full.Substring(0, 2).ToUpperInvariant();
                }
                else
                {
                    snapshot.Name = full.TrimEnd('\\');
                }
                snapshot.Exists = Directory.Exists(full);
                snapshot.VolumeIdentity = GetVolumeIdentity(full);
                if (snapshot.Exists)
                {
                    try
                    {
                        string volumeRoot = Path.GetPathRoot(full);
                        if (!string.IsNullOrEmpty(volumeRoot))
                        {
                            DriveInfo info = new DriveInfo(volumeRoot);
                            if (info.IsReady)
                            {
                                snapshot.Kind = info.DriveType;
                                snapshot.TotalBytes = info.TotalSize;
                                snapshot.FreeBytes = info.AvailableFreeSpace;
                                try { snapshot.VolumeLabel = info.VolumeLabel ?? string.Empty; }
                                catch { snapshot.VolumeLabel = string.Empty; }
                                try { snapshot.FileSystem = info.DriveFormat ?? string.Empty; }
                                catch { snapshot.FileSystem = string.Empty; }
                            }
                        }
                    }
                    catch
                    {
                        // Capacity and labels are informational only.
                    }
                }
                snapshot.IsSystem = !isSandbox && SameRoot(full, GetSystemDriveRoot());
                return snapshot;
            }
            catch
            {
                return null;
            }
        }

        public static string GetScopeDisplayName(ScanEnvironment environment)
        {
            if (environment == null || environment.DriveRoots == null || environment.DriveRoots.Count == 0)
            {
                return "所选磁盘";
            }
            if (environment.IsSandbox) return "沙盒";
            if (environment.DriveRoots.Count != 1) return "所选磁盘";
            string root = environment.DriveRoots[0];
            if (!string.IsNullOrEmpty(root) && root.Length >= 2 && root[1] == ':')
            {
                return root.Substring(0, 2).ToUpperInvariant();
            }
            return root;
        }

        public static string GetSystemDriveRoot()
        {
            try
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(windows))
                {
                    string root = Path.GetPathRoot(Path.GetFullPath(windows));
                    if (!string.IsNullOrEmpty(root)) return root;
                }
            }
            catch { }
            try
            {
                string system = Environment.SystemDirectory;
                if (!string.IsNullOrEmpty(system))
                {
                    string root = Path.GetPathRoot(Path.GetFullPath(system));
                    if (!string.IsNullOrEmpty(root)) return root;
                }
            }
            catch { }
            return string.Empty;
        }

        /// <summary>
        /// A stable identifier for the volume currently exposed at the path's drive
        /// letter. A volume GUID path is preferred; for drive mappings such as subst
        /// the volume serial number is used instead. The identity is captured when
        /// the user chooses a disk and rechecked before scanning and deletion.
        /// </summary>
        public static string GetVolumeIdentity(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return string.Empty;
                string full = Path.GetFullPath(path);
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root) || root.Length < 3 || root[1] != ':') return string.Empty;
                if (!root.EndsWith("\\", StringComparison.Ordinal)) root += "\\";

                StringBuilder guid = new StringBuilder(300);
                if (GetVolumeNameForVolumeMountPoint(root, guid, guid.Capacity))
                {
                    return "guid:" + guid.ToString().ToUpperInvariant();
                }

                StringBuilder label = new StringBuilder(261);
                StringBuilder fileSystem = new StringBuilder(261);
                uint serial;
                uint maximumComponentLength;
                uint fileSystemFlags;
                if (GetVolumeInformation(root, label, label.Capacity, out serial,
                    out maximumComponentLength, out fileSystemFlags, fileSystem, fileSystem.Capacity))
                {
                    return "serial:" + serial.ToString("X8", CultureInfo.InvariantCulture);
                }
            }
            catch
            {
                // The caller treats an empty identity as "cannot verify" and does not delete.
            }
            return string.Empty;
        }

        public static bool VolumeMatches(string path, string expectedIdentity)
        {
            if (string.IsNullOrEmpty(expectedIdentity)) return false;
            string current = GetVolumeIdentity(path);
            return current.Length > 0 && string.Equals(current, expectedIdentity, StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameRoot(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            try
            {
                string a = Path.GetFullPath(left).TrimEnd('\\');
                string b = Path.GetFullPath(right).TrimEnd('\\');
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace QingPan
{
    public static class ScanEnvironmentFactory
    {
        public static ScanEnvironment CreateDefault()
        {
            ScanEnvironment env = new ScanEnvironment();
            string windowsDir = SafeGetFolder(Environment.SpecialFolder.Windows, null);
            if (string.IsNullOrEmpty(windowsDir))
            {
                try
                {
                    string systemDir = Environment.SystemDirectory;
                    windowsDir = string.IsNullOrEmpty(systemDir) ? null : Path.GetDirectoryName(systemDir);
                }
                catch { }
            }
            string systemRoot = DriveCatalog.GetSystemDriveRoot();
            try
            {
                if (!string.IsNullOrEmpty(windowsDir)) systemRoot = Path.GetPathRoot(Path.GetFullPath(windowsDir));
            }
            catch { }
            if (string.IsNullOrEmpty(systemRoot))
            {
                try { systemRoot = Path.GetPathRoot(Path.GetFullPath(Environment.CurrentDirectory)); }
                catch { systemRoot = string.Empty; }
            }

            string userProfile = SafeGetFolder(Environment.SpecialFolder.UserProfile, null);
            if (string.IsNullOrEmpty(userProfile))
            {
                try { userProfile = Path.Combine(systemRoot, "Users", Environment.UserName); }
                catch { userProfile = Path.Combine(systemRoot, "Users"); }
            }
            env.UserProfile = userProfile;
            env.WindowsDir = windowsDir ?? Path.Combine(systemRoot, "Windows");
            string local = SafeGetFolder(Environment.SpecialFolder.LocalApplicationData, null);
            env.LocalAppData = string.IsNullOrEmpty(local) ? Path.Combine(userProfile, "AppData", "Local") : local;
            string roaming = SafeGetFolder(Environment.SpecialFolder.ApplicationData, null);
            env.RoamingAppData = string.IsNullOrEmpty(roaming) ? Path.Combine(userProfile, "AppData", "Roaming") : roaming;
            string programData = SafeGetFolder(Environment.SpecialFolder.CommonApplicationData, null);
            env.ProgramData = string.IsNullOrEmpty(programData) ? Path.Combine(systemRoot, "ProgramData") : programData;
            env.DownloadsDir = ResolveDownloadsDirectory(env.UserProfile);
            env.AppDataDir = Path.Combine(env.LocalAppData, "QingPanAssistant");
            foreach (DriveSnapshot drive in DriveCatalog.GetAvailableDrives())
            {
                env.DriveRoots.Add(drive.Root);
            }
            if (env.DriveRoots.Count == 0 && PathSafety.IsAllowedDriveRoot(systemRoot))
            {
                env.DriveRoots.Add(systemRoot);
            }
            env.IsSandbox = false;
            return env;
        }

        private static string SafeGetFolder(Environment.SpecialFolder folder, string fallback)
        {
            try
            {
                string value = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(value) && Path.IsPathRooted(value)) return value;
            }
            catch
            {
                // Some launchers provide a stripped environment; fall back to a derived path.
            }
            return fallback;
        }

        private static string ResolveDownloadsDirectory(string userProfile)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    if (key != null)
                    {
                        string value = key.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                        if (!string.IsNullOrEmpty(value))
                        {
                            value = Environment.ExpandEnvironmentVariables(value);
                            if (Directory.Exists(value)) return value;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to the standard location below.
            }
            return Path.Combine(userProfile, "Downloads");
        }

        /// <summary>
        /// A guarded test mode used for end-to-end UI checks. It only accepts a folder
        /// that explicitly contains the marker file .qingpan-sandbox.
        /// </summary>
        public static bool TryCreateSandbox(string root, out ScanEnvironment env, out string error)
        {
            env = null;
            error = null;
            try
            {
                string full = Path.GetFullPath(root);
                if (!Directory.Exists(full))
                {
                    error = "沙盒目录不存在。";
                    return false;
                }
                if (!PathSafety.IsOnAllowedDrive(full))
                {
                    error = "沙盒必须位于本机可用的本地磁盘。";
                    return false;
                }
                if (!File.Exists(Path.Combine(full, ".qingpan-sandbox")))
                {
                    error = "目录中没有 .qingpan-sandbox 标记文件，已拒绝使用测试模式。";
                    return false;
                }

                env = new ScanEnvironment();
                env.IsSandbox = true;
                env.UserProfile = Path.Combine(full, "Profile");
                env.LocalAppData = Path.Combine(env.UserProfile, "AppData", "Local");
                env.RoamingAppData = Path.Combine(env.UserProfile, "AppData", "Roaming");
                env.ProgramData = Path.Combine(full, "ProgramData");
                env.WindowsDir = Path.Combine(full, "Windows");
                env.DownloadsDir = Path.Combine(env.UserProfile, "Downloads");
                env.AppDataDir = Path.Combine(full, "AppData", "QingPanAssistant");
                env.DriveRoots.Add(full);
                env.SelectedVolumeIdentity = DriveCatalog.GetVolumeIdentity(full);
                env.LargeFileMinBytes = 2L * 1024L * 1024L;
                env.DeepScanTimeBudgetSeconds = 20;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

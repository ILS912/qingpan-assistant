using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace QingPan
{
    public enum RiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public enum RiskFilter
    {
        All = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    public enum DeleteMode
    {
        Recycle = 0,
        Permanent = 1
    }

    public static class RiskInfo
    {
        public static string Name(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low: return "低风险";
                case RiskLevel.Medium: return "中风险";
                default: return "高风险";
            }
        }

        public static string ShortName(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low: return "低";
                case RiskLevel.Medium: return "中";
                default: return "高";
            }
        }

        public static string Explanation(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low:
                    return "低风险：通常是临时文件、浏览器缓存等可自动重新生成的内容。\r\n删除后一般不影响系统和个人数据；仍建议先关闭相关程序。";
                case RiskLevel.Medium:
                    return "中风险：删除后可能需要重新下载、重新更新，或失去可用于排错的资料。\r\n请确认当前不依赖这些文件。";
                default:
                    return "高风险：这些不是系统垃圾，而是体积较大、长期未修改的文件。\r\n删除前请先打开所在位置确认内容，并做好备份。";
            }
        }

        public static string SidebarHint()
        {
            return "风险表示删除后的影响，不是文件好坏。\r\n低：可自动重新生成\r\n中：可能需重新下载或失去排错资料\r\n高：不是垃圾，只是值得先核实的大文件";
        }
    }

    public static class Fmt
    {
        public static string Bytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }
            string format = unit == 0 ? "0" : "0.##";
            return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
        }

        public static string Count(int count)
        {
            return count.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string Capacity(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L * 1024L)
            {
                return (bytes / (1024.0 * 1024.0 * 1024.0 * 1024.0)).ToString("0.##", CultureInfo.InvariantCulture) + " TB";
            }
            if (bytes >= 1024L * 1024L * 1024L)
            {
                return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
            }
            return Bytes(bytes);
        }

        public static string Date(DateTime localTime)
        {
            return localTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string DateAndTime(DateTime localTime)
        {
            return localTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
    }

    public sealed class SuggestionItem
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Reason { get; set; }
        public RiskLevel Risk { get; set; }
        public long Size { get; set; }
        public DateTime LastWriteUtc { get; set; }
        public bool Selected { get; set; }

        public string DriveRoot
        {
            get
            {
                try
                {
                    string root = System.IO.Path.GetPathRoot(Path);
                    return root ?? string.Empty;
                }
                catch
                {
                    return string.Empty;
                }
            }
        }

        public string DriveLabel
        {
            get
            {
                string root = DriveRoot;
                if (root.Length >= 2 && root[1] == ':') return root.Substring(0, 2);
                return root;
            }
        }

        public string DirectoryPath
        {
            get
            {
                try { return System.IO.Path.GetDirectoryName(Path) ?? string.Empty; }
                catch { return string.Empty; }
            }
        }

        public string TooltipText
        {
            get
            {
                return Name + "\r\n"
                    + "位置：" + Path + "\r\n"
                    + "类别：" + Category + "　风险：" + RiskInfo.Name(Risk) + "\r\n"
                    + "大小：" + Fmt.Bytes(Size) + "　修改时间：" + Fmt.DateAndTime(LastWriteUtc.ToLocalTime()) + "\r\n"
                    + "依据：" + Reason + "\r\n\r\n"
                    + "双击可在资源管理器中定位该文件；悬停可查看完整路径与依据。";
            }
        }
    }

    public sealed class DriveSnapshot
    {
        public string Name { get; set; }
        public string Root { get; set; }
        public bool Exists { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public DriveType Kind { get; set; }
        public string VolumeLabel { get; set; }
        public string FileSystem { get; set; }
        public string VolumeIdentity { get; set; }
        public bool IsSystem { get; set; }
        public bool IsSandbox { get; set; }

        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(Name)) return Name;
                if (!string.IsNullOrEmpty(Root)) return Root.TrimEnd('\\');
                return "磁盘";
            }
        }

        public string KindLabel
        {
            get
            {
                if (IsSandbox) return "沙盒测试目录";
                switch (Kind)
                {
                    case DriveType.Fixed: return IsSystem ? "本地磁盘 · 系统盘" : "本地磁盘";
                    case DriveType.Removable: return "可移动磁盘";
                    case DriveType.Ram: return "内存盘";
                    case DriveType.Network: return "网络驱动器";
                    case DriveType.CDRom: return "光驱";
                    default: return "磁盘";
                }
            }
        }

        public string SelectionTitle
        {
            get
            {
                return DisplayLabel + "  ·  " + KindLabel;
            }
        }

        public string AccessibleText
        {
            get
            {
                if (IsSandbox)
                {
                    return "沙盒测试目录，" + Root;
                }
                StringBuilder text = new StringBuilder();
                text.Append(SelectionTitle);
                if (!string.IsNullOrEmpty(VolumeLabel)) text.Append("，卷标 ").Append(VolumeLabel);
                if (TotalBytes > 0)
                {
                    text.Append("，可用 ").Append(Fmt.Bytes(FreeBytes))
                        .Append("，共 ").Append(Fmt.Bytes(TotalBytes));
                }
                if (!string.IsNullOrEmpty(FileSystem)) text.Append("，文件系统 ").Append(FileSystem);
                return text.ToString();
            }
        }

        public override string ToString()
        {
            return AccessibleText;
        }
    }

    public sealed class ScanProgress
    {
        public int Percent { get; set; }
        public string Phase { get; set; }
        public string Detail { get; set; }
        public int FilesChecked { get; set; }
        public bool Indeterminate { get; set; }
    }

    public sealed class ScanOutcome
    {
        public List<SuggestionItem> Items { get; set; }
        public List<DriveSnapshot> Drives { get; set; }
        public List<string> Warnings { get; set; }
        public int FilesChecked { get; set; }
        public int DirectoriesChecked { get; set; }
        public int AccessDenied { get; set; }
        public int TotalCandidates { get; set; }
        public bool WasCancelled { get; set; }
        public bool DeepScanTruncated { get; set; }
        public bool DeepScanRequested { get; set; }
        public TimeSpan Duration { get; set; }
        public string ErrorMessage { get; set; }

        public ScanOutcome()
        {
            Items = new List<SuggestionItem>();
            Drives = new List<DriveSnapshot>();
            Warnings = new List<string>();
        }
    }

    public sealed class ScanEnvironment
    {
        public string UserProfile { get; set; }
        public string LocalAppData { get; set; }
        public string RoamingAppData { get; set; }
        public string ProgramData { get; set; }
        public string WindowsDir { get; set; }
        public string DownloadsDir { get; set; }
        public string AppDataDir { get; set; }
        public List<string> DriveRoots { get; set; }
        public string SelectedVolumeIdentity { get; set; }
        public bool DeepScan { get; set; }
        public long LargeFileMinBytes { get; set; }
        public int LargeFileAgeDays { get; set; }
        public int DriveRootScanDepth { get; set; }
        public int DeepScanTimeBudgetSeconds { get; set; }
        public bool IsSandbox { get; set; }

        public ScanEnvironment()
        {
            DriveRoots = new List<string>();
            DeepScan = true;
            LargeFileMinBytes = 200L * 1024L * 1024L;
            LargeFileAgeDays = 90;
            DriveRootScanDepth = 3;
            DeepScanTimeBudgetSeconds = 35;
        }
    }

    public sealed class ScanFilter
    {
        public RiskFilter Risk { get; set; }
        public string Query { get; set; }

        public ScanFilter()
        {
            Risk = RiskFilter.All;
            Query = string.Empty;
        }
    }
}

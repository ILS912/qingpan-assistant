using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Threading;

namespace QingPan
{
    /// <summary>
    /// Read-only scanner. It only creates SuggestionItem objects and never deletes,
    /// moves, or modifies a file. Deletion lives in DeletionService and is always
    /// initiated by an explicit user action.
    /// </summary>
    public sealed class CleanupScanner
    {
        private const long OneMB = 1024L * 1024L;

        private static readonly HashSet<string> DefaultSkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$RECYCLE.BIN", "System Volume Information", "Recovery", "Config.Msi", "$WinREAgent",
            "$Windows.~BT", "$Windows.~WS", "Windows", "WinSxS", "Program Files", "Program Files (x86)",
            "ProgramData", "WindowsApps", "WpSystem", "WUDownloadCache", "DeliveryOptimization",
            "SteamLibrary", "Steam", "steamapps", "XboxGames", "ComfyUI_windows_portable_nvidia",
            "node_modules", "bower_components", ".git", ".svn", ".hg", "AppData",
            "anaconda3", "miniconda3", "site-packages", "__pycache__", ".venv", "venv", "env",
            "models", "huggingface", "ms-playwright", ".cache", ".conda", ".cargo", ".rustup",
            ".gradle", ".m2", ".nuget", ".npm", ".pnpm-store", ".dsh", ".codex", ".claude",
            ".workbuddy", ".agents-anywhere", ".ollama", ".minimax", "Boot", "EFI", "MSOCache"
        };

        private static readonly HashSet<string> InstallerExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".iso", ".img",
            ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".xz", ".cab"
        };

        private static readonly HashSet<string> LogExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".log", ".etl", ".cab", ".lo_", ".old", ".txt"
        };

        private static readonly HashSet<string> DumpExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".dmp"
        };

        private static readonly HashSet<string> LargeFileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".ts", ".mpg", ".mpeg",
            ".mp3", ".wav", ".flac", ".ape", ".m4a", ".aac", ".ogg", ".wma",
            ".iso", ".img", ".vhd", ".vhdx", ".vmdk", ".wim", ".raw",
            ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".xz", ".bz2", ".zst",
            ".psd", ".psb", ".ai", ".sketch", ".fig", ".blend",
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".pdf", ".txt", ".md", ".csv",
            ".tif", ".tiff", ".heic",
            ".safetensors", ".ckpt", ".gguf", ".onnx", ".pth", ".pt", ".pb"
        };

        private static readonly string[] ChromiumProfileCacheNames = new string[]
        {
            "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
            "GrShaderCache", "GraphiteDawnCache", "ShaderCache", "Media Cache"
        };

        private static readonly string[] ChromiumRootCacheNames = new string[]
        {
            "ShaderCache", "GrShaderCache", "GraphiteDawnCache", "DawnCache",
            "DawnGraphiteCache", "DawnWebGPUCache"
        };

        private readonly ScanEnvironment _env;
        private readonly Dictionary<string, CategoryBucket> _buckets = new Dictionary<string, CategoryBucket>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Action<ScanProgress> _reportCallback;
        private CancellationToken _ct;
        private ScanOutcome _outcome;
        private DateTime _nowUtc;
        private Stopwatch _runWatch;
        private DateTime _lastReportUtc = DateTime.MinValue;
        private int _lastReportedPercent = -1;
        private string _lastPhase = string.Empty;
        private int _filesChecked;
        private int _directoriesChecked;
        private int _accessDenied;
        private Stopwatch _deepWatch;
        private int _deepBudgetSeconds;
        private int _deepPhaseStart;
        private int _deepPhaseEnd;

        public CleanupScanner(ScanEnvironment environment)
        {
            if (environment == null) throw new ArgumentNullException("environment");
            _env = environment;
        }

        public ScanOutcome Scan(Action<ScanProgress> reportCallback, CancellationToken cancellationToken)
        {
            _reportCallback = reportCallback;
            _ct = cancellationToken;
            _outcome = new ScanOutcome();
            _outcome.DeepScanRequested = _env.DeepScan;
            _runWatch = Stopwatch.StartNew();
            _nowUtc = DateTime.UtcNow;
            _outcome.Drives = BuildDriveSnapshots();

            try
            {
                Report(1, "准备扫描", "正在检查 C 盘和 D 盘上可读取的位置…", true);
                ThrowIfCancelled();
                ScanCore();
                Report(100, "扫描完成", "已按风险从低到高整理清理建议。", true);
            }
            catch (OperationCanceledException)
            {
                _outcome.WasCancelled = true;
            }
            catch (Exception ex)
            {
                _outcome.ErrorMessage = ex.Message;
            }
            finally
            {
                _outcome.Duration = _runWatch.Elapsed;
                _outcome.FilesChecked = _filesChecked;
                _outcome.DirectoriesChecked = _directoriesChecked;
                _outcome.AccessDenied = _accessDenied;
            }

            return _outcome;
        }

        private void ScanCore()
        {
            TryStage("临时文件", ScanTempFiles);
            ThrowIfCancelled();
            Report(18, "临时文件检查完成", "继续检查浏览器缓存…", true);

            TryStage("浏览器缓存", ScanBrowserCaches);
            ThrowIfCancelled();
            Report(36, "浏览器缓存检查完成", "继续检查错误报告与崩溃转储…", true);

            TryStage("错误报告与崩溃转储", ScanErrorReports);
            ThrowIfCancelled();
            Report(45, "错误报告检查完成", "继续检查 Windows 更新缓存…", true);

            TryStage("Windows 更新缓存", ScanWindowsUpdateCache);
            ThrowIfCancelled();
            Report(56, "更新缓存检查完成", "继续检查系统日志…", true);

            TryStage("系统日志", ScanSystemLogs);
            ThrowIfCancelled();
            Report(66, "系统日志检查完成", "继续检查旧安装包与压缩包…", true);

            TryStage("旧安装包与压缩包", ScanOldInstallers);
            ThrowIfCancelled();
            Report(78, "旧安装包检查完成", _env.DeepScan ? "继续查找大体积旧文件（可能需要几十秒）…" : "跳过深度大文件查找，正在整理建议…", true);

            if (_env.DeepScan)
            {
                TryStage("大体积旧文件", ScanLargeFiles);
                ThrowIfCancelled();
            }

            Report(98, "整理清理建议", "正在按风险从低到高排序并去掉重复项…", true);
            FinalizeItems();
        }

        private void TryStage(string label, Action action)
        {
            try
            {
                action();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                AddWarning(label + " 阶段出现问题：" + ex.Message);
            }
        }

        private void AddWarning(string message)
        {
            if (_outcome.Warnings.Count < 8)
            {
                _outcome.Warnings.Add(message);
            }
        }

        private void ThrowIfCancelled()
        {
            if (_ct.IsCancellationRequested) throw new OperationCanceledException(_ct);
        }

        private void Report(int percent, string phase, string detail, bool force)
        {
            DateTime now = DateTime.UtcNow;
            if (!force)
            {
                if (string.Equals(phase, _lastPhase, StringComparison.Ordinal)
                    && (now - _lastReportUtc).TotalMilliseconds < 120.0)
                {
                    return;
                }
                if (percent < _lastReportedPercent) percent = _lastReportedPercent;
            }
            percent = Math.Max(0, Math.Min(100, percent));
            _lastReportedPercent = percent;
            _lastPhase = phase;
            _lastReportUtc = now;
            if (_reportCallback == null) return;
            try
            {
                _reportCallback(new ScanProgress
                {
                    Percent = percent,
                    Phase = phase,
                    Detail = detail,
                    FilesChecked = _filesChecked
                });
            }
            catch
            {
                // Progress reporting must never break a scan.
            }
        }

        // ---------------------------------------------------------------------
        // Category scanners
        // ---------------------------------------------------------------------

        private void ScanTempFiles()
        {
            string userTemp = Path.Combine(_env.LocalAppData, "Temp");
            string windowsTemp = Path.Combine(_env.WindowsDir, "Temp");
            HashSet<string> handledRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddHandledRoot(handledRoots, userTemp);
            CollectFiles(userTemp, "临时文件", RiskLevel.Low,
                "用户临时目录中超过 24 小时未修改的文件；通常是程序安装、解压或运行时产生，可自动重新生成。",
                TimeSpan.FromHours(24), 1, 0, 16, null, null, false, null, null);

            AddHandledRoot(handledRoots, windowsTemp);
            CollectFiles(windowsTemp, "临时文件", RiskLevel.Low,
                "Windows 临时目录中超过 48 小时未修改的文件；一般可安全清理，但个别正在安装的程序可能仍在引用。",
                TimeSpan.FromHours(48), 1, 0, 16, null, null, false, null, null);

            foreach (string root in _env.DriveRoots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                foreach (string leaf in new string[] { "Temp", "Tmp" })
                {
                    string dir = Path.Combine(root, leaf);
                    if (!Directory.Exists(dir)) continue;
                    string normalized = NormalizeDirectory(dir);
                    if (handledRoots.Contains(normalized)) continue;
                    AddHandledRoot(handledRoots, dir);
                    CollectFiles(dir, "临时文件", RiskLevel.Low,
                        "磁盘根目录临时文件夹中超过 7 天未修改的文件；通常是旧程序留下的临时内容，可自动重新生成。",
                        TimeSpan.FromDays(7), 1, 0, 12, null, null, false, null, null);
                }
            }
        }

        private void AddHandledRoot(HashSet<string> handled, string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            try { handled.Add(NormalizeDirectory(root)); }
            catch { }
        }

        private void ScanBrowserCaches()
        {
            if (!string.IsNullOrEmpty(_env.LocalAppData))
            {
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Google", "Chrome"), "Chrome");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Microsoft", "Edge"), "Edge");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Microsoft", "Edge Beta"), "Edge Beta");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Microsoft", "Edge Dev"), "Edge Dev");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "BraveSoftware", "Brave-Browser"), "Brave");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Chromium"), "Chromium");
                CollectChromiumBrowser(Path.Combine(_env.LocalAppData, "Vivaldi"), "Vivaldi");

                string firefoxProfiles = Path.Combine(_env.LocalAppData, "Mozilla", "Firefox", "Profiles");
                foreach (string profile in GetImmediateDirectories(firefoxProfiles))
                {
                    string cacheDir = Path.Combine(profile, "cache2");
                    if (Directory.Exists(cacheDir))
                    {
                        CollectCacheDirectory(cacheDir, "Firefox", new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    }
                }
            }

            HashSet<string> operaVisited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_env.RoamingAppData))
            {
                CollectOperaCaches(Path.Combine(_env.RoamingAppData, "Opera Software", "Opera Stable"), operaVisited);
            }
            if (!string.IsNullOrEmpty(_env.LocalAppData))
            {
                CollectOperaCaches(Path.Combine(_env.LocalAppData, "Opera Software", "Opera Stable"), operaVisited);
            }
        }

        private void CollectChromiumBrowser(string baseDir, string browserName)
        {
            string userData = Path.Combine(baseDir, "User Data");
            if (!Directory.Exists(userData)) return;

            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string cacheName in ChromiumRootCacheNames)
            {
                string dir = Path.Combine(userData, cacheName);
                if (Directory.Exists(dir))
                {
                    CollectCacheDirectory(dir, browserName, visited);
                }
            }

            foreach (string profile in GetImmediateDirectories(userData))
            {
                string profileName = Path.GetFileName(profile);
                bool looksLikeProfile = File.Exists(Path.Combine(profile, "Preferences"))
                    || Directory.Exists(Path.Combine(profile, "Cache"))
                    || Directory.Exists(Path.Combine(profile, "Code Cache"));
                if (!looksLikeProfile) continue;

                foreach (string cacheName in ChromiumProfileCacheNames)
                {
                    string dir = Path.Combine(profile, cacheName);
                    if (Directory.Exists(dir))
                    {
                        CollectCacheDirectory(dir, browserName, visited);
                    }
                }
                string serviceWorker = Path.Combine(profile, "Service Worker");
                string cacheStorage = Path.Combine(serviceWorker, "CacheStorage");
                string scriptCache = Path.Combine(serviceWorker, "ScriptCache");
                if (Directory.Exists(cacheStorage)) CollectCacheDirectory(cacheStorage, browserName, visited);
                if (Directory.Exists(scriptCache)) CollectCacheDirectory(scriptCache, browserName, visited);
                string dictionaryCache = Path.Combine(profile, "Shared Dictionary", "cache");
                if (Directory.Exists(dictionaryCache)) CollectCacheDirectory(dictionaryCache, browserName, visited);
            }
        }

        private void CollectOperaCaches(string baseDir, HashSet<string> visited)
        {
            if (!Directory.Exists(baseDir)) return;
            string[] names = new string[]
            {
                "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache",
                "DawnWebGPUCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache", "Media Cache"
            };
            foreach (string name in names)
            {
                string dir = Path.Combine(baseDir, name);
                if (Directory.Exists(dir)) CollectCacheDirectory(dir, "Opera", visited);
            }
        }

        private void CollectCacheDirectory(string dir, string browserName, HashSet<string> visited)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            string normalized = NormalizeDirectory(dir);
            if (!visited.Add(normalized)) return;
            string reason = browserName + " 的可重新生成缓存（网页、脚本、GPU 等待缓存）；不包含密码、书签和历史记录。建议关闭浏览器后清理。";
            CollectFiles(dir, "浏览器缓存", RiskLevel.Low, reason,
                TimeSpan.FromHours(6), 1, 0, 16, null, null, false, null, null);
        }

        private void ScanErrorReports()
        {
            string reason = "Windows 错误报告或崩溃转储，用于排查程序崩溃；删除后不影响系统运行，但会失去这部分排错资料。";
            if (!string.IsNullOrEmpty(_env.LocalAppData))
            {
                string wer = Path.Combine(_env.LocalAppData, "Microsoft", "Windows", "WER");
                CollectFiles(Path.Combine(wer, "ReportArchive"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 10, null, null, false, null, null);
                CollectFiles(Path.Combine(wer, "ReportQueue"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 10, null, null, false, null, null);
                CollectFiles(Path.Combine(_env.LocalAppData, "CrashDumps"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 4, DumpExtensions, null, false, null, null);
            }
            if (!string.IsNullOrEmpty(_env.ProgramData))
            {
                string wer = Path.Combine(_env.ProgramData, "Microsoft", "Windows", "WER");
                CollectFiles(Path.Combine(wer, "ReportArchive"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 10, null, null, false, null, null);
                CollectFiles(Path.Combine(wer, "ReportQueue"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 10, null, null, false, null, null);
            }
            if (!string.IsNullOrEmpty(_env.WindowsDir))
            {
                CollectFiles(Path.Combine(_env.WindowsDir, "Minidump"), "错误报告与崩溃转储", RiskLevel.Medium,
                    "Windows 蓝屏或严重错误后留下的小型内存转储，用于排查故障；删除后不影响系统运行。",
                    TimeSpan.FromDays(7), 1, 0, 4, DumpExtensions, null, false, null, null);
                CollectFiles(Path.Combine(_env.WindowsDir, "LiveKernelReports"), "错误报告与崩溃转储", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(30), 1, 0, 6, DumpExtensions, null, false, null, null);
            }
        }

        private void ScanWindowsUpdateCache()
        {
            string reason = "Windows 更新或传递优化的下载缓存；系统需要时会重新下载。清理前建议暂停更新并关闭“设置”中的更新页面。";
            if (string.IsNullOrEmpty(_env.WindowsDir)) return;
            CollectFiles(Path.Combine(_env.WindowsDir, "SoftwareDistribution", "Download"),
                "Windows 更新缓存", RiskLevel.Medium, reason,
                TimeSpan.FromDays(7), 1, 0, 12, null, null, false, null, null);
            CollectFiles(Path.Combine(_env.WindowsDir, "ServiceProfiles", "NetworkService", "AppData", "Local",
                    "Microsoft", "Windows", "DeliveryOptimization", "Cache"),
                "Windows 更新缓存", RiskLevel.Medium, reason,
                TimeSpan.FromDays(7), 1, 0, 12, null, null, false, null, null);
            if (!string.IsNullOrEmpty(_env.ProgramData))
            {
                CollectFiles(Path.Combine(_env.ProgramData, "Microsoft", "Windows", "DeliveryOptimization", "Cache"),
                    "Windows 更新缓存", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(7), 1, 0, 12, null, null, false, null, null);
            }
        }

        private void ScanSystemLogs()
        {
            if (string.IsNullOrEmpty(_env.WindowsDir)) return;
            string reason = "Windows 系统目录中超过 30 天未修改的旧日志；一般不影响运行，但可能在排查系统问题时用到。";
            CollectFiles(Path.Combine(_env.WindowsDir, "Logs"), "系统日志", RiskLevel.Medium, reason,
                TimeSpan.FromDays(30), 1, 0, 8, LogExtensions, null, false, null, null);
        }

        private void ScanOldInstallers()
        {
            string reason = "下载目录或磁盘根目录中超过 45 天未修改的安装包或压缩包（不小于 20 MB）；可能仍有留存价值，删除后需要重新下载。";
            HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_env.DownloadsDir)) roots.Add(NormalizeDirectory(_env.DownloadsDir));
            foreach (string drive in _env.DriveRoots)
            {
                if (string.IsNullOrEmpty(drive) || !Directory.Exists(drive)) continue;
                foreach (string leaf in new string[] { "Downloads", "Download", "下载", "迅雷下载" })
                {
                    string dir = Path.Combine(drive, leaf);
                    if (Directory.Exists(dir)) roots.Add(NormalizeDirectory(dir));
                }
            }

            foreach (string root in roots)
            {
                ThrowIfCancelled();
                CollectFiles(root, "旧安装包与压缩包", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(45), 20 * OneMB, 0, 6, InstallerExtensions, null, false, null, null);
            }

            foreach (string drive in _env.DriveRoots)
            {
                ThrowIfCancelled();
                if (string.IsNullOrEmpty(drive) || !Directory.Exists(drive)) continue;
                CollectFiles(drive, "旧安装包与压缩包", RiskLevel.Medium, reason,
                    TimeSpan.FromDays(45), 20 * OneMB, 0, 0, InstallerExtensions, null, false, null, null);
            }
        }

        private void ScanLargeFiles()
        {
            _deepWatch = Stopwatch.StartNew();
            _deepBudgetSeconds = Math.Max(3, _env.DeepScanTimeBudgetSeconds);
            _deepPhaseStart = 80;
            _deepPhaseEnd = 96;
            bool timedOut = false;

            Func<bool> shouldStop = delegate
            {
                if (_deepWatch.Elapsed.TotalSeconds >= _deepBudgetSeconds)
                {
                    timedOut = true;
                    return true;
                }
                return false;
            };

            Action pulse = delegate { ReportLargeScanProgress(); };
            string minSize = Fmt.Bytes(_env.LargeFileMinBytes);
            string reason = "体积不小于 " + minSize + "、超过 " + _env.LargeFileAgeDays.ToString() + " 天未修改的常见媒体、归档、文档或模型文件。"
                + "它不属于系统垃圾，请先确认内容、用途并备份后再决定是否删除。";
            TimeSpan minAge = TimeSpan.FromDays(_env.LargeFileAgeDays);

            foreach (string dir in GetUserLibraryDirs())
            {
                ThrowIfCancelled();
                if (shouldStop()) break;
                if (!Directory.Exists(dir)) continue;
                CollectFiles(dir, "大体积旧文件", RiskLevel.High, reason,
                    minAge, _env.LargeFileMinBytes, 0, 16, LargeFileExtensions, SkipDefaultDirectory, true, shouldStop, pulse);
            }

            if (!timedOut)
            {
                foreach (string drive in _env.DriveRoots)
                {
                    ThrowIfCancelled();
                    if (shouldStop()) break;
                    if (string.IsNullOrEmpty(drive) || !Directory.Exists(drive)) continue;
                    bool systemDrive = RootIsSystemDrive(drive);
                    Func<string, bool> skip = delegate(string name)
                    {
                        if (systemDrive && string.Equals(name, "Users", StringComparison.OrdinalIgnoreCase)) return true;
                        return SkipDefaultDirectory(name);
                    };
                    CollectFiles(drive, "大体积旧文件", RiskLevel.High, reason,
                        minAge, _env.LargeFileMinBytes, 0, _env.DriveRootScanDepth, LargeFileExtensions, skip, true, shouldStop, pulse);
                }
            }

            _deepWatch.Stop();
            if (timedOut)
            {
                _outcome.DeepScanTruncated = true;
                AddWarning("大文件检查达到 " + _deepBudgetSeconds.ToString() + " 秒时间上限，结果可能不完整。");
            }
            Report(96, "查找大体积旧文件完成", "继续整理清理建议…", true);
        }

        private void ReportLargeScanProgress()
        {
            if (_deepWatch == null) return;
            double ratio = 0.0;
            if (_deepBudgetSeconds > 0) ratio = _deepWatch.Elapsed.TotalSeconds / (double)_deepBudgetSeconds;
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            int percent = _deepPhaseStart + (int)((_deepPhaseEnd - _deepPhaseStart) * ratio);
            Report(percent, "查找大体积旧文件",
                "已检查 " + Fmt.Count(_filesChecked) + " 个文件；仅查找常见媒体、归档、文档和模型文件，可随时取消。", false);
        }

        private List<string> GetUserLibraryDirs()
        {
            List<string> dirs = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(_env.UserProfile)) return dirs;
            string[] names = new string[] { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos" };
            foreach (string name in names)
            {
                string dir = Path.Combine(_env.UserProfile, name);
                string normalized = NormalizeDirectory(dir);
                if (seen.Add(normalized)) dirs.Add(dir);
            }
            if (!string.IsNullOrEmpty(_env.DownloadsDir))
            {
                string normalized = NormalizeDirectory(_env.DownloadsDir);
                if (seen.Add(normalized)) dirs.Add(_env.DownloadsDir);
            }
            return dirs;
        }

        private bool RootIsSystemDrive(string root)
        {
            try
            {
                if (string.IsNullOrEmpty(_env.WindowsDir)) return false;
                string systemRoot = Path.GetPathRoot(Path.GetFullPath(_env.WindowsDir));
                string thisRoot = Path.GetPathRoot(Path.GetFullPath(root));
                return string.Equals(systemRoot, thisRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private bool SkipDefaultDirectory(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            if (name.StartsWith(".", StringComparison.Ordinal)) return true;
            return DefaultSkipDirs.Contains(name);
        }

        // ---------------------------------------------------------------------
        // Safe file walking
        // ---------------------------------------------------------------------

        private struct DirNode
        {
            public string Path;
            public int Depth;
            public DirNode(string path, int depth) { Path = path; Depth = depth; }
        }

        private void CollectFiles(string root, string category, RiskLevel risk, string reason,
            TimeSpan minAge, long minSize, long maxSize, int maxDepth,
            HashSet<string> extensions, Func<string, bool> skipDir, bool skipHiddenSystemDirs,
            Func<bool> shouldStop, Action pulse)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            if (!PathSafety.IsOnAllowedDrive(root)) return;
            if (PathSafety.HasReparsePointInChain(root)) return;

            WalkDirectory(root, maxDepth, delegate(string path, long size, DateTime lastWriteUtc)
            {
                if (size <= 0) return;
                if (size < minSize) return;
                if (maxSize > 0 && size > maxSize) return;
                if (minAge > TimeSpan.Zero && _nowUtc - lastWriteUtc < minAge) return;
                if (extensions != null)
                {
                    string ext = Path.GetExtension(path);
                    if (string.IsNullOrEmpty(ext) || !extensions.Contains(ext)) return;
                }
                AddCandidate(path, size, lastWriteUtc, category, risk, reason);
            }, skipDir, skipHiddenSystemDirs, shouldStop, pulse);
        }

        private void WalkDirectory(string root, int maxDepth, Action<string, long, DateTime> visitor,
            Func<string, bool> skipDir, bool skipHiddenSystemDirs, Func<bool> shouldStop, Action pulse)
        {
            ThrowIfCancelled();
            if (maxDepth < 0) maxDepth = 0;
            string fullRoot;
            try { fullRoot = Path.GetFullPath(root); }
            catch { return; }
            if (fullRoot.Length > 3) fullRoot = fullRoot.TrimEnd('\\');
            if (!Directory.Exists(fullRoot)) return;

            Stack<DirNode> stack = new Stack<DirNode>();
            stack.Push(new DirNode(fullRoot, 0));

            while (stack.Count > 0)
            {
                ThrowIfCancelled();
                if (shouldStop != null && shouldStop()) return;
                DirNode node = stack.Pop();
                _directoriesChecked++;

                IEnumerator<string> fileEnumerator = null;
                try
                {
                    fileEnumerator = Directory.EnumerateFiles(node.Path).GetEnumerator();
                }
                catch (Exception ex)
                {
                    RecordEnumerationException(ex, node.Path);
                }
                if (fileEnumerator != null)
                {
                    try
                    {
                        while (true)
                        {
                            ThrowIfCancelled();
                            if (shouldStop != null && shouldStop()) return;
                            bool moved;
                            try { moved = fileEnumerator.MoveNext(); }
                            catch (Exception ex)
                            {
                                RecordEnumerationException(ex, node.Path);
                                break;
                            }
                            if (!moved) break;
                            string path = fileEnumerator.Current;
                            ProcessFile(path, visitor);
                            if (pulse != null && (_filesChecked & 255) == 0) pulse();
                        }
                    }
                    finally
                    {
                        try { fileEnumerator.Dispose(); } catch { }
                    }
                }

                if (node.Depth >= maxDepth) continue;
                IEnumerator<string> dirEnumerator = null;
                try
                {
                    dirEnumerator = Directory.EnumerateDirectories(node.Path).GetEnumerator();
                }
                catch (Exception ex)
                {
                    RecordEnumerationException(ex, node.Path);
                }
                if (dirEnumerator != null)
                {
                    try
                    {
                        while (true)
                        {
                            ThrowIfCancelled();
                            if (shouldStop != null && shouldStop()) return;
                            bool moved;
                            try { moved = dirEnumerator.MoveNext(); }
                            catch (Exception ex)
                            {
                                RecordEnumerationException(ex, node.Path);
                                break;
                            }
                            if (!moved) break;

                            string child = dirEnumerator.Current;
                            FileAttributes attributes;
                            try { attributes = File.GetAttributes(child); }
                            catch (Exception ex)
                            {
                                if (ex is UnauthorizedAccessException || ex is SecurityException) _accessDenied++;
                                continue;
                            }
                            if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if ((attributes & FileAttributes.Directory) == 0) continue;
                            if (skipHiddenSystemDirs && (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;

                            string name = Path.GetFileName(child);
                            if (skipDir != null && skipDir(name)) continue;
                            stack.Push(new DirNode(child, node.Depth + 1));
                        }
                    }
                    finally
                    {
                        try { dirEnumerator.Dispose(); } catch { }
                    }
                }
            }
        }

        private void ProcessFile(string path, Action<string, long, DateTime> visitor)
        {
            FileInfo info;
            FileAttributes attributes;
            long size;
            DateTime lastWriteUtc;
            try
            {
                info = new FileInfo(path);
                attributes = info.Attributes;
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return;
                size = info.Length;
                lastWriteUtc = info.LastWriteTimeUtc;
            }
            catch (Exception ex)
            {
                if (ex is UnauthorizedAccessException || ex is SecurityException) _accessDenied++;
                return;
            }
            _filesChecked++;
            visitor(path, size, lastWriteUtc);
        }

        private void RecordEnumerationException(Exception ex, string directory)
        {
            if (ex is OperationCanceledException) throw (OperationCanceledException)ex;
            if (ex is UnauthorizedAccessException || ex is SecurityException)
            {
                _accessDenied++;
                return;
            }
            if (ex is DirectoryNotFoundException || ex is PathTooLongException
                || ex is NotSupportedException || ex is IOException)
            {
                return;
            }
            AddWarning("无法读取位置：" + directory + "（" + ex.Message + "）");
        }

        private List<string> GetImmediateDirectories(string root)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;
            IEnumerator<string> en = null;
            try
            {
                en = Directory.EnumerateDirectories(root).GetEnumerator();
                while (true)
                {
                    bool moved;
                    try { moved = en.MoveNext(); }
                    catch (Exception ex)
                    {
                        RecordEnumerationException(ex, root);
                        break;
                    }
                    if (!moved) break;
                    string child = en.Current;
                    try
                    {
                        FileAttributes attributes = File.GetAttributes(child);
                        if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if ((attributes & FileAttributes.Directory) == 0) continue;
                        result.Add(child);
                    }
                    catch (Exception ex)
                    {
                        if (ex is UnauthorizedAccessException || ex is SecurityException) _accessDenied++;
                    }
                }
            }
            catch (Exception ex)
            {
                RecordEnumerationException(ex, root);
            }
            finally
            {
                if (en != null) { try { en.Dispose(); } catch { } }
            }
            return result;
        }

        // ---------------------------------------------------------------------
        // Candidate bookkeeping
        // ---------------------------------------------------------------------

        private void AddCandidate(string path, long size, DateTime lastWriteUtc, string category, RiskLevel risk, string reason)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!PathSafety.IsOnAllowedDrive(path)) return;
            if (!string.IsNullOrEmpty(_env.AppDataDir))
            {
                string ownDir;
                try { ownDir = NormalizeDirectory(_env.AppDataDir) + "\\"; }
                catch { ownDir = null; }
                if (ownDir != null && path.StartsWith(ownDir, StringComparison.OrdinalIgnoreCase)) return;
            }
            if (!_seenPaths.Add(path)) return;

            CategoryBucket bucket = GetBucket(category, risk);
            string name;
            try { name = Path.GetFileName(path); }
            catch { name = path; }
            bucket.Offer(new SuggestionItem
            {
                Path = path,
                Name = name,
                Category = category,
                Reason = reason,
                Risk = risk,
                Size = size,
                LastWriteUtc = lastWriteUtc,
                Selected = false
            });
        }

        private CategoryBucket GetBucket(string category, RiskLevel risk)
        {
            CategoryBucket bucket;
            if (_buckets.TryGetValue(category, out bucket)) return bucket;
            int cap;
            switch (category)
            {
                case "临时文件": cap = 100; break;
                case "浏览器缓存": cap = 100; break;
                case "错误报告与崩溃转储": cap = 50; break;
                case "Windows 更新缓存": cap = 50; break;
                case "系统日志": cap = 50; break;
                case "旧安装包与压缩包": cap = 60; break;
                case "大体积旧文件": cap = 30; break;
                default: cap = 50; break;
            }
            bucket = new CategoryBucket(category, risk, cap);
            _buckets.Add(category, bucket);
            return bucket;
        }

        private void FinalizeItems()
        {
            List<SuggestionItem> items = new List<SuggestionItem>();
            foreach (CategoryBucket bucket in _buckets.Values)
            {
                bucket.Trim();
                items.AddRange(bucket.Items);
            }
            items.Sort(delegate(SuggestionItem a, SuggestionItem b)
            {
                int compare = a.Risk.CompareTo(b.Risk);
                if (compare != 0) return compare;
                compare = b.Size.CompareTo(a.Size);
                if (compare != 0) return compare;
                return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            });
            _outcome.Items = items;
            _outcome.TotalCandidates = _seenPaths.Count;
        }

        private sealed class CategoryBucket
        {
            public readonly string Category;
            public readonly RiskLevel Risk;
            public readonly int Cap;
            public readonly List<SuggestionItem> Items = new List<SuggestionItem>();

            public CategoryBucket(string category, RiskLevel risk, int cap)
            {
                Category = category;
                Risk = risk;
                Cap = cap;
            }

            public void Offer(SuggestionItem item)
            {
                Items.Add(item);
                if (Items.Count > Cap * 4 + 1) Trim();
            }

            public void Trim()
            {
                if (Items.Count <= Cap) return;
                Items.Sort(Compare);
                if (Items.Count > Cap)
                {
                    Items.RemoveRange(Cap, Items.Count - Cap);
                }
            }

            private static int Compare(SuggestionItem a, SuggestionItem b)
            {
                int compare = b.Size.CompareTo(a.Size);
                if (compare != 0) return compare;
                compare = b.LastWriteUtc.CompareTo(a.LastWriteUtc);
                if (compare != 0) return compare;
                return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string NormalizeDirectory(string path)
        {
            string full = Path.GetFullPath(path);
            if (full.Length > 3) full = full.TrimEnd('\\');
            return full;
        }

        private List<DriveSnapshot> BuildDriveSnapshots()
        {
            List<DriveSnapshot> list = new List<DriveSnapshot>();
            foreach (string root in _env.DriveRoots)
            {
                DriveSnapshot snapshot = new DriveSnapshot();
                snapshot.Root = root;
                bool exists = false;
                try { exists = Directory.Exists(root); }
                catch { exists = false; }
                snapshot.Exists = exists;

                if (root.Length == 3 && root[1] == ':')
                {
                    snapshot.Name = root.Substring(0, 2).ToUpperInvariant();
                }
                else
                {
                    snapshot.Name = _env.IsSandbox ? "沙盒" : root.TrimEnd('\\');
                }

                if (exists)
                {
                    try
                    {
                        string volumeRoot = Path.GetPathRoot(Path.GetFullPath(root));
                        if (!string.IsNullOrEmpty(volumeRoot))
                        {
                            DriveInfo drive = new DriveInfo(volumeRoot);
                            if (drive.IsReady)
                            {
                                snapshot.TotalBytes = drive.TotalSize;
                                snapshot.FreeBytes = drive.AvailableFreeSpace;
                            }
                        }
                    }
                    catch
                    {
                        // Capacity is informational only.
                    }
                }
                list.Add(snapshot);
            }
            return list;
        }
    }
}

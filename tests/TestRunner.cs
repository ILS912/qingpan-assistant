using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using QingPan;

internal static class TestRunner
{
    private static int _passed;
    private static int _failed;
    private static string _testsRoot;
    private static string _sandbox;
    private static string _protected;
    private static ScanEnvironment _env;
    private static ScanOutcome _outcome;
    private static readonly List<string> Failures = new List<string>();

    private static int Main()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        _testsRoot = Path.GetDirectoryName(Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location));
        _sandbox = Path.Combine(_testsRoot, "sandbox");
        _protected = Path.Combine(_testsRoot, "protected");

        Console.WriteLine("QingPan core tests");
        Console.WriteLine("sandbox: " + _sandbox);
        try
        {
            PrepareSandbox();
            string envError;
            if (!ScanEnvironmentFactory.TryCreateSandbox(_sandbox, out _env, out envError))
            {
                Console.WriteLine("FAIL marker/env: " + envError);
                return 2;
            }
            TestGuardFilesAndJunctions();
            TestScan();
            TestOrderingAndFormatting();
            TestEmptyAndDeepOff();
            TestCancellation();
            TestDeletions();
        }
        catch (Exception ex)
        {
            Console.WriteLine("UNHANDLED: " + ex);
            _failed++;
            Failures.Add("Unhandled exception: " + ex.Message);
        }

        Console.WriteLine();
        Console.WriteLine("PASSED " + _passed + ", FAILED " + _failed);
        foreach (string f in Failures) Console.WriteLine("  FAIL: " + f);
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("  ok   " + name);
        }
        else
        {
            _failed++;
            Failures.Add(name);
            Console.WriteLine("  FAIL " + name);
        }
    }

    private static void PrepareSandbox()
    {
        RunCmd("rmdir /s /q \"" + _sandbox + "\"");
        RunCmd("rmdir /s /q \"" + _protected + "\"");
        Directory.CreateDirectory(_sandbox);
        Directory.CreateDirectory(_protected);
        File.WriteAllText(Path.Combine(_sandbox, ".qingpan-sandbox"), "qingpan sandbox marker");

        string profile = Path.Combine(_sandbox, "Profile");
        string local = Path.Combine(profile, "AppData", "Local");
        string roaming = Path.Combine(profile, "AppData", "Roaming");
        string windows = Path.Combine(_sandbox, "Windows");
        string programData = Path.Combine(_sandbox, "ProgramData");

        // Temp files (low)
        MakeFile(Path.Combine(local, "Temp", "old.tmp"), 220000, 3);
        MakeFile(Path.Combine(local, "Temp", "fresh.tmp"), 210000, 0);
        MakeFile(Path.Combine(local, "Temp", "nested", "old_nested.tmp"), 310000, 5);
        MakeFile(Path.Combine(local, "Temp", "qingpan_recycle_probe_f3a9.tmp"), 64000, 3);
        MakeFile(Path.Combine(windows, "Temp", "win_old.tmp"), 180000, 4);
        MakeFile(Path.Combine(windows, "Temp", "win_fresh.tmp"), 180000, 0);
        MakeFile(Path.Combine(_sandbox, "Temp", "drive_old.tmp"), 190000, 10);
        MakeFile(Path.Combine(_sandbox, "Tmp", "drive_old2.tmp"), 170000, 10);
        MakeFile(Path.Combine(_sandbox, "Temp", "drive_fresh.tmp"), 190000, 0);

        // Chrome cache and profile data (profile data must never be selected)
        string chrome = Path.Combine(local, "Google", "Chrome", "User Data");
        string defaultProfile = Path.Combine(chrome, "Default");
        Directory.CreateDirectory(defaultProfile);
        File.WriteAllText(Path.Combine(defaultProfile, "Preferences"), "{}");
        MakeFile(Path.Combine(defaultProfile, "Cache", "Cache_Data", "f_000001"), 500000, 2);
        MakeFile(Path.Combine(defaultProfile, "Code Cache", "js", "abcd_0"), 1500000, 2);
        MakeFile(Path.Combine(defaultProfile, "Service Worker", "CacheStorage", "abc", "index"), 160000, 2);
        MakeFile(Path.Combine(defaultProfile, "Cookies"), 120000, 30);
        MakeFile(Path.Combine(defaultProfile, "History"), 240000, 30);
        MakeFile(Path.Combine(chrome, "ShaderCache", "data_0"), 130000, 2);

        // Firefox cache
        string ff = Path.Combine(local, "Mozilla", "Firefox", "Profiles", "test.default", "cache2", "entries");
        MakeFile(Path.Combine(ff, "AAAA"), 140000, 2);

        // Error reports and dumps (medium)
        MakeFile(Path.Combine(local, "Microsoft", "Windows", "WER", "ReportArchive", "AppCrash_x", "Report.wer"), 50000, 10);
        MakeFile(Path.Combine(local, "CrashDumps", "app.exe.1234.dmp"), 85000, 10);
        MakeFile(Path.Combine(windows, "Minidump", "mini.dmp"), 55000, 10);
        MakeFile(Path.Combine(windows, "Minidump", "mini_recent.dmp"), 55000, 1);

        // Windows Update cache (medium)
        MakeFile(Path.Combine(windows, "SoftwareDistribution", "Download", "update.cab"), 22000000, 10);
        MakeFile(Path.Combine(windows, "SoftwareDistribution", "Download", "update_recent.cab"), 22000000, 1);
        MakeFile(Path.Combine(windows, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache", "do.dat"), 310000, 10);

        // Logs (medium)
        MakeFile(Path.Combine(windows, "Logs", "CBS", "CBS.log"), 1100000, 40);
        MakeFile(Path.Combine(windows, "Logs", "CBS", "CBS_recent.log"), 1100000, 5);
        MakeFile(Path.Combine(windows, "Logs", "DISM", "dism.old"), 120000, 50);

        // Old installers (medium)
        MakeFile(Path.Combine(profile, "Downloads", "old_setup.exe"), 22000000, 60);
        MakeFile(Path.Combine(profile, "Downloads", "old_backup.zip"), 24000000, 60);
        MakeFile(Path.Combine(profile, "Downloads", "fresh_setup.exe"), 22000000, 2);
        MakeFile(Path.Combine(profile, "Downloads", "sub", "deeper", "old_tool.msi"), 21000000, 70);
        MakeFile(Path.Combine(profile, "Downloads", "keep_important.pdf"), 150000, 200);
        MakeFile(Path.Combine(_sandbox, "old_root_installer.msi"), 22000000, 70);
        MakeFile(Path.Combine(_sandbox, "fresh_root_installer.exe"), 22000000, 3);
        MakeFile(Path.Combine(_sandbox, "迅雷下载", "old_thunder.zip"), 23000000, 80);

        // Large old user files (high; sandbox threshold is 2 MB)
        MakeFile(Path.Combine(profile, "Videos", "big_old.mkv"), 4000000, 130);
        MakeFile(Path.Combine(profile, "Videos", "2020", "trip.mov"), 2600000, 200);
        MakeFile(Path.Combine(profile, "Videos", "big_recent.mp4"), 4000000, 5);
        MakeFile(Path.Combine(profile, "Documents", "keep.docx"), 150000, 300);
        MakeFile(Path.Combine(profile, "Documents", "thesis_old.pdf"), 2400000, 150);
        MakeFile(Path.Combine(profile, "Music", "small_old.mp3"), 100000, 300);
        MakeFile(Path.Combine(_sandbox, "big_old.mp4"), 3000000, 120);
        MakeFile(Path.Combine(_sandbox, "big_old_unknown.xyz"), 3500000, 120);

        // A file outside the sandbox that should only be reachable via a junction.
        MakeFile(Path.Combine(_protected, "do_not_touch.mp4"), 3000000, 170);
        string junction = Path.Combine(profile, "Videos", "junction_to_protected");
        int code = RunCmd("mklink /J \"" + junction + "\" \"" + _protected + "\"");
        if (code != 0) throw new Exception("Could not create test junction");
    }

    private static int RunCmd(string arguments)
    {
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c " + arguments);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using (Process p = Process.Start(psi))
        {
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    private static string MakeFile(string path, long length, int ageDays)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.SetLength(length);
        }
        DateTime when = ageDays <= 0 ? DateTime.UtcNow.AddMinutes(-5) : DateTime.UtcNow.AddDays(-ageDays).AddHours(-1);
        File.SetLastWriteTimeUtc(path, when);
        return path;
    }

    private static SuggestionItem Find(string suffix)
    {
        foreach (SuggestionItem item in _outcome.Items)
        {
            if (item.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return item;
        }
        return null;
    }

    private static bool HasPathEnding(string suffix)
    {
        return Find(suffix) != null;
    }

    private static void TestGuardFilesAndJunctions()
    {
        Console.WriteLine("[Path safety]");
        string full, error;
        bool missing;
        string junctionFile = Path.Combine(_sandbox, "Profile", "Videos", "junction_to_protected", "do_not_touch.mp4");
        bool safe = PathSafety.TryValidateCleanupFile(junctionFile, out full, out error, out missing);
        Check(!safe && !missing && error != null && error.Contains("符号链接"), "junction path is rejected by the deletion guard");
        Check(!PathSafety.TryValidateCleanupFile(@"Z:\outside\file.txt", out full, out error, out missing), "drive Z: is rejected");
        Check(!PathSafety.TryValidateCleanupFile(@"\\server\share\file.txt", out full, out error, out missing), "UNC path is rejected");
        Check(!PathSafety.TryValidateCleanupFile(_sandbox, out full, out error, out missing), "a directory is rejected");
        Check(!PathSafety.TryValidateCleanupFile(Path.Combine(_sandbox, "missing-file.tmp"), out full, out error, out missing) && missing, "a missing file is reported as missing");
        Check(PathSafety.TryValidateCleanupFile(Path.Combine(_sandbox, "Profile", "Videos", "big_old.mkv"), out full, out error, out missing), "a normal file on C: is accepted");
    }

    private static void TestScan()
    {
        Console.WriteLine("[Scanner]");
        List<ScanProgress> events = new List<ScanProgress>();
        CleanupScanner scanner = new CleanupScanner(_env);
        _outcome = scanner.Scan(delegate(ScanProgress p) { lock (events) events.Add(p); }, CancellationToken.None);

        Check(_outcome.ErrorMessage == null, "scan has no fatal error");
        Check(!_outcome.WasCancelled, "scan completed (not cancelled)");
        Check(_outcome.Items.Count > 10, "scan found a useful test set (" + _outcome.Items.Count + " items)");
        Check(_outcome.TotalCandidates >= _outcome.Items.Count, "candidate total covers listed items");
        Check(_outcome.FilesChecked > 25, "scan counted checked files (" + _outcome.FilesChecked + ")");
        Check(_outcome.Drives.Count == 1 && _outcome.Drives[0].Exists && _outcome.Drives[0].TotalBytes > 0, "drive snapshot populated");
        Check(events.Count > 0 && events[events.Count - 1].Percent == 100, "progress reaches 100 percent");
        Check(!_outcome.DeepScanTruncated, "small sandbox finish within the deep-scan budget");
        Check(_outcome.DeepScanRequested, "deep scan is on by default");

        Check(HasPathEnding("Temp\\old.tmp") && Find("Temp\\old.tmp").Risk == RiskLevel.Low, "old user-temp file -> low");
        Check(HasPathEnding("old_nested.tmp"), "nested old temp file -> listed");
        Check(!HasPathEnding("Temp\\fresh.tmp"), "fresh temp file -> ignored");
        Check(HasPathEnding("Windows\\Temp\\win_old.tmp"), "old Windows-temp file -> listed");
        Check(!HasPathEnding("Windows\\Temp\\win_fresh.tmp"), "fresh Windows-temp file -> ignored");
        Check(HasPathEnding("\\Temp\\drive_old.tmp") && HasPathEnding("\\Tmp\\drive_old2.tmp"), "drive-root temp folders -> listed");
        Check(!HasPathEnding("drive_fresh.tmp"), "fresh drive-temp file -> ignored");

        SuggestionItem cacheItem = Find("Cache_Data\\f_000001");
        Check(cacheItem != null && cacheItem.Risk == RiskLevel.Low && cacheItem.Category == "浏览器缓存", "Chrome cache -> low browser cache");
        Check(HasPathEnding("Code Cache\\js\\abcd_0"), "Chrome code cache -> listed");
        Check(HasPathEnding("Service Worker\\CacheStorage\\abc\\index"), "Chrome service-worker cache -> listed");
        Check(HasPathEnding("ShaderCache\\data_0"), "Chrome root shader cache -> listed");
        Check(HasPathEnding("Profiles\\test.default\\cache2\\entries\\AAAA"), "Firefox cache -> listed");
        Check(!HasPathEnding("Default\\Cookies") && !HasPathEnding("Default\\History") && !HasPathEnding("Default\\Preferences"), "browser cookies/history/preferences are never listed");

        Check(HasPathEnding("ReportArchive\\AppCrash_x\\Report.wer") && Find("Report.wer").Risk == RiskLevel.Medium, "WER report -> medium");
        Check(HasPathEnding("CrashDumps\\app.exe.1234.dmp"), "crash dump -> listed");
        Check(HasPathEnding("Windows\\Minidump\\mini.dmp") && !HasPathEnding("mini_recent.dmp"), "old minidump only");
        Check(HasPathEnding("SoftwareDistribution\\Download\\update.cab") && !HasPathEnding("update_recent.cab"), "old update cache only");
        Check(HasPathEnding("DeliveryOptimization\\Cache\\do.dat"), "Delivery Optimization cache -> listed");
        Check(HasPathEnding("Logs\\CBS\\CBS.log") && !HasPathEnding("CBS_recent.log"), "old logs only");
        Check(HasPathEnding("Logs\\DISM\\dism.old"), "old DISM log -> listed");

        Check(HasPathEnding("Downloads\\old_setup.exe") && Find("old_setup.exe").Risk == RiskLevel.Medium, "old installer -> medium");
        Check(HasPathEnding("Downloads\\old_backup.zip"), "old zip -> listed");
        Check(!HasPathEnding("fresh_setup.exe"), "fresh installer -> ignored");
        Check(HasPathEnding("Downloads\\sub\\deeper\\old_tool.msi"), "nested old installer -> listed");
        Check(!HasPathEnding("keep_important.pdf"), "random old PDF in Downloads is not treated as an installer");
        Check(HasPathEnding("old_root_installer.msi") && !HasPathEnding("fresh_root_installer.exe"), "drive-root installers filtered by age");
        Check(HasPathEnding("迅雷下载\\old_thunder.zip"), "known Thunder download folder -> scanned");

        SuggestionItem bigVideo = Find("Videos\\big_old.mkv");
        Check(bigVideo != null && bigVideo.Risk == RiskLevel.High && bigVideo.Category == "大体积旧文件", "large old video -> high");
        Check(HasPathEnding("Videos\\2020\\trip.mov"), "nested large old video -> high");
        Check(!HasPathEnding("big_recent.mp4"), "recent large video -> ignored");
        Check(!HasPathEnding("keep.docx") && !HasPathEnding("small_old.mp3"), "small personal files -> ignored");
        Check(HasPathEnding("Documents\\thesis_old.pdf"), "large old document -> high");
        Check(HasPathEnding("\\big_old.mp4"), "large old root file -> high");
        Check(!HasPathEnding("big_old_unknown.xyz"), "unknown large extension -> not classified as high");

        bool leaked = false;
        foreach (SuggestionItem item in _outcome.Items)
        {
            if (item.Path.IndexOf("junction_to_protected", StringComparison.OrdinalIgnoreCase) >= 0
                || item.Path.IndexOf("do_not_touch", StringComparison.OrdinalIgnoreCase) >= 0) leaked = true;
        }
        Check(!leaked, "scanner did not follow the junction to protected files");
        Check(File.Exists(Path.Combine(_protected, "do_not_touch.mp4")), "protected file remains untouched by scanning");
    }

    private static void TestOrderingAndFormatting()
    {
        Console.WriteLine("[Ordering]");
        bool sorted = true;
        for (int i = 1; i < _outcome.Items.Count; i++)
        {
            SuggestionItem a = _outcome.Items[i - 1];
            SuggestionItem b = _outcome.Items[i];
            if (a.Risk > b.Risk) sorted = false;
            if (a.Risk == b.Risk && a.Size < b.Size) sorted = false;
        }
        Check(sorted, "risk ascending (low to high), size descending inside each risk");
        int firstHigh = -1;
        for (int i = 0; i < _outcome.Items.Count; i++)
        {
            if (_outcome.Items[i].Risk == RiskLevel.High) { firstHigh = i; break; }
        }
        bool highAtEnd = true;
        for (int i = 0; i < _outcome.Items.Count; i++)
        {
            if (i < firstHigh && _outcome.Items[i].Risk == RiskLevel.High) highAtEnd = false;
            if (firstHigh >= 0 && i > firstHigh && _outcome.Items[i].Risk != RiskLevel.High) highAtEnd = false;
        }
        Check(firstHigh >= 0 && highAtEnd, "high-risk review candidates come last");
        Check(Fmt.Bytes(0) == "0 B" && Fmt.Bytes(1024) == "1 KB" && Fmt.Bytes(3L * 1024 * 1024) == "3 MB", "size formatting");
        Check(Fmt.Count(12345).Replace(",", "").Contains("12345"), "count formatting");
        Check(RiskInfo.SidebarHint().Contains("不是文件好坏"), "risk explanation present");
    }

    private static void TestEmptyAndDeepOff()
    {
        Console.WriteLine("[Deep scan switch]");
        string empty = Path.Combine(_testsRoot, "empty-sandbox");
        if (Directory.Exists(empty)) Directory.Delete(empty, true);
        Directory.CreateDirectory(empty);
        File.WriteAllText(Path.Combine(empty, ".qingpan-sandbox"), "marker");
        ScanEnvironment emptyEnv;
        string err;
        if (!ScanEnvironmentFactory.TryCreateSandbox(empty, out emptyEnv, out err)) throw new Exception(err);
        emptyEnv.DeepScan = false;
        ScanOutcome emptyOutcome = new CleanupScanner(emptyEnv).Scan(null, CancellationToken.None);
        Check(emptyOutcome.ErrorMessage == null && emptyOutcome.Items.Count == 0, "empty sandbox produces an empty result without error");
        Check(!emptyOutcome.DeepScanRequested, "deep scan off is recorded");
        Directory.Delete(empty, true);

        ScanEnvironment shallowEnv;
        ScanEnvironmentFactory.TryCreateSandbox(_sandbox, out shallowEnv, out err);
        shallowEnv.DeepScan = false;
        ScanOutcome shallow = new CleanupScanner(shallowEnv).Scan(null, CancellationToken.None);
        bool anyHigh = false;
        foreach (SuggestionItem item in shallow.Items) if (item.Risk == RiskLevel.High) anyHigh = true;
        Check(shallow.Items.Count > 5 && !anyHigh, "deep scan off lists no high-risk review candidates");
    }

    private static void TestCancellation()
    {
        Console.WriteLine("[Cancellation]");
        CancellationTokenSource cts = new CancellationTokenSource();
        ScanOutcome result = new CleanupScanner(_env).Scan(delegate(ScanProgress p)
        {
            if (p.Percent >= 18 && !cts.IsCancellationRequested) cts.Cancel();
        }, cts.Token);
        Check(result.WasCancelled && result.ErrorMessage == null, "cancellation stops the scan cleanly");
    }

    private static SuggestionItem FreshScanFor(string suffix)
    {
        ScanOutcome fresh = new CleanupScanner(_env).Scan(null, CancellationToken.None);
        foreach (SuggestionItem item in fresh.Items)
        {
            if (item.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return item;
        }
        return null;
    }

    private static void TestDeletions()
    {
        Console.WriteLine("[Deletion]");
        SuggestionItem oldTmp = Find("Temp\\old.tmp");
        DeleteOutcome permanent = DeletionService.Delete(new List<SuggestionItem> { oldTmp }, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        Check(permanent.Results.Count == 1 && permanent.Results[0].Status == DeleteResultStatus.PermanentlyDeleted, "permanent delete succeeds for one listed file");
        Check(!File.Exists(oldTmp.Path), "permanent delete removed only the chosen temp file");
        Check(permanent.LogPath != null && File.Exists(permanent.LogPath) && File.ReadAllText(permanent.LogPath).Contains("已永久删除"), "permanent delete wrote a log entry");

        SuggestionItem probe = Find("qingpan_recycle_probe_f3a9.tmp");
        Check(probe != null, "recycle probe file was found by the scanner");
        DeleteOutcome recycled = DeletionService.Delete(new List<SuggestionItem> { probe }, DeleteMode.Recycle, _env.AppDataDir, null, CancellationToken.None);
        if (recycled.Results[0].Status != DeleteResultStatus.Recycled)
        {
            Console.WriteLine("  recycle detail: " + recycled.Results[0].Message);
        }
        Check(recycled.Results[0].Status == DeleteResultStatus.Recycled, "recycle uses IFileOperation recycle-or-fail and succeeds for a normal file");
        Check(!File.Exists(probe.Path), "recycled probe is no longer at its original path");

        SuggestionItem update = Find("update.cab");
        File.SetLastWriteTimeUtc(update.Path, DateTime.UtcNow);
        DeleteOutcome changed = DeletionService.Delete(new List<SuggestionItem> { update }, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        Check(changed.Results[0].Status == DeleteResultStatus.ChangedSinceScan, "file changed after scan is skipped");
        Check(File.Exists(update.Path), "changed file was not deleted");

        SuggestionItem missing = Find("drive_old.tmp");
        File.Delete(missing.Path);
        DeleteOutcome missingOutcome = DeletionService.Delete(new List<SuggestionItem> { missing }, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        Check(missingOutcome.Results[0].Status == DeleteResultStatus.AlreadyMissing, "already-missing file is reported as missing");

        string junctionFile = Path.Combine(_sandbox, "Profile", "Videos", "junction_to_protected", "do_not_touch.mp4");
        FileInfo jf = new FileInfo(junctionFile);
        SuggestionItem malicious = new SuggestionItem();
        malicious.Path = junctionFile;
        malicious.Size = jf.Length;
        malicious.LastWriteUtc = jf.LastWriteTimeUtc;
        DeleteOutcome blocked = DeletionService.Delete(new List<SuggestionItem> { malicious }, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        Check(blocked.Results[0].Status == DeleteResultStatus.BlockedBySafetyCheck, "deletion guard blocks a file reached through a junction");
        Check(File.Exists(Path.Combine(_protected, "do_not_touch.mp4")), "protected file behind the junction is untouched");

        SuggestionItem lockedItem = Find("win_old.tmp");
        DeleteOutcome lockedOutcome;
        using (FileStream hold = new FileStream(lockedItem.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            lockedOutcome = DeletionService.Delete(new List<SuggestionItem> { lockedItem }, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        }
        Check(lockedOutcome.Results[0].Status == DeleteResultStatus.Failed, "a file locked by another process fails without being forced");
        Check(File.Exists(lockedItem.Path), "locked file still exists after failure");

        // A list with mixed outcomes must keep going.
        SuggestionItem oldNested = FreshScanFor("old_nested.tmp");
        List<SuggestionItem> mixed = new List<SuggestionItem> { lockedItem, oldNested };
        DeleteOutcome mixedOutcome;
        using (FileStream holdAgain = new FileStream(lockedItem.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            mixedOutcome = DeletionService.Delete(mixed, DeleteMode.Permanent, _env.AppDataDir, null, CancellationToken.None);
        }
        Check(mixedOutcome.Results.Count == 2, "mixed list processes every selected item");
        Check(mixedOutcome.Results[0].Status == DeleteResultStatus.Failed && mixedOutcome.Results[1].Status == DeleteResultStatus.PermanentlyDeleted, "failure on one file does not stop the next file");

        // Empty selection must not create a log or fail.
        DeleteOutcome none = DeletionService.Delete(new List<SuggestionItem>(), DeleteMode.Recycle, _env.AppDataDir, null, CancellationToken.None);
        Check(none.Results.Count == 0 && none.LogPath != null, "empty selection is a harmless no-op");

        Check(Directory.GetFiles(Path.Combine(_env.AppDataDir, "logs"), "cleanup-*.log").Length >= 2, "operation logs were written in the app data directory");
        Check(File.Exists(Path.Combine(_protected, "do_not_touch.mp4")), "protected folder remains intact after all deletion tests");
    }
}

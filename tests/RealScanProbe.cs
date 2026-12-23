using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using QingPan;

internal static class RealScanProbe
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        ScanEnvironment env = ScanEnvironmentFactory.CreateDefault();
        if (args != null && args.Length > 0)
        {
            string selected = (args[0] ?? string.Empty).Trim();
            if (selected.Length == 2 && selected[1] == ':') selected += "\\";
            if (selected.Length == 3) selected = char.ToUpperInvariant(selected[0]) + selected.Substring(1);
            if (!PathSafety.IsAllowedDriveRoot(selected))
            {
                Console.WriteLine("Not a selectable local disk root: " + selected);
                return 2;
            }
            env.DriveRoots.Clear();
            env.DriveRoots.Add(selected);
            Console.WriteLine("SelectedDrive=" + selected);
        }
        Console.WriteLine("Real read-only scan probe (does not delete or modify files)");
        Console.WriteLine("WindowsDir=" + env.WindowsDir);
        Console.WriteLine("Downloads=" + env.DownloadsDir);
        Console.WriteLine("Drives=" + string.Join(", ", env.DriveRoots.ToArray()));
        int last = -1;
        CleanupScanner scanner = new CleanupScanner(env);
        ScanOutcome o = scanner.Scan(delegate(ScanProgress p)
        {
            if (p.Percent >= last + 10 || p.Percent == 100)
            {
                last = p.Percent;
                Console.WriteLine("  [" + p.Percent + "%] " + p.Phase + " | " + p.Detail);
            }
        }, CancellationToken.None);
        Console.WriteLine("error=" + (o.ErrorMessage ?? "<none>") + " cancelled=" + o.WasCancelled);
        Console.WriteLine("duration=" + o.Duration.TotalSeconds.ToString("0.0") + "s files=" + o.FilesChecked
            + " dirs=" + o.DirectoriesChecked + " denied=" + o.AccessDenied + " candidates=" + o.TotalCandidates
            + " listed=" + o.Items.Count + " truncated=" + o.DeepScanTruncated);
        foreach (DriveSnapshot d in o.Drives)
        {
            Console.WriteLine("drive " + d.DisplayLabel + " exists=" + d.Exists + " free=" + Fmt.Bytes(d.FreeBytes) + " total=" + Fmt.Bytes(d.TotalBytes));
        }
        Dictionary<string, int> counts = new Dictionary<string, int>();
        Dictionary<string, long> bytes = new Dictionary<string, long>();
        foreach (SuggestionItem item in o.Items)
        {
            if (!counts.ContainsKey(item.Category)) { counts[item.Category] = 0; bytes[item.Category] = 0; }
            counts[item.Category]++;
            bytes[item.Category] += item.Size;
        }
        foreach (string key in counts.Keys)
        {
            Console.WriteLine("category " + key + ": " + counts[key] + " items, " + Fmt.Bytes(bytes[key]));
        }
        int shown = 0;
        foreach (SuggestionItem item in o.Items)
        {
            if (shown++ >= 12) break;
            Console.WriteLine("  " + RiskInfo.Name(item.Risk) + " | " + item.Category + " | " + Fmt.Bytes(item.Size) + " | " + item.Path);
        }
        foreach (string w in o.Warnings) Console.WriteLine("warning: " + w);
        return o.ErrorMessage == null ? 0 : 1;
    }
}

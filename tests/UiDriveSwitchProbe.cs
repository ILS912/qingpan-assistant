using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using QingPan;

/// <summary>
/// Read-only in-process UI check with the real disk list: choose one disk, scan it,
/// then reopen the chooser, switch to another disk and verify that no old suggestions
/// leak into the new scan. It never selects a suggestion and never deletes anything.
/// </summary>
internal static class UiDriveSwitchProbe
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> Failures = new List<string>();
    private static Timer _timer;
    private static MainForm _form;
    private static ScanEnvironment _env;
    private static int _stage;
    private static DateTime _deadline;
    private static bool _inTick;
    private static string _firstRoot;
    private static string _secondRoot;
    private static int _firstItemCount;
    private static bool _resetObserved;

    [STAThread]
    private static int Main()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        List<DriveSnapshot> drives = DriveCatalog.GetAvailableDrives();
        if (drives.Count < 2)
        {
            Console.WriteLine("SKIP: this read-only UI switch probe needs at least two local disks; found " + drives.Count);
            return 0;
        }
        _firstRoot = drives[1].Root;
        _secondRoot = drives[0].Root;
        _env = ScanEnvironmentFactory.CreateDefault();
        _form = new MainForm(_env, new string[0]);
        _form.ShowInTaskbar = false;
        _timer = new Timer();
        _timer.Interval = 120;
        _timer.Tick += Tick;
        _deadline = DateTime.UtcNow.AddSeconds(120);
        _timer.Start();
        Application.Run(_form);
        _timer.Stop();
        _timer.Dispose();

        Console.WriteLine();
        Console.WriteLine("UI DRIVE-SWITCH PASSED " + _passed + ", FAILED " + _failed);
        foreach (string failure in Failures) Console.WriteLine("  FAIL: " + failure);
        return _failed == 0 ? 0 : 1;
    }

    private static void Tick(object sender, EventArgs e)
    {
        if (_inTick) return;
        _inTick = true;
        try
        {
            if (DateTime.UtcNow > _deadline && _stage < 4)
            {
                Check(false, "real-disk switch flow finished before timeout (stage " + _stage + ")");
                Finish();
                return;
            }
            if (_stage == 0)
            {
                DriveSelectionDialog dialog = FindOpenForm<DriveSelectionDialog>();
                if (dialog == null) return;
                ListBox list = FindControl<ListBox>(dialog);
                Check(list != null && list.Items.Count == DriveCatalog.GetAvailableDrives().Count,
                    "startup chooser lists every runtime-discovered local disk");
                int firstIndex = FindIndex(list, _firstRoot);
                Check(firstIndex >= 0, "first test disk is present in the startup chooser");
                if (list == null || firstIndex < 0) { Finish(); return; }
                list.SelectedIndex = firstIndex;
                Button ok = FindButton(dialog, "开始扫描");
                Check(ok != null && ok.Enabled, "choosing the first disk enables its scan");
                _stage = 1;
                _deadline = DateTime.UtcNow.AddSeconds(60);
                if (ok != null) ok.PerformClick();
            }
            else if (_stage == 1)
            {
                if (GetField<bool>(_form, "_scanBusy") || !GetField<bool>(_form, "_hasScanned")) return;
                ScanOutcome outcome = GetField<ScanOutcome>(_form, "_lastOutcome");
                Check(outcome != null && outcome.ErrorMessage == null && !outcome.WasCancelled,
                    "first chosen disk scan completed cleanly on real data");
                Check(_env.DriveRoots.Count == 1 && SamePath(_env.DriveRoots[0], _firstRoot),
                    "first chosen disk is the only scan root");
                Check(outcome != null && AllUnder(outcome.Items, _firstRoot),
                    "first scan suggestions belong only to the first chosen disk");
                Check(outcome != null && GetField<BufferedGrid>(_form, "_grid").Rows.Count == outcome.Items.Count,
                    "first scan grid shows every suggestion in its list");
                _firstItemCount = outcome == null ? 0 : outcome.Items.Count;

                ModernButton rescan = GetField<ModernButton>(_form, "_rescanButton");
                _stage = 2;
                _deadline = DateTime.UtcNow.AddSeconds(20);
                _form.BeginInvoke(new MethodInvoker(delegate { rescan.PerformClick(); }));
            }
            else if (_stage == 2)
            {
                DriveSelectionDialog dialog = FindOpenForm<DriveSelectionDialog>();
                if (dialog == null) return;
                ListBox list = FindControl<ListBox>(dialog);
                int selected = list == null ? -1 : list.SelectedIndex;
                Check(list != null && selected >= 0 && list.Items[selected] is DriveSnapshot
                    && SamePath(((DriveSnapshot)list.Items[selected]).Root, _firstRoot),
                    "rescan chooser preselects the first chosen disk");
                Check(GetField<List<SuggestionItem>>(_form, "_items").Count == _firstItemCount
                    && GetField<object>(_form, "_lastOutcome") != null,
                    "first disk results remain visible while the rescan chooser is open");
                int secondIndex = FindIndex(list, _secondRoot);
                Check(secondIndex >= 0, "a different local disk is available to switch to");
                if (list == null || secondIndex < 0) { Finish(); return; }
                list.SelectedIndex = secondIndex;
                Button ok = FindButton(dialog, "重新扫描");
                Check(ok != null && ok.Enabled, "switching to the second disk enables rescan");
                _stage = 3;
                _deadline = DateTime.UtcNow.AddSeconds(60);
                if (ok != null) ok.PerformClick();
            }
            else if (_stage == 3)
            {
                bool busy = GetField<bool>(_form, "_scanBusy");
                bool scanned = GetField<bool>(_form, "_hasScanned");
                if (!_resetObserved && busy)
                {
                    _resetObserved = true;
                    Check(GetField<object>(_form, "_lastOutcome") == null
                        && GetField<List<SuggestionItem>>(_form, "_items").Count == 0
                        && !scanned,
                        "switching disks clears the previous disk's suggestions before scanning again");
                    Check(_env.DriveRoots.Count == 1 && SamePath(_env.DriveRoots[0], _secondRoot),
                        "switching disks replaces the active scan root");
                }
                if (busy || !scanned) return;
                ScanOutcome outcome = GetField<ScanOutcome>(_form, "_lastOutcome");
                Check(_resetObserved, "the reset state was observable while the second disk scan was running");
                Check(outcome != null && outcome.ErrorMessage == null && !outcome.WasCancelled,
                    "second chosen disk scan completed cleanly on real data");
                Check(outcome != null && AllUnder(outcome.Items, _secondRoot),
                    "second scan suggestions belong only to the newly chosen disk");
                Check(outcome != null && GetField<BufferedGrid>(_form, "_grid").Rows.Count == outcome.Items.Count,
                    "second scan grid renders every suggestion without truncation (" + (outcome == null ? 0 : outcome.Items.Count) + " rows)");
                Check(GetField<string>(_form, "_lastScannedDriveRoot") == _secondRoot,
                    "last scanned disk state points at the newly chosen disk");
                _stage = 4;
                Finish();
            }
        }
        catch (Exception ex)
        {
            Check(false, "drive-switch UI flow raised: " + ex);
            Finish();
        }
        finally
        {
            _inTick = false;
        }
    }

    private static bool AllUnder(List<SuggestionItem> items, string root)
    {
        if (items == null) return false;
        foreach (SuggestionItem item in items)
        {
            if (!PathSafety.IsWithinAnyRoot(item.Path, new string[] { root })) return false;
        }
        return true;
    }

    private static int FindIndex(ListBox list, string root)
    {
        if (list == null) return -1;
        for (int i = 0; i < list.Items.Count; i++)
        {
            DriveSnapshot snapshot = list.Items[i] as DriveSnapshot;
            if (snapshot != null && SamePath(snapshot.Root, root)) return i;
        }
        return -1;
    }

    private static void Finish()
    {
        try { _timer.Stop(); } catch { }
        try
        {
            DriveSelectionDialog open = FindOpenForm<DriveSelectionDialog>();
            if (open != null) open.Close();
        }
        catch { }
        try { if (_form != null && !_form.IsDisposed) _form.Close(); } catch { }
    }

    private static T FindOpenForm<T>() where T : Form
    {
        foreach (Form form in Application.OpenForms)
        {
            T match = form as T;
            if (match != null) return match;
        }
        return null;
    }

    private static T FindControl<T>(Control root) where T : Control
    {
        if (root == null) return null;
        T direct = root as T;
        if (direct != null) return direct;
        foreach (Control child in root.Controls)
        {
            T nested = FindControl<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private static Button FindButton(Control root, string text)
    {
        foreach (Button button in EnumerateButtons(root))
        {
            if (button.Text == text) return button;
        }
        return null;
    }

    private static IEnumerable<Button> EnumerateButtons(Control root)
    {
        if (root == null) yield break;
        foreach (Control child in root.Controls)
        {
            Button button = child as Button;
            if (button != null) yield return button;
            foreach (Button nested in EnumerateButtons(child)) yield return nested;
        }
    }

    private static T GetField<T>(object instance, string name)
    {
        FieldInfo field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null) throw new InvalidOperationException("Missing field " + name);
        return (T)field.GetValue(instance);
    }

    private static bool SamePath(string left, string right)
    {
        return string.Equals(Path.GetFullPath(left).TrimEnd('\\'), Path.GetFullPath(right).TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);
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
}

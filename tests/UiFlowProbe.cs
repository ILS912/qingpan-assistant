using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using QingPan;

/// <summary>
/// In-process UI flow check. It drives the real MainForm with normal WinForms events:
/// startup dialog -> choose -> scan -> rescan chooser -> cancel rescan.
/// It never deletes anything. Intended for a guarded --sandbox directory only.
/// </summary>
internal static class UiFlowProbe
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> Failures = new List<string>();
    private static Timer _timer;
    private static MainForm _form;
    private static ScanEnvironment _env;
    private static string _sandbox;
    private static string _outDir;
    private static int _stage;
    private static DateTime _deadline;
    private static bool _inTick;
    private static int _initialItemCount;

    [STAThread]
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        _sandbox = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Environment.CurrentDirectory, "uisandbox");
        _outDir = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(Environment.CurrentDirectory, "screenshots");
        Directory.CreateDirectory(_outDir);
        string error;
        if (!ScanEnvironmentFactory.TryCreateSandbox(_sandbox, out _env, out error))
        {
            Console.WriteLine("FAIL sandbox: " + error);
            return 2;
        }

        _form = new MainForm(_env, new string[0]);
        _form.ShowInTaskbar = false;
        _timer = new Timer();
        _timer.Interval = 120;
        _timer.Tick += Tick;
        _deadline = DateTime.UtcNow.AddSeconds(35);
        _timer.Start();
        Application.Run(_form);
        _timer.Stop();
        _timer.Dispose();

        Console.WriteLine();
        Console.WriteLine("UI FLOW PASSED " + _passed + ", FAILED " + _failed);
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
                Check(false, "UI flow finished before timeout (stage " + _stage + ")");
                Finish();
                return;
            }

            if (_stage == 0)
            {
                DriveSelectionDialog dialog = FindOpenForm<DriveSelectionDialog>();
                if (dialog == null) return;
                Check(!GetField<bool>(_form, "_scanBusy"), "no scan starts before a disk is chosen");
                Check(GetField<int>(_form, "_scanVersion") == 0, "scan version is untouched while the startup chooser is open");
                Check(GetField<bool>(_form, "_hasScanned") == false && GetField<object>(_form, "_lastOutcome") == null,
                    "startup chooser opens before any scan result exists");

                ListBox list = FindControl<ListBox>(dialog);
                Check(list != null && list.Items.Count == 1, "sandbox chooser lists its single test directory");
                Check(list != null && list.SelectedIndex == -1, "startup chooser makes the user pick a disk (no default scan target)");
                Button ok = FindButton(dialog, "开始扫描");
                Check(ok != null && !ok.Enabled, "start scan button is disabled until a disk is selected");
                Capture(dialog, Path.Combine(_outDir, "preview-drive-select.png"));

                if (list != null && list.Items.Count > 0)
                {
                    list.SelectedIndex = 0;
                    Application.DoEvents();
                }
                Check(ok != null && ok.Enabled, "selecting a disk enables the start scan button");
                Check(list != null && list.SelectedIndex >= 0 && list.Items[list.SelectedIndex] is DriveSnapshot,
                    "the chooser exposes the selected disk snapshot");
                Capture(dialog, Path.Combine(_outDir, "preview-drive-select-selected.png"));
                if (ok != null && ok.Enabled)
                {
                    _stage = 1;
                    _deadline = DateTime.UtcNow.AddSeconds(35);
                    ok.PerformClick();
                }
            }
            else if (_stage == 1)
            {
                if (!GetField<bool>(_form, "_scanBusy") && GetField<bool>(_form, "_hasScanned")
                    && GetField<object>(_form, "_lastOutcome") != null)
                {
                    ScanOutcome outcome = GetField<ScanOutcome>(_form, "_lastOutcome");
                    Check(outcome.ErrorMessage == null && !outcome.WasCancelled, "chosen disk scan completed cleanly");
                    Check(_env.DriveRoots.Count == 1 && SamePath(_env.DriveRoots[0], _sandbox),
                        "the chosen sandbox directory is the only active scan root");
                    Check(!string.IsNullOrEmpty(_env.SelectedVolumeIdentity)
                        && DriveCatalog.VolumeMatches(_sandbox, _env.SelectedVolumeIdentity),
                        "the chosen disk's volume identity was recorded and still matches");
                    Check(outcome.Drives.Count == 1 && outcome.Drives[0].IsSandbox, "the result shows the chosen test-disk snapshot");
                    Check(outcome.Items.Count > 0, "chosen disk produced reviewable suggestions (" + outcome.Items.Count + ")");
                    bool allInScope = true;
                    foreach (SuggestionItem item in outcome.Items)
                    {
                        if (!PathSafety.IsWithinAnyRoot(item.Path, _env.DriveRoots)) allInScope = false;
                    }
                    Check(allInScope, "every suggestion is inside the chosen disk");
                    Check(GetField<string>(_form, "_selectedDriveDisplay") == "沙盒", "scanning state uses the chosen disk name");
                    _initialItemCount = outcome.Items.Count;
                    Capture(_form, Path.Combine(_outDir, "main-sandbox-new.png"));

                    ModernButton rescan = GetField<ModernButton>(_form, "_rescanButton");
                    _stage = 2;
                    _deadline = DateTime.UtcNow.AddSeconds(15);
                    _form.BeginInvoke(new MethodInvoker(delegate { rescan.PerformClick(); }));
                }
            }
            else if (_stage == 2)
            {
                DriveSelectionDialog dialog = FindOpenForm<DriveSelectionDialog>();
                if (dialog == null) return;
                Check(dialog.Text.IndexOf("重新选择", StringComparison.Ordinal) >= 0, "rescan opens the chooser again");
                ListBox list = FindControl<ListBox>(dialog);
                Check(list != null && list.Items.Count == 1 && list.SelectedIndex == 0,
                    "rescan chooser preselects the same disk for convenience");
                Button cancel = FindButton(dialog, "取消");
                Check(cancel != null, "disk chooser has a cancel action");
                _stage = 3;
                _deadline = DateTime.UtcNow.AddSeconds(15);
                if (cancel != null) cancel.PerformClick();
            }
            else if (_stage == 3)
            {
                List<SuggestionItem> items = GetField<List<SuggestionItem>>(_form, "_items");
                Check(GetField<bool>(_form, "_hasScanned") && items != null && items.Count == _initialItemCount,
                    "cancelling rescan keeps the previous results intact");
                Check(GetField<bool>(_form, "_scanBusy") == false, "cancelling the rescan chooser does not start another scan");
                _stage = 4;
                Finish();
            }
        }
        catch (Exception ex)
        {
            Check(false, "UI flow raised: " + ex);
            Finish();
        }
        finally
        {
            _inTick = false;
        }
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
        foreach (Button button in EnumerateControls<Button>(root))
        {
            if (button.Text == text) return button;
        }
        foreach (Button button in EnumerateControls<Button>(root))
        {
            if (!string.IsNullOrEmpty(button.Text) && button.Text.IndexOf(text, StringComparison.Ordinal) >= 0) return button;
        }
        return null;
    }

    private static IEnumerable<T> EnumerateControls<T>(Control root) where T : Control
    {
        if (root == null) yield break;
        foreach (Control child in root.Controls)
        {
            T match = child as T;
            if (match != null) yield return match;
            foreach (T nested in EnumerateControls<T>(child)) yield return nested;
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

    private static void Capture(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
            bitmap.Save(path, ImageFormat.Png);
        }
        Console.WriteLine("captured " + path);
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

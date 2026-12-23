using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using QingPan;

internal static class UiPreview
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string outDir = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "screenshots");

        if (Array.IndexOf(args, "--help-visible") >= 0)
        {
            HelpDialog help = new HelpDialog(ScanEnvironmentFactory.CreateDefault(), "1.1.0");
            help.StartPosition = FormStartPosition.Manual;
            help.Location = new Point(120, 60);
            Timer autoClose = new Timer();
            autoClose.Interval = 12000;
            autoClose.Tick += delegate { autoClose.Stop(); help.Close(); };
            autoClose.Start();
            Application.Run(help);
            return;
        }
        Directory.CreateDirectory(outDir);

        if (Array.IndexOf(args, "--drive-select") >= 0)
        {
            List<DriveSnapshot> drives = DriveCatalog.GetAvailableDrives();
            using (DriveSelectionDialog dialog = new DriveSelectionDialog(drives, null, false))
            {
                Render(dialog, Path.Combine(outDir, "preview-drive-select.png"));
            }
            Console.WriteLine("drive selection preview written to " + outDir + " (" + drives.Count.ToString() + " disks)");
            return;
        }

        List<SuggestionItem> items = new List<SuggestionItem>();
        items.Add(Fake("old_cache.tmp", "临时文件", RiskLevel.Low, 42L * 1024L * 1024L));
        items.Add(Fake("f_000001", "浏览器缓存", RiskLevel.Low, 18L * 1024L * 1024L));
        items.Add(Fake("Report.wer", "错误报告与崩溃转储", RiskLevel.Medium, 230L * 1024L));
        items.Add(Fake("old_setup.exe", "旧安装包与压缩包", RiskLevel.Medium, 96L * 1024L * 1024L));
        items.Add(Fake("2025_trip_old.mkv", "大体积旧文件", RiskLevel.High, 860L * 1024L * 1024L));

        using (ConfirmDeleteDialog d = new ConfirmDeleteDialog(items, DeleteMode.Recycle))
        {
            Render(d, Path.Combine(outDir, "preview-confirm-recycle.png"));
        }
        using (ConfirmDeleteDialog d = new ConfirmDeleteDialog(items, DeleteMode.Permanent))
        {
            Render(d, Path.Combine(outDir, "preview-confirm-permanent.png"));
        }

        DeleteOutcome outcome = new DeleteOutcome();
        outcome.Mode = DeleteMode.Recycle;
        outcome.LogPath = @"C:\Users\Demo\AppData\Local\QingPanAssistant\logs\cleanup-20261218-153000-123.log";
        outcome.Results.Add(Res("C:\\Users\\Demo\\AppData\\Local\\Temp\\old_cache.tmp", DeleteResultStatus.Recycled, 42L * 1024L * 1024L, "已移到回收站。"));
        outcome.Results.Add(Res("C:\\Users\\Demo\\AppData\\Local\\Microsoft\\Edge\\User Data\\Default\\Cache\\f_000001", DeleteResultStatus.Recycled, 18L * 1024L * 1024L, "已移到回收站。"));
        outcome.Results.Add(Res("C:\\Users\\Demo\\AppData\\Local\\Temp\\nested\\locked.tmp", DeleteResultStatus.Failed, 9L * 1024L * 1024L, "无法移到回收站：文件可能正在被其他程序使用。"));
        outcome.Results.Add(Res("C:\\Users\\Demo\\AppData\\Local\\Temp\\gone.tmp", DeleteResultStatus.AlreadyMissing, 1000, "扫描后文件已不在原位置，无需再处理。"));
        using (ResultDialog d = new ResultDialog(outcome, DeleteMode.Recycle))
        {
            Render(d, Path.Combine(outDir, "preview-result-partial.png"));
        }

        ScanEnvironment helpEnv = ScanEnvironmentFactory.CreateDefault();
        using (HelpDialog d = new HelpDialog(helpEnv, "1.1.0"))
        {
            // RichTextBox does not draw through DrawToBitmap; capture the visible dialog instead.
            RenderFromScreen(d, Path.Combine(outDir, "preview-help.png"));
        }
        Console.WriteLine("preview written to " + outDir);
    }

    private static SuggestionItem Fake(string name, string category, RiskLevel risk, long size)
    {
        SuggestionItem item = new SuggestionItem();
        item.Name = name;
        item.Path = @"C:\Users\Demo\AppData\Local\Temp\" + name;
        item.Category = category;
        item.Risk = risk;
        item.Size = size;
        item.LastWriteUtc = DateTime.UtcNow.AddDays(-40);
        item.Reason = "预览用测试数据，不是真实扫描结果。";
        return item;
    }

    private static DeleteFileResult Res(string path, DeleteResultStatus status, long size, string message)
    {
        DeleteFileResult r = new DeleteFileResult();
        r.Path = path;
        r.Status = status;
        r.Size = size;
        r.Message = message;
        return r;
    }

    private static void Render(Form form, string pngPath)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.ShowInTaskbar = false;
        form.Location = new Point(-20000, -20000);
        form.Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(100);
        Application.DoEvents();
        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
            bmp.Save(pngPath, ImageFormat.Png);
        }
        form.Close();
        Application.DoEvents();
    }

    private static void RenderFromScreen(Form form, string pngPath)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(40, 40);
        form.ShowInTaskbar = false;
        form.Show();
        form.BringToFront();
        Application.DoEvents();
        System.Threading.Thread.Sleep(250);
        Application.DoEvents();
        Point clientOrigin = form.PointToScreen(Point.Empty);
        using (Bitmap bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(clientOrigin, Point.Empty, form.ClientSize, CopyPixelOperation.SourceCopy);
            }
            bmp.Save(pngPath, ImageFormat.Png);
        }
        form.Close();
        Application.DoEvents();
    }
}

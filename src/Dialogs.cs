using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QingPan
{
    internal static class DialogUi
    {
        public static Label Label(string text, float size, FontStyle style, Color color, Color backColor)
        {
            Label label = new Label();
            label.Text = text ?? string.Empty;
            label.Font = Theme.UiFont(size, style);
            label.ForeColor = color;
            label.BackColor = backColor;
            label.AutoSize = false;
            label.UseMnemonic = false;
            label.AutoEllipsis = false;
            return label;
        }

        public static string StatusText(DeleteResultStatus status)
        {
            switch (status)
            {
                case DeleteResultStatus.Failed: return "失败";
                case DeleteResultStatus.ChangedSinceScan: return "扫描后已变化";
                case DeleteResultStatus.BlockedBySafetyCheck: return "安全检查拒绝";
                case DeleteResultStatus.NotProcessed: return "未处理";
                case DeleteResultStatus.AlreadyMissing: return "已不存在";
                case DeleteResultStatus.Recycled: return "已移到回收站";
                case DeleteResultStatus.PermanentlyDeleted: return "已永久删除";
                default: return status.ToString();
            }
        }
    }

    public sealed class BannerView : Control
    {
        private string _text = string.Empty;
        private bool _warning;

        public string BannerText { get { return _text; } set { _text = value ?? string.Empty; Invalidate(); } }
        public bool Warning { get { return _warning; } set { _warning = value; Invalidate(); } }

        public BannerView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.Prepare(g);
            Color fill = _warning ? Theme.HighSoft : Theme.AccentSoft;
            Color line = _warning ? Color.FromArgb(243, 204, 208) : Color.FromArgb(204, 224, 254);
            Color ink = _warning ? Theme.High : Theme.AccentDark;
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillAndStrokeRound(g, fill, line, bounds, Theme.Scale(this, 10f), 1f);
            int icon = Theme.P(this, 17f);
            Theme.DrawGlyph(g, new RectangleF(Theme.P(this, 12f), (Height - icon) / 2f, icon, icon),
                _warning ? Glyph.Warning : Glyph.Info, ink);
            int left = Theme.P(this, 36f);
            Rectangle textRect = new Rectangle(left, 0, Math.Max(0, Width - left - Theme.P(this, 10f)), Height);
            Theme.DrawText(g, _text, Theme.UiFont(8.45f, FontStyle.Regular), ink, textRect,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    public sealed class ConfirmDeleteDialog : Form
    {
        private readonly List<SuggestionItem> _items;
        private readonly DeleteMode _mode;
        private readonly int _lowCount;
        private readonly int _mediumCount;
        private readonly int _highCount;
        private readonly long _totalBytes;
        private readonly bool _permanent;

        private Label _titleLabel;
        private Label _subtitleLabel;
        private CardPanel _card;
        private Label _countLabel;
        private Label _sizeLabel;
        private Label _lowLabel;
        private Label _mediumLabel;
        private Label _highLabel;
        private BannerView _banner;
        private Label _previewTitle;
        private TextBox _previewBox;
        private CheckBox _ackCheck;
        private ModernButton _cancelButton;
        private ModernButton _confirmButton;

        public ConfirmDeleteDialog(List<SuggestionItem> items, DeleteMode mode)
        {
            _items = items == null ? new List<SuggestionItem>() : new List<SuggestionItem>(items);
            _mode = mode;
            _permanent = mode == DeleteMode.Permanent;
            foreach (SuggestionItem item in _items)
            {
                _totalBytes += item.Size;
                if (item.Risk == RiskLevel.Low) _lowCount++;
                else if (item.Risk == RiskLevel.Medium) _mediumCount++;
                else _highCount++;
            }
            BuildUi();
        }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(9f, FontStyle.Regular);
            DoubleBuffered = true;
            Text = _permanent ? "确认永久删除" : "确认移到回收站";
            KeyPreview = true;

            _titleLabel = DialogUi.Label(_permanent ? "确认永久删除" : "移到回收站", 17f, FontStyle.Bold, Theme.Text, Theme.Bg);
            _subtitleLabel = DialogUi.Label(
                _permanent
                    ? "以下 " + _items.Count + " 个文件将被永久删除，不进入回收站，删除后无法恢复。"
                    : "以下 " + _items.Count + " 个文件将被移到回收站。可从回收站还原；文件仍占用磁盘空间，直到清空回收站。",
                9.1f, FontStyle.Regular, Theme.TextSecondary, Theme.Bg);
            Controls.Add(_titleLabel);
            Controls.Add(_subtitleLabel);

            _card = new CardPanel();
            _card.CanvasColor = Theme.Bg;
            _card.FillColor = Theme.Surface;
            _card.BackColor = Theme.Surface;
            _card.BorderColor = Theme.Border;
            _card.Radius = 14;
            Controls.Add(_card);

            _countLabel = DialogUi.Label(_items.Count + " 个文件", 14f, FontStyle.Bold, Theme.Text, Theme.Surface);
            _sizeLabel = DialogUi.Label("共 " + Fmt.Bytes(_totalBytes), 9.2f, FontStyle.Bold, Theme.TextSecondary, Theme.Surface);
            _sizeLabel.TextAlign = ContentAlignment.MiddleRight;
            _lowLabel = DialogUi.Label("低风险 " + _lowCount, 9f, FontStyle.Bold, Theme.Low, Theme.Surface);
            _mediumLabel = DialogUi.Label("中风险 " + _mediumCount, 9f, FontStyle.Bold, Theme.Medium, Theme.Surface);
            _highLabel = DialogUi.Label("高风险 " + _highCount, 9f, FontStyle.Bold, Theme.High, Theme.Surface);
            _card.Controls.Add(_countLabel);
            _card.Controls.Add(_sizeLabel);
            _card.Controls.Add(_lowLabel);
            _card.Controls.Add(_mediumLabel);
            _card.Controls.Add(_highLabel);

            bool hasBanner = _permanent || _highCount > 0;
            if (hasBanner)
            {
                _banner = new BannerView();
                _banner.Warning = true;
                if (_permanent)
                {
                    _banner.BannerText = _highCount > 0
                        ? "永久删除无法恢复，且其中 " + _highCount + " 项为高风险文件。请确认已核实内容并做好备份。"
                        : "永久删除无法恢复。请确认这些文件不再需要，并已做好必要备份。";
                }
                else
                {
                    _banner.BannerText = "包含 " + _highCount + " 个高风险文件。它们不是系统垃圾，请确认已核实内容；重要文件请先另行备份。";
                }
                _banner.BackColor = Theme.Surface;
                _card.Controls.Add(_banner);
            }

            _previewTitle = DialogUi.Label("将处理以下文件（预览前 6 项）", 8.9f, FontStyle.Bold, Theme.TextSecondary, Theme.Surface);
            _card.Controls.Add(_previewTitle);
            _previewBox = new TextBox();
            _previewBox.Multiline = true;
            _previewBox.ReadOnly = true;
            _previewBox.BorderStyle = BorderStyle.None;
            _previewBox.BackColor = Theme.SurfaceAlt;
            _previewBox.ForeColor = Theme.TextSecondary;
            _previewBox.Font = Theme.UiFont(8.5f, FontStyle.Regular);
            _previewBox.ScrollBars = ScrollBars.Vertical;
            _previewBox.TabStop = false;
            StringBuilder sb = new StringBuilder();
            int shown = Math.Min(6, _items.Count);
            for (int i = 0; i < shown; i++)
            {
                sb.Append("[");
                sb.Append(RiskInfo.ShortName(_items[i].Risk));
                sb.Append("] ");
                sb.Append(_items[i].Path);
                if (i < shown - 1) sb.Append("\r\n");
            }
            if (_items.Count > shown)
            {
                if (shown > 0) sb.Append("\r\n");
                sb.Append("… 以及另外 ").Append(_items.Count - shown).Append(" 个文件");
            }
            _previewBox.Text = sb.ToString();
            _card.Controls.Add(_previewBox);

            if (_permanent)
            {
                _ackCheck = new CheckBox();
                _ackCheck.Text = "我确认这些文件不再需要，并了解永久删除后无法恢复。";
                _ackCheck.Font = Theme.UiFont(9.1f, FontStyle.Regular);
                _ackCheck.ForeColor = Theme.Text;
                _ackCheck.BackColor = Theme.Bg;
                _ackCheck.AutoSize = false;
                _ackCheck.CheckedChanged += delegate { _confirmButton.Enabled = _ackCheck.Checked; };
                Controls.Add(_ackCheck);
            }

            _cancelButton = new ModernButton();
            _cancelButton.Kind = ButtonKind.Secondary;
            _cancelButton.Text = "取消";
            _cancelButton.CanvasColor = Theme.Bg;
            _cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(_cancelButton);
            _confirmButton = new ModernButton();
            _confirmButton.Kind = _permanent ? ButtonKind.Danger : ButtonKind.Primary;
            _confirmButton.Glyph = _permanent ? Glyph.Trash : Glyph.Recycle;
            _confirmButton.Text = _permanent ? "永久删除" : "移到回收站";
            _confirmButton.CanvasColor = Theme.Bg;
            _confirmButton.DialogResult = DialogResult.OK;
            _confirmButton.Enabled = !_permanent;
            Controls.Add(_confirmButton);

            // Enter/Escape always chooses the safe path. A deletion only happens when
            // the user deliberately clicks the confirmation button.
            CancelButton = _cancelButton;
            AcceptButton = _cancelButton;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _cancelButton.Focus();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            int w = Theme.P(this, 640f);
            int h = Theme.P(this, _permanent ? 526f : 500f);
            ClientSize = new Size(w, h);
            LayoutAll();
        }

        private void LayoutAll()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int side = Theme.P(this, 24f);
            _titleLabel.SetBounds(side, Theme.P(this, 18f), w - side * 2, Theme.P(this, 32f));
            _subtitleLabel.SetBounds(side, Theme.P(this, 52f), w - side * 2, Theme.P(this, 42f));

            int buttonH = Theme.P(this, 38f);
            int buttonW = Theme.P(this, 138f);
            int cancelW = Theme.P(this, 92f);
            int bottom = Theme.P(this, 20f);
            int buttonY = h - bottom - buttonH;
            int cardTop = Theme.P(this, 104f);
            int cardBottom;
            if (_permanent)
            {
                int ackH = Theme.P(this, 28f);
                int ackY = buttonY - Theme.P(this, 12f) - ackH;
                _ackCheck.SetBounds(side, ackY, w - side * 2, ackH);
                cardBottom = ackY - Theme.P(this, 12f);
            }
            else
            {
                cardBottom = buttonY - Theme.P(this, 16f);
            }
            _card.SetBounds(side, cardTop, w - side * 2, cardBottom - cardTop);
            _confirmButton.SetBounds(w - side - buttonW, buttonY, buttonW, buttonH);
            _cancelButton.SetBounds(w - side - buttonW - Theme.P(this, 10f) - cancelW, buttonY, cancelW, buttonH);

            int cw = _card.Width;
            int ch = _card.Height;
            int pad = Theme.P(this, 20f);
            _countLabel.SetBounds(pad, Theme.P(this, 14f), Theme.P(this, 260f), Theme.P(this, 30f));
            _sizeLabel.SetBounds(cw - pad - Theme.P(this, 230f), Theme.P(this, 18f), Theme.P(this, 230f), Theme.P(this, 24f));
            _lowLabel.SetBounds(pad, Theme.P(this, 51f), Theme.P(this, 120f), Theme.P(this, 22f));
            _mediumLabel.SetBounds(pad + Theme.P(this, 120f), Theme.P(this, 51f), Theme.P(this, 140f), Theme.P(this, 22f));
            _highLabel.SetBounds(pad + Theme.P(this, 260f), Theme.P(this, 51f), Theme.P(this, 140f), Theme.P(this, 22f));

            int previewY = Theme.P(this, 84f);
            if (_banner != null)
            {
                _banner.SetBounds(pad, previewY, cw - pad * 2, Theme.P(this, 48f));
                previewY += Theme.P(this, 58f);
            }
            _previewTitle.SetBounds(pad, previewY, cw - pad * 2, Theme.P(this, 20f));
            int previewTop = previewY + Theme.P(this, 24f);
            int previewHeight = Math.Max(Theme.P(this, 40f), ch - previewTop - Theme.P(this, 16f));
            _previewBox.SetBounds(pad, previewTop, cw - pad * 2, previewHeight);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_card != null) LayoutAll();
        }
    }

    public sealed class ResultSummaryCard : CardPanel
    {
        private string _titleText = string.Empty;
        private string _detailText = string.Empty;
        private string _breakdownText = string.Empty;
        private bool _partial;

        public string TitleText { get { return _titleText; } set { _titleText = value ?? string.Empty; Invalidate(); } }
        public string DetailText { get { return _detailText; } set { _detailText = value ?? string.Empty; Invalidate(); } }
        public string BreakdownText { get { return _breakdownText; } set { _breakdownText = value ?? string.Empty; Invalidate(); } }
        public bool Partial { get { return _partial; } set { _partial = value; Invalidate(); } }

        public ResultSummaryCard()
        {
            CanvasColor = Theme.Bg;
            FillColor = Theme.Surface;
            BorderColor = Theme.Border;
            BackColor = Theme.Surface;
            Radius = 14;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Theme.Prepare(g);
            int diameter = Theme.P(this, 46f);
            RectangleF circle = new RectangleF(Theme.P(this, 20f), Theme.P(this, 21f), diameter, diameter);
            using (SolidBrush b = new SolidBrush(_partial ? Theme.MediumSoft : Theme.LowSoft))
            {
                g.FillEllipse(b, circle);
            }
            float glyph = diameter * 0.58f;
            Theme.DrawGlyph(g, new RectangleF(circle.X + (diameter - glyph) / 2f, circle.Y + (diameter - glyph) / 2f, glyph, glyph),
                _partial ? Glyph.Warning : Glyph.Check, _partial ? Theme.Medium : Theme.Low);
            int left = Theme.P(this, 80f);
            int width = Width - left - Theme.P(this, 20f);
            Theme.DrawText(g, _titleText, Theme.UiFont(12.6f, FontStyle.Bold), Theme.Text,
                new Rectangle(left, Theme.P(this, 16f), width, Theme.P(this, 28f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, _detailText, Theme.UiFont(8.6f, FontStyle.Regular), Theme.TextSecondary,
                new Rectangle(left, Theme.P(this, 45f), width, Theme.P(this, 38f)),
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            Theme.DrawText(g, _breakdownText, Theme.UiFont(8.3f, FontStyle.Regular), Theme.TextMuted,
                new Rectangle(left, Height - Theme.P(this, 32f), width, Theme.P(this, 20f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    public sealed class ResultDialog : Form
    {
        private readonly DeleteOutcome _outcome;
        private readonly DeleteMode _mode;
        private readonly List<DeleteFileResult> _issues;
        private readonly int _recycledCount;
        private readonly int _permanentCount;
        private readonly int _missingCount;
        private readonly int _changedCount;
        private readonly int _blockedCount;
        private readonly int _failedCount;
        private readonly int _notProcessedCount;
        private readonly long _recycledBytes;
        private readonly long _permanentBytes;

        private ResultSummaryCard _summaryCard;
        private Label _issuesTitle;
        private TextBox _issuesBox;
        private Label _logLabel;
        private ModernButton _openLogButton;
        private ModernButton _doneButton;
        private readonly string _logDirectory;

        public ResultDialog(DeleteOutcome outcome, DeleteMode mode)
        {
            _outcome = outcome;
            _mode = mode;
            _issues = new List<DeleteFileResult>();
            foreach (DeleteFileResult r in outcome.Results)
            {
                if (r.Status == DeleteResultStatus.Recycled) { _recycledCount++; _recycledBytes += r.Size; }
                else if (r.Status == DeleteResultStatus.PermanentlyDeleted) { _permanentCount++; _permanentBytes += r.Size; }
                else if (r.Status == DeleteResultStatus.AlreadyMissing) _missingCount++;
                else if (r.Status == DeleteResultStatus.ChangedSinceScan) _changedCount++;
                else if (r.Status == DeleteResultStatus.BlockedBySafetyCheck) _blockedCount++;
                else if (r.Status == DeleteResultStatus.NotProcessed) _notProcessedCount++;
                else _failedCount++;
                if (!r.RemovedFromList) _issues.Add(r);
            }
            if (!string.IsNullOrEmpty(outcome.LogPath))
            {
                try { _logDirectory = Path.GetDirectoryName(outcome.LogPath); }
                catch { _logDirectory = null; }
            }
            BuildUi();
        }

        private int IssueCount { get { return _issues.Count; } }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(9f, FontStyle.Regular);
            DoubleBuffered = true;
            Text = "清理结果";
            KeyPreview = true;

            _summaryCard = new ResultSummaryCard();
            _summaryCard.TitleText = BuildTitle();
            _summaryCard.DetailText = BuildDetail();
            _summaryCard.BreakdownText = BuildBreakdown();
            _summaryCard.Partial = _issues.Count > 0;
            Controls.Add(_summaryCard);

            if (_issues.Count > 0)
            {
                _issuesTitle = DialogUi.Label("未处理的项目（仍保持勾选，可查看原因后重试）", 9f, FontStyle.Bold, Theme.TextSecondary, Theme.Bg);
                Controls.Add(_issuesTitle);
                _issuesBox = new TextBox();
                _issuesBox.Multiline = true;
                _issuesBox.ReadOnly = true;
                _issuesBox.BorderStyle = BorderStyle.None;
                _issuesBox.BackColor = Theme.SurfaceAlt;
                _issuesBox.ForeColor = Theme.TextSecondary;
                _issuesBox.Font = Theme.UiFont(8.5f, FontStyle.Regular);
                _issuesBox.ScrollBars = ScrollBars.Vertical;
                _issuesBox.TabStop = false;
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < _issues.Count; i++)
                {
                    DeleteFileResult r = _issues[i];
                    if (i > 0) sb.Append("\r\n");
                    sb.Append("[").Append(DialogUi.StatusText(r.Status)).Append("] ").Append(r.Path).Append("\r\n");
                    sb.Append("    ").Append(r.Message ?? string.Empty);
                }
                _issuesBox.Text = sb.ToString();
                Controls.Add(_issuesBox);
            }

            _logLabel = DialogUi.Label(string.Empty, 8.2f, FontStyle.Regular, Theme.TextMuted, Theme.Bg);
            _logLabel.AutoEllipsis = true;
            if (!string.IsNullOrEmpty(_outcome.LogPath)) _logLabel.Text = "操作记录：" + _outcome.LogPath;
            else if (!string.IsNullOrEmpty(_outcome.LogError)) _logLabel.Text = _outcome.LogError;
            else _logLabel.Text = "本次操作未写入日志。";
            Controls.Add(_logLabel);

            _openLogButton = new ModernButton();
            _openLogButton.Kind = ButtonKind.Secondary;
            _openLogButton.Text = "打开日志目录";
            _openLogButton.CanvasColor = Theme.Bg;
            _openLogButton.Enabled = !string.IsNullOrEmpty(_logDirectory) && Directory.Exists(_logDirectory);
            _openLogButton.Click += delegate { OpenLogDirectory(); };
            Controls.Add(_openLogButton);

            _doneButton = new ModernButton();
            _doneButton.Kind = ButtonKind.Primary;
            _doneButton.Text = "完成";
            _doneButton.CanvasColor = Theme.Bg;
            _doneButton.DialogResult = DialogResult.OK;
            Controls.Add(_doneButton);
            AcceptButton = _doneButton;
            CancelButton = _doneButton;
        }

        private string BuildTitle()
        {
            if (_issues.Count > 0)
            {
                int removed = _outcome.Results.Count - _issues.Count;
                return "已处理 " + removed + " 项，" + _issues.Count + " 项未处理";
            }
            if (_mode == DeleteMode.Recycle)
            {
                if (_recycledCount > 0) return "已移到回收站 " + _recycledCount + " 项";
                return "所选文件均已不存在";
            }
            if (_permanentCount > 0) return "已永久删除 " + _permanentCount + " 项";
            return "所选文件均已不存在";
        }

        private string BuildDetail()
        {
            if (_mode == DeleteMode.Recycle)
            {
                if (_recycledCount > 0)
                {
                    return "共 " + Fmt.Bytes(_recycledBytes) + "。可从回收站还原；文件仍占用磁盘空间，清空回收站后才会释放。";
                }
                return _missingCount > 0 ? "文件在扫描后已不在原位置，没有进程被本程序移动到回收站。" : "本次没有文件被移到回收站。";
            }
            if (_permanentCount > 0)
            {
                return "共释放 " + Fmt.Bytes(_permanentBytes) + "。文件不经过回收站，已无法恢复。";
            }
            return _missingCount > 0 ? "文件在扫描后已不在原位置，没有进程被本程序永久删除。" : "本次没有文件被永久删除。";
        }

        private string BuildBreakdown()
        {
            if (_issues.Count == 0)
            {
                if (_missingCount > 0) return "另有 " + _missingCount + " 项已不存在，已从建议列表移除；操作记录已写入日志。";
                return "所有选中项均已处理；操作记录已写入本地日志。";
            }
            List<string> parts = new List<string>();
            if (_failedCount > 0) parts.Add("失败 " + _failedCount);
            if (_changedCount > 0) parts.Add("扫描后变化 " + _changedCount);
            if (_blockedCount > 0) parts.Add("安全检查拒绝 " + _blockedCount);
            if (_notProcessedCount > 0) parts.Add("未处理 " + _notProcessedCount);
            if (_missingCount > 0) parts.Add("已不存在 " + _missingCount);
            if (parts.Count == 0) return "未处理项见下方列表。";
            return string.Join(" · ", parts.ToArray());
        }

        private void OpenLogDirectory()
        {
            if (string.IsNullOrEmpty(_logDirectory) || !Directory.Exists(_logDirectory)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + _logDirectory + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开日志目录：" + ex.Message, "清盘助手", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            int h = _issues.Count > 0 ? 482 : 326;
            ClientSize = new Size(Theme.P(this, 660f), Theme.P(this, h));
            LayoutAll();
        }

        private void LayoutAll()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int side = Theme.P(this, 24f);
            int cardHeight = Theme.P(this, 124f);
            _summaryCard.SetBounds(side, Theme.P(this, 22f), w - side * 2, cardHeight);
            int buttonH = Theme.P(this, 38f);
            int buttonY = h - Theme.P(this, 20f) - buttonH;
            _logLabel.SetBounds(side, buttonY - Theme.P(this, 27f), w - side * 2, Theme.P(this, 20f));
            int doneW = Theme.P(this, 94f);
            int logW = Theme.P(this, 130f);
            _doneButton.SetBounds(w - side - doneW, buttonY, doneW, buttonH);
            _openLogButton.SetBounds(w - side - doneW - Theme.P(this, 10f) - logW, buttonY, logW, buttonH);
            if (_issues.Count > 0)
            {
                int titleY = Theme.P(this, 156f);
                _issuesTitle.SetBounds(side, titleY, w - side * 2, Theme.P(this, 22f));
                int boxY = titleY + Theme.P(this, 25f);
                int boxBottom = buttonY - Theme.P(this, 34f);
                _issuesBox.SetBounds(side, boxY, w - side * 2, Math.Max(Theme.P(this, 50f), boxBottom - boxY));
            }
        }
    }

    public sealed class HelpDialog : Form
    {
        private readonly ScanEnvironment _env;
        private readonly string _version;
        private Label _titleLabel;
        private Label _subtitleLabel;
        private CardPanel _card;
        private RichTextBox _rich;
        private ModernButton _closeButton;

        public HelpDialog(ScanEnvironment env, string version)
        {
            _env = env;
            _version = version;
            BuildUi();
        }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(9f, FontStyle.Regular);
            DoubleBuffered = true;
            Text = "使用说明 · 清盘助手";
            MinimumSize = new Size(520, 420);

            _titleLabel = DialogUi.Label("扫描与清理说明", 17f, FontStyle.Bold, Theme.Text, Theme.Bg);
            _subtitleLabel = DialogUi.Label("清盘助手 " + _version + " · 本地运行 · 不联网、不上传文件", 8.8f, FontStyle.Regular, Theme.TextSecondary, Theme.Bg);
            Controls.Add(_titleLabel);
            Controls.Add(_subtitleLabel);

            _card = new CardPanel();
            _card.CanvasColor = Theme.Bg;
            _card.FillColor = Theme.Surface;
            _card.BackColor = Theme.Surface;
            _card.BorderColor = Theme.Border;
            _card.Radius = 14;
            Controls.Add(_card);

            _rich = new RichTextBox();
            _rich.BorderStyle = BorderStyle.None;
            _rich.ReadOnly = true;
            _rich.BackColor = Theme.Surface;
            _rich.ForeColor = Theme.TextSecondary;
            _rich.DetectUrls = false;
            _rich.ScrollBars = RichTextBoxScrollBars.Vertical;
            _rich.WordWrap = true;
            _rich.TabStop = false;
            _rich.ShortcutsEnabled = true;
            _card.Controls.Add(_rich);
            FillHelpText();
            _rich.SelectionStart = 0;
            _rich.SelectionLength = 0;
            _rich.ScrollToCaret();

            _closeButton = new ModernButton();
            _closeButton.Kind = ButtonKind.Primary;
            _closeButton.Text = "知道了";
            _closeButton.CanvasColor = Theme.Bg;
            _closeButton.DialogResult = DialogResult.OK;
            Controls.Add(_closeButton);
            AcceptButton = _closeButton;
            CancelButton = _closeButton;
        }

        private void FillHelpText()
        {
            string logDir = _env.AppDataDir;
            Section("扫描范围");
            Body("• 启动时先列出本机当前可用的本地磁盘（包括系统盘、其他分区、可移动磁盘和内存盘），由你选择本次要扫描的一个磁盘；确认选择后才开始扫描，磁盘列表不是写死的。\r\n"
                + "• 只扫描所选磁盘上的位置。用户目录、Windows 目录等只有位于所选磁盘时才纳入本次扫描；所选磁盘根目录的 Temp、下载目录、旧安装包和大体积旧文件仍按原规则检查。扫描只读取文件名、路径、大小、修改时间和必要的文件属性，不读取文件内容。\r\n"
                + "• 只从这些位置挑选清理建议：用户临时目录、Windows 临时目录、磁盘根目录的 Temp / Tmp、Chrome / Edge / Brave / Chromium / Vivaldi / Firefox / Opera 的缓存目录、Windows 错误报告、Windows 更新与传递优化下载缓存、Windows 旧日志、下载目录及磁盘根目录的旧安装包/压缩包。\r\n"
                + "• “大体积旧文件”只在高风险中供你核实：它只查用户资料目录（桌面、文档、下载、图片、音乐、视频）和磁盘根目录较浅层，不查程序/游戏库，不是全盘最大文件排行。\r\n"
                + "• 扫描会跳过无权限的位置、符号链接和目录联接，以及回收站、Windows、Program Files 等系统与程序目录。\r\n"
                + "• 每个类别只按体积保留有限候选：临时文件 100、浏览器缓存 100、错误报告 50、更新缓存 50、系统日志 50、旧安装包 60、大文件 30 项。因此这是一份待审阅清单，不是逐文件全盘索引。大文件检查最多 35 秒，到时会保留已找到的结果。");
            Section("风险等级");
            Body("低风险：临时文件、浏览器缓存等可重新生成的内容。浏览器缓存只涉及 Cache、Code Cache、GPUCache 等缓存目录，不包含 Cookie、书签、密码、历史记录或下载文件。\r\n"
                + "中风险：系统更新缓存、崩溃报告、旧日志、下载目录里的旧安装包/压缩包。删除后可能需要重新下载、重新更新，或失去排错资料。\r\n"
                + "高风险：长期未修改的大体积媒体、归档、文档或模型文件。它们不是系统垃圾，只是值得先核实；请先定位确认并备份。风险表示删除后的影响，不是文件好坏。");
            Section("删除规则");
            Body("• 扫描不会自动勾选任何对象，也不会修改或删除任何文件。只有你在列表里勾选，并在确认窗口再次确认后，才会处理对应文件。\r\n"
                + "• 本程序只删除列出的具体文件，不删除文件夹；不递归删除目录。操作前会重新检查路径是否位于本次所选磁盘（沙盒模式为测试目录）、所选卷的标识是否未变、是否经过符号链接/目录联接、文件大小和修改时间是否与扫描时一致；异常、已变化、换卷或已不存在的对象会被跳过并说明。\r\n"
                + "• “移到回收站”使用 Windows 的回收站接口，并要求“回收或失败”：如果该磁盘回收站不可用、被禁用或文件超过容量，操作会失败，不会悄悄改成永久删除。\r\n"
                + "• 回收站中的文件仍占用磁盘空间，清空回收站后才会释放。永久删除不经过回收站，无法恢复，需要额外勾选确认框。\r\n"
                + "• 若文件正被程序占用，删除或移动可能失败；失败项会保留勾选并列出原因，关闭占用它的程序后可重试。");
            Section("权限与操作记录");
            Body("• 标准权限会跳过 Windows 系统目录中的部分位置；可点击右上角“以管理员身份重启”获得更多扫描范围。\r\n"
                + "• 每次清理的结果和原因都会写入本地日志：" + logDir + "\\logs\\。\r\n"
                + "• 本程序不联网、不上传文件、不修改注册表、不创建计划任务或启动项。" + (_env.IsSandbox ? "\r\n• 当前为沙盒测试模式：所有位置都映射到指定的测试目录。" : ""));
        }

        private void Section(string title)
        {
            _rich.SelectionFont = Theme.UiFont(11.4f, FontStyle.Bold);
            _rich.SelectionColor = Theme.Text;
            _rich.AppendText(title + "\r\n");
        }

        private void Body(string text)
        {
            _rich.SelectionFont = Theme.UiFont(9.25f, FontStyle.Regular);
            _rich.SelectionColor = Theme.TextSecondary;
            _rich.AppendText(text + "\r\n\r\n");
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int w = Math.Min(Theme.P(this, 748f), Math.Max(520, area.Width - Theme.P(this, 60f)));
            int h = Math.Min(Theme.P(this, 700f), Math.Max(420, area.Height - Theme.P(this, 60f)));
            ClientSize = new Size(w, h);
            LayoutAll();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_card != null) LayoutAll();
        }

        private void LayoutAll()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int side = Theme.P(this, 22f);
            _titleLabel.SetBounds(side, Theme.P(this, 18f), w - side * 2, Theme.P(this, 32f));
            _subtitleLabel.SetBounds(side, Theme.P(this, 49f), w - side * 2, Theme.P(this, 19f));
            int bottomH = Theme.P(this, 58f);
            int cardTop = Theme.P(this, 76f);
            int cardBottom = h - bottomH;
            _card.SetBounds(side, cardTop, w - side * 2, cardBottom - cardTop);
            int inset = Theme.P(this, 14f);
            _rich.SetBounds(inset, inset, _card.Width - inset * 2, _card.Height - inset * 2);
            int closeW = Theme.P(this, 104f);
            int closeH = Theme.P(this, 38f);
            _closeButton.SetBounds(w - side - closeW, h - Theme.P(this, 16f) - closeH, closeW, closeH);
        }
    }
}

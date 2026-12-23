using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QingPan
{
    /// <summary>
    /// The first step of the application: ask which local disk to scan. No scan starts
    /// until the user selects an entry and presses the primary button.
    /// </summary>
    public sealed class DriveSelectionDialog : Form
    {
        private const int RowHeightLogical = 76;

        private readonly List<DriveSnapshot> _drives;
        private readonly string _preferredRoot;
        private readonly bool _isRescan;
        private readonly bool _isSandbox;

        private Label _titleLabel;
        private Label _subtitleLabel;
        private Label _listLabel;
        private Label _hintLabel;
        private Label _emptyLabel;
        private CardPanel _listCard;
        private DriveOptionListBox _list;
        private ModernButton _okButton;
        private ModernButton _cancelButton;
        private int _visibleRows;

        public DriveSnapshot SelectedDrive { get; private set; }

        public DriveSelectionDialog(IList<DriveSnapshot> drives, string preferredRoot, bool isRescan)
        {
            _drives = new List<DriveSnapshot>();
            _isSandbox = false;
            if (drives != null)
            {
                foreach (DriveSnapshot drive in drives)
                {
                    if (drive == null) continue;
                    if (drive.IsSandbox) _isSandbox = true;
                    _drives.Add(drive);
                }
            }
            _preferredRoot = preferredRoot;
            _isRescan = isRescan;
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
            Text = _isRescan ? "重新选择扫描磁盘 · 清盘助手" : "选择扫描磁盘 · 清盘助手";

            _titleLabel = DialogUi.Label(_isRescan ? "选择要重新扫描的磁盘" : "选择要扫描的磁盘",
                17f, FontStyle.Bold, Theme.Text, Theme.Bg);
            _subtitleLabel = DialogUi.Label(
                _isSandbox
                    ? "当前为沙盒测试模式。请选择测试目录后开始扫描；扫描过程只读，不会自动删除任何文件。"
                    : "请选择本次要扫描的磁盘。清盘助手只扫描你选中的磁盘；扫描过程只读，不会自动删除任何文件。",
                9.1f, FontStyle.Regular, Theme.TextSecondary, Theme.Bg);
            _subtitleLabel.AutoEllipsis = false;
            Controls.Add(_titleLabel);
            Controls.Add(_subtitleLabel);

            _listLabel = DialogUi.Label("本机可用磁盘", 9f, FontStyle.Bold, Theme.TextSecondary, Theme.Bg);
            Controls.Add(_listLabel);

            _listCard = new CardPanel();
            _listCard.CanvasColor = Theme.Bg;
            _listCard.FillColor = Theme.Surface;
            _listCard.BackColor = Theme.Surface;
            _listCard.BorderColor = Theme.Border;
            _listCard.Radius = 14;
            Controls.Add(_listCard);

            _list = new DriveOptionListBox();
            _list.DrawMode = DrawMode.OwnerDrawFixed;
            _list.BorderStyle = BorderStyle.None;
            _list.BackColor = Theme.Surface;
            _list.ForeColor = Theme.Text;
            _list.Font = Theme.UiFont(9f, FontStyle.Regular);
            _list.IntegralHeight = false;
            _list.HorizontalScrollbar = false;
            _list.SelectionMode = SelectionMode.One;
            _list.MultiColumn = false;
            _list.TabStop = true;
            _list.AccessibleName = "可扫描的磁盘";
            _list.AccessibleDescription = "使用上下方向键选择要扫描的磁盘，然后按 Enter 或点击开始扫描。";
            _list.DrawItem += DrawDriveItem;
            _list.SelectedIndexChanged += delegate
            {
                if (_okButton != null) _okButton.Enabled = _list.SelectedIndex >= 0;
            };
            _list.DoubleClick += delegate
            {
                if (_list.SelectedIndex >= 0) AcceptSelection();
            };
            _list.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (_list.SelectedIndex >= 0) AcceptSelection();
                }
            };
            if (_drives.Count == 0)
            {
                _list.Visible = false;
            }
            _listCard.Controls.Add(_list);

            _emptyLabel = DialogUi.Label(
                "没有检测到可扫描的本地磁盘。\r\n请确认磁盘已连接并处于就绪状态，然后重新打开清盘助手。",
                9.2f, FontStyle.Regular, Theme.TextSecondary, Theme.Surface);
            _emptyLabel.Visible = _drives.Count == 0;
            _listCard.Controls.Add(_emptyLabel);

            _hintLabel = DialogUi.Label("扫描只读取文件信息；不会自动勾选、移动或删除任何文件。", 8.5f,
                FontStyle.Regular, Theme.TextMuted, Theme.Bg);
            Controls.Add(_hintLabel);

            _cancelButton = new ModernButton();
            _cancelButton.Kind = ButtonKind.Secondary;
            _cancelButton.Text = "取消";
            _cancelButton.CanvasColor = Theme.Bg;
            _cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(_cancelButton);

            _okButton = new ModernButton();
            _okButton.Kind = ButtonKind.Primary;
            _okButton.Glyph = Glyph.Search;
            _okButton.Text = _isRescan ? "重新扫描" : "开始扫描";
            _okButton.CanvasColor = Theme.Bg;
            _okButton.Enabled = false;
            _okButton.Click += delegate { AcceptSelection(); };
            Controls.Add(_okButton);

            CancelButton = _cancelButton;
            AcceptButton = _okButton;

            foreach (DriveSnapshot drive in _drives) _list.Items.Add(drive);
            _listLabel.Text = _isSandbox
                ? "可用的沙盒测试目录（" + _drives.Count.ToString() + " 个）"
                : "本机可用磁盘（" + _drives.Count.ToString() + " 个）";
        }

        private void AcceptSelection()
        {
            int index = _list.SelectedIndex;
            if (index < 0 || index >= _drives.Count) return;
            SelectedDrive = _drives[index];
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(Theme.P(this, 700f), Math.Max(Theme.P(this, 420f), area.Width - Theme.P(this, 32f)));
            int maxHeight = Math.Max(Theme.P(this, 300f), area.Height - Theme.P(this, 24f));

            int rows = Math.Min(4, _drives.Count);
            while (rows > 1 && MeasureDialogHeight(rows) > maxHeight) rows--;
            _visibleRows = rows;
            int height = Math.Min(MeasureDialogHeight(rows), maxHeight);
            ClientSize = new Size(width, height);

            _list.ItemHeight = Theme.P(this, RowHeightLogical);
            if (!string.IsNullOrEmpty(_preferredRoot))
            {
                for (int i = 0; i < _drives.Count; i++)
                {
                    if (SameRoot(_drives[i].Root, _preferredRoot))
                    {
                        _list.SelectedIndex = i;
                        break;
                    }
                }
            }
            LayoutAll();
        }

        private int MeasureDialogHeight(int rows)
        {
            int cardTop = Theme.P(this, 132f);
            int listHeight = rows > 0
                ? Theme.P(this, RowHeightLogical) * rows
                : Theme.P(this, 84f);
            int cardHeight = listHeight + Theme.P(this, 16f);
            int hintHeight = Theme.P(this, 20f);
            int buttonHeight = Theme.P(this, 38f);
            return cardTop + cardHeight + Theme.P(this, 12f) + hintHeight
                + Theme.P(this, 14f) + buttonHeight + Theme.P(this, 20f);
        }

        private void LayoutAll()
        {
            if (_titleLabel == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int side = Math.Max(Theme.P(this, 16f), Theme.P(this, 24f));
            _titleLabel.SetBounds(side, Theme.P(this, 18f), w - side * 2, Theme.P(this, 32f));
            _subtitleLabel.SetBounds(side, Theme.P(this, 52f), w - side * 2, Theme.P(this, 42f));
            _listLabel.SetBounds(side, Theme.P(this, 104f), w - side * 2, Theme.P(this, 22f));

            int cardTop = Theme.P(this, 132f);
            int listPad = Theme.P(this, 8f);
            int listHeight = _visibleRows > 0
                ? Theme.P(this, RowHeightLogical) * _visibleRows
                : Theme.P(this, 84f);
            int cardHeight = listHeight + listPad * 2;
            _listCard.SetBounds(side, cardTop, w - side * 2, cardHeight);
            _list.SetBounds(listPad, listPad, _listCard.Width - listPad * 2, listHeight);
            _emptyLabel.SetBounds(listPad + Theme.P(this, 14f), listPad,
                _listCard.Width - listPad * 2 - Theme.P(this, 28f), listHeight);

            int hintY = _listCard.Bottom + Theme.P(this, 12f);
            _hintLabel.SetBounds(side, hintY, w - side * 2, Theme.P(this, 20f));

            int buttonHeight = Theme.P(this, 38f);
            int bottom = Theme.P(this, 20f);
            int okWidth = Theme.P(this, 132f);
            int cancelWidth = Theme.P(this, 88f);
            int gap = Theme.P(this, 10f);
            int buttonY = h - bottom - buttonHeight;
            _okButton.SetBounds(w - side - okWidth, buttonY, okWidth, buttonHeight);
            _cancelButton.SetBounds(_okButton.Left - gap - cancelWidth, buttonY, cancelWidth, buttonHeight);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_titleLabel != null && _listCard != null) LayoutAll();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_list.Visible)
            {
                _list.Focus();
                if (_list.SelectedIndex >= 0) _list.Invalidate();
            }
        }

        private void DrawDriveItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _drives.Count) return;
            DriveSnapshot drive = _drives[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected
                || _list.SelectedIndex == e.Index;
            Graphics g = e.Graphics;
            using (SolidBrush background = new SolidBrush(Theme.Surface))
            {
                g.FillRectangle(background, e.Bounds);
            }
            Theme.Prepare(g);

            Rectangle bounds = e.Bounds;
            RectangleF row = new RectangleF(bounds.X + Theme.P(this, 2f), bounds.Y + Theme.P(this, 3f),
                Math.Max(1f, bounds.Width - Theme.P(this, 4f)), Math.Max(1f, bounds.Height - Theme.P(this, 6f)));
            Theme.FillAndStrokeRound(g, selected ? Theme.AccentSoft : Theme.SurfaceAlt,
                selected ? Theme.Accent : Theme.Border, row, Theme.Scale(this, 10f),
                Theme.Scale(this, selected ? 1.6f : 1f));

            int radio = Theme.P(this, 18f);
            int radioX = bounds.X + Theme.P(this, 16f);
            int radioY = bounds.Y + (bounds.Height - radio) / 2;
            RectangleF radioRect = new RectangleF(radioX + 0.5f, radioY + 0.5f, radio - 1f, radio - 1f);
            if (selected)
            {
                Theme.FillAndStrokeRound(g, Theme.Accent, Theme.Accent, radioRect, radio / 2f, 1f);
                int dot = Theme.P(this, 7f);
                using (SolidBrush dotBrush = new SolidBrush(Color.White))
                {
                    g.FillEllipse(dotBrush, radioX + (radio - dot) / 2f, radioY + (radio - dot) / 2f, dot, dot);
                }
            }
            else
            {
                Theme.FillAndStrokeRound(g, Color.White, Theme.BorderStrong, radioRect, radio / 2f,
                    Theme.Scale(this, 1.4f));
            }

            int textX = radioX + radio + Theme.P(this, 14f);
            int rightWidth = Theme.P(this, 188f);
            int titleTop = bounds.Y + Theme.P(this, 9f);
            int titleHeight = Theme.P(this, 25f);
            Rectangle titleRect = new Rectangle(textX, titleTop,
                Math.Max(10, bounds.Right - textX - rightWidth - Theme.P(this, 20f)), titleHeight);
            Theme.DrawText(g, drive.SelectionTitle, Theme.UiFont(10.8f, FontStyle.Bold), Theme.Text, titleRect,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis);

            string rightText = drive.IsSandbox ? "测试用目录" : "可用 " + Fmt.Bytes(drive.FreeBytes);
            Rectangle rightRect = new Rectangle(bounds.Right - rightWidth - Theme.P(this, 16f), titleTop,
                rightWidth, titleHeight);
            Theme.DrawText(g, rightText, Theme.UiFont(9.2f, FontStyle.Bold),
                drive.IsSandbox ? Theme.TextSecondary : Theme.AccentDark, rightRect,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            int detailTop = bounds.Y + Theme.P(this, 35f);
            int detailHeight = Theme.P(this, 20f);
            Rectangle detailRect = new Rectangle(textX, detailTop,
                Math.Max(10, bounds.Right - textX - Theme.P(this, 16f)), detailHeight);
            Theme.DrawText(g, BuildDriveDetail(drive), Theme.UiFont(8.45f, FontStyle.Regular), Theme.TextSecondary,
                detailRect, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis);

            if (!drive.IsSandbox && drive.TotalBytes > 0)
            {
                int barTop = bounds.Y + Theme.P(this, 60f);
                int barHeight = Math.Max(2, Theme.P(this, 4f));
                RectangleF track = new RectangleF(textX, barTop,
                    Math.Max(10, bounds.Right - textX - Theme.P(this, 16f)), barHeight);
                Theme.FillRound(g, Color.FromArgb(228, 236, 246), track, track.Height / 2f);
                double used = 1.0 - (double)drive.FreeBytes / (double)drive.TotalBytes;
                if (used < 0) used = 0;
                if (used > 1) used = 1;
                float fillWidth = (float)(track.Width * used);
                if (fillWidth > 0.5f)
                {
                    RectangleF fill = new RectangleF(track.X, track.Y,
                        Math.Max(track.Height, fillWidth), track.Height);
                    Theme.FillRound(g, selected ? Theme.Accent : Color.FromArgb(122, 153, 207), fill, fill.Height / 2f);
                }
            }
        }

        private static string BuildDriveDetail(DriveSnapshot drive)
        {
            if (drive.IsSandbox) return drive.Root;
            List<string> parts = new List<string>();
            if (drive.TotalBytes > 0) parts.Add("共 " + Fmt.Capacity(drive.TotalBytes));
            if (!string.IsNullOrEmpty(drive.FileSystem)) parts.Add(drive.FileSystem);
            if (!string.IsNullOrEmpty(drive.VolumeLabel)) parts.Add("卷标 " + drive.VolumeLabel);
            if (parts.Count == 0) return "容量信息不可用";
            return string.Join("  ·  ", parts.ToArray());
        }

        private static bool SameRoot(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            try
            {
                string a = System.IO.Path.GetFullPath(left).TrimEnd('\\');
                string b = System.IO.Path.GetFullPath(right).TrimEnd('\\');
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private sealed class DriveOptionListBox : ListBox
        {
            public DriveOptionListBox()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
        }
    }
}

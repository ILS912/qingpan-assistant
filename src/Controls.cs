using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingPan
{
    public sealed class BufferedGrid : DataGridView
    {
        public BufferedGrid()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    public enum ButtonKind
    {
        Primary,
        Secondary,
        Danger,
        DangerSoft,
        Ghost,
        Soft,
        Status
    }

    public sealed class ModernButton : Button
    {
        private ButtonKind _kind = ButtonKind.Secondary;
        private Glyph _glyph = Glyph.None;
        private Color _canvasColor = Theme.Surface;
        private bool _hover;
        private bool _pressed;

        public ButtonKind Kind
        {
            get { return _kind; }
            set { _kind = value; Invalidate(); }
        }

        public Glyph Glyph
        {
            get { return _glyph; }
            set { _glyph = value; Invalidate(); }
        }

        public Color CanvasColor
        {
            get { return _canvasColor; }
            set { _canvasColor = value; Invalidate(); }
        }

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(9.25f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.Clear(_canvasColor);
            Theme.Prepare(g);

            bool enabled = Enabled || _kind == ButtonKind.Status;
            Color fill, hover, press, text, border;
            GetPalette(out fill, out hover, out press, out text, out border);

            Color currentFill = fill;
            if (enabled && _hover) currentFill = hover;
            if (enabled && _pressed) currentFill = press;
            Color currentBorder = border;
            if (border != Color.Transparent && enabled && _pressed)
            {
                currentBorder = border;
            }

            float radius = Theme.Scale(this, 9f);
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(currentFill))
            using (Pen pen = new Pen(currentBorder, 1f))
            {
                g.FillPath(brush, path);
                if (border != Color.Transparent) g.DrawPath(pen, path);

                if (Focused && ShowFocusCues && enabled)
                {
                    RectangleF focusRect = RectangleF.Inflate(bounds, -Theme.Scale(this, 3f), -Theme.Scale(this, 3f));
                    using (GraphicsPath focusPath = Theme.RoundRect(focusRect, Math.Max(1f, radius - Theme.Scale(this, 2f))))
                    using (Pen focusPen = new Pen(Color.FromArgb(150, text), 1f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        g.DrawPath(focusPen, focusPath);
                    }
                }
            }

            string label = Text ?? string.Empty;
            int iconSize = _glyph == Glyph.None ? 0 : Theme.P(this, 16f);
            int gap = _glyph == Glyph.None ? 0 : Theme.P(this, 7f);
            TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            Size textSize = TextRenderer.MeasureText(label, Font, new Size(10000, Height), measureFlags);
            int contentWidth = textSize.Width + iconSize + gap;
            int startX = Math.Max(Theme.P(this, 6f), (Width - contentWidth) / 2);
            int iconX = startX;
            if (_glyph != Glyph.None)
            {
                RectangleF iconRect = new RectangleF(iconX, (Height - iconSize) / 2f, iconSize, iconSize);
                Theme.DrawGlyph(g, iconRect, _glyph, text);
            }
            int textX = startX + iconSize + gap;
            Rectangle textRect = new Rectangle(textX, 0, Math.Max(0, Width - textX - Theme.P(this, 8f)), Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Theme.DrawText(g, label, Font, text, textRect, flags);
        }

        private void GetPalette(out Color fill, out Color hover, out Color press, out Color text, out Color border)
        {
            bool enabled = Enabled || _kind == ButtonKind.Status;
            fill = Theme.Surface;
            hover = Theme.HoverBg;
            press = Color.FromArgb(235, 241, 249);
            text = Theme.Text;
            border = Theme.Border;
            switch (_kind)
            {
                case ButtonKind.Primary:
                    fill = Theme.Accent;
                    hover = Theme.AccentDark;
                    press = Theme.AccentPressed;
                    text = Color.White;
                    border = Color.Transparent;
                    break;
                case ButtonKind.Danger:
                    fill = Theme.Danger;
                    hover = Theme.DangerHover;
                    press = Color.FromArgb(129, 27, 32);
                    text = Color.White;
                    border = Color.Transparent;
                    break;
                case ButtonKind.DangerSoft:
                    fill = Theme.Surface;
                    hover = Theme.DangerSoft;
                    press = Color.FromArgb(251, 226, 226);
                    text = Theme.Danger;
                    border = Color.FromArgb(239, 200, 203);
                    break;
                case ButtonKind.Ghost:
                    fill = _canvasColor;
                    hover = Blend(_canvasColor, Theme.Text, 0.055f);
                    press = Blend(_canvasColor, Theme.Text, 0.09f);
                    text = Theme.TextSecondary;
                    border = Color.Transparent;
                    break;
                case ButtonKind.Soft:
                    fill = Theme.AccentSoft;
                    hover = Theme.AccentSoftHover;
                    press = Color.FromArgb(205, 224, 251);
                    text = Theme.AccentDark;
                    border = Color.FromArgb(209, 225, 251);
                    break;
                case ButtonKind.Status:
                    fill = Theme.LowSoft;
                    hover = Theme.LowSoft;
                    press = Theme.LowSoft;
                    text = Theme.Low;
                    border = Color.FromArgb(196, 232, 216);
                    break;
                case ButtonKind.Secondary:
                default:
                    break;
            }
            if (!enabled)
            {
                if (_kind == ButtonKind.Primary) { fill = Color.FromArgb(190, 208, 242); text = Color.FromArgb(247, 250, 255); border = Color.Transparent; }
                else if (_kind == ButtonKind.Danger) { fill = Color.FromArgb(230, 190, 193); text = Color.FromArgb(253, 246, 246); border = Color.Transparent; }
                else if (_kind == ButtonKind.DangerSoft) { fill = Theme.Surface; text = Color.FromArgb(197, 160, 163); border = Color.FromArgb(237, 222, 223); }
                else if (_kind == ButtonKind.Soft) { fill = Color.FromArgb(241, 245, 250); text = Color.FromArgb(157, 172, 194); border = Color.FromArgb(233, 238, 245); }
                else if (_kind == ButtonKind.Secondary) { fill = Theme.SurfaceAlt; text = Theme.TextMuted; border = Theme.Border; }
                else if (_kind == ButtonKind.Ghost) { fill = _canvasColor; text = Theme.TextMuted; border = Color.Transparent; }
                hover = fill;
                press = fill;
            }
        }

        private static Color Blend(Color a, Color b, float amount)
        {
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }
    }

    public class CardPanel : Panel
    {
        private int _radius = 16;
        private Size _lastRegionSize = Size.Empty;
        private Color _canvasColor = Theme.Bg;
        private Color _fillColor = Theme.Surface;
        private Color _borderColor = Theme.Border;

        public Color CanvasColor
        {
            get { return _canvasColor; }
            set { _canvasColor = value; Invalidate(); }
        }

        public Color FillColor
        {
            get { return _fillColor; }
            set { _fillColor = value; BackColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; UpdateCardRegion(); Invalidate(); }
        }

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = _fillColor;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateCardRegion();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateCardRegion();
        }

        private void UpdateCardRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            if (_lastRegionSize == Size) return;
            _lastRegionSize = Size;
            using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), Theme.Scale(this, _radius)))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_canvasColor);
            Theme.Prepare(g);
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Theme.RoundRect(bounds, Theme.Scale(this, _radius)))
            using (SolidBrush brush = new SolidBrush(_fillColor))
            using (Pen pen = new Pen(_borderColor, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }
    }

    public sealed class StatCard : Control
    {
        private string _title = string.Empty;
        private string _value = string.Empty;
        private string _subtitle = string.Empty;
        private bool _emphasized;
        private bool _riskCounts;
        private int _lowCount;
        private int _mediumCount;
        private int _highCount;

        public string Title { get { return _title; } set { _title = value ?? string.Empty; Invalidate(); } }
        public string Value { get { return _value; } set { _value = value ?? string.Empty; Invalidate(); } }
        public string Subtitle { get { return _subtitle; } set { _subtitle = value ?? string.Empty; Invalidate(); } }
        public bool Emphasized { get { return _emphasized; } set { _emphasized = value; Invalidate(); } }

        public StatCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            TabStop = false;
        }

        public void SetRiskCounts(int low, int medium, int high)
        {
            _riskCounts = true;
            _lowCount = low;
            _mediumCount = medium;
            _highCount = high;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            float radius = Theme.Scale(this, 16f);
            RectangleF shadow = new RectangleF(1f, Theme.Scale(this, 2f), Width - 2f, Height - Theme.Scale(this, 3f));
            Theme.FillRound(g, Theme.Shadow, shadow, radius);
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - Theme.Scale(this, 3f));
            Color border = _emphasized ? Color.FromArgb(129, 172, 250) : Theme.Border;
            using (GraphicsPath path = Theme.RoundRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(Theme.Surface))
            using (Pen pen = new Pen(border, _emphasized ? Theme.Scale(this, 1.3f) : 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            int pad = Theme.P(this, 22f);
            int innerWidth = Width - pad * 2;
            Theme.DrawText(g, _title, Theme.UiFont(9.25f, FontStyle.Regular), Theme.TextSecondary,
                new Rectangle(pad, Theme.P(this, 14f), innerWidth, Theme.P(this, 20f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            Color valueColor = _emphasized ? Theme.AccentDark : Theme.Text;
            Theme.DrawText(g, _value, Theme.UiFont(19.5f, FontStyle.Bold), valueColor,
                new Rectangle(pad, Theme.P(this, 34f), innerWidth, Theme.P(this, 42f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            int bottomHeight = Theme.P(this, 20f);
            int bottomY = Height - Theme.P(this, 30f);
            if (_riskCounts)
            {
                int x = pad;
                int centerY = bottomY + bottomHeight / 2;
                string[] labels = new string[]
                {
                    "低 " + _lowCount.ToString(), "中 " + _mediumCount.ToString(), "高 " + _highCount.ToString()
                };
                Color[] colors = new Color[] { Theme.Low, Theme.Medium, Theme.High };
                Font f = Theme.UiFont(8.4f, FontStyle.Regular);
                for (int i = 0; i < 3; i++)
                {
                    Theme.DrawDot(g, x + Theme.P(this, 4f), centerY, Theme.P(this, 3.4f), colors[i]);
                    x += Theme.P(this, 12f);
                    Size size = TextRenderer.MeasureText(labels[i], f, new Size(10000, 24),
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    Theme.DrawText(g, labels[i], f, Theme.TextSecondary,
                        new Rectangle(x, bottomY, size.Width + 2, bottomHeight),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    x += size.Width + Theme.P(this, 14f);
                }
            }
            else
            {
                Theme.DrawText(g, _subtitle, Theme.UiFont(8.4f, FontStyle.Regular), Theme.TextMuted,
                    new Rectangle(pad, bottomY, innerWidth, bottomHeight),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    public sealed class DriveUsageCard : Control
    {
        private List<DriveSnapshot> _drives = new List<DriveSnapshot>();

        public DriveUsageCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            TabStop = false;
        }

        public void SetDrives(List<DriveSnapshot> drives)
        {
            _drives = new List<DriveSnapshot>();
            if (drives != null) _drives.AddRange(drives);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            float radius = Theme.Scale(this, 16f);
            Theme.FillRound(g, Theme.Shadow, new RectangleF(1f, Theme.Scale(this, 2f), Width - 2f, Height - Theme.Scale(this, 3f)), radius);
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - Theme.Scale(this, 3f));
            using (GraphicsPath path = Theme.RoundRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(Theme.Surface))
            using (Pen pen = new Pen(Theme.Border, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            int pad = Theme.P(this, 22f);
            int innerWidth = Width - pad * 2;
            Theme.DrawText(g, "磁盘可用空间", Theme.UiFont(9.25f, FontStyle.Regular), Theme.TextSecondary,
                new Rectangle(pad, Theme.P(this, 13f), innerWidth, Theme.P(this, 20f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            int rows = Math.Min(2, _drives.Count);
            for (int i = 0; i < rows; i++)
            {
                DriveSnapshot d = _drives[i];
                int rowTop = Theme.P(this, 36f) + i * Theme.P(this, 33f);
                string title = d.DisplayLabel;
                Theme.DrawText(g, title, Theme.UiFont(9.6f, FontStyle.Bold), Theme.Text,
                    new Rectangle(pad, rowTop, Theme.P(this, 70f), Theme.P(this, 19f)),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

                string caption;
                if (!d.Exists) caption = "未检测到该磁盘";
                else if (d.TotalBytes <= 0) caption = "容量信息不可用";
                else caption = Fmt.Bytes(d.FreeBytes) + " 可用 / " + Fmt.Capacity(d.TotalBytes);
                Theme.DrawText(g, caption, Theme.UiFont(8.2f, FontStyle.Regular), d.Exists ? Theme.TextSecondary : Theme.TextMuted,
                    new Rectangle(pad + Theme.P(this, 36f), rowTop, innerWidth - Theme.P(this, 36f), Theme.P(this, 19f)),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

                RectangleF track = new RectangleF(pad, rowTop + Theme.P(this, 21f), innerWidth, Theme.P(this, 5f));
                Theme.FillRound(g, Color.FromArgb(233, 240, 248), track, track.Height / 2f);
                if (d.Exists && d.TotalBytes > 0)
                {
                    double used = 1.0 - (double)d.FreeBytes / (double)d.TotalBytes;
                    if (used < 0) used = 0;
                    if (used > 1) used = 1;
                    float freeRatio = 1f - (float)used;
                    Color barColor = Theme.Accent;
                    if (freeRatio <= 0.06) barColor = Theme.High;
                    else if (freeRatio <= 0.12) barColor = Color.FromArgb(210, 125, 20);
                    float width = (float)(track.Width * used);
                    if (width > 0.5f)
                    {
                        RectangleF fill = new RectangleF(track.X, track.Y, Math.Max(track.Height, width), track.Height);
                        Theme.FillRound(g, barColor, fill, track.Height / 2f);
                    }
                }
            }
        }
    }

    public sealed class SearchBox : Control
    {
        private const int EM_SETCUEBANNER = 0x1501;
        private readonly TextBox _textBox;
        private bool _focused;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public event EventHandler QueryChanged;

        public string Query
        {
            get { return _textBox.Text; }
            set { _textBox.Text = value ?? string.Empty; }
        }

        public SearchBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            TabStop = false;
            _textBox = new TextBox();
            _textBox.BorderStyle = BorderStyle.None;
            _textBox.BackColor = Theme.SurfaceAlt;
            _textBox.ForeColor = Theme.Text;
            _textBox.Font = Theme.UiFont(9.25f, FontStyle.Regular);
            _textBox.AutoSize = false;
            _textBox.TabStop = true;
            _textBox.AccessibleName = "搜索清理建议";
            _textBox.TextChanged += delegate
            {
                Invalidate();
                if (QueryChanged != null) QueryChanged(this, EventArgs.Empty);
            };
            _textBox.Enter += delegate { _focused = true; Invalidate(); };
            _textBox.Leave += delegate { _focused = false; Invalidate(); };
            Controls.Add(_textBox);
        }

        public void FocusSearch()
        {
            _textBox.Focus();
            _textBox.SelectAll();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SendMessage(_textBox.Handle, EM_SETCUEBANNER, new IntPtr(1), "搜索文件、路径或类别");
            LayoutChildren();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_textBox == null) return;
            int left = Theme.P(this, 37f);
            int top = Math.Max(0, (Height - _textBox.PreferredHeight) / 2);
            _textBox.SetBounds(left, top, Math.Max(10, Width - left - Theme.P(this, 12f)), _textBox.PreferredHeight);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _textBox.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            Color border = _focused ? Theme.Accent : Theme.BorderStrong;
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillAndStrokeRound(g, Theme.SurfaceAlt, border, bounds, Theme.Scale(this, 10f), _focused ? Theme.Scale(this, 1.5f) : 1f);
            int iconSize = Theme.P(this, 16f);
            Theme.DrawGlyph(g, new RectangleF(Theme.P(this, 13f), (Height - iconSize) / 2f, iconSize, iconSize), Glyph.Search, Theme.TextMuted);
        }
    }

    public sealed class FilterSidebar : CardPanel
    {
        private int _total, _low, _medium, _high;
        private RiskFilter _selected = RiskFilter.All;
        private int _hover = -1;
        private readonly Rectangle[] _itemRects = new Rectangle[4];

        public event EventHandler FilterChanged;

        public RiskFilter SelectedFilter
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public FilterSidebar()
        {
            CanvasColor = Theme.Bg;
            FillColor = Theme.Surface;
            BorderColor = Theme.Border;
            Radius = 16;
            BackColor = Theme.Surface;
        }

        public void SetCounts(int total, int low, int medium, int high)
        {
            _total = total;
            _low = low;
            _medium = medium;
            _high = high;
            Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Theme.Prepare(g);
            int padX = Theme.P(this, 16f);
            Theme.DrawText(g, "按风险筛选", Theme.UiFont(9.2f, FontStyle.Bold), Theme.TextSecondary,
                new Rectangle(padX, Theme.P(this, 16f), Width - padX * 2, Theme.P(this, 20f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            string[] labels = new string[] { "全部建议", "低风险", "中风险", "高风险" };
            int[] counts = new int[] { _total, _low, _medium, _high };
            Color[] dotColors = new Color[] { Theme.Accent, Theme.Low, Theme.Medium, Theme.High };
            int x = Theme.P(this, 12f);
            int itemWidth = Width - x * 2;
            int itemHeight = Theme.P(this, 40f);
            int gap = Theme.P(this, 6f);
            int y = Theme.P(this, 48f);
            Font labelFont = Theme.UiFont(9.4f, FontStyle.Regular);
            Font selectedFont = Theme.UiFont(9.4f, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                Rectangle rect = new Rectangle(x, y + i * (itemHeight + gap), itemWidth, itemHeight);
                _itemRects[i] = rect;
                bool isSelected = (int)_selected == i;
                if (isSelected) Theme.FillRound(g, Theme.AccentSoft, rect, Theme.Scale(this, 10f));
                else if (_hover == i) Theme.FillRound(g, Theme.HoverBg, rect, Theme.Scale(this, 10f));

                int centerY = rect.Y + rect.Height / 2;
                if (isSelected)
                {
                    RectangleF bar = new RectangleF(rect.X + Theme.P(this, 7f), centerY - Theme.P(this, 9f), Theme.P(this, 3f), Theme.P(this, 18f));
                    Theme.FillRound(g, dotColors[i], bar, bar.Width / 2f);
                }
                else
                {
                    Theme.DrawDot(g, rect.X + Theme.P(this, 19f), centerY, Theme.P(this, 3.6f), dotColors[i]);
                }

                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                Theme.DrawText(g, labels[i], isSelected ? selectedFont : labelFont,
                    isSelected ? Theme.AccentDark : Theme.TextSecondary,
                    new Rectangle(rect.X + Theme.P(this, 31f), rect.Y, rect.Width - Theme.P(this, 72f), rect.Height), flags);

                string countText = counts[i].ToString();
                Font countFont = Theme.UiFont(8.25f, FontStyle.Bold);
                Size countSize = TextRenderer.MeasureText(countText, countFont, new Size(10000, 30),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int pillWidth = Math.Max(Theme.P(this, 28f), countSize.Width + Theme.P(this, 16f));
                int pillHeight = Theme.P(this, 22f);
                Rectangle pill = new Rectangle(rect.Right - pillWidth - Theme.P(this, 9f), centerY - pillHeight / 2, pillWidth, pillHeight);
                Theme.FillRound(g, isSelected ? Theme.Accent : Color.FromArgb(241, 245, 250), pill, pill.Height / 2f);
                Theme.DrawText(g, countText, countFont, isSelected ? Color.White : Theme.TextSecondary, pill,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }

            int lineY = y + 4 * (itemHeight + gap) + Theme.P(this, 8f);
            using (Pen linePen = new Pen(Theme.GridLine, 1f))
            {
                g.DrawLine(linePen, padX, lineY, Width - padX, lineY);
            }
            int infoX = Theme.P(this, 13f);
            int infoY = lineY + Theme.P(this, 12f);
            int infoW = Width - infoX * 2;
            int infoH = Height - infoY - Theme.P(this, 13f);
            if (infoH >= Theme.P(this, 74f))
            {
                Rectangle infoRect = new Rectangle(infoX, infoY, infoW, infoH);
                Theme.FillRound(g, Theme.SurfaceAlt, infoRect, Theme.Scale(this, 11f));
                int tx = infoX + Theme.P(this, 12f);
                int titleY = infoY + Theme.P(this, 11f);
                Theme.DrawText(g, "风险怎么看？", Theme.UiFont(8.8f, FontStyle.Bold), Theme.Text,
                    new Rectangle(tx, titleY, infoW - Theme.P(this, 24f), Theme.P(this, 19f)),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                string[] lines = new string[]
                {
                    "风险是删除后的影响，", "不是文件好坏。", "低：可自动重新生成",
                    "中：可能需重新下载", "高：先核实，再备份"
                };
                int bodyTop = titleY + Theme.P(this, 23f);
                int lineH = Theme.P(this, 16f);
                int availableBody = infoY + infoH - Theme.P(this, 8f) - bodyTop;
                int maxLines = Math.Max(0, availableBody / Math.Max(1, lineH));
                Font bodyFont = Theme.UiFont(8.2f, FontStyle.Regular);
                for (int i = 0; i < lines.Length && i < maxLines; i++)
                {
                    Theme.DrawText(g, lines[i], bodyFont, Theme.TextSecondary,
                        new Rectangle(tx, bodyTop + i * lineH, infoW - Theme.P(this, 24f), lineH),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }
            }
        }

        private int HitTest(Point point)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_itemRects[i].Width > 0 && _itemRects[i].Contains(point)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1)
            {
                _hover = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit < 0) return;
            RiskFilter filter = (RiskFilter)hit;
            if (filter == _selected) return;
            _selected = filter;
            Invalidate();
            if (FilterChanged != null) FilterChanged(this, EventArgs.Empty);
        }
    }

    public sealed class ActionBar : CardPanel
    {
        public readonly ModernButton SelectLowButton;
        public readonly ModernButton ClearButton;
        public readonly ModernButton RecycleButton;
        public readonly ModernButton PermanentButton;
        private int _selected;
        private int _low, _medium, _high;
        private long _bytes;

        public ActionBar()
        {
            CanvasColor = Theme.Bg;
            FillColor = Theme.Surface;
            BorderColor = Theme.Border;
            Radius = 16;
            BackColor = Theme.Surface;
            SelectLowButton = new ModernButton();
            SelectLowButton.Kind = ButtonKind.Soft;
            SelectLowButton.Text = "仅选低风险";
            SelectLowButton.CanvasColor = Theme.Surface;
            ClearButton = new ModernButton();
            ClearButton.Kind = ButtonKind.Ghost;
            ClearButton.Text = "取消全选";
            ClearButton.CanvasColor = Theme.Surface;
            RecycleButton = new ModernButton();
            RecycleButton.Kind = ButtonKind.Primary;
            RecycleButton.Glyph = Glyph.Recycle;
            RecycleButton.Text = "移到回收站";
            RecycleButton.CanvasColor = Theme.Surface;
            PermanentButton = new ModernButton();
            PermanentButton.Kind = ButtonKind.DangerSoft;
            PermanentButton.Glyph = Glyph.Trash;
            PermanentButton.Text = "永久删除…";
            PermanentButton.CanvasColor = Theme.Surface;
            SelectLowButton.TabStop = true;
            ClearButton.TabStop = true;
            RecycleButton.TabStop = true;
            PermanentButton.TabStop = true;
            Controls.Add(SelectLowButton);
            Controls.Add(ClearButton);
            Controls.Add(RecycleButton);
            Controls.Add(PermanentButton);
        }

        public void SetSummary(int selected, int low, int medium, int high, long bytes)
        {
            _selected = selected;
            _low = low;
            _medium = medium;
            _high = high;
            _bytes = bytes;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int pad = Theme.P(this, 20f);
            int gap = Theme.P(this, 10f);
            int buttonHeight = Theme.P(this, 38f);
            int y = (Height - buttonHeight) / 2;
            int x = Width - pad;
            PlaceButton(PermanentButton, 142, ref x, y, buttonHeight);
            x -= gap;
            PlaceButton(RecycleButton, 150, ref x, y, buttonHeight);
            x -= gap;
            PlaceButton(ClearButton, 104, ref x, y, buttonHeight);
            x -= gap;
            PlaceButton(SelectLowButton, 132, ref x, y, buttonHeight);
            Invalidate();
        }

        private void PlaceButton(ModernButton button, int logicalWidth, ref int x, int y, int height)
        {
            int width = Theme.P(this, logicalWidth);
            x -= width;
            button.SetBounds(x, y, width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Theme.Prepare(g);
            int x = Theme.P(this, 22f);
            int maxX = SelectLowButton.Left - Theme.P(this, 14f);
            int maxWidth = Math.Max(0, maxX - x);
            string title = _selected == 0 ? "尚未勾选清理对象" : "已勾选 " + _selected.ToString() + " 项 · " + Fmt.Bytes(_bytes);
            Theme.DrawText(g, title, Theme.UiFont(10.5f, FontStyle.Bold), _selected == 0 ? Theme.Text : Theme.AccentDark,
                new Rectangle(x, Theme.P(this, 11f), maxWidth, Theme.P(this, 24f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            string simple = _selected == 0
                ? "不会自动勾选；按风险从低到高排列，删除前还会再次确认。"
                : "低风险 " + _low.ToString() + " · 中风险 " + _medium.ToString() + " · 高风险 " + _high.ToString();
            Rectangle subRect = new Rectangle(x, Theme.P(this, 35f), maxWidth, Theme.P(this, 22f));
            if (_selected == 0)
            {
                Theme.DrawText(g, simple, Theme.UiFont(8.4f, FontStyle.Regular), Theme.TextMuted, subRect,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
            else
            {
                int cursor = x;
                string[] labels = new string[] { "低风险 " + _low, "中风险 " + _medium, "高风险 " + _high };
                Color[] colors = new Color[] { Theme.Low, Theme.Medium, Theme.High };
                Font smallFont = Theme.UiFont(8.4f, FontStyle.Regular);
                int centerY = subRect.Y + subRect.Height / 2;
                for (int i = 0; i < 3; i++)
                {
                    Size size = TextRenderer.MeasureText(labels[i], smallFont, new Size(10000, 30),
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    if (cursor + Theme.P(this, 10f) + size.Width > subRect.Right) break;
                    Theme.DrawDot(g, cursor + Theme.P(this, 3.6f), centerY, Theme.P(this, 3.1f), colors[i]);
                    cursor += Theme.P(this, 11f);
                    Theme.DrawText(g, labels[i], smallFont, Theme.TextSecondary, new Rectangle(cursor, subRect.Y, size.Width + 2, subRect.Height),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    cursor += size.Width + Theme.P(this, 12f);
                }
                string tail = "· 删除前还会再次确认";
                if (cursor + Theme.P(this, 8f) + TextRenderer.MeasureText(tail, smallFont, new Size(10000, 30),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width <= subRect.Right)
                {
                    cursor += Theme.P(this, 3f);
                    Theme.DrawText(g, tail, smallFont, Theme.TextMuted,
                        new Rectangle(cursor, subRect.Y, subRect.Right - cursor, subRect.Height),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }
        }
    }

    public sealed class GridFooter : Control
    {
        private string _leftText = string.Empty;
        private string _rightText = string.Empty;
        private Color _leftColor = Theme.TextSecondary;

        public GridFooter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.SurfaceAlt;
            TabStop = false;
        }

        public void SetText(string left, string right, Color leftColor)
        {
            _leftText = left ?? string.Empty;
            _rightText = right ?? string.Empty;
            _leftColor = leftColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.SurfaceAlt);
            using (Pen pen = new Pen(Theme.GridLine, 1f))
            {
                g.DrawLine(pen, 0, 0, Width, 0);
            }
            Theme.Prepare(g);
            Font f = Theme.UiFont(8.25f, FontStyle.Regular);
            int pad = Theme.P(this, 18f);
            int rightWidth = 0;
            if (_rightText.Length > 0)
            {
                Size rs = TextRenderer.MeasureText(_rightText, f, new Size(10000, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                rightWidth = Math.Min(rs.Width, Width / 2);
                Theme.DrawText(g, _rightText, f, Theme.TextMuted,
                    new Rectangle(Width - pad - rightWidth, 0, rightWidth, Height),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
            int leftWidth = Math.Max(0, Width - pad * 2 - (rightWidth > 0 ? rightWidth + Theme.P(this, 14f) : 0));
            Theme.DrawText(g, _leftText, f, _leftColor,
                new Rectangle(pad, 0, leftWidth, Height),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    public enum WorkViewMode
    {
        Scanning,
        Working,
        Empty,
        Error,
        Prompt
    }

    public sealed class StateView : CardPanel
    {
        private WorkViewMode _mode;
        private string _title = string.Empty;
        private string _phase = string.Empty;
        private string _detail = string.Empty;
        private string _scanTarget = "所选磁盘";
        private int _percent;
        private float _angle;
        private readonly Timer _timer;
        private readonly ModernButton _actionButton;
        private Rectangle _heroRect, _titleRect, _phaseRect, _detailRect, _barRect, _percentRect, _buttonRect;

        public event EventHandler CancelRequested;
        public event EventHandler RetryRequested;

        public StateView()
        {
            CanvasColor = Theme.Bg;
            FillColor = Theme.Surface;
            BorderColor = Theme.Border;
            Radius = 16;
            BackColor = Theme.Surface;
            _actionButton = new ModernButton();
            _actionButton.CanvasColor = Theme.Surface;
            _actionButton.Visible = false;
            _actionButton.Click += ActionButtonClick;
            Controls.Add(_actionButton);
            _timer = new Timer();
            _timer.Interval = 33;
            _timer.Tick += delegate
            {
                _angle = (_angle + 6.5f) % 360f;
                Invalidate();
            };
        }

        private void ActionButtonClick(object sender, EventArgs e)
        {
            if (_mode == WorkViewMode.Scanning)
            {
                if (CancelRequested != null) CancelRequested(this, EventArgs.Empty);
            }
            else
            {
                if (RetryRequested != null) RetryRequested(this, EventArgs.Empty);
            }
        }

        public void ShowScanning(string phase, string detail, int percent, string driveLabel = null)
        {
            _mode = WorkViewMode.Scanning;
            if (!string.IsNullOrEmpty(driveLabel)) _scanTarget = driveLabel;
            _title = "正在扫描 " + _scanTarget;
            _phase = phase ?? string.Empty;
            _detail = detail ?? string.Empty;
            _percent = Math.Max(0, Math.Min(100, percent));
            ConfigureActionButton("取消扫描", Glyph.Close, ButtonKind.Secondary, true);
            _timer.Start();
            UpdateMetrics();
            Invalidate();
        }

        public void ShowPrompt(string title, string detail)
        {
            _mode = WorkViewMode.Prompt;
            _title = title ?? "请选择要扫描的磁盘";
            _phase = string.Empty;
            _detail = detail ?? string.Empty;
            _percent = 0;
            _actionButton.Visible = false;
            _timer.Stop();
            UpdateMetrics();
            Invalidate();
        }

        public void ShowWorking(string title, string phase, string detail, int percent)
        {
            _mode = WorkViewMode.Working;
            _title = title ?? "正在处理选中的文件…";
            _phase = phase ?? string.Empty;
            _detail = detail ?? string.Empty;
            _percent = Math.Max(0, Math.Min(100, percent));
            _actionButton.Visible = false;
            _timer.Start();
            UpdateMetrics();
            Invalidate();
        }

        public void ShowEmpty(string detail)
        {
            _mode = WorkViewMode.Empty;
            _title = "没有发现可建议清理的对象";
            _phase = string.Empty;
            _detail = detail ?? string.Empty;
            _percent = 0;
            ConfigureActionButton("重新扫描", Glyph.Refresh, ButtonKind.Primary, true);
            _timer.Stop();
            UpdateMetrics();
            Invalidate();
        }

        public void ShowError(string detail)
        {
            _mode = WorkViewMode.Error;
            _title = "扫描未完成";
            _phase = string.Empty;
            _detail = detail ?? string.Empty;
            _percent = 0;
            ConfigureActionButton("重新扫描", Glyph.Refresh, ButtonKind.Primary, true);
            _timer.Stop();
            UpdateMetrics();
            Invalidate();
        }

        public void StopAnimation()
        {
            _timer.Stop();
        }

        private void ConfigureActionButton(string text, Glyph glyph, ButtonKind kind, bool visible)
        {
            _actionButton.Text = text;
            _actionButton.Glyph = glyph;
            _actionButton.Kind = kind;
            _actionButton.Visible = visible;
            _actionButton.Enabled = true;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateMetrics();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            UpdateMetrics();
        }

        private void UpdateMetrics()
        {
            int w = Width;
            int h = Height;
            if (w <= 0 || h <= 0) return;
            bool progressMode = _mode == WorkViewMode.Scanning || _mode == WorkViewMode.Working;
            int heroSize = Theme.P(this, 84f);
            int titleH = Theme.P(this, 32f);
            int phaseH = progressMode ? Theme.P(this, 25f) : 0;
            int detailH = progressMode ? Theme.P(this, 38f) : Theme.P(this, 58f);
            int barArea = progressMode ? Theme.P(this, 46f) : 0;
            int gapHero = Theme.P(this, 15f);
            int gapTitle = Theme.P(this, 3f);
            int gapPhase = progressMode ? Theme.P(this, 1f) : 0;
            int gapDetail = Theme.P(this, 12f);
            int gapButton = Theme.P(this, 16f);
            int buttonH = Theme.P(this, 38f);
            int total = heroSize + gapHero + titleH + gapTitle + phaseH + gapPhase + detailH + gapDetail + barArea + gapButton + buttonH;
            int top = Math.Max(Theme.P(this, 16f), (h - total) / 2);
            int centerX = w / 2;
            _heroRect = new Rectangle(centerX - heroSize / 2, top, heroSize, heroSize);
            int y = _heroRect.Bottom + gapHero;
            _titleRect = new Rectangle(Theme.P(this, 36f), y, Math.Max(10, w - Theme.P(this, 72f)), titleH);
            y += titleH + gapTitle;
            if (progressMode)
            {
                _phaseRect = new Rectangle(Theme.P(this, 36f), y, Math.Max(10, w - Theme.P(this, 72f)), phaseH);
                y += phaseH + gapPhase;
            }
            else
            {
                _phaseRect = Rectangle.Empty;
            }
            _detailRect = new Rectangle(centerX - Math.Min(Theme.P(this, 310f), Math.Max(10, w / 2 - Theme.P(this, 30f))), y,
                Math.Min(Theme.P(this, 620f), Math.Max(10, w - Theme.P(this, 72f))), detailH);
            y += detailH + gapDetail;
            if (progressMode)
            {
                int barW = Math.Min(Theme.P(this, 430f), Math.Max(Theme.P(this, 160f), w - Theme.P(this, 140f)));
                _barRect = new Rectangle(centerX - barW / 2, y, barW, Theme.P(this, 7f));
                _percentRect = new Rectangle(centerX - barW / 2, y + Theme.P(this, 13f), barW, Theme.P(this, 20f));
                y += barArea;
            }
            else
            {
                _barRect = Rectangle.Empty;
                _percentRect = Rectangle.Empty;
            }
            int buttonW = Theme.P(this, 132f);
            _buttonRect = new Rectangle(centerX - buttonW / 2, y + gapButton, buttonW, buttonH);
            _actionButton.SetBounds(_buttonRect.X, _buttonRect.Y, _buttonRect.Width, _buttonRect.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Theme.Prepare(g);
            bool progressMode = _mode == WorkViewMode.Scanning || _mode == WorkViewMode.Working;

            // Hero graphic
            float cx = _heroRect.X + _heroRect.Width / 2f;
            float cy = _heroRect.Y + _heroRect.Height / 2f;
            float radius = _heroRect.Width / 2f;
            Color heroFill = Theme.AccentSoft;
            if (_mode == WorkViewMode.Empty) heroFill = Theme.LowSoft;
            else if (_mode == WorkViewMode.Error) heroFill = Theme.HighSoft;
            using (SolidBrush heroBrush = new SolidBrush(heroFill))
            {
                g.FillEllipse(heroBrush, _heroRect);
            }
            if (progressMode)
            {
                float ring = radius * 0.56f;
                RectangleF ringRect = new RectangleF(cx - ring, cy - ring, ring * 2f, ring * 2f);
                using (Pen trackPen = new Pen(Color.FromArgb(208, 225, 250), Theme.Scale(this, 5.5f)))
                using (Pen arcPen = new Pen(Theme.Accent, Theme.Scale(this, 5.5f)))
                {
                    trackPen.StartCap = LineCap.Round;
                    trackPen.EndCap = LineCap.Round;
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawEllipse(trackPen, ringRect);
                    g.DrawArc(arcPen, ringRect, _angle, 88f);
                }
                float dot = Theme.Scale(this, 5.5f);
                using (SolidBrush dotBrush = new SolidBrush(Theme.Accent))
                {
                    g.FillEllipse(dotBrush, cx - dot, cy - dot, dot * 2f, dot * 2f);
                }
            }
            else if (_mode == WorkViewMode.Empty)
            {
                float glyphSize = _heroRect.Width * 0.46f;
                Theme.DrawGlyph(g, new RectangleF(cx - glyphSize / 2f, cy - glyphSize / 2f, glyphSize, glyphSize), Glyph.Check, Theme.Low);
            }
            else if (_mode == WorkViewMode.Prompt)
            {
                float glyphSize = _heroRect.Width * 0.46f;
                Theme.DrawGlyph(g, new RectangleF(cx - glyphSize / 2f, cy - glyphSize / 2f, glyphSize, glyphSize), Glyph.Search, Theme.Accent);
            }
            else
            {
                float glyphSize = _heroRect.Width * 0.46f;
                Theme.DrawGlyph(g, new RectangleF(cx - glyphSize / 2f, cy - glyphSize / 2f, glyphSize, glyphSize), Glyph.Warning, Theme.High);
            }

            TextFormatFlags singleFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Theme.DrawText(g, _title, Theme.UiFont(14.5f, FontStyle.Bold), Theme.Text, _titleRect, singleFlags);
            if (progressMode)
            {
                Theme.DrawText(g, _phase, Theme.UiFont(10.3f, FontStyle.Bold), Theme.TextSecondary, _phaseRect, singleFlags);
            }
            TextFormatFlags detailFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak
                | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            Theme.DrawText(g, _detail, Theme.UiFont(8.7f, FontStyle.Regular), Theme.TextMuted, _detailRect, detailFlags);

            if (progressMode)
            {
                Theme.FillRound(g, Color.FromArgb(232, 239, 248), _barRect, _barRect.Height / 2f);
                float width = _barRect.Width * _percent / 100f;
                if (width > 0.5f)
                {
                    RectangleF fill = new RectangleF(_barRect.X, _barRect.Y, Math.Max(_barRect.Height, width), _barRect.Height);
                    Theme.FillRound(g, Theme.Accent, fill, _barRect.Height / 2f);
                }
                Theme.DrawText(g, _percent.ToString() + "%", Theme.UiFont(8.5f, FontStyle.Bold), Theme.AccentDark, _percentRect, singleFlags);
            }
        }
    }
}

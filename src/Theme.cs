using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingPan
{
    public enum Glyph
    {
        None,
        Refresh,
        Recycle,
        Trash,
        Shield,
        Info,
        Close,
        Folder,
        Check,
        Search,
        Warning,
        Stop
    }

    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(243, 246, 250);
        public static readonly Color Surface = Color.White;
        public static readonly Color SurfaceAlt = Color.FromArgb(248, 250, 253);
        public static readonly Color Border = Color.FromArgb(225, 231, 240);
        public static readonly Color BorderStrong = Color.FromArgb(205, 216, 231);
        public static readonly Color Text = Color.FromArgb(21, 34, 54);
        public static readonly Color TextSecondary = Color.FromArgb(88, 104, 127);
        public static readonly Color TextMuted = Color.FromArgb(138, 151, 170);
        public static readonly Color Accent = Color.FromArgb(36, 99, 235);
        public static readonly Color AccentDark = Color.FromArgb(27, 77, 206);
        public static readonly Color AccentPressed = Color.FromArgb(21, 61, 167);
        public static readonly Color AccentSoft = Color.FromArgb(234, 242, 255);
        public static readonly Color AccentSoftHover = Color.FromArgb(220, 234, 255);
        public static readonly Color Low = Color.FromArgb(12, 137, 98);
        public static readonly Color LowSoft = Color.FromArgb(230, 247, 240);
        public static readonly Color Medium = Color.FromArgb(176, 102, 0);
        public static readonly Color MediumSoft = Color.FromArgb(255, 244, 218);
        public static readonly Color High = Color.FromArgb(190, 54, 60);
        public static readonly Color HighSoft = Color.FromArgb(253, 235, 237);
        public static readonly Color Danger = Color.FromArgb(192, 45, 51);
        public static readonly Color DangerHover = Color.FromArgb(164, 34, 40);
        public static readonly Color DangerSoft = Color.FromArgb(255, 242, 242);
        public static readonly Color GridLine = Color.FromArgb(236, 240, 246);
        public static readonly Color HoverBg = Color.FromArgb(245, 248, 252);
        public static readonly Color Shadow = Color.FromArgb(14, 18, 35, 64);

        private static string _fontFamily;
        private static float _systemDpi;
        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        public static string FontFamilyName
        {
            get
            {
                if (_fontFamily == null) _fontFamily = ChooseFontFamily();
                return _fontFamily;
            }
        }

        private static string ChooseFontFamily()
        {
            string[] preferred = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "DengXian", "Segoe UI", "Arial" };
            try
            {
                using (InstalledFontCollection fonts = new InstalledFontCollection())
                {
                    HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (FontFamily family in fonts.Families) names.Add(family.Name);
                    foreach (string name in preferred)
                    {
                        if (names.Contains(name)) return name;
                    }
                }
            }
            catch
            {
                // Use a standard fallback below.
            }
            return "Microsoft YaHei UI";
        }

        public static Font UiFont(float size, FontStyle style)
        {
            string key = size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)style).ToString();
            Font font;
            lock (FontCache)
            {
                if (!FontCache.TryGetValue(key, out font))
                {
                    font = new Font(FontFamilyName, size, style, GraphicsUnit.Point);
                    FontCache[key] = font;
                }
            }
            return font;
        }

        public static float Scale(Control control, float logical)
        {
            // Control.DeviceDpi can remain at 96 for a WinForms process started with
            // a system-DPI-aware manifest. The actual system DPI is authoritative and
            // the process is system-DPI aware, so every top-level window uses it.
            if (_systemDpi <= 0f)
            {
                float dpi = 96f;
                try
                {
                    uint value = GetDpiForSystem();
                    if (value >= 72 && value <= 768) dpi = value;
                }
                catch
                {
                    try
                    {
                        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            if (g.DpiX >= 72) dpi = g.DpiX;
                        }
                    }
                    catch { }
                }
                _systemDpi = dpi;
            }
            float scale = _systemDpi / 96f;
            return logical * scale;
        }

        public static int P(Control control, float logical)
        {
            return (int)Math.Round(Scale(control, logical));
        }

        public static Color RiskColor(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low: return Low;
                case RiskLevel.Medium: return Medium;
                default: return High;
            }
        }

        public static Color RiskSoftColor(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low: return LowSoft;
                case RiskLevel.Medium: return MediumSoft;
                default: return HighSoft;
            }
        }

        public static Color RiskBorderColor(RiskLevel level)
        {
            switch (level)
            {
                case RiskLevel.Low: return Color.FromArgb(183, 229, 211);
                case RiskLevel.Medium: return Color.FromArgb(245, 217, 160);
                default: return Color.FromArgb(244, 198, 202);
            }
        }

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath RoundRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            float limit = Math.Min(bounds.Width, bounds.Height) / 2f;
            if (radius > limit) radius = limit;
            if (radius <= 0.01f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }
            float d = radius * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Color fill, RectangleF bounds, float radius)
        {
            using (GraphicsPath path = RoundRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }
        }

        public static void FillAndStrokeRound(Graphics g, Color fill, Color border, RectangleF bounds, float radius, float borderWidth)
        {
            using (GraphicsPath path = RoundRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(border, borderWidth))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text ?? string.Empty, font, bounds, color,
                flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        public static Size MeasureText(string text, Font font, int maxWidth, TextFormatFlags flags)
        {
            return TextRenderer.MeasureText(text ?? string.Empty, font,
                new Size(Math.Max(1, maxWidth), 10000), flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        public static void DrawGlyph(Graphics g, RectangleF rect, Glyph glyph, Color color)
        {
            if (glyph == Glyph.None) return;
            GraphicsState state = g.Save();
            Theme.Prepare(g);
            float size = Math.Min(rect.Width, rect.Height);
            float sx = rect.X + (rect.Width - size) / 2f;
            float sy = rect.Y + (rect.Height - size) / 2f;
            float stroke = Math.Max(1.35f, size * 0.105f);
            using (Pen pen = new Pen(color, stroke))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float x = sx + size * 0.16f;
                float y = sy + size * 0.16f;
                float w = size * 0.68f;
                float h = size * 0.68f;
                switch (glyph)
                {
                    case Glyph.Refresh:
                        g.DrawArc(pen, x, y, w, h, -40f, 285f);
                        PointF[] arrow1 = new PointF[]
                        {
                            new PointF(x + w * 0.86f, y + h * 0.08f),
                            new PointF(x + w * 0.84f, y + h * 0.34f),
                            new PointF(x + w * 0.61f, y + h * 0.25f)
                        };
                        g.DrawLines(pen, arrow1);
                        break;
                    case Glyph.Recycle:
                        g.DrawArc(pen, x, y, w, h, 205f, 125f);
                        g.DrawArc(pen, x, y, w, h, 25f, 125f);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.23f, y + h * 0.38f),
                            new PointF(x + w * 0.33f, y + h * 0.18f),
                            new PointF(x + w * 0.51f, y + h * 0.29f)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(x + w * 0.78f, y + h * 0.63f),
                            new PointF(x + w * 0.67f, y + h * 0.82f),
                            new PointF(x + w * 0.49f, y + h * 0.71f)
                        });
                        break;
                    case Glyph.Trash:
                        float lidY = sy + size * 0.28f;
                        g.DrawLine(pen, sx + size * 0.21f, lidY, sx + size * 0.79f, lidY);
                        g.DrawLine(pen, sx + size * 0.39f, lidY, sx + size * 0.42f, sy + size * 0.20f);
                        g.DrawLine(pen, sx + size * 0.42f, sy + size * 0.20f, sx + size * 0.58f, sy + size * 0.20f);
                        g.DrawLine(pen, sx + size * 0.58f, sy + size * 0.20f, sx + size * 0.61f, lidY);
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(sx + size * 0.28f, lidY + size * 0.02f),
                            new PointF(sx + size * 0.33f, sy + size * 0.82f),
                            new PointF(sx + size * 0.67f, sy + size * 0.82f),
                            new PointF(sx + size * 0.72f, lidY + size * 0.02f)
                        });
                        g.DrawLine(pen, sx + size * 0.44f, sy + size * 0.42f, sx + size * 0.45f, sy + size * 0.68f);
                        g.DrawLine(pen, sx + size * 0.56f, sy + size * 0.42f, sx + size * 0.55f, sy + size * 0.68f);
                        break;
                    case Glyph.Shield:
                        GraphicsPath shield = new GraphicsPath();
                        shield.AddLines(new PointF[]
                        {
                            new PointF(sx + size * 0.50f, sy + size * 0.12f),
                            new PointF(sx + size * 0.81f, sy + size * 0.23f),
                            new PointF(sx + size * 0.78f, sy + size * 0.57f)
                        });
                        shield.AddBezier(sx + size * 0.76f, sy + size * 0.76f,
                            sx + size * 0.60f, sy + size * 0.87f, sx + size * 0.50f, sy + size * 0.90f,
                            sx + size * 0.50f, sy + size * 0.90f);
                        shield.AddBezier(sx + size * 0.50f, sy + size * 0.90f,
                            sx + size * 0.40f, sy + size * 0.87f, sx + size * 0.24f, sy + size * 0.76f,
                            sx + size * 0.22f, sy + size * 0.57f);
                        shield.CloseFigure();
                        g.DrawPath(pen, shield);
                        shield.Dispose();
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(sx + size * 0.35f, sy + size * 0.50f),
                            new PointF(sx + size * 0.47f, sy + size * 0.62f),
                            new PointF(sx + size * 0.67f, sy + size * 0.41f)
                        });
                        break;
                    case Glyph.Info:
                        g.DrawEllipse(pen, x, y, w, h);
                        g.FillEllipse(brush, sx + size * 0.47f, sy + size * 0.30f, size * 0.06f, size * 0.06f);
                        g.DrawLine(pen, sx + size * 0.50f, sy + size * 0.44f, sx + size * 0.50f, sy + size * 0.70f);
                        break;
                    case Glyph.Close:
                        g.DrawLine(pen, sx + size * 0.27f, sy + size * 0.27f, sx + size * 0.73f, sy + size * 0.73f);
                        g.DrawLine(pen, sx + size * 0.73f, sy + size * 0.27f, sx + size * 0.27f, sy + size * 0.73f);
                        break;
                    case Glyph.Folder:
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(sx + size * 0.16f, sy + size * 0.36f),
                            new PointF(sx + size * 0.16f, sy + size * 0.26f),
                            new PointF(sx + size * 0.42f, sy + size * 0.26f),
                            new PointF(sx + size * 0.50f, sy + size * 0.36f),
                            new PointF(sx + size * 0.84f, sy + size * 0.36f),
                            new PointF(sx + size * 0.84f, sy + size * 0.74f),
                            new PointF(sx + size * 0.16f, sy + size * 0.74f)
                        });
                        g.DrawLine(pen, sx + size * 0.16f, sy + size * 0.36f, sx + size * 0.84f, sy + size * 0.36f);
                        break;
                    case Glyph.Check:
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(sx + size * 0.22f, sy + size * 0.52f),
                            new PointF(sx + size * 0.42f, sy + size * 0.72f),
                            new PointF(sx + size * 0.80f, sy + size * 0.28f)
                        });
                        break;
                    case Glyph.Search:
                        g.DrawEllipse(pen, sx + size * 0.18f, sy + size * 0.16f, size * 0.49f, size * 0.49f);
                        g.DrawLine(pen, sx + size * 0.62f, sy + size * 0.63f, sx + size * 0.84f, sy + size * 0.85f);
                        break;
                    case Glyph.Warning:
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(sx + size * 0.50f, sy + size * 0.15f),
                            new PointF(sx + size * 0.88f, sy + size * 0.82f),
                            new PointF(sx + size * 0.12f, sy + size * 0.82f)
                        });
                        g.DrawLine(pen, sx + size * 0.50f, sy + size * 0.40f, sx + size * 0.50f, sy + size * 0.59f);
                        g.FillEllipse(brush, sx + size * 0.475f, sy + size * 0.68f, size * 0.055f, size * 0.055f);
                        break;
                    case Glyph.Stop:
                        g.DrawRectangle(pen, sx + size * 0.27f, sy + size * 0.27f, size * 0.46f, size * 0.46f);
                        break;
                }
            }
            g.Restore(state);
        }

        public static void DrawDot(Graphics g, float cx, float cy, float radius, Color color)
        {
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, cx - radius, cy - radius, radius * 2, radius * 2);
        }
    }
}

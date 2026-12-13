using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DockClock
{
    /// <summary>Design tokens: one accent, a surface ramp, and an 8px spacing grid.</summary>
    internal static class Theme
    {
        internal static readonly Color Bg = Color.FromArgb(16, 22, 26);
        internal static readonly Color Surface = Color.FromArgb(22, 30, 35);
        internal static readonly Color SurfaceAlt = Color.FromArgb(27, 36, 41);
        internal static readonly Color Stroke = Color.FromArgb(42, 54, 60);
        internal static readonly Color Text = Color.FromArgb(233, 242, 243);
        internal static readonly Color TextDim = Color.FromArgb(157, 176, 181);
        internal static readonly Color TextFaint = Color.FromArgb(120, 140, 146);
        internal static readonly Color Accent = Color.FromArgb(69, 217, 230);
        internal static readonly Color AccentInk = Color.FromArgb(10, 38, 43);
        internal static readonly Color Hour = Color.FromArgb(64, 218, 255);
        internal static readonly Color Minute = Color.FromArgb(255, 170, 70);
        internal static readonly Color DotOff = Color.FromArgb(29, 38, 43);
        internal static readonly Color Warning = Color.FromArgb(237, 189, 111);

        internal const int Radius = 12;
        internal const int Pad = 24;

        internal static Font Head(float size, bool bold)
        {
            return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        internal static Font Mono(float size, bool bold)
        {
            return new Font("Consolas", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        internal static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Card(Graphics graphics, Rectangle bounds, Color fill, Color stroke)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Rounded(bounds, Radius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                graphics.FillPath(brush, path);
                using (Pen pen = new Pen(stroke, 1f)) graphics.DrawPath(pen, path);
            }
        }

        internal static void Pill(Graphics graphics, Rectangle bounds, Color fill, string text, Font font, Color ink)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = bounds.Height / 2;
            using (GraphicsPath path = Rounded(bounds, radius))
            using (SolidBrush brush = new SolidBrush(fill)) graphics.FillPath(brush, path);
            TextRenderer.DrawText(graphics, text, font, bounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        internal static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, flags | TextFormatFlags.NoPadding);
        }
    }
}

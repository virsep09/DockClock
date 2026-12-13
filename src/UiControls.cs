using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DockClock
{
    internal sealed class CardPanel : Panel
    {
        internal Color Fill = Theme.Surface;

        internal CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Bg);
            Theme.Card(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Fill, Theme.Stroke);
        }
    }

    internal sealed class AccentButton : Control
    {
        internal bool Primary;
        bool _hover, _down;
        Font _font = Theme.Head(9.5f, true);

        internal AccentButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            Height = 38;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int radius = 9;
            Rectangle bounds = new Rectangle(0, _down ? 1 : 0, Width - 1, Height - 2);
            Color fill = Primary ? Theme.Accent : Theme.SurfaceAlt;
            Color ink = Primary ? Theme.AccentInk : Theme.Text;
            if (_hover) fill = Primary ? ControlPaint.Light(Theme.Accent, 0.1f) : Color.FromArgb(34, 46, 52);
            if (_down) fill = Primary ? ControlPaint.Light(Theme.Accent, 0.02f) : Theme.SurfaceAlt;
            using (GraphicsPath path = Theme.Rounded(bounds, radius))
            using (SolidBrush brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (!Primary)
                using (Pen pen = new Pen(Theme.Stroke, 1f))
                using (GraphicsPath path = Theme.Rounded(bounds, radius)) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, Text, _font, bounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    }

    internal sealed class ToggleSwitch : Control
    {
        bool _checked;
        Font _font = Theme.Head(9f, false);

        internal ToggleSwitch()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            Size = new Size(48, 26);
        }

        internal bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        internal event EventHandler CheckedChanged;

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int trackH = 22, trackW = 44;
            Rectangle track = new Rectangle(0, (Height - trackH) / 2, trackW, trackH);
            using (GraphicsPath path = Theme.Rounded(track, trackH / 2))
            using (SolidBrush brush = new SolidBrush(_checked ? Color.FromArgb(37, 122, 132) : Color.FromArgb(35, 45, 50)))
                g.FillPath(brush, path);
            if (_checked)
                using (Pen pen = new Pen(Theme.Accent, 1.2f))
                using (GraphicsPath path = Theme.Rounded(track, trackH / 2)) g.DrawPath(pen, path);
            int knob = 18;
            int x = _checked ? track.Right - knob - 2 : track.X + 2;
            Rectangle knobRect = new Rectangle(x, track.Y + 2, knob, knob);
            using (SolidBrush brush = new SolidBrush(_checked ? Theme.Accent : Theme.TextDim))
            using (GraphicsPath path = Theme.Rounded(knobRect, knob / 2)) g.FillPath(brush, path);
        }
    }


    internal sealed class SlimSlider : Control
    {
        int _min = 10, _max = 100, _value = 50;

        internal SlimSlider()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            Height = 26;
        }

        internal int Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        internal int Maximum { get { return _max; } set { _max = value; Invalidate(); } }

        internal int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (clamped == _value) return;
                _value = clamped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        internal event EventHandler ValueChanged;

        int TrackLeft { get { return 8; } }
        int TrackRight { get { return Width - 9; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Capture = true;
            SetFromPoint(e.X);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Capture) SetFromPoint(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            Capture = false;
            base.OnMouseUp(e);
        }

        void SetFromPoint(int x)
        {
            int span = Math.Max(1, TrackRight - TrackLeft);
            double ratio = (double)(x - TrackLeft) / span;
            Value = _min + (int)Math.Round(ratio * (_max - _min));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int y = Height / 2 - 2;
            int span = Math.Max(1, TrackRight - TrackLeft);
            double ratio = (double)(_value - _min) / Math.Max(1, _max - _min);
            Rectangle track = new Rectangle(TrackLeft, y, span, 4);
            using (GraphicsPath path = Theme.Rounded(track, 2))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(35, 46, 51))) g.FillPath(brush, path);
            Rectangle fill = new Rectangle(TrackLeft, y, Math.Max(4, (int)(span * ratio)), 4);
            using (GraphicsPath path = Theme.Rounded(fill, 2))
            using (SolidBrush brush = new SolidBrush(Theme.Accent)) g.FillPath(brush, path);
            int cx = TrackLeft + (int)(span * ratio);
            Rectangle knob = new Rectangle(cx - 6, Height / 2 - 6, 12, 12);
            using (SolidBrush brush = new SolidBrush(Color.White)) g.FillEllipse(brush, knob);
        }
    }
}

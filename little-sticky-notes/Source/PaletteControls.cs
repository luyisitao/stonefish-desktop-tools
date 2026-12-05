using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LocalNotes
{
    static class PaletteMath
    {
        public static double Clamp(double value) { return Math.Max(0, Math.Min(1, value)); }
        public static Color FromHsv(double hue, double saturation, double value)
        {
            hue = ((hue % 360) + 360) % 360; saturation = Clamp(saturation); value = Clamp(value);
            double chroma = value * saturation, x = chroma * (1 - Math.Abs((hue / 60) % 2 - 1)), m = value - chroma;
            double r = 0, g = 0, b = 0;
            if (hue < 60) { r = chroma; g = x; }
            else if (hue < 120) { r = x; g = chroma; }
            else if (hue < 180) { g = chroma; b = x; }
            else if (hue < 240) { g = x; b = chroma; }
            else if (hue < 300) { r = x; b = chroma; }
            else { r = chroma; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }
        public static void ToHsv(Color color, out double hue, out double saturation, out double value)
        {
            int max = Math.Max(color.R, Math.Max(color.G, color.B)), min = Math.Min(color.R, Math.Min(color.G, color.B));
            hue = color.GetHue(); saturation = max == 0 ? 0 : (max - min) / (double)max; value = max / 255.0;
        }
    }
    sealed class PaletteField : Control
    {
        public double Hue { get; private set; }
        public double Saturation { get; private set; }
        public double Brightness { get; private set; }
        public event Action SelectionChanged;
        public PaletteField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross; TabStop = true; AccessibleName = "颜色调色盘";
            AccessibleDescription = "点击或拖动选色；左右调整浓淡，上下调整明暗。也可使用方向键。";
        }
        public void SetSelection(double hue, double saturation, double brightness)
        { Hue = hue; Saturation = PaletteMath.Clamp(saturation); Brightness = PaletteMath.Clamp(brightness); Invalidate(); }
        internal void SelectAt(Point point)
        {
            Saturation = PaletteMath.Clamp(point.X / (double)Math.Max(1, Width - 1));
            Brightness = 1 - PaletteMath.Clamp(point.Y / (double)Math.Max(1, Height - 1));
            Invalidate(); if (SelectionChanged != null) SelectionChanged();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Width < 2 || Height < 2) return; Graphics g = e.Graphics;
            using (LinearGradientBrush horizontal = new LinearGradientBrush(new Point(0, 0), new Point(Width - 1, 0), Color.White, PaletteMath.FromHsv(Hue, 1, 1))) g.FillRectangle(horizontal, ClientRectangle);
            using (LinearGradientBrush vertical = new LinearGradientBrush(new Point(0, 0), new Point(0, Height - 1), Color.FromArgb(0, Color.Black), Color.Black)) g.FillRectangle(vertical, ClientRectangle);
            using (Pen border = new Pen(Color.FromArgb(120, 112, 103))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = (float)(Saturation * (Width - 1)), y = (float)((1 - Brightness) * (Height - 1));
            using (Pen dark = new Pen(Color.FromArgb(170, Color.Black), 3.5f)) g.DrawEllipse(dark, x - 5, y - 5, 10, 10);
            using (Pen light = new Pen(Color.White, 1.7f)) g.DrawEllipse(light, x - 5, y - 5, 10, 10);
            if (Focused) ControlPaint.DrawFocusRectangle(g, new Rectangle(2, 2, Width - 4, Height - 4));
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); Capture = true; SelectAt(e.Location); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture && e.Button == MouseButtons.Left) SelectAt(e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
        protected override bool IsInputKey(Keys keyData) { Keys key = keyData & Keys.KeyCode; return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); double step = e.Shift ? 0.05 : 0.01;
            if (e.KeyCode == Keys.Left) Saturation = PaletteMath.Clamp(Saturation - step);
            else if (e.KeyCode == Keys.Right) Saturation = PaletteMath.Clamp(Saturation + step);
            else if (e.KeyCode == Keys.Up) Brightness = PaletteMath.Clamp(Brightness + step);
            else if (e.KeyCode == Keys.Down) Brightness = PaletteMath.Clamp(Brightness - step);
            else return;
            e.Handled = e.SuppressKeyPress = true; Invalidate(); if (SelectionChanged != null) SelectionChanged();
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
    sealed class HuePalette : Control
    {
        public double Hue { get; private set; }
        public event Action<double> HueChanged;
        public HuePalette()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = true; AccessibleName = "彩虹色带"; AccessibleDescription = "点击或拖动选择色系，也可使用上下方向键。";
        }
        public void SetHue(double hue) { Hue = Math.Max(0, Math.Min(360, hue)); Invalidate(); }
        internal void SelectAt(Point point)
        { SetHue(PaletteMath.Clamp(point.Y / (double)Math.Max(1, Height - 1)) * 360); if (HueChanged != null) HueChanged(Hue); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Width < 2 || Height < 6) return; Graphics g = e.Graphics;
            for (int i = 0; i < 6; i++)
            {
                int top = i * Height / 6, bottom = (i + 1) * Height / 6;
                using (LinearGradientBrush brush = new LinearGradientBrush(new Point(0, top), new Point(0, bottom), PaletteMath.FromHsv(i * 60, 1, 1), PaletteMath.FromHsv((i + 1) * 60, 1, 1))) g.FillRectangle(brush, 0, top, Width, bottom - top);
            }
            using (Pen border = new Pen(Color.FromArgb(120, 112, 103))) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            float y = (float)(Hue / 360 * (Height - 1));
            using (Pen dark = new Pen(Color.FromArgb(190, Color.Black), 5)) g.DrawLine(dark, 1, y, Width - 2, y);
            using (Pen light = new Pen(Color.White, 2)) g.DrawLine(light, 1, y, Width - 2, y);
            if (Focused) ControlPaint.DrawFocusRectangle(g, new Rectangle(2, 2, Width - 4, Height - 4));
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); Capture = true; SelectAt(e.Location); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture && e.Button == MouseButtons.Left) SelectAt(e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
        protected override bool IsInputKey(Keys keyData) { Keys key = keyData & Keys.KeyCode; return key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
            SetHue(Hue + (e.KeyCode == Keys.Up ? -1 : 1) * (e.Shift ? 10 : 1)); e.Handled = e.SuppressKeyPress = true;
            if (HueChanged != null) HueChanged(Hue);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }
}

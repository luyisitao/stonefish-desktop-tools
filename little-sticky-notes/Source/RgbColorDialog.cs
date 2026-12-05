using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace LocalNotes
{
    sealed class RgbColorDialog : Form
    {
        readonly PaletteField palette = new PaletteField();
        readonly HuePalette hueStrip = new HuePalette();
        readonly TextBox hex = new TextBox();
        readonly Label validation = new Label();
        readonly Button apply = new Button();
        readonly Color initial;
        readonly ColorSample sample;
        bool updating;
        public Color SelectedColor { get; private set; }
        public event Action<Color> ColorChanged;
        public static string ToHex(Color color) { return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2"); }
        public static bool TryParseHex(string text, out Color color)
        {
            color = Color.Empty;
            string raw = (text ?? "").Trim(); if (raw.StartsWith("#")) raw = raw.Substring(1);
            int rgb;
            if (raw.Length != 6 || !Int32.TryParse(raw, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb)) return false;
            color = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); return true;
        }
        public RgbColorDialog(Color current, NoteData note)
        {
            initial = current; Text = "小便笺 · 调色盘选色"; StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(644, 414); BackColor = Color.FromArgb(247, 245, 238);
            Font = NotesContext.UiFont(16, FontStyle.Regular);
            Controls.Add(new Label { Text = "挑一个喜欢的颜色", AutoSize = true, Location = new Point(24, 18), Font = NotesContext.UiFont(23, FontStyle.Regular) });
            Controls.Add(new Label { Text = "色盘选明暗 · 彩虹色带选色系", AutoSize = true, Location = new Point(25, 54), Font = NotesContext.UiFont(12, FontStyle.Regular), ForeColor = Color.DimGray });
            palette.SetBounds(24, 88, 280, 190); Controls.Add(palette);
            hueStrip.SetBounds(318, 88, 22, 190); Controls.Add(hueStrip);
            palette.SelectionChanged += delegate { if (!updating) SelectHsv(palette.Hue, palette.Saturation, palette.Brightness); };
            hueStrip.HueChanged += delegate(double hue) { if (!updating) SelectHsv(hue, palette.Saturation, palette.Brightness); };
            string[] swatches = ShowcaseDesign.Palette.Concat(new[] { "#F2E8D5", "#B8D4C5", "#B6CEE0", "#D2C3E1", "#E7B9BF", "#F1D17C" }).ToArray();
            for (int i = 0; i < swatches.Length; i++)
            {
                string value = swatches[i]; Color color = ShowcaseDesign.Paper(value);
                Button chip = new Button { Tag = value, BackColor = color, ForeColor = ShowcaseDesign.Foreground(color), FlatStyle = FlatStyle.Flat,
                    Location = new Point(24 + i * 27, 291), Size = new Size(22, 22), AccessibleName = "常用颜色 " + value,
                    Padding = Padding.Empty, Margin = Padding.Empty, Font = NotesContext.UiFont(11, FontStyle.Regular) };
                chip.FlatAppearance.BorderColor = Color.FromArgb(173, 165, 152); chip.Click += delegate { SelectColor(color); }; Controls.Add(chip);
            }
            Controls.Add(new Label { Text = "色值", AutoSize = true, Location = new Point(25, 332), Font = NotesContext.UiFont(13, FontStyle.Regular) });
            hex.SetBounds(76, 325, 146, 30); hex.CharacterCasing = CharacterCasing.Upper; hex.MaxLength = 7;
            hex.Name = "HexValue"; hex.AccessibleName = "十六进制颜色 HEX"; hex.TextChanged += HexChanged; Controls.Add(hex);
            validation.SetBounds(25, 355, 319, 16); validation.Font = NotesContext.UiFont(10, FontStyle.Regular); validation.ForeColor = Color.Firebrick; Controls.Add(validation);
            sample = new ColorSample(note); sample.SetBounds(368, 22, 252, 294); Controls.Add(sample);
            Button reset = new Button { Text = "恢复原色", Location = new Point(24, 369), Size = new Size(100, 32) };
            reset.Click += delegate { SelectColor(initial); }; Controls.Add(reset);
            Button cancel = new Button { Text = "取消", Location = new Point(412, 369), Size = new Size(92, 32), DialogResult = DialogResult.Cancel }; Controls.Add(cancel);
            apply.Text = "应用颜色"; apply.SetBounds(516, 369, 104, 32);
            apply.Click += delegate { ValidateChildren(); if (apply.Enabled) { DialogResult = DialogResult.OK; Close(); } }; Controls.Add(apply);
            AcceptButton = apply; CancelButton = cancel; SelectColor(initial);
        }
        void SelectHsv(double hue, double saturation, double brightness)
        {
            ApplySelection(PaletteMath.FromHsv(hue, saturation, brightness), hue, saturation, brightness, true);
        }
        void HexChanged(object sender, EventArgs e)
        {
            if (updating) return;
            Color color;
            if (!TryParseHex(hex.Text, out color))
            { apply.Enabled = false; validation.Text = "请输入6位十六进制色值，例如 #F2E8D5"; hex.BackColor = Color.FromArgb(255, 235, 232); return; }
            SelectColor(color, false);
        }
        void SelectColor(Color color) { SelectColor(color, true); }
        void SelectColor(Color color, bool updateHex)
        {
            double hue, saturation, brightness; PaletteMath.ToHsv(color, out hue, out saturation, out brightness);
            if (saturation == 0) hue = hueStrip.Hue;
            ApplySelection(color, hue, saturation, brightness, updateHex);
        }
        void ApplySelection(Color color, double hue, double saturation, double brightness, bool updateHex)
        {
            updating = true;
            try
            {
                SelectedColor = Color.FromArgb(color.R, color.G, color.B);
                palette.SetSelection(hue, saturation, brightness); hueStrip.SetHue(hue);
                if (updateHex) hex.Text = ToHex(color);
                apply.Enabled = true; validation.Text = ""; hex.BackColor = Color.White;
                sample.SampleColor = SelectedColor; sample.Invalidate();
                string selected = ToHex(color);
                foreach (Button chip in Controls.OfType<Button>().Where(b => b.Tag is string))
                { chip.Text = (string)chip.Tag == selected ? "✓" : ""; chip.FlatAppearance.BorderSize = (string)chip.Tag == selected ? 2 : 1; }
            }
            finally { updating = false; }
            if (ColorChanged != null) ColorChanged(SelectedColor);
        }
    }

    sealed class ColorSample : Panel
    {
        readonly NoteData note;
        public Color SampleColor;
        public ColorSample(NoteData data)
        { note = data; DoubleBuffered = true; BackColor = Color.FromArgb(247, 245, 238); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Color ink = ShowcaseDesign.Foreground(SampleColor);
            using (GraphicsPath p = ShowcaseDesign.Round(new RectangleF(0.8f, 0.8f, Width - 1.6f, Height - 1.6f), 19))
            using (Brush b = new SolidBrush(SampleColor))
            using (Pen border = new Pen(Color.FromArgb(50, ink))) { g.FillPath(b, p); g.DrawPath(border, p); }
            ShowcaseDesign.Text(g, note.Title, 20, FontStyle.Regular, ink, new RectangleF(19, 18, Width - 38, 31), StringAlignment.Near);
            ShowcaseDesign.Text(g, "TODAY / " + DateTime.Now.ToString("MM.dd"), 11, FontStyle.Bold, Color.FromArgb(180, ink), new RectangleF(20, 52, Width - 40, 23), StringAlignment.Near);
            var entries = TaskEntry.Parse(note.Text).Take(3).ToList();
            for (int i = 0; i < entries.Count; i++)
            {
                int y = 93 + i * 44; Color rowInk = Color.FromArgb(entries[i].Done ? 130 : 245, ink);
                using (Pen circle = new Pen(rowInk, 1.3f)) g.DrawEllipse(circle, 20, y + 4, 16, 16);
                if (entries[i].Done) ShowcaseDesign.Text(g, "✓", 12, FontStyle.Regular, rowInk, new RectangleF(20, y + 2, 16, 20), StringAlignment.Center);
                ShowcaseDesign.Text(g, entries[i].Title, 14, FontStyle.Regular, rowInk, new RectangleF(45, y, Width - 61, 26), StringAlignment.Near);
                using (Pen rule = new Pen(Color.FromArgb(24, ink))) g.DrawLine(rule, 45, y + 33, Width - 20, y + 33);
            }
            ShowcaseDesign.Text(g, "文字随背景深浅自动适配", 10.5f, FontStyle.Regular, Color.FromArgb(170, ink), new RectangleF(20, Height - 32, Width - 40, 20), StringAlignment.Near);
        }
    }
}

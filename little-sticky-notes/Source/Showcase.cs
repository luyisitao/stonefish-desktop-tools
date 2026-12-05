using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LocalNotes
{
    sealed class TaskEntry
    {
        public bool Done;
        public string Title = "";
        public string Detail = "";
        public static List<TaskEntry> Parse(string text)
        {
            List<TaskEntry> result = new List<TaskEntry>();
            foreach (string source in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = source.Trim();
                if (line.Length == 0) continue;
                bool done = line.StartsWith("[x]", StringComparison.OrdinalIgnoreCase) || line.StartsWith("[✓]");
                if (done || line.StartsWith("[ ]")) line = line.Substring(3).Trim();
                int split = line.IndexOf('|');
                result.Add(new TaskEntry { Done = done, Title = split < 0 ? line : line.Substring(0, split).Trim(),
                    Detail = split < 0 ? "" : line.Substring(split + 1).Trim() });
            }
            return result;
        }
        public static string Serialize(IEnumerable<TaskEntry> entries)
        {
            return String.Join("\r\n", entries.Select(e => (e.Done ? "[x] " : "[ ] ") + e.Title +
                (String.IsNullOrWhiteSpace(e.Detail) ? "" : " | " + e.Detail)));
        }
    }

    static class ShowcaseDesign
    {
        public static readonly Color Ink = Color.FromArgb(250, 247, 235);
        public static readonly string[] Palette = { "#878477", "#717B6C", "#A18480", "#747F89", "#827889", "#81796C" };
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Text(Graphics g, string text, float size, FontStyle style, Color color, RectangleF rect, StringAlignment align)
        {
            using (Font f = NotesContext.UiFont(size, style))
            using (Brush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = align; format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter; format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, f, brush, rect, format);
            }
        }
        public static Color Paper(string value)
        {
            Color color;
            return RgbColorDialog.TryParseHex(value, out color) ? color : ColorTranslator.FromHtml(Palette[0]);
        }
        public static Color Foreground(Color paper)
        {
            double[] channels = { paper.R / 255.0, paper.G / 255.0, paper.B / 255.0 };
            for (int i = 0; i < channels.Length; i++) channels[i] = channels[i] <= 0.04045 ? channels[i] / 12.92 : Math.Pow((channels[i] + 0.055) / 1.055, 2.4);
            double luminance = channels[0] * 0.2126 + channels[1] * 0.7152 + channels[2] * 0.0722;
            return luminance > 0.30 ? Color.FromArgb(43, 49, 43) : Ink;
        }
        public static AppData Examples()
        {
            AppData data = new AppData();
            data.Notes.Add(new NoteData { Title = "今日安排", Color = Palette[0], FontSize = 24, Showcase = true,
                Text = "[ ] 给绿植浇水、花瓶换水 | 先看看盆土，倒掉托盘里的积水\r\n[x] 铲猫砂，换一碗清水 | 饭碗洗干净，散落的猫砂扫一扫\r\n[ ] 出门顺手带走垃圾 | 厨房垃圾分类，换上新的垃圾袋\r\n[ ] 下班路上买一束花 | 洋甘菊或小雏菊，让书桌亮起来\r\n[x] 收拾桌面，开窗通风 | 留一块空白，给今天一个好开始" });
            data.Notes.Add(new NoteData { Title = "工作与灵感", Color = Palette[1], FontSize = 24, Showcase = true,
                Text = "[ ] 整理本周的内容选题 | 收集三个灵感，挑一个认真完成\r\n[ ] 完成副屏产品图初稿 | 统一画面色调，留出文案的位置\r\n[x] 把设计素材归档备份 | 按日期整理图片、文案和源文件\r\n[ ] 留一小时，专心做事 | 暂时关掉通知，把想法变成作品\r\n[x] 记下刚刚冒出的想法 | 好的灵感，值得有一个固定位置" });
            data.Notes.Add(new NoteData { Title = "生活小计划", Color = Palette[2], FontSize = 24, Showcase = true,
                Text = "[ ] 补一卷黑色 PETG 耗材 | 看看余量，顺便整理打印工具\r\n[x] 列好这周的采购清单 | 鸡蛋、牛奶、猫粮，还有喜欢的水果\r\n[ ] 读二十页没读完的书 | 泡一杯热茶，把手机放远一点\r\n[ ] 傍晚去附近走一走 | 看看落日，也给自己一点放空时间\r\n[ ] 周末留给一部老电影 | 选一部想看很久的，慢慢享受" });
            return data;
        }
        public static List<Rectangle> Fill(int count, Rectangle area)
        {
            List<Rectangle> result = new List<Rectangle>(); if (count == 0) return result;
            int margin = Math.Min(12, Math.Min(area.Width, area.Height) / 24);
            int gap = Math.Min(14, Math.Min(area.Width, area.Height) / 30);
            int columns = Math.Max(1, Math.Min(count, (area.Width + gap - margin * 2) / 540));
            int rows = (count + columns - 1) / columns;
            int w = (area.Width - margin * 2 - gap * (columns - 1)) / columns;
            int h = (area.Height - margin * 2 - gap * (rows - 1)) / rows;
            if (w < 420 || h < 300)
            {
                int cardWidth = Math.Min(620, area.Width - margin * 2), cardHeight = Math.Min(440, area.Height - margin * 2);
                int stacks = Math.Max(1, Math.Min(count, (area.Width - margin * 2 + gap) / (cardWidth + gap)));
                int levels = (count + stacks - 1) / stacks;
                int left = area.Left + (area.Width - stacks * cardWidth - (stacks - 1) * gap) / 2;
                int freeHeight = Math.Max(0, area.Height - margin * 2 - cardHeight);
                for (int i = 0; i < count; i++) result.Add(new Rectangle(left + i % stacks * (cardWidth + gap),
                    area.Top + margin + (levels <= 1 ? 0 : freeHeight * (i / stacks) / (levels - 1)), cardWidth, cardHeight));
                return result;
            }
            for (int i = 0; i < count; i++)
                result.Add(new Rectangle(area.Left + margin + i % columns * (w + gap), area.Top + margin + i / columns * (h + gap), w, h));
            return result;
        }
    }

    sealed class NoteForm : Form
    {
        readonly NotesContext owner;
        public readonly NoteData Note;
        readonly ToolTip hints = new ToolTip();
        readonly System.Windows.Forms.Timer dayTimer = new System.Windows.Forms.Timer();
        ContextMenuStrip actionsMenu;
        Color? previewColor;
        bool placing, temporaryPlacement;
        int scrollOffset, hoverRow = -1, hoverButton = -1;
        string saveStatus = "已保存";
        bool saveError;
        const int ContentTop = 112;
        public float BodyFontSize { get { return Note.FontSize; } }
        int Sidebar { get { return Width >= 560 ? 150 : 122; } }
        int RowHeight { get { return Math.Max(54, (int)Math.Ceiling(Note.FontSize) + 32); } }
        int VisibleRows { get { return Math.Max(1, (Height - ContentTop - 51) / RowHeight); } }
        public int CompletedCount { get { return TaskEntry.Parse(Note.Text).Count(t => t.Done); } }
        public int ShownTaskCount { get { return Math.Min(VisibleRows, TaskEntry.Parse(Note.Text).Count); } }
        public NoteForm(NotesContext context, NoteData note)
        {
            owner = context; Note = note;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; MinimumSize = new Size(420, 300);
            Bounds = new Rectangle(note.X, note.Y, Math.Max(MinimumSize.Width, note.Width), Math.Max(MinimumSize.Height, note.Height));
            TopMost = note.Pinned; Text = "小便笺 · " + note.Title; Icon = NotesContext.MakeIcon();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = ShowcaseDesign.Paper(note.Color); UpdateRoundRegion();
            dayTimer.Interval = 30000; dayTimer.Tick += delegate { Invalidate(); }; dayTimer.Start();
            Resize += delegate { UpdateRoundRegion(); Invalidate(); };
            ResizeEnd += delegate { SaveGeometry(true); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (owner != null && !owner.Exiting && e.CloseReason != CloseReason.WindowsShutDown)
                { e.Cancel = true; owner.HideNote(Note); owner.SaveNow(); }
                else if (owner != null && e.CloseReason == CloseReason.WindowsShutDown) owner.SaveNow();
            };
        }
        void UpdateRoundRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (GraphicsPath path = ShowcaseDesign.Round(new RectangleF(0, 0, Width, Height), 26))
            { Region old = Region; Region = new Region(path); if (old != null) old.Dispose(); }
        }
        Rectangle ButtonBounds(int index) { return new Rectangle(Width - 124 + index * 34, 21, 30, 32); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Color paper = previewColor ?? ShowcaseDesign.Paper(Note.Color); Color ink = ShowcaseDesign.Foreground(paper);
            using (LinearGradientBrush b = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(Math.Min(255, paper.R + 3), Math.Min(255, paper.G + 3), Math.Min(255, paper.B + 3)),
                Color.FromArgb(Math.Max(0, paper.R - 3), Math.Max(0, paper.G - 3), Math.Max(0, paper.B - 3)), 90f)) g.FillRectangle(b, ClientRectangle);
            using (GraphicsPath border = ShowcaseDesign.Round(new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 1.5f), 26))
            using (Pen pen = new Pen(Color.FromArgb(70, ink), 1.2f)) g.DrawPath(pen, border);
            float center = Sidebar / 2f + 3;
            using (Brush badge = new SolidBrush(Color.FromArgb(26, ink))) g.FillEllipse(badge, center - 28, 34, 56, 56);
            DrawSymbol(g, new PointF(center, 62), ink);
            string motto = Note.Title.Contains("工作") ? "专注当下，也记得休息" : Note.Title.Contains("生活") ? "日子平常，也有小欢喜" : "慢慢来，也没关系";
            ShowcaseDesign.Text(g, motto, Width >= 560 ? 12.5f : 10.5f, FontStyle.Regular, Color.FromArgb(210, ink), new RectangleF(8, 103, Sidebar - 10, 30), StringAlignment.Center);
            float dateTop = Math.Max(143, Height - 235);
            DateTime today = DateTime.Now;
            ShowcaseDesign.Text(g, today.Day.ToString("00"), Height < 360 ? 62 : 78, FontStyle.Regular, ink, new RectangleF(12, dateTop, Sidebar - 18, 92), StringAlignment.Center);
            ShowcaseDesign.Text(g, today.ToString("dddd", CultureInfo.GetCultureInfo("zh-CN")), 22, FontStyle.Bold, ink, new RectangleF(12, dateTop + 88, Sidebar - 18, 34), StringAlignment.Center);
            ShowcaseDesign.Text(g, today.ToString("yyyy.MM.dd"), 12, FontStyle.Regular, Color.FromArgb(200, ink), new RectangleF(12, dateTop + 125, Sidebar - 18, 23), StringAlignment.Center);
            if (Height >= 400) ShowcaseDesign.Text(g, "把每一天，过得有条理", 10, FontStyle.Regular, Color.FromArgb(130, ink), new RectangleF(8, Height - 42, Sidebar - 10, 20), StringAlignment.Center);
            using (Pen divider = new Pen(Color.FromArgb(38, ink), 1)) g.DrawLine(divider, Sidebar + 4, 90, Sidebar + 4, Height - 35);
            int left = Sidebar + 28;
            float headingSize = Width >= 570 ? 24 : 20;
            ShowcaseDesign.Text(g, Note.Title, headingSize, FontStyle.Regular, ink, new RectangleF(left, 24, Math.Max(55, Width - left - 134), 37), StringAlignment.Near);
            List<TaskEntry> entries = TaskEntry.Parse(Note.Text);
            string tag = Note.Title.Contains("工作") ? "FOCUS" : Note.Title.Contains("生活") ? "LIFE" : "TODAY";
            ShowcaseDesign.Text(g, tag + " / " + entries.Count.ToString("00"), 11.5f, FontStyle.Bold, Color.FromArgb(181, ink), new RectangleF(left + 1, 67, Width - left - 24, 22), StringAlignment.Near);
            for (int i = 0; i < 3; i++) DrawHeaderButton(g, i, ink);
            int capacity = VisibleRows;
            scrollOffset = Math.Max(0, Math.Min(scrollOffset, Math.Max(0, entries.Count - capacity)));
            for (int row = 0; row < capacity && row + scrollOffset < entries.Count; row++)
            {
                TaskEntry item = entries[row + scrollOffset]; int y = ContentTop + row * RowHeight;
                if (hoverRow == row)
                    using (Brush b = new SolidBrush(Color.FromArgb(9, ink)))
                    using (GraphicsPath p = ShowcaseDesign.Round(new RectangleF(left - 8, y - 4, Width - left - 12, RowHeight - 2), 8)) g.FillPath(b, p);
                Color rowInk = Color.FromArgb(item.Done ? 125 : 245, ink);
                RectangleF circle = new RectangleF(left + 1, y + 4, 24, 24);
                using (Pen pen = new Pen(Color.FromArgb(item.Done ? 120 : 210, ink), 1.6f)) g.DrawEllipse(pen, circle);
                if (item.Done)
                    using (Pen tick = new Pen(Color.FromArgb(150, ink), 1.8f))
                    { tick.StartCap = tick.EndCap = LineCap.Round; g.DrawLines(tick, new PointF[] { new PointF(left + 7, y + 16), new PointF(left + 12, y + 21), new PointF(left + 21, y + 11) }); }
                int tx = left + 40, tw = Math.Max(30, Width - tx - 24);
                ShowcaseDesign.Text(g, item.Title, Note.FontSize, FontStyle.Regular, rowInk, new RectangleF(tx, y - 3, tw, Note.FontSize + 14), StringAlignment.Near);
                if (item.Done)
                {
                    using (Font font = NotesContext.UiFont(Note.FontSize, FontStyle.Regular))
                    using (Pen strike = new Pen(Color.FromArgb(90, ink)))
                    { float length = Math.Min(tw, g.MeasureString(item.Title, font, tw, StringFormat.GenericTypographic).Width); g.DrawLine(strike, tx, y + Note.FontSize / 2 + 4, tx + length, y + Note.FontSize / 2 + 4); }
                }
                ShowcaseDesign.Text(g, item.Detail, Math.Max(11.5f, Note.FontSize * 0.5f), FontStyle.Regular, Color.FromArgb(item.Done ? 100 : 170, ink), new RectangleF(tx + 1, y + Note.FontSize + 8, tw - 1, 20), StringAlignment.Near);
                using (Pen rule = new Pen(Color.FromArgb(20, ink))) g.DrawLine(rule, left + 39, y + RowHeight - 4, Width - 25, y + RowHeight - 4);
            }
            if (entries.Count == 0) ShowcaseDesign.Text(g, "双击这里，记下第一件小事", 18, FontStyle.Regular, Color.FromArgb(180, ink), new RectangleF(left, ContentTop, Width - left - 25, 80), StringAlignment.Near);
            int completed = entries.Count(t => t.Done);
            for (int i = 0; i < Math.Min(entries.Count, 12); i++)
                using (Brush b = new SolidBrush(Color.FromArgb(i < completed ? 195 : 40, ink)))
                using (GraphicsPath p = ShowcaseDesign.Round(new RectangleF(left + i * 14, Height - 31, 9, 3), 1.5f)) g.FillPath(b, p);
            string footer = saveError ? saveStatus : completed.ToString("00") + " / " + entries.Count.ToString("00") + " 已完成";
            if (entries.Count > capacity) footer = (scrollOffset + 1) + "–" + Math.Min(entries.Count, scrollOffset + capacity) + " / " + entries.Count + " · 滚动查看更多";
            ShowcaseDesign.Text(g, footer, 11, FontStyle.Regular, Color.FromArgb(saveError ? 255 : 160, ink), new RectangleF(left + 82, Height - 43, Width - left - 108, 25), StringAlignment.Far);
        }
        void DrawSymbol(Graphics g, PointF c, Color ink)
        {
            using (Brush b = new SolidBrush(ink))
            {
                if (Note.Title.Contains("工作"))
                {
                    using (Pen p = new Pen(ink, 2))
                    { g.DrawEllipse(p, c.X - 10, c.Y - 15, 20, 23); g.DrawLine(p, c.X - 6, c.Y + 12, c.X + 6, c.Y + 12); g.DrawLine(p, c.X - 4, c.Y + 17, c.X + 4, c.Y + 17); }
                }
                else if (Note.Title.Contains("生活"))
                {
                    using (GraphicsPath heart = new GraphicsPath())
                    { heart.AddBezier(c.X, c.Y + 14, c.X - 31, c.Y - 3, c.X - 10, c.Y - 26, c.X, c.Y - 9); heart.AddBezier(c.X, c.Y - 9, c.X + 10, c.Y - 26, c.X + 31, c.Y - 3, c.X, c.Y + 14); g.FillPath(b, heart); }
                }
                else
                { g.FillEllipse(b, c.X - 10, c.Y - 16, 6, 26); g.FillEllipse(b, c.X + 4, c.Y - 18, 6, 28); g.FillEllipse(b, c.X - 10, c.Y + 14, 6, 6); g.FillEllipse(b, c.X + 4, c.Y + 14, 6, 6); }
            }
        }
        void DrawHeaderButton(Graphics g, int index, Color ink)
        {
            Rectangle r = ButtonBounds(index);
            if (hoverButton == index) using (Brush b = new SolidBrush(Color.FromArgb(25, ink)))
                using (GraphicsPath p = ShowcaseDesign.Round(r, 8)) g.FillPath(b, p);
            float x = r.X + 15, y = r.Y + 16;
            using (Pen pen = new Pen(Color.FromArgb(210, ink), 1.5f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (index == 0) { g.DrawLine(pen, x - 7, y, x + 7, y); g.DrawLine(pen, x, y - 7, x, y + 7); }
                else if (index == 2) { g.DrawLine(pen, x - 5, y - 5, x + 5, y + 5); g.DrawLine(pen, x + 5, y - 5, x - 5, y + 5); }
                else using (Brush b = new SolidBrush(Color.FromArgb(210, ink)))
                    for (int j = -1; j <= 1; j++) g.FillEllipse(b, x + j * 6 - 1.4f, y - 1.4f, 2.8f, 2.8f);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); int newButton = -1;
            for (int i = 0; i < 3; i++) if (ButtonBounds(i).Contains(e.Location)) newButton = i;
            int newRow = e.X >= Sidebar + 22 && e.Y >= ContentTop && e.Y < Height - 51 ? (e.Y - ContentTop) / RowHeight : -1;
            if (newButton != hoverButton || newRow != hoverRow)
            {
                hoverButton = newButton; hoverRow = newRow; Invalidate();
                hints.SetToolTip(this, newButton == 0 ? "新增便笺" : newButton == 1 ? "编辑、颜色、字号与管理" : newButton == 2 ? "收起便笺，保留内容" : "");
            }
            Cursor = newButton >= 0 || (newRow >= 0 && e.X <= Sidebar + 63) ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e) { hoverRow = hoverButton = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { BuildMenu().Show(this, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (saveError && e.Y >= Height - 45 && owner != null) { owner.SaveNow(); return; }
            for (int i = 0; i < 3; i++) if (ButtonBounds(i).Contains(e.Location))
            {
                if (i == 0 && owner != null) owner.AddNote();
                else if (i == 1) BuildMenu().Show(this, new Point(Width - 140, 58));
                else if (i == 2 && owner != null) { owner.HideNote(Note); owner.SaveNow(); }
                return;
            }
            if (e.Y >= ContentTop && e.Y < Height - 51 && e.X >= Sidebar + 22 && e.X <= Sidebar + 64)
            { ToggleTask(scrollOffset + (e.Y - ContentTop) / RowHeight); return; }
            if (e.Clicks >= 2) { Edit(); return; }
            if (e.Y < 97 || e.X < Sidebar)
            { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); SaveGeometry(true); }
        }
        public void ToggleTask(int index)
        {
            List<TaskEntry> entries = TaskEntry.Parse(Note.Text);
            if (index < 0 || index >= entries.Count) return;
            entries[index].Done = !entries[index].Done; Note.Text = TaskEntry.Serialize(entries); Changed();
        }
        public void UpdateContent(string title, IEnumerable<TaskEntry> tasks)
        { Note.Title = title; Note.Text = TaskEntry.Serialize(tasks); Text = "小便笺 · " + title; scrollOffset = 0; Changed(); }
        public void FocusBody() { BeginInvoke((Action)Edit); }
        void Edit()
        {
            using (EntryEditor editor = new EntryEditor(Note))
                if (editor.ShowDialog(this) == DialogResult.OK) UpdateContent(editor.NoteTitle, editor.Entries);
        }
        internal void PreviewColor(Color? color)
        { previewColor = color; BackColor = color ?? ShowcaseDesign.Paper(Note.Color); Invalidate(); }
        public void ApplyColor(Color color)
        { previewColor = null; Note.Color = RgbColorDialog.ToHex(color); BackColor = ShowcaseDesign.Paper(Note.Color); Changed(); }
        void EditColor()
        {
            try
            {
                using (RgbColorDialog picker = new RgbColorDialog(ShowcaseDesign.Paper(Note.Color), Note))
                {
                    picker.ColorChanged += delegate(Color color) { PreviewColor(color); };
                    if (picker.ShowDialog(this) == DialogResult.OK) ApplyColor(picker.SelectedColor);
                }
            }
            finally { PreviewColor(null); }
        }
        public void AdjustFont(int delta) { SetFontSize(Note.FontSize + delta); Changed(); }
        public void SetFontSize(float pixels) { Note.FontSize = Math.Max(16, Math.Min(48, pixels)); Invalidate(); }
        public void SetStatus(string text, bool error) { saveStatus = text; saveError = error; Invalidate(); }
        void Changed() { Invalidate(); if (owner != null) owner.Changed(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0) AdjustFont(e.Delta > 0 ? 2 : -2);
            else { scrollOffset += e.Delta > 0 ? -1 : 1; Invalidate(); }
            base.OnMouseWheel(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add) || keyData == (Keys.Control | Keys.Shift | Keys.Oemplus)) { AdjustFont(2); return true; }
            if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract)) { AdjustFont(-2); return true; }
            if (keyData == (Keys.Control | Keys.S)) { if (owner != null) owner.SaveNow(); return true; }
            if (keyData == (Keys.Control | Keys.E)) { Edit(); return true; }
            if (keyData == (Keys.Control | Keys.N)) { if (owner != null) owner.AddNote(); return true; }
            if (keyData == Keys.Escape) { if (owner != null) owner.HideNote(Note); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        internal ContextMenuStrip BuildMenu()
        {
            if (actionsMenu != null && !actionsMenu.IsDisposed) return actionsMenu;
            ContextMenuStrip menu = new ContextMenuStrip(); menu.Font = NotesContext.UiFont(16, FontStyle.Regular);
            actionsMenu = menu;
            menu.Items.Add("编辑内容…", null, delegate { Edit(); });
            menu.Items.Add("新增便笺", null, delegate { if (owner != null) owner.AddNote(); });
            ToolStripMenuItem colors = new ToolStripMenuItem("便笺配色");
            string[] names = { "暖灰褐", "鼠尾草绿", "豆沙粉", "雾霾蓝", "灰紫", "咖啡褐" };
            for (int i = 0; i < names.Length; i++)
            { string color = ShowcaseDesign.Palette[i]; colors.DropDownItems.Add(names[i], null, delegate { ApplyColor(ShowcaseDesign.Paper(color)); }); }
            menu.Items.Add(colors);
            menu.Items.Add("调色盘选色…", null, delegate { BeginInvoke((Action)EditColor); });
            ToolStripMenuItem sizes = new ToolStripMenuItem("文字大小");
            foreach (int value in new int[] { 18, 20, 22, 24, 26, 28, 32, 36, 40, 48 })
            { int size = value; ToolStripMenuItem item = new ToolStripMenuItem(size + " px"); item.Tag = size; item.Checked = Note.FontSize == size; item.Click += delegate { SetFontSize(size); Changed(); }; sizes.DropDownItems.Add(item); }
            menu.Items.Add(sizes);
            ToolStripMenuItem pin = new ToolStripMenuItem("窗口置顶"); pin.Checked = Note.Pinned;
            pin.Click += delegate { Note.Pinned = !Note.Pinned; TopMost = Note.Pinned; Changed(); }; menu.Items.Add(pin);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("管理所有便笺", null, delegate { if (owner != null) owner.ShowManager(); });
            menu.Items.Add("将当前便笺铺满副屏", null, delegate { if (owner != null) owner.ApplyLayout(true); });
            menu.Items.Add("广告展示 · 三张卡片", null, delegate { if (owner != null) owner.Post(owner.SetupShowcase); });
            menu.Items.Add("收起这张便笺", null, delegate { if (owner != null) { owner.HideNote(Note); owner.SaveNow(); } });
            menu.Items.Add("移到回收站", null, delegate { if (owner != null) owner.ArchiveNote(Note); });
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("退出软件", null, delegate { if (owner != null) owner.Post(owner.ExitApp); });
            // Closed fires before ToolStrip finishes dismissing and reparenting its popup.
            // Keep this menu alive with its note; disposing in Closed breaks that cleanup.
            menu.Opening += delegate
            {
                pin.Checked = Note.Pinned;
                foreach (ToolStripMenuItem item in sizes.DropDownItems) item.Checked = Note.FontSize == (int)item.Tag;
            };
            return menu;
        }
        public void Place(Rectangle rectangle, bool temp)
        { placing = true; try { temporaryPlacement = temp; Bounds = rectangle; } finally { placing = false; } }
        public void EnsureScreen()
        {
            Rectangle saved = new Rectangle(Note.X, Note.Y, Math.Max(MinimumSize.Width, Note.Width), Math.Max(MinimumSize.Height, Note.Height));
            Screen preferred = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Note.ScreenName);
            Screen fallback = preferred ?? (owner == null ? Screen.PrimaryScreen : owner.PreferredScreen());
            Place(LocalNotes.LayoutEngine.KeepVisible(saved, fallback.WorkingArea), preferred == null);
        }
        void SaveGeometry(bool userMoved)
        {
            if (placing || !Visible || WindowState != FormWindowState.Normal || (temporaryPlacement && !userMoved)) return;
            temporaryPlacement = false; Note.X = Left; Note.Y = Top; Note.Width = Width; Note.Height = Height;
            Note.ScreenName = Screen.FromRectangle(Bounds).DeviceName; Changed();
        }
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    long l = m.LParam.ToInt64(); Point p = PointToClient(new Point((short)(l & 0xffff), (short)((l >> 16) & 0xffff)));
                    bool left = p.X < 5, right = p.X >= Width - 5, top = p.Y < 5, bottom = p.Y >= Height - 5;
                    m.Result = new IntPtr(top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 1);
                }
                return;
            }
            base.WndProc(ref m);
        }
        protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } }
        protected override void Dispose(bool disposing)
        { if (disposing) { if (actionsMenu != null) actionsMenu.Dispose(); hints.Dispose(); dayTimer.Dispose(); if (Icon != null) Icon.Dispose(); } base.Dispose(disposing); }
    }

    sealed class EntryEditor : Form
    {
        readonly TextBox heading = new TextBox();
        readonly DataGridView grid = new DataGridView();
        public string NoteTitle { get; private set; }
        public List<TaskEntry> Entries { get; private set; }
        public EntryEditor(NoteData note)
        {
            Text = "小便笺 · 编辑内容"; StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.None;
            Rectangle workArea = Screen.FromRectangle(new Rectangle(note.X, note.Y, note.Width, note.Height)).WorkingArea;
            ClientSize = new Size(Math.Min(704, workArea.Width - 32), Math.Min(470, workArea.Height - 64));
            MinimumSize = new Size(560, 360); BackColor = Color.FromArgb(247, 245, 238); Font = NotesContext.UiFont(16, FontStyle.Regular);
            Label label = new Label { Text = "把想做的事，写在这里", AutoSize = true, Location = new Point(24, 22), Font = NotesContext.UiFont(24, FontStyle.Regular) }; Controls.Add(label);
            heading.Text = note.Title; heading.SetBounds(24, 68, ClientSize.Width - 48, 34); heading.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(heading);
            grid.SetBounds(24, 120, ClientSize.Width - 48, ClientSize.Height - 202); grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.BackgroundColor = Color.FromArgb(255, 253, 246); grid.BorderStyle = BorderStyle.None; grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = true; grid.AllowUserToDeleteRows = true; grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.RowTemplate.Height = 46; grid.ColumnHeadersHeight = 38; grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Done", HeaderText = "完成", FillWeight = 16 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "待办事项", FillWeight = 65 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detail", HeaderText = "补充说明", FillWeight = 85 });
            foreach (TaskEntry e in TaskEntry.Parse(note.Text)) grid.Rows.Add(e.Done, e.Title, e.Detail);
            Controls.Add(grid);
            Label tip = new Label { Text = "在最后一行添加事项；每件事都可以填写补充说明。", AutoSize = true, Location = new Point(24, ClientSize.Height - 72), Anchor = AnchorStyles.Bottom | AnchorStyles.Left, ForeColor = Color.DimGray };
            tip.Font = NotesContext.UiFont(12, FontStyle.Regular); Controls.Add(tip);
            Button save = new Button { Text = "保存", Size = new Size(96, 36), Location = new Point(ClientSize.Width - 120, ClientSize.Height - 52), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            save.Click += delegate
            {
                grid.EndEdit(); NoteTitle = heading.Text.Trim(); Entries = new List<TaskEntry>();
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    string title = Convert.ToString(row.Cells[1].Value).Trim(), detail = Convert.ToString(row.Cells[2].Value).Trim();
                    if (title.Length == 0 && detail.Length == 0) continue;
                    Entries.Add(new TaskEntry { Done = row.Cells[0].Value is bool && (bool)row.Cells[0].Value, Title = title, Detail = detail });
                }
                DialogResult = DialogResult.OK; Close();
            };
            Button cancel = new Button { Text = "取消", Size = new Size(96, 36), Location = new Point(ClientSize.Width - 230, ClientSize.Height - 52), Anchor = AnchorStyles.Bottom | AnchorStyles.Right, DialogResult = DialogResult.Cancel };
            Button remove = new Button { Text = "移除此行", Size = new Size(110, 36), Location = new Point(24, ClientSize.Height - 52), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            remove.Click += delegate { if (grid.CurrentRow != null && !grid.CurrentRow.IsNewRow) grid.Rows.RemoveAt(grid.CurrentRow.Index); };
            Controls.Add(remove); Controls.Add(save); Controls.Add(cancel); CancelButton = cancel;
        }
    }
}

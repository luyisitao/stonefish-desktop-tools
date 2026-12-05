using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LocalNotes
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int awareness);
        [STAThread]
        static int Main(string[] args)
        {
            try { SetProcessDpiAwareness(2); } catch (DllNotFoundException) { SetProcessDPIAware(); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--self-test")
                return SelfTests.Run(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "LittleNotes-test.txt"));
            if (args.Length > 1 && args[0] == "--ui-test") return UiTests(args[1]);
            if (args.Length > 1 && args[0] == "--write-icon")
            {
                using (Icon icon = NotesContext.MakeIcon())
                using (FileStream stream = File.Create(args[1])) icon.Save(stream);
                return 0;
            }
            if (args.Length > 1 && args[0] == "--render-preview")
            {
                RenderPreview(args[1]);
                return 0;
            }
            string instanceName = "Local\\LittleNotes.LocalDesktop." + Environment.UserName;
            bool created;
            using (Mutex instance = new Mutex(true, instanceName, out created))
            using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Show"))
            using (EventWaitHandle showcaseEvent = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Showcase"))
            using (EventWaitHandle exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Exit"))
            {
                if (args.Contains("--exit")) { if (!created) exitEvent.Set(); return 0; }
                if (!created) { if (args.Contains("--showcase")) showcaseEvent.Set(); else showEvent.Set(); return 0; }
                try
                {
                    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LittleNotes");
                    using (NotesContext context = new NotesContext(new Store(folder), args.Contains("--showcase")))
                    {
                        RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showEvent,
                            delegate(object state, bool timedOut) { context.PostShowAll(); }, null, Timeout.Infinite, false);
                        RegisteredWaitHandle showcaseWait = ThreadPool.RegisterWaitForSingleObject(showcaseEvent,
                            delegate(object state, bool timedOut) { context.Post(context.SetupShowcase); }, null, Timeout.Infinite, false);
                        RegisteredWaitHandle exitWait = ThreadPool.RegisterWaitForSingleObject(exitEvent,
                            delegate(object state, bool timedOut) { context.Post(context.ExitApp); }, null, Timeout.Infinite, false);
                        Application.Run(context);
                        wait.Unregister(null);
                        showcaseWait.Unregister(null); exitWait.Unregister(null);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("便笺无法启动：\n" + ex.Message, "小便笺", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }
        static void RenderPreview(string file)
        {
            AppData sample = ShowcaseDesign.Examples();
            List<Rectangle> positions = ShowcaseDesign.Fill(sample.Notes.Count, new Rectangle(0, 0, 1920, 480));
            using (Bitmap canvas = new Bitmap(1920, 480))
            using (Graphics graphics = Graphics.FromImage(canvas))
            {
                graphics.Clear(Color.FromArgb(235, 231, 222));
                for (int i = 0; i < sample.Notes.Count; i++)
                {
                    NoteData note = sample.Notes[i];
                    using (NoteForm form = new NoteForm(null, note))
                    {
                        form.Size = positions[i].Size;
                        form.Location = new Point(-32000, -32000);
                        form.Opacity = 0;
                        form.Show();
                        Application.DoEvents();
                        form.PerformLayout();
                        using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                            GraphicsState state = graphics.Save();
                            using (GraphicsPath clip = ShowcaseDesign.Round(positions[i], 26)) graphics.SetClip(clip);
                            graphics.DrawImageUnscaled(bitmap, positions[i].Location);
                            graphics.Restore(state);
                        }
                    }
                }
                canvas.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static int UiTests(string reportPath)
        {
            List<string> results = new List<string>();
            string folder = Path.Combine(Path.GetTempPath(), "LittleNotesUiTest-" + Guid.NewGuid().ToString("N"));
            int failures = 0;
            try
            {
                AppData samples = ShowcaseDesign.Examples();
                if (samples.Notes.Count != 3 || samples.Notes.Any(n => TaskEntry.Parse(n.Text).Count != 5))
                    throw new Exception("三张展示便笺应各有五项完整内容");
                NoteData note = samples.Notes[0];
                using (NoteForm form = new NoteForm(null, note))
                {
                    form.Size = new Size(622, 456); form.Location = new Point(-32000, -32000); form.Opacity = 0;
                    form.Show(); Application.DoEvents();
                    if (form.ShownTaskCount != 5) throw new Exception("默认尺寸没有完整展示五项待办");
                    int done = form.CompletedCount; form.ToggleTask(0);
                    if (form.CompletedCount != done + 1 || !TaskEntry.Parse(note.Text)[0].Done) throw new Exception("勾选待办未更新状态");
                    form.ToggleTask(0);
                    results.Add("PASS：三张圆角卡片完整展示15项待办，勾选后完成进度同步改变。");
                    ContextMenuStrip actions = form.BuildMenu(); actions.Opacity = 0;
                    for (int repeat = 0; repeat < 3; repeat++)
                    {
                        actions.Show(form, new Point(10, 10)); Application.DoEvents();
                        actions.Close(ToolStripDropDownCloseReason.ItemClicked);
                        if (actions.IsDisposed) throw new Exception("菜单刚关闭就被释放，菜单点击后续处理将访问已释放的 ContextMenuStrip");
                        if (!Object.ReferenceEquals(actions, form.BuildMenu())) throw new Exception("菜单没有随便笺复用");
                    }
                    actions.Show(form, new Point(10, 10)); Application.DoEvents();
                    form.Hide(); Application.DoEvents();
                    if (actions.IsDisposed) throw new Exception("广告展示收起原便笺时释放了仍在处理点击的菜单");
                    form.Show(); Application.DoEvents();
                    note.Pinned = true; form.AdjustFont(4);
                    actions.Show(form, new Point(10, 10)); Application.DoEvents();
                    ToolStripMenuItem fontMenu = actions.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "文字大小");
                    if (!fontMenu.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "28 px").Checked ||
                        !actions.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "窗口置顶").Checked)
                        throw new Exception("复用菜单没有刷新字号和置顶状态");
                    actions.Close(); note.Pinned = false; form.AdjustFont(-4);
                    results.Add("PASS：菜单反复打开、点击关闭及原窗口被收起时保持有效，不访问已释放对象。");
                    float untouched = samples.Notes[1].FontSize;
                    form.AdjustFont(4);
                    if (form.BodyFontSize != 28 || samples.Notes[1].FontSize != untouched) throw new Exception("独立字号互相影响");
                    form.AdjustFont(100);
                    if (form.BodyFontSize != 48 || form.ShownTaskCount >= 5) throw new Exception("大字号未限制可见行数");
                    form.AdjustFont(-24);
                    results.Add("PASS：单张字号16–48px独立变化，大字内容通过滚动显示。");
                    form.UpdateContent("编辑后的便笺", TaskEntry.Parse("[x] 中文待办 | 补充说明\r\n[ ] 第二件事 | 仍需处理"));
                    if (note.Title != "编辑后的便笺" || form.CompletedCount != 1 || TaskEntry.Parse(note.Text)[1].Detail != "仍需处理")
                        throw new Exception("编辑中文或说明未更新模型");
                    Store store = new Store(folder); store.Save(samples);
                    NoteData loaded = new Store(folder).Load().Notes[0];
                    if (loaded.Text != note.Text || loaded.FontSize != 24 || !loaded.Showcase) throw new Exception("保存后待办、字号或展示标记丢失");
                    results.Add("PASS：中文事项、补充说明、完成状态、字号和展示标记重启后保持一致。");
                }
                NoteData displaced = new NoteData { ScreenName = "Disconnected test display", X = 7000, Y = 3000 };
                using (NoteForm form = new NoteForm(null, displaced))
                {
                    form.Opacity = 0; form.EnsureScreen(); form.Show(); Application.DoEvents();
                    form.Location = new Point(form.Left + 3, form.Top + 3); form.AdjustFont(4);
                    if (displaced.ScreenName != "Disconnected test display" || displaced.X != 7000 || displaced.Y != 3000)
                        throw new Exception("临时断屏后覆盖了原布局");
                    results.Add("PASS：副屏临时断开、系统移动及调字号后保留原屏幕位置。");
                }
                foreach (Rectangle area in new [] { new Rectangle(1016,2160,1920,480), new Rectangle(0,0,1872,480), new Rectangle(0,0,1920,1080) })
                {
                    List<Rectangle> layout = ShowcaseDesign.Fill(3, area);
                    for (int i = 0; i < layout.Count; i++)
                    {
                        if (!area.Contains(layout[i])) throw new Exception("展示卡片超出屏幕");
                        for (int j = 0; j < i; j++) if (layout[i].IntersectsWith(layout[j])) throw new Exception("展示卡片相互重叠");
                    }
                    double coverage = layout.Sum(r => (double)r.Width * r.Height) / (area.Width * (double)area.Height);
                    if (coverage < 0.88) throw new Exception("展示布局覆盖率不足");
                }
                results.Add("PASS：1920×480、1872×480、1920×1080展示布局完整可见且无重叠，覆盖率超过88%。");
                if (TaskEntry.Parse("原有第一行\r\n原有第二行").Count != 2) throw new Exception("旧笔记读取失败");
                results.Add("PASS：旧版纯文本便笺继续可读。");
                Screen editorScreen = Screen.AllScreens.Where(s => !s.Primary).OrderByDescending(s => (double)s.Bounds.Width / s.Bounds.Height).FirstOrDefault() ?? Screen.PrimaryScreen;
                NoteData editable = ShowcaseDesign.Examples().Notes[0]; editable.X = editorScreen.WorkingArea.Left + 16; editable.Y = editorScreen.WorkingArea.Top + 12;
                using (EntryEditor editor = new EntryEditor(editable))
                {
                    editor.Opacity = 0; editor.Show(); Application.DoEvents();
                    if (editor.Height > editorScreen.WorkingArea.Height) throw new Exception("编辑窗口超出副屏高度");
                    foreach (Button button in editor.Controls.OfType<Button>())
                        if (!editor.ClientRectangle.Contains(button.Bounds)) throw new Exception("编辑操作按钮被裁切");
                    editor.Controls.OfType<TextBox>().Single().Text = "编辑窗口验证";
                    DataGridView grid = editor.Controls.OfType<DataGridView>().Single();
                    grid.CurrentCell = grid.Rows[0].Cells[1];
                    grid.Rows[0].Cells[0].Value = true; grid.Rows[0].Cells[1].Value = "修改事项"; grid.Rows[0].Cells[2].Value = "补充内容";
                    editor.Controls.OfType<Button>().Single(b => b.Text == "保存").PerformClick();
                    if (editor.NoteTitle != "编辑窗口验证" || editor.Entries[0].Title != "修改事项" || !editor.Entries[0].Done || editor.Entries[0].Detail != "补充内容")
                        throw new Exception("编辑窗口保存失败：" + editor.NoteTitle + " / " + TaskEntry.Serialize(editor.Entries));
                }
                results.Add("PASS：编辑窗口适配副屏高度，全部按钮可见，表格编辑与保存正常。");
                ContextMenuStrip released;
                using (NoteForm lifetime = new NoteForm(null, new NoteData())) released = lifetime.BuildMenu();
                if (!released.IsDisposed) throw new Exception("便笺销毁后菜单未释放");
                results.Add("PASS：复用菜单刷新字号与置顶状态，便笺销毁时正确释放菜单资源。");
                Color callback = Color.Empty;
                using (RgbColorDialog picker = new RgbColorDialog(Color.FromArgb(135, 132, 119), samples.Notes[0]))
                {
                    picker.ColorChanged += delegate(Color color) { callback = color; };
                    picker.Opacity = 0; picker.Location = new Point(-32000, -32000); picker.Show(); Application.DoEvents();
                    if (picker.Controls.OfType<NumericUpDown>().Any() || picker.Controls.OfType<TrackBar>().Any()) throw new Exception("旧RGB通道控件未移除");
                    PaletteField field = picker.Controls.OfType<PaletteField>().Single();
                    HuePalette rainbow = picker.Controls.OfType<HuePalette>().Single();
                    field.SelectAt(new Point(field.Width - 1, 0));
                    rainbow.SelectAt(new Point(0, (rainbow.Height - 1) / 3));
                    TextBox hex = picker.Controls.OfType<TextBox>().Single();
                    if (RgbColorDialog.ToHex(picker.SelectedColor) != "#00FF00" || hex.Text != "#00FF00" || callback.ToArgb() != picker.SelectedColor.ToArgb())
                        throw new Exception("色盘与彩虹色带没有同步选色、色值和实时预览");
                    field.SelectAt(new Point(-20, -20));
                    if (picker.SelectedColor.ToArgb() != Color.White.ToArgb()) throw new Exception("色盘左上角应为白色");
                    rainbow.SelectAt(new Point(0, 2 * (rainbow.Height - 1) / 3));
                    if (picker.SelectedColor.ToArgb() != Color.White.ToArgb()) throw new Exception("灰阶颜色切换色系时发生意外变化");
                    field.SelectAt(new Point(field.Width - 1, 0));
                    if (RgbColorDialog.ToHex(picker.SelectedColor) != "#0000FF") throw new Exception("灰阶选色后无法继续选蓝色");
                    field.SelectAt(new Point(field.Width + 50, field.Height + 50));
                    if (picker.SelectedColor.ToArgb() != Color.Black.ToArgb()) throw new Exception("越界拖动没有限制在色盘范围内");
                    picker.Controls.OfType<Button>().Single(b => b.Tag as string == "#B8D4C5").PerformClick();
                    if (RgbColorDialog.ToHex(picker.SelectedColor) != "#B8D4C5") throw new Exception("常用色块无法一键选色");
                    hex.Text = "F2E8D5";
                    if (picker.SelectedColor.R != 242 || picker.SelectedColor.G != 232 || picker.SelectedColor.B != 213 || PaletteMath.FromHsv(field.Hue, field.Saturation, field.Brightness).ToArgb() != picker.SelectedColor.ToArgb())
                        throw new Exception("输入色值后色盘选择位置未同步");
                    Color lastValid = picker.SelectedColor; hex.Text = "#12GG00";
                    Button apply = picker.Controls.OfType<Button>().Single(b => b.Text == "应用颜色");
                    if (apply.Enabled || picker.SelectedColor.ToArgb() != lastValid.ToArgb()) throw new Exception("无效HEX没有阻止应用");
                    hex.Text = "#FFFFFF";
                    if (!apply.Enabled || picker.SelectedColor.ToArgb() != Color.White.ToArgb()) throw new Exception("白色RGB未正确接受");
                    if (picker.Height > editorScreen.WorkingArea.Height || picker.Controls.OfType<Button>().Any(b => !picker.ClientRectangle.Contains(b.Bounds)))
                        throw new Exception("调色器按钮超出副屏可见范围");
                    picker.Controls.OfType<Button>().Single(b => b.Text == "恢复原色").PerformClick();
                    if (RgbColorDialog.ToHex(picker.SelectedColor) != "#878477") throw new Exception("恢复原色失败");
                    picker.Controls.OfType<Button>().Single(b => b.Text == "应用颜色").PerformClick();
                }
                results.Add("PASS：大色盘、彩虹色带、常用色块与色值同步选色，灰阶/边界拖动、实时预览、无效输入、原色恢复与应用均正常，适配480高副屏。");
                if (ShowcaseDesign.Paper("#FFFFFF").ToArgb() != Color.White.ToArgb() || ShowcaseDesign.Paper("#F2E8D5").ToArgb() != Color.FromArgb(242,232,213).ToArgb())
                    throw new Exception("浅色自定义RGB被替换为预设色");
                if (ShowcaseDesign.Foreground(Color.White).R > 100 || ShowcaseDesign.Foreground(Color.Black).R < 200 || ShowcaseDesign.Foreground(Color.Yellow).R > 100)
                    throw new Exception("深浅背景的文字没有自动适配");
                string originalColor = note.Color, otherColor = samples.Notes[1].Color;
                using (NoteForm custom = new NoteForm(null, note))
                {
                    custom.PreviewColor(Color.White);
                    Store store = new Store(folder); store.Save(samples);
                    if (note.Color != originalColor || new Store(folder).Load().Notes[0].Color != originalColor)
                        throw new Exception("尚未确认的预览颜色写入了笔记");
                    custom.PreviewColor(null);
                    if (note.Color != originalColor) throw new Exception("取消预览没有保留原颜色");
                    custom.ApplyColor(Color.FromArgb(242,232,213)); store.Save(samples);
                    if (new Store(folder).Load().Notes[0].Color != "#F2E8D5" || samples.Notes[1].Color != otherColor)
                        throw new Exception("单张自定义颜色没有独立保存");
                }
                results.Add("PASS：完整RGB色值原样保存，浅色文字自动适配；预览/取消不写入，应用仅影响当前便笺且重启后保持。");
            }
            catch (Exception ex) { failures++; results.Add("FAIL：" + ex.ToString()); }
            finally
            {
                string resolved = Path.GetFullPath(folder);
                string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (resolved.StartsWith(temp, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(resolved).StartsWith("LittleNotesUiTest-", StringComparison.Ordinal))
                    if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
            }
            results.Add(failures == 0 ? "结果：全部通过。" : "结果：失败。");
            File.WriteAllLines(reportPath, results, new System.Text.UTF8Encoding(false)); return failures;
        }
    }
    sealed class NotesContext : ApplicationContext
    {
        public AppData Data;
        public readonly Store Store;
        public readonly Dictionary<string, NoteForm> Forms = new Dictionary<string, NoteForm>();
        readonly Control dispatcher = new Control();
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer();
        readonly NotifyIcon tray;
        ManagerForm manager;
        bool exiting;
        bool dirty;
        bool saveFailed;
        public bool Exiting { get { return exiting; } }
        public NotesContext(Store store, bool showcase = false)
        {
            Store = store;
            bool firstRun = !File.Exists(store.FilePath) && !File.Exists(store.FilePath + ".bak");
            Data = store.Load();
            if (firstRun) { Data = ShowcaseDesign.Examples(); showcase = true; }
            else if (showcase) PrepareShowcase();
            IntPtr handle = dispatcher.Handle;
            saveTimer.Interval = 450;
            saveTimer.Tick += delegate { SaveNow(); };
            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "小便笺 · 把每一天过得有条理";
            tray.ContextMenuStrip = BuildTrayMenu();
            tray.DoubleClick += delegate { ShowManager(); };
            tray.Visible = true;
            bool newLayout = Data.Notes.All(n => n.ScreenName == null || n.ScreenName.Length == 0);
            if (newLayout || showcase) ApplyLayout(false);
            foreach (NoteData note in Data.Notes.Where(n => !n.Archived).ToList())
                if (note.Visible) ShowNote(note);
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            if (newLayout || showcase) SaveNow();
            if (!String.IsNullOrEmpty(store.LoadMessage))
                tray.ShowBalloonTip(7000, "本地笔记", store.LoadMessage, ToolTipIcon.Warning);
        }
        public static Font UiFont(float pixels, FontStyle style)
        { return new Font("Microsoft YaHei UI", pixels, style, GraphicsUnit.Pixel); }
        public static Icon MakeIcon()
        {
            using (Bitmap b = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Brush shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(shadow, 6, 6, 23, 23);
                using (Brush paper = new SolidBrush(Color.FromArgb(255, 224, 120))) g.FillRectangle(paper, 3, 3, 24, 24);
                using (Pen ink = new Pen(Color.FromArgb(88, 74, 45), 2))
                { g.DrawLine(ink, 8, 10, 22, 10); g.DrawLine(ink, 8, 15, 22, 15); g.DrawLine(ink, 8, 20, 17, 20); }
                IntPtr h = b.GetHicon();
                Icon icon = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return icon;
            }
        }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        ContextMenuStrip BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = UiFont(16, FontStyle.Regular);
            menu.Items.Add("新增便笺", null, delegate { AddNote(); });
            menu.Items.Add("管理便笺", null, delegate { ShowManager(); });
            menu.Items.Add("显示全部", null, delegate { ShowAll(); });
            menu.Items.Add("铺满副屏", null, delegate { ApplyLayout(true); });
            menu.Items.Add("广告展示 · 三张卡片", null, delegate { Post(SetupShowcase); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("备份笔记…", null, delegate { Export(); });
            menu.Items.Add("退出", null, delegate { Post(ExitApp); });
            return menu;
        }
        public Screen PreferredScreen()
        {
            return Screen.AllScreens.Where(s => !s.Primary).OrderByDescending(s => (double)s.Bounds.Width / s.Bounds.Height)
                .ThenByDescending(s => s.Bounds.Width).FirstOrDefault() ?? Screen.PrimaryScreen;
        }
        public void ApplyLayout(bool reveal)
        {
            Screen screen = PreferredScreen();
            List<NoteData> active = Data.Notes.Where(n => !n.Archived && n.Visible).ToList();
            if (active.Count == 0) active = Data.Notes.Where(n => !n.Archived).ToList();
            List<Rectangle> positions = ShowcaseDesign.Fill(active.Count, screen.WorkingArea);
            for (int i = 0; i < active.Count; i++)
            {
                NoteData n = active[i];
                Rectangle r = positions[i];
                n.X = r.X; n.Y = r.Y; n.Width = r.Width; n.Height = r.Height; n.ScreenName = screen.DeviceName;
                if (reveal) n.Visible = true;
                NoteForm form;
                if (Forms.TryGetValue(n.Id, out form)) form.Place(r, false);
                if (reveal) ShowNote(n);
            }
            Changed();
        }
        void PrepareShowcase()
        {
            if (File.Exists(Store.FilePath))
                File.Copy(Store.FilePath, Store.FilePath + ".before-showcase-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json", false);
            if (!Data.Notes.Any(n => n.Showcase && !n.Archived)) Data.Notes.AddRange(ShowcaseDesign.Examples().Notes);
            foreach (NoteData n in Data.Notes) n.Visible = n.Showcase && !n.Archived;
        }
        public void SetupShowcase()
        {
            PrepareShowcase();
            foreach (NoteForm form in Forms.Values) if (!form.Note.Visible) form.Hide();
            ApplyLayout(true); SaveNow(); RefreshManager();
        }
        public void ShowNote(NoteData note)
        {
            if (note.Archived) return;
            NoteForm form;
            if (!Forms.TryGetValue(note.Id, out form))
            {
                form = new NoteForm(this, note);
                Forms.Add(note.Id, form);
            }
            note.Visible = true;
            form.EnsureScreen();
            if (!form.Visible) form.Show();
            form.WindowState = FormWindowState.Normal;
            form.BringToFront();
            Changed();
        }
        public void ShowAll()
        {
            foreach (NoteData note in Data.Notes.Where(n => !n.Archived).ToList()) ShowNote(note);
            if (!Data.Notes.Any(n => !n.Archived)) ShowManager();
        }
        public void PostShowAll()
        {
            Post(delegate
            {
                List<NoteData> current = Data.Notes.Where(n => n.Visible && !n.Archived).ToList();
                foreach (NoteData note in current) ShowNote(note);
                if (current.Count == 0) ShowManager();
            });
        }
        public void Post(Action action)
        {
            if (exiting || dispatcher.IsDisposed) return;
            try { dispatcher.BeginInvoke(action); } catch (InvalidOperationException) { }
        }
        public void HideNote(NoteData note)
        {
            note.Visible = false;
            NoteForm form;
            if (Forms.TryGetValue(note.Id, out form)) form.Hide();
            Changed();
            RefreshManager();
        }
        public void ArchiveNote(NoteData note)
        {
            HideNote(note);
            note.Archived = true;
            Changed();
            RefreshManager();
        }
        public void RestoreNote(NoteData note)
        {
            note.Archived = false;
            ShowNote(note);
            RefreshManager();
        }
        public void AddNote()
        {
            NoteData note = new NoteData();
            note.Title = "随手记";
            note.Text = "";
            note.Color = ShowcaseDesign.Palette[Data.Notes.Count % ShowcaseDesign.Palette.Length];
            note.FontSize = 24;
            Screen screen = PreferredScreen();
            int offset = (Data.Notes.Count(n => !n.Archived) % 6) * 28;
            Rectangle r = LayoutEngine.KeepVisible(new Rectangle(screen.WorkingArea.Left + 35 + offset,
                screen.WorkingArea.Top + 35 + offset, 620, 440), screen.WorkingArea);
            note.X = r.X; note.Y = r.Y; note.Width = r.Width; note.Height = r.Height; note.ScreenName = screen.DeviceName;
            Data.Notes.Add(note);
            ShowNote(note);
            Forms[note.Id].FocusBody();
            RefreshManager();
        }
        public void Changed()
        {
            if (exiting) return;
            dirty = true;
            saveTimer.Stop(); saveTimer.Start();
            foreach (NoteForm f in Forms.Values) f.SetStatus("保存中", false);
        }
        public bool SaveNow()
        {
            saveTimer.Stop();
            try
            {
                Store.Save(Data); dirty = false; saveFailed = false;
                foreach (NoteForm f in Forms.Values) f.SetStatus("已保存", false);
                return true;
            }
            catch (Exception ex)
            {
                foreach (NoteForm f in Forms.Values) f.SetStatus("保存失败 · 点击重试", true);
                if (!saveFailed)
                    tray.ShowBalloonTip(8000, "笔记尚未保存", ex.Message + "\n请保留窗口，点击底部重试，或先备份笔记。", ToolTipIcon.Warning);
                saveFailed = true;
                return false;
            }
        }
        void DisplayChanged(object sender, EventArgs e)
        {
            if (exiting || dispatcher.IsDisposed) return;
            try { dispatcher.BeginInvoke((Action)delegate { foreach (NoteForm form in Forms.Values) form.EnsureScreen(); }); }
            catch (InvalidOperationException) { }
        }
        public void ShowManager()
        {
            if (manager == null || manager.IsDisposed) manager = new ManagerForm(this);
            manager.RefreshList(); manager.Show(); manager.WindowState = FormWindowState.Normal; manager.Activate();
        }
        void RefreshManager() { if (manager != null && !manager.IsDisposed) manager.RefreshList(); }
        public void Export()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "备份便笺";
                dialog.Filter = "便笺备份 (*.json)|*.json";
                dialog.FileName = "便笺备份-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json";
                dialog.AddExtension = true;
                if (dialog.ShowDialog() != DialogResult.OK) return;
                try
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    File.WriteAllText(dialog.FileName, serializer.Serialize(Data), new System.Text.UTF8Encoding(false));
                    MessageBox.Show("备份已保存。", "小便笺", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("备份失败：" + ex.Message, "小便笺", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
        public void ExitApp()
        {
            if (dirty && !SaveNow())
            {
                MessageBox.Show("笔记尚未保存，请点击便笺底部重试，或从托盘先备份笔记。", "暂未退出", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            exiting = true;
            tray.Visible = false;
            foreach (NoteForm f in Forms.Values.ToList()) f.Close();
            if (manager != null) manager.Close();
            ExitThread();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                saveTimer.Dispose(); tray.Dispose(); dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    sealed class ManagerForm : Form
    {
        readonly NotesContext owner;
        readonly ListView list = new ListView();
        readonly CheckBox trash = new CheckBox();
        readonly Label summary = new Label();
        public ManagerForm(NotesContext context)
        {
            owner = context; Text = "小便笺 · 管理"; Size = new Size(670, 500); MinimumSize = new Size(570, 420);
            StartPosition = FormStartPosition.CenterScreen; BackColor = Color.FromArgb(247, 248, 245);
            Font = NotesContext.UiFont(18, FontStyle.Regular);
            Label title = new Label(); title.Text = "把每一天，过得有条理。"; title.Font = NotesContext.UiFont(26, FontStyle.Bold);
            title.AutoSize = true; title.Location = new Point(24, 22); Controls.Add(title);
            summary.Text = "大字、可编辑、自动保存在本机"; summary.AutoSize = true; summary.Location = new Point(24, 64); Controls.Add(summary);
            trash.Text = "查看回收站"; trash.AutoSize = true; trash.Location = new Point(24, 100); trash.CheckedChanged += delegate { RefreshList(); }; Controls.Add(trash);
            list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false;
            list.Columns.Add("便笺", 180); list.Columns.Add("字号", 70); list.Columns.Add("状态", 85); list.Columns.Add("内容", 230);
            list.Location = new Point(24, 142); list.Size = new Size(600, 226); list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.DoubleClick += delegate { Selected(delegate(NoteData n) { if (n.Archived) owner.RestoreNote(n); else owner.ShowNote(n); }); };
            Controls.Add(list);
            FlowLayoutPanel actions = new FlowLayoutPanel(); actions.Location = new Point(24, 384); actions.Size = new Size(610, 48);
            actions.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            AddAction(actions, "新增", delegate { owner.AddNote(); });
            AddAction(actions, "显示 / 恢复", delegate { Selected(delegate(NoteData n) { if (n.Archived) owner.RestoreNote(n); else owner.ShowNote(n); }); });
            AddAction(actions, "收起", delegate { Selected(delegate(NoteData n) { if (!n.Archived) owner.HideNote(n); }); });
            AddAction(actions, "整理副屏", delegate { owner.ApplyLayout(true); });
            AddAction(actions, "备份", delegate { owner.Export(); });
            Controls.Add(actions);
            Label tip = new Label(); tip.Text = "圆圈勾选 · 双击编辑 · ··· 调整配色和字号";
            tip.Font = NotesContext.UiFont(14, FontStyle.Regular); tip.AutoSize = true; tip.Location = new Point(24, 440);
            tip.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; Controls.Add(tip);
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown) { owner.SaveNow(); return; }
                if (!owner.Exiting) { e.Cancel = true; Hide(); }
            };
        }
        void AddAction(FlowLayoutPanel panel, string text, EventHandler action)
        {
            Button b = new Button(); b.Text = text; b.AutoSize = true; b.Height = 38; b.Padding = new Padding(5); b.Click += action; panel.Controls.Add(b);
        }
        void Selected(Action<NoteData> action)
        {
            if (list.SelectedItems.Count > 0) { action((NoteData)list.SelectedItems[0].Tag); RefreshList(); }
        }
        public void RefreshList()
        {
            list.BeginUpdate(); list.Items.Clear();
            foreach (NoteData n in owner.Data.Notes.Where(n => n.Archived == trash.Checked))
            {
                ListViewItem item = new ListViewItem(String.IsNullOrEmpty(n.Title) ? "未命名" : n.Title);
                item.SubItems.Add(n.FontSize.ToString("0") + " px");
                item.SubItems.Add(n.Archived ? "回收站" : n.Visible ? "显示中" : "已收起");
                item.SubItems.Add((n.Text ?? "").Replace("\r", "").Replace("\n", " · "));
                item.Tag = n; list.Items.Add(item);
            }
            list.EndUpdate();
        }
    }
}

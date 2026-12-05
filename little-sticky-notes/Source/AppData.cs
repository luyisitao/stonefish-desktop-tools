using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LocalNotes
{
    public class NoteData
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string Color { get; set; }
        public string ScreenName { get; set; }
        public float FontSize { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool Pinned { get; set; }
        public bool Visible { get; set; }
        public bool Archived { get; set; }
        public bool Showcase { get; set; }

        public NoteData()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "便笺";
            Text = String.Empty;
            Color = "#FFF4CD";
            ScreenName = String.Empty;
            FontSize = 26f;
            Width = 350;
            Height = 270;
            Visible = true;
        }
    }

    public class AppData
    {
        public int SchemaVersion { get; set; }
        public List<NoteData> Notes { get; set; }

        public AppData()
        {
            SchemaVersion = 1;
            Notes = new List<NoteData>();
        }
    }

    public class Store
    {
        private readonly string folder;
        private readonly string filePath;
        private readonly string backupPath;
        private readonly object sync = new object();
        private bool saveBlocked;
        private bool invalidPrimary;
        private string loadMessage = String.Empty;

        public string FilePath { get { return filePath; } }
        public string LoadMessage { get { return loadMessage; } }

        public Store(string folder)
        {
            if (String.IsNullOrWhiteSpace(folder))
                throw new ArgumentException("需要指定便笺数据目录。", "folder");
            this.folder = Path.GetFullPath(folder);
            filePath = Path.Combine(this.folder, "notes.json");
            backupPath = filePath + ".bak";
        }

        public AppData Load()
        {
            lock (sync)
            {
                saveBlocked = false;
                invalidPrimary = false;
                loadMessage = String.Empty;
                bool hasPrimary = File.Exists(filePath);
                bool hasBackup = File.Exists(backupPath);
                if (!hasPrimary && !hasBackup)
                    return LayoutEngine.CreateDefaults();

                AppData data;
                string primaryError = String.Empty;
                string backupError = String.Empty;
                if (hasPrimary && TryRead(filePath, out data, out primaryError))
                    return data;

                bool primaryPreserved = !hasPrimary || PreserveDamaged(filePath);
                invalidPrimary = hasPrimary;
                if (hasBackup && TryRead(backupPath, out data, out backupError))
                {
                    saveBlocked = !primaryPreserved;
                    loadMessage = saveBlocked
                        ? "已从备份读取便笺，但损坏的主文件无法另存。已暂停保存，原文件仍保留。"
                        : "已从上次备份恢复便笺；损坏的原文件已保留。";
                    return data;
                }

                if (hasBackup)
                    PreserveDamaged(backupPath);
                saveBlocked = true;
                loadMessage = "便笺数据无法读取，也没有可用备份。原文件已保留；当前显示初始便笺，保存已暂停以避免覆盖。";
                if (!String.IsNullOrEmpty(primaryError))
                    loadMessage += " 主文件：" + primaryError;
                if (!String.IsNullOrEmpty(backupError))
                    loadMessage += " 备份：" + backupError;
                return LayoutEngine.CreateDefaults();
            }
        }

        public void Save(AppData data)
        {
            if (data == null)
                throw new ArgumentNullException("data");
            lock (sync)
            {
                if (saveBlocked)
                    throw new InvalidOperationException("数据文件损坏且尚未安全恢复，已暂停保存，避免覆盖原有便笺。");
                CheckExistingBeforeSave();
                Normalize(data);
                JavaScriptSerializer serializer = CreateSerializer();
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(serializer.Serialize(data));
                Directory.CreateDirectory(folder);
                string temporaryPath = Path.Combine(folder, "notes-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (FileStream stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }
                    if (File.Exists(filePath))
                    {
                        // A damaged primary must never replace the known-good recovery backup.
                        File.Replace(temporaryPath, filePath, invalidPrimary ? null : backupPath, true);
                    }
                    else
                    {
                        File.Move(temporaryPath, filePath);
                    }
                    invalidPrimary = false;
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                    {
                        try { File.Delete(temporaryPath); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
        }

        private void CheckExistingBeforeSave()
        {
            AppData previous;
            string error;
            if (File.Exists(filePath))
            {
                if (invalidPrimary || TryRead(filePath, out previous, out error)) return;
                bool preserved = PreserveDamaged(filePath);
                invalidPrimary = true;
                if (preserved && File.Exists(backupPath) && TryRead(backupPath, out previous, out error))
                {
                    loadMessage = "保存前发现主文件损坏，已保留原文件，并保留有效备份。";
                    return;
                }
                saveBlocked = true;
                loadMessage = "保存前发现主文件损坏且没有可用备份，已暂停保存，原文件仍保留。";
                throw new InvalidOperationException(loadMessage);
            }
            if (File.Exists(backupPath) && !TryRead(backupPath, out previous, out error))
            {
                PreserveDamaged(backupPath);
                saveBlocked = true;
                loadMessage = "主文件不存在，备份也无法读取，已暂停保存，原备份仍保留。";
                throw new InvalidOperationException(loadMessage);
            }
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            serializer.RecursionLimit = 64;
            return serializer;
        }

        private static bool TryRead(string path, out AppData data, out string error)
        {
            data = null;
            error = String.Empty;
            try
            {
                string json = File.ReadAllText(path, new UTF8Encoding(false, true));
                JavaScriptSerializer serializer = CreateSerializer();
                IDictionary<string, object> document = serializer.DeserializeObject(json) as IDictionary<string, object>;
                if (document == null || !document.ContainsKey("Notes") || document["Notes"] == null)
                    throw new InvalidDataException("缺少便笺列表。");
                data = serializer.Deserialize<AppData>(json);
                if (data == null || data.Notes == null)
                    throw new InvalidDataException("便笺列表无效。");
                if (data.SchemaVersion > 1)
                    throw new InvalidDataException("数据版本高于当前软件支持的版本。");
                Normalize(data);
                return true;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException) &&
                    !(ex is ArgumentException) && !(ex is InvalidOperationException) &&
                    !(ex is InvalidDataException) && !(ex is DecoderFallbackException))
                    throw;
                error = ex.Message;
                data = null;
                return false;
            }
        }

        private static bool PreserveDamaged(string path)
        {
            try
            {
                string copyPath = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
                File.Copy(path, copyPath, false);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static void Normalize(AppData data)
        {
            data.SchemaVersion = 1;
            if (data.Notes == null)
                data.Notes = new List<NoteData>();
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = data.Notes.Count - 1; i >= 0; i--)
            {
                NoteData note = data.Notes[i];
                if (note == null)
                {
                    data.Notes.RemoveAt(i);
                    continue;
                }
                if (String.IsNullOrWhiteSpace(note.Id) || !ids.Add(note.Id))
                {
                    note.Id = Guid.NewGuid().ToString("N");
                    ids.Add(note.Id);
                }
                if (note.Title == null) note.Title = "便笺";
                if (note.Text == null) note.Text = String.Empty;
                if (note.ScreenName == null) note.ScreenName = String.Empty;
                if (!ValidColor(note.Color)) note.Color = "#FFF4CD";
                if (Single.IsNaN(note.FontSize) || Single.IsInfinity(note.FontSize))
                    note.FontSize = 26f;
                else
                    note.FontSize = Math.Max(16f, Math.Min(48f, note.FontSize));
                if (note.Width <= 0) note.Width = 350;
                if (note.Height <= 0) note.Height = 270;
                note.Width = Math.Max(160, Math.Min(4000, note.Width));
                note.Height = Math.Max(120, Math.Min(3000, note.Height));
                note.X = Math.Max(-100000, Math.Min(100000, note.X));
                note.Y = Math.Max(-100000, Math.Min(100000, note.Y));
            }
        }

        private static bool ValidColor(string color)
        {
            if (String.IsNullOrEmpty(color) || color.Length != 7 || color[0] != '#')
                return false;
            for (int i = 1; i < color.Length; i++)
                if (!Uri.IsHexDigit(color[i])) return false;
            return true;
        }
    }

    public static class LayoutEngine
    {
        public static List<Rectangle> Arrange(int count, Rectangle area)
        {
            List<Rectangle> result = new List<Rectangle>();
            if (count <= 0) return result;
            if (area.Width <= 0 || area.Height <= 0)
                throw new ArgumentException("显示器工作区域为空。", "area");
            if ((long)count > (long)area.Width * area.Height)
                throw new ArgumentException("工作区域无法容纳这些便笺。", "count");

            int margin = Math.Min(20, Math.Min(area.Width, area.Height) / 12);
            int gap = Math.Min(16, Math.Min(area.Width, area.Height) / 20);
            int columns = 0;
            int rows = 0;
            int cellWidth = 0;
            int cellHeight = 0;
            int minimumWidth = Math.Min(250, area.Width);
            int minimumHeight = Math.Min(220, area.Height);
            double bestScore = -1;
            int bestEmpty = Int32.MaxValue;
            for (int attempt = 0; attempt < 2 && columns == 0; attempt++)
            {
                for (int candidate = 1; candidate <= Math.Min(count, area.Width); candidate++)
                {
                    int candidateRows = (int)(((long)count + candidate - 1) / candidate);
                    long availableWidth = (long)area.Width - 2 * margin - (long)(candidate - 1) * gap;
                    long availableHeight = (long)area.Height - 2 * margin - (long)(candidateRows - 1) * gap;
                    if (availableWidth < candidate || availableHeight < candidateRows) continue;
                    int cw = (int)(availableWidth / candidate);
                    int ch = (int)(availableHeight / candidateRows);
                    if (cw < minimumWidth || ch < minimumHeight) continue;
                    double score = Math.Min(Math.Min(350, cw) / 350.0, Math.Min(270, ch) / 270.0);
                    int empty = (int)((long)candidate * candidateRows - count);
                    bool better = score > bestScore + 0.0000001;
                    if (Math.Abs(score - bestScore) <= 0.0000001)
                        better = columns == 0 || candidateRows < rows || (candidateRows == rows && empty < bestEmpty);
                    if (!better) continue;
                    bestScore = score;
                    bestEmpty = empty;
                    columns = candidate;
                    rows = candidateRows;
                    cellWidth = cw;
                    cellHeight = ch;
                }
                if (columns == 0) { margin = 0; gap = 0; }
            }
            if (columns == 0)
                return Cascade(count, area);

            int width = Math.Min(350, cellWidth);
            int height = Math.Min(270, cellHeight);
            int verticalJitter = Math.Min(58, cellHeight - height);
            int horizontalJitter = Math.Min(10, cellWidth - width);
            int[] verticalPattern = new int[] { 0, 3, 1, 4, 2, 5 };
            int[] horizontalPattern = new int[] { 0, 2, 4, 1, 3 };
            for (int i = 0; i < count; i++)
            {
                int column = i % columns;
                int row = i / columns;
                int x = area.X + margin + column * (cellWidth + gap) + (cellWidth - width - horizontalJitter) / 2 + horizontalJitter * horizontalPattern[i % 5] / 4;
                int y = area.Y + margin + row * (cellHeight + gap) + verticalJitter * verticalPattern[i % 6] / 5;
                result.Add(new Rectangle(x, y, width, height));
            }
            return result;
        }

        private static List<Rectangle> Cascade(int count, Rectangle area)
        {
            // Keep real window sizes. When a grid cannot fit, expose each title
            // above the next card in its column instead of shrinking the text pane.
            List<Rectangle> result = new List<Rectangle>();
            int width = Math.Min(350, area.Width);
            int height = Math.Min(270, area.Height);
            int margin = Math.Min(20, Math.Min(area.Width - width, area.Height - height) / 2);
            int gap = Math.Min(16, Math.Max(0, area.Width - 2 * margin - width));
            int columns = Math.Max(1, Math.Min(count, (area.Width - 2 * margin + gap) / (width + gap)));
            int rows = (int)(((long)count + columns - 1) / columns);
            int fullWidth = columns * width + (columns - 1) * gap;
            int left = area.Left + (area.Width - fullWidth) / 2;
            int verticalSpace = Math.Max(0, area.Height - 2 * margin - height);
            for (int i = 0; i < count; i++)
            {
                int column = i % columns;
                int row = i / columns;
                int offset = rows > 1 ? (int)((long)verticalSpace * row / (rows - 1)) : 0;
                result.Add(new Rectangle(left + column * (width + gap), area.Top + margin + offset, width, height));
            }
            return result;
        }

        public static Rectangle KeepVisible(Rectangle window, Rectangle area)
        {
            if (area.Width <= 0 || area.Height <= 0)
                throw new ArgumentException("显示器工作区域为空。", "area");
            int width = Math.Max(1, Math.Min(window.Width, area.Width));
            int height = Math.Max(1, Math.Min(window.Height, area.Height));
            int x = Math.Max(area.Left, Math.Min(window.X, area.Right - width));
            int y = Math.Max(area.Top, Math.Min(window.Y, area.Bottom - height));
            return new Rectangle(x, y, width, height);
        }

        public static AppData CreateDefaults()
        {
            AppData data = new AppData();
            data.Notes.Add(Create("浇花", "看看盆土\r\n干了再浇一点", "#E7F5DF"));
            data.Notes.Add(Create("花瓶换水", "换一瓶清水\r\n顺手冲一下瓶子", "#E7F5DF"));
            data.Notes.Add(Create("铲猫砂", "铲一下猫屎\r\n散落的猫砂也扫一下", "#E5F0FC"));
            data.Notes.Add(Create("猫碗", "换上干净的水\r\n饭碗顺手洗一下", "#E5F0FC"));
            data.Notes.Add(Create("扔垃圾", "出门时顺手带走\r\n厨房垃圾别放太久", "#FFF4CD"));
            return data;
        }

        private static NoteData Create(string title, string text, string color)
        {
            return new NoteData { Title = title, Text = text, Color = color };
        }
    }

    public static class SelfTests
    {
        public static int Run(string reportPath)
        {
            string testRoot = Path.Combine(Path.GetTempPath(), "LocalNotesSelfTests-" + Guid.NewGuid().ToString("N"));
            List<string> report = new List<string>();
            int failed = 0;
            report.Add("本地便笺自检");
            report.Add("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(testRoot);
            try
            {
                RunTest("中文、26 px 字号与稳定 ID 保存后重启", delegate
                {
                    string dir = Path.Combine(testRoot, "roundtrip");
                    Store store = new Store(dir);
                    AppData data = new AppData();
                    NoteData note = new NoteData { Title = "浇花", Text = "摸一下盆土，干了再浇。\r\n倒掉积水。", FontSize = 26f, Color = "#E7F5DF", X = -1820, Y = 64 };
                    string id = note.Id;
                    data.Notes.Add(note);
                    store.Save(data);
                    AppData loaded = new Store(dir).Load();
                    Check(loaded.Notes.Count == 1, "便笺数量变化");
                    Check(loaded.Notes[0].Id == id, "便笺 ID 变化");
                    Check(loaded.Notes[0].Title == note.Title && loaded.Notes[0].Text == note.Text, "中文内容变化");
                    Check(loaded.Notes[0].FontSize == 26f && loaded.Notes[0].X == -1820, "字号或负坐标变化");
                    Check(loaded.Notes[0].Visible && loaded.Notes[0].Width == 350 && loaded.Notes[0].Height == 270, "默认属性变化");
                }, report, ref failed);

                RunTest("损坏主文件从备份恢复，保留损坏文件和有效备份", delegate
                {
                    string dir = Path.Combine(testRoot, "recovery");
                    Store store = new Store(dir);
                    AppData data = new AppData();
                    data.Notes.Add(new NoteData { Text = "第一版：铲猫砂" });
                    store.Save(data);
                    data.Notes[0].Text = "第二版：换清水";
                    store.Save(data);
                    Check(File.Exists(store.FilePath + ".bak"), "缺少备份");
                    File.WriteAllText(store.FilePath, "{损坏文件", new UTF8Encoding(false));
                    Store recoveredStore = new Store(dir);
                    AppData recovered = recoveredStore.Load();
                    Check(recovered.Notes[0].Text == "第一版：铲猫砂", "未恢复上一版");
                    Check(!String.IsNullOrEmpty(recoveredStore.LoadMessage), "未提示恢复");
                    Check(Directory.GetFiles(dir, "*.corrupt-*").Length == 1, "未保留损坏文件");
                    recoveredStore.Save(recovered);
                    Check(new Store(dir).Load().Notes[0].Text == "第一版：铲猫砂", "恢复后无法保存");
                    string backupJson = File.ReadAllText(store.FilePath + ".bak", Encoding.UTF8);
                    Check(backupJson.IndexOf("第一版：铲猫砂", StringComparison.Ordinal) >= 0, "损坏主文件覆盖了有效备份");
                }, report, ref failed);

                RunTest("没有有效备份时阻止覆盖损坏文件", delegate
                {
                    string dir = Path.Combine(testRoot, "blocked");
                    Store store = new Store(dir);
                    store.Save(LayoutEngine.CreateDefaults());
                    string broken = "无法恢复的便笺原文件";
                    File.WriteAllText(store.FilePath, broken, new UTF8Encoding(false));
                    Store blocked = new Store(dir);
                    AppData loaded = blocked.Load();
                    bool stopped = false;
                    try { blocked.Save(loaded); }
                    catch (InvalidOperationException) { stopped = true; }
                    Check(stopped, "损坏文件未阻止保存");
                    Check(File.ReadAllText(store.FilePath, Encoding.UTF8) == broken, "损坏原文件被覆盖");
                    Check(Directory.GetFiles(dir, "*.corrupt-*").Length == 1, "未保留损坏副本");
                    Store notLoaded = new Store(dir);
                    stopped = false;
                    try { notLoaded.Save(LayoutEngine.CreateDefaults()); }
                    catch (InvalidOperationException) { stopped = true; }
                    Check(stopped && File.ReadAllText(store.FilePath, Encoding.UTF8) == broken, "未先读取时覆盖了损坏原文件");

                    string bothDir = Path.Combine(testRoot, "both-blocked");
                    Store both = new Store(bothDir);
                    both.Save(LayoutEngine.CreateDefaults());
                    both.Save(LayoutEngine.CreateDefaults());
                    File.WriteAllText(both.FilePath, "{bad-main", Encoding.UTF8);
                    File.WriteAllText(both.FilePath + ".bak", "{bad-backup", Encoding.UTF8);
                    Store bothLoaded = new Store(bothDir);
                    AppData bothData = bothLoaded.Load();
                    stopped = false;
                    try { bothLoaded.Save(bothData); }
                    catch (InvalidOperationException) { stopped = true; }
                    Check(stopped && Directory.GetFiles(bothDir, "*.corrupt-*").Length == 2, "双损坏文件处理失败");
                }, report, ref failed);

                RunTest("字号归一化：16–48 px，非数值回到 26 px", delegate
                {
                    string dir = Path.Combine(testRoot, "fonts");
                    Store store = new Store(dir);
                    AppData data = new AppData();
                    data.Notes.Add(new NoteData { FontSize = 1f });
                    data.Notes.Add(new NoteData { FontSize = 1000f });
                    data.Notes.Add(new NoteData { FontSize = Single.NaN });
                    data.Notes.Add(new NoteData { FontSize = Single.PositiveInfinity });
                    store.Save(data);
                    AppData loaded = new Store(dir).Load();
                    Check(loaded.Notes[0].FontSize == 16f && loaded.Notes[1].FontSize == 48f, "字号范围错误");
                    Check(loaded.Notes[2].FontSize == 26f && loaded.Notes[3].FontSize == 26f, "非数值字号错误");
                    File.WriteAllText(store.FilePath, "{\"SchemaVersion\":1,\"Notes\":[{\"Id\":\"font-low\",\"FontSize\":1,\"Text\":\"字\",\"Visible\":true}]}", new UTF8Encoding(false));
                    Check(new Store(dir).Load().Notes[0].FontSize == 16f, "读取时未归一化字号");
                }, report, ref failed);

                RunTest("三种屏幕和三种数量：窗口完整可见；能容纳时无重叠，小屏 12 张露出标题", delegate
                {
                    Rectangle[] areas = new Rectangle[] { new Rectangle(-1920, 0, 1920, 480), new Rectangle(0, 0, 1920, 1080), new Rectangle(100, -500, 800, 600) };
                    int[] counts = new int[] { 1, 5, 12 };
                    foreach (Rectangle area in areas)
                    {
                        foreach (int count in counts)
                        {
                            List<Rectangle> rectangles = LayoutEngine.Arrange(count, area);
                            Check(rectangles.Count == count, "布局数量错误");
                            bool cascade = area.Width == 800 && area.Height == 600 && count == 12;
                            for (int i = 0; i < rectangles.Count; i++)
                            {
                                Check(area.Contains(rectangles[i]) && rectangles[i].Width > 0 && rectangles[i].Height > 0, "窗口超出屏幕");
                                Check(rectangles[i].Width >= 250 && rectangles[i].Height >= 220, "窗口小于真实 UI 所需尺寸");
                                for (int j = 0; j < i; j++)
                                {
                                    if (!cascade)
                                        Check(!rectangles[i].IntersectsWith(rectangles[j]), "可容纳的窗口相互重叠");
                                    else
                                    {
                                        Rectangle earlierTitle = new Rectangle(rectangles[j].X, rectangles[j].Y, rectangles[j].Width, 32);
                                        Check(!rectangles[i].IntersectsWith(earlierTitle), "堆叠窗口遮住了前一张标题");
                                    }
                                }
                            }
                            if (area.Width == 1920 && area.Height == 480 && count == 5)
                                Check(rectangles[0].Width == 350 && rectangles[0].Height == 270 && rectangles[0].Y != rectangles[1].Y, "副屏初始布局没有错落或窗口过小");
                        }
                        Rectangle visible = LayoutEngine.KeepVisible(new Rectangle(area.Right + 100, area.Bottom + 100, area.Width + 500, area.Height + 500), area);
                        Check(area.Contains(visible), "超大离屏窗口未恢复");
                    }
                    Check(LayoutEngine.Arrange(0, new Rectangle()).Count == 0, "空布局错误");
                }, report, ref failed);

                RunTest("五张初始提醒、浅绿蓝黄、两行正文和 26 px", delegate
                {
                    AppData defaults = LayoutEngine.CreateDefaults();
                    Check(defaults.Notes.Count == 5, "默认便笺不是五张");
                    HashSet<string> ids = new HashSet<string>();
                    foreach (NoteData note in defaults.Notes)
                    {
                        Check(ids.Add(note.Id), "初始 ID 重复");
                        Check(note.FontSize == 26f && note.Visible && !note.Archived, "初始便笺状态错误");
                        Check(note.Text.Split(new string[] { "\r\n" }, StringSplitOptions.None).Length == 2, "正文不是两行");
                        Check(note.Color == "#E7F5DF" || note.Color == "#E5F0FC" || note.Color == "#FFF4CD", "颜色错误");
                    }
                }, report, ref failed);
            }
            finally
            {
                // Only remove this run's unique, explicitly created directory.
                try
                {
                    string resolved = Path.GetFullPath(testRoot);
                    string temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (!resolved.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(resolved).StartsWith("LocalNotesSelfTests-", StringComparison.Ordinal))
                        throw new InvalidOperationException("测试目录安全检查失败。");
                    if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
                    report.Add("PASS：测试临时目录已清理。");
                }
                catch (Exception ex)
                {
                    failed++;
                    report.Add("FAIL：测试临时目录清理：" + ex.Message);
                }
            }
            report.Add(failed == 0 ? "结果：全部通过。" : "结果：" + failed.ToString(CultureInfo.InvariantCulture) + " 项失败。");
            string absoluteReport = Path.GetFullPath(reportPath);
            string reportFolder = Path.GetDirectoryName(absoluteReport);
            if (!String.IsNullOrEmpty(reportFolder)) Directory.CreateDirectory(reportFolder);
            File.WriteAllLines(absoluteReport, report.ToArray(), new UTF8Encoding(false));
            return failed;
        }

        private static void RunTest(string name, Action test, List<string> report, ref int failed)
        {
            try
            {
                test();
                report.Add("PASS：" + name);
            }
            catch (Exception ex)
            {
                failed++;
                report.Add("FAIL：" + name + " — " + ex.Message);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}

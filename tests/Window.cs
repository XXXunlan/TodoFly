using TodoFly;
using System.IO;
using System.Text.Json;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;
using System.Text;
using System.Windows.Media.Imaging;

internal static partial class Tests
{
    static int ExportIcon()
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        var layers = sizes.Select(size => Flyout.AppMark.Png(size).ToArray()).ToArray();
        using var writer = new BinaryWriter(File.Create("src/app.ico"));
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]); writer.Write((ushort)0);
            writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write(layers[i].Length); writer.Write(offset); offset += layers[i].Length;
        }
        foreach (var bytes in layers) writer.Write(bytes);
        return 0;
    }
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out Win.Box box);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(nint hwnd, int msg, nint w, nint l);
    static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T hit) yield return hit;
            foreach (var g in Find<T>(c)) yield return g;
        }
    }
    static int UI()
    {
        string folder = Path.GetFullPath("artifacts");
        Directory.CreateDirectory(folder);
        Vault.Home = Path.Combine(folder, "mock-" + Guid.NewGuid());
        string secret = Guid.NewGuid().ToString();
        Vault.Save("account.dat", Encoding.UTF8.GetBytes(secret));
        var demo = new Snapshot
        {
            Owner = Vault.Key(secret),
            Cursor = "demo",
            Updated = DateTime.UtcNow,
            Projects = new() { { "a", "课程作业" }, { "b", "个人" }, { "c", "项目计划" } }
        };
        void Add(string title, string pr, int p, int d, string time = "")
        {
            var id = demo.Items.Count.ToString();
            demo.Items.Add(id, new Entry(id, title, pr, p, DateTime.Today.AddDays(d).ToString("yyyy-MM-dd") + (time == "" ? "" : "T" + time + ":00"), "核对图表数据，补充会议记录。"));
        }
        Add("提交课程项目的进度报告", "a", 4, -1, "17:00");
        Add("整理本周阅读笔记", "b", 3, 0, "19:30"); Add("给演示文稿补充两张图表", "c", 2, 0, "21:00"); Add("归还图书馆借书", "b", 1, 0);
        Add("参加课程小组讨论", "a", 3, 1, "10:30"); Add("预约羽毛球场", "b", 1, 1);
        Add("周末骑行", "b", 2, 4, "08:30"); Add("下周分享会彩排", "c", 1, 5);
        foreach (var title in new[] { "整理旅行照片", "买咖啡豆", "预约洗牙", "给阳台的花换盆", "读完新书" })
        {
            demo.Items.Add(title, new Entry(title, title, "b", 1));
        }
        Vault.Save("cache.dat", JsonSerializer.SerializeToUtf8Bytes(demo));
        new Prefs(Interval: 0, Theme: 1, Hotkey: "").Save();
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var f = new Flyout(); int code = 1;
        app.MainWindow = f;
        // Keep the fixture offline while exercising the actual window and Shell icon.
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var fake = new Fake();
        var api = new Sync(secret, new HttpClient(fake) { BaseAddress = Web.Client.BaseAddress });
        typeof(Flyout).GetField("api", flags)!.SetValue(f, api);
        new WindowInteropHelper(f).EnsureHandle();
        var h = new WindowInteropHelper(f).Handle;
        typeof(Flyout).GetField("lastTry", flags)!.SetValue(f, DateTime.UtcNow);
        typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);
        void Click(string name)
        {
            var b = Find<Button>(f).First(x => AutomationProperties.GetName(x) == name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        // Render only our synthetic WPF tree. Never capture the user's desktop in public previews.
        RenderTargetBitmap Capture(int canvasHeight = 0)
        {
            var width = (int)Math.Round(f.ActualWidth * 1.5);
            var height = (int)Math.Round(f.ActualHeight * 1.5);
            var output = new RenderTargetBitmap(width, Math.Max(canvasHeight, height), 144, 144, PixelFormats.Pbgra32);
            var layer = new DrawingVisual();
            using (var dc = layer.RenderOpen())
            {
                var rect = new Rect(0, (output.PixelHeight - height) / 1.5, width / 1.5, height / 1.5);
                dc.PushClip(new RectangleGeometry(rect, 9, 9));
                dc.DrawRectangle(Prefs.Load().Theme == 2 ? Brushes.Black : Brushes.WhiteSmoke, null, rect);
                dc.DrawRectangle(new VisualBrush((Visual)f.Content), null, rect);
                dc.Pop();
            }
            output.Render(layer);
            output.Freeze();
            return output;
        }
        void Save(BitmapSource bitmap, string name)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(stream);
        }
        void CheckWeekday(string task, bool dark)
        {
            var row = Find<Button>(f).Single(b => AutomationProperties.GetName(b) == task);
            var labels = Find<TextBlock>(row).ToArray();
            var title = labels.Single(t => t.Text == task);
            var weekday = labels.Single(t => t.Text.Length == 2 && t.Text.StartsWith("周"));
            var date = labels.Single(t => t.Text.Contains("月") && t.Text.Contains("日"));
            static int Tone(TextBlock t) => ((SolidColorBrush)t.Foreground).Color.G;
            Check(weekday.FontSize < title.FontSize && weekday.FontSize == date.FontSize &&
                weekday.FontWeight == FontWeights.Normal && weekday.TextDecorations.Count == 0 &&
                weekday.Parent is DockPanel && (dark
                    ? Tone(title) > Tone(weekday) && Tone(weekday) > Tone(date)
                    : Tone(title) < Tone(weekday) && Tone(weekday) < Tone(date)), "weekday contrast sits between title and date");
        }
        async Task Shot(string name)
        {
            await Task.Delay(450);
            GetWindowRect(h, out var r);
            var (m, scale) = Win.Display(r.Center);
            Console.WriteLine($"{name}: {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top} dpi {scale * 96} active {f.IsActive} work {m.Work.Right}x{m.Work.Bottom}");
            Check(r.Left >= m.Work.Left && r.Top >= m.Work.Top && r.Bottom <= m.Work.Bottom && r.Right <= m.Work.Right && Math.Abs(r.Right - r.Left - 394 * scale) < 2, "in bounds " + name);
            Save(Capture(), name);
        }
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                bool Registered() => (bool)typeof(Flyout).GetField("registered", flags)!.GetValue(f)!;
                Check(Registered() && Win.IconRect(h) != null, "test icon registered in Explorer");
                // A TaskbarCreated broadcast does not guarantee that Explorer removed the icon.
                PostMessage(h, (int)Win.RegisterWindowMessage("TaskbarCreated"), 0, 0);
                await Task.Delay(300);
                Check(Registered() && Win.IconRect(h) != null, "existing icon survives repeated TaskbarCreated");
                typeof(Flyout).GetField("registered", flags)!.SetValue(f, false);
                typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);
                Check(Registered(), "duplicate registration falls back to updating the existing icon");
                Check(Win.Notify(h, 2), "drop the test icon before resume");
                PostMessage(h, 0x218, 18, 0);
                await Task.Delay(300);
                Check(Registered() && Win.IconRect(h) != null, "resume restores the icon even when the count is unchanged");
                Check(Win.Notify(h, 2), "remove test icon without notifying the app");
                var sample = api.Data.Items["0"];
                api.Data.Items.Remove("0");
                typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);
                Check(Registered() && Win.IconRect(h) != null, "lost tray icon restored on count change");
                api.Data.Items.Add("0", sample);
                typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);
                foreach (var hotkey in new[] { "Ctrl+Alt+T", "Ctrl+Alt+J", "Ctrl+Shift+Space", "Ctrl+Alt+Y", "Ctrl+Alt+Space", "Ctrl+Alt+Q" })
                {
                    Console.WriteLine(hotkey + " free " + Win.Bind(h, hotkey, 44));
                    Win.UnregisterHotKey(h, 44);
                }
                var rect = Win.IconRect(h);
                Console.WriteLine("icon " + rect?.Left + " " + rect?.Top);
                var screen = Win.Display(new(0, 0)).Item1.Work;
                if (Environment.GetCommandLineArgs().Contains("--agenda"))
                {
                    var today = DateTime.Today;
                    var sunday = AgendaDates.Sunday(today);
                    var items = api.Data.Items;
                    items.Clear();
                    void Schedule(string id, DateTime day) => items[id] = new(id, id, "a", 2, day.ToString("yyyy-MM-dd") + "T23:59:59");
                    Schedule("整理阅读笔记", today.AddDays(-1));
                    Schedule("检查实验报告", today);
                    Schedule("提交小组作业", sunday);
                    Schedule("课程展示彩排", sunday.AddDays(1));
                    Schedule("图书馆还书", sunday.AddDays(5));
                    Schedule("期末复习计划", sunday.AddDays(31));
                    Schedule("整理下周讲义", today.AddDays(9));
                    f.Reveal(at: new Win.Pt(screen.Center.X, screen.Bottom));
                    await Task.Delay(400);
                    var viewer = (ScrollViewer)typeof(Flyout).GetField("scroller", flags)!.GetValue(f)!;
                    bool Has(string task) => Find<Button>(f).Any(b => AutomationProperties.GetName(b) == task);
                    ComboBox Choice(string name) => Find<ComboBox>(f).Single(c => AutomationProperties.GetName(c) == name);
                    void Wheel(int delta) => viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
                        { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                    async Task Reopen()
                    {
                        PostMessage(h, 0x100, 27, 1); PostMessage(h, 0x101, 27, 1); await Task.Delay(260);
                        f.Reveal(at: new Win.Pt(screen.Center.X, screen.Bottom)); await Task.Delay(400);
                    }
                    var shift = (TranslateTransform)((StackPanel)viewer.Content).RenderTransform;
                    Check(!Has("整理下周讲义") && !Has("查看更多任务") && !Has("收起延伸列表"), "seven-day default has no range controls");
                    var kept = Find<Button>(f).Single(b => AutomationProperties.GetName(b) == "检查实验报告");
                    Wheel(-120); await Task.Delay(95);
                    if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
                        Check(shift.Y < -2 && shift.Y > -25, "a light scroll pulls the list");
                    Save(Capture(), "agenda-pull");
                    await Task.Delay(650);
                    Check(shift.Y == 0 && !Has("整理下周讲义"), "rebound leaves the original seven days intact");
                    Wheel(-120); Wheel(-120); Wheel(120); await Task.Delay(300);
                    Check(!Has("整理下周讲义") && shift.Y == 0, "reversal cancels pull");
                    if (Environment.GetCommandLineArgs().Contains("--preview"))
                    {
                        viewer.IsHitTestVisible = false; // Keep the real pointer out of the synthetic preview.
                        await Task.Delay(150);
                        var frames = new List<(long Ms, BitmapSource Shot)>();
                        var heights = new HashSet<double>();
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        int[] impulses = [190, 895, 986, 1075];
                        int step = 0;
                        while (watch.ElapsedMilliseconds < 2000)
                        {
                            var ms = watch.ElapsedMilliseconds;
                            while (step < impulses.Length && ms >= impulses[step]) { Wheel(-120); step++; }
                            if (ms is >= 1020 and <= 1570) heights.Add(f.ActualHeight);
                            frames.Add((ms, Capture(1060)));
                            await Task.Delay(15);
                        }
                        viewer.IsHitTestVisible = true;
                        Console.WriteLine($"Distinct panel heights during pull: {heights.Count}");
                        Directory.CreateDirectory(Path.Combine(folder, "pull"));
                        for (int i = 0; i < 60; i++)
                            Save(frames.MinBy(x => Math.Abs(x.Ms - i * 1000 / 30)).Shot, $"pull/frame{i:00}");
                    }
                    else
                    {
                        Wheel(-120); Wheel(-120); Wheel(-120); await Task.Delay(180);
                        Wheel(-360); await Task.Delay(460);
                    }
                    Check(Has("整理下周讲义") && !Has("期末复习计划") && shift.Y == 0, "one burst reveals one more week without chaining");
                    Check(Find<Button>(f).Contains(kept), "adding a week keeps existing rows mounted");
                    await Reopen();
                    items.Remove("整理下周讲义");
                    Click("设置"); await Task.Delay(320);
                    Check(!Has("保存设置"), "settings have no save button");
                    var shortcut = Find<TextBox>(f).Single(t => AutomationProperties.GetName(t) == "全局快捷键");
                    shortcut.Text = "InvalidKey";
                    Check(shortcut.Text == "" && Prefs.Load().Hotkey == "", "invalid shortcut restores the last working value");
                    var directory = Vault.Home;
                    try
                    {
                        Vault.Home = Vault.FileFor("prefs.dat"); // An existing file cannot be a settings directory.
                        Choice("托盘计数范围").SelectedItem = "全部未完成任务";
                        Check(Choice("托盘计数范围").Text == "今天及逾期", "failed write rolls the picker back");
                    }
                    finally { Vault.Home = directory; }
                    Choice("托盘计数范围").SelectedItem = "当前面板";
                    Check(Prefs.Load().Scope == BadgeScope.Panel && Tip().Contains("当前面板"), "badge changes before leaving settings");
                    Click("任务"); await Task.Delay(280);
                    Choice("日期分组").SelectedItem = "按周 · 周一至周日";
                    Choice("显示范围").SelectedItem = "截至本周日";
                    await Shot("agenda-preferences");
                    Check(Prefs.Load().Until == RangeEnd.Sunday && Prefs.Load().Grouping == DateGrouping.Week, "week settings persisted");
                    Click("返回"); await Shot("agenda-week");
                    Check(Has("提交小组作业") && !Has("课程展示彩排") && !Has("查看更多任务"), "weekly boundary without a footer button");
                    Check(!Find<TextBlock>(f).Any(t => t.Text == "课程作业") && Find<TextBlock>(f).Any(t => t.Text == "周日"), "compact weekday captions");
                    CheckWeekday("提交小组作业", false);
                    for (int i = 0; i < 6; i++) { Wheel(-60); await Task.Delay(26); }
                    await Shot("agenda-next");
                    Check(Has("课程展示彩排") && Has("图书馆还书") && !Has("期末复习计划") && Tip().EndsWith("5"), "wheel reveals one week and updates badge");
                    viewer.ScrollToBottom(); await Task.Delay(180); Wheel(-360); await Task.Delay(170); await Shot("agenda-last");
                    Check(Has("期末复习计划") && !Has("查看更多任务") && Tip().EndsWith("6"), "jump across empty weeks, stop at end");
                    viewer.ScrollToBottom(); await Task.Delay(180); Wheel(-600); await Task.Delay(700);
                    Check(shift.Y == 0 && Tip().EndsWith("6"), "end of agenda settles without changes");
                    await Reopen();
                    Check(!Has("课程展示彩排") && Tip().EndsWith("3"), "reset extended range and count");
                    for (int i = 1; i <= 9; i++) Schedule($"章节练习 {i}", sunday);
                    typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);
                    f.Reveal(); await Task.Delay(400);
                    Wheel(-120); await Task.Delay(100);
                    Check(!Has("课程展示彩排"), "normal scrolling does not extend before bottom");
                    viewer.ScrollToBottom(); await Task.Delay(160);
                    var offset = viewer.VerticalOffset;
                    Wheel(-120); await Task.Delay(70); Wheel(-120); await Task.Delay(70); Wheel(-120); await Shot("agenda-bottom");
                    Check(Has("课程展示彩排") && viewer.VerticalOffset > offset && offset > 0, "bottom extension moves forward without jumping to top");
                    var extendedOffset = viewer.VerticalOffset;
                    Click("课程展示彩排"); await Task.Delay(330);
                    Click("返回"); await Task.Delay(420);
                    Check(Has("课程展示彩排") && Math.Abs(viewer.VerticalOffset - extendedOffset) < 2, "return from details restores extended scroll position");
                    PostMessage(h, 0x100, 27, 1); PostMessage(h, 0x101, 27, 1); await Task.Delay(310);
                    f.Reveal(); await Task.Delay(340);
                    Check(!Has("课程展示彩排") && Tip().EndsWith("12"), "reopen resets temporary extension");
                    Click("设置"); await Task.Delay(320); Click("任务"); await Task.Delay(310);
                    Choice("显示范围").SelectedItem = "自定义天数";
                    var custom = Find<TextBox>(f).Single(t => AutomationProperties.GetName(t) == "自定义天数");
                    custom.Text = "366"; await Task.Delay(140);
                    Check(Find<TextBlock>(f).Any(t => t.IsVisible && t.Text.Contains("1 至 365")) &&
                        Prefs.Load().Until == RangeEnd.Sunday, "invalid custom horizon does not save");
                    Find<CheckBox>(f).Single(t => AutomationProperties.GetName(t) == "列表显示项目名称").IsChecked = true;
                    Check(Prefs.Load().ShowProject && Prefs.Load().Until == RangeEnd.Sunday, "other settings save independently of invalid input");
                    custom.Text = "21";
                    await Reopen(); await Shot("agenda-projects");
                    Check(Prefs.Load().Days == 21 && Has("课程展示彩排") && Find<TextBlock>(f).Any(t => t.Text == "课程作业"), "custom horizon and project display");
                    Check(fake.Bodies.Count == 0, "range changes never call Todoist");
                    code = 0; return;
                }
                f.Reveal(at: new Win.Pt(screen.Center.X, screen.Bottom)); await Shot("light");
                CheckWeekday("参加课程小组讨论", false);
                double homeHeight = f.Height;
                Click("整理本周阅读笔记"); await Shot("editor-light");
                var editorTitle = Find<TextBox>(f).Single(x => AutomationProperties.GetName(x) == "任务标题");
                var editorNotes = Find<TextBox>(f).Single(x => AutomationProperties.GetName(x) == "任务备注");
                editorNotes.Clear();
                editorNotes.Focus();
                await Shot("editor-empty");
                var placeholder = (TextBlock)editorNotes.Template.FindName("Hint", editorNotes);
                var caret = editorNotes.GetRectFromCharacterIndex(0);
                var hintPos = placeholder.TranslatePoint(new Point(), editorNotes);
                Console.WriteLine($"Note caret {caret} hint {hintPos} height {placeholder.ActualHeight}");
                Check(placeholder.IsVisible && Math.Abs(caret.X - hintPos.X) < 1 &&
                    Math.Abs(caret.Y + caret.Height / 2 - hintPos.Y - placeholder.ActualHeight / 2) < 1,
                    "empty notes hint follows the caret");
                editorTitle.Text = "整理本周阅读笔记，补充课堂讨论中提到的案例和参考文献";
                editorNotes.Text = "核对图表数据，补充会议记录。\r\n把小组讨论的结论写在最后一页。";
                await Shot("editor-focus");
                Check(!placeholder.IsVisible && editorTitle.LineCount > 1 && editorNotes.LineCount >= 2, "wrapped title and multiline notes");
                editorNotes.Text = string.Join("\r\n", Enumerable.Repeat("这是一行较长的备注。", 22));
                editorNotes.CaretIndex = editorNotes.Text.Length;
                await Task.Delay(200);
                editorNotes.ScrollToEnd(); await Shot("editor-scroll");
                Check(editorNotes.ExtentHeight > editorNotes.ViewportHeight && editorNotes.ActualHeight <= 145 &&
                    editorNotes.VerticalOffset > 0 && editorNotes.GetLastVisibleLineIndex() == editorNotes.LineCount - 1,
                    "long notes scroll within the editor");
                editorTitle.Focus();
                editorTitle.Clear();
                await Shot("editor-title");
                Check(((Border)editorTitle.Template.FindName("Indicator", editorTitle)).Opacity > .95 &&
                    ((Border)editorNotes.Template.FindName("Indicator", editorNotes)).Opacity < .05, "focus highlight follows the active field");
                Click("返回"); await Task.Delay(360);
                Check(fake.Bodies.Count == 0, "preview and back do not submit edits");
                if (Environment.GetCommandLineArgs().Contains("--editor")) { code = 0; return; }
                Click("无日期任务"); await Shot("undated");
                Check(Prefs.Load().Undated, "undated preference saved");
                Click("展开或收起无日期列表"); await Task.Delay(320);
                Check(Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "预约洗牙"), "expanded undated tasks");
                PostMessage(h, 0x100, 27, 1); PostMessage(h, 0x101, 27, 1); await Task.Delay(230);
                f.Reveal(); await Task.Delay(360);
                Check(Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "展开或收起无日期列表"), "persistent undated panel after reopen");
                Click("无日期任务"); await Task.Delay(340);
                Check(!Prefs.Load().Undated, "undated toggle off persisted");
                Click("设置"); await Shot("settings");
                Click("任务"); await Shot("rules"); Click("账户"); await Shot("account"); Click("常规"); await Task.Delay(270);
                var picker = Find<ComboBox>(f).ElementAt(1);
                picker.SelectedIndex = 2;
                await Task.Delay(320);
                Check(Prefs.Load().Theme == 2 && f.Foreground is SolidColorBrush { Color.R: > 220 }, "theme changes in settings without returning home");
                await Shot("settings-dark");
                var scope = Find<ComboBox>(f).Single(x => AutomationProperties.GetName(x) == "托盘计数范围");
                var badge = Find<CheckBox>(f).Single(x => AutomationProperties.GetName(x) == "托盘显示任务数量");
                Check(scope.Items.Count == 5 && scope.Text == "今天及逾期", "default badge scope and choices");
                scope.SelectedItem = "全部未完成任务";
                badge.IsChecked = false;
                Check(!scope.IsEnabled, "badge switch disables scope");
                badge.IsChecked = true;
                string Tip() => (string)typeof(Flyout).GetField("lastTip", flags)!.GetValue(f)!;
                Check(Prefs.Load().Scope == BadgeScope.All && Tip().Contains("全部未完成任务 13 项") && Tip().EndsWith("13"), "persist and apply account badge immediately");
                Click("返回"); await Shot("dark");
                CheckWeekday("参加课程小组讨论", true);
                Check(Math.Abs(f.Height - homeHeight) < 3, "restores height");
                Click("整理本周阅读笔记"); await Shot("edit");
                var darkNotes = Find<TextBox>(f).Single(x => AutomationProperties.GetName(x) == "任务备注");
                darkNotes.Focus();
                await Shot("editor-dark-focus");
                Check(darkNotes.Text == "核对图表数据，补充会议记录。" &&
                    ((Border)darkNotes.Template.FindName("Indicator", darkNotes)).Opacity > .95,
                    "dark editor shows original notes and active indicator");
                Click("返回");
                await Task.Delay(360);
                var input = Find<TextBox>(f).First(b => AutomationProperties.GetName(b) == "快速添加");
                input.Focus();
                await Task.Delay(110);
                var field = (Grid)input.Parent;
                var hint = field.Children.OfType<TextBlock>().Single();
                var cursor = input.GetRectFromCharacterIndex(0);
                var origin = input.TranslatePoint(cursor.TopLeft, field);
                var hintOrigin = hint.TranslatePoint(new Point(0, 0), field);
                Console.WriteLine($"Caret {origin.X},{origin.Y} height {cursor.Height}; hint {hintOrigin.X},{hintOrigin.Y} height {hint.ActualHeight}");
                Check(Math.Abs(origin.X - hintOrigin.X) < .8 && Math.Abs(origin.Y + cursor.Height / 2 - hintOrigin.Y - hint.ActualHeight / 2) < 1, "caret and placeholder aligned");
                Save(Capture(), "input");
                input.Text = "读书会 12.17 晚上 8 点";
                await Task.Delay(100);
                Check(Find<TextBlock>(f).Any(t => t.Text.Contains("12/17 20:00")), "inline date preview");
                Save(Capture(), "date-preview");
                input.Text = "新增测试任务 明天 p2";
                await Task.Delay(90);
                Check(input.ActualWidth > 120 && input.IsKeyboardFocused, "quick add input hit area");
                fake.Responses.Enqueue(() => new(System.Net.HttpStatusCode.OK) { Content = new StringContent("""{"id":"temp"}""") });
                void Change(string id, bool complete, int priority)
                {
                    fake.Responses.Enqueue(() =>
                    {
                        var body = fake.Bodies.Last();
                        var responseId = id;
                        var status = new Dictionary<string, string>();
                        if (body.Contains("commands="))
                        {
                            using var cmd = JsonDocument.Parse(body.Split("commands=")[1]);
                            status[cmd.RootElement[0].GetProperty("uuid").GetString()!] = "ok";
                            // Concurrent undo timers can expire in either order. Echo the task actually closed.
                            if (complete) responseId = cmd.RootElement[0].GetProperty("args").GetProperty("id").GetString()!;
                        }
                        var json = JsonSerializer.Serialize(new
                        {
                            sync_token = Guid.NewGuid().ToString(),
                            sync_status = status,
                            items = new[] { new { id = responseId, project_id = "a", content = "新增测试任务", priority, @checked = complete, due = new { date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd") } } }
                        });
                        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) };
                    });
                }
                Change("temp", false, 3);
                Click("添加  Enter"); await Task.Delay(380);
                Check(api.Data.Items.ContainsKey("temp"), "quick add refresh");
                Click("新增测试任务"); await Task.Delay(160);
                var titleInput = Find<TextBox>(f).Single(x => AutomationProperties.GetName(x) == "任务标题");
                var notesInput = Find<TextBox>(f).Single(x => AutomationProperties.GetName(x) == "任务备注");
                titleInput.Text = "已修改的测试任务";
                notesInput.Text = "补充一行备注";
                Find<ComboBox>(f).Last().SelectedIndex = 0;
                fake.Responses.Enqueue(() =>
                {
                    var body = fake.Bodies.Last();
                    var m = System.Text.RegularExpressions.Regex.Match(body, "\"uuid\":\"([^\"]+)\"");
                    var uuid = m.Groups[1].Value;
                    return new(System.Net.HttpStatusCode.OK)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            sync_token = "t-edit-content",
                            sync_status = new Dictionary<string, string> { { uuid, "ok" } },
                            items = new[] { new { id = "temp", content = "已修改的测试任务", description = "补充一行备注", project_id = "a", priority = 4, due = new { date = DateTime.Today.ToString("yyyy-MM-dd") } } }
                        }))
                    };
                });
                Click("保存修改"); await Task.Delay(360);
                var updateCmd = fake.Bodies.Last().Split("commands=")[1];
                using var cmdDoc = JsonDocument.Parse(updateCmd);
                var cmdArgs = cmdDoc.RootElement[0].GetProperty("args");
                Check(api.Data.Items["temp"].Priority == 4 && api.Data.Items["temp"].Title == "已修改的测试任务" && api.Data.Items["temp"].Details == "补充一行备注" &&
                    cmdDoc.RootElement[0].GetProperty("type").GetString() == "item_update" &&
                    cmdArgs.GetProperty("content").GetString() == "已修改的测试任务" &&
                    cmdArgs.GetProperty("description").GetString() == "补充一行备注",
                    "editor updates title, description, and priority");

                // Disable EditContent in Settings -> Task tab -> detail view becomes read-only
                Click("设置"); await Task.Delay(250);
                Click("任务"); await Task.Delay(250);
                var editToggle = Find<CheckBox>(f).Single(x => AutomationProperties.GetName(x) == "详情页允许修改任务内容");
                Check(editToggle.IsChecked == true, "edit content toggle defaults to on");
                editToggle.IsChecked = false;
                Click("返回"); await Task.Delay(260);
                Check(!Prefs.Load().EditContent, "edit content toggle off persisted");
                Click("已修改的测试任务"); await Task.Delay(220);
                Check(!Find<TextBox>(f).Any(x => AutomationProperties.GetName(x) is "任务标题" or "任务备注"), "detail hides content inputs when EditContent disabled");
                Save(Capture(), "edit-readonly");
                Click("返回"); await Task.Delay(200);
                Click("设置"); await Task.Delay(220);
                Click("任务"); await Task.Delay(220);
                Find<CheckBox>(f).Single(x => AutomationProperties.GetName(x) == "详情页允许修改任务内容").IsChecked = true;
                Click("返回"); await Task.Delay(220);
                Check(Prefs.Load().EditContent, "edit content toggle re-enabled");

                var rowButton = Find<Button>(f).First(x => AutomationProperties.GetName(x) == "已修改的测试任务");
                var done = Find<Button>((DependencyObject)rowButton.Parent).First(x => AutomationProperties.GetName(x) == "完成任务");
                int beforeUndo = fake.Bodies.Count;
                done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(950);
                Check(api.Data.Items.ContainsKey("temp") && fake.Bodies.Count == beforeUndo, "no server change before expiry");
                Check(Tip().EndsWith("13"), "account badge excludes pending task");
                Save(Capture(), "undo");
                Click("撤销完成"); await Task.Delay(350);
                Check(Tip().EndsWith("14"), "undo restores account badge");
                Check(Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "已修改的测试任务") && fake.Bodies.Count == beforeUndo, "undo works without network");
                Change("temp", true, 4);
                Circle("已修改的测试任务").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(7100);
                Check(!api.Data.Items.ContainsKey("temp") && fake.Bodies.Count == beforeUndo + 1, "commit only once after 6 seconds");
                Check(!Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "已修改的测试任务"), "completed tile removed");
                Button Circle(string text)
                {
                    var title = Find<Button>(f).First(x => AutomationProperties.GetName(x) == text);
                    return Find<Button>((DependencyObject)title.Parent).First(x => AutomationProperties.GetName(x) == "完成任务");
                }
                if (Environment.GetCommandLineArgs().Contains("--preview"))
                {
                    var action = Circle("整理本周阅读笔记");
                    var start = Capture();
                    Directory.CreateDirectory(Path.Combine(folder, "sequence"));
                    var frames = new List<(long Time, BitmapSource Image)> { (0, start) };
                    var watch = System.Diagnostics.Stopwatch.StartNew();

                    action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    while (watch.ElapsedMilliseconds < 1050)
                    {
                        await Task.Delay(18);
                        frames.Add((watch.ElapsedMilliseconds, Capture(start.PixelHeight)));
                    }
                    for (int n = 0; n < 32; n++) Save(frames.MinBy(pair => Math.Abs(pair.Time - 1000 * n / 30)).Image, $"sequence/frame{n:00}");
                    Click("撤销完成"); await Task.Delay(320);
                }
                fake.Responses.Enqueue(() => new(System.Net.HttpStatusCode.Forbidden) { Content = new StringContent("{}") });
                var failed = Circle("提交课程项目的进度报告");
                failed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(7100);
                Check(api.Data.Items.ContainsKey("0") && Circle("提交课程项目的进度报告").IsHitTestVisible, "failed close restores row");
                Check(Tip().EndsWith("13"), "failed close restores account badge");
                int sent = fake.Bodies.Count;
                Change("0", true, 4); Change("2", true, 2);
                var first = Circle("提交课程项目的进度报告");
                first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Circle("给演示文稿补充两张图表").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(7100);
                Check(!api.Data.Items.ContainsKey("0") && !api.Data.Items.ContainsKey("2") && fake.Bodies.Count == sent + 2,
                    "rapid completion coalesces double click and folds empty section");
                Check(Tip().EndsWith("11"), "rapid completion updates account badge twice");
                PostMessage(h, 0x100, 27, 1); PostMessage(h, 0x101, 27, 1); await Task.Delay(230);
                Check(!f.IsVisible, "Esc hides");
                PostMessage(h, (int)Win.Callback, 0, 0x10400); await Task.Delay(300);
                Check(f.IsVisible, "tray select opens");
                PostMessage(h, (int)Win.Callback, 0, 0x10400); await Task.Delay(300);
                Check(!f.IsVisible, "second tray select hides");
                f.Reveal(); await Task.Delay(250);
                var other = new Window { Width = 100, Height = 80, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                other.Show(); other.Activate(); await Task.Delay(330);
                Check(!f.IsVisible, "outside focus hides");
                other.Close();
                if (Environment.GetCommandLineArgs().Contains("--timer"))
                {
                    Change("remote", false, 2);
                    var timer = (System.Windows.Threading.DispatcherTimer)typeof(Flyout).GetField("clock", flags)!.GetValue(f)!;
                    typeof(Flyout).GetField("prefs", flags)!.SetValue(f, new Prefs());
                    typeof(Flyout).GetField("lastTry", flags)!.SetValue(f, DateTime.UtcNow);
                    timer.Start();
                    await Task.Delay(54000);
                    Check(!api.Data.Items.ContainsKey("remote"), "no early polling");
                    await Task.Delay(9000);
                    Check(!f.IsVisible && api.Data.Items.ContainsKey("remote"), "60s background incremental sync while hidden");
                }
                code = 0;
            }
            catch (Exception e) { Console.WriteLine(e); }
            finally { f.Cleanup(); app.Shutdown(); }
        });
        app.Run(); return code;
    }

    static int PluginUI()
    {
        string folder = Path.GetFullPath("artifacts");
        Directory.CreateDirectory(folder);
        var savedVault = Vault.Home;
        var savedLocal = PluginManager.LocalAppDataOverride;
        var sandbox = Path.Combine(folder, "mock-plugins-" + Guid.NewGuid().ToString("N"));
        Vault.Home = Path.Combine(sandbox, "TodoFly");
        PluginManager.LocalAppDataOverride = Path.Combine(sandbox, "Local");

        string secret = Guid.NewGuid().ToString();
        Vault.Save("account.dat", Encoding.UTF8.GetBytes(secret));

        var thuManifest = Path.GetFullPath(Path.Combine("..", "THU-Homework", "output", "build", "plugin", "thu-homework", "plugin.json"));
        bool usingThu = File.Exists(thuManifest);
        string manifestToLoad = usingThu ? thuManifest : SamplePluginManifest();
        string expectedPluginName = usingThu ? "清华作业适配" : "示例课程适配";

        if (usingThu)
        {
            var thuDir = Path.Combine(PluginManager.LocalAppDataOverride, "THU-Homework");
            Directory.CreateDirectory(thuDir);
            var linksJson = """
            {
              "version": 1,
              "updatedAt": 1766391360000,
              "byKey": {
                "wl:7001": { "site": "learn", "courseId": "c_cs101", "sourceId": "7001", "submitId": "xs_7001", "updatedAt": 1766391360000 },
                "oj:101": { "site": "oj", "courseId": "44", "sourceId": "101" },
                "wl:7002": { "site": "learn", "courseId": "c_econ", "sourceId": "7002", "submitId": "xs_7002", "updatedAt": 1766391360000 },
                "yk:10001:每日一题": { "site": "rain", "courseId": "10001", "sourceId": "20001", "submitId": "20001", "updatedAt": 1766391360000 }
              },
              "byTaskId": {}
            }
            """;
            File.WriteAllBytes(Path.Combine(thuDir, "links.dat"),
                System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(linksJson), null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
        }

        var demo = new Snapshot
        {
            Owner = Vault.Key(secret),
            Cursor = "demo-plugins",
            Updated = DateTime.UtcNow,
            Projects = new() { { "a", "课程作业" }, { "b", "个人" } }
        };
        string marker1 = usingThu ? "来源：网络学堂\n截止（北京时间）：2026-12-22 23:59\n同步标识：wl:7001" : "同步标识：sample:7001";
        string marker2 = usingThu ? "来源：雨课堂\n截止（北京时间）：2026-12-23 23:59\n同步标识：yk:10001:每日一题" : "同步标识：sample:7002";
        string marker3 = usingThu ? "来源：网络学堂\n截止（北京时间）：2026-12-21 23:59\n同步标识：wl:7002" : "同步标识：sample:7003";

        demo.Items.Add("hw1", new Entry("hw1", "数据结构｜第三次上机实验报告", "a", 2, DateTime.Today.ToString("yyyy-MM-dd") + "T23:59:00", marker1));
        if (usingThu)
            demo.Items.Add("hwOJ", new Entry("hwOJ", "程序设计基础｜作业二", "a", 2, DateTime.Today.ToString("yyyy-MM-dd") + "T22:00:00", "同步标识：wl:99\n同步标识：oj:101"));
        demo.Items.Add("hw2", new Entry("hw2", "线性代数｜每日一题", "a", 2, DateTime.Today.AddDays(1).ToString("yyyy-MM-dd") + "T23:59:00", marker2));
        demo.Items.Add("hw3", new Entry("hw3", "经济学原理｜期末论文提纲", "a", 4, DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd") + "T23:59:00", marker3));
        demo.Items.Add("m1", new Entry("m1", "整理本周课堂笔记", "a", 2, DateTime.Today.ToString("yyyy-MM-dd") + "T20:00:00", "手动记录的 P3 任务，不应有提交按钮"));
        demo.Items.Add("m2", new Entry("m2", "归还图书馆借书", "b", 1, DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), ""));
        Vault.Save("cache.dat", JsonSerializer.SerializeToUtf8Bytes(demo));
        new Prefs(Interval: 0, Theme: 1, Hotkey: "").Save();

        using (var boot = new PluginManager())
            boot.InstallFromManifest(manifestToLoad, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var f = new Flyout();
        int code = 1;
        var openedUrls = new List<string>();
        f.OpenUrl = url => openedUrls.Add(url);
        app.MainWindow = f;

        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var fake = new Fake();
        var api = new Sync(secret, new HttpClient(fake) { BaseAddress = Web.Client.BaseAddress });
        typeof(Flyout).GetField("api", flags)!.SetValue(f, api);
        new WindowInteropHelper(f).EnsureHandle();
        typeof(Flyout).GetField("lastTry", flags)!.SetValue(f, DateTime.UtcNow);
        typeof(Flyout).GetMethod("Recount", flags)!.Invoke(f, null);

        void Click(string name)
        {
            var b = Find<Button>(f).First(x => AutomationProperties.GetName(x) == name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        RenderTargetBitmap Capture()
        {
            var width = (int)Math.Round(f.ActualWidth * 1.5);
            var height = (int)Math.Round(f.ActualHeight * 1.5);
            var output = new RenderTargetBitmap(width, height, 144, 144, PixelFormats.Pbgra32);
            var layer = new DrawingVisual();
            using (var dc = layer.RenderOpen())
            {
                var rect = new Rect(0, 0, width / 1.5, height / 1.5);
                dc.PushClip(new RectangleGeometry(rect, 9, 9));
                dc.DrawRectangle(Prefs.Load().Theme == 2 ? Brushes.Black : Brushes.WhiteSmoke, null, rect);
                dc.DrawRectangle(new VisualBrush((Visual)f.Content), null, rect);
                dc.Pop();
            }
            output.Render(layer);
            output.Freeze();
            return output;
        }
        void SavePng(string name)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Capture()));
            using var stream = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(stream);
        }

        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var screen = Win.Display(new(0, 0)).Item1.Work;
                f.Reveal(at: new Win.Pt(screen.Center.X, screen.Bottom));
                await Task.Delay(450);
                SavePng("plugin-light");

                // Verify row action buttons appear ONLY for homework items, never manual items!
                var submitButtons = Find<Button>(f).Where(b => (AutomationProperties.GetName(b) ?? "").StartsWith("去提交：")).ToList();
                Check(submitButtons.Count == 3, "exactly 3 submit buttons on homework rows (none on manual tasks)");
                Check(!Find<Button>(f).Any(b => (AutomationProperties.GetName(b) ?? "").Contains("整理本周课堂笔记") && (AutomationProperties.GetName(b) ?? "").StartsWith("去提交：")),
                    "manual P3 task has no submit button");

                // Verify P3 label is hidden on homework P3 rows, still shown on manual P3 task, and P1 still shown on escalated homework!
                var p3Labels = Find<TextBlock>(f).Where(t => t.Text == "P3").ToList();
                Check(p3Labels.Count == 1, "only manual P3 task shows P3 badge; homework P3 badges hidden");
                Check(Find<TextBlock>(f).Any(t => t.Text == "P1"), "escalated homework keeps P1 badge");

                // Click independent quick submit button -> opens direct Learn submit URL without leaving Home!
                Click("去提交：数据结构｜第三次上机实验报告");
                Click("去提交：线性代数｜每日一题");
                await Task.Delay(120);
                if (usingThu)
                {
                    Check(openedUrls[0] == "https://learn.tsinghua.edu.cn/f/wlxt/kczy/zy/student/tijiao?wlkcid=c_cs101&xszyid=xs_7001", "row quick jump opens Learn tijiao URL");
                    Check(openedUrls[1] == "https://pro.yuketang.cn/ai-workspace/lms-graph/10001/exercise/20001?is_chapter=1", "row quick jump opens Rain exercise URL");
                }
                else
                {
                    Check(openedUrls[0] == "https://example.edu.cn/submit/7001", "sample row quick jump opens URL");
                }
                // Still on Home page (quick add box still present)
                Check(Find<TextBox>(f).Any(x => AutomationProperties.GetName(x) == "快速添加"), "quick jump keeps home list open");

                // Open detail view for Learn homework -> prominent detail jump button
                Click("数据结构｜第三次上机实验报告");
                await Task.Delay(400);
                SavePng("plugin-detail");
                var detailLabel = usingThu ? "前往网络学堂提交" : "前往示例平台提交";
                Click(detailLabel);
                await Task.Delay(100);
                Check(openedUrls.Count == 3 && openedUrls[2] == openedUrls[0], "detail jump button opens same homework URL");

                // Open detail view for manual task -> NO plugin jump button
                Click("返回"); await Task.Delay(350);
                if (usingThu)
                {
                    Click("去 OJ：程序设计基础｜作业二");
                    Click("程序设计基础｜作业二");
                    await Task.Delay(350);
                    Click("前往 OJ 做题");
                    Check(openedUrls.Count == 5 && openedUrls[3] == openedUrls[4] &&
                          openedUrls[3] == "http://166.111.236.164:6080/tyche/#!html/Task.html&gid=44&tid=101",
                          "OJ row and detail actions open the same Tyche task");
                    Click("返回"); await Task.Delay(350);
                }
                Click("整理本周课堂笔记"); await Task.Delay(350);
                Check(!Find<Button>(f).Any(b => AutomationProperties.GetName(b) == detailLabel), "manual task detail has no plugin button");

                // Open Settings -> Plugins tab -> capture screenshot & toggle OFF!
                Click("返回"); await Task.Delay(350);
                Click("设置"); await Task.Delay(350);
                Click("插件"); await Task.Delay(350);
                SavePng("plugin-settings");

                var toggle = Find<CheckBox>(f).Single(c => AutomationProperties.GetName(c) == $"启用插件：{expectedPluginName}");
                Check(toggle.IsChecked == true, "plugin switch initially on");
                toggle.IsChecked = false;
                toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                await Task.Delay(200);
                Check(!Prefs.Load().IsPluginEnabled(usingThu ? "thu-homework" : "sample-adapter"), "plugin toggle off persisted immediately");

                // Returning home immediately reflects the plugin switch.
                Click("返回"); await Task.Delay(400);
                SavePng("plugin-disabled");
                Check(!Find<Button>(f).Any(b => (AutomationProperties.GetName(b) ?? "").StartsWith("去提交：")), "disabling plugin immediately hides all row submit buttons");
                Check(!Find<Button>(f).Any(b => AutomationProperties.GetName(b).StartsWith("去 OJ：")), "disabling plugin hides OJ button");
                Check(Find<TextBlock>(f).Count(t => t.Text == "P3") == (usingThu ? 4 : 3), "disabling plugin immediately restores P3 badges on homework tasks");

                // Verify detail view also hides jump button when disabled!
                Click("数据结构｜第三次上机实验报告"); await Task.Delay(350);
                Check(!Find<Button>(f).Any(b => AutomationProperties.GetName(b) == detailLabel), "disabling plugin immediately hides detail jump button");

                // Re-enable plugin & switch to Dark theme -> capture plugin-dark.png!
                Click("返回"); await Task.Delay(350);
                Click("设置"); await Task.Delay(350);
                Click("插件"); await Task.Delay(350);
                var toggleAgain = Find<CheckBox>(f).Single(c => AutomationProperties.GetName(c) == $"启用插件：{expectedPluginName}");
                toggleAgain.IsChecked = true;
                toggleAgain.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                await Task.Delay(200);
                Click("常规"); await Task.Delay(250);
                Find<ComboBox>(f).ElementAt(1).SelectedIndex = 2; // Dark theme
                Click("返回"); await Task.Delay(450);
                SavePng("plugin-dark");
                Check(Find<Button>(f).Count(b => (AutomationProperties.GetName(b) ?? "").StartsWith("去提交：")) == 3, "re-enabling plugin & saving general settings preserves enabled state");

                // Click manual Refresh button (刷新  F5) -> triggers THU-Homework bridge BEFORE Todoist Pull, new homework appears immediately!
                if (usingThu)
                {
                    var uiPipe = "TodoFly.UI.ThuBridge." + Guid.NewGuid().ToString("N");
                    var prevPipe = Environment.GetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE");
                    Environment.SetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE", uiPipe);
                    try
                    {
                        bool bridgeCalled = false;
                        using var server = new System.IO.Pipes.NamedPipeServerStream(uiPipe, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
                        var bridgeTask = Task.Run(async () =>
                        {
                            await server.WaitForConnectionAsync();
                            using var sr = new StreamReader(server, new UTF8Encoding(false), false, 1024, leaveOpen: true);
                            using var sw = new StreamWriter(server, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                            var reqLine = await sr.ReadLineAsync();
                            bridgeCalled = reqLine != null && reqLine.Contains("\"action\":\"refresh\"");
                            await Task.Delay(120);
                            await sw.WriteLineAsync("""{"ok":true,"synced":true,"items":4,"error":null}""");
                        });

                        fake.Responses.Enqueue(() =>
                        {
                            var json = JsonSerializer.Serialize(new
                            {
                                sync_token = "after-bridge-refresh",
                                items = new[]
                                {
                                    new
                                    {
                                        id = "hw_new",
                                        project_id = "a",
                                        content = "微积分｜新发布作业",
                                        priority = 2,
                                        description = "来源：雨课堂\n截止（北京时间）：2026-12-23 23:59\n同步标识：yk:10001:新发布作业",
                                        due = new { date = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd") + "T23:59:00" }
                                    }
                                }
                            });
                            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) };
                        });

                        Click("刷新  F5");
                        await Task.Delay(900);
                        await bridgeTask;
                        Check(bridgeCalled, "clicking TodoFly refresh triggers THU-Homework bridge");
                        Check(Find<Button>(f).Any(b => AutomationProperties.GetName(b) == "去提交：微积分｜新发布作业"), "newly synced homework renders immediately after unified refresh");

                        // Open detail right after refresh -> transient "已刷新清华作业" must NOT leak into detail footer!
                        Click("整理本周课堂笔记");
                        await Task.Delay(350);
                        Check(!Find<TextBlock>(f).Any(t => t.Text.Contains("已刷新清华作业")), "transient refresh notice cleared when entering task detail");
                        SavePng("edit-with-delete");

                        // Two-step delete in task detail: first click arms confirmation without network call; second click sends item_delete!
                        int callsBeforeDelete = fake.Bodies.Count;
                        Click("删除任务");
                        await Task.Delay(120);
                        Check(fake.Bodies.Count == callsBeforeDelete && Find<Button>(f).Any(b => AutomationProperties.GetName(b) == "确认删除"), "first delete click asks for inline confirmation");

                        fake.Responses.Enqueue(() =>
                        {
                            var body = fake.Bodies.Last();
                            using var cmd = JsonDocument.Parse(body.Split("commands=")[1]);
                            var uuid = cmd.RootElement[0].GetProperty("uuid").GetString()!;
                            var json = JsonSerializer.Serialize(new
                            {
                                sync_token = "after-delete",
                                sync_status = new Dictionary<string, string> { { uuid, "ok" } },
                                items = new[] { new { id = "m1", is_deleted = true } }
                            });
                            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) };
                        });
                        Click("确认删除");
                        await Task.Delay(400);
                        Check(fake.Bodies.Last().Contains("item_delete"), "second click sends item_delete command");
                        Check(!api.Data.Items.ContainsKey("m1") && !Find<Button>(f).Any(b => AutomationProperties.GetName(b) == "整理本周课堂笔记"), "deleted task removed from cache and list");
                    }
                    finally
                    {
                        Environment.SetEnvironmentVariable("THU_HOMEWORK_BRIDGE_PIPE", prevPipe);
                    }
                }

                // Verify one-click THU-Homework link confirmation page in light & dark mode (mocked runner)
                ThuLinkOptions? capturedLink = null;
                f.ThuLinkRunner = (opts, progress) =>
                {
                    capturedLink = opts;
                    progress("已完成校验");
                    return Task.FromResult(new ThuLinkResult(opts.ExtensionId, "1.2.0", "0.7.0", opts.ProjectId, true));
                };
                typeof(Flyout).GetField("prefs", flags)!.SetValue(f, new Prefs(Theme: 1));
                f.OpenThuLink("abcdefghijklmnopabcdefghijklmnop", fromProtocol: true);
                await Task.Delay(250);
                SavePng("link-light");
                Check(Find<TextBlock>(f).Any(t => t.Text.Contains("来自 Edge 扩展的联动请求")), "protocol link banner shown");
                fake.Responses.Enqueue(() => new(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        results = new[] { new { id = "hw100", name = "课程作业", is_shared = false, is_archived = false, is_deleted = false } }
                    }))
                });
                Click("确认联动");
                await Task.Delay(500);
                var stText = ((TextBlock?)typeof(Flyout).GetField("status", flags)!.GetValue(f))?.Text ?? "<null>";
                Check(capturedLink != null && capturedLink.ExtensionId == "abcdefghijklmnopabcdefghijklmnop" && capturedLink.ProjectId == "hw100",
                    $"confirm link triggers runner (captured={capturedLink?.ExtensionId ?? "<null>"}, proj={capturedLink?.ProjectId ?? "<null>"}, status={stText})");
                typeof(Flyout).GetField("prefs", flags)!.SetValue(f, new Prefs(Theme: 2));
                f.OpenThuLink("abcdefghijklmnopabcdefghijklmnop", fromProtocol: true);
                await Task.Delay(250);
                SavePng("link-dark");
                f.ThuLinkRunner = null;

                code = 0;
            }
            catch (Exception e) { Console.WriteLine(e); }
            finally
            {
                f.Cleanup();
                app.Shutdown();
                Vault.Home = savedVault;
                PluginManager.LocalAppDataOverride = savedLocal;
                try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
            }
        });
        app.Run();
        return code;
    }
}

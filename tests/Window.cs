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
                f.Reveal(at: new Win.Pt(screen.Center.X, screen.Bottom)); await Shot("light");
                double homeHeight = f.Height;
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
                var scope = Find<ComboBox>(f).Single(x => AutomationProperties.GetName(x) == "托盘计数范围");
                var badge = Find<CheckBox>(f).Single(x => AutomationProperties.GetName(x) == "托盘显示任务数量");
                Check(scope.Items.Count == 5 && scope.Text == "今天及逾期", "default badge scope and choices");
                scope.SelectedItem = "全部未完成任务";
                badge.IsChecked = false;
                Check(!scope.IsEnabled, "badge switch disables scope");
                badge.IsChecked = true;
                string Tip() => (string)typeof(Flyout).GetField("lastTip", flags)!.GetValue(f)!;
                Click("保存设置"); await Shot("dark");
                Check(Prefs.Load().Scope == BadgeScope.All && Tip().Contains("全部未完成任务 13 项") && Tip().EndsWith("13"), "persist and apply account badge immediately");
                Check(Math.Abs(f.Height - homeHeight) < 3, "restores height");
                Click("整理本周阅读笔记"); await Shot("edit");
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
                Find<ComboBox>(f).Last().SelectedIndex = 0;
                Change("temp", false, 4);
                Click("保存修改"); await Task.Delay(360);
                Check(api.Data.Items["temp"].Priority == 4 && fake.Bodies.Last().Contains("item_update"), "editor update command");
                var rowButton = Find<Button>(f).First(x => AutomationProperties.GetName(x) == "新增测试任务");
                var done = Find<Button>((DependencyObject)rowButton.Parent).First(x => AutomationProperties.GetName(x) == "完成任务");
                int beforeUndo = fake.Bodies.Count;
                done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(950);
                Check(api.Data.Items.ContainsKey("temp") && fake.Bodies.Count == beforeUndo, "no server change before expiry");
                Check(Tip().EndsWith("13"), "account badge excludes pending task");
                Save(Capture(), "undo");
                Click("撤销完成"); await Task.Delay(350);
                Check(Tip().EndsWith("14"), "undo restores account badge");
                Check(Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "新增测试任务") && fake.Bodies.Count == beforeUndo, "undo works without network");
                Change("temp", true, 4);
                Circle("新增测试任务").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(7100);
                Check(!api.Data.Items.ContainsKey("temp") && fake.Bodies.Count == beforeUndo + 1, "commit only once after 6 seconds");
                Check(!Find<Button>(f).Any(x => AutomationProperties.GetName(x) == "新增测试任务"), "completed tile removed");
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
}

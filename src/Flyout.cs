using System.Windows.Media.Animation;
using System.Windows.Shell;

namespace TodoFly;

internal partial class Flyout : Window
{
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(15) };
    readonly uint taskbar = Win.RegisterWindowMessage("TaskbarCreated");
    readonly Border frame = new();
    readonly TranslateTransform motion = new();
    readonly Grid layout = new();
    readonly StackPanel list = new();
    readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    Prefs prefs = Prefs.Load();
    internal readonly PluginManager plugins = new();
    internal Action<string>? OpenUrl;
    Sync api;
    nint hwnd;
    int hotId = 17;
    string lastTip = "", alert = "", info = "", draft = "", busyText = "";
    readonly System.Threading.CancellationTokenSource lifetime = new();
    bool busy, closing, modal, dark, registered, hotOk = true;
    Win.Pt anchor;
    DateTime lastTry, minute;
    readonly System.Threading.SemaphoreSlim gate = new(1, 1);
    bool pending, writing;
    string editId = "";
    long lastBlur;
    long trayRefreshAt;
    enum Page { Home, Settings, Edit, Link }
    Page page;
    internal string? PendingLinkExtId;
    internal Func<ThuLinkOptions, Action<string>, Task<ThuLinkResult>>? ThuLinkRunner;
    List<Row> rows = [];
    List<Row> noDate = [];
    bool allNoDate;
    Account? account;
    TextBlock? status;
    Button? refresh;
    public Flyout()
    {
        Title = "TodoFly"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true; Background = Brushes.Transparent;
        FontFamily = new("Segoe UI Variable Text, Microsoft YaHei UI"); FontSize = 14;
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new(0),
            GlassFrameThickness = new(-1),
            UseAeroCaptionButtons = false,
            CornerRadius = new(0)
        });
        frame.RenderTransform = motion; frame.Child = layout; Content = frame;
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        scroller.Content = list;
        EnableAgendaScroll();
        try { api = new Sync(Vault.Token()); } catch { api = new Sync(""); alert = "无法读取本机授权，请重新连接"; }
        plugins.Sync(prefs.DisabledPluginSet());
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            var src = HwndSource.FromHwnd(hwnd);
            src.AddHook(Wnd);
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
        };
        Deactivated += (_, _) =>
        {
            if (modal || !IsVisible || closing) return;
            lastBlur = Environment.TickCount64; Dismiss();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control &&
                Keyboard.FocusedElement is not TextBox { CanUndo: true, Text.Length: > 0 } && undo.Count > 0)
            {
                e.Handled = true; UndoLatest(); return;
            }
            if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
            else if (e.Key == Key.F5 && page == Page.Home) { e.Handled = true; _ = Run(manualRefresh: true); }
        };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { if (IsVisible) Fit(); });
        clock.Tick += (_, _) => Tick();
    }

    public void Start(bool silent, string? pendingExtId = null)
    {
        new WindowInteropHelper(this).EnsureHandle();
        hotOk = Win.Bind(hwnd, prefs.Hotkey, hotId);
        Recount();
        clock.Start();
        PendingLinkExtId = pendingExtId;
        if (!silent || !api.Connected || pendingExtId != null)
            Dispatcher.InvokeAsync(() =>
            {
                if (!api.Connected) Connect();
                else if (PendingLinkExtId != null) { var id = PendingLinkExtId; PendingLinkExtId = null; OpenThuLink(id, fromProtocol: true); }
                else Reveal();
            });
        if (api.Connected) _ = Run();
    }
    public void Cleanup()
    {
        CancelPull();
        clock.Stop();
        try { lifetime.Cancel(); } catch { }
        lifetime.Dispose();
        plugins.Dispose();
        if (hwnd != 0) Win.Notify(hwnd, 2);
        Win.UnregisterHotKey(hwnd, hotId);
    }
    void OpenLink(string url)
    {
        if (OpenUrl != null) OpenUrl(url);
        else Web.Open(url);
    }
    public void Quit() => Application.Current.Shutdown();

    nint Wnd(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == Win.Callback)
        {
            int action = (int)l & 65535;
            if (action is 0x400 or 0x401 or 0x7b)
            {
                bool settings = action == 0x7b;
                Win.GetCursorPos(out var point);
                var rect = Win.IconRect(hwnd);
                var pos = rect?.Center ?? point;
                Dispatcher.InvokeAsync(() =>
                {
                    if (!settings && (IsVisible || Environment.TickCount64 - lastBlur < 280)) { Dismiss(); return; }
                    Reveal(settings, pos);
                });
            }
            handled = true;
        }
        else if (msg == 0x312 && w == hotId)
        {
            Dispatcher.InvokeAsync(() => { if (IsVisible && !closing) Dismiss(); else Reveal(false, null, true); }); handled = true;
        }
        else if (msg == taskbar || (msg == 0x218 && w is 7 or 18)) // TaskbarCreated or resume
        {
            trayRefreshAt = 0;
            Dispatcher.InvokeAsync(Recount);
        }
        else if (msg is 0x1a or 0x31a or 0x7e or 0x1e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (msg == 0x1e) TimeZoneInfo.ClearCachedData();
                Recount();
                if (IsVisible && !closing)
                {
                    if (page == Page.Home) Home();
                    else { ApplyTheme(); Fit(); }
                }
            });
        }
        return 0;
    }
    void Recount()
    {
        var now = DateTime.Now;
        var pendingIds = undo.Select(u => u.Task.Id).ToHashSet();
        if (minute.Date != now.Date) extendedThrough = null;
        through = extendedThrough ?? prefs.Through(now);
        var filtered = api.Data.Rows(prefs with { Undated = true }, now, through, pendingIds, out nextDate);
        noDate = filtered.Where(x => x.Group == 4).ToList();
        rows = filtered.Where(x => x.Group != 4).ToList();
        if (prefs.Undated) rows.InsertRange(0, noDate);
        int n = TrayCount.Calculate(prefs.Scope, rows, api.Data, pendingIds, now);
        string badge = prefs.Count && n > 0 ? n > 99 ? "99+" : n.ToString() : "";
        var tip = api.Connected ? $"TodoFly  ·  {TrayCount.Name(prefs.Scope)} {n} 项" : "TodoFly  ·  点击连接 Todoist";
        if (api.Connected && prefs.Scope != BadgeScope.Panel) tip += $"  ·  当前面板 {rows.Count} 项";
        if (!registered || tip + badge != lastTip || Environment.TickCount64 >= trayRefreshAt)
        {
            registered = Win.Notify(hwnd, registered ? 1u : 0u, badge, tip);
            if (registered)
            {
                lastTip = tip + badge;
                // Refresh unchanged counts too, in case the shell silently lost the update.
                trayRefreshAt = Environment.TickCount64 + 60_000;
            }
        }
        minute = now;
    }

    void Tick()
    {
        var now = DateTime.Now;
        if (now.Minute != minute.Minute || now.Date != minute.Date || !registered || Environment.TickCount64 >= trayRefreshAt)
        {
            var before = rows; var date = minute.Date;
            Recount();
            if (IsVisible && page == Page.Home && completing.Count == 0 && (now.Date != date || !before.SequenceEqual(rows))) Home(true);
        }
        if (api.Connected && prefs.Interval > 0 && (DateTime.UtcNow - lastTry).TotalSeconds >= prefs.Interval - 0.5 && DateTime.UtcNow >= api.Resume) _ = Run();
    }

    public void Reveal(bool settings = false, Win.Pt? at = null, bool keyboard = false)
    {
        if (modal) { account?.Activate(); return; }
        Win.GetCursorPos(out var point);
        var (display, _) = Win.Display(point);
        anchor = at ?? (keyboard ? null : Win.IconRect(hwnd)?.Center) ?? new Win.Pt(display.Work.Right - 130, display.Work.Bottom);
        closing = false; showing = true; info = "";
        frame.BeginAnimation(OpacityProperty, null);
        motion.BeginAnimation(TranslateTransform.YProperty, null);
        Recount();
        plugins.Sync(prefs.DisabledPluginSet());
        if (PendingLinkExtId != null && api.Connected)
        {
            var id = PendingLinkExtId;
            PendingLinkExtId = null;
            OpenThuLink(id, fromProtocol: true);
            showing = false;
            return;
        }
        if (settings) Settings(); else Home();
        showing = false;
        if (!IsVisible) Show();
        ShowUndo();
        Fit();
        Win.SetForegroundWindow(hwnd); Activate(); Focus();
        OpenMotion();
        if (api.Connected && (DateTime.UtcNow - lastTry).TotalSeconds >= Math.Min(30, prefs.Interval == 0 ? 30 : prefs.Interval) && DateTime.UtcNow >= api.Resume) _ = Run();
    }

    void Dismiss()
    {
        if (!IsVisible || closing || modal) return;
        CancelPull();
        extendAfter = 0;
        closing = true; generation++; resizingFrom = null;
        if (extendedThrough != null) { extendedThrough = null; Recount(); }
        if (!SystemParameters.ClientAreaAnimation) { Hide(); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) => { if (closing) Hide(); };
        motion.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, TimeSpan.FromMilliseconds(140)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        frame.BeginAnimation(OpacityProperty, fade);
    }
    internal void Fit() { if (resizingFrom == null) PlaceWindow(MeasureHeight()); }
    double MeasureHeight()
    {
        var (display, scale) = Win.Display(anchor);
        var work = display.Work;
        int gap = (int)Math.Round(10 * scale);
        double maxH = Math.Min(702, (work.Bottom - work.Top - 2 * gap) / scale);
        Width = Math.Min(394, (work.Right - work.Left - 2 * gap) / scale);
        double desired = 0;
        foreach (UIElement el in layout.Children)
        {
            if (el == undoHost) continue;
            var section = el == scroller ? list : el;
            section.Measure(new Size(Width, double.PositiveInfinity));
            desired += section.DesiredSize.Height;
        }
        return Math.Min(maxH, Math.Ceiling(desired) + 2);
    }
    void PlaceWindow(double height)
    {
        var (display, scale) = Win.Display(anchor);
        var work = display.Work;
        int gap = (int)Math.Round(10 * scale);
        Height = Math.Round(height * scale) / scale;
        int w = (int)Math.Round(Width * scale), h = (int)Math.Round(Height * scale);
        var p = Win.Place(work, anchor, w, h, gap);
        Win.SetWindowPos(hwnd, 0, p.X, p.Y, w, h, 0x14);
    }

    void Connect()
    {
        if (busy || pending || modal || completing.Count > 0 || undo.Count > 0) { if (!modal) Message("同步结束后即可更换账户"); return; }
        modal = true; Hide();
        try
        {
            account = new Account { ThemeMode = ThemeMode.System };
            account.ShowDialog();
            if (account.Saved)
            {
                api = new Sync(Vault.Token()); restored = false;
                prefs = prefs with { Project = "" }; prefs.Save();
                draft = alert = info = ""; lastTry = default;
            }
        }
        catch { alert = "无法加载账户，请重试"; }
        finally { modal = false; account = null; }
        Reveal();
    }

    void Message(string text) { alert = text; Status(); }
    void Status()
    {
        if (status == null) return;
        var time = api.Data.Updated;
        string text = completing.Count > 0 ? "正在完成…" : busy ? (busyText != "" ? busyText : "正在同步…") : alert != "" ? alert : !hotOk ? "快捷键被占用，请在设置中更换" :
            api.CacheFailed ? "已同步，未能写入本地缓存" : info != "" ? info : time == default ? "" : $"上次同步  {time.ToLocalTime():HH:mm}";
        status.Text = text;
        status.ToolTip = page == Page.Home || text.Length > 26 ? text : null;
        status.Foreground = alert != "" && !busy ? red : sub;
        if (refresh != null) refresh.IsEnabled = !busy && completing.Count == 0;
    }

    async Task Run(string? command = null, Dictionary<string, object?>? args = null, string? add = null, bool manualRefresh = false)
    {
        if (!api.Connected) return;
        if (completing.Count > 0 && add == null && command == null) return;
        if (writing || busy && (pending || (command == null && add == null && !manualRefresh))) return;
        var currentApi = api;
        Entry? original = null;
        if (args?["id"] is string key) api.Data.Items.TryGetValue(key, out original);
        pending = true;
        await gate.WaitAsync();
        pending = false;
        if (api != currentApi || (original != null && api.Data.Items.GetValueOrDefault(original.Id) != original))
        {
            Message("任务已变更，请刷新核对"); gate.Release(); return;
        }
        var before = rows;
        var beforeCount = noDate.Count;
        var beforeNext = nextDate;
        var initialPage = page;
        writing = command != null || add != null; busy = true; busyText = ""; lastTry = DateTime.UtcNow; info = alert = ""; Status();
        string? added = null;
        PluginRefreshSummary? pluginRefresh = null;
        try
        {
            if (manualRefresh && command == null && add == null)
            {
                bool pluginPhase = true;
                try
                {
                    pluginRefresh = await plugins.RefreshAllAsync(text =>
                        Dispatcher.InvokeAsync(() => { if (busy && pluginPhase) { busyText = text; Status(); } }), lifetime.Token);
                }
                finally { pluginPhase = false; }
                busyText = ""; Status();
            }
            if (add != null)
            {
                added = await api.Add(add);
                if (draft.Trim() == add) draft = "";
            }
            await api.Pull(command, args);
            plugins.ReloadActive();
            Recover();
            int fixedDates = 0;
            if (prefs.AutoDates && command == null)
            {
                try { fixedDates = await api.FillDates(id => !prefs.AutoDates || HasClose(id) || (page == Page.Edit && editId == id && IsVisible)); }
                catch (Exception) { alert = "日期整理未完成，下次同步会重试"; }
            }
            Recount();
            if (added != null) info = rows.Any(r => r.Item.Id == added) ? "已添加任务" : "已添加，任务在当前范围外";
            else if (command == "item_close") info = "已完成任务";
            else if (command == "item_update") info = "已保存修改";
            else if (command == "item_delete") info = "已删除任务";
            if (fixedDates > 0) info = $"已补全 {fixedDates} 项日期";
            if (pluginRefresh != null)
            {
                if (!string.IsNullOrEmpty(pluginRefresh.Warning) && alert == "") alert = pluginRefresh.Warning;
                else if (info == "" && !string.IsNullOrEmpty(pluginRefresh.Info)) info = pluginRefresh.Info;
            }
            bool pluginUpdated = pluginRefresh != null && pluginRefresh.Triggered > 0;
            if (IsVisible && !closing && ((page == Page.Home && completing.Count == 0 && (!before.SequenceEqual(rows) || beforeCount != noDate.Count || beforeNext != nextDate || add != null || pluginUpdated)) ||
                (page == Page.Edit && initialPage == page && command is "item_update" or "item_delete" && editId == original?.Id))) Home(page == Page.Home);
        }
        catch (Exception e)
        {
            alert = added != null ? "已添加，请刷新列表" : e is ApiFailure ? e.Message : "同步异常，已保留原数据";
            if (added != null && page == Page.Home && IsVisible) Home(true);
            if ((add != null && added == null || command != null) && DateTime.UtcNow >= api.Resume)
            {
                alert = add != null ? "添加未确认，请先刷新核对" : command == "item_delete" ? "删除未确认，请先刷新核对" : "修改未确认，请先刷新核对";
            }
        }
        finally { busy = writing = false; busyText = ""; gate.Release(); Status(); }
    }
}

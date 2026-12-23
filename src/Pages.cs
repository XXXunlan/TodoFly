namespace TodoFly;

internal partial class Flyout
{
    StackPanel? fields;
    StackPanel? pagePane;
    StackPanel FieldsHost => pagePane ?? list;
    void Caption(string title)
    {
        var head = Label(title, 12.5, sub, true); head.Margin = new(5, 12, 0, 3);
        FieldsHost.Children.Add(head);
    }
    void StartCard()
    {
        fields = new StackPanel { Margin = new(7, 4, 7, 4) };
        var panel = Box(fields, card, line);
        panel.Margin = new(0, 5, 0, 4);
        FieldsHost.Children.Add(panel);
    }
    void Field(string label, Control control)
    {
        var dock = new DockPanel { Margin = new(7, 7, 7, 7) };
        var code = label switch
        {
            "日期" or "显示范围" or "自定义天数" => "\uE787",
            "日期分组" => "\uE8FD",
            "时间" => "\uE823",
            "自动同步" => "\uE895",
            "外观" => "\uE790",
            "组内排序" => "\uE8CB",
            "优先级" => "\uE7C1",
            "托盘计数范围" => "\uE8FD",
            "所属项目" or "项目" => "\uE8B7",
            _ => "\uE765"
        };
        var icon = Glyph(code, 15, sub); icon.Margin = new(0, 0, 10, 0);
        PlaceIn(dock, icon, Dock.Left);
        PlaceIn(dock, Label(label, 14), Dock.Left);
        control.Width = 176; control.MinHeight = 32; control.HorizontalAlignment = HorizontalAlignment.Right;
        System.Windows.Automation.AutomationProperties.SetName(control, label);
        dock.Children.Add(control);
        Separator();
        fields!.Children.Add(dock);
    }
    void Separator()
    {
        if (fields!.Children.Count > 0) fields.Children.Add(new Border { Height = 1, Background = line, Margin = new(8, 0, 8, 0) });
    }
    ComboBox Choice(string label, string[] options, int selected)
    {
        var c = new ComboBox { ItemsSource = options, SelectedIndex = Math.Max(0, selected) };
        Field(label, c); return c;
    }
    CheckBox Toggle(string label, bool on)
    {
        var c = new CheckBox
        {
            Content = label,
            IsChecked = on,
            Margin = new(7, 5, 7, 5),
            Foreground = main,
            MinHeight = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Template = (ControlTemplate)templates["Switch"],
            Cursor = Cursors.Hand
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var symbol = Glyph(label switch { "自动补全日期" => "\uE787", "详情页允许修改任务内容" => "\uE70F", "亚克力背景" => "\uE81E", "登录 Windows 时启动" => "\uE7E8", _ => "\uE7F4" }, 15, sub);
        symbol.Margin = new(0, 0, 10, 0);
        row.Children.Add(symbol); row.Children.Add(Label(label)); c.Content = row;
        System.Windows.Automation.AutomationProperties.SetName(c, label);
        c.Click += (_, _) =>
        {
            if (Animate && c.Template.FindName("Thumb", c) is FrameworkElement thumb)
                (thumb.RenderTransform = new TranslateTransform()).BeginAnimation(TranslateTransform.XProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(c.IsChecked == true ? -20 : 20, 0, TimeSpan.FromMilliseconds(145))
                    {
                        EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    });
        };
        Separator(); fields!.Children.Add(c); return c;
    }
    TextBlock Note(string s, bool title = false)
    {
        var text = Label(s, title ? 16 : 13, title ? main : sub, title);
        text.TextWrapping = TextWrapping.Wrap; text.Margin = new(6, 4, 6, 8);
        list.Children.Add(text); return text;
    }

    bool ApplySetting(Prefs next)
    {
        if (next == prefs) return true;
        var previous = prefs;
        bool rebind = next.Hotkey != previous.Hotkey;
        int newId = hotId == 17 ? 18 : 17;
        if (rebind && !Win.Bind(hwnd, next.Hotkey, newId))
        {
            Message("快捷键无效或已被占用，请更换");
            return false;
        }
        try { next.Save(); }
        catch
        {
            if (rebind) Win.UnregisterHotKey(hwnd, newId);
            Message("无法保存设置，请检查本地权限");
            return false;
        }
        if (rebind) { Win.UnregisterHotKey(hwnd, hotId); hotId = newId; hotOk = true; }
        prefs = next;
        info = alert = "";
        if (next.Until != previous.Until || next.Days != previous.Days || next.Grouping != previous.Grouping)
            extendedThrough = null;
        Recount();
        Status();
        if (previous.Glass != next.Glass) ApplyTheme();
        if (!previous.AutoDates && next.AutoDates) _ = Run();
        return true;
    }

    internal void Settings()
    {
        info = "";
        var top = Begin(Page.Settings, "设置");
        status = Label("", 12, sub);
        status.HorizontalAlignment = HorizontalAlignment.Right;
        status.Margin = new(8, 0, 7, 0);
        top.Children.Add(status);
        var pages = new[] { new StackPanel(), new StackPanel(), new StackPanel(), new StackPanel() };
        var tabs = new Grid { Height = 38, Margin = new(0, 4, 0, 2) };
        var slider = Box(new Border(), card, line, 7);
        var move = new TranslateTransform();
        slider.RenderTransform = move; slider.Margin = new(3);
        slider.HorizontalAlignment = HorizontalAlignment.Left;
        tabs.Children.Add(slider);
        var rail = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        tabs.Children.Add(rail);
        var titles = new[] { "常规", "任务", "插件", "账户" };
        var labels = titles.Select(x => Label(x, 13, sub)).ToArray();
        var selected = 0;
        void ShowTab(int index, bool animate)
        {
            int prior = selected;
            selected = index;
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visibility = index == i ? Visibility.Visible : Visibility.Collapsed;
                labels[i].FontWeight = index == i ? FontWeights.SemiBold : FontWeights.Normal;
                labels[i].Foreground = index == i ? main : sub;
            }
            var target = tabs.ActualWidth * index / pages.Length;
            if (animate && Animate)
            {
                move.BeginAnimation(TranslateTransform.XProperty, Slide(move.X, target, 240));
                Enter(pages[index], (prior > index ? -15 : 15), 0, 240);
            }
            else { move.BeginAnimation(TranslateTransform.XProperty, null); move.X = target; }
        }
        for (int i = 0; i < pages.Length; i++)
        {
            int which = i;
            rail.Children.Add(Tap(labels[i], titles[i], () => { if (selected != which) ShowTab(which, true); }, 0, 36));
        }
        tabs.SizeChanged += (_, _) => { slider.Width = Math.Max(0, tabs.ActualWidth / pages.Length - 6); ShowTab(selected, false); };
        list.Children.Add(Box(tabs, Ink(dark ? "32FFFFFF" : "0F161D2B"), null, 9));
        var panes = new Grid { MinHeight = 365 };
        foreach (var pane in pages) panes.Children.Add(pane);
        list.Children.Add(panes);
        pagePane = pages[0]; Caption("同步与外观"); StartCard();
        int[] times = [60, 30, 120, 300, 900, 0];
        var sync = Choice("自动同步", ["每 60 秒", "每 30 秒", "每 2 分钟", "每 5 分钟", "每 15 分钟", "仅手动和打开时"], Array.IndexOf(times, prefs.Interval));
        var theme = Choice("外观", ["跟随系统", "浅色", "深色"], prefs.Theme);
        var glass = Toggle("亚克力背景", prefs.Glass);
        pagePane = pages[1]; Caption("显示与排序"); StartCard();
        (string Name, RangeEnd End, int? Days)[] ranges = [
            ("截至今天", RangeEnd.Days, 0), ("截至明天", RangeEnd.Days, 1),
            ("截至本周日", RangeEnd.Sunday, null), ("截至下周日", RangeEnd.NextSunday, null),
            ("截至本月底", RangeEnd.Month, null), ("未来 3 天", RangeEnd.Days, 3),
            ("未来 7 天", RangeEnd.Days, 7), ("未来 14 天", RangeEnd.Days, 14),
            ("未来 30 天", RangeEnd.Days, 30), ("全部日期", RangeEnd.Days, Prefs.AllDates),
            ("自定义天数", RangeEnd.Days, null)
        ];
        int preset = Array.FindIndex(ranges, r => r.End == prefs.Until && (r.End != RangeEnd.Days || r.Days == prefs.Days));
        var days = Choice("显示范围", ranges.Select(r => r.Name).ToArray(), preset < 0 ? ranges.Length - 1 : preset);
        var custom = new TextBox { Text = preset < 0 ? prefs.Days.ToString() : "",
            VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "从明天起再显示 1 至 365 天" };
        Field("自定义天数", custom);
        var customRow = fields!.Children[^1];
        var customLine = fields.Children[^2];
        var rangeHint = Label("请输入 1 至 365 的天数", 12, sub);
        rangeHint.Margin = new(7, 0, 7, 7);
        rangeHint.HorizontalAlignment = HorizontalAlignment.Right;
        fields.Children.Add(rangeHint);
        var grouping = Choice("日期分组", ["近期优先", "按周 · 周一至周日", "按天", "按月"], (int)prefs.Grouping);
        var sort = Choice("组内排序", ["截止时间", "优先级", "所属项目"], prefs.Sort);
        var priority = Choice("优先级", ["全部优先级", "P1 至 P3", "P1 和 P2", "仅 P1"], prefs.Min - 1);
        var projects = api.Data.Projects.OrderBy(p => p.Value).Prepend(new("", "全部项目")).ToArray();
        var project = Choice("项目", projects.Select(p => p.Value).ToArray(), Array.FindIndex(projects, p => p.Key == prefs.Project));
        var showProject = Toggle("列表显示项目名称", prefs.ShowProject);
        var auto = Toggle("自动补全日期", prefs.AutoDates);
        var explain = Label("从无日期任务的标题识别「12.17 晚上 8 点」等写法，自动同步到 Todoist。手动清除后不再补回。", 12, sub);
        explain.TextWrapping = TextWrapping.Wrap; explain.Margin = new(7, 0, 7, 9);
        fields!.Children.Add(explain);
        var editContent = Toggle("详情页允许修改任务内容", prefs.EditContent);
        var editExplain = Label("开启后可在任务详情修改标题和备注；关闭后保持只读，防止误改。", 12, sub);
        editExplain.TextWrapping = TextWrapping.Wrap; editExplain.Margin = new(7, 0, 7, 9);
        fields!.Children.Add(editExplain);
        pagePane = pages[0]; Caption("快捷操作"); StartCard();
        var hot = new TextBox { Text = prefs.Hotkey, VerticalContentAlignment = VerticalAlignment.Center, IsReadOnly = true, Cursor = Cursors.Hand, ToolTip = "按组合键录入，退格键清除" };
        hot.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Tab or Key.Escape) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Back || key == Key.Delete) { hot.Clear(); return; }
            if (key is Key.LeftCtrl or Key.LeftAlt or Key.LeftShift or Key.LWin or Key.RightCtrl or Key.RightAlt or Key.RightShift or Key.RWin) return;
            try
            {
                var g = new KeyGesture(key, Keyboard.Modifiers);
                hot.Text = new KeyGestureConverter().ConvertToInvariantString(g) ?? "";
            }
            catch { Message("请使用 Ctrl、Alt 或 Win 加字母键"); }
        };

        Field("全局快捷键", hot);

        var count = Toggle("托盘显示任务数量", prefs.Count);
        var scopes = Enum.GetValues<BadgeScope>();
        var scope = Choice("托盘计数范围", scopes.Select(TrayCount.Name).ToArray(), Array.IndexOf(scopes, prefs.Scope));
        void UpdateScope()
        {
            scope.IsEnabled = count.IsChecked == true;
            scope.Opacity = scope.IsEnabled ? 1 : .5;
            scope.ToolTip = scopes[scope.SelectedIndex] switch
            {
                BadgeScope.Today => "按本地日期统计，包含今天已过时间的任务",
                BadgeScope.Panel => "跟随面板筛选和无日期开关，包含折叠项",
                BadgeScope.Dated or BadgeScope.All => "统计整个账户，忽略面板筛选",
                _ => "统计筛选后的今天和逾期任务"
            };
        }
        count.Checked += (_, _) => UpdateScope();
        count.Unchecked += (_, _) => UpdateScope();
        scope.SelectionChanged += (_, _) => UpdateScope();
        UpdateScope();
        var startup = Toggle("登录 Windows 时启动", Win.Startup);
        void RenderPluginsPane(StackPanel pane)
        {
            pane.Children.Clear();
            pagePane = pane;
            Caption("已挂载插件");
            StartCard();
            var installed = plugins.List();
            if (installed.Count == 0)
            {
                var empty = new StackPanel { Margin = new(7, 8, 7, 10) };
                empty.Children.Add(Label("尚未挂载任何插件", 13.5, main, true));
                var tip = Label("选择包含 plugin.json 的插件目录即可挂载扩展。插件开关与卸载仅影响本机界面，不会修改云端任务。", 12, sub);
                tip.TextWrapping = TextWrapping.Wrap;
                tip.Margin = new(0, 4, 0, 0);
                empty.Children.Add(tip);
                fields!.Children.Add(empty);
            }
            else
            {
                foreach (var p in installed)
                {
                    Separator();
                    var itemBox = new StackPanel { Margin = new(7, 6, 7, 7) };
                    var enabled = prefs.IsPluginEnabled(p.Manifest.Id);
                    var sw = new CheckBox
                    {
                        IsChecked = enabled,
                        Foreground = main,
                        MinHeight = 30,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Template = (ControlTemplate)templates["Switch"],
                        Cursor = Cursors.Hand
                    };
                    var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var glyph = Glyph("\uEA86", 15, sub);
                    glyph.Margin = new(0, 0, 9, 0);
                    head.Children.Add(glyph);
                    head.Children.Add(Label(p.Manifest.Name, 14, main, true));
                    var ver = Label("v" + p.Manifest.Version, 11.5, sub);
                    ver.Margin = new(6, 1, 0, 0);
                    head.Children.Add(ver);
                    sw.Content = head;
                    System.Windows.Automation.AutomationProperties.SetName(sw, $"启用插件：{p.Manifest.Name}");
                    sw.Click += (_, _) =>
                    {
                        bool on = sw.IsChecked == true;
                        var next = prefs.WithPluginEnabled(p.Manifest.Id, on);
                        try
                        {
                            next.Save();
                            prefs = next;
                            plugins.SetEnabled(p.Manifest.Id, on);
                            alert = "";
                            info = on ? $"已启用插件「{p.Manifest.Name}」" : $"已停用插件「{p.Manifest.Name}」";
                            RenderPluginsPane(pane);
                            Status();
                            Fit();
                        }
                        catch
                        {
                            sw.IsChecked = !on;
                            Message("无法保存插件开关状态");
                        }
                    };
                    itemBox.Children.Add(sw);
                    if (!string.IsNullOrEmpty(p.Manifest.Description))
                    {
                        var desc = Label(p.Manifest.Description, 12, sub);
                        desc.TextWrapping = TextWrapping.Wrap;
                        desc.Margin = new(24, 2, 0, 0);
                        itemBox.Children.Add(desc);
                    }
                    var metaBar = new DockPanel { Margin = new(24, 5, 0, 0) };
                    var remove = Tap(Label("卸载", 12, red), $"卸载插件：{p.Manifest.Name}", () =>
                    {
                        modal = true;
                        var res = MessageBox.Show(this, $"卸载插件「{p.Manifest.Name}」？仅移除本机插件文件，不会影响云端任务。", "卸载插件", MessageBoxButton.OKCancel);
                        modal = false;
                        if (res != MessageBoxResult.OK) return;
                        try
                        {
                            plugins.Uninstall(p.Manifest.Id);
                            var next = prefs.WithPluginEnabled(p.Manifest.Id, true);
                            next.Save();
                            prefs = next;
                            alert = "";
                            info = $"已卸载插件「{p.Manifest.Name}」";
                            RenderPluginsPane(pane);
                            Status();
                            Fit();
                        }
                        catch { Message("无法卸载插件，请检查本地权限"); }
                    }, 42, 24);
                    PlaceIn(metaBar, remove, Dock.Right);
                    var (statusText, statusBrush) = p.State switch
                    {
                        PluginState.Active => (string.IsNullOrEmpty(p.Status) ? "已启用" : $"已启用 · {p.Status}", Ink(dark ? "7BD4B5" : "188667")),
                        PluginState.Disabled => ("已停用 · 界面已恢复默认", sub),
                        _ => ($"加载异常 · {p.Error ?? "请检查插件文件"}", red)
                    };
                    var st = Label(statusText, 11.5, statusBrush);
                    st.TextWrapping = TextWrapping.Wrap;
                    metaBar.Children.Add(st);
                    itemBox.Children.Add(metaBar);
                    fields!.Children.Add(itemBox);
                }
            }
            Caption("插件管理");
            StartCard();
            var linkStatus = ThuLink.InspectStatus(plugins);
            var linkRow = new StackPanel { Margin = new(0, 2, 0, 2) };
            var linkSummary = linkStatus switch
            {
                { PluginInstalled: true, HostRegistered: true, BridgeOnline: true } => "已联动 · Edge 扩展在线",
                { PluginInstalled: true, HostRegistered: true } => "已联动 · 等待 Edge 连接",
                { PluginInstalled: true } => $"插件 v{linkStatus.PluginVersion} 已安装 · 尚未联动 Edge 桥接",
                _ => "自动下载校验插件与本机桥接，免敲命令"
            };
            var linkLabelPanel = new StackPanel { Margin = new(0, 4, 0, 4) };
            linkLabelPanel.Children.Add(Label("联动清华作业清单 (Edge 扩展)…", 13, main));
            linkLabelPanel.Children.Add(Label(linkSummary, 11.5, linkStatus.BridgeOnline ? Ink(dark ? "7BD4B5" : "188667") : sub));
            linkRow.Children.Add(Tap(linkLabelPanel, "联动清华作业清单", () => OpenThuLink(), 0, 48));
            fields!.Children.Add(linkRow);
            Separator();
            fields!.Children.Add(Tap(Label("加载插件 (选择 plugin.json)…", 13, main), "加载插件", () =>
            {
                modal = true;
                var dialog = new OpenFileDialog
                {
                    Title = "选择 TodoFly 插件清单 (plugin.json)",
                    Filter = "插件清单 (plugin.json)|plugin.json|JSON 文件 (*.json)|*.json",
                    CheckFileExists = true
                };
                bool? ok = dialog.ShowDialog(this);
                modal = false;
                if (ok != true) return;
                try
                {
                    var added = plugins.InstallFromManifest(dialog.FileName, prefs.DisabledPluginSet());
                    if (!prefs.IsPluginEnabled(added.Manifest.Id))
                    {
                        var next = prefs.WithPluginEnabled(added.Manifest.Id, true);
                        next.Save();
                        prefs = next;
                        plugins.SetEnabled(added.Manifest.Id, true);
                    }
                    alert = "";
                    info = $"已挂载插件「{added.Manifest.Name}」";
                    RenderPluginsPane(pane);
                    Status();
                    Fit();
                }
                catch (Exception ex) { Message(ex.Message); }
            }, 0, 38));
            Separator();
            fields!.Children.Add(Tap(Label("重新扫描插件与本地索引", 13, sub), "重新扫描插件", () =>
            {
                plugins.Sync(prefs.DisabledPluginSet());
                alert = "";
                info = "已重新扫描插件";
                RenderPluginsPane(pane);
                Status();
                Fit();
            }, 0, 38));
            Separator();
            fields!.Children.Add(Tap(Label("打开插件目录  ↗", 13, sub), "打开插件目录", () =>
            {
                Directory.CreateDirectory(PluginManager.PluginsRoot);
                Web.Open(PluginManager.PluginsRoot);
            }, 0, 38));
            pagePane = null;
        }
        RenderPluginsPane(pages[2]);
        pagePane = pages[3]; Caption("Todoist"); StartCard();
        var accountBar = new DockPanel { Margin = new(6, 3, 6, 0) };
        var dot = Box(new Border { Width = 7, Height = 7 }, api.Connected ? Ink("39A27D") : sub);
        dot.VerticalAlignment = VerticalAlignment.Center; dot.Margin = new(0, 0, 7, 0);
        PlaceIn(accountBar, dot, Dock.Left);
        PlaceIn(accountBar, Label(api.Connected ? "已连接 Todoist" : "尚未连接", 13, sub), Dock.Left);
        if (api.Connected)
        {
            var unlink = Tap(Label("断开连接", 13, red), "清除本机授权和任务缓存", () =>
            {
                if (busy || completing.Count > 0 || undo.Count > 0) { Message("请在同步结束后重试"); return; }
                modal = true;
                var result = MessageBox.Show(this, "清除本机 Token 和任务缓存？云端任务会保留。", "断开连接", MessageBoxButton.OKCancel);
                modal = false;
                if (result != MessageBoxResult.OK) return;
                try
                {
                    File.Delete(Vault.FileFor("account.dat"));
                    api = new Sync(""); restored = false; draft = alert = info = ""; Recount();
                    File.Delete(Vault.FileFor("cache.dat")); Home();
                }
                catch { Home(); Message("未能清除全部本地数据"); }
            }, 80);
            PlaceIn(accountBar, unlink, Dock.Right);
        }
        var change = Tap(Label(api.Connected ? "更换账户" : "连接", 13, sub), "验证 Token", Connect, 85);
        change.HorizontalAlignment = HorizontalAlignment.Right; accountBar.Children.Add(change); fields!.Children.Add(accountBar);
        Caption("关于 TodoFly"); StartCard();
        var about = new DockPanel { Margin = new(6, 10, 6, 12) };
        PlaceIn(about, new AppMark { Width = 40, Height = 40, Margin = new(0, 0, 12, 0) }, Dock.Left);
        var version = typeof(Flyout).Assembly.GetName().Version!.ToString(3);
        var copy = new StackPanel(); copy.Children.Add(Label($"TodoFly  {version}", 15, main, true));
        copy.Children.Add(Label("© 2026 Xunlan  ·  GPL-3.0-only", 12, sub)); about.Children.Add(copy); fields!.Children.Add(about);
        Separator(); fields!.Children.Add(Tap(Label("许可证与源代码  ↗", 13, sub), "许可证与源代码", () => Web.Open($"https://github.com/XXXunlan/TodoFly/tree/v{version}"), 0, 39));
        Separator(); fields!.Children.Add(Tap(Label("查看更新  ↗", 13, sub), "查看更新", () => Web.Open("https://github.com/XXXunlan/TodoFly/releases/latest"), 0, 39));
        Separator(); fields!.Children.Add(Tap(Label("退出 TodoFly", 13, red), "退出 TodoFly", Quit, 0, 39));
        pagePane = null;
        // Apply only the changed field. An unfinished number or a conflicting
        // shortcut should never prevent another preference from being saved.
        bool Current() => page == Page.Settings && list.Children.Contains(panes);
        void WatchChoice(ComboBox control, Func<int, Prefs> update, Action? applied = null)
        {
            int last = control.SelectedIndex;
            control.SelectionChanged += (_, _) =>
            {
                int value = control.SelectedIndex;
                if (value < 0 || last == value || !Current()) return;
                if (!ApplySetting(update(value))) { control.SelectedIndex = last; return; }
                last = value;
                applied?.Invoke();
            };
        }
        void WatchToggle(CheckBox control, Func<bool, Prefs> update)
        {
            bool last = control.IsChecked == true;
            void Changed(object sender, RoutedEventArgs e)
            {
                bool value = control.IsChecked == true;
                if (last == value || !Current()) return;
                if (ApplySetting(update(value))) last = value;
                else control.IsChecked = last;
            }
            control.Checked += Changed;
            control.Unchecked += Changed;
        }
        WatchChoice(sync, i => prefs with { Interval = times[i] });
        WatchChoice(theme, i => prefs with { Theme = i }, () =>
        {
            // Rebuild the themed brushes after the combo box has closed.
            Dispatcher.InvokeAsync(() =>
            {
                if (!Current() || closing) return;
                var offset = scroller.VerticalOffset;
                Settings();
                scroller.ScrollToVerticalOffset(offset);
            }, DispatcherPriority.Loaded);
        });
        WatchToggle(glass, value => prefs with { Glass = value });
        WatchToggle(count, value => prefs with { Count = value });
        WatchChoice(scope, i => prefs with { Scope = scopes[i] });
        WatchChoice(grouping, i => prefs with { Grouping = (DateGrouping)i });
        WatchChoice(sort, i => prefs with { Sort = i });
        WatchChoice(priority, i => prefs with { Min = i + 1 });
        WatchChoice(project, i => prefs with { Project = projects[i].Key });
        WatchToggle(showProject, value => prefs with { ShowProject = value });
        WatchToggle(auto, value => prefs with { AutoDates = value });
        WatchToggle(editContent, value => prefs with { EditContent = value });
        WatchChoice(days, i => i == ranges.Length - 1 ? prefs :
            prefs with { Until = ranges[i].End, Days = ranges[i].Days ?? 7 });
        void UpdateRange()
        {
            bool manual = days.SelectedIndex == ranges.Length - 1;
            customLine.Visibility = customRow.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
            bool valid = int.TryParse(custom.Text, out int n) && n is >= 1 and <= 365;
            rangeHint.Visibility = manual && !valid ? Visibility.Visible : Visibility.Collapsed;
            rangeHint.Foreground = custom.Text.Length == 0 ? sub : red;
            if (manual && valid && Current() && !ApplySetting(prefs with { Until = RangeEnd.Days, Days = n }))
            {
                rangeHint.Text = "未能保存天数";
                rangeHint.Foreground = red;
                rangeHint.Visibility = Visibility.Visible;
            }
            else rangeHint.Text = "请输入 1 至 365 的天数";
        }
        UpdateRange();
        days.SelectionChanged += (_, _) => { UpdateRange(); Fit(); };
        custom.TextChanged += (_, _) => { UpdateRange(); Fit(); };
        hot.TextChanged += (_, _) =>
        {
            if (Current() && hot.Text != prefs.Hotkey && !ApplySetting(prefs with { Hotkey = hot.Text }))
                hot.Text = prefs.Hotkey;
        };
        void StartupChanged(object sender, RoutedEventArgs e)
        {
            if (!Current()) return;
            bool on = startup.IsChecked == true;
            if (on == Win.Startup) return;
            try { Win.SetStartup(on); info = alert = ""; Status(); }
            catch { startup.IsChecked = !on; Message("无法更改登录启动设置"); }
        }
        startup.Checked += StartupChanged;
        startup.Unchecked += StartupChanged;
        ShowTab(0, false);
        Footer();
    }

    TextBox TaskText(string text, bool title)
    {
        var input = new TextBox
        {
            Template = (ControlTemplate)templates["TaskText"],
            Tag = title ? "\uE70F" : "\uE8A4",
            Text = text, FontFamily = FontFamily, FontSize = title ? 16 : 13.5,
            FontWeight = title ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = title ? main : secondaryInk, CaretBrush = red,
            TextWrapping = TextWrapping.Wrap, AcceptsReturn = !title,
            MaxLength = title ? 500 : 4000, MaxLines = title ? 3 : 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new(0), BorderThickness = new(0), FocusVisualStyle = null
        };
        System.Windows.Automation.AutomationProperties.SetName(input, title ? "任务标题" : "任务备注");
        System.Windows.Automation.AutomationProperties.SetHelpText(input, title ? "输入任务标题" : "添加备注（选填）");
        input.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (input.Template.FindName("Indicator", input) is not Border mark) return;
            double target = input.IsKeyboardFocusWithin ? 1 : 0;
            if (Animate) mark.BeginAnimation(OpacityProperty, Slide(mark.Opacity, target, 145));
            else mark.Opacity = target;
        };
        return input;
    }

    double detailReturnOffset;
    internal void Edit(Row row)
    {
        detailReturnOffset = scroller.VerticalOffset;
        info = ""; alert = "";
        var entry = row.Item; editId = entry.Id;
        var bar = Begin(Page.Edit, "任务详情");
        var link = Symbol("\uE8A7", "在 Todoist 中打开", () => OpenLink("https://app.todoist.com/app/task/" + Uri.EscapeDataString(entry.Id)));
        link.HorizontalAlignment = HorizontalAlignment.Right;
        bar.Children.Add(link);
        TextBox? titleBox = null;
        TextBox? detailsBox = null;
        var projectText = row.Project + (entry.Deadline != null ? "   ·   最终期限 " + entry.Deadline : "");
        if (prefs.EditContent)
        {
            Resources["EditorAccent"] = red;
            Resources["EditorFill"] = Ink(dark ? "0EFFFFFF" : "08000000");
            StartCard();
            var editor = fields!;
            editor.Margin = new(5);
            titleBox = TaskText(entry.Title, true);
            detailsBox = TaskText(entry.Details, false);
            editor.Children.Add(titleBox);
            editor.Children.Add(detailsBox);
            Separator();
            var project = new DockPanel { Margin = new(10, 8, 10, 4) };
            var folder = Glyph("\uE8B7", 14, sub);
            folder.Margin = new(0, 0, 12, 0);
            PlaceIn(project, folder, Dock.Left);
            var name = Label(projectText, 12.5, sub);
            name.TextWrapping = TextWrapping.Wrap;
            project.Children.Add(name);
            editor.Children.Add(project);
            editor.SizeChanged += (_, e) =>
            {
                if (e.HeightChanged && e.PreviousSize.Height > 0 && !closing && editor.IsLoaded && page == Page.Edit)
                    Dispatcher.InvokeAsync(() => { if (editor.IsLoaded && !closing) Fit(); }, DispatcherPriority.Loaded);
            };
        }
        else
        {
            Note(entry.Title, true);
            Note(projectText);
            if (entry.Details != "") Note(entry.Details);
        }
        if (entry.Rule != null) Note("重复规则  " + entry.Rule + "。改期只调整本次安排。");
        var decoration = plugins.Decorate(row);
        if (decoration != null)
        {
            foreach (var action in decoration.DetailActions)
                list.Children.Add(DetailActionButton(action));
        }
        var local = entry.Due == null ? null : row.Date;
        StartCard();
        var date = new DatePicker { SelectedDate = local?.Date, Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN") };
        Field("日期", date);
        var time = new TextBox { Text = entry.Timed ? local?.ToString("HH:mm") : "", VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 5 };
        Field("时间", time);
        var priority = Choice("优先级", ["P1  紧急", "P2  高", "P3  中", "P4  普通"], 4 - entry.Priority);
        Note("时间使用本地时区，格式为 09:30，留空表示全天。");
        var shortcuts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(4, 0, 0, 3) };
        foreach (var (text, offset) in new[] { ("今天", 0), ("明天", 1), ("下周", 7), ("清除日期", -1) })
        {
            var b = Tap(Label(text, 13), text, () => { date.SelectedDate = offset < 0 ? null : DateTime.Today.AddDays(offset); if (offset < 0) time.Clear(); }, 82);
            b.Background = card; b.Margin = new(0, 0, 5, 0); shortcuts.Children.Add(b);
        }
        list.Children.Add(shortcuts);
        void Save()
        {
            if (!api.Data.Items.TryGetValue(entry.Id, out var current) || current != entry) { Message("任务已变更，请返回列表重新打开"); return; }
            DateTime? value = date.SelectedDate;
            bool timed = (time.Text ?? "").Trim() != "";
            if (timed)
            {
                if (value == null || !TimeOnly.TryParseExact((time.Text ?? "").Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
                {
                    Message("请选择日期，并按 09:30 填写时间"); return;
                }
                value = value.Value.Date.Add(clock.ToTimeSpan());
                if (entry.Timed && value?.ToString("yyyyMMddHHmm") == local?.ToString("yyyyMMddHHmm")) value = local;
            }
            try
            {
                var args = entry.Edit(value, timed, 4 - priority.SelectedIndex, titleBox?.Text, detailsBox?.Text);
                if (args.Count == 1) { Home(); return; }
                _ = Run("item_update", args);
            }
            catch (InvalidOperationException e) { Message(e.Message); }
        }
        bool armedDelete = false;
        DispatcherTimer? disarmTimer = null;
        var deleteIcon = Glyph("\uE74D", 14, red);
        deleteIcon.Margin = new(0, 0, 5, 0);
        var deleteText = Label("删除", 13.5, red, true);
        var deleteContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        deleteContent.Children.Add(deleteIcon);
        deleteContent.Children.Add(deleteText);
        Button? deleteBtn = null;
        Border? deleteWrap = null;
        void ResetDelete()
        {
            armedDelete = false;
            disarmTimer?.Stop();
            if (deleteBtn == null || deleteWrap == null) return;
            deleteText.Text = "删除";
            deleteBtn.Background = card;
            deleteBtn.ToolTip = "永久删除此任务（不计入已完成）";
            System.Windows.Automation.AutomationProperties.SetName(deleteBtn, "删除任务");
            deleteWrap.BorderBrush = line;
            if (page == Page.Edit && editId == entry.Id && alert.StartsWith("再次点击")) { alert = ""; Status(); }
        }
        void Delete()
        {
            if (busy || pending || writing || HasClose(entry.Id)) { Message("请在当前操作结束后重试"); return; }
            if (!api.Data.Items.TryGetValue(entry.Id, out var current) || current != entry) { Message("任务已变更，请返回列表重新打开"); return; }
            if (!armedDelete)
            {
                armedDelete = true;
                deleteText.Text = "确认删除";
                deleteBtn!.Background = Ink(dark ? "32FF6B60" : "18D1453B");
                deleteBtn.ToolTip = "再次点击将永久删除此任务";
                System.Windows.Automation.AutomationProperties.SetName(deleteBtn, "确认删除");
                deleteWrap!.BorderBrush = Ink(dark ? "70FF796F" : "58D1453B");
                Message("再次点击将永久删除此任务（非完成）");
                disarmTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                disarmTimer.Stop();
                disarmTimer.Tick -= OnDisarm;
                disarmTimer.Tick += OnDisarm;
                disarmTimer.Start();
                return;
            }
            disarmTimer?.Stop();
            _ = Run("item_delete", new() { { "id", entry.Id } });
        }
        void OnDisarm(object? sender, EventArgs e)
        {
            disarmTimer?.Stop();
            if (page == Page.Edit && editId == entry.Id) ResetDelete();
        }
        deleteBtn = Tap(deleteContent, "永久删除此任务（不计入已完成）", Delete, 0, 34);
        deleteBtn.Padding = new(12, 0, 12, 0);
        deleteBtn.Background = card;
        System.Windows.Automation.AutomationProperties.SetName(deleteBtn, "删除任务");
        deleteWrap = new Border
        {
            CornerRadius = new(6),
            BorderBrush = line,
            BorderThickness = new(1),
            Margin = new(0, 0, 8, 0),
            Child = deleteBtn
        };
        var actions = new DockPanel();
        PlaceIn(actions, deleteWrap, Dock.Left);
        actions.Children.Add(Primary("保存修改", Save));
        Footer(actions);
    }

    internal void OpenThuLink(string? initialExtId = null, bool fromProtocol = false)
    {
        if (!IsVisible)
        {
            Win.GetCursorPos(out var point);
            var (display, _) = Win.Display(point);
            anchor = Win.IconRect(hwnd)?.Center ?? new Win.Pt(display.Work.Right - 130, display.Work.Bottom);
            closing = false;
            frame.BeginAnimation(OpacityProperty, null);
            motion.BeginAnimation(TranslateTransform.YProperty, null);
            Show();
            Win.SetForegroundWindow(hwnd);
            Activate();
        }
        info = "";
        alert = "";
        var cur = ThuLink.InspectStatus(plugins);
        var bar = Begin(Page.Link, "联动清华作业清单");
        _ = bar;

        if (fromProtocol)
        {
            var banner = Box(new StackPanel { Margin = new(10, 8, 10, 8) }, Ink(dark ? "28466C" : "EAF3FF"), Ink(dark ? "4B7BB5" : "C4DDFB"));
            ((StackPanel)banner.Child).Children.Add(Label("收到来自 Edge 扩展的联动请求，请核对下方扩展 ID 后点击「确认联动」。", 12.5, Ink(dark ? "DCEBFF" : "1D4E89")));
            ((TextBlock)((StackPanel)banner.Child).Children[0]).TextWrapping = TextWrapping.Wrap;
            banner.Margin = new(0, 6, 0, 4);
            list.Children.Add(banner);
        }

        Caption("当前状态");
        StartCard();
        var stateLine = Label(
            $"插件：{(cur.PluginInstalled ? $"v{cur.PluginVersion}（{(cur.PluginEnabled ? "已启用" : "已停用")}）" : "未安装")}   ·   桥接：{(cur.HostRegistered ? (cur.BridgeOnline ? "已连接" : "已注册") : "未配置")}",
            12.5, sub);
        stateLine.Margin = new(7, 8, 7, 8);
        stateLine.TextWrapping = TextWrapping.Wrap;
        fields!.Children.Add(stateLine);

        Caption("Edge 扩展标识");
        StartCard();
        var extInput = new TextBox
        {
            Text = initialExtId ?? cur.RegisteredExtensionId ?? "",
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new(7, 8, 7, 4),
            Height = 32,
            MaxLength = 64,
            FontFamily = new("Consolas, Segoe UI Variable Text")
        };
        System.Windows.Automation.AutomationProperties.SetName(extInput, "Edge 扩展 ID");
        fields!.Children.Add(extInput);
        var pickRow = new DockPanel { Margin = new(7, 2, 7, 8) };
        var pickBtn = Tap(Label("选择扩展目录…", 12.5, Ink(dark ? "82B4FF" : "1D63D5")), "选择 THU-Homework 或 extension 目录", () =>
        {
            modal = true;
            var folderDlg = new OpenFolderDialog { Title = "选择 THU-Homework 解压目录或其中的 extension 文件夹" };
            bool? ok = folderDlg.ShowDialog(this);
            modal = false;
            if (ok != true) return;
            try
            {
                extInput.Text = ThuLink.ComputeExtensionId(folderDlg.FolderName);
                alert = "";
                info = "已根据目录路径计算扩展 ID";
                Status();
            }
            catch (Exception ex) { Message(ex.Message); }
        }, 116, 28);
        PlaceIn(pickRow, pickBtn, Dock.Right);
        var hint = Label("扩展内点一键联动可自动填入", 11.5, sub);
        hint.VerticalAlignment = VerticalAlignment.Center;
        pickRow.Children.Add(hint);
        fields!.Children.Add(pickRow);

        Caption("Todoist 同步方式");
        StartCard();
        var bindRadio = new RadioButton
        {
            GroupName = "ThuLinkMode",
            Content = $"绑定私人项目「{ThuLink.HomeworkProjectName}」（不存在时自动新建）",
            IsChecked = api.Connected,
            IsEnabled = api.Connected,
            Foreground = main,
            Margin = new(7, 8, 7, 4)
        };
        var bridgeOnlyRadio = new RadioButton
        {
            GroupName = "ThuLinkMode",
            Content = "仅启用直达提交页和 F5 刷新（保持扩展内直连）",
            IsChecked = !api.Connected,
            Foreground = main,
            Margin = new(7, 4, 7, 8)
        };
        fields!.Children.Add(bindRadio);
        Separator();
        fields!.Children.Add(bridgeOnlyRadio);

        Note("确认后将从 GitHub 最新 Release 下载插件与本机桥接程序，严格校验 SHA-256，仅写入当前用户目录和 Edge 本机通信注册项。");

        var footer = new DockPanel();
        Button? confirmBtn = null;
        bool linking = false;
        async void Confirm()
        {
            if (linking) return;
            var raw = (extInput.Text ?? "").Trim();
            if (raw.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
            {
                raw = raw["chrome-extension://".Length..].TrimEnd('/');
            }
            raw = raw.ToLowerInvariant();
            if (!ThuLink.IsValidExtensionId(raw))
            {
                Message("请输入有效的 32 位 Edge 扩展 ID（a–p）或选择扩展目录");
                return;
            }
            bool bindProject = bindRadio.IsChecked == true && api.Connected;
            linking = true;
            confirmBtn!.IsEnabled = false;
            alert = "";
            info = "正在准备联动…";
            Status();
            try
            {
                string? projectId = null;
                if (bindProject)
                {
                    info = $"正在检查私人项目「{ThuLink.HomeworkProjectName}」…";
                    Status();
                    projectId = await api.FindPrivateProjectIdAsync(ThuLink.HomeworkProjectName);
                    if (projectId == null)
                    {
                        info = $"正在新建私人项目「{ThuLink.HomeworkProjectName}」…";
                        Status();
                        projectId = await api.CreatePrivateProjectAsync(ThuLink.HomeworkProjectName);
                    }
                }
                var opts = new ThuLinkOptions(raw, bindProject, projectId);
                Action<string> progress = text => Dispatcher.InvokeAsync(() => { if (linking) { info = text; Status(); } });
                var res = ThuLinkRunner != null
                    ? await ThuLinkRunner(opts, progress)
                    : await ThuLink.DownloadAndInstallAsync(opts, progress, cancellationToken: lifetime.Token);

                plugins.Sync(prefs.DisabledPluginSet());
                var nextPrefs = prefs.WithPluginEnabled(ThuLink.PluginId, true);
                nextPrefs.Save();
                prefs = nextPrefs;
                plugins.SetEnabled(ThuLink.PluginId, true);

                var latest = ThuLink.InspectStatus(plugins);
                stateLine.Text = $"插件：v{res.PluginVersion ?? latest.PluginVersion ?? "?"}（已启用）   ·   桥接：{(latest.BridgeOnline ? "已连接" : "已注册")}";
                extInput.Text = raw;
                alert = "";
                info = latest.BridgeOnline ? "已完成联动并连接 Edge 扩展" : "已完成联动，切回 Edge 即可自动连接";
                Status();
            }
            catch (Exception ex)
            {
                Message(ex is ApiFailure or InvalidOperationException ? ex.Message : "联动失败，请检查网络或权限");
            }
            finally
            {
                linking = false;
                if (confirmBtn != null) confirmBtn.IsEnabled = true;
            }
        }
        confirmBtn = Primary("确认联动", Confirm);
        PlaceIn(footer, confirmBtn, Dock.Right);
        status = Label("", 12, sub);
        status.Margin = new(0, 0, 8, 0);
        footer.Children.Add(status);
        Footer(footer);
        Fit();
    }
}

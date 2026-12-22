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
            "日期" or "显示范围" => "\uE787",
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
        var symbol = Glyph(label switch { "自动补全日期" => "\uE787", "亚克力背景" => "\uE81E", "登录 Windows 时启动" => "\uE7E8", _ => "\uE7F4" }, 15, sub);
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

    internal void Settings()
    {
        info = "";
        var top = Begin(Page.Settings, "设置");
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
        int[] times = [60, 30, 120, 300, 900, 0], ranges = [7, 0, 1, 3, 14, 30, 36500];
        var sync = Choice("自动同步", ["每 60 秒", "每 30 秒", "每 2 分钟", "每 5 分钟", "每 15 分钟", "仅手动和打开时"], Array.IndexOf(times, prefs.Interval));
        var theme = Choice("外观", ["跟随系统", "浅色", "深色"], prefs.Theme);
        var glass = Toggle("亚克力背景", prefs.Glass);
        pagePane = pages[1]; Caption("显示与排序"); StartCard();
        var days = Choice("显示范围", ["未来七天", "截至今天", "截至明天", "未来三天", "未来两周", "未来 30 天", "全部日期"], Array.IndexOf(ranges, prefs.Days));
        var sort = Choice("组内排序", ["截止时间", "优先级", "所属项目"], prefs.Sort);
        var priority = Choice("优先级", ["全部优先级", "P1 至 P3", "P1 和 P2", "仅 P1"], prefs.Min - 1);
        var projects = api.Data.Projects.OrderBy(p => p.Value).Prepend(new("", "全部项目")).ToArray();
        var project = Choice("项目", projects.Select(p => p.Value).ToArray(), Array.FindIndex(projects, p => p.Key == prefs.Project));
        var auto = Toggle("自动补全日期", prefs.AutoDates);
        var explain = Label("从无日期任务的标题识别「12.17 晚上 8 点」等写法，自动同步到 Todoist。手动清除后不再补回。", 12, sub);
        explain.TextWrapping = TextWrapping.Wrap; explain.Margin = new(7, 0, 7, 9);
        fields!.Children.Add(explain);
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
        ShowTab(0, false);
        void Save()
        {
            var text = hot.Text.Trim();
            bool rebind = text != prefs.Hotkey || !hotOk;
            int next = hotId == 17 ? 18 : 17;
            if (rebind && !Win.Bind(hwnd, text, next)) { Message("快捷键无效或已被占用，请更换"); return; }
            var opt = new Prefs(times[sync.SelectedIndex], theme.SelectedIndex, ranges[days.SelectedIndex], sort.SelectedIndex,
                priority.SelectedIndex + 1, projects[project.SelectedIndex].Key, prefs.Undated, text, glass.IsChecked == true,
                count.IsChecked == true, auto.IsChecked == true, scopes[scope.SelectedIndex], prefs.DisabledPlugins);
            try
            {
                if (Win.Startup != startup.IsChecked) Win.SetStartup(startup.IsChecked == true);
                opt.Save();
            }
            catch { if (rebind) Win.UnregisterHotKey(hwnd, next); Message("无法保存设置，请检查本地权限"); return; }
            if (rebind) { Win.UnregisterHotKey(hwnd, hotId); hotId = next; hotOk = true; }
            bool checkDates = !prefs.AutoDates && opt.AutoDates;
            prefs = opt; info = alert = ""; Recount(); Home();
            if (checkDates) _ = Run();
        }
        var bottom = new DockPanel { Margin = new(3, 0, 0, 0) };
        var save = Primary("保存设置", Save);
        PlaceIn(bottom, save, Dock.Right);
        status = Label("", 12, sub); status.Margin = new(0, 0, 6, 0); bottom.Children.Add(status);
        Footer(bottom);
    }

    internal void Edit(Row row)
    {
        info = ""; alert = "";
        var entry = row.Item; editId = entry.Id;
        var bar = Begin(Page.Edit, "任务详情");
        var link = Symbol("\uE8A7", "在 Todoist 中打开", () => OpenLink("https://app.todoist.com/app/task/" + Uri.EscapeDataString(entry.Id)));
        link.HorizontalAlignment = HorizontalAlignment.Right;
        bar.Children.Add(link);
        Note(entry.Title, true);
        Note(row.Project + (entry.Deadline != null ? "   ·   最终期限 " + entry.Deadline : ""));
        if (entry.Details != "") Note(entry.Details);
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
                var args = entry.Edit(value, timed, 4 - priority.SelectedIndex);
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
}

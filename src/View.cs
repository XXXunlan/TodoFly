using System.Windows.Automation;
namespace TodoFly;

internal partial class Flyout
{
    static SolidColorBrush Ink(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + hex));
        b.Freeze(); return b;
    }
    static readonly FontFamily Icons = new("Segoe Fluent Icons");
    static readonly CultureInfo Zh = new("zh-CN");
    static readonly Brush brand = Ink("CE3930");
    Brush main = Brushes.Black, sub = Brushes.Gray, red = brand, card = Brushes.White, line = Brushes.LightGray;
    readonly ResourceDictionary templates = new() { Source = new Uri("pack://application:,,,/TodoFly;component/Controls.xaml") };
    void ApplyTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        dark = prefs.Theme == 2 || (prefs.Theme == 0 && key?.GetValue("AppsUseLightTheme") is 0);
        var theme = dark ? ThemeMode.Dark : ThemeMode.Light;
        if (ThemeMode != theme) ThemeMode = theme;
        Background = Brushes.Transparent;
        HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor = Colors.Transparent;
        bool glass = Win.Glass(hwnd, dark, prefs.Glass && key?.GetValue("EnableTransparency") is not 0 && !SystemParameters.HighContrast);
        frame.Background = Ink((glass ? (dark ? "D4" : "AD") : "FF") + (dark ? "151617" : "F7F7F8"));
        main = Ink(dark ? "F7F7F8" : "1C1D21"); sub = Ink(dark ? "B9BBC1" : "656971");
        card = Ink(dark ? "E6363639" : "DFFFFFFF"); line = Ink(dark ? "15FFFFFF" : "10000000");
        red = Ink(dark ? "FF9189" : "BC3029");
        Resources["HoverFill"] = Ink(dark ? "17FFFFFF" : "0E000000");
        Resources["Secondary"] = sub;
        Resources["SwitchAccent"] = brand;
        Foreground = main;
    }

    TextBlock Label(string s, double size = 14, Brush? color = null, bool bold = false)
        => new()
        {
            Text = s,
            FontSize = size,
            Foreground = color ?? main,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
    TextBlock Glyph(string code, double size, Brush? color = null)
    {
        var b = Label(code, size, color); b.FontFamily = Icons; return b;
    }
    Button Tap(object content, string name, Action action, int width = 0, int height = 32)
    {
        var b = new Button
        {
            Content = content,
            Padding = new(0),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Template = (ControlTemplate)templates["Flat"],
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        if (width > 0) b.Width = width; if (height > 0) b.Height = height;
        if (name != "") { b.ToolTip = name; AutomationProperties.SetName(b, name); }
        b.Click += (_, _) => action();
        return b;
    }
    Button Symbol(string code, string name, Action action) => Tap(Glyph(code, 16), name, action, 33);
    Button Primary(string text, Action action)
    {
        var b = Tap(Label(text, 14, Brushes.White, true), text, action, 0, 36);
        b.Background = brand; b.Padding = new(16, 0, 16, 0); return b;
    }
    static void PlaceIn(DockPanel parent, UIElement child, Dock dock)
    {
        DockPanel.SetDock(child, dock); parent.Children.Add(child);
    }
    static Border Box(UIElement child, Brush fill, Brush? stroke = null, int radius = 9)
        => new() { Background = fill, CornerRadius = new(radius), BorderBrush = stroke, BorderThickness = new(stroke == null ? 0 : 1), Child = child };
    void Section(UIElement element, int index)
    {
        Grid.SetRow(element, index); layout.Children.Add(element);
    }
    DockPanel Begin(Page target, string title)
    {
        BeginNavigation(target);
        page = target; ApplyTheme(); status = null; refresh = null; fields = null;
        layout.Children.Clear(); list.Children.Clear(); list.Margin = new(14, 0, 14, 0);
        scroller.ScrollToTop(); Section(scroller, 1);
        var bar = new DockPanel { Margin = new(15, 14, 12, 7) };
        Section(bar, 0);
        if (page != Page.Home) PlaceIn(bar, Symbol("\uE72B", "返回", () => Home()), Dock.Left);
        if (page == Page.Home)
        {
            var badge = new AppMark { Width = 40, Height = 40, Margin = new(0, 0, 8, 0) };
            PlaceIn(bar, badge, Dock.Left);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var date = new StackPanel { Orientation = Orientation.Horizontal };
            date.Children.Add(Label(DateTime.Today.ToString("dddd", Zh), 18, main, true));
            var day = Label(title, 13, sub);
            day.Margin = new(8, 2, 0, 0); date.Children.Add(day);
            text.Children.Add(date);
            status = Label("", 11.5, sub);
            status.MaxWidth = 149; status.HorizontalAlignment = HorizontalAlignment.Left;
            text.Children.Add(status);
            PlaceIn(bar, text, Dock.Left);
        }
        else
        {
            var heading = Label(title, 19, main, true);
            heading.Margin = new(6, 0, 10, 0);
            PlaceIn(bar, heading, Dock.Left);
        }
        return bar;
    }
    void Footer(UIElement? content = null)
    {
        var panel = new StackPanel { Margin = new(14, 10, 14, 14) };
        if (content != null) panel.Children.Add(content);
        if (status == null)
        {
            status = Label("", 12, sub); status.Margin = new(4, content == null ? 0 : 7, 0, 0);
            panel.Children.Add(status);
        }
        Section(panel, 2); Status(); ShowUndo(); EndNavigation();
        Dispatcher.InvokeAsync(() => { if (IsVisible && !closing) Fit(); }, DispatcherPriority.Loaded);
    }

    void Home(bool preserve = false, DateTime? revealAfter = null)
    {
        var y = preserve ? scroller.VerticalOffset : page == Page.Edit && !showing ? detailReturnOffset : 0;
        bool typing = preserve && Keyboard.FocusedElement is TextBox;
        int caret = typing ? ((TextBox)Keyboard.FocusedElement!).CaretIndex : 0;
        var bar = Begin(Page.Home, DateTime.Today.ToString("M月d日", Zh));
        // WPF can defer the first measure of a rebuilt list until Loaded. Keep the
        // old size as the starting point even if that measure reports no change yet.
        if (revealAfter != null && Animate) resizingFrom = Height;
        PlaceIn(bar, Symbol("\uE713", "设置", Settings), Dock.Right);
        refresh = Symbol("\uE72C", "刷新  F5", () => _ = Run(manualRefresh: true));
        PlaceIn(bar, refresh, Dock.Right);
        if (api.Connected) PlaceIn(bar, UndatedButton(), Dock.Right);
        bar.Children.Add(new Border());
        if (!api.Connected)
        {
            list.Children.Add(Label("连接 Todoist 后即可查看任务", 14, sub));
            list.Margin = new(20, 15, 20, 15); Footer(Primary("连接 Todoist", Connect)); return;
        }
        if (rows.Count == 0)
        {
            var empty = new StackPanel { Margin = new(0, 8, 0, 13), HorizontalAlignment = HorizontalAlignment.Center };
            if (api.Data.Cursor != "*")
            {
                var check = new Mark(Ink("188667"), Ink("188667"), Brushes.Transparent, Petals)
                {
                    Width = 55,
                    Height = 56,
                    RenderTransformOrigin = new(.5, .5),
                    RenderTransform = new ScaleTransform(1.55, 1.55)
                };
                empty.Children.Add(check);
                if (info == "已完成任务") _ = Frames(check, 550, t => check.Paint(t * 530));
                else check.Paint(530);
            }
            empty.Children.Add(Label(api.Data.Cursor == "*" ? "等待首次同步" : "当前范围内没有待办", 14, sub)); list.Children.Add(empty);
        }
        AddSections(rows, revealAfter);
        animateNoDate = false;
        var quick = new DockPanel { Margin = new(5, 3, 6, 3) };
        var input = new TextBox
        {
            Text = draft,
            FontSize = 14,
            FontFamily = FontFamily,
            Padding = new(0),
            Margin = new(0),
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            TextAlignment = TextAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            CaretBrush = main,
            AcceptsReturn = false,
            Foreground = main,
            Background = Brushes.Transparent,
            BorderThickness = new(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Template = (ControlTemplate)templates["Quick"],
            MaxLength = 1000
        };
        AutomationProperties.SetName(input, "快速添加");
        void Submit() { if (draft.Trim() != "") _ = Run(add: draft.Trim()); else input.Focus(); }
        var plus = Tap(Glyph("\uE710", 16, red), "添加任务", () => input.Focus(), 33, 34);
        PlaceIn(quick, plus, Dock.Left);
        var send = Tap(Glyph("\uE724", 16, Brushes.White), "添加  Enter", Submit, 30, 29);
        send.Background = brand;
        PlaceIn(quick, send, Dock.Right);
        var parsed = Label("", 11.5, Ink(dark ? "94DAC1" : "147155"), true);
        parsed.Margin = new(7, 3, 7, 3);
        var chip = Box(parsed, Ink(dark ? "2537CB94" : "1634AC79"), null, 5);
        chip.VerticalAlignment = VerticalAlignment.Center; chip.Margin = new(0, 0, 6, 0);
        chip.ToolTip = "本机识别的日期。若 Todoist 已识别日期，以 Todoist 为准。";
        PlaceIn(quick, chip, Dock.Right);
        var field = new Grid { Margin = new(1, 0, 8, 0), Background = Brushes.Transparent, Cursor = Cursors.IBeam };
        field.MouseLeftButtonDown += (_, _) => input.Focus();
        var hint = Label("添加任务", 14, sub); hint.IsHitTestVisible = false;
        input.ToolTip = "试试「明天 9 点开会 p2」";
        field.Children.Add(input); field.Children.Add(hint);
        quick.Children.Add(field);
        void AlignHint()
        {
            if (!input.IsLoaded || input.Text.Length != 0) return;
            var caret = input.GetRectFromCharacterIndex(0);
            if (!caret.IsEmpty)
            {
                var start = input.TranslatePoint(caret.TopLeft, field);
                hint.Margin = new(Math.Max(0, start.X), 0, 0, 0);
            }
        }
        input.Loaded += (_, _) => AlignHint();
        void Changed()
        {
            draft = input.Text;
            hint.Visibility = draft == "" ? Visibility.Visible : Visibility.Collapsed;
            send.Visibility = draft.Trim() == "" ? Visibility.Collapsed : Visibility.Visible;
            if (draft == "") Dispatcher.InvokeAsync(AlignHint, DispatcherPriority.Loaded);
            var date = prefs.AutoDates && draft.Length > 1 ?
                DateHints.From(new Entry("", draft, "", 1, Created: DateTime.Now), DateTime.Now) : null;
            chip.Visibility = date == null ? Visibility.Collapsed : Visibility.Visible;
            if (date != null) parsed.Text = date.Date.ToString((date.Date.Year == DateTime.Today.Year ? "" : "yyyy/") + "M/d" + (date.Timed ? " HH:mm" : ""), CultureInfo.InvariantCulture);
        }
        input.TextChanged += (_, _) => Changed(); Changed();
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Submit(); } };
        var outer = Box(quick, card, line);
        input.GotKeyboardFocus += (_, _) => { outer.BorderBrush = red; hint.Text = "例如 12.17 19:00 读书会"; };
        input.LostKeyboardFocus += (_, _) => { outer.BorderBrush = line; hint.Text = "添加任务"; };
        Footer(outer);
        if (y > 0) scroller.ScrollToVerticalOffset(y);
        if (typing) { input.Focus(); input.CaretIndex = Math.Min(caret, input.Text.Length); }
    }
    void AddSections(IEnumerable<Row> entries, DateTime? revealAfter)
    {
        int entering = 0;
        foreach (var group in entries.GroupBy(r => r.Section))
        {
            var (label, icon) = AgendaDates.Heading(prefs.Grouping, minute.Date, through, group.Key);
            var section = new StackPanel();
            var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(4, 10, 0, 6) };
            var symbol = GroupIcon(icon);
            symbol.Margin = new(0, 0, 7, 0);
            heading.Children.Add(symbol);
            heading.Children.Add(Label(label, 13, icon == 0 ? red : main, true));
            var count = Label(group.Count().ToString(), 12, sub); count.Margin = new(7, 1, 0, 0); heading.Children.Add(count);
            var header = new DockPanel();
            PlaceIn(header, heading, Dock.Left);
            if (prefs.Grouping == DateGrouping.Week && group.Key is >= 0 and <= 7)
            {
                var end = AgendaDates.Sunday(minute.Date.AddDays(group.Key));
                if (end > through) end = through;
                var until = Label($"截至周{AgendaDates.Weekday(end)}  {end.Month}月{end.Day}日", 12, sub);
                until.HorizontalAlignment = HorizontalAlignment.Right;
                until.Margin = new(0, 10, 6, 6);
                header.Children.Add(until);
            }
            section.Children.Add(header);
            if (revealAfter != null && group.All(row => row.Date?.Date > revealAfter))
                Enter(section, 0, 6, 205);
            var stack = new StackPanel();
            foreach (var row in group.Take(icon == 4 && !allNoDate ? 3 : int.MaxValue))
            {
                var tile = TaskRow(row, section, stack.Children.Count > 0);
                stack.Children.Add(tile);
                if (revealAfter != null && row.Date?.Date > revealAfter && entering < 10)
                    Enter(tile, 0, 10, 265, 18 + entering++ * 19);
            }
            if (icon == 4 && group.Count() > 3)
            {
                var expand = Tap(Label(allNoDate ? "收起" : "查看全部 " + group.Count() + " 项", 12, red), "展开或收起无日期列表", () =>
                {
                    allNoDate = !allNoDate; Home(true);
                    if (!allNoDate) scroller.ScrollToTop();
                }, 0, 30);
                stack.Children.Add(expand);
            }
            var block = Box(stack, card, line); section.Children.Add(block); list.Children.Add(section);
            if (icon == 4 && animateNoDate) Enter(section, 0, -9, 220);
        }
    }
    bool animateNoDate;
    Button UndatedButton()
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var color = prefs.Undated ? red : sub;
        stack.Children.Add(Label("无日期", 12.5, color, prefs.Undated));
        var count = Label(noDate.Count.ToString(), 12, color, true);
        count.Margin = new(5, 0, 5, 0); stack.Children.Add(count);
        stack.Children.Add(Glyph(prefs.Undated ? "\uE70E" : "\uE70D", 10, color));
        var b = Tap(stack, "无日期任务", () =>
        {
            var next = prefs with { Undated = !prefs.Undated };
            try { next.Save(); } catch { Message("无法保存偏好"); return; }
            prefs = next; animateNoDate = prefs.Undated; allNoDate = false;
            Recount(); Home(true); scroller.ScrollToTop();
        }, 0, 29);
        b.Padding = new(8, 0, 8, 0); b.Margin = new(0, 0, 5, 0);
        b.Background = prefs.Undated ? Ink(dark ? "36F16A55" : "15DD432D") : card;
        b.ToolTip = prefs.Undated ? "隐藏无日期任务" : "在顶部显示无日期任务";
        return b;
    }

    Brush Priority(int p) => p switch
    {
        4 => Ink(dark ? "FF796F" : "D1453B"),
        3 => Ink(dark ? "FFB04C" : "EB8909"),
        2 => Ink(dark ? "79ABFF" : "246FE0"),
        _ => Ink(dark ? "B4B5BD" : "82858F")
    };
    // A folded page, also used for the application's icon.
    internal sealed class AppMark : FrameworkElement
    {
        public static MemoryStream Png(int size)
        {
            var mark = new AppMark();
            mark.Measure(new Size(40, 40));
            mark.Arrange(new Rect(0, 0, 40, 40));
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96 * size / 40d, 96 * size / 40d, PixelFormats.Pbgra32);
            bitmap.Render(mark);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            var memory = new MemoryStream();
            png.Save(memory); memory.Position = 0;
            return memory;
        }
        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(new RotateTransform(-10, 20, 20));
            dc.DrawRoundedRectangle(Ink("F7A879"), null, new Rect(2, 3, 33, 33), 8, 8);
            dc.Pop();
            var coral = new LinearGradientBrush(Color.FromRgb(252, 100, 76), Color.FromRgb(206, 51, 43), 75);
            dc.DrawRoundedRectangle(coral, null, new Rect(5, 5, 33, 33), 8, 8);
            dc.DrawGeometry(null, RoundPen(Brushes.White, 3.3), Geometry.Parse("M12.5,21.5 L18.5,27.3 30,15.4"));
        }
    }

    FrameworkElement GroupIcon(int group)
    {
        var p = new System.Windows.Shapes.Path
        {
            Width = 16,
            Height = 16,
            SnapsToDevicePixels = false,
            StrokeThickness = 1.38,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center
        };
        p.Stroke = group switch
        {
            0 => red,
            1 => Ink(dark ? "F6BD52" : "B97311"),
            2 => Ink(dark ? "85CBB7" : "207967"),
            3 => Ink(dark ? "AFAEFD" : "6664B8"),
            _ => sub
        };
        p.Data = Geometry.Parse(group switch
        {
            0 => "M8,1.5 A6.5,6.5 0 1 0 8.01,1.5 Z M8,4.2 V8.2 L10.6,9.6",
            1 => "M8,4.5 A3.5,3.5 0 1 0 8.01,4.5 Z M8,1 V2 M8,14 V15 M1,8 H2 M14,8 H15 M3,3 L3.8,3.8 M12.2,12.2 L13,13 M3,13 L3.8,12.2 M12.2,3.8 L13,3",
            2 => "M1,11 H15 M4,14 H12 M4,11 A4,4 0 0 1 12,11 M8,2 V4 M2,5 L3.3,6.3 M14,5 L12.7,6.3",
            3 => "M4,3 H12 Q14,3 14,5 V12 Q14,14 12,14 H4 Q2,14 2,12 V5 Q2,3 4,3 Z M2,6 H14 M5,1.5 V4 M11,1.5 V4 M5,9 H7",
            _ => "M2,10 L4,3 H12 L14,10 V14 H2 Z M2,10 H6 Q8,14 10,10 H14"
        });
        return p;
    }

    static readonly Brush[] Petals = [Ink("E6A241"), Ink("48AC8A"), Ink("EC7464"), Ink("A59BDC")];
    string AccentHex(TodoFly.Plugins.TaskAction action)
        => dark ? (action.AccentDark ?? "82B4FF") : (action.AccentLight ?? "1D63D5");

    FrameworkElement RowActionButton(TodoFly.Plugins.TaskAction action, string taskTitle)
    {
        var hex = AccentHex(action);
        var fg = Ink(hex);
        var inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(Label(action.Label, 12, fg, true));
        var arrow = Glyph("\uE8A7", 10.5, fg);
        arrow.Margin = new(4, 1, 0, 0);
        inner.Children.Add(arrow);

        var button = Tap(inner, action.Tooltip ?? action.Label, () => OpenLink(action.Url), 0, 26);
        button.Padding = new(9, 0, 8, 0);
        button.Background = Ink((dark ? "24" : "14") + hex);
        button.Resources["HoverFill"] = Ink((dark ? "30" : "20") + hex);
        AutomationProperties.SetName(button, $"{action.Label}：{taskTitle}");
        button.ToolTip = action.Tooltip ?? action.Label;

        return new Border
        {
            CornerRadius = new(6),
            BorderBrush = Ink((dark ? "4A" : "3A") + hex),
            BorderThickness = new(1),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(2, 0, 10, 0),
            Child = button
        };
    }

    FrameworkElement DetailActionButton(TodoFly.Plugins.TaskAction action)
    {
        var hex = AccentHex(action);
        var fg = Ink(hex);
        var dock = new DockPanel { Margin = new(12, 0, 12, 0) };
        var icon = Glyph("\uE8A7", 15, fg);
        icon.Margin = new(0, 0, 10, 0);
        PlaceIn(dock, icon, Dock.Left);
        var chevron = Glyph("\uE72A", 12, fg);
        chevron.Margin = new(8, 0, 0, 0);
        PlaceIn(dock, chevron, Dock.Right);
        if (!string.IsNullOrEmpty(action.Subtitle))
        {
            var subLabel = Label(action.Subtitle, 12, sub);
            subLabel.Margin = new(8, 0, 0, 0);
            PlaceIn(dock, subLabel, Dock.Right);
        }
        dock.Children.Add(Label(action.Label, 14, fg, true));

        var button = Tap(dock, action.Tooltip ?? action.Label, () => OpenLink(action.Url), 0, 40);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Background = Ink((dark ? "24" : "12") + hex);
        button.Resources["HoverFill"] = Ink((dark ? "2E" : "1C") + hex);
        AutomationProperties.SetName(button, action.Label);
        button.ToolTip = action.Tooltip ?? action.Label;

        return new Border
        {
            CornerRadius = new(8),
            BorderBrush = Ink((dark ? "4A" : "38") + hex),
            BorderThickness = new(1),
            Margin = new(0, 2, 0, 8),
            Child = button
        };
    }

    FrameworkElement TaskRow(Row r, StackPanel group, bool divider)
    {
        var item = r.Item;
        var decoration = plugins.Decorate(r);
        var hidePriority = decoration?.HidePriority == true;
        var rowAction = decoration?.RowAction;
        var color = Priority(item.Priority);
        var shell = new Grid();
        var tileBackground = new Grid { Margin = new(3, 2, 3, 2) };
        shell.Children.Add(tileBackground);
        if (divider) shell.Children.Add(new Border { Height = 1, Margin = new(44, 0, 14, 0), Background = line, VerticalAlignment = VerticalAlignment.Top });
        var tint = color.Clone(); tint.Opacity = item.Priority == 1 ? 0 : .075;
        Brush finish = Ink(dark ? "259976" : "188667");
        var wash = new Border { Background = Ink(dark ? "362CB58A" : "1E3AB08C"), Opacity = 0, CornerRadius = new(6) };
        var hover = new Border { Background = (Brush)Resources["HoverFill"], Opacity = 0, CornerRadius = new(6) };
        tileBackground.Children.Add(hover); tileBackground.Children.Add(wash);
        var dock = new DockPanel();
        tileBackground.Children.Add(dock);
        var check = new Mark(color, finish, tint, Petals)
        { Width = 40, Height = 44, SnapsToDevicePixels = false, UseLayoutRounding = false };
        var body = new StackPanel { Margin = new(1, 5, rowAction != null ? 6 : 10, 5) };
        var title = Label(item.Title.Replace("\n", " "), 14);
        title.ToolTip = item.Title + Environment.NewLine + r.Project;
        var stroke = new Border
        {
            Height = 1.3,
            Background = main,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new(1),
            Opacity = 0,
            IsHitTestVisible = false
        };
        var titleBox = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        titleBox.Children.Add(title); titleBox.Children.Add(stroke);
        body.Children.Add(titleBox);
        var meta = new DockPanel { Margin = new(0, 3, 0, 0) };
        if (r.Date != null)
        {
            var emphasis = r.Group == 0 ? red : main;
            var weekday = Label(r.Weekday, 12, emphasis, true);
            var mark = new Grid { Margin = new(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            mark.Children.Add(weekday);
            mark.Children.Add(new Border
            {
                Height = 1.4, CornerRadius = new(1), Background = emphasis,
                Opacity = .55, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, -1)
            });
            PlaceIn(meta, mark, Dock.Left);
            PlaceIn(meta, Label(r.DateAndTime(), 12, r.Group == 0 ? red : sub), Dock.Left);
        }
        if (item.Rule != null)
        {
            var repeat = Glyph("\uE8EE", 11, sub); repeat.Margin = new(5, 0, 0, 0);
            PlaceIn(meta, repeat, Dock.Left);
        }
        if (r.Group != 4 && prefs.ShowProject)
            PlaceIn(meta, new Border { Background = line, Width = 1, Height = 10, Margin = new(9, 1, 9, 0) }, Dock.Left);
        if (!hidePriority)
        {
            var priority = item.Priority == 1 ? sub : color;
            var flag = new System.Windows.Shapes.Path
            {
                Stroke = priority,
                StrokeThickness = 1.05,
                Fill = item.Priority == 1 ? null : priority,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse("M1.5,11 V1.5 Q3.8,0.5 6,1.5 T10.5,1.5 V7 Q8.3,8 6,7 T1.5,7"),
                SnapsToDevicePixels = false
            };
            flag.Margin = new(4, 1, 4, 0);
            PlaceIn(meta, Label("P" + (5 - item.Priority), 11.5, priority), Dock.Right);
            PlaceIn(meta, flag, Dock.Right);
        }
        if (prefs.ShowProject) meta.Children.Add(Label(r.Project, 12, sub));
        else meta.LastChildFill = false;
        body.VerticalAlignment = VerticalAlignment.Center;
        if (meta.Children.Count > 0) body.Children.Add(meta);

        FrameworkElement? rowActionHost = rowAction != null ? RowActionButton(rowAction, item.Title) : null;
        var tile = new Tile(shell, check, body, stroke, wash, group, rowActionHost);
        var done = Tap(check, "完成任务", () => _ = Complete(r, tile), 40, 45);
        var open = Tap(body, "", () => Edit(r), 0, 0);
        dock.Resources["HoverFill"] = Brushes.Transparent;
        done.MouseEnter += (_, _) => check.Hover(true); done.MouseLeave += (_, _) => check.Hover(false);
        void Light(double to)
        {
            if (Animate) hover.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(110)));
            else hover.Opacity = to;
        }
        dock.MouseEnter += (_, _) => Light(1); dock.MouseLeave += (_, _) => Light(0);
        PlaceIn(dock, done, Dock.Left);
        if (rowActionHost != null) PlaceIn(dock, rowActionHost, Dock.Right);
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(open, item.Title);
        AutomationProperties.SetHelpText(open, $"{r.When()} · {r.Project}");
        dock.Children.Add(open);
        if (completing.Contains(item.Id)) { tile.Draw(530); shell.IsHitTestVisible = false; }
        return shell;
    }
}

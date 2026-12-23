namespace TodoFly;

internal partial class Flyout
{
    DateTime through;
    DateTime? nextDate, extendedThrough;
    long lastWheel, extendAfter;
    int wheelDistance, scrollTicket;

    void EnableAgendaScroll()
    {
        scroller.PanningMode = PanningMode.VerticalOnly;
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (page != Page.Home || closing) return;
            var now = Environment.TickCount64;
            if (e.Delta >= 0 || scroller.ScrollableHeight - scroller.VerticalOffset > 1)
            {
                wheelDistance = 0;
                scrollTicket++;
                return;
            }
            if (nextDate == null) return;
            e.Handled = true;
            if (now < extendAfter) return;
            // Accumulate small precision touchpad deltas. One wheel notch at the edge is enough.
            if (now - lastWheel > 300) wheelDistance = 0;
            lastWheel = now;
            wheelDistance -= e.Delta;
            if (wheelDistance >= 100) ExtendAgenda();
        };
        scroller.ManipulationBoundaryFeedback += (_, e) =>
        {
            if (page == Page.Home && !closing && nextDate != null &&
                scroller.ScrollableHeight - scroller.VerticalOffset <= 1 &&
                e.BoundaryFeedback.Translation.Y < -32 && Environment.TickCount64 >= extendAfter)
            {
                e.Handled = true;
                extendAfter = Environment.TickCount64 + 600;
                Dispatcher.InvokeAsync(ExtendAgenda);
            }
        };
    }

    void AddRangeControls()
    {
        if (nextDate == null && extendedThrough == null) return;
        var strip = new DockPanel { Margin = new(0, 7, 0, 0) };
        if (extendedThrough != null)
        {
            var reset = Tap(Label("收起", 12, sub), "收起延伸列表", () =>
            {
                if (completing.Count != 0) return;
                extendedThrough = null;
                Recount(); Home();
            }, nextDate == null ? 0 : 54, 32);
            PlaceIn(strip, reset, Dock.Right);
        }
        if (nextDate is DateTime next)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Label("查看更多", 12.5, main, true));
            var date = next.ToString(next.Year == minute.Year ? "M月d日" : "yyyy年M月d日", CultureInfo.InvariantCulture);
            var hint = Label($"{date} 周{AgendaDates.Weekday(next)} 起", 12, sub);
            hint.Margin = new(9, 0, 7, 0);
            content.Children.Add(hint);
            content.Children.Add(Glyph("\uE70D", 10, sub));
            var more = Tap(content, "查看更多任务", ExtendAgenda, 0, 32);
            more.ToolTip = "继续向下滚动或点击，查看更晚的任务";
            strip.Children.Add(more);
        }
        list.Children.Add(strip);
    }

    async void ExtendAgenda()
    {
        if (page != Page.Home || closing || !IsVisible || completing.Count != 0 || nextDate is not DateTime next) return;
        var previous = through;
        double y = scroller.VerticalOffset;
        extendedThrough = AgendaDates.Extend(prefs.Grouping, minute.Date, next);
        extendAfter = Environment.TickCount64 + 550;
        wheelDistance = 0;
        Recount();
        Home(true, previous);
        int nav = generation, ticket = ++scrollTicket;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        if (generation != nav || scrollTicket != ticket || closing) return;
        // Reveal a few rows while leaving the last visible items as landmarks.
        double target = Math.Min(scroller.ScrollableHeight, y + Math.Min(205, scroller.ViewportHeight * .55));
        if (target <= y) return;
        await Frames(scroller, 260, t =>
        {
            if (generation == nav && scrollTicket == ticket && !closing)
                scroller.ScrollToVerticalOffset(y + (target - y) * EaseOut(t));
        });
    }
}

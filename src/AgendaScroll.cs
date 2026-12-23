namespace TodoFly;

// All distances are logical pixels. Only the input is in wheel units (120 per notch).
internal sealed class AgendaPull
{
    const double Unlock = 300;
    double input, velocity;
    long lastInput, lastFrame;
    public double Distance { get; private set; }
    public bool Active { get; private set; }
    public bool Armed => input >= Unlock;

    public void Push(double delta, long now, bool hasMore)
    {
        if (!Active) lastFrame = now;
        if (now - lastInput > 230) input = 0;
        input = Math.Min(hasMore ? 420 : 90, input + delta);
        lastInput = now;
        Active = true;
    }

    public bool Step(long now)
    {
        if (!Active) return false;
        // Increasing resistance. Relax the target after the last wheel impulse,
        // keeping velocity continuous when the user pulls again mid-rebound.
        bool returning = !Armed && now - lastInput > 115;
        double target = returning ? 0 : 64 * (1 - Math.Exp(-input / 310));
        double dt = Math.Min(0.08, (now - lastFrame) / 1000d);
        lastFrame = now;
        double frequency = returning ? 19 : 36;
        double damping = returning ? .73 : .91;
        // Small substeps keep the spring stable across refresh rates and slow frames.
        while (dt > 0)
        {
            double h = Math.Min(dt, 1d / 240);
            velocity += (frequency * frequency * (target - Distance) - 2 * damping * frequency * velocity) * h;
            Distance += velocity * h;
            dt -= h;
        }
        if (returning && Math.Abs(Distance) < .08 && Math.Abs(velocity) < 2) Reset();
        return Armed && Distance >= 36;
    }

    public void Reset()
    {
        input = velocity = Distance = 0;
        Active = false;
    }
}

internal partial class Flyout
{
    DateTime through;
    DateTime? nextDate, extendedThrough;
    readonly AgendaPull pull = new();
    readonly TranslateTransform pullOffset = new();
    readonly LinearGradientBrush edgeFade = new(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0, 16))
        { MappingMode = BrushMappingMode.Absolute };
    long extendAfter;
    int scrollTicket;

    void EnableAgendaScroll()
    {
        list.RenderTransform = pullOffset;
        scroller.ClipToBounds = true;
        scroller.PanningMode = PanningMode.VerticalOnly;
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (page != Page.Home || closing) return;
            if (e.Delta >= 0 || scroller.ScrollableHeight - scroller.VerticalOffset > 1)
            {
                CancelPull();
                return;
            }
            e.Handled = true;
            PullEdge(-e.Delta);
        };
        scroller.ManipulationBoundaryFeedback += (_, e) =>
        {
            if (page != Page.Home || closing || scroller.ScrollableHeight - scroller.VerticalOffset > 1) return;
            double travel = -e.BoundaryFeedback.Translation.Y;
            if (travel <= 0) return;
            e.Handled = true;
            PullEdge(travel * 4);
        };
    }

    void PullEdge(double delta)
    {
        long now = Environment.TickCount64;
        if (completing.Count != 0) return;
        // Absorb trackpad inertia at the next boundary until the gesture actually ends.
        if (now < extendAfter)
        {
            extendAfter = Math.Max(extendAfter, now + 160);
            return;
        }
        if (!pull.Active) CompositionTarget.Rendering += PullFrame;
        pull.Push(delta, now, nextDate != null);
    }

    void CancelPull()
    {
        CompositionTarget.Rendering -= PullFrame;
        pull.Reset();
        SetDisplacement(0);
        scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scrollTicket++;
    }

    void SetDisplacement(double value)
    {
        pullOffset.Y = value;
        if (value >= -.2) { scroller.OpacityMask = null; return; }
        // Soften the clipping line where a heading passes under the fixed header.
        edgeFade.EndPoint = new Point(0, Math.Min(18, -value * 1.1));
        scroller.OpacityMask = edgeFade;
    }

    void PullFrame(object? sender, EventArgs e)
    {
        if (page != Page.Home || closing || !IsVisible || completing.Count != 0)
        {
            CancelPull();
            return;
        }
        bool unlock = pull.Step(Environment.TickCount64);
        bool animate = Animate;
        SetDisplacement(animate ? -pull.Distance : 0);
        if (!pull.Active) { CancelPull(); return; }
        if (!unlock && (animate || !pull.Armed)) return;
        CompositionTarget.Rendering -= PullFrame;
        pull.Reset();
        extendAfter = Environment.TickCount64 + 490;
        int ticket = scrollTicket;
        // Do not rebuild the visual tree during a composition or manipulation callback.
        Dispatcher.InvokeAsync(() => { if (ticket == scrollTicket) ExtendAgenda(); });
    }

    async void ExtendAgenda()
    {
        if (page != Page.Home || closing || !IsVisible || completing.Count != 0 || nextDate is not DateTime next)
        {
            CancelPull();
            return;
        }
        var previous = through;
        var priorRows = rows;
        double y = scroller.VerticalOffset, displacement = pullOffset.Y, height = Height;
        extendedThrough = AgendaDates.Extend(prefs.Grouping, minute.Date, next);
        Recount();
        // Keep the old cards, focus and scroll position alive across a normal pull.
        // Rebuild when replacing an empty state or updating a partial group.
        if (priorRows.Count != 0 && rows.Count > priorRows.Count &&
            rows[priorRows.Count].Section != priorRows[^1].Section &&
            priorRows.SequenceEqual(rows.Take(priorRows.Count)) &&
            (prefs.Grouping != DateGrouping.Recent || (previous - minute.Date).Days % 7 == 0) &&
            (prefs.Grouping != DateGrouping.Week || previous.DayOfWeek == DayOfWeek.Sunday))
        {
            BeginNavigation(Page.Home);
            if (Animate) resizingFrom = height;
            AddSections(rows.Skip(priorRows.Count), previous);
            EndNavigation();
        }
        else Home(true, previous);
        // Transfer the existing offset to the extended list without a frame at rest.
        SetDisplacement(displacement);
        if (y == 0 && Animate) scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        layout.UpdateLayout();
        int ticket = scrollTicket;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        if (scrollTicket != ticket) return;
        double growth = Math.Max(0, MeasureHeight() - height);
        double extra = Math.Clamp(scroller.ScrollableHeight - growth - y, 0, Math.Min(185, scroller.ViewportHeight * .48));
        await Frames(scroller, 300, t =>
        {
            if (scrollTicket != ticket) return;
            double progress = EaseOut(t);
            // On short lists the flyout grows upwards, already revealing the new rows.
            SetDisplacement(displacement * (1 - (growth > 1 ? Smooth(t) : progress)));
            if (extra > 0) scroller.ScrollToVerticalOffset(y + extra * progress);
        });
        if (scrollTicket == ticket) scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
    }
}

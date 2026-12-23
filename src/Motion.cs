using System.Windows.Media.Animation;
namespace TodoFly;

internal partial class Flyout
{
    int direction, generation;
    double? resizingFrom;
    bool showing;
    static DoubleAnimation Slide(double from, double to, int ms, int delay = 0)
        => new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
        };
    static void Enter(FrameworkElement element, double x, double y, int ms, int delay = 0)
    {
        if (!Animate) return;
        var offset = new TranslateTransform(x, y);
        element.RenderTransform = offset;
        element.Opacity = 0;
        offset.BeginAnimation(TranslateTransform.XProperty, Slide(x, 0, ms, delay));
        offset.BeginAnimation(TranslateTransform.YProperty, Slide(y, 0, ms, delay));
        element.BeginAnimation(OpacityProperty, Slide(0, 1, (int)(ms * .84), delay));
    }
    void CancelMotion()
    {
        CancelPull();
        generation++; resizingFrom = null;
        layout.BeginAnimation(OpacityProperty, null); layout.Opacity = 1;
        layout.RenderTransform = Transform.Identity;
    }
    void BeginNavigation(Page target)
    {
        CancelMotion();
        direction = IsVisible && !showing && !closing && target != page ? target == Page.Home ? -1 : 1 : 0;
        if (direction != 0 && Animate) resizingFrom = Height;
    }
    void EndNavigation()
    {
        if (!Animate || showing || !IsVisible) { Fit(); return; }
        if (direction != 0)
        {
            Enter(layout, 22 * direction, 0, 265);
            for (int i = 0; i < Math.Min(5, list.Children.Count); i++)
                Enter((FrameworkElement)list.Children[i], 0, 6, 215, i * 19);
        }
        if (resizingFrom == null && Math.Abs(Height - MeasureHeight()) >= 8) resizingFrom = Height;
        if (resizingFrom != null) _ = ResizeSmoothly(generation);
        else Fit();
    }
    async Task ResizeSmoothly(int ticket)
    {
        var from = resizingFrom!.Value;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        if (generation != ticket) return;
        var to = MeasureHeight();
        await Frames(frame, 235, t =>
        {
            if (generation == ticket && IsVisible && !closing) PlaceWindow(from + (to - from) * Smooth(t));
        });
        if (ticket != generation) return;
        resizingFrom = null; Fit();
    }
    void OpenMotion()
    {
        if (!Animate) return;
        var work = Win.Display(anchor).Item1.Work;
        bool bottom = anchor.Y >= work.Center.Y;
        Enter(layout, 0, bottom ? 21 : -21, 285);
        frame.BeginAnimation(OpacityProperty, Slide(.3, 1, 215));
        if (page == Page.Home)
        {
            for (int n = 0; n < list.Children.Count && n < 5; n++)
                Enter((FrameworkElement)list.Children[n], 0, bottom ? 10 : -10, 255, 15 * n);
        }
        resizingFrom = Math.Max(95, Height - Math.Min(44, Height * .12));
        PlaceWindow(resizingFrom.Value);
        _ = ResizeSmoothly(generation);
    }
}

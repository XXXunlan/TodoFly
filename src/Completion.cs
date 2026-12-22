using System.Windows.Media.Animation;
namespace TodoFly;

internal partial class Flyout
{
    readonly HashSet<string> completing = new();
    static bool Animate => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    static double Clamp(double t) => Math.Clamp(t, 0, 1);
    static double Smooth(double t) => t * t * (3 - 2 * t);
    static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);
    static Pen RoundPen(Brush brush, double width) => new(brush, width)
    { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    // Draw the two segments by distance, so the pen moves continuously around the corner.
    sealed class Mark(Brush priority, Brush finish, Brush tint, Brush[] flecks) : FrameworkElement
    {
        double phase;
        bool hover;
        public void Paint(double value) { phase = value; InvalidateVisual(); }
        public void Hover(bool value) { hover = value; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            double t = phase;
            double press = Math.Sin(Math.PI * Clamp(t / 120));
            double bounce = Math.Sin(Math.PI * Clamp((t - 90) / 185));
            double radius = 9 - .95 * press + 1.45 * bounce;
            double fill = EaseOut(Clamp((t - 52) / 142));
            dc.DrawEllipse(tint, RoundPen(priority, 1.45), c, radius, radius);
            if (fill > 0)
            {
                dc.PushOpacity(Clamp(fill * 2));
                dc.DrawEllipse(finish, null, c, (radius + .84) * fill, (radius + .84) * fill);
                dc.Pop();
            }
            double length = t == 0 && hover ? 1 : Smooth(Clamp((t - 100) / 186));
            if (length > 0)
            {
                var pen = RoundPen(fill > 0 ? Brushes.White : priority, fill > 0 ? 2 : 1.5);
                var a = new Point(c.X - 4.5, c.Y - .35);
                var b = new Point(c.X - 1.3, c.Y + 2.8);
                var end = new Point(c.X + 4.9, c.Y - 3.3);
                dc.DrawLine(pen, a, a + (b - a) * Clamp(length * 3));
                if (length > 1d / 3) dc.DrawLine(pen, b, b + (end - b) * ((length * 3 - 1) / 2));
            }
            if (t <= 129 || t >= 534) return;
            // Short curved paper strokes, with slightly different timings and gravity.
            for (int i = 0; i < 7; i++)
            {
                double u = Clamp((t - 130 - (i % 3) * 14) / (320 + 15 * (i % 4)));
                if (u <= 0 || u >= 1) continue;
                double a = i * .898 - 1.35;
                var dir = new Vector(Math.Cos(a), Math.Sin(a));
                var p = c + dir * (10 + (7 + (i % 3) * 1.9) * EaseOut(u)) + new Vector(-u, 5 * u * u);
                dc.PushOpacity(1 - Smooth(Clamp((u - .38) / .62)));
                var color = flecks[i % flecks.Length];
                if (i % 3 == 0) dc.DrawEllipse(color, null, p, 1.35, 1.35);
                else
                {
                    var spin = a + (i % 2 == 0 ? 1 : -1) * u * 1.5;
                    dc.DrawLine(RoundPen(color, 1.85), p, p + new Vector(Math.Cos(spin), Math.Sin(spin)) * (3.8 * Math.Sin(Math.PI * u)));
                }
                dc.Pop();
            }
        }
    }

    sealed record Tile(FrameworkElement Row, Mark Mark, FrameworkElement Body, FrameworkElement Strike,
        FrameworkElement Highlight, FrameworkElement Group, FrameworkElement? Action = null)
    {
        public void Draw(double t)
        {
            Mark.Paint(t);
            var amount = Smooth(Clamp((t - 170) / 235));
            Strike.RenderTransform = new ScaleTransform(amount, 1);
            Strike.Opacity = amount == 0 ? 0 : .85;
            Body.Opacity = 1 - .44 * amount;
            if (Action != null) Action.Opacity = 1 - .44 * amount;
            Body.RenderTransform = new TranslateTransform(2.4 * Math.Sin(Math.PI * Clamp((t - 90) / 320)), 0);
            Highlight.Opacity = Math.Sin(Math.PI * Clamp(t / 560));
        }
    }
    static async Task Frames(FrameworkElement owner, int ms, Action<double> paint)
    {
        if (!Animate) { paint(1); return; }
        var watch = Stopwatch.StartNew();
        void Frame(object? sender, EventArgs e)
        {
            if (owner.IsVisible) paint(Clamp(watch.Elapsed.TotalMilliseconds / ms));
        }
        CompositionTarget.Rendering += Frame;
        // Resolve even if the window gets hidden and WPF stops producing frames.
        try { await Task.Delay(ms); }
        finally { CompositionTarget.Rendering -= Frame; }
        paint(1);
    }
    async Task Fold(Tile tile)
    {
        if (!tile.Row.IsVisible || closing || page != Page.Home) return;
        var stack = (StackPanel)tile.Row.Parent;
        bool last = stack.Children.Cast<UIElement>().Count(x => x.Visibility != Visibility.Collapsed) == 1;
        var target = last ? tile.Group : tile.Row;
        double from = target.ActualHeight;
        bool empty = rows.Count == 0 && completing.Count == 1;
        target.BeginAnimation(OpacityProperty, null);
        target.Opacity = 1;
        target.ClipToBounds = true;
        await Frames(target, 245, t =>
        {
            double progress = Smooth(t);
            target.Opacity = 1 - EaseOut(t);
            target.RenderTransform = new TranslateTransform(0, -4 * progress);
            if (!empty)
            {
                target.Height = from * (1 - progress);
                if (target.IsVisible && page == Page.Home && !closing) Fit();
            }
        });
        target.Visibility = Visibility.Collapsed;
    }

    async Task Complete(Row row, Tile tile)
    {
        var item = row.Item;
        if (!api.Connected || HasClose(item.Id)) return;
        completing.Add(item.Id);
        var originalApi = api;
        tile.Row.IsHitTestVisible = false;
        alert = info = "";
        Status();
        var mark = Frames(tile.Row, 530, t => tile.Draw(530 * t));
        await mark;
        try
        {
            if (api != originalApi || api.Data.Items.GetValueOrDefault(item.Id) != item)
            {
                alert = "任务已变更，请刷新核对";
                return;
            }
            var intent = new CloseIntent(item, DateTime.UtcNow.AddMilliseconds(UndoMilliseconds), Guid.NewGuid().ToString());
            undo.Add(intent);
            if (!SaveQueue()) { undo.Remove(intent); return; }
            _ = SendWhenDue(intent);
            Recount();
            await Fold(tile);
            info = "已完成任务";
        }
        catch (Exception ex)
        {
            alert = ex is ApiFailure ? ex.Message : "完成状态未确认，请刷新核对";
            if (tile.Row.IsVisible) await Frames(tile.Row, 175, t => tile.Draw(430 * (1 - t)));
        }
        finally
        {
            completing.Remove(item.Id);

            if (IsVisible && !closing && page == Page.Home && completing.Count == 0) Home(true);
            Status();
        }
    }
}

namespace TodoFly;

internal static class AgendaDates
{
    public static char Weekday(DateTime d) => "日一二三四五六"[(int)d.DayOfWeek];
    public static DateTime Sunday(DateTime d)
    {
        int days = (7 - (int)d.DayOfWeek) % 7;
        return d.Date.AddDays(Math.Min(days, (DateTime.MaxValue.Date - d.Date).Days));
    }
    public static DateTime MonthEnd(DateTime d) => new(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));

    // Non-negative keys are offsets from today, so priority sorting stays inside each date section.
    public static int Key(DateGrouping mode, DateTime today, DateTime? local, int group)
    {
        if (local == null) return int.MaxValue;
        if (group == 0) return -1;
        var date = local.Value.Date;
        int offset = (date - today).Days;
        return mode switch
        {
            DateGrouping.Week => Math.Max(0, offset - ((int)date.DayOfWeek + 6) % 7),
            DateGrouping.Month => Math.Max(0, offset - date.Day + 1),
            DateGrouping.Day => offset,
            _ => offset <= 1 ? offset : offset <= 7 ? 2 : 8 + (offset - 8) / 7 * 7
        };
    }

    internal static string Span(DateTime first, DateTime last, DateTime today)
    {
        string Short(DateTime d) => d.ToString(d.Year == today.Year ? "M月d日" : "yyyy年M月d日", CultureInfo.InvariantCulture);
        if (first == last) return Short(first);
        var end = last.ToString(first.Year != last.Year ? "yyyy年M月d日" : first.Month != last.Month ? "M月d日" : "d日", CultureInfo.InvariantCulture);
        return $"{Short(first)} 至 {end}";
    }

    public static (string Title, int Icon) Heading(DateGrouping mode, DateTime today, DateTime through, int key)
    {
        if (key == int.MaxValue) return ("无日期", 4);
        if (key < 0) return ("已逾期", 0);
        var start = today.AddDays(key);
        string Short(DateTime d) => d.ToString(d.Year == today.Year ? "M月d日" : "yyyy年M月d日", CultureInfo.InvariantCulture);
        if (mode == DateGrouping.Week)
        {
            var end = Sunday(start);
            if (end > through) end = through;
            return (key == 0 ? "本周" : key <= 7 ? "下周" : Span(start, end, today), 3);
        }
        if (mode == DateGrouping.Month)
            return (start.ToString(start.Year == today.Year ? "M月" : "yyyy年M月", CultureInfo.InvariantCulture), 3);
        if (key == 0) return ("今天", 1);
        if (key == 1) return ("明天", 2);
        if (mode == DateGrouping.Day) return ($"周{Weekday(start)}  {Short(start)}", 3);
        if (key == 2)
        {
            int n = (through - today).Days;
            return (n >= 7 ? "未来七天" : $"未来 {n} 天", 3);
        }
        var last = start.AddDays(Math.Min(6, (through - start).Days));
        return (Span(start, last, today), 3);
    }

    public static DateTime Extend(DateGrouping mode, DateTime today, DateTime next)
    {
        // Jump straight to the first nonempty period after the current boundary.
        if (mode == DateGrouping.Month) return MonthEnd(next);
        if (mode == DateGrouping.Recent)
        {
            int offset = (next - today).Days;
            return next.AddDays(Math.Min((7 - offset % 7) % 7, (DateTime.MaxValue.Date - next).Days));
        }
        return Sunday(next);
    }
}

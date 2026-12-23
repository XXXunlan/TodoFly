namespace TodoFly;

internal enum BadgeScope { TodayAndOverdue, Today, Panel, Dated, All }

internal static class TrayCount
{
    internal static string Name(BadgeScope scope) => scope switch
    {
        BadgeScope.Today => "仅今天",
        BadgeScope.Panel => "当前面板",
        BadgeScope.Dated => "全部有日期任务",
        BadgeScope.All => "全部未完成任务",
        _ => "今天及逾期"
    };

    // Panel rows already exclude pending completions. Account totals bypass all view filters.
    internal static int Calculate(BadgeScope scope, List<Row> panel, Snapshot data,
        IReadOnlySet<string> pending, DateTime now) => scope switch
    {
        BadgeScope.Today => panel.Count(r => r.Date?.Date == now.Date),
        BadgeScope.Panel => panel.Count,
        BadgeScope.Dated => data.Items.Values.Count(i => !pending.Contains(i.Id) && i.Local() != null),
        BadgeScope.All => data.Items.Count - pending.Count(data.Items.ContainsKey),
        _ => panel.Count(r => r.Group <= 1)
    };
}

internal enum DateGrouping { Recent, Week, Day, Month }
internal enum RangeEnd { Days, Sunday, NextSunday, Month }

internal record Prefs(int Interval = 60, int Theme = 0, int Days = 7, int Sort = 0, int Min = 1,
    string Project = "", bool Undated = false, string Hotkey = "Ctrl+Alt+J", bool Glass = true, bool Count = true,
    bool AutoDates = true, BadgeScope Scope = BadgeScope.TodayAndOverdue, string[]? DisabledPlugins = null,
    RangeEnd Until = RangeEnd.Days, DateGrouping Grouping = DateGrouping.Recent, bool ShowProject = false, bool EditContent = true)
{
    internal const int AllDates = 36500;
    internal DateTime Through(DateTime today) => Until switch
    {
        RangeEnd.Sunday => AgendaDates.Sunday(today),
        RangeEnd.NextSunday => AgendaDates.Sunday(today).AddDays(7),
        RangeEnd.Month => AgendaDates.MonthEnd(today),
        _ => Days >= AllDates ? DateTime.MaxValue.Date : today.Date.AddDays(Math.Max(0, Days))
    };

    public bool IsPluginEnabled(string id)
        => DisabledPlugins == null || !DisabledPlugins.Contains(id, StringComparer.OrdinalIgnoreCase);

    public HashSet<string> DisabledPluginSet()
        => new(DisabledPlugins ?? [], StringComparer.OrdinalIgnoreCase);

    public Prefs WithPluginEnabled(string id, bool enabled)
    {
        var set = DisabledPluginSet();
        if (enabled) set.Remove(id);
        else set.Add(id);
        var next = set.Count == 0 ? null : set.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        return this with { DisabledPlugins = next };
    }

    public static Prefs Load()
    {
        try { return JsonSerializer.Deserialize<Prefs>(Vault.Read("prefs.dat")) ?? new(); }
        catch { return new(); }
    }
    public void Save() => Vault.Save("prefs.dat", JsonSerializer.SerializeToUtf8Bytes(this));
}

internal record Entry(string Id, string Title, string Project, int Priority, string? Due = null,
    string Details = "", string? Rule = null, string? Language = null, string? Zone = null, string? Deadline = null,
    DateTime? Created = null)
{
    public DateTime? Local()
    {
        var raw = Due ?? Deadline;
        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value)) return null;
        if (value.Kind == DateTimeKind.Utc) return value.ToLocalTime();
        if (value.Kind == DateTimeKind.Unspecified && Timed && !string.IsNullOrEmpty(Zone)
            && TimeZoneInfo.TryFindSystemTimeZoneById(Zone, out var tz) && !tz.IsInvalidTime(value))
            return TimeZoneInfo.ConvertTime(value, tz, TimeZoneInfo.Local);
        return value;
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Timed => Due?.Contains('T') == true;
    public Dictionary<string, object?> Edit(DateTime? local, bool timed, int priority, string? title = null, string? details = null)
    {
        var args = new Dictionary<string, object?> { { "id", Id } };
        if (title != null)
        {
            var cleanedTitle = title.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (cleanedTitle.Length == 0) throw new InvalidOperationException("任务标题不能为空。");
            if (cleanedTitle != Title) args["content"] = cleanedTitle;
        }
        if (details != null)
        {
            var cleanedDetails = details.Replace("\r\n", "\n").Replace('\r', '\n');
            var currentDetails = Details.Replace("\r\n", "\n").Replace('\r', '\n');
            if (cleanedDetails != currentDetails) args["description"] = cleanedDetails;
        }
        if (priority != Priority) args["priority"] = priority;
        if ((Due == null ? null : Local()) == local && timed == Timed) return args;
        if (local == null)
        {
            if (Rule != null) throw new InvalidOperationException("请在 Todoist 中取消重复规则。");
            args["due"] = null; return args;
        }
        var date = DateTime.SpecifyKind(local.Value, DateTimeKind.Unspecified);
        if (timed && TimeZoneInfo.Local.IsInvalidTime(date)) throw new InvalidOperationException("本地时区没有这个时刻。");
        var due = new Dictionary<string, object?>();
        var fixedTime = timed && !string.IsNullOrEmpty(Zone);
        due["date"] = fixedTime ? date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) :
            date.ToString(timed ? "yyyy-MM-dd'T'HH:mm:ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (fixedTime) due["timezone"] = Zone;
        if (Rule != null) { due["string"] = Rule; due["lang"] = Language; due["is_recurring"] = true; }
        args["due"] = due;
        return args;
    }
}
internal record Row(Entry Item, DateTime? Date, string Project, int Group)
{
    // The original urgency group drives tray counts even when several days share a card.
    public int Section { get; init; }

    public string Weekday => Date is DateTime value ? $"周{AgendaDates.Weekday(value)}" : "";
    public string When() => Date == null ? "无日期" : $"{Weekday}  {DateAndTime()}";
    public string DateAndTime()
    {
        if (Date == null) return "无日期";
        var date = Date.Value;
        var day = date.ToString(date.Year == DateTime.Today.Year ? "M月d日" : "yyyy年M月d日", CultureInfo.InvariantCulture);
        var time = Item.Timed ? date.ToString("HH:mm", CultureInfo.InvariantCulture) : Item.Due == null ? "截止" : "全天";
        return $"{day}   {time}";
    }
}

internal record Snapshot
{
    public string Cursor { get; init; } = "*";
    public string Owner { get; init; } = "";
    public DateTime Updated { get; init; }
    public int Schema { get; init; }
    public Dictionary<string, string> Projects { get; init; } = new();
    public Dictionary<string, Entry> Items { get; init; } = new();
    // A manual removal of a date takes precedence over hints in an unchanged title.
    public Dictionary<string, string> DatedTitles { get; init; } = new();

    public List<Row> Rows(Prefs p, DateTime now) => Rows(p, now, p.Through(now), null, out _);

    public List<Row> Rows(Prefs p, DateTime now, DateTime through, IReadOnlySet<string>? pending, out DateTime? next)
    {
        next = null;
        var filtered = new List<Row>();
        foreach (var i in Items.Values)
        {
            if (i.Priority < p.Min || (p.Project != "" && i.Project != p.Project) || pending?.Contains(i.Id) == true) continue;
            var local = i.Local();
            if (local?.Date > through)
            {
                if (next == null || local.Value.Date < next) next = local.Value.Date;
                continue;
            }
            var days = (local?.Date - now.Date)?.Days;
            if (days == null && !p.Undated) continue;
            int group = days switch { null => 4, < 0 => 0, 0 when i.Timed && local < now => 0, 0 => 1, 1 => 2, _ => 3 };
            filtered.Add(new(i, local, Projects.GetValueOrDefault(i.Project, "收件箱"), group)
                { Section = AgendaDates.Key(p.Grouping, now.Date, local, group) });
        }
        var rows = filtered.OrderBy(r => r.Section);
        if (p.Sort == 1) rows = rows.ThenByDescending(r => r.Item.Priority);
        if (p.Sort == 2) rows = rows.ThenBy(r => r.Project);
        return rows.ThenBy(r => r.Item.Timed ? r.Date : r.Date?.Date.Add(TimeOnly.MaxValue.ToTimeSpan()))
            .ThenByDescending(r => r.Item.Priority).ThenBy(r => r.Item.Title).ToList();
    }

    static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
    static bool Yes(JsonElement e, string name) => Str(e, name) is "True" or "true" or "1";
    public Snapshot Apply(JsonElement root, string owner)
    {
        var cursor = Str(root, "sync_token");
        if (string.IsNullOrWhiteSpace(cursor)) throw new JsonException();
        bool fresh = Yes(root, "full_sync") || Cursor == "*";
        var next = new Snapshot
        {
            Cursor = cursor,
            Owner = owner,
            Schema = 2,
            Updated = DateTime.UtcNow,
            Projects = fresh ? new() : new(Projects),
            Items = fresh ? new() : new(Items),
            DatedTitles = new(DatedTitles)
        };
        if (fresh && (!root.TryGetProperty("items", out _) || !root.TryGetProperty("projects", out _))) throw new JsonException();
        var removed = new HashSet<string>();
        if (root.TryGetProperty("projects", out var projects))
            foreach (var e in projects.EnumerateArray())
            {
                var id = Str(e, "id") ?? throw new JsonException();
                if (Yes(e, "is_deleted") || Yes(e, "is_archived")) { next.Projects.Remove(id); removed.Add(id); }
                else next.Projects[id] = Yes(e, "inbox_project") || Yes(e, "is_inbox_project") ? "收件箱" : Str(e, "name") ?? throw new JsonException();
            }
        if (root.TryGetProperty("items", out var items))
            foreach (var e in items.EnumerateArray())
            {
                var id = Str(e, "id") ?? throw new JsonException();
                if (Yes(e, "checked") || Yes(e, "is_deleted") || Yes(e, "is_completed") || Yes(e, "is_archived")) { next.Items.Remove(id); continue; }
                e.TryGetProperty("due", out var due);
                e.TryGetProperty("deadline", out var deadline);
                next.Items[id] = new(id, Str(e, "content") ?? throw new JsonException(), Str(e, "project_id") ?? throw new JsonException(),
                    e.GetProperty("priority").GetInt32(), Str(due, "date"), Str(e, "description") ?? "",
                    Yes(due, "is_recurring") ? Str(due, "string") : null, Str(due, "lang"), Str(due, "timezone"), Str(deadline, "date"),
                    DateTimeOffset.TryParse(Str(e, "added_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var added) ? added.LocalDateTime : null);
                if (next.Items[id].Due != null || next.Items[id].Deadline != null)
                    next.DatedTitles[id] = next.Items[id].Title;
                else if (Items.TryGetValue(id, out var prior) && (prior.Due != null || prior.Deadline != null))
                    next.DatedTitles[id] = prior.Title;
            }
        if (removed.Count > 0) foreach (var i in next.Items.Values.Where(i => removed.Contains(i.Project)).ToArray()) next.Items.Remove(i.Id);
        foreach (var id in next.DatedTitles.Keys.Where(id => !next.Items.ContainsKey(id)).ToList()) next.DatedTitles.Remove(id);
        return next;
    }
}

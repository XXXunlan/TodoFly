using System.Net.Http;
using System.Net;
using System.Text.Json;
using System.Text;
using System.IO;
using TodoFly;
internal static partial class Tests
{
    sealed class Fake : HttpMessageHandler
    {
        public Queue<Func<HttpResponseMessage>> Responses = new();
        public List<string> Bodies = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content == null ? "" : WebUtility.UrlDecode(await request.Content.ReadAsStringAsync()));
            return Responses.Dequeue()();
        }
    }
    static async Task Offline()
    {
        var d = new DateTime(2026, 12, 13, 12, 0, 0);
        var snap = new Snapshot();
        void Add(string id, string? date, int p = 1, string project = "a") => snap.Items[id] = new(id, id, project, p, date);
        Add("late", "2026-12-12"); Add("todaylate", "2026-12-13T10:00:00");
        Add("all", "2026-12-13", 4); Add("two", "2026-12-13T14:00:00"); Add("one", "2026-12-13T13:00:00", 2);
        Add("tom", "2026-12-14", 3, "b"); Add("last", "2026-12-20"); Add("far", "2026-12-21"); Add("none", null);
        List<Row> Rows(Prefs? p = null) => snap.Rows(p ?? new(), d);
        Check(string.Join(",", Rows().Select(r => r.Item.Id)) == "late,todaylate,one,two,all,tom,last", "group and deadline order");
        Check(Rows().Count(x => x.Group == 0) == 2, "time overdue");
        Check(snap.Rows(new(), d.Date.AddDays(1)).Count(x => x.Group == 0) == 5, "midnight rollover");
        Check(Rows(new(Days: 0)).Count == 5 && Rows(new(Undated: true)).Last().Group == 4, "scope and undated");
        Check(Rows(new(Sort: 1)).First(r => r.Group == 1).Item.Id == "all", "priority sorting");
        Check(Rows(new(Project: "b", Min: 3)).Single().Item.Id == "tom", "project & priority filters");
        var oldPrefs = JsonSerializer.Deserialize<Prefs>("""{"Count":false,"Days":3}""")!;
        Check(oldPrefs.Scope == BadgeScope.TodayAndOverdue && !oldPrefs.Count && oldPrefs.Days == 3 && oldPrefs.EditContent, "legacy tray preferences");
        Check(oldPrefs.Grouping == DateGrouping.Recent && oldPrefs.Until == RangeEnd.Days && !oldPrefs.ShowProject, "legacy range preferences");
        var weeks = new Prefs(Until: RangeEnd.Sunday, Grouping: DateGrouping.Week);
        Check(weeks.Through(d) == d.Date && Rows(weeks).Count == 5, "Sunday includes today but not next Monday");
        var wed = new DateTime(2026, 12, 23);
        Check(weeks.Through(wed) == new DateTime(2026, 12, 27) &&
            (weeks with { Until = RangeEnd.NextSunday }).Through(wed) == new DateTime(2027, 1, 3), "Sunday cutoffs span the new year");
        Check((weeks with { Until = RangeEnd.Month }).Through(new DateTime(2028, 2, 1)) == new DateTime(2028, 2, 29), "leap month cutoff");
        var weekRows = Rows(weeks with { Until = RangeEnd.Days, Days = 16, Sort = 1 });
        Check(weekRows.Where(r => r.Item.Id is "tom" or "last").All(r => r.Section == 1) &&
            weekRows.Last().Section == 8, "Monday through Sunday share one card, next Monday starts another");
        Check(weekRows.Count(r => r.Group <= 1) == 5 && weekRows.Count(r => r.Section < 0) == 2, "week grouping preserves badge and overdue semantics");
        Check(Rows(new(Grouping: DateGrouping.Day)).Select(r => r.Section).Distinct().Count() == 4, "daily groups preserve overdue");
        Check(Rows(new(Grouping: DateGrouping.Month)).Select(r => r.Section).Distinct().Count() == 2, "monthly groups");
        Check(Rows().Single(r => r.Item.Id == "tom").When().StartsWith("周一") && Rows().First().When().StartsWith("周六"), "weekday precedes scheduled and overdue dates");
        foreach (int frame in new[] { 8, 16, 33, 60 })
        {
            var edge = new AgendaPull();
            edge.Push(120, 0, true);
            double peak = 0;
            for (int ms = 0; ms <= 800; ms += frame)
            {
                if (edge.Step(ms)) throw new Exception("single notch unlocked");
                peak = Math.Max(peak, edge.Distance);
            }
            Check(!edge.Active && edge.Distance == 0 && peak is > 10 and < 23, $"single notch settles at {frame} ms/frame");
            bool unlocked = false;
            for (int ms = 1000, n = 0; ms <= 1700 && !unlocked; ms += frame)
            {
                while (n < 12 && ms >= 1000 + n * 19) { edge.Push(30, ms, true); n++; }
                unlocked = edge.Step(ms);
            }
            Check(unlocked && edge.Distance is >= 36 and < 50, $"precision gesture crosses threshold at {frame} ms/frame");
            edge.Reset();
            edge.Push(960, 2000, false);
            Check(!edge.Armed && !edge.Step(2080) && edge.Distance < 18, $"final boundary resists without unlocking at {frame} ms/frame");
        }
        var first = snap.Rows(new(Project: "a"), d, d.Date, new HashSet<string> { "last" }, out var next);
        Check(first.Count == 5 && next == d.Date.AddDays(8), "next date skips empty days, other projects and pending closes");
        Check(AgendaDates.Extend(DateGrouping.Week, wed, wed.AddDays(8)) == new DateTime(2027, 1, 3), "extension includes next nonempty week");
        Check(AgendaDates.Extend(DateGrouping.Month, wed, new DateTime(2027, 2, 13)) == new DateTime(2027, 2, 28), "extension through month end");
        Check(Rows(new(Days: 25)).Count == 8 && Rows(new(Days: Prefs.AllDates, Undated: true)).Count == 9, "custom and unlimited ranges");
        int Count(BadgeScope scope, Prefs? p = null, params string[] hidden) =>
            TrayCount.Calculate(scope, Rows(p).Where(r => !hidden.Contains(r.Item.Id)).ToList(), snap, hidden.ToHashSet(), d);
        Check(Count(BadgeScope.TodayAndOverdue) == 5 && Count(BadgeScope.Today) == 4, "today includes elapsed times but excludes previous days");
        Check(Count(BadgeScope.Today, new(Min: 4)) == 1 && Count(BadgeScope.TodayAndOverdue, new(Project: "b")) == 0, "day counts respect filters");
        Check(Count(BadgeScope.Panel) == 7 && Count(BadgeScope.Panel, new(Undated: true)) == 8, "panel follows undated switch");
        Check(Count(BadgeScope.Dated, new(Project: "b")) == 8 && Count(BadgeScope.All, new(Min: 4)) == 9, "account counts ignore filters");
        Check(Count(BadgeScope.All, null, "far", "none", "removed") == 7 && Count(BadgeScope.Dated, null, "far", "none") == 7, "pending completions excluded once");
        var nextDay = d.Date.AddDays(1);
        Check(TrayCount.Calculate(BadgeScope.Today, snap.Rows(new(), nextDay), snap, new HashSet<string>(), nextDay) == 1, "today rolls at midnight");
        var utc = new Entry("id", "subject", "p", 2, "2026-12-13T19:30:00.000000Z", Zone: "Europe/Paris");
        Check(utc.Local() == new DateTime(2026, 12, 13, 19, 30, 0, DateTimeKind.Utc).ToLocalTime(), "UTC to local across dates");
        Check(utc.Edit(utc.Local(), true, 4).Count == 2, "priority edit leaves due untouched");
        var recurring = utc with { Rule = "every day", Language = "en" };
        var due = (Dictionary<string, object?>)recurring.Edit(d, true, 2)["due"]!;
        Check(due["string"]?.ToString() == "every day" && due["date"]!.ToString()!.EndsWith("Z"), "fixed timezone and recurrence retained");
        Check(utc.Edit(null, false, 2)["due"] == null, "clear date");
        var titled = new Entry("t1", "原标题", "p", 2, Details: "第一行\n第二行");
        Check(titled.Edit(null, false, 2, " 原标题 ", "第一行\r\n第二行").Count == 1, "unchanged title and CRLF details produce no update");
        var renameOnly = titled.Edit(null, false, 2, "新标题\r\n副标题", "第一行\n第二行");
        Check(renameOnly.Count == 2 && renameOnly["content"]?.ToString() == "新标题 副标题", "title edit only sends content");
        var notesOnly = titled.Edit(null, false, 2, "原标题", "第一行\r\n第二行\r\n补充");
        Check(notesOnly.Count == 2 && notesOnly["description"]?.ToString() == "第一行\n第二行\n补充", "details edit normalizes CRLF to LF");
        bool emptyTitleThrew = false;
        try { titled.Edit(null, false, 2, "   ", "备注"); } catch (InvalidOperationException) { emptyTitleThrew = true; }
        Check(emptyTitleThrew, "reject blank task title");
        int placements = 0;
        foreach (double s in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5 })
            foreach (int x in new[] { -2800, 0, 1600 })
            {
                var work = new Win.Box(x, -120, x + 1600, 880);
                int w = (int)(394 * s), h = Math.Min((int)(650 * s), 940);
                foreach (var pt in new[] { new Win.Pt(x, -130), new(x + 1600, 890), new(x - 20, 300), new(x + 1610, 450) })
                {
                    var p = Win.Place(work, pt, w, h, 10);
                    if (!work.Has(p) || !work.Has(new(p.X + w, p.Y + h))) throw new Exception("edge overflow");
                    placements++;
                }
            }
        Check(placements == 72, "72 DPI, monitor offset and edge combinations");
        Vault.Home = Path.Combine(Path.GetFullPath("artifacts"), "mock-" + Guid.NewGuid());
        var secret = Guid.NewGuid().ToString();
        var fake = new Fake();
        var client = new HttpClient(fake) { BaseAddress = Web.Client.BaseAddress };
        var api = new Sync(secret, client);
        void Json(string body) => fake.Responses.Enqueue(() => new(HttpStatusCode.OK) { Content = new StringContent(body) });
        Json("""{"full_sync":true,"sync_token":"a","projects":[{"id":"p","name":"Example"}],"items":[{"id":"i","project_id":"p","priority":2,"content":"privateSubject"}]}""");
        await api.Pull();
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Vault.FileFor("cache.dat"))).Contains("privateSubject"), "protected cache");
        Check(new Sync("different", client).Data.Items.Count == 0, "cache account separation");
        fake.Responses.Enqueue(() => throw new HttpRequestException());
        Json("""{"sync_token":"b","items":[{"id":"i","checked":true}]}""");
        await api.Pull();
        Check(api.Data.Items.Count == 0 && api.Data.Projects.Count == 1 && fake.Bodies[1] == fake.Bodies[2] && fake.Bodies[1].Contains("sync_token=a"), "network retry and incremental completion");
        Json("""{"sync_token":"b2","items":[{"id":"rec","project_id":"p","priority":2,"content":"repeatTask","due":{"date":"2026-12-24","is_recurring":true,"string":"every day"}}]}""");
        await api.Pull();
        Check(api.Data.Items.ContainsKey("rec"), "recurring task synced");
        fake.Responses.Enqueue(() =>
        {
            var body = fake.Bodies.Last();
            using var cmd = JsonDocument.Parse(body.Split("commands=")[1]);
            var uuid = cmd.RootElement[0].GetProperty("uuid").GetString()!;
            var json = JsonSerializer.Serialize(new { sync_token = "b3", sync_status = new Dictionary<string, string> { { uuid, "ok" } }, items = Array.Empty<object>() });
            return new(HttpStatusCode.OK) { Content = new StringContent(json) };
        });
        await api.Pull("item_delete", new() { { "id", "rec" } });
        Check(!api.Data.Items.ContainsKey("rec") && fake.Bodies.Last().Contains("item_delete"), "item_delete removes task including recurring");
        var before = api.Data;
        Json("""{"sync_token":"bad","items":[{"id":"i"}]}""");
        try { await api.Pull(); } catch (JsonException) { }
        Check(api.Data == before, "malformed delta retains previous snapshot");
        Json("""{"sync_token":"c","sync_status":{}}""");
        try { await api.Pull("item_close", new() { { "id", "i" } }); } catch (ApiFailure) { }
        Check(api.Data == before, "reject command without confirmation");
        fake.Responses.Enqueue(() => throw new HttpRequestException());
        int sent = fake.Bodies.Count;
        try { await api.Add("example"); } catch (ApiFailure) { }
        Check(fake.Bodies.Count == sent + 1, "never replay an uncertain quick add");
        fake.Responses.Enqueue(() => new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromSeconds(70)) } });
        try { await api.Pull(); } catch (ApiFailure) { }
        sent = fake.Bodies.Count;
        try { await api.Pull(); } catch (ApiFailure) { }
        Check(fake.Bodies.Count == sent && api.Resume > DateTime.UtcNow.AddSeconds(65) && api.Data == before, "429 Retry-After and offline fallback");
    }
}

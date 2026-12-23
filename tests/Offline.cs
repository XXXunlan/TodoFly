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
        Check(oldPrefs.Scope == BadgeScope.TodayAndOverdue && !oldPrefs.Count && oldPrefs.Days == 3, "legacy tray preferences");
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

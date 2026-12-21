using TodoFly;
using System.Text.Json;
using System.Net;
using System.Net.Http;
using System.IO;
internal static partial class Tests
{
    static async Task Dates()
    {
        DateTime now = new(2026, 12, 16, 13, 0, 0);
        Entry Make(string title) => new("one", title, "p", 2, Created: now);
        DateHints? Read(string text) => DateHints.From(Make(text), now);
        foreach (var title in new[] { "12.17", "交作业12.17", "12/17 交作业", "完成 12-17", "12月17日 开会", "１２．１７ 研讨会", "明天开会", "本周四讨论" })
        {
            Check(Read(title) == new DateHints(new DateTime(2026, 12, 17), false), "date " + title);
        }
        foreach (var title in new[] { "12.17 20:00", "12月17号晚上8点", "明晚八点", "明天 8:00 pm", "12/17 晚上 8 点", "2026-12-17 20:00" })
        {
            Check(Read(title) == new DateHints(new DateTime(2026, 12, 17, 20, 0, 0), true), "time " + title);
        }
        Check(Read("1.2 下午三点半")?.Date == new DateTime(2027, 1, 2, 15, 30, 0), "cross-year date");
        Check(Read("下周一 09:05")?.Date == new DateTime(2026, 12, 21, 9, 5, 0), "next week");
        foreach (var title in new[]{"v12.17","升级 1.2.3","更新版本 12.17","https://example.org/12.17","付 12.17 元",
            "12.17-12.19 出差","开会 12.17 或 12.18","12月32日","2.30","12.17 29:00","每周三","192.168.1.2",
            "第 12.17 题","12.17 9:00 19:00","完成报告","12.17 14:72","12.17 10:00-11:00","12.17%","12.17 上午"})
        {
            Check(Read(title) == null, "skip " + title);
        }
        Check(DateHints.From(Make("12.17") with { Due = "2027-01-01" }, now) == null, "protect scheduled task");
        Check(DateHints.From(Make("12.17") with { Deadline = "2027-01-01" }, now) == null, "protect deadline");
        Check(DateHints.From(Make("明天") with { Created = now.AddDays(-10) }, now) == null, "skip stale relative date");
        Vault.Home = Path.Combine(Path.GetFullPath("artifacts"), "mock-" + Guid.NewGuid());
        var fake = new Fake();
        var client = new HttpClient(fake) { BaseAddress = Web.Client.BaseAddress };
        var key = Guid.NewGuid().ToString();
        var api = new Sync(key, client);
        fake.Responses.Enqueue(() => new(HttpStatusCode.OK) { Content = new StringContent("""{"items":[{"id":"one","content":"12.17 20:00 写报告","project_id":"p","priority":2,"added_at":"2026-12-16T00:00:00Z"}],"projects":[],"sync_token":"a"}""") });
        await api.Pull();
        fake.Responses.Enqueue(() =>
        {
            var body = fake.Bodies.Last();
            using var json = JsonDocument.Parse(body.Split("commands=")[1]);
            var change = json.RootElement[0]; var args = change.GetProperty("args");
            Check(change.GetProperty("type").GetString() == "item_update" && args.GetProperty("due").GetProperty("date").GetString() == "2026-12-17T20:00:00" &&
                !args.TryGetProperty("content", out _) && !args.TryGetProperty("priority", out _), "only write due");
            string uuid = change.GetProperty("uuid").GetString()!;
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"sync_status":{"UUID":"ok"},"items":[{"id":"one","content":"12.17 20:00 写报告","project_id":"p","priority":2,"due":{"date":"2026-12-17T20:00:00"}}],"sync_token":"b"}""".Replace("UUID", uuid)) };
        });
        Check(await api.FillDates(_ => true) == 0, "skip pending close");
        Check(await api.FillDates(_ => false) == 1 && api.Data.Items["one"].Timed, "sync fills date");
        fake.Responses.Enqueue(() => new(HttpStatusCode.OK) { Content = new StringContent("""{"items":[{"id":"one","content":"12.17 20:00 写报告","project_id":"p","priority":2,"due":null}],"sync_token":"c"}""") });
        await api.Pull();
        Check(await new Sync(key, client).FillDates(_ => false) == 0 && fake.Bodies.Count == 3, "respect removed dates after restart");
    }
}

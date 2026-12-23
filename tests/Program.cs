using TodoFly;
using System.Net.Http;
using System.Text.Json;

internal static partial class Tests
{
    static int passed;
    static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("PASS " + label); passed++;
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--check-dates"))
            {
                var token = Vault.Token();
                if (string.IsNullOrEmpty(token)) throw new Exception("No connected account");
                var saved = Vault.Home;
                Vault.Home = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TodoFly-Check-" + Guid.NewGuid());
                var api = new Sync(token);
                try { api.Pull().GetAwaiter().GetResult(); }
                finally
                {
                    if (System.IO.File.Exists(Vault.FileFor("cache.dat"))) System.IO.File.Delete(Vault.FileFor("cache.dat"));
                    if (System.IO.Directory.Exists(Vault.Home)) System.IO.Directory.Delete(Vault.Home);
                    Vault.Home = saved;
                }
                var data = api.Data;
                var none = data.Items.Values.Where(i => i.Due == null && i.Deadline == null).ToArray();
                Console.WriteLine($"Undated: {none.Length}");
                foreach (var item in data.Items.Values)
                {
                    var hint = DateHints.From(item with { Due = null, Deadline = null }, DateTime.Now);
                    if (hint != null) Console.WriteLine($"{Vault.Key(item.Id)[..8]} detected {hint.Date:yyyy-MM-dd HH:mm} current {item.Due ?? item.Deadline ?? "unscheduled"}");
                }
                return 0;
            }
            if (args.Contains("--check-release"))
            {
                var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TodoFly-LiveCheck-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var res = ThuLink.DownloadAndInstallAsync(
                        new ThuLinkOptions("abcdefghijklmnopabcdefghijklmnop", false, null),
                        msg => Console.WriteLine(msg),
                        localAppData: System.IO.Path.Combine(tmp, "local"),
                        pluginsRoot: System.IO.Path.Combine(tmp, "plugins"),
                        registerInRegistry: false).GetAwaiter().GetResult();
                    Console.WriteLine($"LIVE_CHECK_OK plugin={res.PluginVersion} host={res.HostVersion}");
                    return 0;
                }
                finally { try { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); } catch { } }
            }
            if (args.Contains("--icon")) return ExportIcon();
            if (args.Contains("--shell")) return Shell();
            if (args.Contains("--ui-plugins")) return PluginUI();
            if (args.Contains("--ui")) return UI();
            if (args.Contains("--live")) Live(args.Contains("--write")).GetAwaiter().GetResult();
            else { Offline().GetAwaiter().GetResult(); Dates().GetAwaiter().GetResult(); Plugins(); ThuLinkTests().GetAwaiter().GetResult(); }
            Console.WriteLine("Passed " + passed);
            return 0;
        }
        catch (Exception ex) { Console.WriteLine("FAILED " + ex.GetType().Name + " " + (ex is ApiFailure || ex.GetType() == typeof(Exception) ? ex.Message : "") + " " + ex.StackTrace); return 1; }
    }

    static async Task Live(bool write)
    {
        var api = new Sync(Vault.Token());
        Check(api.Connected, "local credential available");
        await api.Pull();
        Check(api.Data.Cursor != "*" && api.Data.Projects.Count > 0, "live sync & projects");
        Console.WriteLine($"Active {api.Data.Items.Count}, visible {api.Data.Rows(new(), DateTime.Now).Count}");
        Check(!api.CacheFailed && new Sync(Vault.Token()).Data.Cursor == api.Data.Cursor, "encrypted cache reload");
        await api.Pull();
        Check(api.Data.Items.Values.All(i => i.Due == null || i.Local() != null), "incremental sync + due formats");
        if (!write) return;
        var marker = "TodoFly 同步测试 " + Guid.NewGuid().ToString("N")[..8];
        var id = await api.Add(marker + " 明天 p2");
        Check(!api.Data.Items.ContainsKey(id) && !string.IsNullOrWhiteSpace(id), "Quick Add returned new ID");
        try
        {
            await api.Pull();
            if (!api.Data.Items.ContainsKey(id)) { await Task.Delay(2000); await api.Pull(); }
            var item = api.Data.Items[id];
            Check(item.Title.Contains(marker), "read back newly created task");
            Console.WriteLine("Date parsed " + (item.Local()?.Date == DateTime.Today.AddDays(1)) + ", p2 " + (item.Priority == 3));
            var date = DateTime.Today.AddDays(3).AddHours(14).AddMinutes(15);
            await api.Pull("item_update", item.Edit(date, true, 2));
            Console.WriteLine("Immediate update reflected " + (api.Data.Items[id].Local() == date));
            await api.Pull();
            var updated = api.Data.Items[id];
            Check(updated.Local() == date && updated.Priority == 2, "date, time and priority");
        }
        finally
        {
            await api.Pull("item_close", new() { { "id", id } });
            var verify = new Sync(Vault.Token(), Web.Client);
            await verify.Pull();
            Check(!verify.Data.Items.ContainsKey(id), "test task closed");
            using var req = new HttpRequestMessage(HttpMethod.Get, "tasks/" + Uri.EscapeDataString(id));
            req.Headers.Authorization = new("Bearer", Vault.Token());
            using var res = await Web.Client.SendAsync(req);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync());
            Check(res.IsSuccessStatusCode && doc.RootElement.GetProperty("checked").GetBoolean(), "remote read confirms completion");
        }
    }
}

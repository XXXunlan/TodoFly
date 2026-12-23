using System.Net.Http.Json;
namespace TodoFly;

internal class ApiFailure(string message) : Exception(message);
internal sealed class Sync
{
    readonly HttpClient client;
    readonly string token, owner;
    public Snapshot Data { get; private set; } = new();
    public bool Connected => token.Length > 0;
    public DateTime Resume { get; private set; }
    public bool CacheFailed { get; private set; }
    public Sync(string secret, HttpClient? http = null)
    {
        client = http ?? Web.Client; token = secret; owner = Vault.Key(token);
        if (!Connected) return;
        try
        {
            var old = JsonSerializer.Deserialize<Snapshot>(Vault.Read("cache.dat"));
            if (old?.Owner == owner) Data = old.Schema < 2 && http == null ? old with { Cursor = "*" } : old;
        }
        catch { /* A corrupt cache can be replaced from the server. */ }
    }

    async Task<JsonElement> Request(Func<HttpRequestMessage> create, bool retry)
    {
        if (DateTime.UtcNow < Resume) throw new ApiFailure($"请在 {Resume.ToLocalTime():HH:mm:ss} 后重试");
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var req = create();
                using var resp = await client.SendAsync(req).ConfigureAwait(false);
                int code = (int)resp.StatusCode;
                if (code == 429 || (code >= 500 && resp.Headers.RetryAfter != null))
                {
                    var h = resp.Headers.RetryAfter;
                    var delay = h?.Delta ?? (h?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromMinutes(1);
                    Resume = DateTime.UtcNow.AddSeconds(Math.Clamp(Math.Ceiling(delay.TotalSeconds), 1, 86400));
                    throw new ApiFailure($"服务繁忙，{Resume.ToLocalTime():HH:mm:ss} 后重试");
                }
                if (code >= 500) throw new HttpRequestException();
                if (!resp.IsSuccessStatusCode)
                {
                    var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (code is 401 || text.Contains("AUTH_INVALID_TOKEN")) throw new ApiFailure("授权失效，请在设置中重新连接");
                    if (code == 400 && text.Contains("SYNC_TOKEN", StringComparison.OrdinalIgnoreCase)) throw new ApiFailure("cursor");
                    throw new ApiFailure(code switch { 403 => "没有权限，请检查授权", 404 => "任务已变更，请刷新", _ => $"Todoist 未接受请求（{code}）" });
                }
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
                return doc.RootElement.Clone();
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                if (!retry || attempt >= 2) throw new ApiFailure("连接异常，请检查网络后刷新");
                await Task.Delay((1 << attempt) * 900 + Random.Shared.Next(200)).ConfigureAwait(false);
            }
        }
    }

    public async Task Pull(string? command = null, Dictionary<string, object?>? args = null, string? requestId = null)
    {
        var uuid = requestId ?? Guid.NewGuid().ToString();
        var fields = new Dictionary<string, string> { { "sync_token", Data.Cursor }, { "resource_types", "[\"items\",\"projects\"]" } };
        if (command != null) fields["commands"] = JsonSerializer.Serialize(new[] { new { type = command, uuid, args } });
        // Keep the same command UUID for transport retries. Only retry Quick Add by user action.
        Task<JsonElement> Send() => Request(() => Web.Post(token, "sync", new FormUrlEncodedContent(fields)), true);
        JsonElement root;
        try { root = await Send(); }
        catch (ApiFailure e) when (e.Message == "cursor" && Data.Cursor != "*")
        {
            fields["sync_token"] = "*"; root = await Send();
        }
        if (command != null && (!root.TryGetProperty("sync_status", out var status) || !status.TryGetProperty(uuid, out var result) || result.ToString() != "ok"))
            throw new ApiFailure("操作未确认，请刷新核对");
        var next = await Task.Run(() => Data.Apply(root, owner));
        if (command == "item_close" && args?["id"] is string id && Data.Items.TryGetValue(id, out var old) && old.Rule == null)
            next.Items.Remove(id);
        if (command == "item_delete" && args?["id"] is string deletedId)
            next.Items.Remove(deletedId);
        if (Data.Cursor != next.Cursor || CacheFailed || command != null || Data.Updated == default)
        {
            try { await Task.Run(() => Vault.Save("cache.dat", JsonSerializer.SerializeToUtf8Bytes(next))); CacheFailed = false; }
            catch { CacheFailed = true; }
        }
        Data = next;
    }

    public async Task<string> Add(string text)
    {
        var result = await Request(() => Web.Post(token, "tasks/quick", JsonContent.Create(new { text, auto_reminder = true })), false);
        return result.GetProperty("id").ToString();
    }

    public async Task<string?> FindPrivateProjectIdAsync(string name)
    {
        string? cursor = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int page = 0; page < 50; page++)
        {
            var path = "projects?limit=200" + (cursor == null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
            var root = await Request(() =>
            {
                var req = new HttpRequestMessage(HttpMethod.Get, path);
                req.Headers.Authorization = new("Bearer", token);
                return req;
            }, true).ConfigureAwait(false);
            var rows = root.ValueKind == JsonValueKind.Array
                ? root
                : root.TryGetProperty("results", out var r) && r.ValueKind == JsonValueKind.Array ? r : default;
            if (rows.ValueKind != JsonValueKind.Array) throw new ApiFailure("项目列表格式异常");
            foreach (var p in rows.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object) continue;
                var pname = p.TryGetProperty("name", out var n) ? n.GetString()?.Trim() : null;
                var shared = p.TryGetProperty("is_shared", out var sh) ? sh.ValueKind == JsonValueKind.True
                    : p.TryGetProperty("shared", out var sh2) && sh2.ValueKind == JsonValueKind.True;
                var archived = p.TryGetProperty("is_archived", out var ar) && ar.ValueKind == JsonValueKind.True;
                var deleted = p.TryGetProperty("is_deleted", out var dl) && dl.ValueKind == JsonValueKind.True;
                var inbox = (p.TryGetProperty("inbox_project", out var ib) && ib.ValueKind == JsonValueKind.True) ||
                    (p.TryGetProperty("is_inbox_project", out var ib2) && ib2.ValueKind == JsonValueKind.True);
                if (!shared && !archived && !deleted && !inbox && string.Equals(pname, name, StringComparison.Ordinal))
                {
                    var id = p.TryGetProperty("id", out var idEl) ? idEl.ToString() : "";
                    if (!string.IsNullOrEmpty(id)) return id;
                }
            }
            cursor = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("next_cursor", out var nc) && nc.ValueKind == JsonValueKind.String
                ? nc.GetString() : null;
            if (string.IsNullOrEmpty(cursor)) break;
            if (!seen.Add(cursor)) break;
        }
        return null;
    }

    public async Task<string> CreatePrivateProjectAsync(string name)
    {
        var data = await Request(() => Web.Post(token, "projects", JsonContent.Create(new { name })), false).ConfigureAwait(false);
        var id = data.TryGetProperty("id", out var idEl) ? idEl.ToString() : "";
        var shared = data.TryGetProperty("is_shared", out var sh) ? sh.ValueKind == JsonValueKind.True
            : data.TryGetProperty("shared", out var sh2) && sh2.ValueKind == JsonValueKind.True;
        if (string.IsNullOrEmpty(id) || shared) throw new ApiFailure("新建私人项目返回异常");
        return id;
    }
    public async Task<int> FillDates(Func<string, bool> excluded)
    {
        // Re-evaluate after each delta so remote edits and completed tasks win.
        int changed = 0;
        var candidates = Data.Items.Values.Where(x => x.Due == null && x.Deadline == null).ToArray();
        foreach (var item in candidates)
        {
            if (changed >= 10) break;
            if (excluded(item.Id) || Data.Items.GetValueOrDefault(item.Id) != item ||
                Data.DatedTitles.GetValueOrDefault(item.Id) == item.Title) continue;
            var hint = DateHints.From(item, DateTime.Now);
            if (hint == null) continue;
            var args = item.Edit(hint.Date, hint.Timed, item.Priority);
            await Pull("item_update", args);
            changed++;
        }
        return changed;
    }
}

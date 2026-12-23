using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using TodoFly;

internal static partial class Tests
{
    sealed class MockHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }

    static byte[] BuildZip(params (string Path, byte[] Data)[] entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, data) in entries)
            {
                var entry = zip.CreateEntry(path);
                using var s = entry.Open();
                s.Write(data, 0, data.Length);
            }
        }
        return ms.ToArray();
    }

    static string HexSha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    static async Task ThuLinkTests()
    {
        const string validId = "abcdefghijklmnopabcdefghijklmnop";
        Check(ThuLink.ParseLinkUri($"todofly://link?ext={validId}") == validId, "parse valid todofly link uri");
        Check(ThuLink.ParseLinkUri($"TODOFLY://LINK/?ext={validId}") == validId, "parse case-insensitive todofly link with slash");
        Check(ThuLink.ParseLinkUri("todofly://link?ext=ABCDEFGHIJKLMNOPABCDEFGHIJKLMNOP") == null, "reject uppercase extension id");
        Check(ThuLink.ParseLinkUri("todofly://link?ext=abcdefghijklmnopabcdefghijklmno") == null, "reject 31-char extension id");
        Check(ThuLink.ParseLinkUri("todofly://link?ext=abcdefghijklmnopabcdefghijklmnopq") == null, "reject 33-char extension id");
        Check(ThuLink.ParseLinkUri("todofly://link?ext=abcdefghijklmnopabcdefghijklmnoq") == null, "reject non a-p extension id");
        Check(ThuLink.ParseLinkUri($"todofly://link?ext={validId}&url=https://evil.test") == null, "reject extra query parameter");
        Check(ThuLink.ParseLinkUri($"todofly://other?ext={validId}") == null, "reject non-link host");
        Check(ThuLink.ParseLinkUri("https://example.com") == null, "reject https scheme");

        var sandbox = Path.Combine(Path.GetTempPath(), "TodoFly-ThuLink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        try
        {
            var extParent = Path.Combine(sandbox, "THU-Homework");
            var extDir = Path.Combine(extParent, "extension");
            Directory.CreateDirectory(extDir);
            File.WriteAllText(Path.Combine(extDir, "manifest.json"), "{\"manifest_version\":3}");
            var id1 = ThuLink.ComputeExtensionId(extDir);
            var id2 = ThuLink.ComputeExtensionId(extParent);
            Check(ThuLink.IsValidExtensionId(id1) && id1 == id2, "compute extension id matches for extension/ and parent dir");
            bool threwMissing = false;
            try { ThuLink.ComputeExtensionId(sandbox); } catch (InvalidOperationException) { threwMissing = true; }
            Check(threwMissing, "reject directory without extension manifest");

            var plugZip = BuildZip(
                ("thu-homework/plugin.json", Encoding.UTF8.GetBytes("{\"id\":\"thu-homework\",\"name\":\"测试\",\"version\":\"1.2.0\",\"entry\":\"TodoFly.Plugin.ThuHomework.dll\",\"type\":\"T\"}")),
                ("thu-homework/TodoFly.Plugin.ThuHomework.dll", Encoding.ASCII.GetBytes("MZ-fake-dll")));
            var hostZip = BuildZip(
                ("ThuHomework.exe", Encoding.ASCII.GetBytes("MZ-fake-host")),
                ("VERSION.txt", Encoding.UTF8.GetBytes("0.7.0")));
            var sums = $"{HexSha256(plugZip)}  TodoFly-Plugin-ThuHomework-1.2.0.zip\n{HexSha256(hostZip)}  ThuHomework-Host-0.7.0.zip\n";
            var releaseJson = JsonSerializer.Serialize(new
            {
                assets = new[]
                {
                    new { name = "SHA256SUMS.txt", browser_download_url = "https://github.com/XXXunlan/THU-Homework/releases/download/v0.7.0/SHA256SUMS.txt" },
                    new { name = "TodoFly-Plugin-ThuHomework-1.2.0.zip", browser_download_url = "https://github.com/XXXunlan/THU-Homework/releases/download/v0.7.0/TodoFly-Plugin-ThuHomework-1.2.0.zip" },
                    new { name = "ThuHomework-Host-0.7.0.zip", browser_download_url = "https://github.com/XXXunlan/THU-Homework/releases/download/v0.7.0/ThuHomework-Host-0.7.0.zip" }
                }
            });

            // Happy path with redirect to release-assets.githubusercontent.com
            using var okHttp = new HttpClient(new MockHttpHandler(req =>
            {
                var u = req.RequestUri!.ToString();
                if (u.EndsWith("/releases/latest")) return new(HttpStatusCode.OK) { Content = new StringContent(releaseJson) };
                if (u.EndsWith("/SHA256SUMS.txt")) return new(HttpStatusCode.OK) { Content = new StringContent(sums) };
                if (u.Contains("github.com") && u.EndsWith(".zip"))
                {
                    var target = u.Contains("Plugin") ? "https://release-assets.githubusercontent.com/p.zip" : "https://release-assets.githubusercontent.com/h.zip";
                    var r = new HttpResponseMessage(HttpStatusCode.Found);
                    r.Headers.Location = new Uri(target);
                    return r;
                }
                if (u.EndsWith("/p.zip")) return new(HttpStatusCode.OK) { Content = new ByteArrayContent(plugZip) };
                if (u.EndsWith("/h.zip")) return new(HttpStatusCode.OK) { Content = new ByteArrayContent(hostZip) };
                return new(HttpStatusCode.NotFound);
            }));

            var localDir = Path.Combine(sandbox, "local");
            var plugDir = Path.Combine(sandbox, "plugins");
            var result = await ThuLink.DownloadAndInstallAsync(
                new ThuLinkOptions(id1, BindHomeworkProject: true, ProjectId: "proj123"),
                http: okHttp,
                localAppData: localDir,
                pluginsRoot: plugDir,
                registerInRegistry: false);
            Check(result.PluginVersion == "1.2.0" && result.HostVersion == "0.7.0", "download, verify, and install plugin and host");
            Check(File.Exists(Path.Combine(plugDir, "thu-homework", "TodoFly.Plugin.ThuHomework.dll")), "plugin dll extracted");
            Check(File.Exists(Path.Combine(localDir, "THU-Homework", "host", "ThuHomework.exe")), "host exe extracted");
            var hostJson = File.ReadAllText(Path.Combine(localDir, "THU-Homework", "host", "host.json"));
            Check(hostJson.Contains($"chrome-extension://{id1}/"), "host.json contains exact extension origin");
            Check(File.ReadAllText(Path.Combine(localDir, "THU-Homework", "host", "project.txt")).Trim() == "proj123", "project.txt written");

            // Tampered hash must be rejected
            using var badHashHttp = new HttpClient(new MockHttpHandler(req =>
            {
                var u = req.RequestUri!.ToString();
                if (u.EndsWith("/releases/latest")) return new(HttpStatusCode.OK) { Content = new StringContent(releaseJson) };
                if (u.EndsWith("/SHA256SUMS.txt")) return new(HttpStatusCode.OK) { Content = new StringContent(sums) };
                if (u.EndsWith("TodoFly-Plugin-ThuHomework-1.2.0.zip")) return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes("tampered")) };
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(hostZip) };
            }));
            bool badHashThrew = false;
            try
            {
                await ThuLink.DownloadAndInstallAsync(
                    new ThuLinkOptions(id1, false, null),
                    http: badHashHttp, localAppData: Path.Combine(sandbox, "bad"), pluginsRoot: Path.Combine(sandbox, "badp"), registerInRegistry: false);
            }
            catch (InvalidOperationException e) { badHashThrew = e.Message.Contains("SHA-256"); }
            Check(badHashThrew, "reject tampered archive hash");

            // Non-allowlisted redirect host must be rejected
            using var badHostHttp = new HttpClient(new MockHttpHandler(req =>
            {
                var u = req.RequestUri!.ToString();
                if (u.EndsWith("/releases/latest")) return new(HttpStatusCode.OK) { Content = new StringContent(releaseJson) };
                if (u.EndsWith("/SHA256SUMS.txt"))
                {
                    var r = new HttpResponseMessage(HttpStatusCode.Found);
                    r.Headers.Location = new Uri("https://evil.example/sums.txt");
                    return r;
                }
                return new(HttpStatusCode.NotFound);
            }));
            bool badHostThrew = false;
            try
            {
                await ThuLink.DownloadAndInstallAsync(
                    new ThuLinkOptions(id1, false, null),
                    http: badHostHttp, localAppData: Path.Combine(sandbox, "bad2"), pluginsRoot: Path.Combine(sandbox, "badp2"), registerInRegistry: false);
            }
            catch (InvalidOperationException e) { badHostThrew = e.Message.Contains("非信任"); }
            Check(badHostThrew, "reject redirect to untrusted host");

            // Wrong plugin manifest id rejected
            var badPlugZip = BuildZip(
                ("thu-homework/plugin.json", Encoding.UTF8.GetBytes("{\"id\":\"other-plugin\",\"version\":\"1.0.0\",\"entry\":\"TodoFly.Plugin.ThuHomework.dll\"}")),
                ("thu-homework/TodoFly.Plugin.ThuHomework.dll", Encoding.ASCII.GetBytes("MZ")));
            bool badManifestThrew = false;
            try { ThuLink.ExtractVerifiedPlugin(badPlugZip, Path.Combine(sandbox, "badplug")); }
            catch (InvalidOperationException) { badManifestThrew = true; }
            Check(badManifestThrew, "reject mismatched plugin manifest id");

            // Todoist private project find/create skips shared, archived, inbox
            var savedHome = Vault.Home;
            Vault.Home = Path.Combine(sandbox, "vault");
            try
            {
                int page = 0;
                using var projHttp = new HttpClient(new MockHttpHandler(req =>
                {
                    if (req.Method == HttpMethod.Get)
                    {
                        page++;
                        if (page == 1)
                        {
                            return new(HttpStatusCode.OK)
                            {
                                Content = new StringContent(JsonSerializer.Serialize(new
                                {
                                    results = new object[]
                                    {
                                        new { id = "s1", name = "课程作业", is_shared = true, is_archived = false, is_deleted = false },
                                        new { id = "a1", name = "课程作业", is_shared = false, is_archived = true, is_deleted = false }
                                    },
                                    next_cursor = "p2"
                                }))
                            };
                        }
                        return new(HttpStatusCode.OK)
                        {
                            Content = new StringContent(JsonSerializer.Serialize(new
                            {
                                results = new object[]
                                {
                                    new { id = "priv99", name = "课程作业", is_shared = false, is_archived = false, is_deleted = false }
                                }
                            }))
                        };
                    }
                    return new(HttpStatusCode.OK)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new { id = "new77", name = "课程作业", is_shared = false }))
                    };
                }))
                { BaseAddress = new Uri("https://api.todoist.com/api/v1/") };
                var sync = new Sync("fake-token-123456", projHttp);
                Check(await sync.FindPrivateProjectIdAsync("课程作业") == "priv99", "find private project across pagination skipping shared/archived");
                Check(await sync.CreatePrivateProjectAsync("课程作业") == "new77", "create private project returns id");
            }
            finally { Vault.Home = savedHome; }
        }
        finally
        {
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }
}

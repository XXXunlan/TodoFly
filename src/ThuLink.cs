using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace TodoFly;

internal sealed record ThuLinkStatus(
    bool PluginInstalled,
    bool PluginEnabled,
    string? PluginVersion,
    bool HostInstalled,
    bool HostRegistered,
    string? RegisteredExtensionId,
    bool ProjectBound,
    bool BridgeOnline);

internal sealed record ThuLinkOptions(
    string? ExtensionId,
    bool BindHomeworkProject,
    string? ProjectId,
    bool InstallPlugin = true,
    bool InstallHost = true);

internal sealed record ThuLinkResult(
    string? ExtensionId,
    string? PluginVersion,
    string? HostVersion,
    string? ProjectId,
    bool BridgeRegistered);

internal static partial class ThuLink
{
    internal const string PluginId = "thu-homework";
    internal const string HostName = "cn.thu.homework.todoist";
    internal const string HostRegistryPath = @"Software\Microsoft\Edge\NativeMessagingHosts\" + HostName;
    internal const string ProtocolRegistryPath = @"Software\Classes\todofly";
    internal const string PipeName = "THU.Homework.RefreshBridge";
    internal const string StopEventName = @"Local\THU.Homework.Bridge.Stop";
    internal const string HomeworkProjectName = "课程作业";
    internal const string LatestReleaseApi = "https://api.github.com/repos/XXXunlan/THU-Homework/releases/latest";

    static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com",
        "github.com",
        "release-assets.githubusercontent.com",
        "objects.githubusercontent.com"
    };

    const int MaxSumsBytes = 1024 * 1024;
    const int MaxZipBytes = 10 * 1024 * 1024;
    const int MaxRedirects = 5;

    [GeneratedRegex(@"\A[a-p]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExtIdRegex();

    [GeneratedRegex(@"\Atodofly://link/?\?ext=([a-p]{32})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinkUriRegex();

    [GeneratedRegex(@"\Achrome-extension://([a-p]{32})/\z", RegexOptions.CultureInvariant)]
    private static partial Regex OriginRegex();

    [GeneratedRegex(@"\A[a-zA-Z0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProjectIdRegex();

    [GeneratedRegex(@"\A([0-9a-fA-F]{64})\s+\*?([^\r\n]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ShaLineRegex();

    internal static HttpClient CreateDefaultHttpClient() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All
    })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    internal static string? ParseLinkUri(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        var match = LinkUriRegex().Match(trimmed);
        if (!match.Success) return null;
        var id = match.Groups[1].Value;
        return ExtIdRegex().IsMatch(id) ? id : null;
    }

    internal static bool IsValidExtensionId(string? id)
        => id != null && ExtIdRegex().IsMatch(id);

    internal static string ComputeExtensionId(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new InvalidOperationException("找不到指定的扩展目录");

        string extDir = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(extDir, "manifest.json")))
        {
            var nested = Path.Combine(extDir, "extension");
            if (File.Exists(Path.Combine(nested, "manifest.json"))) extDir = Path.GetFullPath(nested);
            else throw new InvalidOperationException("该目录中未找到 extension/manifest.json，请选择 THU-Homework 解压目录或其中的 extension 文件夹");
        }
        extDir = extDir.TrimEnd('\\');
        if (extDir.Length >= 2 && extDir[1] == ':')
            extDir = char.ToUpperInvariant(extDir[0]) + extDir[1..];

        var digest = SHA256.HashData(Encoding.Unicode.GetBytes(extDir));
        var chars = new char[32];
        for (int i = 0; i < 16; i++)
        {
            chars[i * 2] = (char)('a' + (digest[i] >> 4));
            chars[i * 2 + 1] = (char)('a' + (digest[i] & 0x0f));
        }
        return new string(chars);
    }

    internal static string HostDir(string? localAppData = null)
    {
        var root = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "THU-Homework", "host");
    }

    internal static bool IsBridgePipeOnline()
    {
        try { return Directory.GetFiles(@"\\.\pipe\", PipeName).Length > 0; }
        catch { return false; }
    }

    internal static ThuLinkStatus InspectStatus(PluginManager plugins, string? localAppData = null, bool skipRegistry = false)
    {
        var plug = plugins.List().FirstOrDefault(p => string.Equals(p.Manifest.Id, PluginId, StringComparison.OrdinalIgnoreCase));
        var hostDir = HostDir(localAppData);
        var exePath = Path.Combine(hostDir, "ThuHomework.exe");
        var hostJsonPath = Path.Combine(hostDir, "host.json");
        var projectPath = Path.Combine(hostDir, "project.txt");

        bool hostInstalled = File.Exists(exePath);
        string? regExt = null;
        bool registered = false;

        if (File.Exists(hostJsonPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(hostJsonPath, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("allowed_origins", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        var m = OriginRegex().Match(el.GetString() ?? "");
                        if (m.Success) { regExt = m.Groups[1].Value; break; }
                    }
                }
            }
            catch { }
        }

        if (!skipRegistry)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(HostRegistryPath, false);
                var val = key?.GetValue("") as string;
                registered = hostInstalled && !string.IsNullOrEmpty(val) &&
                    string.Equals(Path.GetFullPath(val), Path.GetFullPath(hostJsonPath), StringComparison.OrdinalIgnoreCase);
            }
            catch { registered = false; }
        }
        else
        {
            registered = hostInstalled && File.Exists(hostJsonPath) && regExt != null;
        }

        bool projectBound = false;
        if (File.Exists(projectPath))
        {
            try { projectBound = ProjectIdRegex().IsMatch(File.ReadAllText(projectPath, Encoding.UTF8).Trim()); }
            catch { }
        }

        return new ThuLinkStatus(
            PluginInstalled: plug != null,
            PluginEnabled: plug != null && plug.State != PluginState.Disabled,
            PluginVersion: plug?.Manifest.Version,
            HostInstalled: hostInstalled,
            HostRegistered: registered,
            RegisteredExtensionId: regExt,
            ProjectBound: projectBound,
            BridgeOnline: IsBridgePipeOnline());
    }

    internal static Dictionary<string, string> ParseSha256Sums(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text)) return map;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;
            var m = ShaLineRegex().Match(line);
            if (!m.Success) continue;
            var fileName = m.Groups[2].Value.Trim();
            if (fileName.Contains('/') || fileName.Contains('\\')) continue;
            map[fileName] = m.Groups[1].Value.ToLowerInvariant();
        }
        return map;
    }

    internal static async Task<ThuLinkResult> DownloadAndInstallAsync(
        ThuLinkOptions options,
        Action<string>? onProgress = null,
        HttpClient? http = null,
        string? releaseApiUrl = null,
        string? localAppData = null,
        string? pluginsRoot = null,
        bool registerInRegistry = true,
        CancellationToken cancellationToken = default)
    {
        if (options.InstallHost && !IsValidExtensionId(options.ExtensionId))
            throw new InvalidOperationException("Edge 扩展 ID 无效（应为 32 位 a–p 小写字母）");
        if (options.BindHomeworkProject && (string.IsNullOrEmpty(options.ProjectId) || !ProjectIdRegex().IsMatch(options.ProjectId)))
            throw new InvalidOperationException("Todoist「课程作业」项目 ID 无效");

        var hostDir = HostDir(localAppData);
        var hostJsonPath = Path.Combine(hostDir, "host.json");
        if (options.InstallHost && registerInRegistry)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(HostRegistryPath, false);
            var existingVal = existing?.GetValue("") as string;
            if (!string.IsNullOrEmpty(existingVal) &&
                !string.Equals(Path.GetFullPath(existingVal), Path.GetFullPath(hostJsonPath), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Edge Native Messaging 名称已被其他路径占用，请先清理旧注册项");
            }
        }

        bool ownsClient = http == null;
        var client = http ?? CreateDefaultHttpClient();
        try
        {
            var apiUri = new Uri(releaseApiUrl ?? LatestReleaseApi);
            onProgress?.Invoke("正在检查 THU-Homework 最新版本…");
            var releaseBytes = await GetAllowedBytesAsync(client, apiUri, MaxSumsBytes, true, cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(releaseBytes);
            var root = doc.RootElement;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Release 信息格式异常");

            string? sumsUrl = null, plugUrl = null, plugName = null, hostUrl = null, hostName = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;
                if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sumsUrl = url;
                else if (name.StartsWith("TodoFly-Plugin-ThuHomework-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                { plugName = name; plugUrl = url; }
                else if (name.StartsWith("ThuHomework-Host-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                { hostName = name; hostUrl = url; }
            }

            if (sumsUrl == null) throw new InvalidOperationException("最新 Release 缺少 SHA256SUMS.txt，无法校验完整性");
            if (options.InstallPlugin && (plugUrl == null || plugName == null))
                throw new InvalidOperationException("最新 Release 缺少 TodoFly 插件包");
            if (options.InstallHost && (hostUrl == null || hostName == null))
                throw new InvalidOperationException("最新 Release 缺少 ThuHomework 本机桥接包（请确认 THU-Homework 已升至 0.7.0+）");

            onProgress?.Invoke("正在下载校验清单…");
            var sumsText = Encoding.UTF8.GetString(await GetAllowedBytesAsync(client, new Uri(sumsUrl), MaxSumsBytes, false, cancellationToken).ConfigureAwait(false));
            var sums = ParseSha256Sums(sumsText);

            byte[]? plugBytes = null;
            if (options.InstallPlugin)
            {
                if (!sums.TryGetValue(plugName!, out var expectedPlugHash))
                    throw new InvalidOperationException("校验清单中缺少插件包摘要");
                onProgress?.Invoke("正在下载并校验 TodoFly 插件…");
                plugBytes = await GetAllowedBytesAsync(client, new Uri(plugUrl!), MaxZipBytes, false, cancellationToken).ConfigureAwait(false);
                VerifySha256(plugBytes, expectedPlugHash, plugName!);
            }

            byte[]? hostBytes = null;
            if (options.InstallHost)
            {
                if (!sums.TryGetValue(hostName!, out var expectedHostHash))
                    throw new InvalidOperationException("校验清单中缺少本机桥接包摘要");
                onProgress?.Invoke("正在下载并校验本机桥接程序…");
                hostBytes = await GetAllowedBytesAsync(client, new Uri(hostUrl!), MaxZipBytes, false, cancellationToken).ConfigureAwait(false);
                VerifySha256(hostBytes, expectedHostHash, hostName!);
            }

            onProgress?.Invoke("正在安装并注册…");
            string? pluginVersion = null;
            if (plugBytes != null)
            {
                var targetPlugins = pluginsRoot ?? PluginManager.PluginsRoot;
                pluginVersion = ExtractVerifiedPlugin(plugBytes, targetPlugins);
            }

            string? hostVersion = null;
            if (hostBytes != null)
            {
                hostVersion = ExtractVerifiedHost(hostBytes, hostDir, options.ExtensionId!, options.BindHomeworkProject ? options.ProjectId : null, registerInRegistry);
            }

            return new ThuLinkResult(
                ExtensionId: options.ExtensionId,
                PluginVersion: pluginVersion,
                HostVersion: hostVersion,
                ProjectId: options.BindHomeworkProject ? options.ProjectId : null,
                BridgeRegistered: options.InstallHost);
        }
        finally
        {
            if (ownsClient) client.Dispose();
        }
    }

    internal static void VerifySha256(byte[] data, string expectedHex, string label)
    {
        var actual = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        if (!string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{label} 校验失败（SHA-256 不一致），已中止安装");
    }

    internal static string ExtractVerifiedPlugin(byte[] zipBytes, string pluginsRoot)
    {
        byte[]? manifestBytes = null, dllBytes = null;
        using (var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                var norm = entry.FullName.Replace('\\', '/');
                if (norm.Contains("..") || norm.StartsWith('/'))
                    throw new InvalidOperationException("插件包内含非法路径");
                if (string.Equals(norm, "thu-homework/plugin.json", StringComparison.OrdinalIgnoreCase))
                    manifestBytes = ReadEntryBytes(entry, 64 * 1024);
                else if (string.Equals(norm, "thu-homework/TodoFly.Plugin.ThuHomework.dll", StringComparison.OrdinalIgnoreCase))
                    dllBytes = ReadEntryBytes(entry, 5 * 1024 * 1024);
            }
        }
        if (manifestBytes == null || dllBytes == null)
            throw new InvalidOperationException("插件包缺少 plugin.json 或 TodoFly.Plugin.ThuHomework.dll");

        string version;
        using (var doc = JsonDocument.Parse(manifestBytes))
        {
            var r = doc.RootElement;
            var id = r.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            var entry = r.TryGetProperty("entry", out var enEl) ? enEl.GetString() : null;
            version = r.TryGetProperty("version", out var vEl) ? vEl.GetString() ?? "?" : "?";
            if (id != PluginId || entry != "TodoFly.Plugin.ThuHomework.dll")
                throw new InvalidOperationException("插件清单校验未通过，已拒绝安装");
        }

        Directory.CreateDirectory(pluginsRoot);
        var target = Path.GetFullPath(Path.Combine(pluginsRoot, PluginId));
        var stage = Path.Combine(pluginsRoot, $".install-{PluginId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        try
        {
            File.WriteAllBytes(Path.Combine(stage, "plugin.json"), manifestBytes);
            File.WriteAllBytes(Path.Combine(stage, "TodoFly.Plugin.ThuHomework.dll"), dllBytes);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.Move(stage, target);
        }
        catch
        {
            try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
            throw;
        }
        return version;
    }

    internal static string ExtractVerifiedHost(byte[] zipBytes, string hostDir, string extId, string? projectId, bool registerInRegistry)
    {
        byte[]? exeBytes = null;
        string? hostVersion = null;
        using (var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                var norm = entry.FullName.Replace('\\', '/');
                if (norm.Contains("..") || norm.StartsWith('/'))
                    throw new InvalidOperationException("本机桥接包内含非法路径");
                if (string.Equals(norm, "ThuHomework.exe", StringComparison.OrdinalIgnoreCase))
                    exeBytes = ReadEntryBytes(entry, 5 * 1024 * 1024);
                else if (string.Equals(norm, "VERSION.txt", StringComparison.OrdinalIgnoreCase))
                    hostVersion = Encoding.UTF8.GetString(ReadEntryBytes(entry, 64)).Trim();
            }
        }
        if (exeBytes == null)
            throw new InvalidOperationException("本机桥接包缺少 ThuHomework.exe");

        Directory.CreateDirectory(hostDir);
        var exePath = Path.Combine(hostDir, "ThuHomework.exe");
        StopRunningHost(exePath);

        var tmpExe = exePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(tmpExe, exeBytes);
        File.Move(tmpExe, exePath, overwrite: true);

        var origin = $"chrome-extension://{extId}/";
        var hostJsonPath = Path.Combine(hostDir, "host.json");
        var hostJson = JsonSerializer.Serialize(new
        {
            name = HostName,
            description = "THU Homework Todoist",
            path = exePath,
            type = "stdio",
            allowed_origins = new[] { origin }
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(hostJsonPath, hostJson, new UTF8Encoding(false));

        if (!string.IsNullOrEmpty(projectId))
        {
            if (!ProjectIdRegex().IsMatch(projectId))
                throw new InvalidOperationException("项目 ID 无效");
            File.WriteAllText(Path.Combine(hostDir, "project.txt"), projectId + Environment.NewLine, Encoding.ASCII);
        }

        if (registerInRegistry)
        {
            using var key = Registry.CurrentUser.CreateSubKey(HostRegistryPath);
            key.SetValue("", hostJsonPath);
        }
        return hostVersion ?? "installed";
    }

    static void StopRunningHost(string exePath)
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(StopEventName);
            ev.Set();
        }
        catch { }
        for (int i = 0; i < 20; i++)
        {
            bool stillRunning = false;
            foreach (var p in Process.GetProcessesByName("ThuHomework"))
            {
                try
                {
                    if (string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase))
                        stillRunning = true;
                }
                catch { }
                finally { p.Dispose(); }
            }
            if (!stillRunning) return;
            Thread.Sleep(150);
        }
    }

    static byte[] ReadEntryBytes(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length > maxBytes) throw new InvalidOperationException($"压缩包文件超出大小限制：{entry.Name}");
        using var stream = entry.Open();
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int total = 0, read;
        while ((read = stream.Read(buf, 0, buf.Length)) > 0)
        {
            total += read;
            if (total > maxBytes) throw new InvalidOperationException($"压缩包文件超出大小限制：{entry.Name}");
            ms.Write(buf, 0, read);
        }
        return ms.ToArray();
    }

    static async Task<byte[]> GetAllowedBytesAsync(HttpClient client, Uri uri, int maxBytes, bool isApi, CancellationToken ct)
    {
        var current = uri;
        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            if (current.Scheme != "https" || !AllowedHosts.Contains(current.Host))
                throw new InvalidOperationException($"已阻止非信任下载地址：{current.Host}");
            if (!string.IsNullOrEmpty(current.UserInfo))
                throw new InvalidOperationException("下载地址包含非法认证信息");

            using var req = new HttpRequestMessage(HttpMethod.Get, current);
            req.Headers.UserAgent.ParseAdd($"TodoFly/{typeof(ThuLink).Assembly.GetName().Version!.ToString(3)}");
            if (isApi && string.Equals(current.Host, "api.github.com", StringComparison.OrdinalIgnoreCase))
                req.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            int code = (int)resp.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308)
            {
                var location = resp.Headers.Location ?? throw new InvalidOperationException("下载重定向缺少目标地址");
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"下载失败（HTTP {code}），请检查网络后重试");

            if (resp.Content.Headers.ContentLength is long len && len > maxBytes)
                throw new InvalidOperationException("下载内容超过大小限制");

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buf = new byte[16 * 1024];
            int total = 0, read;
            while ((read = await stream.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes) throw new InvalidOperationException("下载内容超过大小限制");
                ms.Write(buf, 0, read);
            }
            return ms.ToArray();
        }
        throw new InvalidOperationException("下载重定向次数过多");
    }
}

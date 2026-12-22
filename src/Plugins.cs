using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using TodoFly.Plugins;

namespace TodoFly;

internal sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    string Description,
    string Entry,
    string Type,
    string? Author = null);

internal enum PluginState { Active, Disabled, Faulted }

internal sealed record PluginInfo(
    PluginManifest Manifest,
    string Directory,
    PluginState State,
    string? Status,
    string? Error);

internal sealed record ResolvedDecoration(
    bool HidePriority,
    TaskAction? RowAction,
    IReadOnlyList<TaskAction> DetailActions);

internal sealed record PluginRefreshSummary(
    int Triggered,
    int Failed,
    string? Info,
    string? Warning);

internal sealed partial class PluginManager : IDisposable
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex ValidIdRegex();

    internal static string? LocalAppDataOverride { get; set; }

    internal static string PluginsRoot => Path.Combine(Vault.Home, "plugins");

    static string LocalAppData =>
        LocalAppDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    sealed class PluginLoadContext(string directory) : AssemblyLoadContext(isCollectible: true)
    {
        static readonly string ContractAssemblyName = typeof(ITodoFlyPlugin).Assembly.GetName().Name!;

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, ContractAssemblyName, StringComparison.OrdinalIgnoreCase))
                return null;
            if (string.IsNullOrWhiteSpace(assemblyName.Name))
                return null;
            var candidate = Path.Combine(directory, assemblyName.Name + ".dll");
            if (!File.Exists(candidate)) return null;
            using var stream = new MemoryStream(File.ReadAllBytes(candidate));
            return LoadFromStream(stream);
        }

        public Assembly LoadEntry(string dllPath)
        {
            using var stream = new MemoryStream(File.ReadAllBytes(dllPath));
            return LoadFromStream(stream);
        }
    }

    sealed class HostContext(string pluginDirectory) : IPluginHost
    {
        public string PluginDirectory => pluginDirectory;
        public string LocalAppDataDirectory => LocalAppData;
        public string TodoFlyDataDirectory => Vault.Home;

        public byte[]? UnprotectCurrentUser(byte[] protectedBytes)
        {
            if (protectedBytes == null || protectedBytes.Length == 0) return null;
            try { return ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser); }
            catch { return null; }
        }
    }

    sealed class Slot
    {
        public required PluginManifest Manifest;
        public required string Directory;
        public PluginLoadContext? Context;
        public ITodoFlyPlugin? Instance;
        public PluginState State;
        public string? Error;
        public DateTime EntryStamp;
    }

    readonly Dictionary<string, Slot> slots = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<PluginInfo> List()
        => slots.Values
            .OrderBy(s => s.Manifest.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Manifest.Id, StringComparer.OrdinalIgnoreCase)
            .Select(s =>
            {
                string? status = null;
                if (s.State == PluginState.Active && s.Instance != null)
                {
                    try { status = s.Instance.StatusText; }
                    catch { status = null; }
                }
                return new PluginInfo(s.Manifest, s.Directory, s.State, status, s.Error);
            })
            .ToList();

    public void Sync(IReadOnlySet<string> disabledIds)
    {
        var discovered = new Dictionary<string, (PluginManifest Manifest, string Dir, string? ParseError)>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(PluginsRoot))
        {
            foreach (var dir in Directory.GetDirectories(PluginsRoot))
            {
                var manifestPath = Path.Combine(dir, "plugin.json");
                if (!File.Exists(manifestPath)) continue;
                try
                {
                    var manifest = ReadManifest(manifestPath, dir);
                    discovered[manifest.Id] = (manifest, dir, null);
                }
                catch (Exception ex)
                {
                    var fallbackId = Path.GetFileName(dir);
                    if (!ValidIdRegex().IsMatch(fallbackId)) continue;
                    var broken = new PluginManifest(fallbackId, fallbackId, "?", "插件清单无效", "", "");
                    discovered[fallbackId] = (broken, dir, ex.Message);
                }
            }
        }

        // Unload removed plugins.
        foreach (var staleId in slots.Keys.Where(id => !discovered.ContainsKey(id)).ToArray())
        {
            UnloadSlot(slots[staleId]);
            slots.Remove(staleId);
        }

        // Mount, reload, or disable discovered plugins.
        foreach (var (id, item) in discovered)
        {
            bool disabled = disabledIds.Contains(id);
            if (!slots.TryGetValue(id, out var slot))
            {
                slot = new Slot { Manifest = item.Manifest, Directory = item.Dir, State = PluginState.Disabled };
                slots[id] = slot;
            }
            else
            {
                bool changed = slot.Manifest != item.Manifest ||
                    !string.Equals(slot.Directory, item.Dir, StringComparison.OrdinalIgnoreCase) ||
                    EntryTimestamp(item.Dir, item.Manifest.Entry) != slot.EntryStamp;
                slot.Manifest = item.Manifest;
                slot.Directory = item.Dir;
                if (changed && slot.Instance != null) UnloadSlot(slot);
            }

            if (item.ParseError != null)
            {
                UnloadSlot(slot);
                slot.State = PluginState.Faulted;
                slot.Error = item.ParseError;
                continue;
            }

            if (disabled)
            {
                UnloadSlot(slot);
                slot.State = PluginState.Disabled;
                slot.Error = null;
                continue;
            }

            if (slot.Instance != null)
            {
                try { slot.Instance.Reload(); slot.Error = null; }
                catch (Exception ex) { slot.Error = ShortError(ex); }
            }
            else
            {
                MountSlot(slot);
            }
        }
    }

    public void ReloadActive()
    {
        foreach (var slot in slots.Values)
        {
            if (slot.State != PluginState.Active || slot.Instance == null) continue;
            try
            {
                if (EntryTimestamp(slot.Directory, slot.Manifest.Entry) != slot.EntryStamp)
                {
                    UnloadSlot(slot);
                    MountSlot(slot);
                }
                else
                {
                    slot.Instance.Reload();
                }
            }
            catch (Exception ex) { slot.Error = ShortError(ex); }
        }
    }

    public async Task<PluginRefreshSummary> RefreshAllAsync(Action<string>? onStatus, CancellationToken cancellationToken)
    {
        var active = slots.Values
            .Where(s => s.State == PluginState.Active && s.Instance != null)
            .OrderBy(s => s.Manifest.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (active.Length == 0) return new(0, 0, null, null);

        int triggered = 0, failed = 0;
        string? info = null, warning = null;

        foreach (var slot in active)
        {
            var instance = slot.Instance;
            if (instance == null || slot.State != PluginState.Active) continue;
            try
            {
                using var perPluginCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                perPluginCts.CancelAfter(TimeSpan.FromSeconds(50));

                string? statusLabel = null;
                try { statusLabel = CleanText(instance.RefreshingStatusText, 64); } catch { }

                var task = instance.RefreshAsync(perPluginCts.Token);
                if (!task.IsCompleted)
                    onStatus?.Invoke(statusLabel ?? $"正在刷新 {slot.Manifest.Name}…");

                var result = await task.ConfigureAwait(false);
                try { instance.Reload(); } catch { }

                if (result == null) continue;
                var msg = CleanText(result.Message, 80);
                if (result.Triggered)
                {
                    triggered++;
                    if (result.Succeeded) info ??= msg;
                    else { failed++; warning ??= msg ?? $"{slot.Manifest.Name} 刷新失败"; }
                }
                else if (msg != null)
                {
                    info ??= msg;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                triggered++;
                failed++;
                warning ??= $"{slot.Manifest.Name} 刷新超时";
            }
            catch (Exception ex)
            {
                triggered++;
                failed++;
                slot.Error = ShortError(ex);
                warning ??= $"{slot.Manifest.Name} 刷新异常";
            }
        }

        return new(triggered, failed, info, warning);
    }

    public bool SetEnabled(string id, bool enabled)
    {
        if (!slots.TryGetValue(id, out var slot)) return false;
        if (!enabled)
        {
            UnloadSlot(slot);
            slot.State = PluginState.Disabled;
            slot.Error = null;
            return true;
        }
        if (slot.Instance != null)
        {
            slot.State = PluginState.Active;
            return true;
        }
        MountSlot(slot);
        return slot.State == PluginState.Active;
    }

    public PluginInfo InstallFromManifest(string manifestPath, IReadOnlySet<string> disabledIds)
    {
        if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath))
            throw new InvalidOperationException("找不到指定的 plugin.json 文件");
        var sourceDir = Path.GetFullPath(Path.GetDirectoryName(manifestPath)!);
        var manifest = ReadManifest(manifestPath, sourceDir);
        var entryPath = ResolveEntryPath(sourceDir, manifest.Entry);
        if (!File.Exists(entryPath))
            throw new InvalidOperationException($"插件目录缺少入口程序集 {manifest.Entry}");

        Directory.CreateDirectory(PluginsRoot);
        var targetDir = Path.GetFullPath(Path.Combine(PluginsRoot, manifest.Id));
        var rootFull = Path.GetFullPath(PluginsRoot);
        if (!targetDir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("插件标识路径无效");

        // Unload existing instance first so target replacement is clean.
        if (slots.TryGetValue(manifest.Id, out var existing)) UnloadSlot(existing);

        if (!string.Equals(sourceDir, targetDir, StringComparison.OrdinalIgnoreCase))
        {
            var stage = Path.Combine(PluginsRoot, $".install-{manifest.Id}-{Guid.NewGuid():N}");
            try
            {
                CopyPluginDirectory(sourceDir, stage);
                if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
                Directory.Move(stage, targetDir);
            }
            catch
            {
                try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { }
                throw;
            }
        }

        Sync(disabledIds);
        return List().First(p => string.Equals(p.Manifest.Id, manifest.Id, StringComparison.OrdinalIgnoreCase));
    }

    public bool Uninstall(string id)
    {
        if (!ValidIdRegex().IsMatch(id)) return false;
        if (slots.TryGetValue(id, out var slot))
        {
            UnloadSlot(slot);
            slots.Remove(id);
        }
        var targetDir = Path.GetFullPath(Path.Combine(PluginsRoot, id));
        var rootFull = Path.GetFullPath(PluginsRoot);
        if (!targetDir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return false;
        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
        return true;
    }

    public ResolvedDecoration? Decorate(Row row)
    {
        if (slots.Count == 0) return null;
        TodoFlyTask? task = null;
        bool hidePriority = false;
        TaskAction? rowAction = null;
        List<TaskAction>? detailActions = null;

        foreach (var slot in slots.Values.OrderBy(s => s.Manifest.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (slot.State != PluginState.Active || slot.Instance == null) continue;
            task ??= new TodoFlyTask(
                row.Item.Id,
                row.Item.Title,
                row.Item.Project,
                row.Project,
                row.Item.Priority,
                row.Item.Due,
                row.Item.Details,
                row.Item.Rule,
                row.Item.Deadline,
                row.Item.Created);
            try
            {
                var dec = slot.Instance.Decorate(task);
                if (dec == null) continue;
                hidePriority |= dec.HidePriority;
                var safeRow = SanitizeAction(slot.Manifest.Id, dec.RowAction);
                var safeDetail = SanitizeAction(slot.Manifest.Id, dec.DetailAction) ?? safeRow;
                if (rowAction == null && safeRow != null) rowAction = safeRow;
                if (safeDetail != null)
                {
                    detailActions ??= [];
                    detailActions.Add(safeDetail);
                }
            }
            catch (Exception ex)
            {
                slot.Error = ShortError(ex);
            }
        }

        if (!hidePriority && rowAction == null && (detailActions == null || detailActions.Count == 0))
            return null;
        return new ResolvedDecoration(hidePriority, rowAction, detailActions ?? []);
    }

    public void Dispose()
    {
        foreach (var slot in slots.Values) UnloadSlot(slot);
        slots.Clear();
    }

    static PluginManifest ReadManifest(string manifestPath, string directory)
    {
        var manifest = JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(manifestPath), JsonOptions)
            ?? throw new InvalidOperationException("plugin.json 内容为空");
        if (string.IsNullOrWhiteSpace(manifest.Id) || !ValidIdRegex().IsMatch(manifest.Id))
            throw new InvalidOperationException("插件 id 须为小写字母、数字或连字符");
        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 64 || manifest.Name.Any(char.IsControl))
            throw new InvalidOperationException("插件名称无效");
        if (string.IsNullOrWhiteSpace(manifest.Version) || manifest.Version.Length > 32 || manifest.Version.Any(char.IsControl))
            throw new InvalidOperationException("插件版本号无效");
        if (string.IsNullOrWhiteSpace(manifest.Entry) || !manifest.Entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("插件入口必须为 .dll 文件");
        if (string.IsNullOrWhiteSpace(manifest.Type) || manifest.Type.Length > 256 || manifest.Type.Any(char.IsControl))
            throw new InvalidOperationException("插件入口类型名无效");
        _ = ResolveEntryPath(directory, manifest.Entry);
        return manifest with
        {
            Name = manifest.Name.Trim(),
            Version = manifest.Version.Trim(),
            Description = (manifest.Description ?? "").Trim()
        };
    }

    static string ResolveEntryPath(string directory, string entry)
    {
        if (Path.IsPathRooted(entry)) throw new InvalidOperationException("插件入口不允许使用绝对路径");
        var root = Path.GetFullPath(directory);
        var full = Path.GetFullPath(Path.Combine(root, entry));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("插件入口超出插件目录范围");
        return full;
    }

    static DateTime EntryTimestamp(string directory, string entry)
    {
        try
        {
            var path = ResolveEntryPath(directory, entry);
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
        }
        catch { return default; }
    }

    static void MountSlot(Slot slot)
    {
        UnloadSlot(slot);
        try
        {
            var dllPath = ResolveEntryPath(slot.Directory, slot.Manifest.Entry);
            if (!File.Exists(dllPath))
                throw new FileNotFoundException($"找不到插件文件 {slot.Manifest.Entry}");
            var alc = new PluginLoadContext(slot.Directory);
            try
            {
                var asm = alc.LoadEntry(dllPath);
                var type = asm.GetType(slot.Manifest.Type, throwOnError: false)
                    ?? throw new InvalidOperationException($"未找到插件类型 {slot.Manifest.Type}");
                if (!typeof(ITodoFlyPlugin).IsAssignableFrom(type))
                    throw new InvalidOperationException("插件类型未实现 ITodoFlyPlugin 接口");
                if (Activator.CreateInstance(type) is not ITodoFlyPlugin instance)
                    throw new InvalidOperationException("无法创建插件实例");
                instance.Initialize(new HostContext(slot.Directory));
                slot.Context = alc;
                slot.Instance = instance;
                slot.State = PluginState.Active;
                slot.Error = null;
                slot.EntryStamp = File.GetLastWriteTimeUtc(dllPath);
            }
            catch
            {
                alc.Unload();
                throw;
            }
        }
        catch (Exception ex)
        {
            slot.State = PluginState.Faulted;
            slot.Error = ShortError(ex);
        }
    }

    static void UnloadSlot(Slot slot)
    {
        if (slot.Instance != null)
        {
            try { slot.Instance.Dispose(); } catch { }
            slot.Instance = null;
        }
        if (slot.Context != null)
        {
            try { slot.Context.Unload(); } catch { }
            slot.Context = null;
        }
    }

    static void CopyPluginDirectory(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            File.Copy(file, Path.Combine(targetDir, info.Name), true);
        }
        foreach (var sub in Directory.GetDirectories(sourceDir))
        {
            var info = new DirectoryInfo(sub);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (info.Name is "bin" or "obj" or ".git") continue;
            CopyPluginDirectory(sub, Path.Combine(targetDir, info.Name));
        }
    }

    internal static bool IsSafeHttpsUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > 2048 || url.Any(char.IsControl))
            return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Scheme == Uri.UriSchemeHttps &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            !string.IsNullOrWhiteSpace(uri.Host);
    }

    internal static bool IsAllowedActionUrl(string pluginId, string? url) =>
        IsSafeHttpsUrl(url) || (pluginId == "thu-homework" && url != null &&
            Regex.IsMatch(url, @"\Ahttp://166\.111\.236\.164:6080/tyche/#!html/Task\.html&gid=[1-9][0-9]{0,17}&tid=[1-9][0-9]{0,17}\z"));

    static TaskAction? SanitizeAction(string pluginId, TaskAction? action)
    {
        if (action == null || string.IsNullOrWhiteSpace(action.Label) || !IsAllowedActionUrl(pluginId, action.Url))
            return null;
        var label = action.Label.Trim();
        if (label.Length > 48 || label.Any(char.IsControl)) return null;
        return action with
        {
            Label = label,
            Tooltip = CleanText(action.Tooltip, 160),
            Subtitle = CleanText(action.Subtitle, 80),
            AccentLight = CleanHex(action.AccentLight),
            AccentDark = CleanHex(action.AccentDark)
        };
    }

    static string? CleanText(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Any(char.IsControl)) return null;
        return trimmed.Length > maxLen ? trimmed[..maxLen] : trimmed;
    }

    static string? CleanHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var s = hex.Trim().TrimStart('#');
        return s.Length == 6 && s.All(Uri.IsHexDigit) ? s.ToUpperInvariant() : null;
    }

    static string ShortError(Exception ex)
    {
        var msg = ex.GetBaseException().Message;
        return string.IsNullOrWhiteSpace(msg) ? ex.GetType().Name : msg.Length > 96 ? msg[..96] : msg;
    }
}

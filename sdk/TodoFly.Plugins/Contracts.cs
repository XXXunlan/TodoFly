namespace TodoFly.Plugins;

/// <summary>Read-only task snapshot passed to mounted TodoFly plugins.</summary>
public sealed record TodoFlyTask(
    string Id,
    string Title,
    string ProjectId,
    string ProjectName,
    int Priority,
    string? Due,
    string Details,
    string? Rule,
    string? Deadline,
    DateTime? Created);

/// <summary>An HTTPS quick-jump action contributed by a plugin.</summary>
public sealed record TaskAction(
    string Label,
    string Url,
    string? Tooltip = null,
    string? Subtitle = null,
    string? AccentLight = null,
    string? AccentDark = null);

/// <summary>Per-task visual and action overrides returned by a plugin.</summary>
public sealed record TaskDecoration(
    bool HidePriority = false,
    TaskAction? RowAction = null,
    TaskAction? DetailAction = null);

/// <summary>Outcome reported by a plugin when invoked during a manual refresh.</summary>
public sealed record PluginRefreshResult(
    bool Triggered,
    bool Succeeded = true,
    string? Message = null);

/// <summary>Host services provided to a mounted TodoFly plugin.</summary>
public interface IPluginHost
{
    /// <summary>Directory where this plugin's manifest and files are installed.</summary>
    string PluginDirectory { get; }

    /// <summary>Local application data root (%LOCALAPPDATA% or isolated test root).</summary>
    string LocalAppDataDirectory { get; }

    /// <summary>TodoFly's own local data directory.</summary>
    string TodoFlyDataDirectory { get; }

    /// <summary>Decrypts CurrentUser DPAPI bytes using the host's security context, or returns null on failure.</summary>
    byte[]? UnprotectCurrentUser(byte[] protectedBytes);
}

/// <summary>Contract implemented by dynamically loaded TodoFly task plugins.</summary>
public interface ITodoFlyPlugin : IDisposable
{
    /// <summary>Called once right after the plugin is mounted.</summary>
    void Initialize(IPluginHost host);

    /// <summary>Optional hook invoked when TodoFly rescans plugins or refreshes tasks.</summary>
    void Reload() { }

    /// <summary>Optional concise status message shown in Settings.</summary>
    string? StatusText => null;

    /// <summary>Optional short status text displayed in TodoFly while RefreshAsync runs.</summary>
    string? RefreshingStatusText => null;

    /// <summary>
    /// Optional async hook invoked when the user triggers a manual refresh (↻ button or F5) in TodoFly.
    /// Runs before TodoFly pulls tasks from Todoist so freshly synced items appear immediately.
    /// </summary>
    Task<PluginRefreshResult?> RefreshAsync(CancellationToken cancellationToken)
        => Task.FromResult<PluginRefreshResult?>(null);

    /// <summary>Returns decoration for a matching task, or null to keep the default TodoFly UI.</summary>
    TaskDecoration? Decorate(TodoFlyTask task);
}

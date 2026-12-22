using System.Text;
using TodoFly.Plugins;

namespace TodoFly.Test.SamplePlugin;

public sealed class SampleAdapter : ITodoFlyPlugin
{
    IPluginHost? host;
    int reloads;
    string? secretBanner;

    public string? StatusText => secretBanner ?? $"已重载 {reloads} 次";
    public string? RefreshingStatusText => "正在刷新示例插件…";

    public void Initialize(IPluginHost pluginHost)
    {
        host = pluginHost;
        Reload();
    }

    public async Task<PluginRefreshResult?> RefreshAsync(CancellationToken cancellationToken)
    {
        if (host == null) return null;
        var modeFile = Path.Combine(host.LocalAppDataDirectory, "SamplePlugin", "refresh-mode.txt");
        if (!File.Exists(modeFile)) return null;
        var mode = (await File.ReadAllTextAsync(modeFile, cancellationToken)).Trim();
        await File.AppendAllTextAsync(Path.Combine(host.LocalAppDataDirectory, "SamplePlugin", "refresh.log"), mode + "\n", cancellationToken);
        if (mode == "throw") throw new InvalidOperationException("refresh boom");
        if (mode == "fail") return new PluginRefreshResult(true, false, "示例刷新失败");
        if (mode == "offline") return new PluginRefreshResult(false, true, "未连接示例服务");
        await Task.Delay(25, cancellationToken);
        return new PluginRefreshResult(true, true, "已刷新示例插件");
    }

    public void Reload()
    {
        reloads++;
        if (host == null) return;
        var file = Path.Combine(host.LocalAppDataDirectory, "SamplePlugin", "state.dat");
        if (!File.Exists(file)) { secretBanner = null; return; }
        var bytes = host.UnprotectCurrentUser(File.ReadAllBytes(file));
        secretBanner = bytes == null ? null : Encoding.UTF8.GetString(bytes);
    }

    public TaskDecoration? Decorate(TodoFlyTask task)
    {
        if (task.Details.Contains("trigger:throw", StringComparison.Ordinal))
            throw new InvalidOperationException("simulated plugin failure");
        if (task.Details.Contains("trigger:unsafe-url", StringComparison.Ordinal))
        {
            return new TaskDecoration(
                HidePriority: false,
                RowAction: new TaskAction("危险链接", "javascript:alert(1)"),
                DetailAction: new TaskAction("本地文件", "file:///C:/Windows/win.ini"));
        }
        if (task.Details.Contains("同步标识：sample:", StringComparison.Ordinal))
        {
            var id = task.Details.Split("同步标识：sample:", 2)[1].Split('\n')[0].Trim();
            var url = "https://example.edu.cn/submit/" + Uri.EscapeDataString(id);
            return new TaskDecoration(
                HidePriority: task.Priority == 2,
                RowAction: new TaskAction("去提交", url, "直达示例提交页", AccentLight: "1D63D5", AccentDark: "82B4FF"),
                DetailAction: new TaskAction("前往示例平台提交", url, "直达示例提交页", "直达提交页", "1D63D5", "82B4FF"));
        }
        return null;
    }

    public void Dispose()
    {
        host = null;
    }
}

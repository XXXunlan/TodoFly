using System.Threading;
namespace TodoFly;

internal static class Program
{
    const string Name = @"Local\TodoFly.31d4a0";
    static string? ConsumePendingLink()
    {
        var path = Vault.FileFor("pending-link.txt");
        if (!File.Exists(path)) return null;
        try
        {
            var raw = File.ReadAllText(path).Trim();
            File.Delete(path);
            return ThuLink.IsValidExtensionId(raw) ? raw : null;
        }
        catch { return null; }
    }

    [STAThread]
    static void Main(string[] args)
    {
        string? linkExt = null;
        foreach (var arg in args)
        {
            var parsed = ThuLink.ParseLinkUri(arg);
            if (parsed != null) { linkExt = parsed; break; }
        }
        using var mutex = new Mutex(true, Name, out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Show");
        using var link = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Link");
        using var stop = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Stop");
        if (args.Contains("--exit")) { stop.Set(); return; }
        if (!first)
        {
            if (linkExt != null)
            {
                try
                {
                    Directory.CreateDirectory(Vault.Home);
                    File.WriteAllText(Vault.FileFor("pending-link.txt"), linkExt);
                    link.Set();
                }
                catch { show.Set(); }
                return;
            }
            if (!args.Contains("--silent")) show.Set();
            return;
        }
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var fly = new Flyout();
        app.MainWindow = fly;
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.InvokeAsync(() => fly.Reveal()), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(link, (_, _) => app.Dispatcher.InvokeAsync(() =>
        {
            var id = ConsumePendingLink();
            if (id != null) fly.OpenThuLink(id, fromProtocol: true);
            else fly.Reveal();
        }), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => app.Dispatcher.InvokeAsync(fly.Quit), null, -1, true);
        app.Exit += (_, _) => fly.Cleanup();
        fly.Start(args.Contains("--silent") && linkExt == null, linkExt);
        app.Run();
        mutex.ReleaseMutex();
    }
}

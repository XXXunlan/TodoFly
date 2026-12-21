using System.Threading;
namespace TodoFly;

internal static class Program
{
    const string Name = @"Local\TodoFly.31d4a0";
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, Name, out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Show");
        using var stop = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Stop");
        if (args.Contains("--exit")) { stop.Set(); return; }
        if (!first) { if (!args.Contains("--silent")) show.Set(); return; }
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var fly = new Flyout();
        app.MainWindow = fly;
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.InvokeAsync(() => fly.Reveal()), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => app.Dispatcher.InvokeAsync(fly.Quit), null, -1, true);
        app.Exit += (_, _) => fly.Cleanup();
        fly.Start(args.Contains("--silent"));
        app.Run();
        mutex.ReleaseMutex();
    }
}

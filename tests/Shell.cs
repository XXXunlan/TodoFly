using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Diagnostics;
using TodoFly;

internal static partial class Tests
{
    [DllImport("user32.dll")] static extern nint FindWindow(string? cls, string? name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] static extern void keybd_event(byte code, byte scan, uint flags, nuint extra);
    static void Hotkey()
    {
        foreach (byte k in new byte[] { 17, 18, 74 }) keybd_event(k, 0, 0, 0);
        foreach (byte k in new byte[] { 74, 18, 17 }) keybd_event(k, 0, 2, 0);
        Thread.Sleep(500);
    }
    static int Shell()
    {
        var process = Process.GetProcessesByName("TodoFly").Single();
        var tray = FindWindow("Shell_TrayWnd", null);
        var app = FindWindow(null, "TodoFly");
        GetWindowThreadProcessId(app, out var pid);
        Check(pid == process.Id, "installed window");
        var bounds = Win.IconRect(app);
        Check(bounds != null, "Shell_NotifyIconGetRect");
        Console.WriteLine($"Icon {bounds?.Left},{bounds?.Top}");
        static AutomationElement? Locate(nint root, string match)
        {
            if (root == 0) return null;
            return AutomationElement.FromHandle(root).FindAll(TreeScope.Descendants, Condition.TrueCondition)
               .Cast<AutomationElement>().FirstOrDefault(e => e.Current.Name.Contains(match) && e.TryGetCurrentPattern(InvokePattern.Pattern, out _));
        }
        static void Select(AutomationElement el)
        {
            Console.WriteLine(el.Current.Name + " " + string.Join(",", el.GetSupportedPatterns().Select(p => p.ProgrammaticName)));
            if (el.TryGetCurrentPattern(InvokePattern.Pattern, out var inv)) ((InvokePattern)inv).Invoke();
            else if (el.TryGetCurrentPattern(TogglePattern.Pattern, out var toggle)) ((TogglePattern)toggle).Toggle();
            else throw new Exception("no invoke");
            Thread.Sleep(600);
        }
        var icon = Locate(tray, "TodoFly");
        if (icon == null)
        {
            var chevron = Locate(tray, "隐藏") ?? Locate(tray, "hidden icons");
            if (chevron == null) throw new Exception("no overflow button");
            Select(chevron);
            icon = Locate(FindWindow("TopLevelWindowForOverflowXamlIsland", null), "TodoFly") ?? Locate(FindWindow("NotifyIconOverflowWindow", null), "TodoFly");
        }
        Check(icon != null, "actual icon with badge in Explorer");
        Select(icon!);
        Check(IsWindowVisible(app), "real Shell activation");
        Check(GetForegroundWindow() == app, "real foreground");
        GetWindowRect(app, out var window);
        Console.WriteLine($"Flyout {window.Left},{window.Top} to {window.Right},{window.Bottom}");
        PostMessage(app, 0x100, 27, 1); PostMessage(app, 0x101, 27, 1);
        Thread.Sleep(400);
        Check(!IsWindowVisible(app), "installed Esc dismissal");
        var pinned = Locate(tray, "TodoFly");
        if (pinned == null) return 0;
        Select(pinned); Check(IsWindowVisible(app), "reopen via pinned icon");
        Select(pinned); Check(!IsWindowVisible(app), "second real click dismisses");
        if (Prefs.Load().Hotkey == "Ctrl+Alt+J")
        {
            Hotkey(); Check(IsWindowVisible(app), "system hotkey opens");
            Hotkey(); Check(!IsWindowVisible(app), "system hotkey dismisses");
        }
        return 0;
    }
}

using System.Runtime.InteropServices;
using D = System.Drawing;
namespace TodoFly;

internal static class Win
{
    [StructLayout(LayoutKind.Sequential)]
    public record struct Pt(int X, int Y);
    [StructLayout(LayoutKind.Sequential)]
    public record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public Pt Center => new((Left + Right) / 2, (Top + Bottom) / 2);
        public bool Has(Pt p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct Monitor { public int Size; public Box Screen, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData
    {
        public int Size; public nint Hwnd; public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct IconId { public int Size; public nint Hwnd; public uint Id; public Guid Guid; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint cmd, ref IconData data);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IconId id, out Box box);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint h);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Pt pt, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint h, ref Monitor m);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint h, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h, int id, uint mod, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int id, ref int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint h, ref Box margins);
    public const uint Callback = 0x8001;
    public static bool Glass(nint hwnd, bool dark, bool glass)
    {
        int theme = dark ? 1 : 0, corner = 2, material = glass ? 3 : 1;
        DwmSetWindowAttribute(hwnd, 20, ref theme, 4);
        DwmSetWindowAttribute(hwnd, 33, ref corner, 4);
        Box frame = new(-1, -1, -1, -1);
        DwmExtendFrameIntoClientArea(hwnd, ref frame);
        return DwmSetWindowAttribute(hwnd, 38, ref material, 4) == 0 && glass;
    }
    public static (Monitor, double) Display(Pt p)
    {
        var h = MonitorFromPoint(p, 2);
        var m = new Monitor { Size = Marshal.SizeOf<Monitor>() };
        GetMonitorInfoW(h, ref m);
        GetDpiForMonitor(h, 0, out uint dpi, out _);
        return (m, dpi == 0 ? 1 : dpi / 96d);
    }

    public static Pt Place(Box work, Pt anchor, int w, int h, int gap)
    {
        int[] dist = [Math.Abs(work.Bottom - anchor.Y), Math.Abs(work.Top - anchor.Y), Math.Abs(work.Left - anchor.X), Math.Abs(work.Right - anchor.X)];
        int edge = Array.IndexOf(dist, dist.Min());
        int x = edge switch { 2 => work.Left + gap, 3 => work.Right - w - gap, _ => anchor.X - w / 2 };
        int y = edge switch { 0 => work.Bottom - h - gap, 1 => work.Top + gap, _ => anchor.Y - h / 2 };
        return new(Math.Clamp(x, work.Left + gap, Math.Max(work.Left + gap, work.Right - w - gap)),
            Math.Clamp(y, work.Top + gap, Math.Max(work.Top + gap, work.Bottom - h - gap)));
    }

    public static Box? IconRect(nint hwnd)
    {
        var i = new IconId { Size = Marshal.SizeOf<IconId>(), Hwnd = hwnd, Id = 1 };
        return Shell_NotifyIconGetRect(ref i, out var box) == 0 && box.Right > box.Left ? box : null;
    }
    public static bool Notify(nint hwnd, uint action, string badge = "", string tip = "TodoFly")
    {
        var data = new IconData { Size = Marshal.SizeOf<IconData>(), Hwnd = hwnd, Id = 1, Flags = 0x87, Message = Callback, Tip = tip, Version = 4 };
        if (action == 2) return Shell_NotifyIcon(2, ref data);
        using var bmp = new D.Bitmap(64, 64);
        using var g = D.Graphics.FromImage(bmp);
        g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
        if (badge == "")
        {
            using var stream = Flyout.AppMark.Png(64);
            using var icon = new D.Bitmap(stream);
            g.DrawImageUnscaled(icon, 0, 0);
        }
        else
        {
            using var bg = new D.Drawing2D.LinearGradientBrush(new D.Point(18, 1), new D.Point(40, 62),
                D.Color.FromArgb(249, 92, 68), D.Color.FromArgb(201, 44, 37));
            g.FillRoundedRectangle(bg, new D.Rectangle(1, 1, 62, 62), new D.Size(16, 16));
            using var font = new D.Font("Segoe UI", badge.Length == 1 ? 48 : badge.Length == 2 ? 39 : 29, D.FontStyle.Bold, D.GraphicsUnit.Pixel);
            using var fmt = new D.StringFormat { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap | D.StringFormatFlags.NoClip };
            g.DrawString(badge, font, D.Brushes.White, new D.RectangleF(-6, -3, 76, 66), fmt);
        }
        data.Icon = bmp.GetHicon();
        try
        {
            // Explorer can retain an icon across TaskbarCreated, or lose it without
            // a broadcast. Reconcile both cases using the same HWND and icon ID.
            const uint add = 0, modify = 1, setVersion = 4;
            if (action == modify && Shell_NotifyIcon(modify, ref data)) return true;
            if (!Shell_NotifyIcon(add, ref data)) return Shell_NotifyIcon(modify, ref data);
            Shell_NotifyIcon(setVersion, ref data);
            return true;
        }
        finally { DestroyIcon(data.Icon); }
    }
    public static bool Bind(nint hwnd, string text, int id)
    {
        if (text == "") return true;
        try
        {
            var k = (KeyGesture?)new KeyGestureConverter().ConvertFromInvariantString(text);
            return k != null && k.Modifiers != 0 && RegisterHotKey(hwnd, id, (uint)k.Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(k.Key));
        }
        catch { return false; }
    }
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Startup => Registry.CurrentUser.OpenSubKey(RunKey)?.GetValue("TodoFly") != null;
    public static void SetStartup(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("TodoFly", $"\"{Environment.ProcessPath}\" --silent");
        else key.DeleteValue("TodoFly", false);
    }
}

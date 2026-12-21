using System.Windows.Media.Animation;
namespace TodoFly;

internal partial class Flyout
{
    internal const int UndoMilliseconds = 6000;
    internal sealed record CloseIntent(Entry Task, DateTime Until, string Id);
    sealed record Outbox(string Owner, List<CloseIntent> Entries);
    readonly List<CloseIntent> undo = [];
    readonly HashSet<string> submitting = [];
    Border? undoHost;
    bool restored;
    bool HasClose(string id) => completing.Contains(id) || undo.Any(t => t.Task.Id == id);
    bool SaveQueue()
    {
        try
        {
            if (undo.Count == 0) File.Delete(Vault.FileFor("undo.dat"));
            else Vault.Save("undo.dat", JsonSerializer.SerializeToUtf8Bytes(new Outbox(api.Data.Owner, undo)));
            return true;
        }
        catch { Message("无法保存完成记录，请重试"); return false; }
    }
    void Recover()
    {
        if (restored || !api.Connected || api.Data.Cursor == "*") return;
        restored = true;
        try
        {
            if (!File.Exists(Vault.FileFor("undo.dat"))) return;
            var old = JsonSerializer.Deserialize<Outbox>(Vault.Read("undo.dat"));
            if (old == null || old.Owner != api.Data.Owner) return;
            foreach (var t in old.Entries)
            {
                if (!StillSame(t)) continue;
                undo.Add(t);
                _ = SendWhenDue(t);
            }
            SaveQueue();
        }
        catch { alert = "上次的完成记录无法恢复，请核对任务"; }
    }
    bool StillSame(CloseIntent intent)
    {
        var old = intent.Task;
        var current = api.Data.Items.GetValueOrDefault(old.Id);
        return current != null && current.Title == old.Title && current.Due == old.Due &&
            current.Rule == old.Rule && current.Project == old.Project && current.Deadline == old.Deadline;
    }
    async Task SendWhenDue(CloseIntent intent)
    {
        var delay = intent.Until - DateTime.UtcNow;
        await Task.Delay(Math.Clamp((int)Math.Ceiling(delay.TotalMilliseconds), 1, UndoMilliseconds));
        if (!undo.Contains(intent)) return;
        submitting.Add(intent.Id);
        ShowUndo();
        await gate.WaitAsync();
        try
        {
            if (!StillSame(intent))
            {
                alert = "任务已在别处变更，未重复完成"; return;
            }
            await api.Pull("item_close", new() { { "id", intent.Task.Id } }, intent.Id);
            info = "已同步完成记录";
        }
        catch (Exception e)
        {
            alert = e is ApiFailure ? e.Message : "完成状态未确认，请刷新核对";
        }
        finally
        {
            submitting.Remove(intent.Id); undo.Remove(intent);
            SaveQueue(); gate.Release();
            Recount();
            if (IsVisible && !closing && page == Page.Home && completing.Count == 0) Home(true);
            else ShowUndo();
            Status();
        }
    }
    void UndoLatest()
    {
        var ticket = undo.LastOrDefault(t => !submitting.Contains(t.Id) && t.Until > DateTime.UtcNow);
        if (ticket == null) return;
        undo.Remove(ticket);
        if (!SaveQueue())
        {
            undo.Add(ticket); return;
        }
        alert = ""; info = "已撤销完成";
        Recount();
        if (page == Page.Home) Home(true); else { ShowUndo(); Status(); }
    }

    void ShowUndo()
    {
        if (undoHost != null) layout.Children.Remove(undoHost);
        undoHost = null;
        scroller.Margin = new(0);
        if (!IsVisible || closing) return;
        var ticket = undo.LastOrDefault(t => !submitting.Contains(t.Id) && t.Until > DateTime.UtcNow);
        if (ticket == null) return;
        double remaining = Math.Clamp((ticket.Until - DateTime.UtcNow).TotalMilliseconds, 1, UndoMilliseconds);
        var dock = new DockPanel { Margin = new(12, 3, 6, 3) };
        var accent = Ink(dark ? "146C52" : "88E5C1");
        var fg = Ink(dark ? "212327" : "FFFFFF");
        var tick = Glyph("\uE73E", 15, accent); tick.Margin = new(0, 0, 9, 0);
        PlaceIn(dock, tick, Dock.Left);
        var back = Tap(Label("撤销", 13, accent, true), "撤销完成", UndoLatest, 54);
        back.ToolTip = "撤销完成   Ctrl+Z";
        PlaceIn(dock, back, Dock.Right);
        var message = Label("已完成  " + ticket.Task.Title, 13, fg);
        dock.Children.Add(message);
        var root = new Grid();
        root.Children.Add(dock);
        var progress = new ScaleTransform(remaining / UndoMilliseconds, 1);
        var track = new Border { Height = 2, Background = accent, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(9, 0, 9, 0), RenderTransform = progress };
        root.Children.Add(track);
        if (Animate) progress.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(remaining)));
        undoHost = Box(root, Ink(dark ? "F1F2F3" : "27292D"), null, 8);
        undoHost.VerticalAlignment = VerticalAlignment.Bottom;
        undoHost.Margin = new(14, 0, 14, 0);
        scroller.Margin = new(0, 0, 0, 44);
        Section(undoHost, 1);
        if (Animate) Enter(undoHost, 0, 7, 155);
    }
}

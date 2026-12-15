using OrbitDrop.Core;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Toasts;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>
/// 1.0.5 · What's using this file? A card names the apps that have the file open, with "Close" for each (the app's
/// own close, so it can still ask to save). If an app is still open a few seconds later, a second card offers to bring
/// it to the front or force it closed (unsaved work lost, said plainly). File Explorer is never closed: when it's the
/// one holding the file (a preview or a thumbnail), the card says how to let go of it.
/// </summary>
public partial class App
{
    private async Task<(bool, object?)> ShowWhoIsUsingAsync(FileSet files)
    {
        var anchor = ScreenInfo.CursorPosition;
        var card = _toasts.ShowProgress(anchor);
        card.SetRunning(Loc.T("Looking"), Loc.T("Asking Windows which apps have it open…"), 0, indeterminate: true);
        IReadOnlyList<FileUser> users = [];
        try { users = await Task.Run(() => FileLocks.Who(files)); }
        catch (Exception ex) { Log.Warn($"Who's using it: {ex.Message}"); }
        Log.Info($"Who's using it: {users.Count} app(s)");
        ShowUsers(card, files, users);
        return (false, null);
    }

    private void ShowUsers(ToastWindow card, FileSet files, IReadOnlyList<FileUser> users)
    {
        string what = files.Count == 1 ? Path.GetFileName(files[0].TrimEnd('\\')) : Loc.T(string.Format("{0} files", files.Count));
        if (users.Count == 0)
        {
            card.SetResult(ToastKind.Success, Loc.T("Nothing is using it"), Loc.F("No app has {0} open right now. You can move, rename or delete it.", what), canShow: false, TimeSpan.FromSeconds(6));
            return;
        }
        var apps = users.Where(u => !u.IsExplorer).ToList();
        string names = string.Join(", ", users.Select(u => u.IsExplorer ? Loc.T("File Explorer") : u.Name).Distinct());
        string detail = apps.Count > 0
            ? Loc.T("Close it, then try again. If it asks to save, save first.")
            : Loc.T("File Explorer is showing a preview of it. Close the preview pane (Alt + P) or that folder's window, then try again.");
        if (apps.Count > 0 && users.Any(u => u.IsExplorer)) detail += " " + Loc.T("File Explorer is also showing a preview of it (Alt + P closes the preview pane).");
        card.SetResult(ToastKind.Warning, Loc.F("Used by {0}", names), detail, canShow: false, TimeSpan.Zero);
        card.SetLinks(apps.Take(2).Select(u => (Loc.F("Close {0}", u.Name), (Action)(() => _ = CloseUserAsync(files, u)))).ToArray());
    }

    private async Task CloseUserAsync(FileSet files, FileUser user)
    {
        bool asked = FileLocks.AskToClose(user);
        Log.Info($"Who's using it: asked an app to close ({(asked ? "it has a window" : "no window")})");
        await Task.Delay(TimeSpan.FromSeconds(3));
        var still = await Task.Run(() => FileLocks.Who(files));
        var anchor = ScreenInfo.CursorPosition;
        if (!still.Any(u => u.ProcessId == user.ProcessId))
        {
            ShowUsers(_toasts.ShowProgress(anchor), files, still);
            return;
        }
        var card = _toasts.ShowProgress(anchor);
        card.SetResult(ToastKind.Warning, Loc.F("{0} is still open", user.Name),
            asked ? Loc.T("It may be asking you to save. Answer it, or force it closed (anything not saved in it is lost).")
                  : Loc.T("It has no window to close. Force it closed to let go of the file (anything not saved in it is lost)."),
            canShow: false, TimeSpan.Zero);
        var links = new List<(string, Action)>();
        if (asked) links.Add((Loc.T("Show it"), (Action)(() => FileLocks.Show(user))));
        if (!user.IsService) links.Add((Loc.T("Force close"), (Action)(() =>
        {
            bool done = FileLocks.ForceClose(user);
            Log.Info($"Who's using it: force close {(done ? "worked" : "failed")}");
            _ = Task.Run(() => FileLocks.Who(files)).ContinueWith(t => Dispatcher.BeginInvoke(() => ShowUsers(_toasts.ShowProgress(ScreenInfo.CursorPosition), files, t.Result)), TaskScheduler.Default);
        })));
        card.SetLinks(links.ToArray());
    }
}

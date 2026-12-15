using System.Runtime.InteropServices;
using System.Windows.Automation;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// What File Explorer and the desktop have under the pointer and under the keyboard, asked through UI Automation (the
/// way a screen reader asks). Two questions:
/// <list type="bullet">
/// <item><see cref="PickAsync"/>: "Use the file under the pointer" (Settings › Shortcuts). The file the pointer rests
/// on gets selected, as a click would, so the wheel's key works on it without clicking first.</item>
/// <item><see cref="KeyboardOnAnItemAsync"/>: whether Ctrl + C could copy a file right now, before OrbitDrop presses it
/// in the views that only share their selection that way (Home, Gallery).</item>
/// </list>
/// UI Automation is asked on a background thread (from the app's own thread it can stall for seconds) and given a
/// fraction of a second: with no answer in time, the caller carries on as if the question hadn't been asked.
/// </summary>
public static class ExplorerPointer
{
    /// <summary>The window the pointed file is in, and whether it was already part of the selection (then nothing changed).</summary>
    public sealed record Pick(IntPtr Window, bool WasSelected);

    /// <summary>What happened, for the log (never a file name).</summary>
    public static string LastResult { get; private set; } = "";

    /// <summary>The top-level window under a point is File Explorer or the desktop.</summary>
    public static bool IsFileWindow(IntPtr window) => Win32.ClassNameOf(window) is "CabinetWClass" or "Progman" or "WorkerW";

    /// <summary>
    /// Selects the file under the pointer in File Explorer or on the desktop, the way a click would: one that isn't
    /// selected becomes the only selection, one of several selected files leaves them all selected. Null when the
    /// pointer isn't on a file there (or File Explorer didn't answer in time): nothing was changed.
    /// </summary>
    public static Task<Pick?> PickAsync(int timeoutMs = 400)
    {
        if (!Win32.GetCursorPos(out var at)) { LastResult = "no pointer position"; return Task.FromResult<Pick?>(null); }
        return PickAtAsync(at, timeoutMs);
    }

    /// <summary><see cref="PickAsync"/> for a given point on the screen (physical pixels), where the pointer would be.</summary>
    public static async Task<Pick?> PickAtAsync(Win32.POINT at, int timeoutMs = 400)
    {
        IntPtr under = Win32.WindowFromPoint(at);
        IntPtr window = under == IntPtr.Zero ? IntPtr.Zero : GetAncestor(under, GA_ROOT);
        if (!IsFileWindow(window)) { LastResult = "the pointer isn't over File Explorer or the desktop"; return null; }

        var work = Task.Run(() => Find(at));
        if (await Task.WhenAny(work, Task.Delay(timeoutMs)) != work)
        {
            LastResult = "File Explorer took too long to say what's under the pointer";
            return null;
        }
        Found? found;
        try { found = await work; }
        catch (Exception ex) { LastResult = $"couldn't ask what's under the pointer: {ex.Message}"; return null; }
        if (found is null) return null;
        if (found.Selected) { LastResult = "the file under the pointer was already selected"; return new Pick(window, true); }
        // Selected by File Explorer itself (a few milliseconds), back on the app's thread. UI Automation's own Select
        // waits two seconds on a window that isn't in front.
        if (!ExplorerSelection.SelectAt(window, found.Row, found.Name)) { LastResult = ExplorerSelection.LastResult; return null; }
        LastResult = "selected the file under the pointer";
        return new Pick(window, false);
    }

    /// <summary>The file's row in the list (File Explorer numbers them from 0, as shown), its name there, and whether it's selected.</summary>
    private sealed record Found(int Row, string Name, bool Selected);

    private static Found? Find(Win32.POINT at)
    {
        var item = ItemOf(AutomationElement.FromPoint(new System.Windows.Point(at.X, at.Y)));
        if (item is null) { LastResult = "the pointer isn't on a file"; return null; }
        // File Explorer's new Home page shows files that another app can't select: there the selection is used as it is.
        if (!item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern)) { LastResult = "the file under the pointer can't be selected from outside (Home)"; return null; }
        if (!int.TryParse(item.Current.AutomationId, out int row)) { LastResult = "this view doesn't number its files"; return null; }
        return new Found(row, item.Current.Name, ((SelectionItemPattern)pattern).Current.IsSelected);
    }

    /// <summary>
    /// Whether the keyboard is on a file (in the window in front), so Ctrl + C would copy it. False when it's in the
    /// address bar, on a button, on the empty list: then there's nothing to copy, and no point waiting for a copy.
    /// Null when the question got no answer in time.
    /// </summary>
    public static async Task<bool?> KeyboardOnAnItemAsync(int timeoutMs = 250)
    {
        var work = Task.Run(() => ItemOf(AutomationElement.FocusedElement) is not null);
        if (await Task.WhenAny(work, Task.Delay(timeoutMs)) != work) return null;
        try { return await work; }
        catch { return null; }
    }

    /// <summary>
    /// The file an element belongs to: itself, or a few steps up (the pointer usually rests on the name or the icon
    /// inside the file's row). Files are list items in every view (rows of a table in some); folders in the left pane
    /// are tree items, and tabs are tab items, so those never count.
    /// </summary>
    private static AutomationElement? ItemOf(AutomationElement? element)
    {
        var walker = TreeWalker.ControlViewWalker;
        for (int up = 0; element is not null && up < 6; up++)
        {
            var type = element.Current.ControlType;
            if (type == ControlType.ListItem || type == ControlType.DataItem) return element;
            if (type == ControlType.Window || type == ControlType.Tree || type == ControlType.TreeItem || type == ControlType.Tab || type == ControlType.TabItem
                || type == ControlType.Menu || type == ControlType.MenuItem || type == ControlType.ToolBar) return null;
            element = walker.GetParent(element);
        }
        return null;
    }

    private const uint GA_ROOT = 2;

    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}

using System.Runtime.InteropServices;
using System.Windows.Threading;
using OrbitDrop.Infrastructure;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>
/// 1.0 · Re-sort after a rename (Settings › Shortcuts, off until switched on; a user, "File Explorer Reloading": "for a
/// long time I've wanted my renamed items to move to the proper position after renaming them"). File Explorer leaves a
/// renamed file where it was until F5. With this on, OrbitDrop notices the rename box closing in a File Explorer window,
/// waits for the new name to be in, refreshes only that window's list (no key is pressed), and selects the file again
/// so it's in view where it now belongs. Never while a mouse button is held, and never in a window that isn't in front.
/// </summary>
public partial class App
{
    private DispatcherTimer? _resortWatch;
    private IntPtr _renamingIn;

    private void ApplyResort()
    {
        if (_settings.ResortAfterRename && !_testProfile)
        {
            _resortWatch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) => WatchRename(), Dispatcher);
            _resortWatch.Start();
            Log.Info("Re-sort after a rename: on");
        }
        else
        {
            _resortWatch?.Stop();
            _renamingIn = IntPtr.Zero;
        }
    }

    private void WatchRename()
    {
        IntPtr now = FocusFollowsMouse.RenameBoxWindow();
        if (now != IntPtr.Zero) { _renamingIn = now; return; }
        if (_renamingIn == IntPtr.Zero) return;
        IntPtr window = _renamingIn;
        _renamingIn = IntPtr.Zero;
        // The new name goes in when the box closes; File Explorer shows it a moment later.
        After(TimeSpan.FromMilliseconds(450), () => Resort(window));
    }

    private void Resort(IntPtr window)
    {
        if (GetForegroundWindow() != window || FocusFollowsMouse.RenameBoxInFront() || ButtonHeld()) return;
        string? name = ExplorerSelection.FocusedName(window);
        if (!ExplorerSelection.RefreshList(window)) { Log.Info($"Re-sort after a rename: {ExplorerSelection.LastResult}"); return; }
        if (name is not null) After(TimeSpan.FromMilliseconds(400), () => ExplorerSelection.Reselect(window, name));
        Log.Info("Re-sort after a rename: refreshed the folder");
    }

    private static bool ButtonHeld() => (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}

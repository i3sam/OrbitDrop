using System.Runtime.InteropServices;
using System.Text;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// 0.9.6 · Focus follows the mouse (Discord idea #4 by EQUINOX, "Hyprland-like"): the window under the pointer becomes
/// the active one, no click needed. It's Windows' own "activate a window by hovering over it" (the same switch as in
/// Accessibility), set for this sign-in only while OrbitDrop runs: it isn't saved to the profile, and what it was
/// before comes back when OrbitDrop closes or it's turned off.
/// </summary>
public static class FocusFollowsMouse
{
    private const uint SPI_GETACTIVEWINDOWTRACKING = 0x1000, SPI_SETACTIVEWINDOWTRACKING = 0x1001;
    private const uint SPI_GETACTIVEWNDTRKZORDER = 0x100C, SPI_SETACTIVEWNDTRKZORDER = 0x100D;
    private const uint SPI_GETACTIVEWNDTRKTIMEOUT = 0x2002, SPI_SETACTIVEWNDTRKTIMEOUT = 0x2003;
    private const uint SPIF_SENDCHANGE = 0x2; // never SPIF_UPDATEINIFILE: not written to the profile

    private static (bool On, bool Raise, uint Delay)? _before;

    /// <summary>Hover-to-focus on or off. <paramref name="raise"/>: the window also comes to the front.</summary>
    public static bool Apply(bool on, bool raise, int delayMs)
    {
        if (!on) { Restore(); return true; }
        _before ??= Read();
        bool ok = Set(SPI_SETACTIVEWINDOWTRACKING, 1);
        ok &= Set(SPI_SETACTIVEWNDTRKZORDER, raise ? 1u : 0);
        ok &= Set(SPI_SETACTIVEWNDTRKTIMEOUT, (uint)Math.Clamp(delayMs, 0, 2000));
        return ok;
    }

    /// <summary>Windows' own settings back as they were before OrbitDrop changed them.</summary>
    public static void Restore()
    {
        if (_before is not { } b) return;
        _before = null;
        _paused = false;
        Set(SPI_SETACTIVEWINDOWTRACKING, b.On ? 1u : 0);
        Set(SPI_SETACTIVEWNDTRKZORDER, b.Raise ? 1u : 0);
        Set(SPI_SETACTIVEWNDTRKTIMEOUT, b.Delay);
    }

    private static bool _paused;

    /// <summary>
    /// 1.0 (a user, "File Explorer Reloading"): while a name is being typed in File Explorer or on the desktop (the
    /// rename box), hovering another window would make it the active one and end the rename half-way. So hover-to-focus
    /// rests until the rename box closes. Called a few times a second while it's on; cheap (no settings broadcast).
    /// </summary>
    public static void PauseWhileRenaming()
    {
        if (_before is null) return; // not on
        bool renaming = RenameBoxInFront();
        if (renaming == _paused) return;
        _paused = renaming;
        SystemParametersInfo(SPI_SETACTIVEWINDOWTRACKING, 0, (IntPtr)(renaming ? 0u : 1u), 0);
    }

    /// <summary>The keyboard is in File Explorer's (or the desktop's) rename box.</summary>
    public static bool RenameBoxInFront() => RenameBoxWindow() != IntPtr.Zero;

    /// <summary>The File Explorer window (or the desktop) whose rename box has the keyboard, or zero.</summary>
    public static IntPtr RenameBoxWindow()
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(0, ref info) || info.hwndFocus == IntPtr.Zero) return IntPtr.Zero;
        var cls = new System.Text.StringBuilder(64);
        if (GetClassName(info.hwndFocus, cls, cls.Capacity) == 0 || cls.ToString() != "Edit") return IntPtr.Zero;
        IntPtr top = GetAncestor(info.hwndFocus, 2 /* GA_ROOT */);
        cls.Clear();
        if (GetClassName(top, cls, cls.Capacity) == 0) return IntPtr.Zero;
        // In File Explorer and on the desktop, a focused plain Edit box is the rename box (Windows 11's address bar and
        // search box are XAML, in windows of their own; the same rule Peek uses to leave Space alone while renaming).
        return cls.ToString() is "CabinetWClass" or "Progman" or "WorkerW" ? top : IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize; public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public Win32.RECT rcCaret;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    /// <summary>Windows' hover-to-focus right now.</summary>
    public static (bool On, bool Raise, uint Delay) Read()
    {
        SystemParametersInfo(SPI_GETACTIVEWINDOWTRACKING, 0, out uint on, 0);
        SystemParametersInfo(SPI_GETACTIVEWNDTRKZORDER, 0, out uint raise, 0);
        SystemParametersInfo(SPI_GETACTIVEWNDTRKTIMEOUT, 0, out uint delay, 0);
        return (on != 0, raise != 0, delay);
    }

    // The SET calls take the value itself in pvParam (not a pointer to it).
    private static bool Set(uint action, uint value) => SystemParametersInfo(action, 0, (IntPtr)value, SPIF_SENDCHANGE);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint uiParam, IntPtr pvParam, uint winIni);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint uiParam, out uint pvParam, uint winIni);
}

/// <summary>
/// 0.9.6 · With focus following the mouse, a window that just opened (a dialog, a new app, a pop-up) would lose focus
/// again the moment the mouse moves, because the pointer is still over the old window. So the pointer is moved to the
/// middle of a newly opened window when it comes to the front. Windows that were already open, the taskbar, Start,
/// menus and tiny windows are left alone, and never while a mouse button is held. 1.0: only windows the user opened
/// (see <see cref="OpenedByUser"/>), never another app's pop-up in the middle of typing.
/// </summary>
public sealed class MouseToNewWindows : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const int DWMWA_CLOAKED = 14;

    private readonly HashSet<IntPtr> _known = [];
    private readonly Win32.WinEventProc _proc;
    private readonly IntPtr _hook;

    /// <summary>Moves made so far (for the log and tests).</summary>
    public int Moved { get; private set; }

    public MouseToNewWindows()
    {
        // Everything already open counts as known: only windows opened from now on bring the pointer along.
        EnumWindows((h, _) => { _known.Add(h); return true; }, IntPtr.Zero);
        _proc = OnEvent;
        _hook = Win32.SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
    }

    public bool Running => _hook != IntPtr.Zero;

    /// <summary>The window that was in front before this one (what the user was working in).</summary>
    private IntPtr _lastFront;

    private void OnEvent(IntPtr hook, uint type, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero) return;
        IntPtr before = _lastFront;
        _lastFront = hwnd;
        bool known = !_known.Add(hwnd);
        if (!GetWindowRect(hwnd, out var r) || !Win32.GetCursorPos(out var cursor)) return;
        // 1.0 (a user, "File Explorer Reloading": the pointer jumped while he was renaming, and his next click landed
        // somewhere else): only a window the user opened brings the pointer along. A pop-up from another app that was
        // already running (a notification, an updater, a chat window) leaves it where it is.
        bool theirs = OpenedByUser(hwnd, before);
        var target = Decide(known, ClassOf(hwnd), r, cursor, ButtonDown(), IsWindowVisible(hwnd) && !IsIconic(hwnd) && !Cloaked(hwnd), theirs);
        if (target is { } p && SetCursorPos(p.X, p.Y)) Moved++;
    }

    /// <summary>
    /// A window the user opened: one owned by the window they were in (a dialog), one from the same app, or an app that
    /// started in the last few seconds (they just launched it). Tool windows and windows that never take focus
    /// (notifications) aren't, whatever app they come from.
    /// </summary>
    private static bool OpenedByUser(IntPtr hwnd, IntPtr before)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return false;
        if (before == IntPtr.Zero) return true;
        for (IntPtr o = GetWindow(hwnd, GW_OWNER); o != IntPtr.Zero; o = GetWindow(o, GW_OWNER))
            if (o == before) return true;
        GetWindowThreadProcessId(hwnd, out uint pid);
        GetWindowThreadProcessId(before, out uint beforePid);
        if (pid != 0 && pid == beforePid) return true;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return DateTime.Now - p.StartTime < TimeSpan.FromSeconds(10);
        }
        catch { return false; } // an app we can't look at (running as administrator): leave the pointer alone
    }

    /// <summary>Shell windows that come to the front but aren't "a window that opened".</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "#32768", "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow", "ForegroundStaging", "MultitaskingViewFrame", "TaskListThumbnailWnd",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "TaskSwitcherWnd", "Shell_InputSwitchTopLevelWindow",
    };

    /// <summary>Where the pointer goes for a window that just came to the front, or null to leave it. Pure, so it's tested.</summary>
    public static Win32.POINT? Decide(bool known, string className, Win32.RECT window, Win32.POINT cursor, bool buttonDown, bool showing, bool openedByUser = true)
    {
        if (known || buttonDown || !showing || !openedByUser || Shell.Contains(className)) return null;
        if (window.Width < 120 || window.Height < 80) return null; // a tooltip or a little pop-up: not worth a jump
        if (cursor.X >= window.Left && cursor.X < window.Right && cursor.Y >= window.Top && cursor.Y < window.Bottom) return null;
        return new Win32.POINT(window.Left + window.Width / 2, window.Top + window.Height / 2);
    }

    private static bool ButtonDown() => Win32.IsDown(Win32.VK_LBUTTON) || Win32.IsDown(Win32.VK_RBUTTON) || Win32.IsDown(0x04);

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    private static bool Cloaked(IntPtr hwnd) => DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int c, 4) == 0 && c != 0;

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) Win32.UnhookWinEvent(_hook);
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Win32.RECT rect);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    private const int GWL_EXSTYLE = -20;
    private const uint GW_OWNER = 4;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}

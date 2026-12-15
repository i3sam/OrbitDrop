using System.Runtime.InteropServices;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// Whether the person is in the middle of something full screen: a game, a film, a presentation. OrbitDrop then never
/// pops a window up or restarts for an update; a window taking the focus would minimize a full-screen game.
/// </summary>
public static class UserFocus
{
    public static bool IsFullScreenBusy()
    {
        try
        {
            // Windows' own answer: 2 busy (a full-screen app), 3 a Direct3D full-screen game, 4 presentation mode.
            if (SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4) return true;

            // Borderless full-screen games and videos: the window in front covers its whole monitor and has no title bar.
            IntPtr front = GetForegroundWindow();
            if (front == IntPtr.Zero || !GetWindowRect(front, out var r)) return false;
            if (Win32.ClassNameOf(front) is "Progman" or "WorkerW" or "Shell_TrayWnd") return false; // the desktop, the taskbar
            if (Win32.GetWindowThreadProcessId(front, out uint pid) != 0 && pid == Environment.ProcessId) return false;
            long style = Win32.GetWindowLongPtr(front, GWL_STYLE).ToInt64();
            if ((style & WS_CAPTION) == WS_CAPTION) return false;
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(MonitorFromWindow(front, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return false;
            var m = info.rcMonitor;
            return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
        }
        catch { return false; }
    }

    /// <summary>
    /// Is something full screen on the monitor at <paramref name="p"/>: a game, a browser in full screen (F11, a video
    /// made full screen), a film, a presentation? Checks the window in front and the window under the pointer, so a
    /// film playing full screen on the other monitor counts there only.
    /// </summary>
    public static bool IsFullScreenAt(Win32.POINT p)
    {
        try
        {
            // 3: a Direct3D full-screen game, 4: presentation mode. Both own every screen.
            if (SHQueryUserNotificationState(out int state) == 0 && state is 3 or 4) return true;
            IntPtr monitor = Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
            IntPtr front = GetForegroundWindow();
            if (CoversMonitor(front, monitor)) return true;
            IntPtr under = WindowFromPoint(p);
            if (under != IntPtr.Zero) under = GetAncestor(under, GA_ROOT);
            return under != front && CoversMonitor(under, monitor);
        }
        catch { return false; }
    }

    /// <summary>A window with no title bar filling the whole of <paramref name="monitor"/>, taskbar included.</summary>
    private static bool CoversMonitor(IntPtr hwnd, IntPtr monitor)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var r)) return false;
        if (Win32.ClassNameOf(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false; // the desktop, the taskbar
        if (Win32.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == Environment.ProcessId) return false;
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false; // another desktop
        long style = Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        if ((style & WS_CAPTION) == WS_CAPTION) return false;
        // A normal app maximized under an auto-hidden taskbar also fills the monitor; it keeps its resizable frame.
        if (IsZoomed(hwnd) && (style & WS_THICKFRAME) != 0) return false;
        if (MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST) != monitor) return false;
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
    private const uint GA_ROOT = 2;
    private const int DWMWA_CLOAKED = 14;

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Win32.POINT p);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Win32.RECT rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
}

using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// Whether the keyboard is in a list of files right now: File Explorer, the desktop, or an app's Open or Upload window
/// (for Paste as a file, so Ctrl + V in a name box or anywhere else stays Windows' own).
/// </summary>
public static class FileListFocus
{
    public static bool InFileList()
    {
        IntPtr foreground = GetForegroundWindow();
        string top = ClassOf(foreground);
        bool dialog = top == "#32770";
        if (top is not ("CabinetWClass" or "Progman" or "WorkerW") && !dialog) return false;
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(foreground, out _), ref info)) return false;
        string focus = ClassOf(info.hwndFocus);
        if (dialog) return focus == "DirectUIHWND" && ClassOf(GetParent(info.hwndFocus)) == "SHELLDLL_DefView"; // its list of files, not the name box
        return focus is "DirectUIHWND" or "SysListView32";
    }

    private static string ClassOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new StringBuilder(128);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize; public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
}

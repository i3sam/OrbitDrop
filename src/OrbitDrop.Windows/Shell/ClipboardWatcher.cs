using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// Tells the app when something new is copied (Windows' clipboard listener; no polling). Copies that ask to be left
/// out of clipboard history (password managers do) are skipped, as Windows' own history skips them.
/// </summary>
public sealed class ClipboardWatcher : IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private readonly HwndSource _window;
    private static readonly uint Exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint CanInclude = RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint ViewerIgnore = RegisterClipboardFormat("Clipboard Viewer Ignore");

    public ClipboardWatcher()
    {
        _window = new HwndSource(new HwndSourceParameters("OrbitDrop.Clipboard") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = (IntPtr)(-3) /* HWND_MESSAGE */ });
        _window.AddHook(Hook);
        Listening = AddClipboardFormatListener(_window.Handle);
    }

    public bool Listening { get; }

    /// <summary>Something was copied that may go in the history (on the app's thread).</summary>
    public event Action? Copied;

    /// <summary>OrbitDrop is putting something on the clipboard itself: don't count it as a new copy.</summary>
    public bool Quiet { get; set; }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
        {
            handled = true;
            if (!Quiet && !Private()) Copied?.Invoke();
        }
        return IntPtr.Zero;
    }

    /// <summary>The copy asked to stay out of history (passwords from a password manager, mostly).</summary>
    private static bool Private()
    {
        if (IsClipboardFormatAvailable(Exclude) || IsClipboardFormatAvailable(ViewerIgnore)) return true;
        if (!IsClipboardFormatAvailable(CanInclude) || !OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            var data = GetClipboardData(CanInclude);
            if (data == IntPtr.Zero) return false;
            var p = GlobalLock(data);
            try { return p != IntPtr.Zero && Marshal.ReadInt32(p) == 0; }
            finally { GlobalUnlock(data); }
        }
        finally { CloseClipboard(); }
    }

    public void Dispose()
    {
        RemoveClipboardFormatListener(_window.Handle);
        _window.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr mem);
}

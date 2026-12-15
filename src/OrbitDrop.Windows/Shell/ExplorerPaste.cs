using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// "Paste as a file" (0.9.2): Ctrl + V in File Explorer's file list (or on the desktop) with a picture or text on the
/// clipboard, and no files, saves it there as a file. Windows' own paste does nothing in that case.
/// <para>
/// Ctrl + V is only claimed while File Explorer or the desktop is in front with such a clipboard, so every other app's
/// Ctrl + V is untouched. If the keyboard is in a text box there (the address bar, the search box, a name being typed),
/// the key is handed straight back: the claim is dropped for a moment and V is sent again, so the paste happens as usual.
/// </para>
/// </summary>
public sealed class ExplorerPaste : IDisposable
{
    private const int WM_HOTKEY = 0x0312, Id = 0x0E5A;
    private const uint MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000, VK_V = 0x56;
    private const uint CF_TEXT = 1, CF_BITMAP = 2, CF_DIB = 8, CF_UNICODETEXT = 13, CF_HDROP = 15, CF_DIBV5 = 17;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0;

    private readonly MessageWindow _window;
    private readonly ClipboardWatcher _clipboard = new();
    private readonly WinEventProc _proc;
    private readonly IntPtr _hook;
    private readonly uint _pngFormat = RegisterClipboardFormat("PNG");
    /// <summary>Set by password managers on what they copy: never saved to a file.</summary>
    private readonly uint _private = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private bool _held, _handingBack, _disposed;

    /// <summary>Ctrl + V in the file list: save the clipboard into the folder in front (on the UI thread).</summary>
    public event Action? Pasted;

    public bool Enabled { get; set { field = value; Evaluate(); } } = true;

    public ExplorerPaste(MessageWindow window)
    {
        _window = window;
        _window.Message += OnMessage;
        _clipboard.Copied += Evaluate;
        _proc = (_, _, _, _, _, _, _) => Evaluate();
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        AppSleep.Changed += Evaluate;
        Evaluate();
    }

    /// <summary>Claims Ctrl + V only while it would do something: File Explorer or the desktop in front, a picture or text copied, no files.</summary>
    public void Evaluate()
    {
        if (_disposed || _handingBack) return;
        bool want = Enabled && !AppSleep.Asleep && ExplorerInFront() && HasPasteable();
        if (want && !_held) _held = RegisterHotKey(_window.Handle, Id, MOD_CONTROL | MOD_NOREPEAT, VK_V);
        else if (!want && _held) { UnregisterHotKey(_window.Handle, Id); _held = false; }
    }

    private bool HasPasteable()
    {
        if (IsClipboardFormatAvailable(CF_HDROP)) return false; // files: Windows pastes those itself
        return IsClipboardFormatAvailable(CF_DIB) || IsClipboardFormatAvailable(CF_DIBV5) || IsClipboardFormatAvailable(CF_BITMAP)
            || (_pngFormat != 0 && IsClipboardFormatAvailable(_pngFormat))
            || IsClipboardFormatAvailable(CF_UNICODETEXT) || IsClipboardFormatAvailable(CF_TEXT);
    }

    private bool OnMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != WM_HOTKEY || wParam.ToInt32() != Id) return false;
        // Checked again now: a password manager's private copy doesn't announce itself, so it may have replaced the picture.
        if (FileListFocus.InFileList() && HasPasteable() && !IsClipboardFormatAvailable(_private)) Pasted?.Invoke();
        else HandBack();
        return true;
    }

    /// <summary>The keyboard is in a text box: let go of Ctrl + V and send V again (Ctrl is still held), so it pastes there.</summary>
    private async void HandBack()
    {
        _handingBack = true;
        try
        {
            if (_held) { UnregisterHotKey(_window.Handle, Id); _held = false; }
            KeyboardInput.Press((ushort)VK_V);
            await Task.Delay(120);
        }
        finally
        {
            _handingBack = false;
            Evaluate();
        }
    }

    private static bool ExplorerInFront()
    {
        var sb = new StringBuilder(64);
        return GetClassName(GetForegroundWindow(), sb, sb.Capacity) > 0 && sb.ToString() is "CabinetWClass" or "Progman" or "WorkerW";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        AppSleep.Changed -= Evaluate;
        _window.Message -= OnMessage;
        _clipboard.Copied -= Evaluate;
        _clipboard.Dispose();
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        if (_held) { UnregisterHotKey(_window.Handle, Id); _held = false; }
    }

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
}

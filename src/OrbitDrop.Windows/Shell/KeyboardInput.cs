using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// Typing for OrbitDrop: text as if typed (any language, emoji), Backspace, and key combinations like Ctrl+V. Every
/// key it sends is marked, so OrbitDrop's own keyboard watcher (text snippets) never reacts to it.
/// </summary>
public static class KeyboardInput
{
    /// <summary>Marks OrbitDrop's own keys (KBDLLHOOKSTRUCT.dwExtraInfo).</summary>
    public static readonly IntPtr Marker = 0x0D0F5A1E;

    public const ushort VK_BACK = 0x08, VK_TAB = 0x09, VK_RETURN = 0x0D, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12,
        VK_ESCAPE = 0x1B, VK_SPACE = 0x20, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1,
        VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

    /// <summary>
    /// Types <paramref name="text"/> where the cursor is. A line break is Shift+Enter, which starts a new line in chat
    /// apps instead of sending the message (and is an ordinary new line everywhere else).
    /// </summary>
    public static void Type(string text)
    {
        var inputs = new List<INPUT>(text.Length * 2);
        foreach (char c in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (c == '\n')
            {
                inputs.Add(Key(VK_SHIFT, false)); inputs.Add(Key(VK_RETURN, false)); inputs.Add(Key(VK_RETURN, true)); inputs.Add(Key(VK_SHIFT, true));
                continue;
            }
            inputs.Add(Unicode(c, false));
            inputs.Add(Unicode(c, true));
        }
        Send(inputs);
    }

    public static void Backspace(int count)
    {
        var inputs = new List<INPUT>();
        for (int i = 0; i < count; i++) { inputs.Add(Key(VK_BACK, false)); inputs.Add(Key(VK_BACK, true)); }
        Send(inputs);
    }

    /// <summary>Presses a combination, like Ctrl+V: <paramref name="modifiers"/> held down while <paramref name="vk"/> is pressed.</summary>
    public static void Press(ushort vk, params ushort[] modifiers)
    {
        var inputs = new List<INPUT>();
        foreach (var m in modifiers) inputs.Add(Key(m, false));
        inputs.Add(Key(vk, false));
        inputs.Add(Key(vk, true));
        foreach (var m in modifiers.Reverse()) inputs.Add(Key(m, true));
        Send(inputs);
    }

    /// <summary>
    /// Lets go of Ctrl, Alt, Shift and the Windows key if they're held (from the shortcut that opened a wheel), so what's
    /// typed next isn't read as a shortcut.
    /// </summary>
    public static void ReleaseModifiers()
    {
        var inputs = new List<INPUT>();
        foreach (var vk in new[] { VK_LCONTROL, VK_RCONTROL, VK_LMENU, VK_RMENU, VK_LSHIFT, VK_RSHIFT, VK_LWIN, VK_RWIN })
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) inputs.Add(Key(vk, true));
        Send(inputs);
    }

    /// <summary>
    /// Brings <paramref name="window"/> to the front for a moment, presses a combination in it, then gives the front
    /// back to the window that had it. A minimized window is minimized again afterwards.
    /// </summary>
    public static async Task<bool> PressInAsync(IntPtr window, ushort vk, params ushort[] modifiers)
    {
        if (window == IntPtr.Zero) return false;
        var before = GetForegroundWindow();
        bool minimized = IsIconic(window);
        ReleaseModifiers();
        if (minimized) ShowWindow(window, 4 /* SW_SHOWNOACTIVATE */);
        if (!BringToFront(window)) { if (minimized) ShowWindow(window, 7 /* SW_SHOWMINNOACTIVE */); return false; }
        await Task.Delay(minimized ? 260 : 120); // the app needs a moment to take the keyboard
        Press(vk, modifiers);
        await Task.Delay(140);
        if (minimized) ShowWindow(window, 7);
        if (before != IntPtr.Zero && before != window) BringToFront(before);
        return true;
    }

    /// <summary>SetForegroundWindow, with the usual trick when Windows refuses it to a background app.</summary>
    public static bool BringToFront(IntPtr window)
    {
        if (SetForegroundWindow(window)) return true;
        uint mine = GetCurrentThreadId(), theirs = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        if (theirs == 0 || theirs == mine) return SetForegroundWindow(window);
        AttachThreadInput(mine, theirs, true);
        try { return SetForegroundWindow(window); }
        finally { AttachThreadInput(mine, theirs, false); }
    }

    /// <summary>The main window of a running app by its program name ("Spotify"), or zero.</summary>
    public static IntPtr MainWindowOf(string program)
    {
        foreach (var p in Process.GetProcessesByName(program))
        {
            using (p)
                if (p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.Length > 0) return p.MainWindowHandle;
        }
        return IntPtr.Zero;
    }

    // ------------------------------------------------------------------ interop

    private static void Send(List<INPUT> inputs)
    {
        if (inputs.Count == 0) return;
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = Marker },
    };

    private static INPUT Unicode(char c, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0), dwExtraInfo = Marker },
    };

    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
        [FieldOffset(8)] public MOUSEINPUT mi;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}

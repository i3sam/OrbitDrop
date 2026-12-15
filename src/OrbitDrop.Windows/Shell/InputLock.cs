using System.Runtime.InteropServices;
using System.Windows.Threading;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.Windows.Shell;

/// <summary>
/// 0.9.6 · Input lock (Discord idea #3 by EQUINOX): one key locks the keyboard (and the mouse, unless only the keyboard
/// was chosen), the same key unlocks it. For wiping the keyboard, a cat on the desk, or a child watching a film.
/// Two low-level hooks on <see cref="HookThread"/> swallow everything except the unlock key, and they only exist while
/// it's locked. Windows itself keeps Ctrl + Alt + Del: pressing it (the Windows security screen) or locking the PC
/// unlocks it too, so nobody is ever stuck.
/// </summary>
public sealed class InputLock : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const uint EVENT_SYSTEM_DESKTOPSWITCH = 0x0020;
    private const int WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_MBUTTONUP = 0x0208, WM_XBUTTONUP = 0x020C;

    private static InputLock? _current;

    private readonly Win32.LowLevelProc _keyProc, _mouseProc; // kept alive for as long as the hooks
    private readonly Win32.WinEventProc _desktopProc;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly UnlockKeys _keys;
    private readonly Action _unlocked;
    private IntPtr _keyHook, _mouseHook, _desktopHook;
    private int _done;

    /// <summary>Locked right now (by anyone in this app).</summary>
    public static bool Locked => _current is not null;

    /// <summary>
    /// Locks straight away. <paramref name="unlocked"/> runs on the creating thread once it's unlocked again, whichever
    /// way (the key, Ctrl + Alt + Del, the PC locked, or <see cref="Dispose"/>).
    /// </summary>
    public InputLock(uint modifiers, uint key, bool mouseToo, Action unlocked)
    {
        _unlocked = unlocked;
        // The keys held to lock it (Ctrl and Alt are still down now) count as held, so they're released normally.
        _keys = new UnlockKeys(modifiers, key, Win32.IsDown(Win32.VK_CONTROL), Win32.IsDown(0x12), Win32.IsDown(Win32.VK_SHIFT), Win32.IsDown(0x5B) || Win32.IsDown(0x5C));
        _keyProc = OnKey;
        _mouseProc = OnMouse;
        _desktopProc = (_, _, _, _, _, _, _) => Unlock("the Windows security screen or the lock screen");
        var module = Win32.GetModuleHandle(null);
        HookThread.Invoke(() =>
        {
            _keyHook = Win32.SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, module, 0);
            if (mouseToo) _mouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _mouseProc, module, 0);
        });
        Engaged = _keyHook != IntPtr.Zero && (!mouseToo || _mouseHook != IntPtr.Zero);
        if (!Engaged) { RemoveHooks(); return; }
        // Out of context, on this (the app's) thread: Ctrl + Alt + Del and Windows + L switch desktops.
        _desktopHook = Win32.SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH, EVENT_SYSTEM_DESKTOPSWITCH, IntPtr.Zero, _desktopProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
        _current = this;
    }

    /// <summary>The hooks are in: it's really locked.</summary>
    public bool Engaged { get; }

    /// <summary>How it was unlocked last, for the log.</summary>
    public string UnlockedBy { get; private set; } = "";

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        int msg = wParam.ToInt32();
        uint vk = (uint)Marshal.ReadInt32(lParam);
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = msg is WM_KEYUP or WM_SYSKEYUP;
        if (down && _keys.Down(vk)) { Unlock("its key"); return 1; }
        if (up)
        {
            _keys.Up(vk);
            // A key Windows still thinks is held (one held when it locked) is let go normally, so nothing stays stuck.
            if (Win32.IsDown((int)vk)) return Win32.CallNextHookEx(_keyHook, code, wParam, lParam);
        }
        return 1;
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Win32.CallNextHookEx(_mouseHook, code, wParam, lParam);
        int msg = wParam.ToInt32();
        // Same for a mouse button held when it locked: its release goes through.
        int held = msg switch { WM_LBUTTONUP => Win32.VK_LBUTTON, WM_RBUTTONUP => Win32.VK_RBUTTON, WM_MBUTTONUP => 0x04, WM_XBUTTONUP => 0x05, _ => 0 };
        if (held != 0 && Win32.IsDown(held)) return Win32.CallNextHookEx(_mouseHook, code, wParam, lParam);
        return 1;
    }

    private void Unlock(string by)
    {
        if (Interlocked.Exchange(ref _done, 1) == 1) return;
        UnlockedBy = by;
        _dispatcher.BeginInvoke(() => { RemoveHooks(); _unlocked(); });
    }

    private void RemoveHooks()
    {
        if (_current == this) _current = null;
        IntPtr k = _keyHook, m = _mouseHook;
        _keyHook = _mouseHook = IntPtr.Zero;
        if (k != IntPtr.Zero || m != IntPtr.Zero)
            HookThread.Invoke(() => { if (k != IntPtr.Zero) Win32.UnhookWindowsHookEx(k); if (m != IntPtr.Zero) Win32.UnhookWindowsHookEx(m); });
        if (_desktopHook != IntPtr.Zero) { Win32.UnhookWinEvent(_desktopHook); _desktopHook = IntPtr.Zero; }
    }

    /// <summary>Unlocks (when OrbitDrop closes, or the feature is turned off while locked).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _done, 1) == 1) return;
        UnlockedBy = "OrbitDrop";
        RemoveHooks();
        _unlocked();
    }
}

/// <summary>
/// Which keys are held while locked, followed from the swallowed key presses themselves (Windows never sees them, so it
/// can't be asked), and whether the unlock key was just pressed with exactly its modifiers. Pure, so it's tested.
/// </summary>
public sealed class UnlockKeys(uint modifiers, uint key, bool ctrl, bool alt, bool shift, bool win)
{
    private bool _ctrl = ctrl, _alt = alt, _shift = shift, _win = win;

    /// <summary>A key went down. True when it's the unlock key with its modifiers (and no others).</summary>
    public bool Down(uint vk)
    {
        if (Set(vk, true)) return false;
        uint mods = (_alt ? 0x1u : 0) | (_ctrl ? 0x2u : 0) | (_shift ? 0x4u : 0) | (_win ? 0x8u : 0);
        return vk == key && mods == (modifiers & 0xF);
    }

    public void Up(uint vk) => Set(vk, false);

    /// <summary>Follows a modifier key; false for any other key.</summary>
    private bool Set(uint vk, bool down)
    {
        switch (vk)
        {
            case 0x11 or 0xA2 or 0xA3: _ctrl = down; return true;
            case 0x12 or 0xA4 or 0xA5: _alt = down; return true;
            case 0x10 or 0xA0 or 0xA1: _shift = down; return true;
            case 0x5B or 0x5C: _win = down; return true;
            default: return false;
        }
    }
}

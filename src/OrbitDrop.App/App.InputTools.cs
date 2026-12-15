using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Launcher;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.App;

/// <summary>
/// 0.9.6, both free, both from the Discord ideas channel (EQUINOX): Input lock (one key locks the keyboard and mouse,
/// the same key unlocks) and Focus follows the mouse (Windows' hover-to-activate, plus the pointer moving onto a window
/// that just opened so it keeps the focus). Settings › Keys › Mouse and keyboard.
/// </summary>
public partial class App
{
    private IShortcut? _inputLockHotkey;
    private InputLock? _inputLock;
    private OrbitDrop.UI.Launcher.InputLockBadge? _inputLockBadge;
    private MouseToNewWindows? _mouseToNew;
    private bool _focusWorks = true;

    public bool InputLockKeyWorks => _inputLockHotkey?.Registered ?? false;
    public bool FocusWorks => _focusWorks;

    /// <summary>Input lock's key: claimed while the feature is on (never while locked: the lock listens for it itself).</summary>
    private void ApplyInputLock()
    {
        _inputLockHotkey?.Dispose();
        _inputLockHotkey = null;
        if (!_settings.InputLockOn) { _inputLock?.Dispose(); return; }
        if (_messages is null || !KeyCombo.TryParse(_settings.InputLockShortcut, out uint m, out uint k)) return;
        _inputLockHotkey = Shortcuts.Claim(_messages, m, k, LockInput);
        Log.Info(_inputLockHotkey.Registered ? $"Input lock: {_settings.InputLockShortcut} ready" : $"Input lock: {_settings.InputLockShortcut} is taken by another app");
    }

    /// <summary>Locks the keyboard (and the mouse, unless only the keyboard was chosen) until the same key is pressed.</summary>
    public void LockInput()
    {
        if (_inputLock is not null || Quiet) return;
        if (!KeyCombo.TryParse(_settings.InputLockShortcut, out uint m, out uint k)) return;
        bool mouse = _settings.InputLockMouse;
        var badge = new OrbitDrop.UI.Launcher.InputLockBadge(_settings.InputLockShortcut, mouse);
        var lockNow = new InputLock(m, k, mouse, () =>
        {
            Log.Info($"Input lock: unlocked ({_inputLock?.UnlockedBy})");
            _inputLock = null;
            _inputLockBadge?.ShowUnlocked();
            _inputLockBadge = null;
        });
        if (!lockNow.Engaged)
        {
            Log.Warn("Input lock: Windows didn't let OrbitDrop lock the keyboard");
            badge.Close();
            return;
        }
        _inputLock = lockNow;
        _inputLockBadge = badge;
        badge.ShowLocked();
        Log.Info(mouse ? "Input lock: keyboard and mouse locked" : "Input lock: keyboard locked");
    }

    /// <summary>Focus follows the mouse on or off, as Settings says (and moving the pointer onto new windows with it).</summary>
    private void ApplyFocusFollowsMouse()
    {
        if (_settings.FocusFollowsMouse)
        {
            _focusWorks = FocusFollowsMouse.Apply(true, _settings.FocusRaise, _settings.FocusDelayMs);
            Log.Info(_focusWorks ? $"Focus follows the mouse: on ({_settings.FocusDelayMs} ms{(_settings.FocusRaise ? ", brings it to the front" : "")})" : "Focus follows the mouse: Windows didn't take the setting");
        }
        else
        {
            FocusFollowsMouse.Restore();
            _focusWorks = true;
        }
        bool follow = _settings.FocusFollowsMouse && _settings.MouseToNewWindows;
        if (follow && _mouseToNew is null) _mouseToNew = new MouseToNewWindows();
        else if (!follow && _mouseToNew is not null) { _mouseToNew.Dispose(); _mouseToNew = null; }
        // 1.0: hover-to-focus rests while a file is being renamed in File Explorer (so the rename never ends half-way).
        if (_settings.FocusFollowsMouse && _focusWorks)
        {
            _renameGuard ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(120), System.Windows.Threading.DispatcherPriority.Background,
                (_, _) => FocusFollowsMouse.PauseWhileRenaming(), Dispatcher);
            _renameGuard.Start();
        }
        else _renameGuard?.Stop();
    }

    private System.Windows.Threading.DispatcherTimer? _renameGuard;

    /// <summary>Another of OrbitDrop's keys already uses <paramref name="combo"/> (checked when Input lock's key is changed).</summary>
    public string? InputLockKeyProblem(string combo)
    {
        string normal = KeyCombo.Normalize(combo) ?? "";
        if (normal == KeyCombo.Normalize(_settings.InputLockShortcut)) return null; // its own
        if (_settings.KeyboardShortcut && normal == KeyCombo.Normalize(_settings.WheelShortcut)) return "The wheel uses this one";
        if (_settings.ScreenTextOn && normal == KeyCombo.Normalize(_settings.ScreenTextShortcut)) return "Text from the screen uses this one";
        return ShortcutFree(combo) ? null : "Another app already uses this one. Try another.";
    }

    /// <summary>When OrbitDrop closes: unlocked, and Windows' hover setting as it was.</summary>
    private void StopInputTools()
    {
        _inputLock?.Dispose();
        _inputLockHotkey?.Dispose();
        _mouseToNew?.Dispose();
        _renameGuard?.Stop();
        FocusFollowsMouse.Restore();
    }
}

using System.Runtime.InteropServices;
using System.Windows.Threading;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.Windows.DragDrop;

/// <summary>
/// Detects "a shell file drag is in progress" and the trigger-key taps during it.
/// <list type="bullet">
/// <item><b>Primary signal</b>: the shell's <c>SysDragImage</c> window is shown (out-of-context WinEvent; 18/18 in the
/// feasibility run, never on plain clicks). It is <i>latched</i> until the drag button is released, because the shell
/// hides the image while the cursor is over our wheel (feasibility R8).</item>
/// <item><b>OLE drag loop</b>: every OLE drag (<c>DoDragDrop</c>) gives mouse capture to OLE's hidden
/// <c>CLIPBRDWNDCLASS</c> window for as long as the drag lasts. Apps that draw their own drag image (VS Code and other
/// Chromium/Electron apps) never show <c>SysDragImage</c>, but they all go through this loop. Latched the same way.</item>
/// <item><b>Optional</b> "extended detection": a low-level mouse hook heuristic for drag sources that don't use the
/// shell drag image (off by default; it is noisy, feasibility R9). A press and a move is all it sees, which is also
/// selecting text, moving a window or aiming in a game. So it only gets the polling going: the trigger key counts, and
/// <see cref="DragStarted"/> is raised, only once OLE's drag loop is really running (<see cref="OleDragRunning"/>).
/// The hook lives on <see cref="HookThread"/>, so the mouse never waits for OrbitDrop.</item>
/// <item>Key and button state is polled at ~60 Hz <b>only while a drag is armed or a wheel is open</b>. There is no
/// keyboard hook, and nothing runs while idle.</item>
/// </list>
/// </summary>
public sealed class DragSessionDetector : IDisposable
{
    private readonly Win32.WinEventProc _winEventProc;
    private readonly Win32.LowLevelProc _mouseProc;
    private readonly DispatcherTimer _poll;
    private IntPtr _showHideHook, _captureHook, _mouseHook;
    private IntPtr _dragImage;
    private bool _imageArmed, _oleArmed, _hookArmed, _internalArmed;
    /// <summary>This drag was announced (<see cref="DragStarted"/>), it started in File Explorer, the wheel is told to stay away from it.</summary>
    private bool _announced, _fromExplorer, _muted;
    /// <summary>The window under the press that armed the hook: its thread is the one that would run an OLE drag.</summary>
    private IntPtr _hookSource;
    // Only touched on the hook thread:
    private bool _hookButtonDown, _hookAsked;
    private Win32.POINT _downPoint;
    private bool _prevTrigger, _prevEscape, _prevButton;
    private int _triggerVk = Win32.VK_SHIFT;

    public DragSessionDetector()
    {
        _winEventProc = OnWinEvent;
        _mouseProc = OnMouse;
        _poll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        _poll.Tick += (_, _) => Poll();
    }

    /// <summary>Trigger key went down while a drag was armed (or while a session is open).</summary>
    public event Action? TriggerPressed;
    public event Action? EscapePressed;
    /// <summary>The drag button was released (the drag ended one way or another).</summary>
    public event Action? DragButtonReleased;
    /// <summary>A file drag from another app has started (Screen corners wake up for it).</summary>
    public event Action? DragStarted;

    /// <summary>Set by the owner while the wheel is open so polling continues regardless of signals.</summary>
    public bool SessionOpen { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Settings → General → Work only in File Explorer: drags that start in any other app (Photoshop, Figma, a browser…)
    /// never arm the trigger key. The window behind each signal belongs to the app doing the dragging: the shell's drag
    /// image and OLE's drag window are created by it, and the hook's case uses the window under the press.
    /// </summary>
    public bool ExplorerOnly { get; set; }

    /// <summary>File Explorer and the desktop are both explorer.exe.</summary>
    public static bool IsExplorerProcess(string processName) => processName.Equals("explorer", StringComparison.OrdinalIgnoreCase);

    /// <param name="explorer">The drag starts in File Explorer or on the desktop (not in another app).</param>
    private bool SourceAllowed(IntPtr hwnd, out bool explorer)
    {
        string name = Win32.ProcessNameOf(hwnd);
        explorer = IsExplorerProcess(name);
        if (explorer || !ExplorerOnly) return true;
        Diagnostics.Write($"Drag from {(name.Length > 0 ? name : "an unknown app")} ignored (Work only in File Explorer)");
        return false;
    }

    public bool IsArmed => Armed && DragButtonDown;

    private bool Armed => _imageArmed || _oleArmed || _hookArmed || _internalArmed;

    /// <summary>
    /// The drag going on started in File Explorer, on the desktop or in one of OrbitDrop's own windows: it carries files.
    /// False for a drag from any other app, which may just as well be text, a layer or a browser tab; the wheel then
    /// stays out of sight until it knows there are files.
    /// </summary>
    public bool SourceIsExplorer => _fromExplorer || _internalArmed;

    /// <summary>
    /// The wheel found nothing to work on in this drag (text, a layer, a tab from another app): the trigger key is left
    /// alone until the mouse button is released, so the wheel doesn't keep getting in that app's way.
    /// </summary>
    public void MuteUntilRelease() { if (DragButtonDown) _muted = true; }

    /// <summary>
    /// A drag-and-drop is really going on. The shell's drag image and OLE's drag window are proof by themselves; the
    /// mouse hook's guess (a press and a move) is checked against OLE's drag loop.
    /// </summary>
    private bool RealDrag() => _imageArmed || _oleArmed || _internalArmed || (_hookArmed && OleDragRunning());

    /// <summary>
    /// Every OLE drag gives the mouse to OLE's hidden <c>CLIPBRDWNDCLASS</c> window until it ends, so asking who holds
    /// the mouse (on the thread of the window that was pressed, or the one in front) tells a drag-and-drop from a text
    /// selection, a window being moved or a game.
    /// </summary>
    private bool OleDragRunning()
    {
        uint thread = _hookSource == IntPtr.Zero ? 0 : Win32.GetWindowThreadProcessId(_hookSource, out _);
        return HoldsOleCapture(thread) || (thread != 0 && HoldsOleCapture(0));

        static bool HoldsOleCapture(uint thread)
        {
            var info = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
            return Win32.GetGUIThreadInfo(thread, ref info) && info.hwndCapture != IntPtr.Zero && Win32.ClassNameOf(info.hwndCapture) == "CLIPBRDWNDCLASS";
        }
    }

    /// <summary>Raises <see cref="DragStarted"/> once per drag.</summary>
    private void Announce()
    {
        if (_announced) return;
        _announced = true;
        DragStarted?.Invoke();
    }

    public static bool DragButtonDown =>
        Win32.IsDown(Win32.GetSystemMetrics(Win32.SM_SWAPBUTTON) != 0 ? Win32.VK_RBUTTON : Win32.VK_LBUTTON);

    public void Start()
    {
        _showHideHook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_HIDE, IntPtr.Zero, _winEventProc, 0, 0,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
        _captureHook = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_CAPTURESTART, Win32.EVENT_SYSTEM_CAPTURESTART, IntPtr.Zero, _winEventProc, 0, 0,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
        Diagnostics.Write(_showHideHook != IntPtr.Zero ? "Drag detection active (shell drag image)" : "Drag detection hook FAILED");
        Diagnostics.Write(_captureHook != IntPtr.Zero ? "Drag detection active (OLE drag loop)" : "OLE drag detection hook FAILED");
    }

    public void SetTriggerKey(bool ctrl) => _triggerVk = ctrl ? Win32.VK_CONTROL : Win32.VK_SHIFT;

    public void SetExtendedDetection(bool enabled)
    {
        if (enabled && _mouseHook == IntPtr.Zero)
        {
            int error = 0;
            HookThread.Invoke(() =>
            {
                _mouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _mouseProc, Win32.GetModuleHandle(null), 0);
                if (_mouseHook == IntPtr.Zero) error = Marshal.GetLastWin32Error();
            });
            Diagnostics.Write(_mouseHook != IntPtr.Zero ? "Extended drag detection on" : $"Extended drag detection FAILED ({error})");
        }
        else if (!enabled && _mouseHook != IntPtr.Zero)
        {
            IntPtr hook = _mouseHook;
            _mouseHook = IntPtr.Zero;
            HookThread.Invoke(() => Win32.UnhookWindowsHookEx(hook));
            _hookArmed = false;
            Diagnostics.Write("Extended drag detection off");
        }
    }

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (evt == Win32.EVENT_SYSTEM_CAPTURESTART)
        {
            if (!_oleArmed && DragButtonDown && Win32.ClassNameOf(hwnd) == "CLIPBRDWNDCLASS" && SourceAllowed(hwnd, out bool explorer))
            {
                _oleArmed = true;
                _fromExplorer |= explorer;
                Diagnostics.Write($"Drag detected (OLE drag loop{(explorer ? "" : ", from another app")})");
                StartPolling();
                Announce();
            }
            return;
        }
        if (idObject != Win32.OBJID_WINDOW || idChild != 0) return;
        if (evt == Win32.EVENT_OBJECT_SHOW && Win32.ClassNameOf(hwnd) == "SysDragImage")
        {
            _dragImage = hwnd;
            if (!_imageArmed && DragButtonDown && SourceAllowed(hwnd, out bool explorer))
            {
                _imageArmed = true;
                _fromExplorer |= explorer;
                StartPolling();
                Announce();
            }
        }
        else if (evt == Win32.EVENT_OBJECT_HIDE && hwnd == _dragImage)
        {
            _dragImage = IntPtr.Zero; // stays latched until the button is released (R8)
        }
    }

    /// <summary>
    /// On the hook thread, for every mouse message: it only notes a press and, once per press, a move past the drag
    /// distance; the rest (which app, is it allowed) is done on the app's thread, so the mouse isn't kept waiting.
    /// </summary>
    private IntPtr OnMouse(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            bool swapped = Win32.GetSystemMetrics(Win32.SM_SWAPBUTTON) != 0;
            int msg = (int)wParam, down = swapped ? Win32.WM_RBUTTONDOWN : Win32.WM_LBUTTONDOWN, up = swapped ? Win32.WM_RBUTTONUP : Win32.WM_LBUTTONUP;
            if (msg == down) { _hookButtonDown = true; _hookAsked = false; _downPoint = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam).pt; }
            else if (msg == up) { _hookButtonDown = false; }
            else if (msg == Win32.WM_MOUSEMOVE && _hookButtonDown && !_hookAsked)
            {
                var pt = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam).pt;
                if (Math.Abs(pt.X - _downPoint.X) > Win32.GetSystemMetrics(Win32.SM_CXDRAG) || Math.Abs(pt.Y - _downPoint.Y) > Win32.GetSystemMetrics(Win32.SM_CYDRAG))
                {
                    _hookAsked = true; // asked once per press
                    var pressedAt = _downPoint;
                    _poll.Dispatcher.BeginInvoke(() => ArmFromHook(pressedAt));
                }
            }
        }
        return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    /// <summary>
    /// The mouse hook saw a press and a move (on the app's thread now). Never over a game or a film in full screen:
    /// there it's aiming, not dragging. It doesn't announce a drag: that waits until OLE's drag loop is seen running.
    /// </summary>
    private void ArmFromHook(Win32.POINT pressedAt)
    {
        if (_hookArmed || _mouseHook == IntPtr.Zero || !DragButtonDown) return;
        IntPtr source = Win32.WindowFromPoint(pressedAt);
        if (!SourceAllowed(source, out bool explorer)) return;
        if (!explorer && UserFocus.IsFullScreenAt(pressedAt)) return;
        _hookArmed = true;
        _hookSource = source;
        _fromExplorer |= explorer;
        StartPolling();
    }

    private void StartPolling()
    {
        if (_poll.IsEnabled) return;
        _prevTrigger = Win32.IsDown(_triggerVk);
        _prevEscape = Win32.IsDown(Win32.VK_ESCAPE);
        _prevButton = DragButtonDown;
        _poll.Start();
    }

    /// <summary>
    /// A drag that starts in one of OrbitDrop's own windows (guide practice photo, Float shelf) has no shell drag image,
    /// so arm the trigger key directly. It disarms when the mouse button is released, like any other drag.
    /// </summary>
    public void ArmInternal()
    {
        _internalArmed = true;
        _announced = true; // OrbitDrop's own drags were never announced (Screen corners don't wake for them)
        StartPolling();
    }

    /// <summary>Called by the owner when it opens a wheel without a drag (e.g. preview) so Esc still works.</summary>
    public void EnsurePolling() => StartPolling();

    private void Poll()
    {
        bool button = DragButtonDown, trigger = Win32.IsDown(_triggerVk), escape = Win32.IsDown(Win32.VK_ESCAPE);

        // The mouse hook's guess turned out to be a real drag-and-drop: say so now (once).
        if (_hookArmed && !_announced && button && RealDrag()) Announce();
        if (Enabled && trigger && !_prevTrigger && (SessionOpen || (Armed && button && !_muted && RealDrag())))
            TriggerPressed?.Invoke();
        if (escape && !_prevEscape && SessionOpen) EscapePressed?.Invoke();
        if (!button && _prevButton)
        {
            _imageArmed = _oleArmed = _hookArmed = _internalArmed = false;
            _announced = _fromExplorer = _muted = false;
            _hookSource = IntPtr.Zero;
            DragButtonReleased?.Invoke();
        }
        if (!button) _muted = false;

        _prevTrigger = trigger; _prevEscape = escape; _prevButton = button;
        if (!button && !SessionOpen && !Armed) _poll.Stop();
    }

    public void Dispose()
    {
        _poll.Stop();
        if (_showHideHook != IntPtr.Zero) Win32.UnhookWinEvent(_showHideHook);
        if (_captureHook != IntPtr.Zero) Win32.UnhookWinEvent(_captureHook);
        if (_mouseHook != IntPtr.Zero) { IntPtr hook = _mouseHook; HookThread.Invoke(() => Win32.UnhookWindowsHookEx(hook)); }
        _showHideHook = _captureHook = _mouseHook = IntPtr.Zero;
    }
}

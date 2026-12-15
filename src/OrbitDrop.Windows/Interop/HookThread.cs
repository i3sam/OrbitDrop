using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace OrbitDrop.Windows.Interop;

/// <summary>
/// A thread of its own for OrbitDrop's low-level mouse hooks. Windows calls a low-level hook on the thread that set it,
/// and holds every mouse move until that thread answers: on the app's own thread, the pointer would stutter whenever
/// OrbitDrop is busy (opening a wheel, asking File Explorer for the selection). This thread does nothing but answer, so
/// the mouse never waits. It starts with the first hook and lives as long as the app.
/// </summary>
public static class HookThread
{
    private const uint WM_APP_WORK = 0x8001, PM_NOREMOVE = 0;
    private static readonly object Gate = new();
    private static readonly ConcurrentQueue<Action> Work = new();
    private static Thread? _thread;
    private static uint _id;

    /// <summary>
    /// Runs <paramref name="action"/> on the hook thread and waits for it (two seconds at most). Hooks are set and
    /// removed this way, so their calls arrive there.
    /// </summary>
    public static void Invoke(Action action)
    {
        EnsureStarted();
        if (GetCurrentThreadId() == _id) { action(); return; }
        using var done = new ManualResetEventSlim();
        Work.Enqueue(() => { try { action(); } finally { done.Set(); } });
        if (!PostThreadMessage(_id, WM_APP_WORK, IntPtr.Zero, IntPtr.Zero)) return;
        done.Wait(2000);
    }

    private static void EnsureStarted()
    {
        lock (Gate)
        {
            if (_thread is not null) return;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "OrbitDrop mouse hooks" };
            _thread.Start();
            ready.Wait(2000);
        }
    }

    private static void Run(ManualResetEventSlim ready)
    {
        _id = GetCurrentThreadId();
        PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE); // gives the thread its message queue before anyone posts to it
        ready.Set();
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.hwnd == IntPtr.Zero && msg.message == WM_APP_WORK)
            {
                while (Work.TryDequeue(out var action))
                {
                    try { action(); } catch { /* a hook that couldn't be set says so itself */ }
                }
                continue;
            }
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}

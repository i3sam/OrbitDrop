using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OrbitDrop.Conversion;
using OrbitDrop.Conversion.Imaging;
using OrbitDrop.Core;
using OrbitDrop.Infrastructure;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.Tests;

/// <summary>
/// 0.9.6: "HEIC to other formats will not work" (a user on Windows 10, Store 0.9.5). Windows reads HEIC only with the
/// HEIF extension and the paid HEVC Video Extensions; OrbitDrop now reads it itself (Magick.NET: libheif + libde265).
/// Fixtures are made for these tests (pillow-heif), 320 × 200 blue with a red box at (20, 20)–(120, 80); the "turned"
/// one is stored with a 90° turn (like a phone held upright), so it must come out 200 × 320 with the box moved.
/// </summary>
public class Release096Tests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static byte[] Pixel(BitmapSource b, int x, int y)
    {
        var px = new byte[4];
        b.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
        return px; // B, G, R, A
    }

    private static bool Red(byte[] p) => p[2] > 180 && p[0] < 90 && p[1] < 90;
    private static bool Blue(byte[] p) => p[0] > 160 && p[2] < 90;

    [Fact]
    public void Heic_is_read_without_Windows_codecs()
    {
        // OrbitDrop's own reader, not Windows': works on a PC without the HEVC extension.
        var b = AvifCodec.TryDecode(Fixture("blue-card.heic"));
        Assert.NotNull(b);
        Assert.Equal((320, 200), (b!.PixelWidth, b.PixelHeight));
        Assert.True(Red(Pixel(b, 70, 50)));
        Assert.True(Blue(Pixel(b, 250, 150)));
    }

    [Fact]
    public void Heic_is_offered_on_every_pc()
    {
        Assert.Equal("HEIC", WicImageCodec.FormatOf(@"C:\photos\IMG_0001.HEIC")?.Name);
        Assert.Equal("HEIC", WicImageCodec.FormatOf(@"C:\photos\photo.heif")?.Name);
        Assert.Contains(".heic", WicImageCodec.InputExtensions);
    }

    [Fact]
    public void A_turned_phone_photo_comes_out_upright_once()
    {
        BitmapSource? b = null;
        StaWorker.RunAsync(() => b = WicImageCodec.Load(Fixture("blue-card-turned.heic"))).GetAwaiter().GetResult();
        Assert.Equal((200, 320), (b!.PixelWidth, b.PixelHeight));
        // Turned 90° clockwise: the box is now at x 119–179, y 20–120.
        Assert.True(Red(Pixel(b, 150, 70)));
        Assert.True(Blue(Pixel(b, 50, 250)));
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("png")]
    [InlineData("webp")]
    public async Task Heic_converts(string target)
    {
        using var t = new TempFolder();
        string src = t.File("IMG_2041.HEIC");
        File.Copy(Fixture("blue-card.heic"), src);
        var files = new FileSet([src]);
        var provider = new ImageConversionProvider();
        var op = Enum.GetValues<OperationMode>().SelectMany(m => provider.GetOperations(files, m)).Single(d => d.Id == $"convert.image.{target}");
        var c = new Collector();
        await provider.ExecuteAsync(op, files, Ctx.Default(), c, CancellationToken.None);
        var outcome = Assert.Single(c.Outcomes);
        Assert.Equal(OutcomeStatus.Succeeded, outcome.Status);
        BitmapSource? b = null;
        await StaWorker.RunAsync(() => b = WicImageCodec.Load(outcome.Output!));
        Assert.Equal((320, 200), (b!.PixelWidth, b.PixelHeight));
        Assert.True(Red(Pixel(b, 70, 50)));
    }

    // ------------------------------------------------------------------ Input lock (Discord idea #3)

    [Fact]
    public void Unlock_key_needs_exactly_its_modifiers()
    {
        // Ctrl + Alt + L, nothing held when it locked.
        var k = new UnlockKeys(0x3, 0x4C, false, false, false, false);
        Assert.False(k.Down(0x4C));                 // L alone
        Assert.False(k.Down(0xA2));                 // left Ctrl (a modifier is never the unlock itself)
        Assert.False(k.Down(0x4C));                 // Ctrl + L
        Assert.False(k.Down(0xA4));                 // + Alt
        Assert.True(k.Down(0x4C));                  // Ctrl + Alt + L
        Assert.False(k.Down(0xA0));
        Assert.False(k.Down(0x4C));                 // Ctrl + Alt + Shift + L is another key
        k.Up(0xA0); k.Up(0xA2); k.Up(0xA4);
        Assert.False(k.Down(0x4C));
    }

    [Fact]
    public void Keys_held_when_it_locked_count_as_held()
    {
        // Ctrl and Alt are still down from the press that locked it.
        var k = new UnlockKeys(0x3, 0x4C, ctrl: true, alt: true, shift: false, win: false);
        Assert.True(k.Down(0x4C));
        k.Up(0x11); k.Up(0x12);
        Assert.False(k.Down(0x4C));
    }

    [Fact]
    public void Input_lock_swallows_keys_and_its_key_unlocks_it()
    {
        // A real lock through Windows' own input path. F24 (no app uses it) is the "typing", Ctrl + Alt + F23 the unlock
        // key, so nothing reaches whatever window is in front.
        int seen = 0;
        bool engaged = false, unlocked = false, lockedWhileOn = false;
        var t = new Thread(() =>
        {
            var probe = new Probe(vk => { if (vk == 0x87) Interlocked.Increment(ref seen); });
            var lockNow = new InputLock(0x3, 0x86, mouseToo: false, () =>
            {
                unlocked = true;
                Dispatcher.CurrentDispatcher.BeginInvoke(() => Dispatcher.CurrentDispatcher.InvokeShutdown());
            });
            engaged = lockNow.Engaged;
            lockedWhileOn = InputLock.Locked;
            var safety = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            safety.Tick += (_, _) => { lockNow.Dispose(); Dispatcher.CurrentDispatcher.InvokeShutdown(); };
            safety.Start();
            Task.Run(async () =>
            {
                await Task.Delay(300);
                Keys.Tap(0x87);                       // swallowed: the probe (set before the lock) never sees it
                await Task.Delay(200);
                Keys.Combo([0x11, 0x12], 0x86);       // Ctrl + Alt + F23 unlocks
            });
            Dispatcher.Run();
            probe.Dispose();
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        Assert.True(t.Join(TimeSpan.FromSeconds(10)));
        Assert.True(engaged);
        Assert.True(lockedWhileOn);
        Assert.True(unlocked);
        Assert.Equal(0, seen);
        Assert.False(InputLock.Locked);
    }

    /// <summary>A plain low-level keyboard hook that reports every key press it gets.</summary>
    private sealed class Probe : IDisposable
    {
        private readonly Win32.LowLevelProc _proc;
        private readonly IntPtr _hook;
        public Probe(Action<uint> down)
        {
            _proc = (code, w, l) =>
            {
                if (code >= 0 && (w == 0x100 || w == 0x104)) down((uint)Marshal.ReadInt32(l));
                return Win32.CallNextHookEx(_hook, code, w, l);
            };
            _hook = Win32.SetWindowsHookEx(13, _proc, Win32.GetModuleHandle(null), 0);
        }
        public void Dispose() => Win32.UnhookWindowsHookEx(_hook);
    }

    private static class Keys
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
        [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        private static INPUT K(ushort vk, bool up) => new() { type = 1, ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 2u : 0 } };
        public static void Tap(ushort vk) => SendInput(2, [K(vk, false), K(vk, true)], Marshal.SizeOf<INPUT>());
        public static void Combo(ushort[] mods, ushort vk)
        {
            var list = mods.Select(m => K(m, false)).Append(K(vk, false)).Append(K(vk, true)).Concat(mods.Reverse().Select(m => K(m, true))).ToArray();
            SendInput((uint)list.Length, list, Marshal.SizeOf<INPUT>());
        }
    }

    // ------------------------------------------------------------------ Focus follows the mouse (Discord idea #4)

    private static Win32.RECT Win(int l, int t, int r, int b) => new(l, t, r, b);
    private static Win32.POINT At(int x, int y) => new(x, y);

    [Fact]
    public void A_new_window_brings_the_pointer_to_its_middle()
    {
        var p = MouseToNewWindows.Decide(false, "#32770", Win(100, 100, 700, 500), At(1500, 900), false, true);
        Assert.Equal((400, 300), (p!.Value.X, p.Value.Y));
    }

    [Theory]
    [InlineData(true, "Notepad", false, true, 1500)]                         // already open
    [InlineData(false, "Notepad", true, true, 1500)]                         // a mouse button is held (dragging)
    [InlineData(false, "Notepad", false, false, 1500)]                       // not showing (cloaked, minimised)
    [InlineData(false, "Shell_TrayWnd", false, true, 1500)]                  // the taskbar
    [InlineData(false, "Windows.UI.Core.CoreWindow", false, true, 1500)]     // Start, search
    [InlineData(false, "#32768", false, true, 1500)]                         // a menu
    [InlineData(false, "Notepad", false, true, 300)]                         // the pointer is already on it
    public void Some_windows_leave_the_pointer_alone(bool known, string cls, bool button, bool showing, int x)
    {
        Assert.Null(MouseToNewWindows.Decide(known, cls, Win(100, 100, 700, 500), At(x, 300), button, showing));
    }

    [Fact]
    public void A_tiny_popup_leaves_the_pointer_alone()
    {
        Assert.Null(MouseToNewWindows.Decide(false, "tooltips_class32", Win(10, 10, 90, 40), At(900, 900), false, true));
    }

    [Fact]
    public void Focus_follows_the_mouse_is_set_and_put_back()
    {
        var before = FocusFollowsMouse.Read();
        try
        {
            Assert.True(FocusFollowsMouse.Apply(true, raise: false, delayMs: 230));
            var on = FocusFollowsMouse.Read();
            Assert.True(on.On);
            Assert.False(on.Raise);
            Assert.Equal(230u, on.Delay);
        }
        finally { FocusFollowsMouse.Restore(); }
        Assert.Equal(before, FocusFollowsMouse.Read());
    }

    [Fact]
    public void New_settings_are_off_by_default_and_sync()
    {
        var s = new AppSettings();
        Assert.False(s.InputLockOn);
        Assert.Equal("Ctrl+Alt+L", s.InputLockShortcut);
        Assert.True(s.InputLockMouse);
        Assert.False(s.FocusFollowsMouse);
        foreach (var n in new[] { "InputLockOn", "InputLockShortcut", "InputLockMouse", "FocusFollowsMouse", "FocusRaise", "FocusDelayMs", "MouseToNewWindows" })
            Assert.Contains(n, SettingsSync.Shared);
    }
}

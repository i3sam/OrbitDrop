using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI;

/// <summary>
/// 1.0's glass look for the see-through overlay windows (Peek, the pop-up cards), which Windows can't give its own
/// frosted glass (<see cref="WindowGlass"/> only works on ordinary windows). OrbitDrop takes a picture of the screen
/// behind the window, blurs it and lays it under the card with a veil of the page colour: the same frosted look, with
/// rounded corners. The picture is taken again when the window moves. Windows' screen copy leaves out see-through
/// overlay windows like these, so the card never shows itself. Same switch as the rest of the glass look
/// (Appearance › Glass look, Windows' Transparency effects, not high contrast).
/// </summary>
public static class FrostedGlass
{
    /// <summary>
    /// Puts the frosted layer into <paramref name="host"/> (a Grid that fills the card), behind everything in it.
    /// <paramref name="cardOffset"/> is where the card's inside starts in the window (its margin plus border), in DIPs.
    /// </summary>
    public static void Attach(Window window, Grid host, Thickness cardOffset, double radius)
    {
        if (!WindowGlass.Wanted) return;
        var picture = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, Effect = new BlurEffect { Radius = 34, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance } };
        // On a Canvas, so the (window-sized) picture never makes the card any bigger.
        Canvas.SetLeft(picture, -cardOffset.Left);
        Canvas.SetTop(picture, -cardOffset.Top);
        var veil = new Border { IsHitTestVisible = false };
        var layer = new Grid { IsHitTestVisible = false, ClipToBounds = true, Children = { new Canvas { IsHitTestVisible = false, Children = { picture } }, veil } };
        Grid.SetRowSpan(layer, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(layer, Math.Max(1, host.ColumnDefinitions.Count));
        host.Children.Insert(0, layer);
        host.SizeChanged += (_, _) => layer.Clip = new RectangleGeometry(new Rect(0, 0, host.ActualWidth, host.ActualHeight), radius, radius);

        void Tint()
        {
            var page = ThemeManager.Token("SurfaceBase");
            var brush = new SolidColorBrush(Color.FromArgb(ThemeManager.Current.IsDark ? (byte)0xC4 : (byte)0xB4, page.R, page.G, page.B));
            brush.Freeze();
            veil.Background = brush;
        }
        void Take()
        {
            if (!window.IsVisible && !window.IsLoaded) return;
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r) || r.Left < -15000) return; // off screen (a render): nothing behind it
            var shot = Capture(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            if (shot is null) return;
            picture.Source = shot;
            picture.Width = window.ActualWidth;
            picture.Height = window.ActualHeight;
        }
        Tint();
        ThemeManager.Current.Changed += Tint;
        window.Closed += (_, _) => ThemeManager.Current.Changed -= Tint;
        window.Loaded += (_, _) => Take();
        // Moved (dragged, or a card stacked above another): a new picture once it settles.
        var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        settle.Tick += (_, _) => { settle.Stop(); Take(); };
        window.LocationChanged += (_, _) => { settle.Stop(); settle.Start(); };
        window.Closed += (_, _) => settle.Stop();
    }

    /// <summary>The screen in that rectangle (device pixels), without see-through overlay windows; null if Windows says no.</summary>
    private static BitmapSource? Capture(int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return null;
        IntPtr screen = GetDC(IntPtr.Zero), mem = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            mem = CreateCompatibleDC(screen);
            bmp = CreateCompatibleBitmap(screen, w, h);
            old = SelectObject(mem, bmp);
            // No CAPTUREBLT: layered windows (ours) aren't in the copy.
            if (!BitBlt(mem, 0, 0, w, h, screen, x, y, SRCCOPY)) return null;
            SelectObject(mem, old);
            old = IntPtr.Zero;
            var source = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch { return null; }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(mem, old);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            if (mem != IntPtr.Zero) DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private const uint SRCCOPY = 0x00CC0020;
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}

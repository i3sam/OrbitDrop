using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OrbitDrop.UI;

/// <summary>
/// 1.0's glass look: a window's background becomes Windows 11's own frosted glass (Acrylic: the desktop and windows
/// behind show through, blurred and tinted), with the title bar matching the theme. The cards on top stay mostly solid,
/// so words are as easy to read as before. Windows 10, and Windows 11 before 22H2, keep the solid background; so does
/// "Reduce transparency" (Windows' Transparency effects turned off) and high contrast.
/// </summary>
public static class WindowGlass
{
    public enum Kind { Acrylic = 3, Mica = 2, MicaAlt = 4 }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_SYSTEMBACKDROP_TYPE = 38;

    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Windows 11 22H2 (build 22621) or later: the first with the system backdrops for any app.</summary>
    public static bool Supported => Environment.OSVersion.Version.Build >= 22621;

    /// <summary>Whether glass is wanted at all (Windows' Transparency effects on, not high contrast).</summary>
    public static bool Wanted => Supported && ThemeManager.Current.Glass && !SystemParameters.HighContrast && TransparencyOn();

    /// <summary>Gives <paramref name="window"/> the glass background; it follows the theme from then on.</summary>
    public static void Apply(Window window, Kind kind = Kind.Acrylic)
    {
        if (!Supported) return;
        void Set()
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            bool on = Wanted;
            int dark = ThemeManager.Current.IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            if (on)
            {
                // The window paints nothing itself; DWM draws the glass under the whole client area.
                if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
                // A veil of the page colour over the glass: the desktop still shows through, but a white page behind a
                // dark window (or a black one behind a light window) can't wash the words out.
                var page = ThemeManager.Token("SurfaceBase");
                var veil = new SolidColorBrush(Color.FromArgb(ThemeManager.Current.IsDark ? (byte)0xA8 : (byte)0x8C, page.R, page.G, page.B));
                veil.Freeze();
                window.Background = veil;
                var m = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
                int type = (int)kind;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref type, sizeof(int));
            }
            else
            {
                int none = 1; // DWMSBT_NONE
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref none, sizeof(int));
                window.SetResourceReference(Window.BackgroundProperty, "Orbit.SurfaceBase");
            }
        }
        // WPF's own theming sets the backdrop when the theme changes, so ours goes on after it, each time.
        void Later() => window.Dispatcher.BeginInvoke(Set, System.Windows.Threading.DispatcherPriority.Loaded);
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) Later();
        window.SourceInitialized += (_, _) => Later();
        window.Loaded += (_, _) => Later();
        ThemeManager.Current.Changed += Later;
        window.Closed += (_, _) => ThemeManager.Current.Changed -= Later;
    }

    private static bool TransparencyOn()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not int v || v != 0;
        }
        catch { return true; }
    }
}

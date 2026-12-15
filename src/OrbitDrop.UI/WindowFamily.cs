using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI;

/// <summary>
/// 1.0's "one family of windows": every OrbitDrop dialog (Upgrade, Lock, Watermark, Enjoying OrbitDrop?, Trial ended,
/// Welcome…) is dressed by this one place, so they share the glass background, the icon, the font, the margins, the
/// heading size, the button row and the keys (Esc closes). Change the family here, not in each window.
/// </summary>
public static class WindowFamily
{
    /// <summary>The space around a dialog's content.</summary>
    public static readonly Thickness BodyMargin = new(28, 24, 28, 22);

    /// <summary>The heading at the top of a dialog.</summary>
    public const double HeadingSize = 22;

    private static readonly Uri IconUri = new("pack://application:,,,/OrbitDrop.UI;component/Assets/orbitdrop.ico");

    /// <summary>
    /// A fixed-size dialog that fits its content: title, width, icon, theme colours, font, the glass, and Esc to close.
    /// </summary>
    public static void Dress(Window window, string title, double width, bool fitHeight = true, bool escCloses = true)
    {
        window.Title = title;
        window.Width = width;
        if (fitHeight) window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.UseLayoutRounding = true;
        window.Icon = BitmapFrame.Create(IconUri); // every size in the .ico, so the taskbar gets a sharp full one (a BitmapImage kept only the first, tiny frame)
        window.SetResourceReference(Control.BackgroundProperty, "Orbit.SurfaceBase");
        window.SetResourceReference(Control.ForegroundProperty, "Orbit.TextPrimary"); // emoji take the text colour: white in dark mode
        window.FontFamily = (FontFamily)window.FindResource("Orbit.Font.Text");
        WindowGlass.Apply(window);
        // 1.0: what's inside comes in with a short fade and a small rise, its rows a beat after each other.
        window.Loaded += (_, _) =>
        {
            if (window.Content is not UIElement content) return;
            Motion.Enter(content, 0, 6, 180);
            if (content is Panel panel) Motion.Cascade(panel, step: 24, max: 6, dy: 6);
        };
        if (escCloses)
            window.PreviewKeyDown += (_, e) =>
            {
                // A text box with something typed keeps Esc for itself only when it's a combo's open list; otherwise close.
                if (e.Key == Key.Escape && !e.Handled) { e.Handled = true; window.Close(); }
            };
    }

    /// <summary>The panel that holds a dialog's content, with the family's margins.</summary>
    public static StackPanel Body() => new() { Margin = BodyMargin };

    /// <summary>A dialog's heading, in the family's size.</summary>
    public static TextBlock Heading(FrameworkElement owner, string text) => new()
    {
        Text = text, Style = (Style)owner.FindResource("Orbit.Text.Title"), FontSize = HeadingSize, TextWrapping = TextWrapping.Wrap,
    };
}

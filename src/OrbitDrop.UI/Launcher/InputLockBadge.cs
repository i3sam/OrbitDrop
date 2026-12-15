using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.UI.Launcher;

/// <summary>
/// 0.9.6 · While Input lock is on: a small card at the bottom of the screen the pointer is on, "Keyboard and mouse
/// locked · Press Ctrl + Alt + L to unlock". It never takes the keyboard and clicks go straight through it.
/// After unlocking it says "Unlocked" for a moment, then fades away.
/// </summary>
public sealed class InputLockBadge : Window
{
    private readonly Border _card;
    private readonly TextBlock _title, _glyph;
    private readonly FrameworkElement _hint;

    public InputLockBadge(string combo, bool mouseToo)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowActivated = false; Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true;
        FontFamily = (FontFamily)FindResource("Orbit.Font.Text");
        (_card, _title, _glyph, _hint) = Build(combo, mouseToo);
        Content = _card;
        SourceInitialized += (_, _) => Win32.AddExStyle(new WindowInteropHelper(this).Handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT);
    }

    private static (Border, TextBlock, TextBlock, FrameworkElement) Build(string combo, bool mouseToo)
    {
        var icon = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, "Orbit.Accent");
        var glyph = new TextBlock { Text = "", FontFamily = (FontFamily)Application.Current.FindResource("Orbit.Font.Icons"), FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.OnAccent");
        icon.Child = glyph;

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = mouseToo ? "Keyboard and mouse locked" : "Keyboard locked", FontSize = 16, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        words.Children.Add(title);
        var hint = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var press = new TextBlock { Text = "Press", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        press.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        var then = new TextBlock { Text = "to unlock", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        then.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        hint.Children.Add(press);
        hint.Children.Add(LauncherUi.Keycaps(combo, 11.5));
        hint.Children.Add(then);
        words.Children.Add(hint);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(words);
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 14, 22, 14), Margin = new Thickness(14),
            BorderThickness = new Thickness(1), Child = row,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.26, Direction = 270 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        return (card, title, glyph, hint);
    }

    /// <summary>Shows it at the bottom middle of the screen the pointer is on.</summary>
    public void ShowLocked()
    {
        Left = -10000; Top = -10000;
        Show();
        UpdateLayout();
        // In the screen's own pixels (each screen can have its own scale): bottom middle of the pointer's screen.
        var hwnd = new WindowInteropHelper(this).Handle;
        var m = OrbitDrop.Windows.Shell.ScreenInfo.MonitorAt(OrbitDrop.Windows.Shell.ScreenInfo.CursorPosition);
        GetWindowRect(hwnd, out var r);
        int w = r.Width, h = r.Height, x = m.WorkArea.Left + (m.WorkArea.Width - w) / 2, y = m.WorkArea.Bottom - h - (int)(28 * m.Scale);
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // no size, no z-order, no activate
        if (!ThemeManager.Current.ReduceMotion)
        {
            _card.RenderTransform = new TranslateTransform();
            _card.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            _card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }
    }

    /// <summary>"Unlocked" for a moment, then gone.</summary>
    public void ShowUnlocked()
    {
        _title.Text = "Unlocked";
        _glyph.Text = "";
        _hint.Visibility = Visibility.Collapsed;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260)) { BeginTime = TimeSpan.FromMilliseconds(ThemeManager.Current.ReduceMotion ? 600 : 900) };
        fade.Completed += (_, _) => Close();
        _card.BeginAnimation(OpacityProperty, fade);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Win32.RECT rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>For design review: the card as a picture, without a window on screen.</summary>
    public static FrameworkElement Picture(string combo, bool mouseToo, bool unlocked = false)
    {
        var (card, title, glyph, hint) = Build(combo, mouseToo);
        if (unlocked) { title.Text = "Unlocked"; glyph.Text = ""; hint.Visibility = Visibility.Collapsed; }
        return card;
    }
}

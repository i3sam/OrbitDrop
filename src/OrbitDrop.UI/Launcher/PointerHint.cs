using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.UI.Launcher;

/// <summary>
/// A quiet hint by the pointer ("Select files first"): a small pill that fades away by itself after a moment. No card,
/// no sound, never takes the keyboard. Replaces the notifications for things that simply have nothing to work on yet
/// (0.9.2, a user: "I REALLY hate the constant notifications").
/// </summary>
public sealed class PointerHint : Window
{
    private static PointerHint? _current;
    private readonly TextBlock _text = new() { FontSize = 14, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1700) };

    private PointerHint()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowActivated = false; Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight; UseLayoutRounding = true; IsHitTestVisible = false;
        FontFamily = (FontFamily)FindResource("Orbit.Font.Text");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        var pill = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(10), BorderThickness = new Thickness(1), Child = _text,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.2, Direction = 270 },
        };
        pill.SetResourceReference(Border.BackgroundProperty, "Orbit.Surface");
        pill.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        Content = pill;
        SourceInitialized += (_, _) => Win32.AddExStyle(new WindowInteropHelper(this).Handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT);
        _timer.Tick += (_, _) => FadeOut();
    }

    /// <summary>Shows <paramref name="text"/> just below and right of the pointer; a new hint replaces the one showing.</summary>
    public static void Show(string text)
    {
        var hint = _current ??= new PointerHint();
        hint._text.Text = text;
        if (!hint.IsVisible) { hint.Left = -10000; hint.Top = -10000; hint.Opacity = 0; ((Window)hint).Show(); }
        hint.UpdateLayout();
        var source = PresentationSource.FromVisual(hint);
        double kx = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1, ky = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1;
        var p = OrbitDrop.Windows.Shell.ScreenInfo.CursorPosition;
        var work = SystemParameters.WorkArea;
        hint.Left = Math.Clamp(p.X * kx + 8, work.Left, Math.Max(work.Left, work.Right - hint.ActualWidth));
        hint.Top = Math.Clamp(p.Y * ky + 14, work.Top, Math.Max(work.Top, work.Bottom - hint.ActualHeight));
        hint.BeginAnimation(OpacityProperty, ThemeManager.Current.ReduceMotion ? null : new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        if (ThemeManager.Current.ReduceMotion) hint.Opacity = 1;
        hint._timer.Stop();
        hint._timer.Start();
    }

    private void FadeOut()
    {
        _timer.Stop();
        if (ThemeManager.Current.ReduceMotion) { Hide(); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260));
        fade.Completed += (_, _) => { if (Opacity == 0) Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }
}

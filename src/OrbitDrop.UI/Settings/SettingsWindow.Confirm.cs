using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using OrbitDrop.Infrastructure;

namespace OrbitDrop.UI.Settings;

/// <summary>Shared animation helpers for Settings' in-window cards (the language confirmation).</summary>
public partial class SettingsWindow
{
    private Grid? _confirmLayer;


    private static void Fade(UIElement e, double from, double to, int ms, bool still, Action? done = null)
    {
        if (still) { e.Opacity = to; done?.Invoke(); return; }
        var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done is not null) a.Completed += (_, _) => done();
        e.BeginAnimation(OpacityProperty, a);
    }

    private static void Scale(ScaleTransform t, double from, double to, int ms, bool still, IEasingFunction? ease = null)
    {
        if (still) { t.ScaleX = t.ScaleY = to; return; }
        var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut } };
        t.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        t.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void After(int ms, Action action)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    /// <summary>The app's own icon, or a Fluent glyph when it has none.</summary>
    private FrameworkElement IconFor(System.Windows.Media.ImageSource? icon, string glyph, double size) => icon is not null
        ? new Image { Source = icon, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center }
        : new TextBlock { Text = glyph, Style = (Style)FindResource("Orbit.Glyph"), FontSize = size * 0.75, Width = size, Height = size, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(0, size * 0.1, 0, 0) };
}

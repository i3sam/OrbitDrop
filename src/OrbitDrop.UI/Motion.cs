using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OrbitDrop.UI;

/// <summary>
/// 1.0 · Smooth, light motion (owner, 2026-11-19: "smooth motion, but don't make it a RAM eater, keep it simple and
/// nice"). Only opacity and a small slide: both run on the graphics card, nothing is copied or blurred, and every
/// animation lets go when it ends (FillBehavior.Stop over the final value), so nothing keeps running afterwards. Off when
/// Windows' "Animation effects" is off (<see cref="ThemeManager.ReduceMotion"/>).
/// </summary>
public static class Motion
{
    public static readonly IEasingFunction Out = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    private static IEasingFunction Frozen(EasingFunctionBase e) { e.Freeze(); return e; }

    public static bool On => !ThemeManager.Current.ReduceMotion;

    /// <summary>Recordings only (--motion-frames): every animation this many times slower, played back at real speed.</summary>
    public static double Stretch { get; set; } = 1;

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms * Stretch);

    /// <summary>Fades <paramref name="element"/> in while it slides into place from <paramref name="dx"/>, <paramref name="dy"/> away.</summary>
    public static void Enter(UIElement element, double dx = 0, double dy = 8, int ms = 200, int delay = 0)
    {
        element.Opacity = 1;
        if (!On) return;
        var begin = Ms(delay);
        var fade = new DoubleAnimation(0, 1, Ms(ms)) { EasingFunction = Out, BeginTime = begin, FillBehavior = FillBehavior.Stop };
        if (delay > 0) element.Opacity = 0; // hidden while it waits; the fade's own end value takes over after
        fade.Completed += (_, _) => element.Opacity = 1;
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        if (dx == 0 && dy == 0) return;
        var slide = Slide(element);
        if (slide is null) return;
        var time = Ms(ms + 40);
        if (dx != 0) slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, 0, time) { EasingFunction = Out, BeginTime = begin, FillBehavior = FillBehavior.Stop });
        if (dy != 0) slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, time) { EasingFunction = Out, BeginTime = begin, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>The children of <paramref name="panel"/> come in one after another (a short cascade), at most <paramref name="max"/> of them.</summary>
    public static void Cascade(System.Windows.Controls.Panel panel, int step = 28, int max = 8, double dy = 10)
    {
        if (!On) return;
        int i = 0;
        foreach (UIElement child in panel.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            Enter(child, 0, dy, 220, Math.Min(i, max) * step);
            i++;
        }
    }

    /// <summary>Moves a value smoothly (a slider, a highlight's position): from where it is now to <paramref name="to"/>.</summary>
    public static void To(Animatable target, DependencyProperty property, double to, int ms = 220)
    {
        if (!On) { target.BeginAnimation(property, null); target.SetValue(property, to); return; }
        double from = (double)target.GetValue(property);
        target.SetValue(property, to);
        target.BeginAnimation(property, new DoubleAnimation(from, to, Ms(ms)) { EasingFunction = Out, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Scrolls <paramref name="viewer"/> sideways to <paramref name="offset"/> with a glide instead of a jump.</summary>
    public static void ScrollTo(System.Windows.Controls.ScrollViewer viewer, double offset, int ms = 260)
    {
        offset = Math.Clamp(offset, 0, Math.Max(0, viewer.ScrollableWidth));
        if (!On || Math.Abs(viewer.HorizontalOffset - offset) < 1) { viewer.ScrollToHorizontalOffset(offset); return; }
        // Holds its end (not Stop): letting go would fall back to 0 and scroll the strip home.
        viewer.BeginAnimation(GlideProperty, new DoubleAnimation(viewer.HorizontalOffset, offset, Ms(ms)) { EasingFunction = Out });
    }

    /// <summary>What <see cref="ScrollTo"/> animates: each step scrolls the viewer (a ScrollViewer's own offset can't be animated).</summary>
    private static readonly DependencyProperty GlideProperty = DependencyProperty.RegisterAttached("Glide", typeof(double), typeof(Motion),
        new PropertyMetadata(0.0, (d, e) => ((System.Windows.Controls.ScrollViewer)d).ScrollToHorizontalOffset((double)e.NewValue)));

    /// <summary>The element's own slide: its TranslateTransform, added when it has none (null when it has another transform).</summary>
    private static TranslateTransform? Slide(UIElement element)
    {
        switch (element.RenderTransform)
        {
            case TranslateTransform t when !t.IsFrozen: return t;
            case null:
            case Transform when element.RenderTransform == Transform.Identity || element.RenderTransform.IsFrozen && element.RenderTransform.Value.IsIdentity:
                var mine = new TranslateTransform();
                element.RenderTransform = mine;
                return mine;
            default: return null;
        }
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using OrbitDrop.Core;
using OrbitDrop.Windows.Interop;
using OrbitDrop.Windows.Shell;
using static OrbitDrop.UI.Wheel.WheelGeometry;

namespace OrbitDrop.UI.Wheel;

/// <summary>
/// The OrbitDrop radial wheel: topmost, never activates, per-pixel transparent, Per-Monitor-V2 aware.
/// Everything is laid out in base units on a <see cref="WheelGeometry.Extent"/>-sized canvas inside a Viewbox, so the
/// window's physical size alone decides DPI scaling and the Compact/Standard/Large setting.
/// The whole disc has non-zero alpha so the OS (and OLE) hit-tests every point on it (probe finding F1).
/// </summary>
public sealed class RadialWheel : Window
{
    private sealed class SegmentVisual
    {
        public required Canvas Group;
        public required Path Shape;
        public required SolidColorBrush Fill;
        public required TextBlock Label;
        public TextBlock? Glyph;
        /// <summary>The "more options" dots under a group label.</summary>
        public TextBlock? Dots;
        public required TranslateTransform Lift;
        public required double Angle;
        /// <summary>1.0: the slice's icon and name grow a touch (a soft spring) while it's pointed at.</summary>
        public required ScaleTransform Pop;
    }

    private readonly Grid _root;
    private readonly ScaleTransform _bloom = new(1, 1, Extent / 2, Extent / 2);
    private readonly Canvas _segments = new() { Width = Extent, Height = Extent, IsHitTestVisible = false };
    private readonly RotateTransform _segmentsSpin = new(0, Extent / 2, Extent / 2);
    private readonly Ellipse _base, _tint, _rim, _hub;
    private readonly Image _backdrop = new() { Stretch = Stretch.Fill };
    private readonly DropShadowEffect _shadow = new() { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Color = Colors.Black };
    private readonly TextBlock _hubMode, _hubValue, _hubDetail;
    private readonly Ellipse[] _modeDots = new Ellipse[3];
    private readonly StackPanel _modeDotsRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
    private readonly List<SegmentVisual> _visuals = [];
    private Win32.RECT _rect;
    /// <summary>While open: the centre, the monitor scale × size setting, how much the wheel has grown for a crowded page
    /// (it only grows during one drag, so it doesn't jump between pages), and the screen area the frost was captured from.</summary>
    private Win32.POINT _center;
    private double _scale = 1, _density = 1;

    /// <summary>How many options the busiest page or group of this drag has: the wheel opens big enough for it straight away.</summary>
    public int Busiest { get; set; }
    private Win32.RECT _capture;
    private int _highlight = HitOutside;
    private Color _segmentColor, _segmentText, _accent, _onAccent;
    private double _segmentOpacity;
    /// <summary>The Christmas look (<see cref="Festive"/>): snow resting on the rim, a few flakes drifting past.</summary>
    private readonly Canvas _snow = new() { Width = Extent, Height = Extent, IsHitTestVisible = false };
    private readonly TranslateTransform _snowDrop = new();
    private readonly Canvas _flakes = new() { Width = Extent, Height = Extent, IsHitTestVisible = false, ClipToBounds = true };

    public RadialWheel()
    {
        FlowDirection = FlowDirection.LeftToRight; // a drawn circle: hit-testing maps screen points to angles, so it is never mirrored
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = Height = Extent;
        Title = "OrbitDrop";
        UseLayoutRounding = true;

        double d = Disc, m = WheelGeometry.Margin;
        _base = new Ellipse { Width = d, Height = d, Effect = _shadow };
        var backdropHost = new Border { Width = d, Height = d, Clip = new EllipseGeometry(new Point(d / 2, d / 2), d / 2, d / 2), Child = _backdrop };
        _backdrop.Effect = new BlurEffect { Radius = 22, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
        _backdrop.Margin = new Thickness(-m); // the snapshot covers the whole window; only the disc part is visible
        _backdrop.Width = _backdrop.Height = Extent;
        RenderOptions.SetBitmapScalingMode(_backdrop, BitmapScalingMode.LowQuality);
        _tint = new Ellipse { Width = d, Height = d };
        _rim = new Ellipse { Width = d, Height = d, StrokeThickness = 1.2 };
        _hub = new Ellipse { Width = HubR * 2, Height = HubR * 2, StrokeThickness = 1 };

        var disc = new Canvas { Width = Extent, Height = Extent };
        foreach (FrameworkElement e in new FrameworkElement[] { _base, backdropHost, _tint, _rim })
        {
            System.Windows.Controls.Canvas.SetLeft(e, m);
            System.Windows.Controls.Canvas.SetTop(e, m);
            disc.Children.Add(e);
        }
        System.Windows.Controls.Canvas.SetLeft(_hub, Extent / 2 - HubR);
        System.Windows.Controls.Canvas.SetTop(_hub, Extent / 2 - HubR);

        _segments.RenderTransform = _segmentsSpin;

        _hubMode = HubText(10, FontWeights.SemiBold, 0.62);
        _hubMode.Margin = new Thickness(0, 0, 0, 1);
        _hubValue = HubText(16, FontWeights.SemiBold, 1);
        _hubDetail = HubText(10.5, FontWeights.Normal, 0.62);
        // Two lines at most: anything longer ends in "…" instead of running into the mode dots.
        _hubDetail.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        _hubDetail.LineHeight = 13;
        _hubDetail.MaxHeight = 26;
        var dots = _modeDotsRow;
        for (int i = 0; i < 3; i++)
        {
            _modeDots[i] = new Ellipse { Width = 5, Height = 5, Margin = new Thickness(2.5, 0, 2.5, 0) };
            dots.Children.Add(_modeDots[i]);
        }
        var hubStack = new StackPanel
        {
            Width = HubR * 2 - 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        hubStack.Children.Add(_hubMode);
        hubStack.Children.Add(_hubValue);
        hubStack.Children.Add(_hubDetail);
        hubStack.Children.Add(dots);

        _root = new Grid { Width = Extent, Height = Extent, RenderTransform = _bloom };
        _root.Children.Add(disc);
        _root.Children.Add(_segments);
        _snow.RenderTransform = _snowDrop;
        _root.Children.Add(_snow);
        var hubLayer = new Canvas { Width = Extent, Height = Extent, IsHitTestVisible = false };
        hubLayer.Children.Add(_hub);
        _root.Children.Add(hubLayer);
        _root.Children.Add(hubStack);
        _root.Children.Add(_flakes);

        Content = new Viewbox { Stretch = Stretch.Fill, Child = _root };

        SourceInitialized += (_, _) => Win32.AddExStyle(Handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(ApplyRect); // WPF applies the OS-suggested rect; keep ours
        Handle = new WindowInteropHelper(this).EnsureHandle();
        ApplyTheme();
    }

    public IntPtr Handle { get; }
    public int Highlight => _highlight;
    public int ItemCount => _visuals.Count;

    // ------------------------------------------------------------------ appearance

    /// <summary>Re-reads design tokens (called on every open, so theme changes apply without restarting).</summary>
    public void ApplyTheme()
    {
        bool hc = SystemParameters.HighContrast;
        _segmentColor = hc ? SystemColors.WindowColor : ThemeManager.Token("WheelSegment");
        _segmentText = hc ? SystemColors.WindowTextColor : ThemeManager.Token("WheelSegmentText");
        _segmentOpacity = hc ? 1 : ThemeManager.Number("WheelSegmentOpacity");
        _accent = hc ? SystemColors.HighlightColor : ThemeManager.Token("Accent");
        _onAccent = hc ? SystemColors.HighlightTextColor : ThemeManager.Token("OnAccent");

        _base.Fill = Frozen(new SolidColorBrush(hc ? SystemColors.WindowColor : ThemeManager.Token("WheelBase")));
        _shadow.Opacity = hc ? 0 : ThemeManager.Number("WheelShadowOpacity");
        _tint.Fill = Frozen(new SolidColorBrush(hc ? Colors.Transparent : ThemeManager.Token("WheelTint")));
        _rim.Stroke = hc
            ? Frozen(new SolidColorBrush(SystemColors.WindowTextColor))
            : Frozen(new LinearGradientBrush(ThemeManager.Token("WheelRimTop"), ThemeManager.Token("WheelRimBottom"), 90));
        _hub.Fill = Frozen(new SolidColorBrush(hc ? SystemColors.WindowColor : ThemeManager.Token("WheelHub")));
        _hub.Stroke = Frozen(new SolidColorBrush(Color.FromArgb(0x22, _segmentText.R, _segmentText.G, _segmentText.B)));
        var text = Frozen(new SolidColorBrush(_segmentText));
        _hubMode.Foreground = _hubValue.Foreground = _hubDetail.Foreground = text;
        foreach (var v in _visuals) Paint(v, _highlight >= 0 && _highlight < _visuals.Count ? _visuals[_highlight] : null);
        PaintSnow();
    }

    // ------------------------------------------------------------------ the Christmas look

    private static readonly (double X, double R, double Speed, double Phase)[] FlakeSpots =
        [(40, 3.2, 1.0, 0.1), (96, 2.4, 0.8, 0.55), (150, 3.6, 1.15, 0.3), (212, 2.6, 0.9, 0.8), (262, 3.4, 1.05, 0.05), (318, 2.8, 0.85, 0.65), (186, 2.2, 0.75, 0.9)];

    /// <summary>Snow on the rim (deeper as December goes on) and the drifting flakes; nothing outside the season.</summary>
    private void PaintSnow()
    {
        StopFlakes();
        _snow.Children.Clear();
        _flakes.Children.Clear();
        if (!Festive.Active) return;
        foreach (var s in Festive.SnowShapes(Festive.RimSnow(Extent / 2, Extent / 2, DiscR, Festive.Depth()), 1.6)) _snow.Children.Add(s);
        var stroke = Frozen(new SolidColorBrush(Festive.FlakeColor));
        foreach (var (x, r, _, phase) in FlakeSpots)
        {
            var flake = new Path { Data = Festive.Flake(r), Stroke = stroke, StrokeThickness = Math.Max(0.6, r / 5), StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Opacity = ThemeManager.Current.IsDark ? 0.6 : 0.8, RenderTransform = new TranslateTransform(0, phase * Extent) };
            System.Windows.Controls.Canvas.SetLeft(flake, x);
            _flakes.Children.Add(flake);
        }
    }

    /// <summary>The flakes drift down past the wheel, each at its own pace, while it's open.</summary>
    private void StartFlakes()
    {
        if (!Festive.Active || ThemeManager.Current.ReduceMotion) return;
        for (int i = 0; i < _flakes.Children.Count && i < FlakeSpots.Length; i++)
        {
            if (_flakes.Children[i] is not Path { RenderTransform: TranslateTransform move } flake) continue;
            var (_, _, speed, phase) = FlakeSpots[i];
            var fall = TimeSpan.FromSeconds(7 / speed);
            var down = new DoubleAnimation(-8, Extent + 8, fall) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = -TimeSpan.FromSeconds(fall.TotalSeconds * phase) };
            var sway = new DoubleAnimation(-4, 4, TimeSpan.FromSeconds(1.6 + i * 0.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
            move.BeginAnimation(TranslateTransform.YProperty, down);
            move.BeginAnimation(TranslateTransform.XProperty, sway);
        }
    }

    private void StopFlakes()
    {
        foreach (var child in _flakes.Children)
            if (child is Path { RenderTransform: TranslateTransform move }) { move.BeginAnimation(TranslateTransform.YProperty, null); move.BeginAnimation(TranslateTransform.XProperty, null); }
        _snowDrop.BeginAnimation(TranslateTransform.YProperty, null);
        _snowDrop.Y = 0;
    }

    /// <summary>Pointing at a slice under the snow shakes a little of it off: a few crumbs fall from the rim and fade.</summary>
    private void SnowPuff(double angle)
    {
        if (!Festive.Active || ThemeManager.Current.ReduceMotion || angle < -150 || angle > -30) return;
        var fill = Frozen(new SolidColorBrush(Festive.Snow));
        var edge = Festive.Edge is { } e ? Frozen(new SolidColorBrush(e)) : null;
        for (int i = 0; i < 4; i++)
        {
            double a = (angle + (i - 1.5) * 5) * Math.PI / 180, rr = DiscR - 4, size = 2.4 + (i % 2) * 1.2;
            var crumb = new Ellipse { Width = size, Height = size, Fill = fill, Stroke = edge, StrokeThickness = edge is null ? 0 : 0.5 };
            var move = new TranslateTransform();
            crumb.RenderTransform = move;
            System.Windows.Controls.Canvas.SetLeft(crumb, Extent / 2 + rr * Math.Cos(a) - size / 2);
            System.Windows.Controls.Canvas.SetTop(crumb, Extent / 2 + rr * Math.Sin(a) - size / 2);
            _flakes.Children.Add(crumb);
            var time = TimeSpan.FromMilliseconds(620 + i * 60);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, (i - 1.5) * 5, time));
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 30, time) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
            var fade = new DoubleAnimation(1, 0, time);
            fade.Completed += (_, _) => _flakes.Children.Remove(crumb);
            crumb.BeginAnimation(OpacityProperty, fade);
        }
    }

    /// <summary>
    /// 1.0: a picture for a slice instead of its icon (Photo filters show the dragged photo with each look), or null to
    /// keep the icon. Asked once per slice when the page is filled.
    /// </summary>
    public Func<OperationDescriptor, ImageSource?>? ItemPicture { get; set; }

    /// <summary>Replaces the segments. <paramref name="modeIndex"/> drives the three-dot indicator.</summary>
    public void SetContent(OperationMode mode, IReadOnlyList<OperationDescriptor> items, string value, string detail, bool animate)
    {
        value = LocUi.Bidi(Loc.T(value)); detail = LocUi.Bidi(Loc.T(detail));
        // A crowded page makes the open wheel bigger (never smaller during one drag); labels keep their size on screen.
        // Sized for the drag's busiest page from the start (see Busiest), so switching pages doesn't make it grow.
        double density = Math.Max(Math.Max(IsVisible ? _density : 1, Density(items.Count)), Density(Busiest));
        if (IsVisible && density > _density)
        {
            _density = density;
            Place();
            ApplyRect();
        }
        else if (!IsVisible) _density = density;
        double ink = 1 / _density;
        _segments.Children.Clear();
        _visuals.Clear();
        _highlight = HitOutside;
        _hubMode.Text = Loc.Arabic ? Loc.T(mode.ToString()) : Loc.T(mode.ToString()).ToUpper(Loc.Culture); // Arabic has no capitals
        _modeDotsRow.Visibility = Visibility.Visible;
        SetHub(value, detail);
        var dotOn = Frozen(new SolidColorBrush(_accent));
        var dotOff = Frozen(new SolidColorBrush(Color.FromArgb(0x55, _segmentText.R, _segmentText.G, _segmentText.B)));
        for (int i = 0; i < 3; i++) _modeDots[i].Fill = i == (int)mode ? dotOn : dotOff;

        if (items.Count == 0)
        {
            var ring = new Path { Data = Sector(0, 359.999, 0), Opacity = _segmentOpacity * 0.55,
                Fill = Frozen(new SolidColorBrush(_segmentColor)), Stroke = Frozen(new SolidColorBrush(_segmentColor)),
                StrokeThickness = Corner, StrokeLineJoin = PenLineJoin.Round };
            _segments.Children.Add(ring);
        }

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            double mid = MidAngle(i, items.Count), step = Step(items.Count);
            var label = new TextBlock
            {
                Text = LocUi.Bidi(item.Label), // format labels are already upper-case ("PNG"); presets keep their case ("720p")
                FontFamily = (FontFamily)FindResource("Orbit.Font.Display"),
                FontSize = (item.Glyph is null ? (items.Count > 6 ? 12.5 : 13.5) : 12) * ink,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center, FlowDirection = LocUi.Flow,
                TextWrapping = TextWrapping.Wrap,
            };
            TextBlock? glyph = null;
            var stack = new StackPanel();
            if (!item.IsGroupHeader && ItemPicture?.Invoke(item) is DrawingImage drawn)
            {
                // A drawn picture (a colour tag's dot) stands on its own, without the photo frame.
                double side = (items.Count > 8 ? 36 : 42) * ink;
                stack.Children.Add(new Image { Source = drawn, Width = side, Height = side, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3) });
            }
            else if (!item.IsGroupHeader && ItemPicture?.Invoke(item) is { } picture)
            {
                // A small, rounded preview of the result, with a hairline so a dark photo still has an edge.
                double side = (items.Count > 8 ? 34 : 40) * ink;
                stack.Children.Add(new Border
                {
                    Width = side, Height = side, CornerRadius = new CornerRadius(side * 0.26), HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(1 * ink),
                    BorderBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF))),
                    Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill },
                });
            }
            else if (item.Glyph is not null)
            {
                glyph = new TextBlock
                {
                    Text = item.Glyph, FontSize = 19 * ink,
                    FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3),
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = item.MirrorGlyph ? new ScaleTransform(-1, 1) : Transform.Identity,
                };
                stack.Children.Add(glyph);
            }
            stack.Children.Add(label);
            TextBlock? dots = null;
            if (item.IsGroupHeader)
            {
                dots = new TextBlock
                {
                    Text = "• • •", FontSize = 8 * ink, Opacity = 0.55, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0),
                };
                stack.Children.Add(dots);
            }
            AddSlice(i, items.Count, stack, label, glyph, dots, items.Count > 5 ? 64 : 78, items.Count > 4 ? 5 : 10);
        }
        Animate(animate);
    }

    /// <summary>Adds slice <paramref name="i"/> of <paramref name="count"/> with its content <paramref name="stack"/>, fitted inside the slice.</summary>
    private void AddSlice(int i, int count, StackPanel stack, TextBlock label, TextBlock? glyph, TextBlock? dots, double maxWidth, double maxShift)
    {
        double mid = MidAngle(i, count), step = Step(count);
        var fill = new SolidColorBrush(_segmentColor);
        var shape = new Path
        {
            Data = Sector(mid - step / 2, mid + step / 2, count == 1 ? 0 : Gap),
            Fill = fill, Stroke = fill, StrokeThickness = Corner, StrokeLineJoin = PenLineJoin.Round,
            // Opacity on the element (not the brush): fill and rounded stroke overlap without banding.
            Opacity = _segmentOpacity,
        };
        double rad = mid * Math.PI / 180;
        var center = new Point(Extent / 2 + LabelR * Math.Cos(rad), Extent / 2 + LabelR * Math.Sin(rad));
        center = FitLabel(stack, label, center, maxWidth, maxShift, mid, step);
        System.Windows.Controls.Canvas.SetLeft(stack, center.X - stack.DesiredSize.Width / 2);
        System.Windows.Controls.Canvas.SetTop(stack, center.Y - stack.DesiredSize.Height / 2);

        var lift = new TranslateTransform();
        var pop = new ScaleTransform(1, 1);
        stack.RenderTransformOrigin = new Point(0.5, 0.5);
        stack.RenderTransform = pop;
        var group = new Canvas { Width = Extent, Height = Extent, RenderTransform = lift };
        group.Children.Add(shape);
        group.Children.Add(stack);
        _segments.Children.Add(group);

        var visual = new SegmentVisual { Group = group, Shape = shape, Fill = fill, Label = label, Glyph = glyph, Dots = dots, Lift = lift, Angle = mid, Pop = pop };
        _visuals.Add(visual);
        Paint(visual, null);
    }

    private void Animate(bool animate)
    {
        if (animate && !ThemeManager.Current.ReduceMotion)
        {
            var d = TimeSpan.FromMilliseconds(140);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _segmentsSpin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-14, 0, d) { EasingFunction = ease });
            _segments.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, d) { EasingFunction = ease });
        }
        else
        {
            _segmentsSpin.BeginAnimation(RotateTransform.AngleProperty, null);
            _segments.BeginAnimation(OpacityProperty, null);
            _segmentsSpin.Angle = 0;
            _segments.Opacity = 1;
        }
    }

    public void SetHub(string value, string detail)
    {
        value = LocUi.Bidi(Loc.T(value)); detail = LocUi.Bidi(Loc.T(detail)); // (already done when it comes from SetContent: T and Bidi leave Arabic alone)
        _hubValue.Text = value;
        // Long labels ("Show in folder") fit the hub. A label with a status ("Media · off") is always the smaller size,
        // so turning through the pages never jumps between two sizes (Media · off was big, Toggles · off small).
        _hubValue.FontSize = value.Length > 11 || value.Contains(" · ") ? 13 : 16;
        _hubDetail.TextWrapping = detail.Length > 18 ? TextWrapping.Wrap : TextWrapping.NoWrap; // two short lines beat an ellipsis
        _hubDetail.Text = detail;
    }

    /// <param name="animate">False for offscreen renders (guide, film): a colour fade wouldn't have started yet.</param>
    public void SetHighlight(int index, bool animate = true)
    {
        if (index == _highlight) return;
        var previous = _highlight >= 0 && _highlight < _visuals.Count ? _visuals[_highlight] : null;
        _highlight = index;
        var current = index >= 0 && index < _visuals.Count ? _visuals[index] : null;
        if (previous is not null) Paint(previous, null, animate);
        if (current is not null) Paint(current, current, animate);
        if (current is not null && animate && _visuals.Count > 1) SnowPuff(current.Angle);
    }

    private void Paint(SegmentVisual v, SegmentVisual? highlighted, bool animate = false)
    {
        bool on = ReferenceEquals(v, highlighted);
        Color fill = on ? _accent : _segmentColor;
        double opacity = on ? 1 : _segmentOpacity;
        // A lone option is the whole ring: lifting it would just shift the ring.
        double rad = v.Angle * Math.PI / 180, lift = on && !ThemeManager.Current.ReduceMotion && _visuals.Count > 1 ? HoverLift : 0;
        if (animate && !ThemeManager.Current.ReduceMotion)
        {
            var dur = TimeSpan.FromMilliseconds(90);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            v.Fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(fill, dur) { EasingFunction = ease });
            v.Shape.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, dur) { EasingFunction = ease });
            v.Lift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(lift * Math.Cos(rad), dur) { EasingFunction = ease });
            v.Lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(lift * Math.Sin(rad), dur) { EasingFunction = ease });
            // 1.0: the icon and name grow a little with a soft spring on the way in, and settle back on the way out.
            double grow = on && _visuals.Count > 1 ? 1.07 : 1;
            IEasingFunction spring = on ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } : ease;
            var popTime = TimeSpan.FromMilliseconds(on ? 180 : 120);
            v.Pop.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(grow, popTime) { EasingFunction = spring });
            v.Pop.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(grow, popTime) { EasingFunction = spring });
        }
        else
        {
            // Apply immediately: a zero-length animation would only take effect on the next frame.
            v.Fill.BeginAnimation(SolidColorBrush.ColorProperty, null);
            v.Shape.BeginAnimation(OpacityProperty, null);
            v.Lift.BeginAnimation(TranslateTransform.XProperty, null);
            v.Lift.BeginAnimation(TranslateTransform.YProperty, null);
            v.Fill.Color = fill;
            v.Shape.Opacity = opacity;
            v.Lift.X = lift * Math.Cos(rad);
            v.Lift.Y = lift * Math.Sin(rad);
            v.Pop.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            v.Pop.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            v.Pop.ScaleX = v.Pop.ScaleY = 1;
        }
        var text = Frozen(new SolidColorBrush(on ? _onAccent : _segmentText));
        v.Label.Foreground = text;
        if (v.Glyph is not null) v.Glyph.Foreground = text;
        if (v.Dots is not null) v.Dots.Foreground = text;
    }

    // ------------------------------------------------------------------ placement & lifecycle

    /// <summary>
    /// Opens centred on <paramref name="cursor"/> (physical px), clamped so the disc stays inside the work area.
    /// Captures the frosted backdrop first (the wheel isn't visible yet, and BitBlt without CAPTUREBLT skips the drag image).
    /// </summary>
    /// <param name="hidden">
    /// Open in place but out of sight (see <see cref="HiddenOpacity"/>), until <see cref="Reveal"/>: for a drag from
    /// another app, which may not carry files at all. The wheel still takes the drag, so it learns what's in it.
    /// </param>
    public void Open(Win32.POINT cursor, double sizeFactor, bool animate, bool hidden = false)
    {
        StopAnimations();
        _hidden = hidden;
        if (hidden) _root.Opacity = HiddenOpacity; // before it's shown, so not one frame of it is seen
        var monitor = ScreenInfo.MonitorAt(cursor);
        _scale = monitor.Scale * sizeFactor;
        _density = 1;
        Busiest = 0;
        // Room for the biggest the wheel may grow to, so growing never moves it or runs off the screen.
        int discR = (int)Math.Ceiling(DiscR * _scale * MaxDensity), pad = (int)(4 * _scale);
        var work = monitor.WorkArea;
        int cx = Math.Clamp(cursor.X, work.Left + discR + pad, Math.Max(work.Left + discR + pad, work.Right - discR - pad));
        int cy = Math.Clamp(cursor.Y, work.Top + discR + pad, Math.Max(work.Top + discR + pad, work.Bottom - discR - pad));
        _center = new Win32.POINT(cx, cy);
        int max = (int)Math.Round(Extent * _scale * MaxDensity);
        _capture = new Win32.RECT(cx - max / 2, cy - max / 2, cx - max / 2 + max, cy - max / 2 + max);
        _backdrop.Source = SystemParameters.HighContrast ? null : ScreenInfo.Capture(_capture);
        Place();
        ApplyTheme();
        ApplyRect();
        if (!IsVisible) Show();
        ApplyRect();
        if (!hidden) Bloom(animate);
        StartFlakes();
    }

    /// <summary>
    /// Just enough for Windows to still count the wheel as being under the pointer (a window that is fully see-through
    /// lets the mouse, and a drag, pass through it), and far too little to see.
    /// </summary>
    private const double HiddenOpacity = 0.02;
    private bool _hidden;

    /// <summary>Opened out of sight and not shown yet.</summary>
    public bool IsHidden => _hidden && IsVisible;

    /// <summary>The wheel that was opened out of sight comes into view, as it usually opens.</summary>
    public void Reveal(bool animate)
    {
        if (!_hidden) return;
        _hidden = false;
        _root.Opacity = 1;
        Bloom(animate, HiddenOpacity); // never down to nothing: the drag over it would leave and come back
    }

    private void Bloom(bool animate, double from = 0)
    {
        if (animate && !ThemeManager.Current.ReduceMotion)
        {
            var ease = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
            var bloom = TimeSpan.FromMilliseconds(170);
            _bloom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.4, 1, bloom) { EasingFunction = ease });
            _bloom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4, 1, bloom) { EasingFunction = ease });
            _root.BeginAnimation(OpacityProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(110)));
            // The Christmas look: the snow lands on the rim as the wheel opens, with a soft settle.
            if (Festive.Active) _snowDrop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-7, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } });
        }
        else if (animate)
        {
            _root.BeginAnimation(OpacityProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(80)));
        }
    }

    /// <summary>Maps a physical screen point to a segment, <see cref="WheelGeometry.HitHub"/> or <see cref="WheelGeometry.HitOutside"/>.</summary>
    public int HitTest(Win32.POINT screen)
    {
        if (!IsVisible || _rect.Width <= 0) return HitOutside;
        double k = Extent / _rect.Width;
        double dx = (screen.X - _rect.Left) * k - Extent / 2, dy = (screen.Y - _rect.Top) * k - Extent / 2;
        return WheelGeometry.HitTest(dx, dy, _visuals.Count);
    }

    /// <summary>Closes the wheel. A confirmed drop gets a short "accept" pop; cancellation disappears instantly.</summary>
    public void Dismiss(bool confirmed)
    {
        if (!IsVisible) return;
        if (!confirmed || ThemeManager.Current.ReduceMotion) { HideNow(); return; }
        var d = TimeSpan.FromMilliseconds(90);
        // 1.0: the chosen slice "presses" in as the wheel lets go (a small dip, under a tenth of a second).
        if (_highlight >= 0 && _highlight < _visuals.Count)
        {
            var chosen = _visuals[_highlight].Pop;
            var press = new DoubleAnimation(0.94, TimeSpan.FromMilliseconds(70)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            chosen.BeginAnimation(ScaleTransform.ScaleXProperty, press);
            chosen.BeginAnimation(ScaleTransform.ScaleYProperty, press);
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        _bloom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.04, d) { EasingFunction = ease });
        _bloom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.04, d) { EasingFunction = ease });
        var fade = new DoubleAnimation(0, d) { EasingFunction = ease };
        fade.Completed += (_, _) => { if (_root.Opacity < 0.05) HideNow(); };
        _root.BeginAnimation(OpacityProperty, fade);
    }

    private void HideNow()
    {
        Hide();
        _hidden = false;
        StopAnimations();
        StopFlakes();
        _backdrop.Source = null; // don't keep a screen snapshot around
    }

    private void StopAnimations()
    {
        _bloom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _bloom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _root.BeginAnimation(OpacityProperty, null);
        _bloom.ScaleX = _bloom.ScaleY = 1;
        _root.Opacity = 1;
    }

    /// <summary>Shows and hides the window off-screen once so the first real open is instant (feasibility R4).</summary>
    public void Prewarm()
    {
        _rect = new Win32.RECT(-32000, -32000, -32000 + 64, -32000 + 64);
        Opacity = 0;
        ApplyRect();
        Show();
        UpdateLayout();
        Hide();
        Opacity = 1;
    }

    /// <summary>Sizes the window for the current density around the centre, and lines the frost up with the screen.</summary>
    private void Place()
    {
        int size = (int)Math.Round(Extent * _scale * _density);
        _rect = new Win32.RECT(_center.X - size / 2, _center.Y - size / 2, _center.X - size / 2 + size, _center.Y - size / 2 + size);
        double k = Extent / size, m = WheelGeometry.Margin, d = Disc;
        double w = _capture.Width * k, h = _capture.Height * k;
        double l = (_capture.Left - _rect.Left) * k - m, t = (_capture.Top - _rect.Top) * k - m;
        _backdrop.Width = w;
        _backdrop.Height = h;
        _backdrop.Margin = new Thickness(l, t, d - l - w, d - t - h);
    }

    /// <summary>The frost laid out for a snapshot of exactly the window (design-review renders).</summary>
    private void ResetBackdrop()
    {
        double m = WheelGeometry.Margin;
        _backdrop.Width = _backdrop.Height = Extent;
        _backdrop.Margin = new Thickness(-m);
    }

    private void ApplyRect() =>
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, _rect.Left, _rect.Top, _rect.Width, _rect.Height, Win32.SWP_NOACTIVATE);

    // ------------------------------------------------------------------ design review

    /// <summary>Renders the wheel offscreen over a sample wallpaper (used by --render-ui; no screen capture).</summary>
    /// <param name="wallpaperBehind">False renders the wheel alone on transparency (wallpaper only shows through the frost).</param>
    public BitmapSource RenderPreview(ImageSource wallpaper, double scale, bool wallpaperBehind = true)
    {
        ResetBackdrop();
        _backdrop.Source = wallpaper;
        _root.Measure(new Size(Extent, Extent));
        _root.Arrange(new Rect(0, 0, Extent, Extent));
        _root.UpdateLayout();
        scale *= _density; // a crowded page renders as big as it opens
        int px = (int)Math.Ceiling(Extent * scale);
        var bmp = new RenderTargetBitmap(px, px, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (wallpaperBehind)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawImage(wallpaper, new Rect(0, 0, Extent, Extent));
            bmp.Render(dv);
        }
        bmp.Render(_root);
        bmp.Freeze();
        _backdrop.Source = null;
        return bmp;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Annular sector with rounded corners: inset geometry stroked with a round join.</summary>
    internal static Geometry Sector(double startDeg, double endDeg, double gap)
    {
        double ro = OuterR - Corner / 2, ri = InnerR + Corner / 2;
        // One option fills the whole ring. An arc can't start and end at the same point (it collapses into a thin
        // line), so a full ring is drawn as the space between two circles.
        if (endDeg - startDeg >= 359.5)
        {
            var centre = new Point(Extent / 2, Extent / 2);
            var ring = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(centre, ro, ro), new EllipseGeometry(centre, ri, ri));
            ring.Freeze();
            return ring;
        }
        double gapOut = gap == 0 ? 0 : (gap / 2 + Corner / 2) / ro * 180 / Math.PI;
        double gapIn = gap == 0 ? 0 : (gap / 2 + Corner / 2) / ri * 180 / Math.PI;
        Point P(double r, double deg) => new(Extent / 2 + r * Math.Cos(deg * Math.PI / 180), Extent / 2 + r * Math.Sin(deg * Math.PI / 180));
        double a0 = startDeg + gapOut, a1 = endDeg - gapOut, b0 = startDeg + gapIn, b1 = endDeg - gapIn;

        var fig = new PathFigure { StartPoint = P(ro, a0), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new ArcSegment(P(ro, a1), new Size(ro, ro), 0, a1 - a0 > 180, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(P(ri, b1), true));
        fig.Segments.Add(new ArcSegment(P(ri, b0), new Size(ri, ri), 0, b1 - b0 > 180, SweepDirection.Counterclockwise, true));
        var geo = new PathGeometry([fig]);
        geo.Freeze();
        return geo;
    }

    /// <summary>
    /// Keeps a segment's label inside its own slice: within the ring and between the slice's sides (centred on
    /// <paramref name="mid"/>, <paramref name="step"/> degrees wide). A long label ("Watermark", "Show in folder") would
    /// otherwise run into the next slice or past the rim. Icons and labels stay on the slice's centre line wherever a
    /// wrap or a slightly smaller font makes them fit; only then are they nudged, up to <paramref name="maxShift"/> units.
    /// Returns the centre to place the stack at.
    /// </summary>
    private static Point FitLabel(StackPanel stack, TextBlock label, Point center, double maxWidth, double maxShift, double mid, double step)
    {
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        var shifts = new List<Vector>();
        for (double x = -maxShift; x <= maxShift; x += 1)
            for (double y = -maxShift; y <= maxShift; y += 1)
                if (x * x + y * y <= maxShift * maxShift) shifts.Add(new Vector(x, y));
        shifts.Sort((a, b) => a.LengthSquared.CompareTo(b.LengthSquared));

        // Narrower wraps first; if even that fails, a slightly smaller font. Never wrap inside a word ("Downloa/ds").
        // The first pass keeps the stack centred (icons line up around the wheel); the second may nudge it.
        double baseSize = label.FontSize;
        var centred = new List<Vector> { new(0, 0) };
        foreach (var allowed in new[] { centred, shifts })
            foreach (double scale in new[] { 1.0, 0.93, 0.86, 0.8 })
            {
                label.FontSize = baseSize * scale;
                double minWidth = Math.Max(36, WidestWord(label));
                for (double w = maxWidth; w >= minWidth; w -= 4)
                {
                    var fit = TryFit(w, allowed);
                    if (fit is { } c) return c;
                }
                if (TryFit(Math.Ceiling(minWidth), allowed) is { } tight) return tight;
            }
        label.FontSize = baseSize;
        label.MaxWidth = maxWidth; // nothing fits (very long text): keep the original layout
        label.InvalidateMeasure();
        stack.InvalidateMeasure();
        stack.Measure(inf);
        return center;

        Point? TryFit(double w, List<Vector> allowed)
        {
            label.MaxWidth = w;
            // Not in the visual tree yet, so a repeat Measure with the same size would return the cached result.
            label.InvalidateMeasure();
            stack.InvalidateMeasure();
            stack.Measure(inf);
            // Test the label's own box (between the glyph and any group dots), not the whole stack's.
            double lw = label.DesiredSize.Width, lh = label.DesiredSize.Height, above = 0;
            foreach (UIElement child in stack.Children) { if (child == label) break; above += child.DesiredSize.Height; }
            double below = -stack.DesiredSize.Height / 2 + above + lh / 2;
            foreach (var s in allowed)
            {
                var c = center + s;
                if (LabelFits(c.X - Extent / 2, c.Y + below - Extent / 2, lw, lh, mid, step)) return c;
            }
            return null;
        }
    }

    /// <summary>Width of the label's longest word at its current font, so wrapping never splits a word.</summary>
    private static double WidestWord(TextBlock label)
    {
        double widest = 0;
        foreach (var word in label.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var probe = new TextBlock { Text = word, FontFamily = label.FontFamily, FontSize = label.FontSize, FontWeight = label.FontWeight };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, probe.DesiredSize.Width);
        }
        return widest;
    }

    private TextBlock HubText(double size, FontWeight weight, double opacity) => new()
    {
        FontSize = size, FontWeight = weight, Opacity = opacity, TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = (FontFamily)FindResource("Orbit.Font.Display"),
        FlowDirection = LocUi.Flow, // the wheel is drawn left to right; its Arabic text still reads right to left
    };

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}

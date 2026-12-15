using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace OrbitDrop.UI;

/// <summary>
/// The Christmas look (owner, 2026-12-02: the snowy holly icon, snow on the wheel, snowy cards with a candy-cane bar,
/// frosty snow in light mode, "everything"): on from December 1 to January 2 unless Appearance › Christmas look is off,
/// never in high contrast. Shapes are in the caller's own units; the colours follow the theme. The snow gets a little
/// deeper every day of December (a dusting on the 1st, a proper pile by Christmas Eve).
/// </summary>
public static class Festive
{
    /// <summary>Appearance › Christmas look (on by default; it only shows in the season anyway).</summary>
    public static bool Enabled
    {
        get => _enabled;
        set { StartedWith ??= value; if (_enabled == value) return; _enabled = value; Changed?.Invoke(); }
    }
    private static bool _enabled = true;

    /// <summary>What the switch was when OrbitDrop started: the icons and cards made then keep that look until a restart.</summary>
    public static bool? StartedWith { get; private set; }

    /// <summary>The switch moved: the falling snow and the top snow come and go at once (owner, 2026-12-03).</summary>
    public static event Action? Changed;

    /// <summary>
    /// Shows <paramref name="e"/> only while the look is on, following the switch live: the snow melts away (fades and
    /// sinks a little) when it's turned off and drifts back in when it's turned on (owner, 2026-12-03: "feels rough…
    /// add some smoothness"). Instant when Windows asks for less motion.
    /// </summary>
    private static void FollowSwitch(FrameworkElement e)
    {
        var shift = new TranslateTransform();
        if (e.RenderTransform is Transform t && t != Transform.Identity) e.RenderTransform = new TransformGroup { Children = { t, shift } };
        else e.RenderTransform = shift;
        bool? shown = null;
        void Update(bool animate)
        {
            bool on = Active;
            if (shown == on) return;
            shown = on;
            bool still = !animate || ThemeManager.Current.ReduceMotion;
            var ease = new CubicEase { EasingMode = on ? EasingMode.EaseOut : EasingMode.EaseIn };
            var time = TimeSpan.FromMilliseconds(on ? 650 : 480);
            if (on) e.Visibility = Visibility.Visible;
            if (still)
            {
                e.BeginAnimation(UIElement.OpacityProperty, null); shift.BeginAnimation(TranslateTransform.YProperty, null);
                e.Opacity = 1; shift.Y = 0;
                if (!on) e.Visibility = Visibility.Collapsed;
                return;
            }
            var fade = new DoubleAnimation(on ? 0 : 1, on ? 1 : 0, time) { EasingFunction = ease };
            if (!on) fade.Completed += (_, _) => { if (shown == false) e.Visibility = Visibility.Collapsed; };
            e.BeginAnimation(UIElement.OpacityProperty, fade);
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? -10 : 0, on ? 0 : 8, time) { EasingFunction = ease });
        }
        void OnChanged() => e.Dispatcher.BeginInvoke(() => Update(true));
        e.Loaded += (_, _) => { Changed -= OnChanged; Changed += OnChanged; Update(false); };
        e.Unloaded += (_, _) => Changed -= OnChanged;
    }

    /// <summary>For renders and tests: the day to draw ("--christmas" previews), instead of today.</summary>
    public static DateTime? Day { get; set; }

    private static DateTime Today => Day ?? DateTime.Now;

    public static bool InSeason(DateTime d) => d.Month == 12 || (d.Month == 1 && d.Day <= 2);

    public static bool Active => Enabled && !SystemParameters.HighContrast && InSeason(Today);

    /// <summary>How deep the snow is: 0.45 on December 1st, growing to 1.15 on the 24th, then staying.</summary>
    public static double Depth(DateTime d) => d.Month == 1 ? 1.15 : 0.45 + 0.7 * Math.Clamp((d.Day - 1) / 23.0, 0, 1);

    public static double Depth() => Depth(Today);

    // ------------------------------------------------------------------ colours
    // Dark mode: plain white snow (as approved). Light mode: "frosty" snow, pale ice blue with a deeper blue edge and a
    // soft underside, so it still reads on the white wheel and cards.
    public static Color Snow => ThemeManager.Current.IsDark ? Colors.White : Color.FromRgb(0xE4, 0xF0, 0xFB);
    public static Color? Edge => ThemeManager.Current.IsDark ? null : Color.FromRgb(0x8F, 0xB2, 0xD4);
    public static Color? Under => ThemeManager.Current.IsDark ? null : Color.FromRgb(0xB9, 0xD3, 0xEC);
    public static Color FlakeColor => ThemeManager.Current.IsDark ? Colors.White : Color.FromRgb(0x8F, 0xB0, 0xCF);
    public static readonly Color CaneRed = Color.FromRgb(0xD7, 0x26, 0x2E);

    /// <summary>A snow shape with its frosty underside and edge in light mode, ready to add to a canvas.</summary>
    public static IEnumerable<Shape> SnowShapes(Geometry g, double underOffset)
    {
        if (Under is { } under) yield return new Path { Data = g, Fill = Frozen(new SolidColorBrush(under)), RenderTransform = new TranslateTransform(0, underOffset), IsHitTestVisible = false };
        var top = new Path { Data = g, Fill = Frozen(new SolidColorBrush(Snow)), IsHitTestVisible = false };
        if (Edge is { } edge) { top.Stroke = Frozen(new SolidColorBrush(edge)); top.StrokeThickness = 0.9; top.StrokeLineJoin = PenLineJoin.Round; }
        yield return top;
    }

    // ------------------------------------------------------------------ shapes
    /// <summary>Snow resting on the top of a disc of radius <paramref name="r"/> (wheel units): thickest at 12 o'clock.</summary>
    public static Geometry RimSnow(double cx, double cy, double r, double depth)
    {
        Point P(double deg, double rr) => new(cx + rr * Math.Cos(deg * Math.PI / 180), cy + rr * Math.Sin(deg * Math.PI / 180));
        var fig = new PathFigure { StartPoint = P(205, r + 2), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new ArcSegment(P(335, r + 2), new Size(r + 2, r + 2), 0, false, SweepDirection.Clockwise, true));
        const int n = 14;
        for (int i = 0; i <= n; i++)
        {
            double a = 335 - 130.0 * i / n, t = Math.Sin(Math.PI * i / n);
            fig.Segments.Add(new LineSegment(P(a, r - 4 - t * 17 * depth - (i % 2) * 4 * depth), true));
        }
        return Freeze(new PathGeometry([fig]));
    }

    /// <summary>
    /// Snow lying along a card's top edge (DIPs, the edge at y = 0): soft mounds just above it, a few drips in the middle,
    /// tapering onto the edge a little inside both rounded corners so nothing hangs off the card.
    /// </summary>
    public static Geometry CardSnow(double width, double depth = 1)
    {
        const double k = 0.43, r = 18 * k;
        double a = 8, b = width - 8, d = 16 * k * depth; // 8 DIPs in: clear of the card's 10 px rounded corners
        int n = Math.Max(6, (int)Math.Round((b - a) / (70 * k)));
        double seg = (b - a - 2 * r) / n;
        var fig = new PathFigure { StartPoint = new Point(a, 1), IsClosed = true, IsFilled = true };
        void Q(double cx, double cy, double x, double y) => fig.Segments.Add(new QuadraticBezierSegment(new Point(cx, cy), new Point(x, y), true));
        Q(a + 1, -2.6, a + r, -2.6);
        for (int i = 1; i <= n; i++) { double x = a + r + seg * i, h = (6 + 10 * Math.Abs(Math.Sin(i * 1.3))) * k * Math.Min(1.2, 0.6 + 0.5 * depth); Q(x - seg / 2, -h - 2.6, x, -2.6); }
        Q(b - 1, -2.6, b, 1);
        var xs = new List<double> { b };
        for (int j = 0; j < n - 1; j++) xs.Add(a + r + seg * (n - 1 - j));
        xs.Add(a);
        for (int i = 1; i < xs.Count; i++)
        {
            bool end = i == 1 || i == xs.Count - 1;
            double dd = end ? d * 0.15 : d * (0.35 + 0.65 * Math.Abs(Math.Sin(i * 2.1)));
            Q((xs[i - 1] + xs[i]) / 2, dd + (end ? 1 : 2.6), xs[i], end ? 1 : d * 0.3);
        }
        return Freeze(new PathGeometry([fig]));
    }

    /// <summary>A six-armed snowflake of radius <paramref name="r"/> around (0,0), to be stroked.</summary>
    public static Geometry Flake(double r)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (int arm = 0; arm < 6; arm++)
            {
                double t = arm * Math.PI / 3, cs = Math.Cos(t), sn = Math.Sin(t);
                c.BeginFigure(new Point(0, 0), false, false); c.LineTo(new Point(cs * r, sn * r), true, false);
                foreach (double dd in new[] { -0.7, 0.7 })
                {
                    var bp = new Point(cs * r * 0.6, sn * r * 0.6);
                    c.BeginFigure(bp, false, false); c.LineTo(new Point(bp.X + Math.Cos(t + dd) * r * 0.28, bp.Y + Math.Sin(t + dd) * r * 0.28), true, false);
                }
            }
        return Freeze(g);
    }

    /// <summary>The candy-cane stripes for a progress bar: red and white (red and blush in light mode), moving slowly.</summary>
    public static Brush CandyCane(double stripe = 4)
    {
        var dg = new DrawingGroup();
        dg.Children.Add(new GeometryDrawing(Frozen(new SolidColorBrush(CaneRed)), null, new RectangleGeometry(new Rect(0, 0, stripe, stripe * 2))));
        dg.Children.Add(new GeometryDrawing(Frozen(new SolidColorBrush(ThemeManager.Current.IsDark ? Colors.White : Color.FromRgb(0xF6, 0xD5, 0xD7))), null, new RectangleGeometry(new Rect(stripe, 0, stripe, stripe * 2))));
        var move = new TranslateTransform();
        var brush = new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, stripe * 2, stripe * 2), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        var group = new TransformGroup(); group.Children.Add(new SkewTransform(-45, 0)); group.Children.Add(move);
        brush.Transform = group;
        if (!ThemeManager.Current.ReduceMotion)
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, stripe * 2, TimeSpan.FromMilliseconds(700)) { RepeatBehavior = RepeatBehavior.Forever });
        return brush;
    }

    /// <summary>Snow hanging from a window's top edge (DIPs, the edge at y = 0): a band with soft round scallops below it.</summary>
    public static Geometry TopCap(double width, double depth = 1)
    {
        double band = 3 + 3 * depth, step = 30;
        var fig = new PathFigure { StartPoint = new Point(0, -2), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new Point(width, -2), true));
        fig.Segments.Add(new LineSegment(new Point(width, band), true));
        int n = (int)Math.Ceiling(width / step);
        for (int i = n - 1; i >= 0; i--)
        {
            double x0 = Math.Min(width, (i + 1) * step), x1 = i * step, b = band + (4 + 5 * Math.Abs(Math.Sin(i * 1.7))) * depth;
            fig.Segments.Add(new BezierSegment(new Point(x0, band + (b - band) * 1.3), new Point(x1, band + (b - band) * 1.3), new Point(x1, band), true));
        }
        return Freeze(new PathGeometry([fig]));
    }

    // ------------------------------------------------------------------ the snowy icon everywhere
    private static readonly Uri ChristmasPng = new("pack://application:,,,/OrbitDrop.UI;component/Assets/orbitdrop-christmas-1024.png");
    private static readonly Uri ChristmasIco = new("pack://application:,,,/OrbitDrop.UI;component/Assets/orbitdrop-christmas.ico");
    private static bool _hooked;

    /// <summary>
    /// In the season, every picture of the OrbitDrop icon (Settings, About, the tray menu, What's new, dialogs) and every
    /// window's own icon turn into the snowy holly one, as each one loads. Call once at start.
    /// </summary>
    public static void HookIcons()
    {
        if (_hooked) return;
        _hooked = true;
        // Loaded is a broadcast event (class handlers don't see it), so every window that opens is dressed instead:
        // ComponentDispatcher has no window hook, but each OrbitDrop window gets activated or shown through these two.
        EventManager.RegisterClassHandler(typeof(Window), Window.SizeChangedEvent, new SizeChangedEventHandler((s, _) => { if (s is Window w) Dress(w); }));
    }

    /// <summary>Puts the snowy icon on a window and on every picture of the logo inside it (once, in the season).</summary>
    public static void Dress(Window window)
    {
        if (!Active) return;
        if (window.Icon?.ToString() is { } icon && icon.Contains("orbitdrop.ico", StringComparison.OrdinalIgnoreCase)) window.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(ChristmasIco);
        SwapLogos(window);
    }

    /// <summary>Every picture of the logo under <paramref name="root"/> becomes the snowy one.</summary>
    public static void SwapLogos(DependencyObject root)
    {
        if (!Active) return;
        foreach (var img in Images(root))
            if (img.Source?.ToString() is { } src && src.Contains("/Assets/orbitdrop-", StringComparison.OrdinalIgnoreCase)
                && !src.Contains("christmas", StringComparison.OrdinalIgnoreCase) && src.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                img.Source = Picture(Math.Max(img.Width is > 0 and var w ? w : 64, 32));
    }

    private static IEnumerable<System.Windows.Controls.Image> Images(DependencyObject d)
    {
        if (d is System.Windows.Controls.Image i) yield return i;
        int n = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
        for (int k = 0; k < n; k++) foreach (var x in Images(VisualTreeHelper.GetChild(d, k))) yield return x;
    }

    private static System.Windows.Media.Imaging.BitmapImage Picture(double size)
    {
        var b = new System.Windows.Media.Imaging.BitmapImage();
        b.BeginInit(); b.UriSource = ChristmasPng; b.DecodePixelWidth = (int)Math.Min(1024, size * 3); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
        return b;
    }

    /// <summary>Snow along the top of a window's content (Settings, the Editor…): put it last in a grid that fills the window.</summary>
    public static FrameworkElement? WindowSnow()
    {
        if (!Active) return null;
        var host = new System.Windows.Controls.Canvas { VerticalAlignment = VerticalAlignment.Top, Height = 0, IsHitTestVisible = false, ClipToBounds = false };
        void Draw()
        {
            host.Children.Clear();
            double w = (host.Parent as FrameworkElement)?.ActualWidth ?? 0;
            if (w <= 0) return;
            foreach (var s in SnowShapes(TopCap(w, Depth()), 1.5)) host.Children.Add(s);
        }
        host.Loaded += (_, _) => { Draw(); if (host.Parent is FrameworkElement p) p.SizeChanged += (_, e) => { if (e.WidthChanged) Draw(); }; };
        FollowSwitch(host);
        return host;
    }

    /// <summary>
    /// Snow falling slowly through a window (owner, 2026-12-03: "can u put snow in the app?"): a few flakes drifting down
    /// over the whole window and settling at the bottom, never taking a click. Still flakes when Windows asks for less
    /// motion. Animations run on the render transform only, so it costs next to nothing.
    /// </summary>
    public static FrameworkElement? Snowfall(int count = 34)
    {
        if (!Active) return null;
        var host = new System.Windows.Controls.Canvas { IsHitTestVisible = false, ClipToBounds = true };
        var rnd = new Random(1203);
        var spots = Enumerable.Range(0, count).Select(_ => (X: rnd.NextDouble(), R: 2.6 + rnd.NextDouble() * 4.2, Speed: 0.55 + rnd.NextDouble() * 0.7, Phase: rnd.NextDouble(), Op: 0.3 + rnd.NextDouble() * 0.45)).ToArray();
        var brush = Frozen(new SolidColorBrush(FlakeColor));
        void Build()
        {
            host.Children.Clear();
            double w = host.ActualWidth, h = host.ActualHeight;            if (w <= 0 || h <= 0) return;
            bool still = ThemeManager.Current.ReduceMotion;
            for (int i = 0; i < spots.Length; i++)
            {
                var s = spots[i];
                var move = new TranslateTransform(s.X * w, s.Phase * h);
                var spin = new RotateTransform(s.Phase * 60);
                var flake = new Path { Data = Flake(s.R), Stroke = brush, StrokeThickness = s.R > 5 ? 1.3 : 1.0, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Opacity = s.Op,
                    RenderTransform = new TransformGroup { Children = { spin, move } } };
                host.Children.Add(flake);
                if (still) continue;
                var fall = TimeSpan.FromSeconds(h / 34 / s.Speed); // ~34 px a second at speed 1: calm, never busy
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-12, h + 12, fall) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = -TimeSpan.FromSeconds(fall.TotalSeconds * s.Phase) });
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(s.X * w - 10, s.X * w + 10, TimeSpan.FromSeconds(2.4 + i % 5 * 0.45)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
                spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, i % 2 == 0 ? 360 : -360, TimeSpan.FromSeconds(14 + i % 7)) { RepeatBehavior = RepeatBehavior.Forever });
            }
        }
        System.Windows.Threading.DispatcherTimer? debounce = null;
        host.SizeChanged += (_, _) =>
        {
            debounce ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(250), System.Windows.Threading.DispatcherPriority.Background, (_, _) => { debounce!.Stop(); Build(); }, host.Dispatcher);
            debounce.Stop(); debounce.Start();
        };
        // Settings moves its content into the window frame after building it (Unloaded, then Loaded at the same size, so
        // no SizeChanged): build once the new place has its size, and never clear on Unloaded.
        host.Loaded += (_, _) => host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { if (host.Children.Count == 0) Build(); });
        FollowSwitch(host);
        return host;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Geometry Freeze(Geometry g) { g.Freeze(); return g; }
}

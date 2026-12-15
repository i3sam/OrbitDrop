using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OrbitDrop.Windows.Interop;

namespace OrbitDrop.UI.Toasts;

public enum ToastKind { Running, Success, Info, Warning, Error }

/// <summary>A floating progress/result card. Never takes focus; never appears in the taskbar.</summary>
public partial class ToastWindow : Window
{
    private readonly DispatcherTimer _autoClose = new();
    private bool _closing;
    private bool _clickAnywhere = true;

    public ToastWindow()
    {
        InitializeComponent();
        FrostedGlass.Attach(this, CardGrid, new Thickness(17, 13, 0, 0), 9); // 1.0: the glass look
        SourceInitialized += (_, _) => Win32.AddExStyle(new WindowInteropHelper(this).Handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);
        _autoClose.Tick += (_, _) => { _autoClose.Stop(); FadeOutAndClose(); };
        MouseEnter += (_, _) => _autoClose.Stop();
        MouseLeave += (_, _) => { if (_autoClose.Interval > TimeSpan.Zero && Kind != ToastKind.Running) _autoClose.Start(); };
        MouseLeftButtonUp += (_, e) => { if (!_swiped && _clickAnywhere && ShowButton.Visibility == Visibility.Visible && e.OriginalSource is not System.Windows.Controls.Button) ShowRequested?.Invoke(); };
        // 1.0: drag a card to the right and it slides away, like Windows' own notifications.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Kind == ToastKind.Running || IsInButton(e.OriginalSource as DependencyObject)) return;
            _swipeFrom = e.GetPosition(this).X;
            _swiped = false;
            CaptureMouse();
        };
        MouseMove += (_, e) =>
        {
            if (_swipeFrom is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            double dx = Math.Max(0, e.GetPosition(this).X - from);
            if (dx > 6 && !_swiped)
            {
                _swiped = true;
                Root.BeginAnimation(OpacityProperty, null); // the fade-in no longer holds it
                _autoClose.Stop();
            }
            if (!_swiped) return;
            Slide.BeginAnimation(TranslateTransform.XProperty, null);
            Slide.X = dx;
            Root.Opacity = Math.Max(0.15, 1 - dx / 320);
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (_swipeFrom is null) return;
            _swipeFrom = null;
            ReleaseMouseCapture();
            if (!_swiped) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (Slide.X > 90)
            {
                // Far enough: off it goes.
                _autoClose.Stop();
                var away = new DoubleAnimation(ActualWidth, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
                away.Completed += (_, _) => Close();
                Slide.BeginAnimation(TranslateTransform.XProperty, away);
                Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));
            }
            else
            {
                // Not far enough: it springs back.
                var back = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 }, FillBehavior = FillBehavior.Stop };
                back.Completed += (_, _) => Slide.X = 0;
                Slide.BeginAnimation(TranslateTransform.XProperty, back);
                Root.Opacity = 1;
                if (_autoClose.Interval > TimeSpan.Zero && Kind != ToastKind.Running && !IsMouseOver) _autoClose.Start();
            }
        };
        Shadow.Opacity = ThemeManager.Number("ToastShadowOpacity");
        SetIndeterminate(true);
        if (Festive.Active) AddSnow();
    }

    /// <summary>The Christmas look: snow lying along the card's top edge (redrawn if the card changes width).</summary>
    private void AddSnow()
    {
        var snow = new System.Windows.Controls.Canvas { VerticalAlignment = VerticalAlignment.Top, Height = 0, IsHitTestVisible = false };
        Root.Children.Add(snow);
        void Draw()
        {
            snow.Children.Clear();
            if (Root.ActualWidth <= 0) return;
            foreach (var s in Festive.SnowShapes(Festive.CardSnow(Root.ActualWidth, Festive.Depth()), 1.2)) snow.Children.Add(s);
        }
        Root.SizeChanged += (_, e) => { if (e.WidthChanged) Draw(); };
        Draw();
    }

    private Brush? _cane;

    public ToastKind Kind { get; private set; } = ToastKind.Running;

    private double? _swipeFrom;
    private bool _swiped;

    private static bool IsInButton(DependencyObject? d)
    {
        for (; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    public event Action? CancelRequested;
    public event Action? ShowRequested;
    public event Action? UndoRequested;

    /// <summary>Shows or hides the Undo link (only on a finished card).</summary>
    public void SetUndo(bool visible)
    {
        UndoButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateActionRow();
    }

    /// <summary>
    /// Shows a picture of what was made in place of the status circle (the status moves to a small badge on its corner).
    /// <paramref name="count"/> above 1 draws the picture on a little stack. Null goes back to the plain circle.
    /// </summary>
    public void SetThumbnail(ImageSource? image, int count = 1)
    {
        ThumbImage.ImageSource = image;
        bool on = image is not null;
        ThumbHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        StatusHost.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        StackBack1.Visibility = on && count > 1 ? Visibility.Visible : Visibility.Collapsed;
        StackBack2.Visibility = on && count > 2 ? Visibility.Visible : Visibility.Collapsed;
        if (on && !ThemeManager.Current.ReduceMotion)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ThumbHost.RenderTransformOrigin = new Point(0.5, 0.5);
            var grow = new ScaleTransform(0.85, 0.85);
            ThumbHost.RenderTransform = grow;
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            ThumbHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }
    }

    private void UpdateActionRow() =>
        ActionRow.Visibility = ShowButton.Visibility == Visibility.Visible || UndoButton.Visibility == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 1.0: a card with its own buttons under the words ("Open", "Snooze again"…), replacing Show and Undo. Each one
    /// closes the card and does its job. The card stays until one is clicked or it's dismissed (no auto close).
    /// </summary>
    public void SetLinks(params (string Label, Action Do)[] links)
    {
        ShowButton.Visibility = Visibility.Collapsed;
        UndoButton.Visibility = Visibility.Collapsed;
        _clickAnywhere = false;
        foreach (var old in ActionRow.Children.OfType<System.Windows.Controls.Button>().Where(b => b.Tag as string == "link").ToList()) ActionRow.Children.Remove(old);
        foreach (var (label, act) in links)
        {
            var b = new System.Windows.Controls.Button { Content = label, Style = (Style)FindResource("Orbit.Button.Link"), Margin = new Thickness(0, 0, 4, 0), Tag = "link" };
            b.Click += (_, _) => { FadeOutAndClose(); act(); };
            ActionRow.Children.Add(b);
        }
        ActionRow.Visibility = links.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Cursor = null;
    }

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>The content root, for offscreen design-review renders.</summary>
    public FrameworkElement ContentRoot => Root;

    public void SetRunning(string title, string detail, double fraction, bool indeterminate)
    {
        Kind = ToastKind.Running;
        TitleText.Text = title;
        DetailText.Text = detail;
        CloseButton.ToolTip = "Cancel";
        AutomationProperties(title, detail);
        SetIndeterminate(indeterminate);
        if (!indeterminate) SetArc(fraction);
        if (Festive.Active) ProgressFill.Background = _cane ??= Festive.CandyCane(3); // a candy cane while it works
        AnimateProgress(fraction);
    }

    /// <summary>Turns the "Show" link into a named action that only fires from the button itself, not a click on the card.</summary>
    public void SetAction(string label)
    {
        ShowButton.Content = label;
        ShowButton.ToolTip = null;
        _clickAnywhere = false;
    }

    public void SetResult(ToastKind kind, string title, string detail, bool canShow, TimeSpan autoClose)
    {
        Kind = kind;
        TitleText.Text = title;
        DetailText.Text = detail;
        CloseButton.ToolTip = "Dismiss";
        ShowButton.Visibility = canShow ? Visibility.Visible : Visibility.Collapsed;
        UpdateActionRow();
        Cursor = canShow && _clickAnywhere ? Cursors.Hand : null;
        AutomationProperties(title, detail);

        RingSpin.BeginAnimation(RotateTransform.AngleProperty, null);
        RingHost.Visibility = Visibility.Collapsed;
        Badge.Visibility = Visibility.Visible;
        (string glyph, string brush) = kind switch
        {
            ToastKind.Success => ("", "Orbit.Success"),
            ToastKind.Warning => ("", "Orbit.Warning"),
            ToastKind.Error => ("", "Orbit.Danger"),
            _ => ("", "Orbit.Accent"),
        };
        BadgeGlyph.Text = glyph;
        ThumbBadgeGlyph.Text = glyph;
        Badge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, brush);
        ThumbBadge.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, brush);
        ProgressFill.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, brush);
        AnimateProgress(1);

        _autoClose.Stop();
        _autoClose.Interval = autoClose;
        if (autoClose > TimeSpan.Zero && !IsMouseOver) _autoClose.Start();
    }

    public void PlayEnter()
    {
        if (ThemeManager.Current.ReduceMotion) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void FadeOutAndClose()
    {
        if (_closing) return;
        _closing = true;
        _autoClose.Stop();
        if (ThemeManager.Current.ReduceMotion || !IsVisible) { Close(); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) => Close();
        Root.BeginAnimation(OpacityProperty, fade);
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        if (Kind == ToastKind.Running) CancelRequested?.Invoke();
        else FadeOutAndClose();
    }

    private void OnShow(object sender, RoutedEventArgs e) => ShowRequested?.Invoke();

    private void OnUndo(object sender, RoutedEventArgs e) => UndoRequested?.Invoke();

    private void SetIndeterminate(bool on)
    {
        if (on)
        {
            SetArc(0.25);
            if (!ThemeManager.Current.ReduceMotion && RingSpin.HasAnimatedProperties == false)
                RingSpin.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            RingSpin.BeginAnimation(RotateTransform.AngleProperty, null);
            RingSpin.Angle = 0;
        }
    }

    /// <summary>Draws a ring arc from 12 o'clock covering <paramref name="fraction"/> of the circle.</summary>
    private void SetArc(double fraction)
    {
        fraction = Math.Clamp(fraction, 0.02, 0.999);
        const double r = 12.5, c = 14;
        double a = fraction * 2 * Math.PI;
        var end = new Point(c + r * Math.Sin(a), c - r * Math.Cos(a));
        var fig = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, fraction > 0.5, SweepDirection.Clockwise, true));
        RingArc.Data = new PathGeometry([fig]);
    }

    private void AnimateProgress(double fraction)
    {
        double width = Math.Max(0, (ActualWidth > 0 ? ActualWidth : Width) - 32) * Math.Clamp(fraction, 0, 1);
        if (ThemeManager.Current.ReduceMotion)
        {
            ProgressFill.BeginAnimation(WidthProperty, null);
            ProgressFill.Width = width;
        }
        else ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromMilliseconds(160)));
    }

    private void AutomationProperties(string title, string detail) =>
        System.Windows.Automation.AutomationProperties.SetName(this, $"{title}. {detail}");
}

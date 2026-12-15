using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI.Settings;

/// <summary>
/// "Join the OrbitDrop community" (owner, 2026-11-20: people never saw the giveaway page in What's new, so the Discord
/// stayed small; "a Join our community clearable pop up, with a X"). A small card in the bottom-right corner of the
/// screen, above the taskbar: it never takes the focus, stays until it's closed, and is shown once (the app decides when).
/// Join the Discord opens the invite; the X and Not now close it for good.
/// </summary>
public sealed class CommunityInviteWindow : Window
{
    public CommunityInviteWindow(string text, Action join)
    {
        Title = "Join the OrbitDrop community";
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
        Width = 400; SizeToContent = SizeToContent.Height; UseLayoutRounding = true;
        SetResourceReference(ForegroundProperty, "Orbit.TextPrimary");
        FontFamily = (FontFamily)FindResource("Orbit.Font.Text");

        var icon = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/OrbitDrop.UI;component/Assets/orbitdrop-64.png")), Width = 36, Height = 36,
            Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = "Join the OrbitDrop community", Style = (Style)FindResource("Orbit.Text.BodyStrong"), FontSize = 15.5,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var close = new Button
        {
            Content = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Style = (Style)FindResource("Orbit.Button.Subtle"), Width = 28, Height = 28, MinHeight = 0, MinWidth = 0, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, -4, -6, 0), ToolTip = "Close",
        };
        System.Windows.Automation.AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => FadeOut();
        var head = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(icon); head.Children.Add(close); head.Children.Add(title);

        var body = new TextBlock { Text = text, Style = (Style)FindResource("Orbit.Text.Body"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }.WithSecondaryForeground();

        var joinButton = new Button { Content = "Join the Discord", Style = (Style)FindResource("Orbit.Button.Accent"), Padding = new Thickness(18, 8, 18, 8), MinWidth = 150 };
        joinButton.Click += (_, _) => { join(); FadeOut(); };
        var later = new Button { Content = "Not now", Style = (Style)FindResource("Orbit.Button.Subtle"), Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 8, 14, 8) };
        later.Click += (_, _) => FadeOut();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), Children = { joinButton, later } };

        var card = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(20, 18, 20, 18), Margin = new Thickness(16),
            Child = Glass(new StackPanel { Children = { head, body, buttons } }),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.22, Direction = 270 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.SurfaceBase");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        Content = card;

        // Bottom-right of the main screen's work area (above the taskbar), sliding up a little as it fades in.
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 8;
            Top = area.Bottom - ActualHeight - 8;
            card.RenderTransform = new TranslateTransform(0, 16);
            card.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        };
    }

    /// <summary>1.0: the glass look under the card's contents (see FrostedGlass).</summary>
    private Grid Glass(UIElement content)
    {
        var inside = new Grid { Margin = new Thickness(-20, -18, -20, -18) };
        inside.Children.Add(new Border { Padding = new Thickness(20, 18, 20, 18), Child = content });
        FrostedGlass.Attach(this, inside, new Thickness(17), 11);
        return inside;
    }

    private bool _closing;

    private void FadeOut()
    {
        if (_closing) return;
        _closing = true;
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}

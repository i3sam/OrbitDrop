using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OrbitDrop.Core;
using OrbitDrop.UI.Launcher;

namespace OrbitDrop.UI.Settings;

/// <summary>
/// 1.0.4 (owner, 2026-12-06: the small "Restart OrbitDrop to switch" link "appears out of nowhere… people would probably
/// not even recognize it… maybe a pop up"): picking another language opens a card over Settings, written in the
/// language just picked (a German speaker reads German before OrbitDrop has switched), with one big "Restart now" and a
/// small "Later". Later keeps the link on the Appearance page, as before.
/// </summary>
public partial class SettingsWindow
{
    private void WatchLanguage()
    {
        _vm.PropertyChanged += OnLanguagePicked;
        Closed += (_, _) => _vm.PropertyChanged -= OnLanguagePicked;
    }

    private void OnLanguagePicked(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsViewModel.LanguageCode) || !_vm.LanguageRestartVisible) return;
        // After the drop-down has closed, so the card isn't drawn under its popup.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => AskLanguageRestart(Loc.Resolve(_vm.LanguageCode)));
    }

    private void AskLanguageRestart(string code)
    {
        if (_confirmLayer is not null || Content is not Grid root) return;
        bool still = ThemeManager.Current.ReduceMotion;
        string T(string english) => Loc.In(code, english);
        string name = Loc.Languages.FirstOrDefault(l => l.Code == code).Name ?? code;
        bool rtl = code == "ar";

        var layer = new Grid { Opacity = 0, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        LocUi.SetKeep(layer, true); // already in the picked language
        Grid.SetColumnSpan(layer, Math.Max(1, root.ColumnDefinitions.Count));
        Grid.SetRowSpan(layer, Math.Max(1, root.RowDefinitions.Count));
        Panel.SetZIndex(layer, 1000);
        var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0x73, 0x00, 0x00, 0x00)) };
        layer.Children.Add(shade);

        var scale = new ScaleTransform(0.94, 0.94);
        var card = new Border
        {
            Width = 460, CornerRadius = new CornerRadius(16), Padding = new Thickness(28, 26, 28, 24), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.28 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        layer.Children.Add(card);

        var ask = new StackPanel();
        var globe = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 30, HorizontalAlignment = HorizontalAlignment.Left };
        globe.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
        ask.Children.Add(globe);
        ask.Children.Add(new TextBlock { Text = name, Style = LauncherUi.Style("Orbit.Text.Title"), FontSize = 24, Margin = new Thickness(0, 14, 0, 0) });
        var text = new TextBlock { Text = T("Restart OrbitDrop to switch to this language. It takes a few seconds, and your settings stay as they are."), Style = LauncherUi.Style("Orbit.Text.Body"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 21 };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        ask.Children.Add(text);
        var later = new Button { Content = T("Later"), Style = LauncherUi.Style("Orbit.Button.Standard"), Padding = new Thickness(18, 10, 18, 10), MinWidth = 96, IsCancel = true };
        var restart = new Button { Content = T("Restart now"), Style = LauncherUi.Style("Orbit.Button.Accent"), Padding = new Thickness(22, 10, 22, 10), MinWidth = 150, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
        ask.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0), Children = { later, restart } });
        card.Child = ask;

        root.Children.Add(layer);
        _confirmLayer = layer;
        Fade(layer, 0, 1, 160, still);
        Scale(scale, 0.94, 1, 220, still);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => restart.Focus());

        void Close()
        {
            if (_confirmLayer != layer) return;
            _confirmLayer = null;
            Fade(layer, 1, 0, 140, still, () => root.Children.Remove(layer));
            Scale(scale, 1, 0.96, 140, still);
        }
        later.Click += (_, _) => Close();
        shade.MouseLeftButtonDown += (_, _) => Close();
        layer.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        restart.Click += (_, _) => { restart.IsEnabled = false; _vm.RestartCommand.Execute(null); };
    }
}

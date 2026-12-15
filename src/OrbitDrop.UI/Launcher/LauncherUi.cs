using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OrbitDrop.Infrastructure;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.UI.Launcher;

/// <summary>Building blocks for Settings pages: tiles, chips, the key picker, keycaps and cards.</summary>
public static class LauncherUi
{
    public static Style Style(string key) => (Style)Application.Current.FindResource(key);

    /// <summary>An app's own icon, or (websites with no browser picked, Scenes) a rounded tile with a glyph.</summary>
    public static FrameworkElement Tile(ImageSource? icon, string glyph, double size, bool dark = false)
    {
        if (icon is not null)
        {
            var image = new Image { Source = icon, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28), VerticalAlignment = VerticalAlignment.Center };
        tile.SetResourceReference(Border.BackgroundProperty, dark ? "Orbit.Accent" : "Orbit.SubtleFill");
        var text = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Orbit.Font.Icons"), FontSize = size * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, dark ? "Orbit.OnAccent" : "Orbit.TextPrimary");
        tile.Child = text;
        return tile;
    }

    /// <summary>
    /// A switch for the Quick toggles wheel, as a picture: filled with the accent colour when it's on (like Windows'
    /// Quick Settings), a soft tile when it's off.
    /// </summary>

    /// <summary>A rounded pill with an icon and a name; "on" pills are filled with the accent.</summary>
    public static Button Chip(FrameworkElement icon, string text, bool on, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        icon.Margin = new Thickness(0, 0, 8, 0);
        row.Children.Add(icon);
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, FontWeight = FontWeights.Medium };
        label.SetResourceReference(TextBlock.ForegroundProperty, on ? "Orbit.OnAccent" : "Orbit.TextPrimary");
        row.Children.Add(label);
        var button = new Button { Content = row, Style = Style(on ? "Orbit.Button.Accent" : "Orbit.Button.Standard"), Padding = new Thickness(8, 6, 14, 6), Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A search box: a magnifying glass and "Search for an app" inside it until something is typed.</summary>
    public static (FrameworkElement Box, TextBox Input) SearchBox(string placeholder = "Search for an app")
    {
        var input = new TextBox { Padding = new Thickness(36, 9, 10, 9), FontSize = 13.5, VerticalContentAlignment = VerticalAlignment.Center };
        var glass = new TextBlock { Text = "", FontFamily = (FontFamily)Application.Current.FindResource("Orbit.Font.Icons"), FontSize = 14, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(13, 0, 0, 0) };
        glass.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var hint = new TextBlock { Text = placeholder, FontSize = 13.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(38, 0, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        input.TextChanged += (_, _) => hint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var box = new Grid();
        box.Children.Add(input);
        box.Children.Add(glass);
        box.Children.Add(hint);
        return (box, input);
    }

    public static TextBlock Section(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 16, 0, 8), Style = Style("Orbit.Text.Caption"),
    };

    public static uint HeldModifiers() => Common.ShortcutInput.HeldModifiers();

    public static uint MouseKey(MouseButton button) => Common.ShortcutInput.MouseKey(button);

    public const string PickHint = "Hold Ctrl or Alt and press a letter, number or F-key, like Ctrl + Alt + D. Or press a side button on your mouse.";

    /// <summary>
    /// A button showing a key combination ("Ctrl + Alt + D"). Click it and press keys; Esc cancels. <paramref name="check"/>
    /// says why a combination can't be used, or null.
    /// </summary>
    public static Button KeyPicker(string current, Func<string, string?> check, Action<string> chosen, TextBlock problem)
    {
        bool picking = false;
        var button = new Button { Content = KeyCombo.Display(current), Style = Style("Orbit.Button.Standard"), Padding = new Thickness(14, 7, 14, 7), MinWidth = 150 };
        button.Click += (_, _) => { picking = !picking; button.Content = picking ? "Press keys…" : KeyCombo.Display(current); problem.Visibility = Visibility.Collapsed; if (picking) button.Focus(); };
        button.LostKeyboardFocus += (_, _) => { if (picking) { picking = false; button.Content = KeyCombo.Display(current); } };
        button.PreviewKeyDown += (_, e) =>
        {
            if (!picking) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { picking = false; button.Content = KeyCombo.Display(current); return; }
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            Pick((uint)KeyInterop.VirtualKeyFromKey(key));
        };
        // A mouse's side buttons (alone or with keys), or the middle button with Ctrl or Alt.
        button.PreviewMouseDown += (_, e) =>
        {
            if (!picking || MouseKey(e.ChangedButton) is not (> 0 and var vk)) return;
            e.Handled = true;
            Pick(vk);
        };
        button.PreviewMouseUp += (_, e) => { if (MouseKey(e.ChangedButton) > 0) e.Handled = true; };
        return button;

        void Pick(uint vk)
        {
            string? combo = KeyCombo.Normalize(KeyCombo.Format(HeldModifiers(), vk));
            string? why = combo is null
                ? vk == KeyCombo.MouseMiddle ? "Hold Ctrl or Alt with the middle button: it's used everywhere on its own." : PickHint
                : check(combo);
            if (why is not null) { problem.Text = why; problem.Visibility = Visibility.Visible; return; }
            picking = false;
            current = combo!;
            button.Content = KeyCombo.Display(current);
            chosen(current);
        }
    }

    private static readonly string[] PopularApps =
    [
        "Google Chrome", "Spotify", "Discord", "WhatsApp", "Visual Studio Code", "Microsoft Edge", "Firefox", "Steam", "Microsoft Teams", "Slack",
        "Notion", "Telegram", "Word", "Excel", "PowerPoint", "Outlook", "OBS Studio", "Calculator", "Notepad", "Photoshop", "Riot Client", "VALORANT",
        "Epic Games Launcher", "Battle.net", "Xbox", "Zoom", "Brave", "Opera GX", "Figma", "Canva", "Netflix", "OneNote", "File Explorer",
    ];

    public static List<InstalledApp> Popular(IReadOnlyList<InstalledApp> apps) =>
        PopularApps.Select(name => apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || (name.Length > 6 && a.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)))).OfType<InstalledApp>().DistinctBy(a => a.Id).ToList();

    public static InstalledApp? Find(IReadOnlyList<InstalledApp> apps, params string[] names) =>
        names.Select(n => apps.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase) || a.Name.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase))).OfType<InstalledApp>().FirstOrDefault();

    /// <summary>"Visual Studio Code" → "VS Code", "Google Chrome" → "Chrome": names short enough for a slice.</summary>
    public static string Short(string name) => name switch
    {
        "Visual Studio Code" => "VS Code", "Google Chrome" => "Chrome", "Microsoft Edge" => "Edge", "Microsoft Teams" => "Teams",
        "Epic Games Launcher" => "Epic Games", "Riot Client" => "Riot", _ => name.Length > 18 ? name[..17].TrimEnd() + "…" : name,
    };

    /// <summary>Keycaps for a combination ("Ctrl", "Alt", "D"), in the style of the setup.</summary>
    public static FrameworkElement Keycaps(string combo, double size = 16)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in KeyCombo.Display(combo).Split('+', StringSplitOptions.TrimEntries))
        {
            if (row.Children.Count > 0) row.Children.Add(new TextBlock { Text = "+", FontSize = size, Opacity = 0.55, Margin = new Thickness(size * 0.35, 0, size * 0.35, 0), VerticalAlignment = VerticalAlignment.Center });
            var cap = new Border { CornerRadius = new CornerRadius(size * 0.4), Padding = new Thickness(size * 0.7, size * 0.3, size * 0.7, size * 0.4), BorderThickness = new Thickness(1, 1, 1, size * 0.18), MinWidth = size * 2.2 };
            cap.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill");
            cap.SetResourceReference(Border.BorderBrushProperty, "Orbit.StrokeStrong");
            cap.Child = new TextBlock { Text = part, FontSize = size, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(cap);
        }
        return row;
    }

    /// <summary>A card: rounded, with the theme's card fill and stroke.</summary>
    public static Border Card(UIElement child, Thickness? padding = null) =>
        new() { Style = Style("Orbit.Card"), Padding = padding ?? new Thickness(16, 12, 16, 12), Child = child };
}

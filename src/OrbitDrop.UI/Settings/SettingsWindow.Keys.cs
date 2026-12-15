using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Launcher;

namespace OrbitDrop.UI.Settings;

/// <summary>Settings › Keys: every OrbitDrop key in one list, with how it's doing (working, off, taken by another app).</summary>
public partial class SettingsWindow
{
    private IKeysHost? Host => _vm.Launcher;
    private enum KeyState { Working, TakenByAnotherApp, Waiting, Off }
    private static readonly Dock Dock_Left = System.Windows.Controls.Dock.Left, Dock_Right = System.Windows.Controls.Dock.Right;

    private void BuildKeysPage()
    {
        KeysPage.Children.Clear();
        KeysPage.Children.Add(new TextBlock { Text = "Keys", Style = LauncherUi.Style("Orbit.Text.Subtitle") });
        KeysPage.Children.Add(new TextBlock
        {
            Text = "Every OrbitDrop key in one place. Change any of them, or turn one off if another app needs it.",
            Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 0, 14),
        });
        if (Host is not { } host) return;
        var s = host.Settings;
        var d = new AppSettings(); // the keys OrbitDrop comes with, for the Reset buttons

        KeysPage.Children.Add(KeyLine(host, "", "The wheel", "Opens the wheel for the files you've selected.",
            s.KeyboardShortcut ? (host.WheelKeyWorks ? KeyState.Working : KeyState.TakenByAnotherApp) : KeyState.Off,
            s.WheelShortcut, null, combo => OtherKeyUses(host, combo),
            combo => { _vm.SetWheelShortcut(combo); RefreshWheelShortcut(); },
            on => host.Update(x => x.KeyboardShortcut = on), d.WheelShortcut));

        KeysPage.Children.Add(new TextBlock { Text = "Tip: any of these can be a side button on your mouse. Click a key, then press the button.", Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 14, 0, 0) });
        AddInputTools(host);
        AddSleepApps(host);
    }

    /// <summary>Another OrbitDrop key with the same combination, or another app's.</summary>
    private static string? OtherKeyUses(IKeysHost host, string combo)
    {
        string normal = KeyCombo.Normalize(combo) ?? "";
        var s = host.Settings;
        if (s.InputLockOn && KeyCombo.Normalize(s.InputLockShortcut) == normal) return "Input lock uses this one";
        if (s.ScreenTextOn && KeyCombo.Normalize(s.ScreenTextShortcut) == normal) return "Text from the screen uses this one";
        return KeyCombo.Normalize(s.WheelShortcut) == normal || host.ShortcutFree(combo) ? null : "Another app already uses this one. Try another.";
    }

    /// <summary>One key: a round icon, its name and what it opens, how it's doing, and (on the right) the key and a switch.</summary>
    private FrameworkElement KeyLine(IKeysHost host, string glyph, string title, string what, KeyState status, string key, string? note,
        Func<string, string?>? check, Action<string>? chosen, Action<bool> switched, string? original = null)
    {
        bool on = status != KeyState.Off;
        var row = new DockPanel();
        var icon = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, on ? "Orbit.Accent" : "Orbit.SubtleFill");
        var g = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        g.SetResourceReference(TextBlock.ForegroundProperty, on ? "Orbit.OnAccent" : "Orbit.TextPrimary");
        icon.Child = g;
        DockPanel.SetDock(icon, Dock_Left);
        row.Children.Add(icon);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var problem = new TextBlock { Style = LauncherUi.Style("Orbit.Text.Caption"), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        problem.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        if (check is not null && chosen is not null && on)
        {
            var picker = LauncherUi.KeyPicker(key, check, combo => { chosen(combo); BuildKeysPage(); }, problem);
            picker.Margin = new Thickness(0, 0, 12, 0);
            right.Children.Add(picker);
            if (original is not null && KeyCombo.Normalize(key) != KeyCombo.Normalize(original))
            {
                var reset = new Button { Content = "Reset", Style = LauncherUi.Style("Orbit.Button.Subtle"), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 10, 0),
                    ToolTip = $"Back to {KeyCombo.Display(original)}", VerticalAlignment = VerticalAlignment.Center };
                reset.Click += (_, _) => { chosen(original); BuildKeysPage(); };
                right.Children.Add(reset);
            }
        }
        else
        {
            var cap = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(12, 6, 12, 7), MinWidth = 150, Margin = new Thickness(0, 0, 12, 0), Opacity = on ? 1 : 0.55 };
            cap.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
            cap.Child = new TextBlock { Text = on ? KeyCombo.Display(key) : "Off", HorizontalAlignment = HorizontalAlignment.Center, Style = LauncherUi.Style("Orbit.Text.Body") };
            right.Children.Add(cap);
        }
        var toggle = new CheckBox { Style = LauncherUi.Style("Orbit.ToggleSwitch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(toggle, $"{title} key");
        toggle.Click += (_, _) => { switched(toggle.IsChecked == true); BuildKeysPage(); };
        right.Children.Add(toggle);
        DockPanel.SetDock(right, Dock_Right);
        row.Children.Add(right);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        words.Children.Add(new TextBlock { Text = title, Style = LauncherUi.Style("Orbit.Text.BodyStrong"), FontSize = 14.5 });
        words.Children.Add(new TextBlock { Text = what, Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        var (state, warn) = status switch
        {
            KeyState.Working => ("Ready", false),
            KeyState.TakenByAnotherApp => ("Another app already uses this key, so it doesn't reach OrbitDrop. Pick another one.", true),
            KeyState.Waiting => (note ?? "Not taken yet.", false),
            _ => ("Off: the key is free for your other apps.", false),
        };
        var stateText = new TextBlock { Text = state, Style = LauncherUi.Style("Orbit.Text.Caption"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        stateText.SetResourceReference(TextBlock.ForegroundProperty, warn ? "Orbit.Danger" : status == KeyState.Working ? "Orbit.AccentText" : "Orbit.TextSecondary");
        words.Children.Add(stateText);
        words.Children.Add(problem);
        row.Children.Add(words);

        var card = LauncherUi.Card(row, new Thickness(18, 14, 18, 14));
        card.Margin = new Thickness(0, 0, 0, 8);
        return card;
    }
}

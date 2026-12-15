using System.Windows;
using System.Windows.Controls;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Launcher;

namespace OrbitDrop.UI.Settings;

/// <summary>
/// 0.9.6 · Settings › Keys › Mouse and keyboard: Input lock and Focus follows the mouse (both free, both ideas from the
/// Discord server).
/// </summary>
public partial class SettingsWindow
{
    private void AddInputTools(IKeysHost host)
    {
        var s = host.Settings;
        KeysPage.Children.Add(LauncherUi.Section("Mouse and keyboard"));

        // Input lock: one key locks, the same key unlocks.
        var status = !s.InputLockOn ? KeyState.Off : host.InputLockKeyWorks ? KeyState.Working : KeyState.TakenByAnotherApp;
        KeysPage.Children.Add(KeyLine(host, "", "Input lock",
            "Locks the keyboard and mouse, for wiping the keyboard, a cat on the desk or a child watching a film. Press the same key to unlock.",
            status, s.InputLockShortcut, null, host.InputLockKeyProblem,
            combo => host.Update(x => x.InputLockShortcut = combo),
            on => host.Update(x => x.InputLockOn = on)));
        if (s.InputLockOn)
        {
            var options = new StackPanel();
            options.Children.Add(OptionRow("Lock the mouse too", "Off: only the keyboard is locked, so the mouse can still pause a film.", s.InputLockMouse,
                on => host.Update(x => x.InputLockMouse = on)));
            var tryIt = new Button { Content = "Try it now", Style = LauncherUi.Style("Orbit.Button.Standard"), Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
            tryIt.Click += (_, _) => host.LockInput();
            options.Children.Add(tryIt);
            options.Children.Add(new TextBlock
            {
                Text = $"Locked and forgot the key? Press Ctrl + Alt + Del, then Cancel: that always unlocks it.",
                Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
            });
            KeysPage.Children.Add(SubCard(options));
        }

        // 1.0 · Text from the screen: one key, draw a box, the words in it are ready to copy or translate.
        var screenStatus = !s.ScreenTextOn ? KeyState.Off : host.ScreenTextKeyWorks ? KeyState.Working : KeyState.TakenByAnotherApp;
        KeysPage.Children.Add(KeyLine(host, "", "Text from the screen",
            "Draw a box around anything: a comic, a photo, a paused video, an app that won't let you select. The words in it are ready to copy, or to translate.",
            screenStatus, s.ScreenTextShortcut, null,
            combo => KeyCombo.Normalize(combo) == KeyCombo.Normalize(s.ScreenTextShortcut) ? null : OtherKeyUses(host, combo),
            combo => host.Update(x => x.ScreenTextShortcut = combo),
            on => host.Update(x => x.ScreenTextOn = on)));
        if (s.ScreenTextOn)
        {
            var more = new StackPanel();
            var tryText = new Button { Content = "Try it now", Style = LauncherUi.Style("Orbit.Button.Standard"), Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left };
            tryText.Click += (_, _) => host.TryScreenText();
            more.Children.Add(tryText);
            more.Children.Add(new TextBlock
            {
                Text = "Read on your PC by Windows, in your Windows languages. Translate opens Bing Translator in your browser.",
                Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
            });
            KeysPage.Children.Add(SubCard(more));
        }

        // Focus follows the mouse.
        var focus = new StackPanel();
        focus.Children.Add(OptionRow("Focus follows the mouse", "The window under the pointer becomes the active one, no click needed. Windows' own setting, on only while OrbitDrop runs.",
            s.FocusFollowsMouse, on => host.Update(x => x.FocusFollowsMouse = on), big: true, glyph: ""));
        if (s.FocusFollowsMouse && !host.FocusWorks)
        {
            var warn = new TextBlock { Text = "Windows didn't take the setting. Restart OrbitDrop and try again.", Style = LauncherUi.Style("Orbit.Text.Caption"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(50, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            warn.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
            focus.Children.Add(warn);
        }
        if (s.FocusFollowsMouse)
        {
            var more = new StackPanel { Margin = new Thickness(50, 6, 0, 0) };
            more.Children.Add(InputDivider());
            more.Children.Add(OptionRow("Bring it to the front", "Off: it becomes active but stays behind the others.", s.FocusRaise, on => host.Update(x => x.FocusRaise = on)));
            more.Children.Add(InputDivider());
            more.Children.Add(OptionRow("Move the mouse onto new windows", "A window that just opened keeps the focus: the pointer jumps to it.", s.MouseToNewWindows, on => host.Update(x => x.MouseToNewWindows = on)));
            more.Children.Add(InputDivider());
            var delayRow = new DockPanel();
            var delay = new ComboBox { Width = 150, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (label, ms) in Delays) delay.Items.Add(new ComboBoxItem { Content = label, Tag = ms, IsSelected = ms == NearestDelay(s.FocusDelayMs) });
            System.Windows.Automation.AutomationProperties.SetName(delay, "How quickly a window becomes active");
            delay.SelectionChanged += (_, _) => { if (delay.SelectedItem is ComboBoxItem { Tag: int ms }) host.Update(x => x.FocusDelayMs = ms); };
            DockPanel.SetDock(delay, Dock_Right);
            delayRow.Children.Add(delay);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            words.Children.Add(new TextBlock { Text = "How quickly", Style = LauncherUi.Style("Orbit.Text.BodyStrong"), FontSize = 14 });
            words.Children.Add(new TextBlock { Text = "How long the pointer rests on a window before it becomes active.", Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap });
            delayRow.Children.Add(words);
            delayRow.Margin = new Thickness(0, 10, 0, 2);
            more.Children.Add(delayRow);
            focus.Children.Add(more);
        }
        var card = LauncherUi.Card(focus, new Thickness(18, 14, 18, 14));
        card.Margin = new Thickness(0, 0, 0, 8);
        KeysPage.Children.Add(card);
    }

    /// <summary>Settings › Keys' page, for the design review renders.</summary>
    public StackPanel KeysPageForReview => KeysPage;

    private static readonly (string Label, int Ms)[] Delays = [("Straight away", 0), ("Quick", 150), ("Relaxed", 400)];

    private static int NearestDelay(int ms) => Delays.MinBy(d => Math.Abs(d.Ms - ms)).Ms;

    /// <summary>A title, a line under it and a switch on the right.</summary>
    private FrameworkElement OptionRow(string title, string hint, bool on, Action<bool> changed, bool big = false, string? glyph = null)
    {
        var row = new DockPanel { Margin = new Thickness(0, big ? 0 : 10, 0, big ? 0 : 2) };
        if (glyph is not null)
        {
            var icon = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
            icon.SetResourceReference(Border.BackgroundProperty, on ? "Orbit.Accent" : "Orbit.SubtleFill");
            var g = new TextBlock { Text = glyph, FontFamily = (System.Windows.Media.FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.SetResourceReference(TextBlock.ForegroundProperty, on ? "Orbit.OnAccent" : "Orbit.TextPrimary");
            icon.Child = g;
            DockPanel.SetDock(icon, Dock_Left);
            row.Children.Add(icon);
        }
        var toggle = new CheckBox { Style = LauncherUi.Style("Orbit.ToggleSwitch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(toggle, title);
        toggle.Click += (_, _) => { changed(toggle.IsChecked == true); BuildKeysPage(); };
        DockPanel.SetDock(toggle, Dock_Right);
        row.Children.Add(toggle);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        words.Children.Add(new TextBlock { Text = title, Style = LauncherUi.Style("Orbit.Text.BodyStrong"), FontSize = big ? 14.5 : 14 });
        words.Children.Add(new TextBlock { Text = hint, Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        row.Children.Add(words);
        return row;
    }

    private static Border InputDivider()
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 0) };
        line.SetResourceReference(Border.BackgroundProperty, "Orbit.Stroke");
        return line;
    }

    /// <summary>Options that belong to the card above it, indented under it.</summary>
    private static Border SubCard(UIElement child)
    {
        var card = LauncherUi.Card(child, new Thickness(18, 4, 18, 14));
        card.Margin = new Thickness(50, -4, 0, 8);
        return card;
    }
}

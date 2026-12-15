using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OrbitDrop.Infrastructure;
using OrbitDrop.UI.Launcher;
using AppSleep = OrbitDrop.Windows.Shell.AppSleep;

namespace OrbitDrop.UI.Settings;

/// <summary>
/// Settings › Keys › Sleep in these apps (issue #11): apps where OrbitDrop keeps out of the way. While one of them is in
/// front (or, if chosen, simply open), OrbitDrop's keys and mouse buttons go to that app, and the drag trigger rests. Handy for games and apps that use the same keys.
/// </summary>
public partial class SettingsWindow
{
    private void AddSleepApps(IKeysHost host)
    {
        KeysPage.Children.Add(LauncherUi.Section("Sleep in these apps"));
        KeysPage.Children.Add(new TextBlock
        {
            Text = "In these apps OrbitDrop keeps out of the way: its keys and mouse buttons go to the app, and the drag trigger rests. Good for games and apps that use the same keys.",
            Style = LauncherUi.Style("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 10),
        });

        var apps = host.Settings.SleepApps;
        if (AppSleep.Asleep && AppSleep.Because is { } because)
        {
            var now = new TextBlock { Text = $"Sleeping now: {because}.", Style = LauncherUi.Style("Orbit.Text.Caption"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 8) };
            now.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.AccentText");
            KeysPage.Children.Add(now);
        }
        foreach (var app in apps) KeysPage.Children.Add(SleepLine(host, app));

        var add = new Button { Content = "Add an app", Style = LauncherUi.Style("Orbit.Button.Standard"), Padding = new Thickness(14, 8, 14, 8),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, apps.Length > 0 ? 4 : 0, 0, 0), IsEnabled = apps.Length < SleepApp.MaxApps };
        add.Click += (_, _) => ShowSleepMenu(host, add);
        KeysPage.Children.Add(add);
    }

    /// <summary>One chosen app: its icon and name, when OrbitDrop sleeps, and Remove.</summary>
    private FrameworkElement SleepLine(IKeysHost host, SleepApp app)
    {
        var row = new DockPanel();
        var icon = IconFor(AppCatalog.IconOf(app.Path), "", 28);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(icon, Dock_Left);
        row.Children.Add(icon);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var when = new ComboBox { Width = 170, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = "When OrbitDrop sleeps" };
        when.Items.Add(new ComboBoxItem { Content = "While it's in front", IsSelected = !app.WhileOpen });
        when.Items.Add(new ComboBoxItem { Content = "While it's open", IsSelected = app.WhileOpen });
        System.Windows.Automation.AutomationProperties.SetName(when, $"When OrbitDrop sleeps for {app.Name}");
        when.SelectionChanged += (_, _) =>
        {
            bool open = when.SelectedIndex == 1;
            host.Update(x => { foreach (var a in x.SleepApps.Where(a => a.Process == app.Process)) a.WhileOpen = open; });
            BuildKeysPage();
        };
        right.Children.Add(when);
        var remove = new Button { Content = "Remove", Style = LauncherUi.Style("Orbit.Button.Subtle"), Padding = new Thickness(14, 7, 14, 7) };
        System.Windows.Automation.AutomationProperties.SetName(remove, $"Remove {app.Name}");
        remove.Click += (_, _) =>
        {
            host.Update(x => x.SleepApps = x.SleepApps.Where(a => a.Process != app.Process).ToArray());
            BuildKeysPage();
        };
        right.Children.Add(remove);
        DockPanel.SetDock(right, Dock_Right);
        row.Children.Add(right);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        words.Children.Add(new TextBlock { Text = app.Name.Length > 0 ? app.Name : app.Process, Style = LauncherUi.Style("Orbit.Text.BodyStrong"), FontSize = 14.5, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock
        {
            Text = app.WhileOpen ? $"{app.Process}.exe · OrbitDrop sleeps as long as it's open" : $"{app.Process}.exe · OrbitDrop sleeps while it's the app in front",
            Style = LauncherUi.Style("Orbit.Text.Caption"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0),
        });
        row.Children.Add(words);

        var card = LauncherUi.Card(row, new Thickness(18, 12, 18, 12));
        card.Margin = new Thickness(0, 0, 0, 8);
        return card;
    }

    /// <summary>The apps open right now (not chosen yet), then "Browse for a program…".</summary>
    private void ShowSleepMenu(IKeysHost host, Button anchor)
    {
        var chosen = host.Settings.SleepApps.Select(a => a.Process).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        IReadOnlyList<(string Process, string Name, string Path)> open;
        try { open = AppSleep.OpenApps(); } catch (Exception) { open = []; }
        var fresh = open.Where(a => !chosen.Contains(a.Process) && a.Process != "orbitdrop").ToList();
        menu.Items.Add(new MenuItem { Header = fresh.Count > 0 ? "Open right now" : "No other apps are open right now", IsEnabled = false });
        foreach (var a in fresh)
        {
            var item = new MenuItem { Header = a.Name };
            if (AppCatalog.IconOf(a.Path) is { } image) item.Icon = new Image { Source = image, Width = 16, Height = 16 };
            item.Click += (_, _) => AddSleepApp(host, new SleepApp { Process = a.Process, Name = a.Name, Path = a.Path });
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var browse = new MenuItem { Header = "Browse for a program…" };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = "Which app should OrbitDrop sleep in?", Filter = "Programs (*.exe)|*.exe",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) };
            if (dialog.ShowDialog(this) != true) return;
            AddSleepApp(host, new SleepApp { Process = SleepApp.ProcessNameOf(dialog.FileName), Name = AppCatalog.NameOf(dialog.FileName), Path = dialog.FileName });
        };
        menu.Items.Add(browse);
        menu.IsOpen = true;
    }

    private void AddSleepApp(IKeysHost host, SleepApp app)
    {
        if (app.Process.Length == 0 || app.Process == "orbitdrop") return;
        host.Update(x => x.SleepApps = SleepApp.Clean([.. x.SleepApps, app]));
        BuildKeysPage();
    }
}

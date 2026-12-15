using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using OrbitDrop.Core;
using System.Windows.Media;
using Microsoft.Win32;

namespace OrbitDrop.UI.Settings;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public SettingsWindow(SettingsViewModel vm)
    {
        InitializeComponent();
        if (Festive.WindowSnow() is { } snow && Content is System.Windows.Controls.Grid grid) // 1.0.2: the Christmas look
        {
            int span = Math.Max(1, grid.ColumnDefinitions.Count), rows = Math.Max(1, grid.RowDefinitions.Count);
            if (Festive.Snowfall() is { } fall) // falling snow over the whole window, on top but never taking a click
            {
                System.Windows.Controls.Grid.SetColumnSpan(fall, span);
                System.Windows.Controls.Grid.SetRowSpan(fall, rows);
                System.Windows.Controls.Panel.SetZIndex(fall, 50);
                grid.Children.Add(fall);
            }
            System.Windows.Controls.Grid.SetColumnSpan(snow, span);
            grid.Children.Add(snow);
        }
        // One size for every page, smaller only when the screen is.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 40);
        _vm = vm;
        DataContext = vm;
        ShowPage("General");
        RefreshWheelShortcut();
        BuildSearch();
        CommunityCard.Visibility = _vm.HasCommunity ? Visibility.Visible : Visibility.Collapsed;
        SetUpNewDots();
        WatchLanguage();
        Loaded += (_, _) => BuildIndex();
        WindowGlass.Apply(this); // 1.0: Windows 11's frosted glass behind the whole window
        ThemeManager.Current.Changed += OnThemeChanged;
        Closed += (_, _) => ThemeManager.Current.Changed -= OnThemeChanged;
    }

    public static readonly string[] PageNames = ["General", "Appearance", "Shortcuts", "KeysPage", "Wheel", "Conversions", "Advanced", "About"];

    public void ShowPage(string name)
    {
        // By tag: the sidebar also holds headings, so positions don't match PageNames.
        if (Nav.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag as string == name) is { } item) Nav.SelectedItem = item;
    }

    /// <summary>The content root, for offscreen design-review renders.</summary>
    public FrameworkElement ContentRoot => (FrameworkElement)Content;

    private void OnThemeChanged() => _vm.Refresh();

    private void OnNavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: string page }) return;
        _pageBeforeSearch = null;
        if (_search is { Text.Length: > 0 }) _search.Text = "";
        if (page == "Wheel") BuildWheelPage(); // built on first visit: the catalog asks every provider
        if (page == "KeysPage") BuildKeysPage();
        UIElement? shown = null;
        foreach (UIElement child in Pages.Children)
        {
            bool on = child is FrameworkElement fe && fe.Name == page;
            child.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) shown = child;
        }
        PageScroller.ScrollToTop();
        SeenPage(page);
        // 1.0: the page comes in with a short fade and a small rise, its first cards a beat after each other.
        if (shown is not null && IsLoaded)
        {
            Motion.Enter(shown, 0, 0, 160);
            if (shown is Panel panel) Motion.Cascade(panel, step: 22, max: 6, dy: 8);
        }
    }

    // ------------------------------------------------------------------ "new" dots (1.0)

    /// <summary>Which release's "new" a page's dot is about: opening the page once clears it for good.</summary>
    private const string NewIn = "1.0";
    private readonly Dictionary<string, FrameworkElement> _newDots = [];

    /// <summary>
    /// The sidebar's "NEW" labels become a small accent dot that goes away once the page has been opened (they used to
    /// stay forever). Pages already opened since this release show none.
    /// </summary>
    private void SetUpNewDots()
    {
        foreach (var item in Nav.Items.OfType<ListBoxItem>())
        {
            if (item.Tag is not string page || item.Content is not StackPanel row) continue;
            if (row.Children.OfType<TextBlock>().FirstOrDefault(t => t.Text == "NEW") is not { } label) continue;
            int at = row.Children.IndexOf(label);
            row.Children.Remove(label);
            if (_vm.SeenNew($"{page}@{NewIn}")) continue;
            var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "New in 1.0" };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Orbit.Accent");
            row.Children.Insert(at, dot);
            _newDots[page] = dot;
        }
    }

    private void SeenPage(string page)
    {
        if (!_newDots.Remove(page, out var dot)) return;
        _vm.MarkSeen($"{page}@{NewIn}");
        if (!Motion.On) { ((Panel)dot.Parent).Children.Remove(dot); return; }
        var fade = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(400)) { BeginTime = TimeSpan.FromMilliseconds(500) };
        fade.Completed += (_, _) => (dot.Parent as Panel)?.Children.Remove(dot);
        dot.BeginAnimation(OpacityProperty, fade);
    }

    // ------------------------------------------------------------------ Wheel page

    private HashSet<string> _draft = [];
    private List<string> _draftOrder = [];
    private IReadOnlyList<WheelCategory> _catalog = [];
    private WheelCategory? _kind;
    private OperationMode _mode = OperationMode.Convert;

    /// <summary>Builds the pickers on first visit; edits go into a draft until Save.</summary>
    private void BuildWheelPage()
    {
        if (KindPicker.Children.Count > 0) return;
        _catalog = _vm.WheelCatalog;
        _draft = new HashSet<string>(_vm.HiddenOptions, StringComparer.Ordinal);
        _draftOrder = _vm.OptionOrder.ToList();
        foreach (var category in _catalog)
        {
            var kind = category;
            var button = new RadioButton { Style = (Style)FindResource("Orbit.Segment"), GroupName = "WheelKind", Content = kind.Title };
            button.Checked += (_, _) => { _kind = kind; BuildModePicker(); };
            KindPicker.Children.Add(button);
        }
        Editor.Reordered += keys =>
        {
            // This wheel's order first, then everything else as it was.
            _draftOrder = [.. keys, .. _draftOrder.Where(k => !keys.Contains(k))];
            ShowEditor();
        };
        Editor.Toggled += key =>
        {
            if (!_draft.Remove(key)) _draft.Add(key);
            ShowEditor();
        };
        if (KindPicker.Children.Count > 0) ((RadioButton)KindPicker.Children[0]).IsChecked = true;
    }

    /// <summary>Same rule as the real wheel: arranged slices first, in order; the rest keep their default order.</summary>
    private List<WheelEntry> Ordered(IEnumerable<WheelEntry> entries)
    {
        var rank = _draftOrder.Select((k, i) => (k, i)).GroupBy(x => x.k).ToDictionary(g => g.Key, g => g.First().i);
        return entries.Select((e, i) => (e, i)).OrderBy(x => rank.TryGetValue(x.e.Choice.Key, out int r) ? r : int.MaxValue).ThenBy(x => x.i).Select(x => x.e).ToList();
    }

    private void BuildModePicker()
    {
        ModePicker.Children.Clear();
        if (_kind is null) return;
        if (!_kind.Modes.Any(m => m.Mode == _mode)) _mode = _kind.Modes[0].Mode;
        foreach (var section in _kind.Modes)
        {
            var mode = section.Mode;
            var button = new RadioButton { Style = (Style)FindResource("Orbit.Segment"), GroupName = "WheelMode", Content = mode.ToString(), IsChecked = mode == _mode };
            button.Checked += (_, _) => { _mode = mode; ShowEditor(); };
            ModePicker.Children.Add(button);
        }
        ShowEditor();
    }

    private void ShowEditor()
    {
        var entries = Ordered(_kind?.Modes.FirstOrDefault(m => m.Mode == _mode)?.Entries ?? []);
        Editor.Show(entries, _draft);
        bool changed = !_draft.SetEquals(_vm.HiddenOptions) || !_draftOrder.SequenceEqual(_vm.OptionOrder);
        UnsavedText.Visibility = changed ? Visibility.Visible : Visibility.Collapsed;
        SaveWheelButton.IsEnabled = UndoWheelButton.IsEnabled = changed;
    }

    private void OnSaveWheel(object sender, RoutedEventArgs e)
    {
        _vm.SetWheel(_draft, _draftOrder);
        ShowEditor();
    }

    private void OnUndoWheel(object sender, RoutedEventArgs e)
    {
        _draft = new HashSet<string>(_vm.HiddenOptions, StringComparer.Ordinal);
        _draftOrder = _vm.OptionOrder.ToList();
        ShowEditor();
    }

    private void OnShowAll(object sender, RoutedEventArgs e)
    {
        _draft.Clear();
        _draftOrder.Clear(); // back to the default wheel: everything shown, default order
        ShowEditor();
    }

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose where OrbitDrop saves new files" };
        if (dialog.ShowDialog(this) == true) _vm.ChooseOutputFolder(dialog.FolderName);
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this, "Restore all OrbitDrop settings to their defaults?", "Reset settings",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (answer == MessageBoxResult.OK) _vm.ResetCommand.Execute(null);
    }
}

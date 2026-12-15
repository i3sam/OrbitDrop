using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OrbitDrop.UI.Settings;

/// <summary>
/// Search every setting (Ctrl+F), and a ? on each setting with ideas for using it. The index is read from the pages
/// themselves (each card's title and description), plus <see cref="SettingsHelp"/> for tips and search words.
/// </summary>
public partial class SettingsWindow
{
    private sealed record Entry(string Page, string Title, string Hint, SettingHelp? Help, FrameworkElement? Card);

    private static readonly Dictionary<string, string> PageTitles = new()
    {
        ["KeysPage"] = "Keys",
    };
    private static string PageTitle(string page) => PageTitles.TryGetValue(page, out var t) ? t : page;

    private readonly List<Entry> _index = [];
    private TextBox _search = null!;
    private TextBlock _searchHint = null!;
    private string? _pageBeforeSearch;
    private int _selected = -1;
    private readonly List<Border> _resultRows = [];
    private List<Entry> _results = [];

    private bool Calm => ThemeManager.Current.ReduceMotion;
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

    // ------------------------------------------------------------------ build

    private void BuildSearch()
    {
        _search = new TextBox
        {
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 13.5, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0, 7, 0, 7), CaretBrush = (Brush)FindResource("Orbit.TextPrimary"),
        };
        _search.SetResourceReference(ForegroundProperty, "Orbit.TextPrimary");
        var bare = new ControlTemplate(typeof(TextBox));
        var content = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        content.SetValue(FocusableProperty, false);
        content.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        content.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        bare.VisualTree = content;
        _search.Template = bare;
        _search.FocusVisualStyle = null;
        AutomationPropertiesName(_search, "Search settings");
        _searchHint = new TextBlock { Text = "Search settings", IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5, Margin = new Thickness(2, 0, 0, 0) }; // where the typed text starts
        _searchHint.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var keyChip = new Border
        {
            CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            BorderThickness = new Thickness(1), Child = new TextBlock { Text = "Ctrl F", FontSize = 10.5 },
        };
        keyChip.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        ((TextBlock)keyChip.Child).SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var clear = new Button { Content = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 10, Visibility = Visibility.Collapsed, Style = (Style)FindResource("Orbit.Button.Subtle"), Padding = new Thickness(6), ToolTip = "Clear" };
        clear.Click += (_, _) => { _search.Clear(); _search.Focus(); };

        var glyph = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 14, Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        var field = new Grid();
        field.Children.Add(_searchHint);
        field.Children.Add(_search);
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(glyph, Dock.Left);
        DockPanel.SetDock(keyChip, Dock.Right);
        DockPanel.SetDock(clear, Dock.Right);
        row.Children.Add(glyph);
        row.Children.Add(keyChip);
        row.Children.Add(clear);
        row.Children.Add(field);
        keyChip.Margin = new Thickness(6, 0, 10, 0);

        var box = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = row, Height = 38, Cursor = Cursors.IBeam };
        box.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill");
        box.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        // While typing: a slightly stronger border and a faint halo outside it.
        var ring = new Border { CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3), Margin = new Thickness(-3), IsHitTestVisible = false, Opacity = 0 };
        ring.SetResourceReference(Border.BorderBrushProperty, "Orbit.SubtleFillPressed");
        var frame = new Grid();
        frame.Children.Add(ring);
        frame.Children.Add(box);
        SearchHost.Child = frame;

        _search.GotKeyboardFocus += (_, _) => { box.SetResourceReference(Border.BorderBrushProperty, "Orbit.StrokeStrong"); box.SetResourceReference(Border.BackgroundProperty, "Orbit.Surface"); Fade(ring, 1, 140); };
        _search.LostKeyboardFocus += (_, _) => { box.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke"); box.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill"); Fade(ring, 0, 200); };
        // Clicking anywhere on the box, or Ctrl+F, opens search with suggestions.
        box.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (!_search.IsKeyboardFocused) _search.Focus();
            if (_search.Text.Length == 0) Dispatcher.BeginInvoke(ShowHome, System.Windows.Threading.DispatcherPriority.Input);
        };
        _search.TextChanged += (_, _) =>
        {
            bool empty = _search.Text.Length == 0;
            _searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            keyChip.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            RunSearch(_search.Text);
        };
        _search.PreviewKeyDown += OnSearchKey;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { _search.Focus(); _search.SelectAll(); if (_search.Text.Length == 0) ShowHome(); e.Handled = true; }
        };
    }

    private void Fade(UIElement e, double to, int ms)
    {
        if (Calm) { e.BeginAnimation(OpacityProperty, null); e.Opacity = to; return; }
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Out });
    }

    private static void AutomationPropertiesName(DependencyObject o, string name) => System.Windows.Automation.AutomationProperties.SetName(o, name);

    /// <summary>Reads every card on the static pages, adds the ? tips, and the extra entries.</summary>
    private void BuildIndex()
    {
        if (_index.Count > 0) return;
        foreach (var page in Pages.Children.OfType<StackPanel>())
        {
            if (page.Name is "" or "SearchPage") continue;
            foreach (var card in Descendants(page).OfType<Border>().Where(b => b.Style == TryFindResource("Orbit.Card")))
            {
                var title = Descendants(card).OfType<TextBlock>().FirstOrDefault(t => t.Style == TryFindResource("RowTitle") && !string.IsNullOrWhiteSpace(t.Text));
                if (title is null) continue;
                var hint = Descendants(card).OfType<TextBlock>().FirstOrDefault(t => t.Style == TryFindResource("RowHint"));
                SettingsHelp.ByTitle.TryGetValue(title.Text, out var help);
                _index.Add(new Entry(page.Name, title.Text, hint?.Text ?? "", help, card));
                if (help is not null) AddHelpButton(title, title.Text, help);
            }
        }
        // Only pages this version has.
        var pages = Pages.Children.OfType<FrameworkElement>().Select(p => p.Name).ToHashSet();
        foreach (var (page, title, hint, help) in SettingsHelp.Extra)
            if (pages.Contains(page)) _index.Add(new Entry(page, title, hint, help, null));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    // ------------------------------------------------------------------ the ? button and its tips

    /// <summary>Puts a small ? after the title; clicking it opens the tips.</summary>
    private void AddHelpButton(TextBlock title, string name, SettingHelp help)
    {
        if (title.Parent is not Panel parent) return;
        int at = parent.Children.IndexOf(title);
        parent.Children.RemoveAt(at);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(title);
        var q = HelpDot(name, help);
        q.Margin = new Thickness(8, 1, 0, 0);
        line.Children.Add(q);
        parent.Children.Insert(at, line);
    }

    private Button HelpDot(string name, SettingHelp help)
    {
        var text = new TextBlock { Text = "?", FontSize = 10.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) };
        var dot = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), BorderThickness = new Thickness(1.2), Child = text, Background = Brushes.Transparent };
        var b = new Button { Content = dot, Cursor = Cursors.Hand, Focusable = true, ToolTip = "Tips and ideas", Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
        b.Template = BareTemplate();
        void Paint(bool hot)
        {
            dot.SetResourceReference(Border.BorderBrushProperty, hot ? "Orbit.Accent" : "Orbit.StrokeStrong");
            text.SetResourceReference(TextBlock.ForegroundProperty, hot ? "Orbit.Accent" : "Orbit.TextTertiary");
            dot.SetResourceReference(Border.BackgroundProperty, hot ? "Orbit.AccentSubtle" : "Orbit.CardFill");
        }
        Paint(false);
        b.MouseEnter += (_, _) => Paint(true);
        b.MouseLeave += (_, _) => Paint(false);
        b.Click += (_, _) => ShowTips(b, name, help);
        AutomationPropertiesName(b, $"Tips for {name}");
        return b;
    }

    private static ControlTemplate BareTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }

    private Popup? _tips;

    private Border TipsCard(string name, SettingHelp help)
    {
        var body = new StackPanel { Width = 330 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var bulb = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 15, Margin = new Thickness(0, 1, 10, 0) };
        bulb.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
        var headText = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 290 };
        headText.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        head.Children.Add(bulb);
        head.Children.Add(headText);
        body.Children.Add(head);
        foreach (var tip in help.Tips)
        {
            var dotRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var mark = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(2, 7, 11, 0), VerticalAlignment = VerticalAlignment.Top };
            mark.SetResourceReference(Border.BackgroundProperty, "Orbit.Accent");
            DockPanel.SetDock(mark, Dock.Left);
            var t = new TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 19 };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
            dotRow.Children.Add(mark);
            dotRow.Children.Add(t);
            body.Children.Add(dotRow);
        }
        if (help.Guide is { } slug)
        {
            var label = new TextBlock { Text = $"Read the guide: {help.GuideTitle ?? "on the website"} ↗", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 13 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.AccentText");
            var link = new Button { Style = (Style)FindResource("Orbit.Button.Link"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Cursor = Cursors.Hand, Content = label };
            link.Click += (_, _) => { OpenUrl(SettingsHelp.GuideUrl(slug)); if (_tips is not null) _tips.IsOpen = false; };
            body.Children.Add(link);
        }
        var card = new Border { Padding = new Thickness(18, 16, 18, 14), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = body, Margin = new Thickness(14),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.22, Direction = 270 } };
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        return card;
    }

    private void ShowTips(UIElement anchor, string name, SettingHelp help)
    {
        if (_tips is { IsOpen: true }) _tips.IsOpen = false;
        var card = TipsCard(name, help);
        var move = new TranslateTransform(0, Calm ? 0 : -6);
        card.RenderTransform = move;
        card.Opacity = Calm ? 1 : 0;
        _tips = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, HorizontalOffset = -24, VerticalOffset = -6, StaysOpen = false, AllowsTransparency = true, Child = card, PopupAnimation = PopupAnimation.None };
        _tips.IsOpen = true;
        if (!Calm)
        {
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(170)) { EasingFunction = Out });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = Out });
        }
    }

    // ------------------------------------------------------------------ design-review renders

    /// <summary>Renders: types a search, as if the person had.</summary>
    public void PreviewSearch(string query) { BuildIndex(); _search.Text = query; }

    /// <summary>Renders: builds the index (adding the ? buttons) without the window being shown.</summary>
    public void PreviewIndex() => BuildIndex();

    /// <summary>Renders: the tips card for a setting and where its ? sits in the window, to draw it on top.</summary>
    public (FrameworkElement Card, Point At)? PreviewTips(string title)
    {
        BuildIndex();
        var e = _index.FirstOrDefault(x => x.Title == title && x.Help is not null && x.Card is not null);
        if (e is null) return null;
        ShowPage(e.Page);
        ContentRoot.UpdateLayout();
        var q = Descendants(e.Card!).OfType<Button>().FirstOrDefault(b => b.ToolTip as string == "Tips and ideas");
        if (q is null) return null;
        var at = q.TransformToAncestor(ContentRoot).Transform(new Point(-24 - 14, q.ActualHeight - 6 - 14 + 2));
        return (TipsCard(e.Title, e.Help!), at);
    }

    /// <summary>Renders: scrolls the page so this setting is in view.</summary>
    public void PreviewScrollTo(string title)
    {
        var e = _index.FirstOrDefault(x => x.Title == title && x.Card is not null);
        if (e?.Card is null) return;
        ContentRoot.UpdateLayout();
        PageScroller.ScrollToVerticalOffset(Math.Max(0, e.Card.TransformToAncestor(Pages).Transform(new Point()).Y - 90));
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
    }

    // ------------------------------------------------------------------ searching

    private void RunSearch(string query)
    {
        query = query.Trim();
        if (query.Length == 0)
        {
            if (_search.IsKeyboardFocused && _pageBeforeSearch is not null) ShowHome();
            else LeaveSearch();
            return;
        }
        EnterSearch();
        _results = Rank(query);
        ShowResults(query);
    }

    private void EnterSearch()
    {
        BuildIndex();
        if (_pageBeforeSearch is not null) return;
        _pageBeforeSearch = Nav.SelectedItem is ListBoxItem { Tag: string p } ? p : "General";
        Nav.SelectedItem = null;
        foreach (UIElement child in Pages.Children) child.Visibility = child == SearchPage ? Visibility.Visible : Visibility.Collapsed;
        PageScroller.ScrollToTop();
    }

    private void LeaveSearch()
    {
        if (_pageBeforeSearch is not { } back) return;
        _pageBeforeSearch = null;
        ShowPage(back);
    }

    // ------------------------------------------------------------------ before typing: recent, suggested, a tip

    private static readonly string[] Suggested =
        ["Theme", "Keyboard shortcut", "JPG quality", "Sync with a folder", "Mouse side buttons", "Where new files are saved"];
    private static readonly string[] TrySearching = ["dark mode", "shortcut", "quality", "sync", "startup", "backup"];

    /// <summary>What search shows before anything is typed: settings opened lately, popular ones, and an idea.</summary>
    private void ShowHome()
    {
        if (_search.Text.Length > 0) return;
        EnterSearch();
        SearchPage.Children.Clear();
        _resultRows.Clear();
        _results = [];
        int n = 0;

        Entry? Find(string title) => _index.FirstOrDefault(x => string.Equals(x.Title, title, StringComparison.OrdinalIgnoreCase));
        var recent = _vm.RecentSettings.Select(Find).OfType<Entry>().Take(4).ToList();
        var suggested = Suggested.Select(Find).OfType<Entry>().Where(x => !recent.Contains(x)).Take(recent.Count > 0 ? 4 : 6).ToList();

        if (recent.Count > 0)
        {
            SearchPage.Children.Add(Section("Recent", "Clear", () => { _vm.ClearRecentSettings(); ShowHome(); }));
            foreach (var e in recent) SearchPage.Children.Add(HomeRow(e, "\uE81C", n++));
        }
        SearchPage.Children.Add(Section("Suggested", null, null));
        foreach (var e in suggested) SearchPage.Children.Add(HomeRow(e, "\uE734", n++));

        var withTips = _index.Where(x => x.Help is not null && !recent.Contains(x)).ToList();
        if (withTips.Count > 0)
        {
            var pick = withTips[Random.Shared.Next(withTips.Count)];
            SearchPage.Children.Add(Section("Did you know?", null, null));
            SearchPage.Children.Add(TipOfTheMoment(pick, n++));
        }

        SearchPage.Children.Add(Section("Try searching", null, null));
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var word in TrySearching)
        {
            var chip = new Button { Content = word, Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand };
            chip.Click += (_, _) => { _search.Text = word; _search.CaretIndex = word.Length; _search.Focus(); };
            chips.Children.Add(chip);
        }
        SearchPage.Children.Add(chips);
        SearchPage.Children.Add(new TextBlock { Style = (Style)FindResource("Orbit.Text.Caption"), Margin = new Thickness(2, 6, 0, 0), Text = "↑ ↓ to move · Enter to open · Esc to go back" });

        _selected = -1;
        PaintSelection();
    }

    private FrameworkElement Section(string label, string? action, Action? onAction)
    {
        var row = new DockPanel { Margin = new Thickness(2, SearchPage.Children.Count == 0 ? 0 : 16, 2, 8) };
        var text = new TextBlock { Text = label.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        if (action is not null && onAction is not null)
        {
            var b = new Button { Content = action, Style = (Style)FindResource("Orbit.Button.Link"), FontSize = 12, Cursor = Cursors.Hand };
            b.Click += (_, _) => onAction();
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        row.Children.Add(text);
        return row;
    }

    /// <summary>One line: an icon, the setting, its description and its page; opens it.</summary>
    private Border HomeRow(Entry e, string glyph, int i)
    {
        var icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 13, Width = 18, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        var title = new TextBlock { Text = e.Title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        var hint = new TextBlock { Text = e.Hint, FontSize = 12, Margin = new Thickness(12, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var page = new TextBlock { Text = PageTitle(e.Page), FontSize = 12, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        page.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var arrow = new TextBlock { Text = "\uE76C", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 11, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        arrow.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(arrow, Dock.Right);
        DockPanel.SetDock(page, Dock.Right);
        DockPanel.SetDock(title, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(arrow);
        row.Children.Add(page);
        row.Children.Add(title);
        row.Children.Add(hint);
        return Selectable(new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 0, 0, 6), Child = row, Cursor = Cursors.Hand }, e, i);
    }

    /// <summary>A tip from any setting, with a button that takes you there.</summary>
    private Border TipOfTheMoment(Entry e, int i)
    {
        var bulb = new TextBlock { Text = "\uEA80", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 16, Margin = new Thickness(0, 1, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        bulb.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        var head = new TextBlock { Text = e.Title, FontSize = 14, FontWeight = FontWeights.SemiBold };
        head.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        var tip = new TextBlock { Text = e.Help!.Tips[Random.Shared.Next(e.Help.Tips.Length)], FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        tip.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
        var go = new Button { Content = "Show me", Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        go.Click += (_, ev) => { ev.Handled = true; Open(e); };
        var text = new StackPanel();
        text.Children.Add(head);
        text.Children.Add(tip);
        var row = new DockPanel();
        DockPanel.SetDock(bulb, Dock.Left);
        DockPanel.SetDock(go, Dock.Right);
        row.Children.Add(bulb);
        row.Children.Add(go);
        row.Children.Add(text);
        return Selectable(new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 14, 14), Margin = new Thickness(0, 0, 0, 6), Child = row, Cursor = Cursors.Hand }, e, i);
    }

    /// <summary>Hover, click, arrow keys and the entrance animation for a row on the search start page.</summary>
    private Border Selectable(Border card, Entry e, int i)
    {
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        _results.Add(e);
        _resultRows.Add(card);
        int index = i;
        card.MouseEnter += (_, _) => { _selected = index; PaintSelection(); };
        card.MouseLeave += (_, _) => { if (_selected == index) { _selected = -1; PaintSelection(); } };
        card.MouseLeftButtonUp += (_, _) => Open(e);
        if (!Calm)
        {
            var move = new TranslateTransform(0, 8);
            card.RenderTransform = move;
            card.Opacity = 0;
            var delay = TimeSpan.FromMilliseconds(Math.Min(i, 10) * 18);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)) { BeginTime = delay, EasingFunction = Out });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(240)) { BeginTime = delay, EasingFunction = Out });
        }
        return card;
    }

    /// <summary>Renders: the search page before anything is typed.</summary>
    public void PreviewHome() { BuildIndex(); _search.Text = ""; ShowHome(); }

    private List<Entry> Rank(string query)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _index
            .Select(e => (e, score: Score(e, words)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score).ThenBy(x => x.e.Title.Length)
            .Take(14).Select(x => x.e).ToList();
    }

    /// <summary>Every word must match somewhere; title matches count most. One typo is forgiven in longer words.</summary>
    private static int Score(Entry e, string[] words)
    {
        string title = e.Title.ToLowerInvariant(), hint = e.Hint.ToLowerInvariant(), keys = (e.Help?.Keywords ?? "").ToLowerInvariant(), page = PageTitle(e.Page).ToLowerInvariant();
        var titleWords = title.Split([' ', '-', '·', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        var keyWords = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int total = 0;
        foreach (var w in words)
        {
            int s = 0;
            if (titleWords.Any(t => t.StartsWith(w, StringComparison.Ordinal))) s = 12;
            else if (title.Contains(w, StringComparison.Ordinal)) s = 8;
            else if (keyWords.Any(k => k.StartsWith(w, StringComparison.Ordinal))) s = 7;
            else if (hint.Contains(w, StringComparison.Ordinal)) s = 3;
            else if (page.StartsWith(w, StringComparison.Ordinal)) s = 2;
            else if (w.Length >= 4 && titleWords.Concat(keyWords).Any(t => Near(t, w))) s = 4;
            if (s == 0) return 0;
            total += s;
        }
        return total;
    }

    /// <summary>Within one edit of the start of a word ("shorcut" ≈ "shortcut").</summary>
    private static bool Near(string word, string typed)
    {
        string a = word.Length > typed.Length + 1 ? word[..(typed.Length + 1)] : word;
        if (Math.Abs(a.Length - typed.Length) > 1) return false;
        int[] prev = Enumerable.Range(0, typed.Length + 1).ToArray(), cur = new int[typed.Length + 1];
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= typed.Length; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == typed[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[typed.Length] <= 1 || (a.Length > typed.Length && prev[typed.Length] - 1 <= 1 && a.StartsWith(typed[..^1], StringComparison.Ordinal));
    }

    private void ShowResults(string query)
    {
        SearchPage.Children.Clear();
        _resultRows.Clear();
        if (_results.Count == 0)
        {
            // 1.0: a friendly empty page, with ideas to try one click away.
            var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var s in new[] { "Dark mode", "Shortcut", "Sync", "JPG quality", "Remove location", "Mouse buttons", "Backups" })
            {
                var chip = new Button { Content = s, Style = (Style)FindResource("Orbit.Button.Standard"), Margin = new Thickness(4, 0, 4, 8) };
                chip.Click += (_, _) => { _search.Text = s; _search.CaretIndex = s.Length; _search.Focus(); };
                chips.Children.Add(chip);
            }
            SearchPage.Children.Add(EmptyState.Make("", $"Nothing matches “{query}”", "Try a simpler word, or one of these:", extra: chips));
        }
        else
        {
            SearchPage.Children.Add(new TextBlock { Style = (Style)FindResource("Orbit.Text.Subtitle"), Margin = new Thickness(2, 0, 0, 4), Text = "Settings" });
            SearchPage.Children.Add(new TextBlock { Style = (Style)FindResource("Orbit.Text.Caption"), Margin = new Thickness(2, 0, 0, 16),
                Text = $"{_results.Count} {(_results.Count == 1 ? "match" : "matches")} · ↑ ↓ to move, Enter to open, Esc to clear" });
        }
        for (int i = 0; i < _results.Count; i++) SearchPage.Children.Add(ResultRow(_results[i], query, i));
        _selected = _results.Count > 0 ? 0 : -1;
        PaintSelection();
    }

    private Border ResultRow(Entry e, string query, int i)
    {
        var title = new TextBlock { FontSize = 14.5, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        Highlight(title, e.Title, query);
        var crumb = new TextBlock { Text = PageTitle(e.Page).ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) };
        crumb.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
        var hint = new TextBlock { Text = e.Hint, Style = (Style)FindResource("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0), MaxHeight = 38, TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new StackPanel();
        text.Children.Add(crumb);
        text.Children.Add(title);
        if (e.Hint.Length > 0) text.Children.Add(hint);
        if (e.Help is { } help)
        {
            var tip = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var bulb = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 12, Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            bulb.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
            DockPanel.SetDock(bulb, Dock.Left);
            var tt = new TextBlock { Text = help.Tips[0], FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
            tt.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
            tip.Children.Add(bulb);
            tip.Children.Add(tt);
            text.Children.Add(tip);
        }
        var arrow = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Orbit.Font.Icons"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        arrow.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextTertiary");
        var row = new DockPanel();
        DockPanel.SetDock(arrow, Dock.Right);
        row.Children.Add(arrow);
        if (e.Help?.Guide is not null)
        {
            var guide = new Button { Content = "Guide ↗", Style = (Style)FindResource("Orbit.Button.Link"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), ToolTip = e.Help.GuideTitle };
            guide.Click += (_, ev) => { ev.Handled = true; OpenUrl(SettingsHelp.GuideUrl(e.Help.Guide!)); };
            DockPanel.SetDock(guide, Dock.Right);
            row.Children.Add(guide);
        }
        row.Children.Add(text);
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(18, 14, 16, 14), Margin = new Thickness(0, 0, 0, 8), Child = row, Cursor = Cursors.Hand };
        card.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill");
        card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        int index = i;
        card.MouseEnter += (_, _) => { _selected = index; PaintSelection(); };
        card.MouseLeftButtonUp += (_, _) => Open(e);
        _resultRows.Add(card);
        if (!Calm)
        {
            var move = new TranslateTransform(0, 10);
            card.RenderTransform = move;
            card.Opacity = 0;
            var delay = TimeSpan.FromMilliseconds(Math.Min(i, 8) * 22);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { BeginTime = delay, EasingFunction = Out });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { BeginTime = delay, EasingFunction = Out });
        }
        return card;
    }

    /// <summary>The matching part of the title in the accent colour.</summary>
    private void Highlight(TextBlock block, string text, string query)
    {
        block.Inlines.Clear();
        var words = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var marks = new bool[text.Length];
        foreach (var w in words)
            for (int at = text.IndexOf(w, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(w, at + w.Length, StringComparison.OrdinalIgnoreCase))
                for (int k = at; k < at + w.Length; k++) marks[k] = true;
        int i = 0;
        while (i < text.Length)
        {
            int j = i;
            while (j < text.Length && marks[j] == marks[i]) j++;
            var run = new Run(text[i..j]);
            if (marks[i]) { run.FontWeight = FontWeights.SemiBold; run.SetResourceReference(TextElement.ForegroundProperty, "Orbit.Accent"); }
            block.Inlines.Add(run);
            i = j;
        }
    }

    private void PaintSelection()
    {
        for (int i = 0; i < _resultRows.Count; i++)
        {
            _resultRows[i].SetResourceReference(Border.BorderBrushProperty, i == _selected ? "Orbit.StrokeStrong" : "Orbit.Stroke");
            _resultRows[i].SetResourceReference(Border.BackgroundProperty, i == _selected ? "Orbit.CardFillHover" : "Orbit.CardFill");
        }
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when _search.Text.Length > 0: _search.Clear(); e.Handled = true; break;
            case Key.Escape when _pageBeforeSearch is not null: LeaveSearch(); Keyboard.ClearFocus(); e.Handled = true; break;
            case Key.Down when _results.Count > 0: _selected = (_selected + 1) % _results.Count; PaintSelection(); _resultRows[_selected].BringIntoView(); e.Handled = true; break;
            case Key.Up when _results.Count > 0: _selected = _selected <= 0 ? _results.Count - 1 : _selected - 1; PaintSelection(); _resultRows[_selected].BringIntoView(); e.Handled = true; break;
            case Key.Enter when _selected >= 0 && _selected < _results.Count: Open(_results[_selected]); e.Handled = true; break;
        }
    }

    /// <summary>Goes to the setting: its page, scrolled to it, with the card glowing for a moment.</summary>
    private void Open(Entry e)
    {
        _vm.RememberSetting(e.Title);
        _pageBeforeSearch = null;
        _search.Text = "";
        ShowPage(e.Page);
        if (e.Card is not { } card) { if (e.Help is { } h) Dispatcher.BeginInvoke(() => ShowTips(SearchHost, e.Title, h), System.Windows.Threading.DispatcherPriority.Loaded); return; }
        Dispatcher.BeginInvoke(() =>
        {
            var top = card.TransformToAncestor(Pages).Transform(new Point(0, 0)).Y;
            ScrollSmoothly(Math.Max(0, top - 90));
            Glow(card);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ScrollSmoothly(double to)
    {
        double from = PageScroller.VerticalOffset;
        if (Calm || Math.Abs(to - from) < 2) { PageScroller.ScrollToVerticalOffset(to); return; }
        var clock = Stopwatch.StartNew();
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            double p = Math.Min(1, clock.Elapsed.TotalMilliseconds / 420), k = 1 - Math.Pow(1 - p, 3);
            PageScroller.ScrollToVerticalOffset(from + (to - from) * k);
            if (p >= 1) CompositionTarget.Rendering -= tick;
        };
        CompositionTarget.Rendering += tick;
    }

    /// <summary>An accent ring around the card that fades out, so the eye lands on it.</summary>
    private void Glow(FrameworkElement element)
    {
        var accent = (Color)FindResource("Orbit.C.Accent");
        if (element is not Border card) return;
        var brush = new SolidColorBrush(accent);
        card.BorderBrush = brush;
        var fade = new ColorAnimation(Color.FromArgb(0, accent.R, accent.G, accent.B), TimeSpan.FromMilliseconds(Calm ? 900 : 1800)) { BeginTime = TimeSpan.FromMilliseconds(500), EasingFunction = new QuadraticEase() };
        fade.Completed += (_, _) => card.ClearValue(Border.BorderBrushProperty);
        brush.BeginAnimation(SolidColorBrush.ColorProperty, fade);
    }
}

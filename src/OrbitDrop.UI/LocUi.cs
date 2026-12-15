using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using OrbitDrop.Core;

namespace OrbitDrop.UI;

/// <summary>
/// Puts the app in its language (<see cref="Loc"/>). Arabic: every window reads right to left, uses IBM Plex Sans Arabic
/// (bundled, OFL), and every piece of text is looked up as it appears: TextBlocks, Runs, window titles and tooltips, also
/// when they change later (a toast's progress). The code keeps its English strings; nothing has to be wrapped by hand.
/// Text that must stay as it is (file names, what the person typed) sits under <see cref="KeepProperty"/>.
/// Drawn surfaces (the wheel, the photo editor's canvas, films of the desktop) stay left to right: they're pictures.
/// </summary>
public static class LocUi
{
    private static readonly Uri FontFolder = new("pack://application:,,,/OrbitDrop.UI;component/Assets/Fonts/");

    /// <summary>IBM Plex Sans Arabic (Latin letters included), then Segoe UI for anything it lacks (✓, →).</summary>
    /// <summary>
    /// The Arabic text font. Windows' own Segoe UI has Arabic letters drawn to match Segoe, so Arabic sits next to the
    /// English (Segoe UI Variable) exactly as it does in Windows itself (owner, 2026-11-23: "match our English font").
    /// ORBITDROP_AR_FONT=plex switches to the bundled IBM Plex Sans Arabic, to compare.
    /// </summary>
    public static FontFamily ArabicFont { get; } = Environment.GetEnvironmentVariable("ORBITDROP_AR_FONT") == "plex"
        ? new(FontFolder, "./#IBM Plex Sans Arabic, Segoe UI Variable Text, Segoe UI")
        : new("Segoe UI Variable Text, Segoe UI");

    /// <summary>The text font in the app's language.</summary>
    public static FontFamily Text => Loc.Arabic ? ArabicFont : new FontFamily("Segoe UI Variable Text, Segoe UI");
    /// <summary>The display (headline) font in the app's language.</summary>
    public static FontFamily Display => Loc.Arabic ? ArabicFont : new FontFamily("Segoe UI Variable Display, Segoe UI");
    /// <summary>"Segoe UI" in English, the Arabic font in Arabic.</summary>
    public static FontFamily Plain => Loc.Arabic ? ArabicFont : new FontFamily("Segoe UI");

    public static FlowDirection Flow => Loc.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>Text under an element with Keep = true is never translated (file names, the person's own words).</summary>
    public static readonly DependencyProperty KeepProperty = DependencyProperty.RegisterAttached("Keep", typeof(bool), typeof(LocUi),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static void SetKeep(DependencyObject d, bool value) => d.SetValue(KeepProperty, value);
    public static bool GetKeep(DependencyObject d) => (bool)d.GetValue(KeepProperty);

    /// <summary>Marks <paramref name="e"/>'s text as never translated, and returns it.</summary>
    public static T Keep<T>(T e) where T : DependencyObject { e.SetValue(KeepProperty, true); return e; }

    /// <summary>Lays <paramref name="e"/> out left to right even in an Arabic window (a drawing, a picture of the desktop).</summary>
    public static T Ltr<T>(T e) where T : FrameworkElement { e.FlowDirection = FlowDirection.LeftToRight; return e; }

    private static bool _installed;
    public static bool Installed => _installed;
    /// <summary>Overrides WPF refused (a type that sets its own default), for the log.</summary>
    public static List<string> Failures { get; } = [];

    /// <summary>
    /// Call once at startup, after the language is chosen and before the first window is made. English: nothing to do.
    /// </summary>
    public static void Install(Application app)
    {
        if (_installed || !Loc.Translated) return;
        _installed = true;
        var lang = XmlLanguage.GetLanguage(Loc.Culture.IetfLanguageTag);
        if (Loc.Rtl) InstallRtl(app, lang);
        // Every language but English: each piece of text is looked up as it appears.
        EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnTextLoaded));
        // Text that appears later (a page opened, a card shown, a list filled) is a new TextBlock. WPF only raises Loaded
        // on elements something listens to, but every new TextBlock gets its first size in the layout pass before it is
        // drawn: translating it then means it never shows in English, and nothing runs while the screen is idle.
        EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) => { if (s is TextBlock tb) Watch(tb); }));
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnPopupLoaded));
        EventManager.RegisterClassHandler(typeof(ToolTip), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnPopupLoaded));
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ToolTipOpeningEvent, new ToolTipEventHandler(OnToolTip));
    }

    /// <summary>Arabic: right to left, the Arabic font and language on every OrbitDrop window, menus and tooltips.</summary>
    private static void InstallRtl(Application app, XmlLanguage lang)
    {
        // WPF's own Window already overrides FlowDirection, so the defaults are changed on each of OrbitDrop's window
        // classes (all made from code), plus menus and tooltips, which open in their own popups.
        var types = new[] { typeof(LocUi).Assembly, System.Reflection.Assembly.GetEntryAssembly() }
            .Where(a => a is not null).SelectMany(a => { try { return a!.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException ex) { return ex.Types.OfType<Type>().ToArray(); } })
            .Where(t => t.IsSubclassOf(typeof(Window)) && !t.IsAbstract && !t.ContainsGenericParameters)
            .Concat([typeof(System.Windows.Controls.ContextMenu), typeof(ToolTip)]).Distinct();
        const FrameworkPropertyMetadataOptions Inherit = FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure;
        foreach (var type in types)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            Try(() => FrameworkElement.FlowDirectionProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(FlowDirection.RightToLeft, Inherit)));
            Try(() => TextElement.FontFamilyProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(ArabicFont, Inherit)));
            Try(() => FrameworkElement.LanguageProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(lang, Inherit)));
        }
        void Try(Action a) { try { a(); } catch (ArgumentException ex) { Failures.Add(ex.Message); } }
        // The app's own font keys (Styles.xaml uses them as DynamicResource) and the Fluent theme's.
        app.Resources["Orbit.Font.Text"] = ArabicFont;
        app.Resources["Orbit.Font.Display"] = ArabicFont;
        app.Resources["ContentControlThemeFontFamily"] = ArabicFont;
        // Pictures are never mirrored (WPF flips an Image in a right-to-left window).
        var image = new Style(typeof(System.Windows.Controls.Image));
        image.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
        app.Resources[typeof(System.Windows.Controls.Image)] = image;
        // Surfaces that draw their own text and shapes (the wheel editor, the photo editor's canvas,
        // the trim bar) would be drawn mirrored, letters and all: they stay left to right.
        foreach (var drawn in new[] { typeof(Settings.WheelEditor), typeof(Editor.EditorLayer), typeof(Trim.TrimBar) })
        {
            var ltr = new Style(drawn);
            ltr.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
            app.Resources[drawn] = ltr;
        }
    }

    private static void OnTextLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBlock tb) Watch(tb);
    }

    /// <summary>
    /// Translates a TextBlock when it first gets its size and whenever its text changes it (a toast's progress, a page
    /// switch). The last text it showed is kept on it, so a TextBlock that hasn't changed costs one string comparison.
    /// (No change listeners: they would keep short-lived TextBlocks alive, like the ones a film makes every frame.)
    /// </summary>
    private static void Watch(TextBlock tb)
    {
        // A text that changes without changing the TextBlock's size (a caption that swaps in place) is caught by a
        // binding of the TextBlock's own Text: it lives on the element, so it never keeps a TextBlock alive.
        if (tb.ReadLocalValue(MirrorProperty) == DependencyProperty.UnsetValue)
            System.Windows.Data.BindingOperations.SetBinding(tb, MirrorProperty,
                new System.Windows.Data.Binding(nameof(TextBlock.Text)) { RelativeSource = System.Windows.Data.RelativeSource.Self, Mode = System.Windows.Data.BindingMode.OneWay });
        string now = tb.Text;
        if (string.Equals(now, tb.GetValue(ShownProperty) as string, StringComparison.Ordinal)) return;
        Translate(tb);
        tb.SetValue(ShownProperty, tb.Text);
    }

    private static readonly DependencyProperty MirrorProperty = DependencyProperty.RegisterAttached("Mirror", typeof(string), typeof(LocUi),
        new PropertyMetadata(null, (d, _) => { if (d is TextBlock tb && tb.GetValue(ShownProperty) is not null) Watch(tb); }));

    private static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached("Shown", typeof(string), typeof(LocUi), new PropertyMetadata(null));

    /// <summary>
    /// Every window, as it opens: right to left (unless it set its own direction: the wheel, the corners), the Arabic font
    /// and language, then every piece of text in it translated and watched. A default from type metadata isn't inherited by
    /// a window's content in WPF, so these are set on the window itself.
    /// </summary>
    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window w) return;
        Prepare(w);
        if (!GetKeep(w) && !string.IsNullOrEmpty(w.Title)) w.Title = Loc.T(w.Title);
        WalkWatch(w);
    }

    /// <summary>Sets a window's direction, font and language (only what it didn't set itself).</summary>
    public static void Prepare(FrameworkElement w)
    {
        if (!Loc.Translated) return;
        if (!Loc.Rtl)
        {
            if (w.ReadLocalValue(FrameworkElement.LanguageProperty) == DependencyProperty.UnsetValue) w.Language = XmlLanguage.GetLanguage(Loc.Culture.IetfLanguageTag);
            return;
        }
        if (w.ReadLocalValue(FrameworkElement.FlowDirectionProperty) == DependencyProperty.UnsetValue) w.FlowDirection = FlowDirection.RightToLeft;
        if (w.ReadLocalValue(FrameworkElement.LanguageProperty) == DependencyProperty.UnsetValue) w.Language = XmlLanguage.GetLanguage(Loc.Culture.IetfLanguageTag);
        if (w is Control c && c.ReadLocalValue(Control.FontFamilyProperty) == DependencyProperty.UnsetValue) c.FontFamily = ArabicFont;
        // Numbers stay 0–9 (prices, sizes, the countdown): an Arabic window would otherwise draw ٤٫٩٩, and some display
        // fonts have no Arabic decimal sign (it showed as a box).
        NumberSubstitution.SetCultureSource(w, NumberCultureSource.Override);
        NumberSubstitution.SetSubstitution(w, NumberSubstitutionMethod.European);
    }

    private static void WalkWatch(DependencyObject d)
    {
        if (d is TextBlock tb) Watch(tb);
        if (d is FrameworkElement { ToolTip: string tip } fe && !GetKeep(fe)) fe.ToolTip = Loc.T(tip);
        int n = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
        for (int i = 0; i < n; i++) WalkWatch(VisualTreeHelper.GetChild(d, i));
    }

    private static void OnPopupLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe) { Prepare(fe); WalkWatch(fe); }
    }

    private static void OnToolTip(object sender, ToolTipEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.ToolTip is string s && !GetKeep(fe))
        {
            string t = Loc.T(s);
            if (!ReferenceEquals(t, s) && t != s) fe.ToolTip = t;
        }
    }

    /// <summary>
    /// Arabic: text with no Arabic in it ("2.4 MB", "50%", "70 × 50 px", a file name) keeps its own left-to-right order
    /// inside a right-to-left line: a left-to-right mark (U+200E) on each side makes it one block, so it reads as in
    /// English. Anything else is returned as it is.
    /// </summary>
    public static string Bidi(string s)
    {
        if (!Loc.Rtl || s.Length == 0 || s[0] == '‎') return s;
        bool arabic = false, latinOrDigit = false;
        foreach (char c in s)
        {
            if (c is >= '؀' and <= 'ۿ' or >= 'ݐ' and <= 'ݿ' or >= 'ﭐ' and <= '﻿') { arabic = true; break; }
            if (char.IsAsciiLetterOrDigit(c)) latinOrDigit = true;
        }
        if (!arabic) return latinOrDigit ? "‎" + s + "‎" : s;
        // "JPG · 30.3 KB · اليوم 09:34": each piece keeps its place, read from the right (a right-to-left mark on each
        // side of the dot stops the English pieces from running together into one left-to-right block).
        return s.Contains(" · ", StringComparison.Ordinal) && !s.Contains('‏') ? s.Replace(" · ", "‏ · ‏") : s;
    }

    /// <summary>Translates one TextBlock in place (its runs one by one when it has several).</summary>
    public static void Translate(TextBlock tb)
    {
        if (!Loc.Translated || GetKeep(tb) || IsInsideTextInput(tb)) return;
        if (tb.Inlines.Count > 1 || tb.Inlines.FirstInline is not Run and not null)
        {
            // Whole sentence first ("Drop on <b>Convert</b>"), else run by run.
            foreach (var run in Runs(tb.Inlines).ToList())
            {
                if (GetKeep(run) || string.IsNullOrWhiteSpace(run.Text)) continue;
                string t = Loc.T(run.Text);
                if (t != run.Text) run.Text = t;
            }
            return;
        }
        string text = tb.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        string ar = Bidi(Loc.T(text));
        if (ar != text) tb.SetCurrentValue(TextBlock.TextProperty, ar);
    }

    private static IEnumerable<Run> Runs(InlineCollection inlines)
    {
        foreach (var inline in inlines)
            switch (inline)
            {
                case Run r: yield return r; break;
                case Span s: foreach (var r in Runs(s.Inlines)) yield return r; break;
            }
    }

    private static bool IsInsideTextInput(DependencyObject d)
    {
        for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p))
            if (p is TextBoxBase or PasswordBox) return true;
            else if (p is Window) return false;
        return false;
    }

    /// <summary>
    /// Translates everything already in <paramref name="root"/>'s tree (for off-screen renders, where nothing is ever
    /// "loaded"). Lays it out first so templates exist, and again afterwards for the new text.
    /// </summary>
    public static void TranslateTree(FrameworkElement root, Size? size = null)
    {
        if (!Loc.Translated) return;
        // A window that was never shown has no visual tree, so its content doesn't inherit the direction: give it the window's.
        if (Loc.Rtl && root.ReadLocalValue(FrameworkElement.FlowDirectionProperty) == DependencyProperty.UnsetValue)
        {
            DependencyObject? up = root;
            while (up is not null and not Window) up = LogicalTreeHelper.GetParent(up) ?? VisualTreeHelper.GetParent(up);
            if (up is Window owner) root.FlowDirection = owner.FlowDirection;
        }
        {
            NumberSubstitution.SetCultureSource(root, NumberCultureSource.Override);
            NumberSubstitution.SetSubstitution(root, NumberSubstitutionMethod.European);
        }
        root.Measure(size ?? new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        Walk(root);
        if (root is Window w && !string.IsNullOrEmpty(w.Title)) w.Title = Loc.T(w.Title);
    }

    private static void Walk(DependencyObject d)
    {
        if (d is TextBlock tb) Translate(tb);
        if (d is FrameworkElement { ToolTip: string tip } fe && !GetKeep(fe)) fe.ToolTip = Loc.T(tip);
        int n = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
        for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
        // Logical children that aren't in the visual tree yet (a collapsed panel).
        foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())
            if (child is FrameworkElement { IsVisible: false } or TextBlock) Walk(child);
    }
}

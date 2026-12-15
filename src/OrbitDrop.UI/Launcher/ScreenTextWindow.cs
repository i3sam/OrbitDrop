using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI.Launcher;

/// <summary>
/// 1.0 · Text from the screen: the snip on top, the words found in it below (they can be edited or partly selected),
/// then Copy and Translate. Translate opens Bing Translator in the browser, into the language Windows is in; that's the
/// only time the words leave the PC, and the window says so.
/// </summary>
public sealed class ScreenTextWindow : Window
{
    private readonly TextBox _text;
    private readonly Button _copy;

    /// <param name="canRead">Windows has a text-recognition language installed.</param>
    public ScreenTextWindow(BitmapSource shot, string text, bool canRead)
    {
        WindowFamily.Dress(this, "Text from the screen", 560);
        Topmost = true;
        var body = WindowFamily.Body();
        body.Children.Add(WindowFamily.Heading(this, "Text from the screen"));

        double k = Math.Min(1, Math.Min(504.0 / Math.Max(1, shot.PixelWidth), 150.0 / Math.Max(1, shot.PixelHeight)));
        var picture = new Border
        {
            CornerRadius = new CornerRadius(8), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 12),
            Child = new Image { Source = shot, Width = shot.PixelWidth * k, Height = shot.PixelHeight * k, Stretch = Stretch.Uniform },
        };
        picture.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        picture.BorderThickness = new Thickness(1);
        body.Children.Add(picture);

        bool found = text.Length > 0;
        _text = new TextBox
        {
            Text = found ? text : "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14, Padding = new Thickness(8, 6, 8, 6),
            MinHeight = 90, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        body.Children.Add(_text);
        if (!found)
            body.Children.Add(new TextBlock
            {
                Text = canRead
                    ? "No words were found in this part of the screen. Try a bigger box, or zoom in first."
                    : "Windows can't read text yet: add a language in Settings › Time & language › Language & region (its \"Optical character recognition\" part).",
                Style = (Style)FindResource("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
            });
        body.Children.Add(new TextBlock
        {
            Text = "Read on this PC by Windows. Translate opens Bing Translator in your browser with these words.",
            Style = (Style)FindResource("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
        });

        _copy = new Button { Content = "Copy", Style = (Style)FindResource("Orbit.Button.Accent"), MinWidth = 100, IsDefault = true, IsEnabled = found };
        var translate = new Button { Content = "Translate", Style = (Style)FindResource("Orbit.Button.Standard"), MinWidth = 100, Margin = new Thickness(0, 0, 8, 0), IsEnabled = found };
        var close = new Button { Content = "Close", Style = (Style)FindResource("Orbit.Button.Standard"), MinWidth = 90, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        _copy.Click += (_, _) => Copy();
        translate.Click += (_, _) => Translate();
        close.Click += (_, _) => Close();
        _text.TextChanged += (_, _) => { _copy.IsEnabled = translate.IsEnabled = _text.Text.Trim().Length > 0; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(close);
        buttons.Children.Add(translate);
        buttons.Children.Add(_copy);
        body.Children.Add(buttons);
        Content = body;
        Loaded += (_, _) => { _text.Focus(); _text.SelectAll(); };
    }

    /// <summary>The words to work on: the selected part when some is selected, else all of it.</summary>
    private string Words => (_text.SelectionLength > 0 ? _text.SelectedText : _text.Text).Trim();

    private void Copy()
    {
        bool ok = OrbitDrop.Windows.Shell.ClipboardText.TrySet(Words);
        _copy.Content = ok ? "Copied" : "Try again";
    }

    private void Translate()
    {
        string url = TranslateUrl(Words, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* no browser: nothing to do */ }
    }

    /// <summary>The Bing Translator address for some words, cut to 1,800 characters (a web address can only be so long).</summary>
    public static string TranslateUrl(string words, string to) =>
        $"https://www.bing.com/translator?from=auto&to={Uri.EscapeDataString(to)}&text={Uri.EscapeDataString(words.Length > 1800 ? words[..1800] : words)}";
}

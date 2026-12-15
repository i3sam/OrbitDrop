using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OrbitDrop.Core;

namespace OrbitDrop.UI.Inputs;

/// <summary>
/// 1.0 · Resize › Exact size…: width and height in pixels (either can stay empty to keep the shape), crop to fill or
/// stretch, and a file-size range in KB, as job portals and forms ask ("200 × 230 px, 35–49 KB"). The picture's own
/// size is shown for reference. <see cref="Result"/> is null when closed without OK.
/// </summary>
public sealed class ExactSizeWindow : Window
{
    private readonly TaskCompletionSource<ExactSize?> _result = new();
    private readonly TextBox _w = Box(), _h = Box(), _min = Box(), _max = Box();
    private readonly RadioButton _crop = new() { Content = "Crop to fill (nothing gets stretched)", IsChecked = true, GroupName = "fit", Margin = new Thickness(0, 4, 0, 0) };
    private readonly RadioButton _stretch = new() { Content = "Stretch to the exact size", GroupName = "fit", Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _problem = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };

    public Task<ExactSize?> Result => _result.Task;

    /// <param name="count">How many pictures (the title says so).</param>
    /// <param name="original">The first picture's size, for reference.</param>
    /// <param name="last">What was used last time, filled in.</param>
    public ExactSizeWindow(int count, (int W, int H)? original, ExactSize? last)
    {
        WindowFamily.Dress(this, "Exact size", 460);
        var body = WindowFamily.Body();
        body.Children.Add(WindowFamily.Heading(this, count == 1 ? "Exact size" : $"Exact size for {count} pictures"));
        body.Children.Add(new TextBlock
        {
            Text = (original is { } o ? $"Now {o.W} × {o.H} px. " : "") + "Type what the form asks for. Leave a box empty when it doesn't say.",
            Style = (Style)FindResource("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14),
        });

        body.Children.Add(Label("Size in pixels"));
        body.Children.Add(Pair(_w, "×", _h, "px"));
        body.Children.Add(_crop);
        body.Children.Add(_stretch);

        body.Children.Add(Label("File size (optional)"));
        body.Children.Add(Pair(_min, "to", _max, "KB"));
        body.Children.Add(new TextBlock { Text = "With a file size, the picture is saved as a JPG, the type forms accept.", Style = (Style)FindResource("Orbit.Text.Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        body.Children.Add(_problem);

        if (last is not null)
        {
            _w.Text = last.Width?.ToString() ?? ""; _h.Text = last.Height?.ToString() ?? "";
            _min.Text = last.MinKb?.ToString() ?? ""; _max.Text = last.MaxKb?.ToString() ?? "";
            _crop.IsChecked = last.Crop; _stretch.IsChecked = !last.Crop;
        }

        var ok = new Button { Content = "Resize", Style = (Style)FindResource("Orbit.Button.Accent"), MinWidth = 104, IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("Orbit.Button.Standard"), MinWidth = 96, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        body.Children.Add(buttons);
        Content = body;
        Closed += (_, _) => _result.TrySetResult(null);
        Loaded += (_, _) => { _w.Focus(); _w.SelectAll(); };
    }

    private static TextBox Box() => new() { Width = 90, FontSize = 14, Padding = new Thickness(6, 5, 6, 5), MaxLength = 6, VerticalContentAlignment = VerticalAlignment.Center };

    private TextBlock Label(string text) => new() { Text = text, Style = (Style)FindResource("Orbit.Text.Caption"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 6) };

    private FrameworkElement Pair(TextBox a, string between, TextBox b, string unit)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(a);
        row.Children.Add(new TextBlock { Text = between, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("Orbit.Text.Body") });
        row.Children.Add(b);
        row.Children.Add(new TextBlock { Text = unit, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("Orbit.Text.Caption") });
        return row;
    }

    private static bool Read(TextBox box, out int? value)
    {
        value = null;
        string t = box.Text.Trim();
        if (t.Length == 0) return true;
        if (int.TryParse(t, out int v)) { value = v; return true; }
        return false;
    }

    private void Submit()
    {
        if (!Read(_w, out var w) || !Read(_h, out var h) || !Read(_min, out var min) || !Read(_max, out var max)) { ShowProblem("Use whole numbers, like 200."); return; }
        if (ExactSize.Problem(w, h, min, max) is { } problem) { ShowProblem(problem); return; }
        _result.TrySetResult(new ExactSize(w, h, _crop.IsChecked == true, min, max));
        Close();
    }

    private void ShowProblem(string problem) { _problem.Text = problem; _problem.Visibility = Visibility.Visible; }
}

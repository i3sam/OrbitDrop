using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OrbitDrop.UI;

/// <summary>
/// 1.0's friendly empty pages: when a list has nothing in it yet, a calm card with a picture (an icon in a soft circle),
/// one line that says what goes here and why it's worth it, and one button to start. Flat, in the app's own colours.
/// </summary>
public static class EmptyState
{
    /// <param name="inCard">False when it already sits inside a card (no second border around it).</param>
    public static FrameworkElement Make(string glyph, string title, string line, string? button = null, Action? click = null, UIElement? extra = null, bool inCard = true)
    {
        var card = new Border { CornerRadius = new CornerRadius(8), Padding = inCard ? new Thickness(32, 30, 32, 28) : new Thickness(16, 18, 16, 16), BorderThickness = new Thickness(inCard ? 1 : 0) };
        if (inCard)
        {
            card.SetResourceReference(Border.BackgroundProperty, "Orbit.CardFill");
            card.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
        }
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 460 };

        var circle = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        circle.SetResourceReference(Border.BackgroundProperty, "Orbit.SubtleFill");
        var icon = new TextBlock { Text = glyph, FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Glyph");
        icon.FontSize = 26;
        circle.Child = icon;
        stack.Children.Add(circle);

        var heading = new TextBlock { Text = title, FontSize = 16, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        heading.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Text.BodyStrong");
        heading.FontSize = 16;
        stack.Children.Add(heading);

        var words = new TextBlock { Text = line, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        words.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Text.Caption");
        stack.Children.Add(words);

        if (button is not null && click is not null)
        {
            var b = new Button { Content = button, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0), MinWidth = 140 };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Button.Accent");
            b.Click += (_, _) => click();
            stack.Children.Add(b);
        }
        if (extra is not null)
        {
            if (extra is FrameworkElement fe) { fe.HorizontalAlignment = HorizontalAlignment.Center; fe.Margin = new Thickness(0, 16, 0, 0); }
            stack.Children.Add(extra);
        }
        card.Child = stack;
        return card;
    }
}

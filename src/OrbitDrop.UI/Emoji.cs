using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitDrop.UI;

/// <summary>Emoji icons that line up with the text beside them.</summary>
public static class Emoji
{
    /// <summary>An emoji of <paramref name="size"/> px, lined up with <paramref name="beside"/> (or centred on its own). Takes the text colour.</summary>
    public static EmojiIcon Icon(string emoji, double size, Thickness margin, TextBlock? beside = null) =>
        new(emoji, size) { Margin = margin, Beside = beside };
}

/// <summary>
/// An emoji that lines up by its ink, not its line box. Text styles give a taller line than the font needs (Body: 20 px
/// for 13 px text), with the extra space mostly under the letters, so two centred boxes put the letters higher than the
/// icon, by an amount that differs per style. This renders the symbol and a capital H in <see cref="Beside"/>'s exact
/// style, finds where their ink really is, and shifts the icon so the middles meet. On its own it centres its ink.
/// </summary>
public sealed class EmojiIcon : TextBlock
{
    public EmojiIcon(string emoji, double size)
    {
        Text = emoji;
        FontFamily = new FontFamily("Segoe UI Emoji");
        FontSize = size;
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>The text this icon sits next to (both centred in the same row), or null to centre the icon on its own.</summary>
    public TextBlock? Beside { get; init; }

    // Laid out (fonts and styles are settled by then): line the ink up.
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        double lift = Beside is { } text ? InkMiddle("H", text) - InkMiddle(Text, this) : -InkMiddle(Text, this);
        RenderTransform = new TranslateTransform(0, Math.Round(lift * 2) / 2);
    }

    private static readonly Dictionary<string, double> Measured = [];

    /// <summary>
    /// How far below its box's middle the ink of <paramref name="text"/> has its middle, laid out exactly like
    /// <paramref name="like"/> (font, size, weight, line height). Rendered once at 4× and remembered.
    /// </summary>
    private static double InkMiddle(string text, TextBlock like)
    {
        string key = $"{text}|{like.FontFamily}|{like.FontSize}|{like.FontWeight}|{like.FontStyle}|{like.LineHeight}|{like.LineStackingStrategy}";
        if (Measured.TryGetValue(key, out double known)) return known;
        var probe = new TextBlock
        {
            Text = text, FontFamily = like.FontFamily, FontSize = like.FontSize, FontWeight = like.FontWeight, FontStyle = like.FontStyle,
            FontStretch = like.FontStretch, LineHeight = like.LineHeight, LineStackingStrategy = like.LineStackingStrategy, Foreground = Brushes.Black,
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        probe.Arrange(new Rect(probe.DesiredSize));
        const int k = 4;
        var bmp = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(probe.DesiredSize.Width * k)), Math.Max(1, (int)Math.Ceiling(probe.DesiredSize.Height * k)), 96 * k, 96 * k, PixelFormats.Pbgra32);
        bmp.Render(probe);
        int w = bmp.PixelWidth, h = bmp.PixelHeight;
        var pixels = new byte[w * h * 4];
        bmp.CopyPixels(pixels, w * 4, 0);
        int top = -1, bottom = -1;
        for (int y = 0; y < h; y++)
        {
            bool ink = false;
            for (int x = 0; x < w && !ink; x++) ink = pixels[(y * w + x) * 4 + 3] > 100;
            if (!ink) continue;
            if (top < 0) top = y;
            bottom = y;
        }
        double middle = top < 0 ? 0 : (top + bottom + 1) / 2.0 / k - probe.DesiredSize.Height / 2;
        Measured[key] = middle;
        return middle;
    }
}

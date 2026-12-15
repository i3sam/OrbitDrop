using OrbitDrop.Core;
using OrbitDrop.Tools;

namespace OrbitDrop.Tests;

/// <summary>1.0 · Read QR codes from a picture (owner's pick #8).</summary>
public class QrReadTests
{
    /// <summary>A QR code as BGRA pixels, with a white border, 6 pixels per module.</summary>
    private static (byte[] Pixels, int W, int H) QrPixels(string text)
    {
        var matrix = new ZXing.QrCode.QRCodeWriter().encode(text, ZXing.BarcodeFormat.QR_CODE, 0, 0);
        int scale = 6, border = 24, w = matrix.Width * scale + border * 2, h = matrix.Height * scale + border * 2;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int mx = (x - border) / scale, my = (y - border) / scale;
                bool dark = x >= border && y >= border && mx < matrix.Width && my < matrix.Height && matrix[mx, my];
                int i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = dark ? (byte)0 : (byte)255;
                px[i + 3] = 255;
            }
        return (px, w, h);
    }

    [Fact]
    public void Reads_a_link()
    {
        var (px, w, h) = QrPixels("https://www.example.com/tickets");
        Assert.Equal(["https://www.example.com/tickets"], QrReadProvider.Read(px, w, h));
    }

    [Fact]
    public void A_picture_without_a_code_gives_nothing()
    {
        var px = Enumerable.Repeat((byte)200, 300 * 200 * 4).ToArray();
        Assert.Empty(QrReadProvider.Read(px, 300, 200));
    }

    [Theory]
    [InlineData("https://www.example.com/tickets/", "Link: example.com/tickets")]
    [InlineData("WIFI:T:WPA;S:HomeNet;P:secret123;;", "Wi-Fi: HomeNet (the password is in what's copied)")]
    [InlineData("tel:+97312345678", "Phone: +97312345678")]
    [InlineData("mailto:hi@example.com?subject=x", "Email: hi@example.com")]
    [InlineData("Table 12", "Table 12")]
    public void Says_what_it_found(string text, string expected) => Assert.Equal(expected, QrReadProvider.Describe(text));

}

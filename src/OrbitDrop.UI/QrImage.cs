using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace OrbitDrop.UI;

/// <summary>1.0 · A QR code for some text (the Text wheel), black on white with a quiet border, sharp at any size.</summary>
public static class QrImage
{
    /// <summary>Most QR readers manage this much text comfortably.</summary>
    public const int MaxLength = 1200;

    /// <summary>The QR code as a picture, <paramref name="size"/> pixels square. Throws when the text is too long for one.</summary>
    public static BitmapSource Make(string text, int size = 1024)
    {
        if (text.Length > MaxLength) throw new ArgumentException($"That's too much text for one QR code (up to {MaxLength} characters).");
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions { Width = size, Height = size, Margin = 2, CharacterSet = "UTF-8", ErrorCorrection = ErrorCorrectionLevel.M },
        };
        var data = writer.Write(text);
        var image = BitmapSource.Create(data.Width, data.Height, 96, 96, PixelFormats.Bgra32, null, data.Pixels, data.Width * 4);
        image.Freeze();
        return image;
    }
}

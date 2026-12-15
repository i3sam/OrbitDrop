using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace OrbitDrop.Conversion.Imaging;

/// <summary>
/// Reads AVIF with its transparency. Windows' own reader (the HEIF extension) hands back AVIF as Bgr32, so transparent
/// areas came out black in a PNG (reported by a user, 0.9.1). Magick.NET (libheif + dav1d) keeps the alpha, and works
/// without the Store's AV1/HEIF extensions too.
/// 0.9.6: HEIC and HEIF too (libheif + libde265). Windows reads HEIC only with the HEIF extension AND the paid "HEVC
/// Video Extensions" (most Windows 10 PCs don't have it), so "HEIC to other formats will not work" (a user, 0.9.5).
/// </summary>
public static class AvifCodec
{
    public static bool Handles(string path) => Path.GetExtension(path).ToLowerInvariant() is ".avif" or ".heic" or ".heif";

    /// <summary>The image as BGRA32 (straight alpha), upright, or null when it can't be read.</summary>
    public static BitmapSource? TryDecode(string path)
    {
        try
        {
            bool heic = !Path.GetExtension(path).Equals(".avif", StringComparison.OrdinalIgnoreCase);
            using var image = new MagickImage(path, new MagickReadSettings { FrameIndex = 0, FrameCount = 1 });
            // HEIC: libheif already turns the picture upright (the file's irot/imir boxes); the EXIF orientation inside
            // an iPhone photo says the same thing again, and the HEIF rules say to ignore it, else it's turned twice.
            if (!heic) image.AutoOrient();
            if (image.Depth > 8) image.Depth = 8;
            int w = (int)image.Width, h = (int)image.Height;
            using var pixels = image.GetPixelsUnsafe();
            byte[]? bgra = pixels.ToByteArray(PixelMapping.BGRA);
            if (bgra is null || bgra.Length != w * h * 4) return null;
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
            result.Freeze();
            return result;
        }
        catch (MagickException) { return null; }
    }
}

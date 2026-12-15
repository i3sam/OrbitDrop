using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace OrbitDrop.Conversion.Imaging;

/// <summary>
/// 0.9.4 · More formats, read and written by Magick.NET, the image engine OrbitDrop already ships (for AVIF): game and
/// 3D textures (DDS, TGA), Photoshop (PSD, PSB), renders (EXR, HDR), QOI, JPEG 2000, and a set of older or specialist
/// formats. Opened as the picture you'd see (a PSD's flattened image, an HDR's colours clipped to the screen's range),
/// upright, with transparency.
/// </summary>
public static class MagickCodec
{
    /// <summary>Formats opened through Magick.NET: extension → (name, has transparency, Magick's format).</summary>
    public static readonly IReadOnlyDictionary<string, (string Name, bool Alpha, MagickFormat Format)> Inputs =
        new Dictionary<string, (string, bool, MagickFormat)>(StringComparer.OrdinalIgnoreCase)
        {
            // Games and 3D
            [".dds"] = ("DDS", true, MagickFormat.Dds),
            [".tga"] = ("TGA", true, MagickFormat.Tga), [".targa"] = ("TGA", true, MagickFormat.Tga),
            [".icb"] = ("TGA", true, MagickFormat.Tga), [".vda"] = ("TGA", true, MagickFormat.Tga), [".vst"] = ("TGA", true, MagickFormat.Tga),
            [".exr"] = ("EXR", true, MagickFormat.Exr),
            [".hdr"] = ("HDR", false, MagickFormat.Hdr),
            // Design apps
            [".psd"] = ("PSD", true, MagickFormat.Psd), [".psb"] = ("PSB", true, MagickFormat.Psb),
            // Newer and specialist
            [".qoi"] = ("QOI", true, MagickFormat.Qoi),
            [".jp2"] = ("JPEG 2000", true, MagickFormat.Jp2), [".j2k"] = ("JPEG 2000", true, MagickFormat.J2k),
            [".j2c"] = ("JPEG 2000", true, MagickFormat.J2c), [".jpc"] = ("JPEG 2000", true, MagickFormat.Jpc),
            // Older formats
            [".pcx"] = ("PCX", false, MagickFormat.Pcx),
            [".sgi"] = ("SGI", true, MagickFormat.Sgi), [".rgb"] = ("SGI", true, MagickFormat.Sgi), [".bw"] = ("SGI", false, MagickFormat.Sgi),
            [".ras"] = ("Sun Raster", false, MagickFormat.Sun), [".sun"] = ("Sun Raster", false, MagickFormat.Sun),
            [".pict"] = ("PICT", false, MagickFormat.Pict), [".pct"] = ("PICT", false, MagickFormat.Pict),
            [".wbmp"] = ("WBMP", false, MagickFormat.Wbmp),
            [".xbm"] = ("XBM", false, MagickFormat.Xbm), [".xpm"] = ("XPM", true, MagickFormat.Xpm),
            [".pbm"] = ("PBM", false, MagickFormat.Pbm), [".pgm"] = ("PGM", false, MagickFormat.Pgm), [".ppm"] = ("PPM", false, MagickFormat.Ppm),
            [".pnm"] = ("PNM", false, MagickFormat.Pnm), [".pam"] = ("PAM", true, MagickFormat.Pam), [".pfm"] = ("PFM", false, MagickFormat.Pfm),
            [".dpx"] = ("DPX", false, MagickFormat.Dpx), [".cin"] = ("Cineon", false, MagickFormat.Cin),
            [".fits"] = ("FITS", false, MagickFormat.Fits), [".fit"] = ("FITS", false, MagickFormat.Fits), [".fts"] = ("FITS", false, MagickFormat.Fits),
            [".ff"] = ("farbfeld", true, MagickFormat.Farbfeld),
            [".cur"] = ("CUR", true, MagickFormat.Cur),
        };

    /// <summary>Formats OrbitDrop can also make (the Convert page's More slice).</summary>
    public static readonly IReadOnlyDictionary<string, MagickFormat> Outputs = new Dictionary<string, MagickFormat>(StringComparer.OrdinalIgnoreCase)
    {
        [".dds"] = MagickFormat.Dds, [".tga"] = MagickFormat.Tga, [".qoi"] = MagickFormat.Qoi, [".jp2"] = MagickFormat.Jp2,
    };

    public static bool Handles(string path) => Inputs.ContainsKey(Path.GetExtension(path));

    /// <summary>The picture as BGRA32, upright. Throws <see cref="InvalidDataException"/> when it can't be read.</summary>
    public static BitmapSource Decode(string path, MagickFormat? format = null)
    {
        try
        {
            var settings = new MagickReadSettings();
            MagickFormat? known = format;
            if (known is null && Inputs.TryGetValue(Path.GetExtension(path), out var f)) known = f.Format;
            if (known is { } k) settings.Format = k;
            // A PSD's first image is the flattened picture (what Photoshop shows); layers aren't merged again.
            settings.FrameIndex = 0;
            settings.FrameCount = 1;
            using var image = new MagickImage(path, settings);
            image.AutoOrient();
            if (image.ColorSpace is ColorSpace.CMYK or ColorSpace.Gray or ColorSpace.LinearGray) image.ColorSpace = ColorSpace.sRGB;
            if (image.Depth > 8) image.Depth = 8;
            int w = (int)image.Width, h = (int)image.Height;
            using var pixels = image.GetPixelsUnsafe();
            byte[]? bgra = pixels.ToByteArray(PixelMapping.BGRA);
            if (bgra is null || bgra.Length != w * h * 4) throw new InvalidDataException("The image couldn't be read.");
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
            result.Freeze();
            return result;
        }
        catch (MagickException ex)
        {
            throw new InvalidDataException("This file is damaged, or a kind of " + Path.GetExtension(path).TrimStart('.').ToUpperInvariant() + " OrbitDrop can't read.", ex);
        }
    }

    /// <summary>Writes <paramref name="image"/> (BGRA32) as <paramref name="extension"/>'s format.</summary>
    public static void Encode(BitmapSource image, string extension, Stream stream, int quality)
    {
        var bgra = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);
        var settings = new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.BGRA);
        using var magick = new MagickImage();
        magick.ReadPixels(px, settings);
        var format = Outputs[extension];
        bool alpha = WicImageCodec.HasTransparency(bgra);
        if (!alpha) magick.HasAlpha = false;
        switch (format)
        {
            case MagickFormat.Dds:
                // Game-ready: block-compressed (DXT5 with transparency, DXT1 without), with mipmaps.
                magick.Settings.SetDefine(MagickFormat.Dds, "compression", alpha ? "dxt5" : "dxt1");
                magick.Settings.SetDefine(MagickFormat.Dds, "mipmaps", "auto");
                break;
            case MagickFormat.Tga:
                magick.Settings.Compression = CompressionMethod.RLE;
                break;
            case MagickFormat.Jp2:
                magick.Quality = (uint)Math.Clamp(quality, 1, 100);
                break;
        }
        magick.Write(stream, format);
    }
}

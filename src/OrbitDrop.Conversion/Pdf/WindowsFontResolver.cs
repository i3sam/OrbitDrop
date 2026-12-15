using PdfSharp.Fonts;

namespace OrbitDrop.Conversion.Pdf;

/// <summary>
/// Lets PDFsharp draw text (page numbers, watermarks) with Segoe UI from the Windows fonts folder, falling back to
/// Arial. PDFsharp's own Windows lookup only knows a few classic families.
/// </summary>
public sealed class WindowsFontResolver : IFontResolver
{
    private static readonly string Fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
    private static int _installed;

    /// <summary>Makes this the resolver once; harmless to call again.</summary>
    public static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1) return;
        if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new WindowsFontResolver();
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        string face = bold ? "segoeuib.ttf" : "segoeui.ttf";
        if (!File.Exists(Path.Combine(Fonts, face))) face = bold ? "arialbd.ttf" : "arial.ttf";
        return new FontResolverInfo(face);
    }

    public byte[]? GetFont(string faceName) => File.ReadAllBytes(Path.Combine(Fonts, faceName));
}

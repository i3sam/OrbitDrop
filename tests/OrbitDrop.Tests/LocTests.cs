using OrbitDrop.Core;
using Xunit;
using OrbitDrop.Infrastructure;

namespace OrbitDrop.Tests;

/// <summary>The language tables: exact phrases, templates with holes, "A · B" hints, and English passing through untouched.</summary>
[Collection("Loc")] // Loc is static: these tests don't run alongside each other
public sealed class LocTests : IDisposable
{
    public void Dispose() => Loc.Use("en");

    private static void Arabic(params (string En, string Ar)[] entries) =>
        Loc.UseTables("ar", [entries.ToDictionary(e => e.En, e => e.Ar)]);

    [Fact]
    public void English_returns_the_text_as_it_is()
    {
        Loc.Use("en");
        Assert.Equal("Compress", Loc.T("Compress"));
        Assert.False(Loc.Rtl);
    }

    [Fact]
    public void Exact_phrases_and_untranslated_ones()
    {
        Arabic(("Compress", "ضغط"));
        Assert.Equal("ضغط", Loc.T("Compress"));
        Assert.Equal("PNG", Loc.T("PNG"));
        Assert.Equal("Something new", Loc.T("Something new"));
        Assert.True(Loc.Rtl);
    }

    [Fact]
    public void Templates_fill_their_holes_and_translate_the_parts()
    {
        Arabic(("Converting to {0}", "جارٍ التحويل إلى {0}"), ("Copied to {0}", "نُسخت إلى {0}"), ("Desktop", "سطح المكتب"),
            ("{0} of {1}", "{0} من {1}"), ("Compress to {0}", "ضغط إلى {0}"), ("Compress to under {0}", "ضغط إلى أقل من {0}"));
        Assert.Equal("جارٍ التحويل إلى PNG", Loc.T("Converting to PNG"));
        Assert.Equal("نُسخت إلى سطح المكتب", Loc.T("Copied to Desktop"));
        Assert.Equal("2 من 5", Loc.T("2 of 5"));
        Assert.Equal("ضغط إلى أقل من ‎1 MB‎", Loc.T("Compress to under 1 MB")); // the more specific template wins; "1 MB" keeps its order
        Assert.Equal("ضغط إلى 720p", Loc.T("Compress to 720p"));
        // A Latin name with spaces or brackets keeps its order inside Arabic ("(2026)" isn't flipped); one word needs nothing.
        Assert.Equal("نُسخت إلى ‎Trip to Lisbon & Porto (2026)‎", Loc.T("Copied to Trip to Lisbon & Porto (2026)"));
        Assert.Equal("جارٍ التحويل إلى PNG", Loc.T("Converting to PNG"));
    }

    [Fact]
    public void Dotted_hints_are_translated_piece_by_piece()
    {
        Arabic(("Hold for options", "توقّف عليه لرؤية الخيارات"), ("drop: {0}", "الإفلات: {0}"), ("{0} of {1}", "{0} من {1}"));
        Assert.Equal("توقّف عليه لرؤية الخيارات · الإفلات: 50%", Loc.T("Hold for options · drop: 50%"));
        Assert.Equal("2 من 5 · holiday-photo.jpg", Loc.T("2 of 5 · holiday-photo.jpg"));
    }

    [Fact]
    public void Ellipsis_colon_and_spacing_are_kept()
    {
        Arabic(("Choose", "اختيار"), ("Copy to", "نسخ إلى"));
        Assert.Equal("اختيار…", Loc.T("Choose…"));
        Assert.Equal("نسخ إلى:", Loc.T("Copy to:"));
        Assert.Equal("  نسخ إلى ", Loc.T("  Copy to "));
    }

    [Fact]
    public void Holes_never_swallow_English_sentences()
    {
        Arabic(("{n0} of {n1}", "{0} من {1}"), ("Open {0}", "فتح {0}"), ("Search {0}", "بحث {0}"), ("{n0} tools", "الأدوات: {0}"), ("Saved {0}", "حُفظ {0}"));
        Assert.Equal("A tour of this window", Loc.T("A tour of this window"));
        Assert.Equal("Open the folder and select the result.", Loc.T("Open the folder and select the result."));
        Assert.Equal("Search settings", Loc.T("Search settings"));
        Assert.Equal("Extra tools", Loc.T("Extra tools"));
        Assert.Equal("3 من 8", Loc.T("3 of 8"));
        Assert.Equal("فتح Notepad", Loc.T("Open Notepad"));
        Assert.Equal("بحث Google", Loc.T("Search Google"));
        Assert.Equal("الأدوات: 26", Loc.T("26 tools"));
        Assert.Equal("حُفظ holiday-photo.png", Loc.T("Saved holiday-photo.png"));
    }

    [Fact]
    public void Numbers_take_the_Arabic_count_form()
    {
        Arabic(("{n0} files", "{0|لا ملفات|ملف واحد|ملفان|# ملفات|# ملفاً|# ملف}"));
        Assert.Equal("ملف واحد", Loc.T("1 files"));
        Assert.Equal("ملفان", Loc.T("2 files"));
        Assert.Equal("7 ملفات", Loc.T("7 files"));
        Assert.Equal("15 ملفاً", Loc.T("15 files"));
        Assert.Equal("100 ملف", Loc.T("100 files"));
        Assert.Equal("103 ملفات", Loc.T("103 files"));
        Assert.Equal("لا ملفات", Loc.T("0 files"));
    }

    [Fact]
    public void Embedded_tables_load_and_cover_the_wheel()
    {
        Loc.Use("ar");
        Assert.Equal("تحويل", Loc.T("Convert"));
        Assert.Equal("جارٍ التحويل إلى WEBP…", Loc.T("Converting to WEBP"));
        Assert.Equal("تحويل إلى %1", Loc.T("Convert to %1"));
    }

    [Fact]
    public void Setting_resolves_auto_en_and_ar()
    {
        Assert.Equal("ar", Loc.Resolve("ar"));
        Assert.Equal("en", Loc.Resolve("en"));
        Assert.Contains(Loc.Resolve("auto"), new[] { "en", "ar", "pt", "de", "fr", "es", "el" });
    }

    [Fact]
    public void German_French_and_Spanish_speak_with_their_own_plurals()
    {
        try
        {
            Loc.Use("es");
            Assert.Equal("Convertir", Loc.T("Convert"));
            Assert.Equal("1 archivo", Loc.T("1 files"));
            Assert.Equal("3 archivos", Loc.T("3 files"));
            Loc.Use("de");
            Assert.Equal("Konvertieren", Loc.T("Convert"));
            Loc.Use("fr");
            Assert.Equal("0 fichier", Loc.T("0 files")); // French: 0 takes the singular
            Assert.Equal("2 fichiers", Loc.T("2 files"));
            Assert.False(Loc.Rtl);
        }
        finally { Loc.Use("en"); }
    }

    [Fact]
    public void Brazilian_Portuguese_is_a_language_too()
    {
        Assert.Equal("pt", Loc.Resolve("pt"));
        Assert.Equal("pt", Loc.Resolve("pt-BR"));
        Assert.Equal("pt", Loc.Known("pt_br"));
        Assert.Equal("fr", Loc.Known("fr-FR"));
        Assert.Equal("de", Loc.Known("de"));
        Assert.Equal("es", Loc.Known("es-MX"));
        Assert.Null(Loc.Known("ja"));
        Loc.Use("pt");
        Assert.True(Loc.Translated);
        Assert.False(Loc.Rtl);
        Assert.Equal("Converter", Loc.T("Convert"));
        Assert.Equal("Convertendo para WEBP", Loc.T("Converting to WEBP"));
        Assert.Equal("1 arquivo", Loc.T("1 files"));
        Assert.Equal("3 arquivos", Loc.T("3 files"));
        Assert.Equal("Configurações › Roda", Loc.T("Settings  ›  Wheel").Replace("  ", " "));
    }

    /// <summary>
    /// 1.0.4 (owner: "NOTHING, no glitches of English"): every English phrase that has an Arabic translation has a
    /// Portuguese, German, French and Spanish one too, with the same holes ({0}, {n1}, %1) so nothing is lost when it's filled in.
    /// </summary>
    [Theory]
    [InlineData("pt")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("el")] // 1.0.5
    public void Every_language_covers_every_phrase_Arabic_does(string lang)
    {
        static Dictionary<string, string> All(string lang)
        {
            var asm = typeof(Loc).Assembly;
            var all = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith($"OrbitDrop.Core.Strings.{lang}.", StringComparison.Ordinal)))
            {
                using var s = asm.GetManifestResourceStream(name)!;
                foreach (var (k, v) in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(s)!) all[k] = v;
            }
            return all;
        }
        var ar = All("ar");
        var pt = All(lang);
        var missing = ar.Keys.Where(k => !k.StartsWith("//", StringComparison.Ordinal) && !pt.ContainsKey(k)).ToList();
        Assert.True(missing.Count == 0, $"No {lang} for: " + string.Join(" | ", missing.Take(10)));
        var holes = new System.Text.RegularExpressions.Regex(@"\{n?(\d)(\|[^{}]*)?\}|%\d");
        string Holes(string s) => string.Join(",", holes.Matches(s).Select(m => m.Value.StartsWith('%') ? m.Value : m.Groups[1].Value).Distinct().Order());
        var broken = pt.Where(p => Holes(p.Key) != Holes(p.Value)).Select(p => p.Key).ToList();
        Assert.True(broken.Count == 0, "Holes differ: " + string.Join(" | ", broken.Take(10)));
    }

    [Fact]
    public void Registry_localizes_labels_but_keeps_ids()
    {
        Arabic(("Compress", "ضغط"), ("Compressing", "جارٍ الضغط"));
        var d = new OperationDescriptor("tool.image.compress", "p", OperationMode.Tools, "Compress", null, "Compress", "", "Compressing", 1,
            Group: new OperationGroup("image.compress", "Compress", null));
        var ar = OperationRegistry.Localize(d);
        Assert.Equal("tool.image.compress", ar.Id);
        Assert.Equal("ضغط", ar.Label);
        Assert.Equal("ضغط", ar.Group!.Label);
        Assert.Equal("image.compress", ar.Group.Id);
        Assert.Equal("جارٍ الضغط", ar.ProgressTitle);
    }
}

/// <summary>Loc's language is app-wide, so these run on their own, after the parallel tests.</summary>
[CollectionDefinition("Loc", DisableParallelization = true)]
public sealed class LocCollection;

/// <summary>1.0.5 · Greek: plurals, dates and the language list.</summary>
[Collection("Loc")]
public class GreekTests
{
}

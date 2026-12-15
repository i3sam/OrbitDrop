using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OrbitDrop.Core;

/// <summary>
/// The app's language. English is the source: every string in the code stays English, and <see cref="T"/> looks it up
/// in the translation tables (Strings/&lt;lang&gt;/*.json, embedded), so anything not translated yet simply shows in
/// English. A table entry can be a template: "Converting to {0}" matches "Converting to PNG", and the parts that
/// filled the holes are translated too (or kept, like "PNG").
/// </summary>
public static class Loc
{
    /// <summary>"en", "ar" or "pt" (Brazilian Portuguese, 1.0.4).</summary>
    public static string Language { get; private set; } = "en";
    public static bool Arabic => Language == "ar";
    /// <summary>Any language but English: the tables are used and every piece of text is looked up.</summary>
    public static bool Translated => Language != "en";
    /// <summary>The language reads right to left.</summary>
    public static bool Rtl => Arabic;
    public static CultureInfo Culture => Language switch
    {
        "ar" => CultureInfo.GetCultureInfo("ar-SA"),
        "pt" => CultureInfo.GetCultureInfo("pt-BR"),
        "de" => CultureInfo.GetCultureInfo("de-DE"),
        "fr" => CultureInfo.GetCultureInfo("fr-FR"),
        "es" => CultureInfo.GetCultureInfo("es-ES"),
        "el" => CultureInfo.GetCultureInfo("el-GR"), // 1.0.5
        _ => CultureInfo.GetCultureInfo("en-US"),
    };

    /// <summary>
    /// For "d MMM yyyy" dates: the language's own month names, except Arabic, whose ar-SA culture counts in the Hijri
    /// calendar (Arabic keeps Windows' own date culture, as before 1.0.4).
    /// </summary>
    public static CultureInfo DateCulture => Arabic ? CultureInfo.CurrentCulture : Culture;

    /// <summary>The languages OrbitDrop speaks, by code, with their own names.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = [("en", "English"), ("ar", "العربية"), ("pt", "Português (Brasil)"), ("de", "Deutsch"), ("es", "Español"), ("fr", "Français"), ("el", "Ελληνικά")];

    /// <summary>A language OrbitDrop has tables for ("pt-BR" and "pt_br" are "pt"), or null.</summary>
    public static string? Known(string? code)
    {
        string c = (code ?? "").Trim().ToLowerInvariant();
        if (c.Length > 2 && c[2] is '-' or '_') c = c[..2];
        return Languages.Any(l => l.Code == c) ? c : null;
    }

    private static Dictionary<string, string> _exact = new(StringComparer.Ordinal);
    private static Dictionary<string, string>? _upper;
    /// <summary>File formats stay as they are, even when a phrase with the same letters exists ("ZIP" vs "Zip").</summary>
    private static readonly HashSet<string> Formats = new(StringComparer.Ordinal) { "PNG", "JPG", "JPEG", "GIF", "BMP", "TIFF", "WEBP", "PDF", "DOCX", "XLSX", "PPTX", "MP3", "MP4", "WAV", "WMA", "WMV", "M4A", "FLAC", "OGG", "ZIP", "ICO", "SVG", "HEIC", "AVIF", "JFIF", "DDS", "TGA", "QOI", "JP2", "TXT", "CSV", "GZ", "TAR", "RAR", "MOV", "MKV", "AVI" };
    private static List<(Regex Re, string To, int Holes)> _patterns = [];
    private static readonly HashSet<string> _missing = new(StringComparer.Ordinal);
    private static string? _missingFile = Environment.GetEnvironmentVariable("ORBITDROP_LOC_MISSING");

    /// <summary>"auto" follows Windows' display language; "en" / "ar" / "pt" pick one. ORBITDROP_LANG overrides both (tests, renders).</summary>
    public static string Resolve(string? setting)
    {
        string? forced = Environment.GetEnvironmentVariable("ORBITDROP_LANG");
        string s = (string.IsNullOrWhiteSpace(forced) ? setting : forced)?.Trim().ToLowerInvariant() ?? "auto";
        if (Known(s) is { } picked) return picked;
        return Known(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? "en";
    }

    /// <summary>Switches the language and loads its tables. English needs none.</summary>
    public static void Use(string language)
    {
        Language = Known(language) ?? "en";
        _exact = new(StringComparer.Ordinal); _upper = null; lock (_seen) _seen.Clear();
        _patterns = [];
        if (!Translated) return;
        Load(Tables(Language));
    }

    /// <summary>Loads the given tables instead of the embedded ones (tests).</summary>
    public static void UseTables(string language, IEnumerable<IReadOnlyDictionary<string, string>> tables)
    {
        Language = Known(language) ?? "en";
        _exact = new(StringComparer.Ordinal); _upper = null; lock (_seen) _seen.Clear();
        _patterns = [];
        Load(tables);
    }

    /// <summary>
    /// 1.0.4: an exact phrase in another language than the one showing (the restart pop-up speaks the language just
    /// picked, so a German speaker reads "Neu starten" before OrbitDrop has switched). English, or a missing phrase:
    /// the English.
    /// </summary>
    public static string In(string language, string english)
    {
        string code = Known(language) ?? "en";
        if (code == "en") return english;
        foreach (var table in Tables(code))
            if (table.TryGetValue(english, out var t) && !string.IsNullOrEmpty(t)) return t;
        return english;
    }

    private static IEnumerable<IReadOnlyDictionary<string, string>> Tables(string language)
    {
        var asm = typeof(Loc).Assembly;
        string prefix = $"OrbitDrop.Core.Strings.{language}.";
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).Order())
        {
            using var s = asm.GetManifestResourceStream(name)!;
            var table = JsonSerializer.Deserialize<Dictionary<string, string>>(s, new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (table is not null) yield return table;
        }
    }

    // A hole in an English template: {0} (a value: a format, a file name, a folder, a key) or {n0} (a number only).
    // Regex.Escape turns "{0}" into "\{0}".
    private static readonly Regex Hole = new(@"\\\{(n?)(\d)}", RegexOptions.Compiled);
    private static readonly Regex AnyHole = new(@"\{n?\d}", RegexOptions.Compiled);

    private static void Load(IEnumerable<IReadOnlyDictionary<string, string>> tables)
    {
        var patterns = new List<(Regex, string, int, int)>();
        _own = new(StringComparer.Ordinal); own.Clear(); _ownPatterns = null;
        foreach (var table in tables)
            foreach (var (en, ar) in table)
            {
                if (string.IsNullOrEmpty(en) || en.StartsWith("//", StringComparison.Ordinal)) continue;
                if (AnyHole.IsMatch(en))
                {
                    string escaped = Regex.Escape(en);
                    int holes = Hole.Matches(escaped).Count;
                    string re = "^" + Hole.Replace(escaped, m => m.Groups[1].Value == "n"
                        ? $@"(?<h{m.Groups[2].Value}>\d[\d.,:  ]*)"
                        : $"(?<h{m.Groups[2].Value}>.+?)") + "$";
                    patterns.Add((new Regex(re, RegexOptions.Singleline | RegexOptions.CultureInvariant), ar, holes, en.Length));
                    _exact[en] = ar; // so Loc.F("{0} files", n) finds it too
                }
                else _exact[en] = ar;
                // What the translation looks like once filled in, to know our own text when it's looked up again.
                if (OwnHole.IsMatch(ar))
                {
                    // Literal text stays as it is, {0} is anything, and a counted hole is one of its forms with a number
                    // ("{0|# arquivo|# arquivos}" is "1 arquivo" or "3 arquivos"). Only templates with real words count,
                    // never a bare "{0}" or "{0}%".
                    var sb = new StringBuilder("^");
                    int letters = 0;
                    foreach (var (piece, i) in OwnHole.Split(ar).Select((p, i) => (p, i)))
                    {
                        if (i % 2 == 0) { sb.Append(Regex.Escape(piece)); letters += piece.Count(char.IsLetter); continue; }
                        int bar = piece.IndexOf('|');
                        if (bar < 0) { sb.Append(".+?"); continue; }
                        var forms = piece[(bar + 1)..^1].Split('|');
                        letters += forms.Min(f => f.Count(char.IsLetter));
                        sb.Append("(?:").Append(string.Join("|", forms.Select(f => Regex.Escape(f).Replace("\\#", "#").Replace("#", @"\d[\d.,:  ]*")))).Append(')');
                    }
                    if (letters >= 2) own.Add(sb.Append('$').ToString());
                }
                else _own.Add(ar);
            }
        // The most specific template wins: more fixed text first.
        _patterns = patterns.OrderByDescending(p => p.Item4 - p.Item3 * 3).Select(p => (p.Item1, p.Item2, p.Item3)).ToList();
        // One big alternation: a filled-in Portuguese template ("36 de 42") is ours, not English that's missing.
        _ownPatterns = own.Count == 0 ? null : new Regex(string.Join("|", own.Select(r => "(?:" + r + ")")), RegexOptions.Singleline | RegexOptions.CultureInvariant);
    }

    // A hole in a translation: {0}, a counted one {0|# arquivo|# arquivos}, or %1. Split keeps it as an odd-numbered part.
    private static readonly Regex OwnHole = new(@"(\{\d(?:\|[^{}]*)?\}|%\d)", RegexOptions.Compiled);
    private static HashSet<string> _own = new(StringComparer.Ordinal);
    private static Regex? _ownPatterns;
    private static readonly List<string> own = [];

    /// <summary>
    /// Text that is already in the app's language (a translation, or a template filled in). Arabic is spotted by its
    /// letters; Portuguese looks like English to a computer, so it's recognised from the tables themselves. Such text
    /// comes back as it is and is never logged as missing.
    /// </summary>
    internal static bool IsOwnText(string s)
    {
        if (_own.Contains(s) || _own.Contains(s.Trim()) || (_ownPatterns?.IsMatch(s.Trim()) ?? false)) return true;
        // "Segure para ver opções · soltar: 50%": every piece is ours, or has no words in it.
        if (!s.Contains(" · ", StringComparison.Ordinal)) return false;
        return s.Split(" · ").All(p => !p.Any(char.IsLetter) || Formats.Contains(p.Trim()) || IsOwnText(p));
    }

    /// <summary>The text in the app's language (English text that has no translation yet comes back as it is).</summary>
    public static string T(string? english)
    {
        if (english is null) return "";
        if (!Translated || english.Length == 0) return english;
        if (Arabic) foreach (char c in english) if (c is >= '؀' and <= 'ۿ') return english; // already Arabic: nothing to look up
        // Text that was already laid out (LocUi.Bidi puts a left-to-right mark, U+200E, on each side of English-only text)
        // is looked up without the marks.
        lock (_seen)
            if (_seen.TryGetValue(english, out var known)) return known ?? english;
        string? result;
        if (english[0] == '‎' || english[^1] == '‎')
        {
            string bare = english.Trim('‎');
            result = bare.Length > 0 ? Translate(bare, 0) : null;
        }
        else result = Translate(english, 0);
        // Remembered (found or not), so text that changes every frame (a film typing a word) is only worked out once.
        lock (_seen)
        {
            if (_seen.Count > 20000) _seen.Clear();
            _seen[english] = result;
        }
        return result ?? (english[0] == '‎' || IsOwnText(english) ? english : Miss(english));
    }

    private static readonly Dictionary<string, string?> _seen = new(StringComparer.Ordinal);

    /// <summary>A format string in the app's language, then filled in: <c>Loc.F("{0} files", n)</c>.</summary>
    public static string F(string englishFormat, params object?[] args) =>
        string.Format(Culture, Translated && _exact.TryGetValue(englishFormat, out var tr) ? tr : englishFormat, args);

    /// <summary>True when <paramref name="english"/> has a translation (or the language is English).</summary>
    public static bool Has(string english) => !Translated || Translate(english, 0) is not null;

    private static string? Translate(string s, int depth)
    {
        if (_exact.TryGetValue(s, out var hit)) return hit;
        // Section headers are written in capitals ("YOUR WHEELS"): the same phrase in any case.
        if (s.Length > 1 && s.Any(char.IsAsciiLetterUpper) && !s.Any(char.IsAsciiLetterLower) && !Formats.Contains(s))
        {
            if (_upper is null) { _upper = new(StringComparer.OrdinalIgnoreCase); foreach (var (k, v) in _exact) _upper.TryAdd(k, v); }
            if (_upper.TryGetValue(s, out var up)) return up;
        }
        if (s.Length == 0 || depth > 3) return null;
        // Keep the spacing and a trailing "…" / ":" around a known phrase ("  Copy to…").
        string trimmed = s.Trim();
        if (trimmed.Length != s.Length && trimmed.Length > 0 && Translate(trimmed, depth + 1) is { } inner)
            return s[..s.IndexOf(trimmed[0])] + inner + s[(s.IndexOf(trimmed[0]) + trimmed.Length)..];
        foreach (string tail in Tails)
            if (s.Length > tail.Length && s.EndsWith(tail, StringComparison.Ordinal) && _exact.TryGetValue(s[..^tail.Length], out var head))
                return head + (tail == "…" || tail == "..." ? "…" : tail == ":" ? ":" : tail);
        // "A · B" pieces (wheel hints: "Hold for options · drop: 50%", Peek's "JPG · 30.3 KB · Today 09:34") one by one.
        if (s.Contains(" · ", StringComparison.Ordinal))
        {
            var pieces = s.Split(" · ");
            var done = pieces.Select(p => Translate(p, depth + 1)).ToArray();
            if (done.Any(d => d is not null))
                return string.Join(" · ", pieces.Select((p, i) => done[i] ?? Isolate(p))); // "25.8 MB → 13.1 MB" stays in its order
        }
        foreach (var (re, to, holes) in _patterns)
        {
            var m = re.Match(s);
            if (!m.Success) continue;
            var parts = new string[holes];
            bool ok = true;
            for (int i = 0; i < holes && ok; i++) ok = Plausible(parts[i] = m.Groups[$"h{i}"].Value) || _exact.ContainsKey(parts[i].Trim()); // a known phrase ("Remove background") is a fine value too
            if (!ok) continue;
            string filled = Plurals(to, parts);
            var sb = new StringBuilder(filled);
            for (int i = 0; i < holes; i++) sb.Replace("{" + i + "}", Isolate(Part(parts[i], depth)));
            return sb.ToString();
        }
        return null;
    }

    private static readonly Regex PluralHole = new(@"\{(\d)\|([^{}]*)\}", RegexOptions.Compiled);

    /// <summary>
    /// Two forms ("{0|# arquivo|# arquivos}"): one, then the rest (Portuguese). Arabic counts the way Arabic does: "{0|ملف واحد|ملفان|# ملفات|# ملفاً|# ملف}" picks the form for the number in hole 0
    /// (1, 2, 3–10, 11–99, and the rest: 0, 100, 101…), with # replaced by the number. Five forms, or six with zero first.
    /// </summary>
    internal static string Plurals(string to, string[] parts) => PluralHole.Replace(to, m =>
    {
        int i = m.Groups[1].Value[0] - '0';
        string raw = i < parts.Length ? parts[i] : "";
        var forms = m.Groups[2].Value.Split('|');
        string digits = new(raw.Where(char.IsDigit).ToArray());
        if (digits.Length == 0 || !long.TryParse(digits, out long n)) return raw;
        // Portuguese (and any two-form language): "{0|# arquivo|# arquivos}", one for 1, the other for the rest.
        // French counts 0 like 1 ("0 fichier"); German and Portuguese use the first form for 1 only.
        if (forms.Length == 2) return (n == 1 || (n == 0 && Language == "fr") ? forms[0] : forms[1]).Replace("#", raw.Trim());
        if (forms.Length < 5) return raw;
        if (forms.Length == 5) forms = [forms[4], .. forms]; // zero reads like "other"
        long h = n % 100;
        string form = n == 0 ? forms[0] : n == 1 ? forms[1] : n == 2 ? forms[2] : h is >= 3 and <= 10 ? forms[3] : h is >= 11 and <= 99 ? forms[4] : forms[5];
        return form.Replace("#", raw.Trim());
    });

    private static readonly string[] Tails = ["…", "...", ":"];

    /// <summary>
    /// What a {0} hole may hold: a value (a number, "PNG", "Desktop", "Ctrl + Alt + Space", "holiday-photo.jpg"), never a
    /// piece of an English sentence ("Open the folder and…" isn't "Open {0}", "A tour of this window" isn't "{0} of {1}").
    /// </summary>
    internal static bool Plausible(string hole)
    {
        string h = hole.Trim();
        if (h.Length == 0 || h.Length > 80) return false;
        if (h.Any(char.IsDigit)) return true;
        foreach (string token in h.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (char.IsAsciiLetterLower(token[0]) && token.IndexOfAny(['.', '-', '_', '\\', '/']) < 0) return false; // an English word
        return true;
    }

    /// <summary>
    /// A Latin value inside Arabic text ("Trip to Lisbon & Porto (2026)") gets a left-to-right mark on each side, so its
    /// brackets and word order stay as written instead of being flipped by the Arabic around it.
    /// </summary>
    internal static string Isolate(string value)
    {
        if (!Rtl || !value.Any(char.IsAsciiLetter) || !value.Any(c => c is ' ' or '(' or ')' or '[' or ']' or '&' or ',') || value.Any(c => c is >= '؀' and <= 'ۿ')) return value; // one word ("PNG", "photo.jpg") reads right on its own
        return "‎" + value + "‎";
    }

    private static string Part(string part, int depth) => Translate(part, depth + 1) ?? part;

    private static string Miss(string english)
    {
        if (_missingFile is null || !LooksLikeWords(english)) return english;
        lock (_missing)
            if (_missing.Add(english))
                try { File.AppendAllText(_missingFile, JsonSerializer.Serialize(english) + "\n"); } catch { }
        return english;
    }

    /// <summary>Only real English phrases are worth logging (not "PNG", "3.4 MB" or a file name).</summary>
    private static bool LooksLikeWords(string s) =>
        s.Any(char.IsAsciiLetterLower) && !s.Any(c => c is >= '؀' and <= 'ۿ') && !s.Contains('\\') &&!Regex.IsMatch(s, @"^[\w\-. ]+\.\w{2,5}$");
}

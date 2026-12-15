namespace OrbitDrop.Core;

/// <summary>
/// 1.0 · Resize › Exact size… (a user, 2026-11-23, for government job portals: "min 35 KB, max 49 KB… exactly 200×230
/// pixels"): the width and height to end up with (either can be left out to keep the shape), whether to crop to fill
/// (no stretching) or stretch, and an optional file-size range in KB.
/// </summary>
public sealed record ExactSize(int? Width, int? Height, bool Crop = true, int? MinKb = null, int? MaxKb = null)
{
    /// <summary>The pixel size for a <paramref name="w"/>×<paramref name="h"/> picture; one side alone keeps its shape.</summary>
    public (int W, int H) For(int w, int h)
    {
        if (Width is { } a && Height is { } b) return (a, b);
        if (Width is { } x) return (x, Math.Max(1, (int)Math.Round((double)h * x / Math.Max(1, w))));
        if (Height is { } y) return (Math.Max(1, (int)Math.Round((double)w * y / Math.Max(1, h))), y);
        return (w, h);
    }

    /// <summary>"200 × 230 px · 35–49 KB" for the card and the window.</summary>
    public string Describe()
    {
        string px = Width is null && Height is null ? "" : $"{(Width?.ToString() ?? "auto")} × {(Height?.ToString() ?? "auto")} px";
        string kb = (MinKb, MaxKb) switch
        {
            ({ } lo, { } hi) => $"{lo}–{hi} KB",
            (null, { } hi) => $"under {hi} KB",
            ({ } lo, null) => $"over {lo} KB",
            _ => "",
        };
        return string.Join(" · ", new[] { px, kb }.Where(t => t.Length > 0));
    }

    /// <summary>"200|230|crop|35|49" for Settings (empty parts were left out).</summary>
    public string Save() => $"{Width}|{Height}|{(Crop ? "crop" : "stretch")}|{MinKb}|{MaxKb}";

    /// <summary>What <see cref="Save"/> wrote, or null.</summary>
    public static ExactSize? Parse(string saved)
    {
        var p = saved.Split('|');
        if (p.Length != 5) return null;
        static int? N(string t) => int.TryParse(t, out int v) ? v : null;
        return new ExactSize(N(p[0]), N(p[1]), p[2] != "stretch", N(p[3]), N(p[4]));
    }

    /// <summary>The problem with these numbers, or null when they make sense.</summary>
    public static string? Problem(int? w, int? h, int? minKb, int? maxKb)
    {
        if (w is null && h is null && minKb is null && maxKb is null) return "Type a size in pixels, a file size, or both.";
        if (w is < 1 or > 20000 || h is < 1 or > 20000) return "Width and height go from 1 to 20,000 pixels.";
        if (minKb is < 1 || maxKb is < 1) return "File sizes start at 1 KB.";
        if (minKb is { } lo && maxKb is { } hi && lo > hi) return "The smallest size is bigger than the biggest one.";
        return null;
    }
}

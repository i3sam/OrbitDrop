namespace OrbitDrop.Infrastructure;

/// <summary>
/// An app OrbitDrop sleeps in (Settings › Keys › Sleep in these apps; GitHub issue #11): while it's in front (or, with
/// <see cref="WhileOpen"/>, the whole time it's running), none of OrbitDrop's keys, mouse buttons, wheels, snippets or
/// screen corners react, and its keys are handed back to that app.
/// </summary>
public sealed class SleepApp
{
    public const int MaxApps = 40;

    /// <summary>The program's file name without ".exe", lower case ("photoshop"): what's matched.</summary>
    public string Process { get; set; } = "";
    /// <summary>What Settings shows ("Adobe Photoshop 2025").</summary>
    public string Name { get; set; } = "";
    /// <summary>Where the program is, for its icon; may be empty.</summary>
    public string Path { get; set; } = "";
    /// <summary>Sleep the whole time it's running, not only while it's in front.</summary>
    public bool WhileOpen { get; set; }

    public SleepApp Clone() => (SleepApp)MemberwiseClone();

    /// <summary>"C:\…\Photoshop.exe" or "Photoshop.exe" or "photoshop" → "photoshop".</summary>
    public static string ProcessNameOf(string? program)
    {
        string name = System.IO.Path.GetFileName((program ?? "").Trim().Trim('"'));
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Trim().ToLowerInvariant();
    }

    /// <summary>Drops empty and repeated entries (one per program) and keeps the list to <see cref="MaxApps"/>.</summary>
    public static SleepApp[] Clean(SleepApp[]? apps) =>
        (apps ?? []).Where(a => a is not null)
            .Select(a =>
            {
                a.Process = ProcessNameOf(a.Process);
                a.Path = (a.Path ?? "").Trim();
                a.Name = string.IsNullOrWhiteSpace(a.Name) ? a.Process : a.Name.Trim();
                return a;
            })
            .Where(a => a.Process.Length > 0 && a.Process != "orbitdrop")
            .DistinctBy(a => a.Process, StringComparer.OrdinalIgnoreCase)
            .Take(MaxApps)
            .ToArray();
}

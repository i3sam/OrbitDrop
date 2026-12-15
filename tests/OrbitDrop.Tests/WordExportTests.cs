using System.Runtime.InteropServices;
using OrbitDrop.Conversion.Documents;

namespace OrbitDrop.Tests;

/// <summary>1.0.1 · Word to PDF: when the export fails with an "unexpected error", Word's other PDF writer is tried.</summary>
public sealed class WordExportTests
{
    private static readonly COMException Unexpected = new("Esportazione non riuscita a causa di un errore imprevisto.", unchecked((int)0x800A1066));
    private static readonly COMException Crash = new("crashed", unchecked((int)0x80010108));

    [Fact]
    public void A_working_export_is_the_only_one()
    {
        int saved = 0;
        DocumentEngines.ExportOr(() => { }, () => saved++);
        Assert.Equal(0, saved);
    }

    [Fact]
    public void A_failed_export_is_saved_the_other_way()
    {
        int saved = 0;
        DocumentEngines.ExportOr(() => throw Unexpected, () => saved++);
        Assert.Equal(1, saved);
    }

    [Fact]
    public void When_both_fail_the_first_error_is_shown() =>
        Assert.Same(Unexpected, Assert.Throws<COMException>(() => DocumentEngines.ExportOr(() => throw Unexpected, () => throw new COMException("second", unchecked((int)0x800A1436)))));

    [Fact]
    public void A_crash_is_left_to_the_retry_with_a_fresh_Word()
    {
        int saved = 0;
        Assert.Same(Crash, Assert.Throws<COMException>(() => DocumentEngines.ExportOr(() => throw Crash, () => saved++)));
        Assert.Equal(0, saved);
    }
}

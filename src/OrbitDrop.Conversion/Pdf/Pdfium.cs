using System.Runtime.InteropServices;
using System.Text;

namespace OrbitDrop.Conversion.Pdf;

/// <summary>
/// The few PDFium calls OrbitDrop needs (pdfium.dll, from the bblanchon.PDFium.Win32 package): telling a locked PDF
/// from a damaged one, and writing a copy without its lock. Windows' own PDF engine can't open PDFs locked with
/// AES-256 at all (most PDFs from Acrobat, banks and online forms), even when they open without a password, and Word
/// and PDFsharp can't read locked PDFs either, so every PDF feature first gets a readable copy through
/// <see cref="PdfAccess"/>. PDFium isn't thread-safe: every call holds <see cref="Gate"/>.
/// </summary>
internal static class Pdfium
{
    private const string Dll = "pdfium";
    public const int ErrFile = 2, ErrFormat = 3, ErrPassword = 4, ErrSecurity = 5;
    private const uint RemoveSecurity = 1 << 2, NoIncremental = 1 << 1;

    public static readonly object Gate = new();
    private static bool _ready;

    [DllImport(Dll)] private static extern void FPDF_InitLibrary();
    [DllImport(Dll)] private static extern IntPtr FPDF_LoadDocument(byte[] utf8Path, byte[]? password);
    [DllImport(Dll)] private static extern void FPDF_CloseDocument(IntPtr document);
    [DllImport(Dll)] private static extern uint FPDF_GetLastError();
    [DllImport(Dll)] private static extern int FPDF_GetSecurityHandlerRevision(IntPtr document);
    [DllImport(Dll)] private static extern int FPDF_GetPageCount(IntPtr document);
    [DllImport(Dll)] private static extern int FPDF_SaveAsCopy(IntPtr document, ref FileWrite write, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int WriteBlock(IntPtr self, IntPtr data, nuint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileWrite
    {
        public int Version;
        public IntPtr WriteBlock;
    }

    private static void Init()
    {
        if (_ready) return;
        FPDF_InitLibrary();
        _ready = true;
    }

    private static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");

    /// <summary>What a PDF is like: whether it opens (with <paramref name="password"/>, or none), is locked, and its pages.</summary>
    public readonly record struct Info(int Error, bool Locked, int Pages);

    public static Info Inspect(string file, string? password = null)
    {
        lock (Gate)
        {
            Init();
            IntPtr doc = FPDF_LoadDocument(Z(Path.GetFullPath(file)), password is null ? null : Z(password));
            if (doc == IntPtr.Zero) return new((int)FPDF_GetLastError(), false, 0);
            try { return new(0, FPDF_GetSecurityHandlerRevision(doc) >= 0, FPDF_GetPageCount(doc)); }
            finally { FPDF_CloseDocument(doc); }
        }
    }

    /// <summary>Writes <paramref name="file"/> without its lock to <paramref name="output"/>. Returns the PDFium error, or 0.</summary>
    public static int SaveUnlocked(string file, string? password, Stream output)
    {
        lock (Gate)
        {
            Init();
            IntPtr doc = FPDF_LoadDocument(Z(Path.GetFullPath(file)), password is null ? null : Z(password));
            if (doc == IntPtr.Zero) return (int)FPDF_GetLastError();
            try
            {
                Exception? failure = null;
                WriteBlock write = (_, data, size) =>
                {
                    try
                    {
                        var buffer = new byte[(int)size];
                        Marshal.Copy(data, buffer, 0, buffer.Length);
                        output.Write(buffer, 0, buffer.Length);
                        return 1;
                    }
                    catch (Exception ex) { failure = ex; return 0; }
                };
                var fw = new FileWrite { Version = 1, WriteBlock = Marshal.GetFunctionPointerForDelegate(write) };
                int ok = FPDF_SaveAsCopy(doc, ref fw, RemoveSecurity | NoIncremental);
                GC.KeepAlive(write);
                if (failure is not null) throw new IOException(failure.Message, failure);
                return ok != 0 ? 0 : 1;
            }
            finally { FPDF_CloseDocument(doc); }
        }
    }
}

/// <summary>
/// A PDF every engine can read: the file itself when it isn't locked, or an unlocked copy in a temporary folder when it
/// is locked but opens without a password (a "no printing/copying" PDF). Dispose to delete the copy. A PDF that needs
/// its password, an empty file or a damaged one throws <see cref="InvalidDataException"/> with a message for people.
/// </summary>
public sealed class PdfAccess : IDisposable
{
    public const string NeedsPassword = "This PDF needs its password to open. Remove the password first, then try again.";
    public const string WrongPassword = "That password isn't right for this PDF.";
    public const string NotAPdf = "This file is empty or isn't a real PDF.";
    public const string Damaged = "This PDF is damaged, so it couldn't be opened.";
    public const string Unsupported = "This PDF is locked in a way OrbitDrop can't open.";

    private readonly string? _folder;
    public string Path { get; }
    /// <summary>True when <see cref="Path"/> is an unlocked copy, not the file itself.</summary>
    public bool Unlocked => _folder is not null;

    private PdfAccess(string path, string? folder) { Path = path; _folder = folder; }

    public static PdfAccess Open(string file, string? password = null)
    {
        var info = new FileInfo(file);
        if (!info.Exists) throw new FileNotFoundException("The file no longer exists.", file);
        if (info.Length == 0) throw new InvalidDataException(NotAPdf);
        Pdfium.Info inspected;
        try { inspected = Pdfium.Inspect(file, password); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return new PdfAccess(file, null); // no PDFium: carry on as before
        }
        if (inspected.Error != 0) throw new InvalidDataException(Explain(inspected.Error, password, file));
        if (!inspected.Locked) return new PdfAccess(file, null);

        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "OrbitDrop", "pdf", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string copy = System.IO.Path.Combine(folder, "unlocked.pdf");
        try
        {
            int error;
            using (var s = File.Create(copy)) error = Pdfium.SaveUnlocked(file, password, s);
            if (error != 0) throw new InvalidDataException(Explain(error, password, file));
            return new PdfAccess(copy, folder);
        }
        catch
        {
            try { Directory.Delete(folder, true); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Opens a PDF in PDFsharp for the PDF tools. PDFsharp misreads PDFs locked by other apps (it writes scrambled
    /// pages), so a locked one is unlocked by PDFium first and PDFsharp reads that copy from memory.
    /// </summary>
    public static PdfSharp.Pdf.PdfDocument OpenForEditing(string file, string? password, PdfSharp.Pdf.IO.PdfDocumentOpenMode mode)
    {
        using var access = Open(file, password);
        try
        {
            if (!access.Unlocked) return PdfSharp.Pdf.IO.PdfReader.Open(file, mode);
            return PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(File.ReadAllBytes(access.Path)), mode);
        }
        catch (PdfSharp.Pdf.IO.PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(password is null ? NeedsPassword : WrongPassword);
        }
    }

    /// <summary>The message for a PDFium error.</summary>
    public static string Explain(int error, string? password, string file) => error switch
    {
        Pdfium.ErrPassword => password is null ? NeedsPassword : WrongPassword,
        Pdfium.ErrSecurity => Unsupported,
        Pdfium.ErrFormat => LooksLikePdf(file) ? Damaged : NotAPdf,
        Pdfium.ErrFile => "Windows couldn't read this file (it may be open in another app).",
        _ => Damaged,
    };

    private static bool LooksLikePdf(string file)
    {
        try
        {
            using var s = File.OpenRead(file);
            var head = new byte[1024];
            int n = s.Read(head, 0, head.Length);
            return Encoding.Latin1.GetString(head, 0, n).Contains("%PDF-", StringComparison.Ordinal);
        }
        catch { return false; }
    }

    public void Dispose()
    {
        if (_folder is null) return;
        try { Directory.Delete(_folder, true); } catch { }
    }
}

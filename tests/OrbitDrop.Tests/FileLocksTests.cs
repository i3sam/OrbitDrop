using System.Diagnostics;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.Tests;

/// <summary>1.0.5 · What's using this file? (owner's pick, 2026-12-13), with a real app holding a real file.</summary>
public class FileLocksTests
{
    /// <summary>A separate process that opens <paramref name="path"/> with no sharing, as Word or a video player does.</summary>
    private static Process Hold(string path)
    {
        var p = Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -Command \"$f = [IO.File]::Open('{path.Replace("'", "''")}', 'Open', 'ReadWrite', 'None'); Start-Sleep -Seconds 60\"")
        { UseShellExecute = false, CreateNoWindow = true })!;
        // Wait until the file really is locked.
        for (int i = 0; i < 100; i++)
        {
            try { using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); }
            catch (IOException) { return p; }
            Thread.Sleep(100);
        }
        p.Kill();
        throw new InvalidOperationException("the helper never locked the file");
    }

    [Fact]
    public void Names_the_app_that_has_the_file_open_and_can_close_it()
    {
        using var t = new TempFolder();
        string file = t.File("Thesis final (v3) & notes.docx");
        File.WriteAllText(file, "x");
        Assert.Empty(FileLocks.Who([file]));

        using var holder = Hold(file);
        try
        {
            var users = FileLocks.Who([file]);
            var user = Assert.Single(users, u => u.ProcessId == holder.Id);
            Assert.False(user.IsExplorer);
            // A folder is checked file by file.
            Assert.Contains(FileLocks.Who([t.Path]), u => u.ProcessId == holder.Id);

            Assert.True(FileLocks.ForceClose(user));
            Assert.Empty(FileLocks.Who([file]).Where(u => u.ProcessId == holder.Id));
            File.Delete(file); // now it can go
        }
        finally { if (!holder.HasExited) holder.Kill(); }
    }

    [Fact]
    public void Nothing_for_files_that_are_gone_or_free()
    {
        using var t = new TempFolder();
        Assert.Empty(FileLocks.Who([t.File("missing.pdf")]));
        Assert.Empty(FileLocks.Who([t.Path]));
    }
}

using OrbitDrop.Infrastructure;
using Xunit;

namespace OrbitDrop.Tests;

public sealed class SettingsSyncTests
{
    private static AppSettings Sample() => new()
    {
        Theme = AppTheme.Dark, WheelSize = WheelSize.Large, JpegQuality = 80, WheelShortcut = "Ctrl+Alt+Q",
        HiddenOptions = ["convert.image.webp"], OutputLocation = OrbitDrop.Core.OutputLocation.Folder, OutputFolder = @"D:\Mine",
        RecentFolders = [@"D:\A"], SyncFolder = @"C:\OneDrive\OrbitDrop", RatingAsked = true,
    };


    [Fact]
    public void Code_and_file_carry_the_shared_settings()
    {
        foreach (var text in new[] { SettingsSync.ToCode(Sample()), SettingsSync.Export(Sample()) })
        {
            var target = new AppSettings();
            Assert.Null(SettingsSync.Import(text, target));
            Assert.Equal(AppTheme.Dark, target.Theme);
            Assert.Equal(WheelSize.Large, target.WheelSize);
            Assert.Equal(80, target.JpegQuality);
            Assert.Equal("Ctrl+Alt+Q", target.WheelShortcut);
            Assert.Equal(["convert.image.webp"], target.HiddenOptions);
        }
    }

    [Fact]
    public void Same_settings_give_the_same_text()
    {
        Assert.Equal(SettingsSync.Export(Sample()), SettingsSync.Export(Sample()));
        var copy = new AppSettings();
        SettingsSync.Import(SettingsSync.Export(Sample()), copy);
        Assert.Equal(SettingsSync.Export(Sample()), SettingsSync.Export(copy)); // no echo between two PCs
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("ODS1.broken!!")]
    [InlineData("{\"app\":\"Other\"}")]
    public void Junk_is_refused_without_changes(string junk)
    {
        var target = new AppSettings { Theme = AppTheme.Light };
        Assert.NotNull(SettingsSync.Import(junk, target));
        Assert.Equal(AppTheme.Light, target.Theme);
    }

    [Fact]
    public void Backups_keep_the_newest_ten()
    {
        string dir = Directory.CreateTempSubdirectory("od-bk").FullName, file = Path.Combine(dir, "settings.json");
        File.WriteAllText(file, "{}");
        var backups = new SettingsBackups(file);
        for (int i = 0; i < 12; i++)
        {
            File.WriteAllText(Path.Combine(backups.Folder.Length > 0 ? Directory.CreateDirectory(backups.Folder).FullName : dir, $"settings 202601{i + 10:00}-120000 old.json"), "{}");
        }
        Assert.NotNull(backups.Save("before 0.7.1"));
        var list = backups.List();
        Assert.Equal(SettingsBackups.Keep, list.Count);
        Assert.Equal("before 0.7.1", list[0].Reason);
    }
}

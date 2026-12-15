using OrbitDrop.Infrastructure;
using OrbitDrop.Windows.Shell;

namespace OrbitDrop.Tests;

/// <summary>0.9.1, GitHub issue #11: "Sleep in these apps" (Settings › Keys).</summary>
public sealed class SleepAppsTests
{
    [Theory]
    [InlineData(@"C:\Program Files\Adobe\Photoshop.exe", "photoshop")]
    [InlineData("\"C:\\Games\\Elden Ring\\eldenring.EXE\"", "eldenring")]
    [InlineData("Photoshop.exe", "photoshop")]
    [InlineData("  Steam ", "steam")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void The_program_name_is_its_file_name_without_exe_in_lower_case(string? program, string expected) =>
        Assert.Equal(expected, SleepApp.ProcessNameOf(program));

    [Fact]
    public void Clean_keeps_one_entry_per_program_and_never_orbitdrop()
    {
        var clean = SleepApp.Clean(
        [
            new SleepApp { Process = "Photoshop.exe", Name = " Adobe Photoshop " },
            new SleepApp { Process = "photoshop", Name = "Again", WhileOpen = true },
            new SleepApp { Process = "OrbitDrop" },
            new SleepApp { Process = "  " },
            null!,
            new SleepApp { Process = "steam" },
        ]);
        Assert.Equal(["photoshop", "steam"], clean.Select(a => a.Process));
        Assert.Equal("Adobe Photoshop", clean[0].Name);
        Assert.False(clean[0].WhileOpen); // the first one wins
        Assert.Equal("steam", clean[1].Name); // no name: the program's
    }

    [Fact]
    public void Clean_keeps_the_list_short()
    {
        var many = Enumerable.Range(0, 100).Select(i => new SleepApp { Process = $"app{i}" }).ToArray();
        Assert.Equal(SleepApp.MaxApps, SleepApp.Clean(many).Length);
        Assert.Empty(SleepApp.Clean(null));
    }

    [Fact]
    public void Settings_copy_the_list_rather_than_share_it_and_tidy_it()
    {
        var s = new AppSettings { SleepApps = [new SleepApp { Process = "Game.exe", Name = "Game" }, new SleepApp { Process = "game" }] };
        s.Normalize();
        Assert.Single(s.SleepApps);
        Assert.Equal("game", s.SleepApps[0].Process);

        var copy = s.Clone();
        copy.SleepApps[0].WhileOpen = true;
        Assert.False(s.SleepApps[0].WhileOpen);
        Assert.Empty(new AppSettings().SleepApps);
    }

    [Fact]
    public void The_list_moves_to_another_pc_with_the_other_settings()
    {
        var s = new AppSettings { SleepApps = [new SleepApp { Process = "eldenring", Name = "ELDEN RING", WhileOpen = true }] };
        var target = new AppSettings();
        Assert.Null(SettingsSync.Import(SettingsSync.Export(s), target));
        var app = Assert.Single(target.SleepApps);
        Assert.Equal(("eldenring", "ELDEN RING", true), (app.Process, app.Name, app.WhileOpen));
    }

    private static readonly SleepRule[] Rules =
    [
        new("photoshop", false, "Photoshop"),
        new("eldenring", true, "ELDEN RING"),
    ];

    [Fact]
    public void Asleep_while_a_chosen_app_is_in_front()
    {
        Assert.Equal("Photoshop", AppSleep.Decide(Rules, "photoshop", _ => false));
        Assert.Equal("Photoshop", AppSleep.Decide(Rules, "PhotoShop", _ => false)); // any case
        Assert.Equal("ELDEN RING", AppSleep.Decide(Rules, "eldenring", _ => false)); // "while it's open" covers in front too
    }

    [Fact]
    public void An_app_set_to_while_in_front_doesnt_count_in_the_background()
    {
        Assert.Null(AppSleep.Decide(Rules, "notepad", p => p == "photoshop"));
        Assert.Null(AppSleep.Decide(Rules, null, p => p == "photoshop"));
    }

    [Fact]
    public void An_app_set_to_while_open_counts_whatever_is_in_front()
    {
        Assert.Equal("ELDEN RING", AppSleep.Decide(Rules, "notepad", p => p == "eldenring"));
        Assert.Equal("ELDEN RING", AppSleep.Decide(Rules, null, p => p == "eldenring"));
        Assert.Null(AppSleep.Decide(Rules, "notepad", _ => false));
        Assert.Null(AppSleep.Decide([], "photoshop", _ => true));
    }

    [Fact]
    public void The_app_in_front_wins_over_one_that_is_merely_open() =>
        Assert.Equal("Photoshop", AppSleep.Decide(Rules, "photoshop", _ => true));
}

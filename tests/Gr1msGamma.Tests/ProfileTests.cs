using Gr1msGamma.Core.Effects;
using Gr1msGamma.Core.Profiles;

namespace Gr1msGamma.Tests;

public class ProfileTests
{
    private static AppSettings TwoGames(out AppProfile cs2, out AppProfile apex)
    {
        var s = new AppSettings();
        cs2 = AppProfile.ForApp("Counter-Strike 2", "cs2.exe", null);
        apex = AppProfile.ForApp("Apex", "r5apex.exe", null);
        s.Profiles.AddRange([cs2, apex]);
        return s;
    }

    [Fact]
    public void Foreground_app_profile_wins_and_matching_ignores_case()
    {
        var s = TwoGames(out var cs2, out _);
        Assert.Same(cs2, s.Resolve("CS2.EXE", _ => false));
        Assert.Same(s.Desktop, s.Resolve("notepad.exe", _ => false));
        Assert.Same(s.Desktop, s.Resolve(null, _ => false));
    }

    [Fact]
    public void Launcher_profile_matches_the_unreal_game_it_starts()
    {
        var s = new AppSettings();
        var dbd = AppProfile.ForApp("Dead by Daylight", "DeadByDaylight.exe", null);
        s.Profiles.Add(dbd);
        Assert.Same(dbd, s.Resolve("DeadByDaylight-Win64-Shipping.exe", _ => false));
        Assert.Same(dbd, s.Resolve("deadbydaylight-wingdk-shipping.exe", _ => false));
        Assert.Same(s.Desktop, s.Resolve("DeadByDaylightTools.exe", _ => false));
        Assert.Same(s.Desktop, s.Resolve("DeadByDaylight-Win64-Test.exe", _ => false));

        // A profile for exactly that exe wins over its launcher's.
        var shipping = AppProfile.ForApp("DBD shipping", "DeadByDaylight-Win64-Shipping.exe", null);
        s.Profiles.Add(shipping);
        Assert.Same(shipping, s.Resolve("DeadByDaylight-Win64-Shipping.exe", _ => false));
        Assert.Same(dbd, s.Resolve("DeadByDaylight.exe", _ => false));
    }

    [Fact]
    public void Disabled_profile_is_ignored()
    {
        var s = TwoGames(out var cs2, out _);
        cs2.Enabled = false;
        Assert.Same(s.Desktop, s.Resolve("cs2.exe", exe => exe == "cs2.exe"));
    }

    [Fact]
    public void Background_game_keeps_its_profile_only_when_asked()
    {
        var s = TwoGames(out _, out var apex);
        Assert.True(s.KeepWhileInBackground); // the default
        s.KeepWhileInBackground = false;
        Assert.Same(s.Desktop, s.Resolve("discord.exe", exe => exe == "r5apex.exe"));
        s.KeepWhileInBackground = true;
        Assert.Same(apex, s.Resolve("discord.exe", exe => exe == "r5apex.exe"));
        Assert.Same(s.Desktop, s.Resolve("discord.exe", _ => false));
    }

    [Theory]
    [InlineData(1, false, true)] // a 1.x file: moved to keeping the preset while the game is open
    [InlineData(2, false, false)] // switched off since: stays off
    public void Old_files_keep_a_games_preset_while_it_runs(int fileVersion, bool saved, bool expected)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, $"{{\"fileVersion\": {fileVersion}, \"keepWhileInBackground\": {saved.ToString().ToLowerInvariant()}}}");
        try
        {
            var loaded = new SettingsStore(path).Load(out _);
            Assert.Equal(expected, loaded.KeepWhileInBackground);
            Assert.Equal(2, loaded.FileVersion);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Cycling_wraps_both_ways()
    {
        var p = AppProfile.ForApp("Game", "game.exe", null);
        p.Presets.AddRange(Preset.Premade());
        var n = p.Presets.Count;
        p.ActivePreset = n - 1;
        Assert.Same(p.Presets[0], p.Cycle(+1));
        Assert.Same(p.Presets[n - 1], p.Cycle(-1));
        p.ActivePreset = 99; // out of range in a hand-edited file
        p.Cycle(+1);
        Assert.Equal(0, p.ActivePreset);
    }

    [Fact]
    public void New_game_profile_starts_blank()
    {
        var p = AppProfile.ForApp("Game", "game.exe", null);
        Assert.Single(p.Presets);
        Assert.True(p.Active.Color.IsNeutral);
    }

    [Fact]
    public void Premade_presets_are_fresh_copies()
    {
        Preset.Premade()[0].Name = "changed";
        Assert.Equal("Shadow boost", Preset.Premade()[0].Name);
        Assert.All(Preset.Premade(), p => Assert.Equal(p.Color, p.Color.Clamped()));
    }

    [Fact]
    public void Normalize_repairs_bad_files()
    {
        var s = new AppSettings
        {
            Profiles =
            [
                new AppProfile { ExeName = "game.exe", Presets = [], ActivePreset = 5 },
                new AppProfile { ExeName = "GAME.exe" }, // duplicate
                new AppProfile { ExeName = "  " },       // no exe
                new AppProfile { ExeName = "other.exe", Presets = [new Preset { Name = " ", Color = new ColorSettings { Gamma = 9 } }] },
            ],
        };
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            new SettingsStore(path).Save(s);
            var loaded = new SettingsStore(path).Load(out var problem);
            Assert.Null(problem);
            Assert.Equal(2, loaded.Profiles.Count);
            Assert.Single(loaded.Profiles[0].Presets);
            Assert.Equal(0, loaded.Profiles[0].ActivePreset);
            Assert.Equal("game", loaded.Profiles[0].Name);
            Assert.Equal(3, loaded.Profiles[1].Presets[0].Color.Gamma);
            Assert.Equal("Preset", loaded.Profiles[1].Presets[0].Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Settings_round_trip()
    {
        var s = TwoGames(out var cs2, out _);
        cs2.Presets.AddRange(Preset.Premade());
        cs2.ActivePreset = 2;
        cs2.Presets[2].Color = new ColorSettings { Vibrance = 142, Gamma = 1.25 };
        s.NextPresetHotkey = "Ctrl+Shift+F5";
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            new SettingsStore(path).Save(s);
            var loaded = new SettingsStore(path).Load(out _);
            var back = loaded.FindByExe("cs2.exe")!;
            Assert.Equal(2, back.ActivePreset);
            Assert.Equal(cs2.Presets[2].Color, back.Presets[2].Color);
            Assert.Equal("Ctrl+Shift+F5", loaded.NextPresetHotkey);
            Assert.Equal(s.Desktop.Presets.Count, loaded.Desktop.Presets.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Unreadable_file_is_kept_and_defaults_are_used()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, "{ not json");
        try
        {
            var loaded = new SettingsStore(path).Load(out var problem);
            Assert.NotNull(problem);
            Assert.Empty(loaded.Profiles);
            Assert.True(File.Exists(path + ".bad"));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bad");
        }
    }

}

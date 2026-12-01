using Blastzone.Engine.Data;
using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Data;

/// <summary>
/// Hot reload of settings.json and the Stage (development builds). Settings swap in between Ticks and leave
/// State untouched; a Stage change restarts the Match (done by the game loop). Both changes make the Match
/// unrecordable (ADR 0010).
/// </summary>
public sealed class SettingsStageReloadTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "blastzone-reload-" + Guid.NewGuid().ToString("N"));
    static readonly string Shipped = Path.Combine(AppContext.BaseDirectory, "GameData");
    static readonly string[] CharacterFiles = ["Characters/kestrel.json", "Characters/bastion.json"];
    const string StageFile = "Stages/proving-grounds.json";

    public SettingsStageReloadTests()
    {
        foreach (var file in Directory.GetFiles(Shipped, "*.json", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_folder, Path.GetRelativePath(Shipped, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    string PathOf(string relative) => Path.Combine(_folder, relative);
    void Edit(string relative, string from, string to)
    {
        var text = File.ReadAllText(PathOf(relative));
        Assert.Contains(from, text);
        File.WriteAllText(PathOf(relative), text.Replace(from, to));
    }

    [Fact]
    public void Replacing_settings_mid_match_changes_behaviour_from_the_next_tick()
    {
        // With the stick at 60, the default walk threshold picks the tilt; a threshold above 60 picks the jab.
        var s = new Scenario(null, Fast, Fast);
        s.PlaceOnGround(0, MainPlatform, F(0), 1).PlaceOnGround(1, MainPlatform, F(40), -1);

        s.Match.ReplaceSettings(Settings with { Stick = Settings.Stick with { WalkThreshold = 100 } });
        s.Hold(In.Stick(60, 0, InputButtons.Attack));

        Assert.Equal((int)MoveSlot.Jab, s[0].Move);
    }

    [Fact]
    public void Replacing_settings_leaves_state_untouched()
    {
        var s = new Scenario(null, Fast, Fast);
        s.PlaceOnGround(0, MainPlatform, F(3), 1).PlaceOnGround(1, MainPlatform, F(20), -1);
        s.Hold(In.Right, 5);
        var hash = s.Match.State.ComputeHash();

        s.Match.ReplaceSettings(Settings with { ContentHash = 5 });

        Assert.Equal(hash, s.Match.State.ComputeHash());
    }

    [Fact]
    public void Settings_that_change_the_character_capacity_are_rejected()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Fast]);

        Assert.Throws<ArgumentException>(() => match.ReplaceSettings(Settings with { MaxCharacters = Settings.MaxCharacters + 1 }));
    }

    [Fact]
    public void The_data_hash_covers_settings_and_stage()
    {
        var a = new Match(Settings with { ContentHash = 1 }, TestData.Stage with { ContentHash = 1 }, [Fast, Fast]);
        var b = new Match(Settings with { ContentHash = 2 }, TestData.Stage with { ContentHash = 1 }, [Fast, Fast]);
        var c = new Match(Settings with { ContentHash = 1 }, TestData.Stage with { ContentHash = 2 }, [Fast, Fast]);

        Assert.NotEqual(a.DataHash, b.DataHash);
        Assert.NotEqual(a.DataHash, c.DataHash);
    }

    [Fact]
    public void Different_settings_make_the_match_unrecordable()
    {
        var match = new Match(Settings with { ContentHash = 1 }, TestData.Stage, [Fast, Fast]);

        match.ReplaceSettings(Settings with { ContentHash = 2 });

        Assert.False(match.Recordable);
    }

    [Fact]
    public void A_match_restarted_by_a_stage_reload_can_be_marked_unrecordable()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Fast]);

        match.MarkUnrecordable();

        Assert.False(match.Recordable);
    }

    [Fact]
    public void The_loader_hashes_settings_and_stage_bytes()
    {
        var before = GameDataLoader.LoadFolder(_folder, StageFile, CharacterFiles);
        Edit("settings.json", "\"walkThreshold\": 24", "\"walkThreshold\": 30");
        Edit(StageFile, "\"name\"", " \"name\"");

        var after = GameDataLoader.LoadFolder(_folder, StageFile, CharacterFiles);

        Assert.NotEqual(0UL, before.Settings.ContentHash);
        Assert.NotEqual(before.Settings.ContentHash, after.Settings.ContentHash);
        Assert.NotEqual(before.Stage.ContentHash, after.Stage.ContentHash);
        Assert.Equal(30, after.Settings.Stick.WalkThreshold);
    }

    [Fact]
    public void The_reloader_returns_settings_stage_and_characters()
    {
        var reloader = new GameDataReloader(_folder, StageFile, CharacterFiles);
        Edit("settings.json", "\"walkThreshold\": 24", "\"walkThreshold\": 30");

        var result = reloader.Reload();

        Assert.Null(result.Error);
        Assert.Equal(30, result.Data!.Settings.Stick.WalkThreshold);
        Assert.Equal(2, result.Data.Characters.Length);
    }

    [Fact]
    public void A_broken_settings_file_is_reported_and_yields_no_data()
    {
        var reloader = new GameDataReloader(_folder, StageFile, CharacterFiles);
        Edit("settings.json", "\"walkThreshold\"", "\"walkThreshhold\"");

        var result = reloader.Reload();

        Assert.Null(result.Data);
        Assert.Contains("settings.json", result.Error);
    }

    [Fact]
    public void A_broken_stage_file_is_reported_and_yields_no_data()
    {
        var reloader = new GameDataReloader(_folder, StageFile, CharacterFiles);
        File.WriteAllText(PathOf(StageFile), "{ \"name\": ");

        var result = reloader.Reload();

        Assert.Null(result.Data);
        Assert.NotNull(result.Error);
    }
}

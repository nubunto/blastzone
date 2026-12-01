using Blastzone.Engine.Data;
using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Data;

/// <summary>Editing Move Definitions while the game runs (development builds): reparse, validate, swap or keep.</summary>
public sealed class HotReloadTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "blastzone-reload-" + Guid.NewGuid().ToString("N"));
    static readonly string Shipped = Path.Combine(AppContext.BaseDirectory, "GameData");
    static readonly string[] CharacterFiles = ["Characters/kestrel.json", "Characters/bastion.json"];

    public HotReloadTests()
    {
        foreach (var file in Directory.GetFiles(Shipped, "*.json", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_folder, Path.GetRelativePath(Shipped, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    string Jab => Path.Combine(_folder, "Moves/kestrel-jab.json");

    [Fact]
    public void Swapping_characters_mid_match_changes_the_next_move_and_the_data_hash()
    {
        var s = new Scenario(null, Fast, Fast);
        s.PlaceOnGround(0, MainPlatform, F(0), 1).PlaceOnGround(1, MainPlatform, F(12), -1);
        var before = s.Match.DataHash;
        var stronger = Fast with { Moves = Moves with { Jab = Moves.Jab with { ContentHash = 99, Hitboxes = [Moves.Jab.Hitboxes[0] with { Damage = F(7) }] } } };

        s.Match.ReplaceCharacters([stronger, Fast]);
        s.Hold(In.Attack).Hold(In.Neutral, 3);

        Assert.Equal(F(7), s[1].Damage);
        Assert.NotEqual(before, s.Match.DataHash);
    }

    [Fact]
    public void Replacing_characters_must_keep_the_player_count()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Fast]);

        Assert.Throws<ArgumentException>(() => match.ReplaceCharacters([Fast]));
    }

    [Fact]
    public void A_valid_edit_reloads_the_characters_with_the_new_move()
    {
        var reloader = new GameDataReloader(_folder, "Stages/proving-grounds.json", CharacterFiles);
        File.WriteAllText(Jab, File.ReadAllText(Jab).Replace("\"damage\": 3,", "\"damage\": 4,"));

        var result = reloader.Reload();

        Assert.Null(result.Error);
        Assert.Equal(Simulation.Numerics.Fixed.FromInt(4), result.Data!.Characters[0].Moves.Jab.Hitboxes[0].Damage);
    }

    [Fact]
    public void A_broken_edit_is_reported_and_yields_no_characters()
    {
        var reloader = new GameDataReloader(_folder, "Stages/proving-grounds.json", CharacterFiles);
        File.WriteAllText(Jab, File.ReadAllText(Jab).Replace("\"damage\": 3,", "\"damge\": 3,"));

        var result = reloader.Reload();

        Assert.Null(result.Data);
        Assert.Contains("kestrel-jab.json", result.Error);
    }

    [Fact]
    public void Malformed_json_is_reported_too()
    {
        var reloader = new GameDataReloader(_folder, "Stages/proving-grounds.json", CharacterFiles);
        File.WriteAllText(Jab, "{ \"name\": ");

        var result = reloader.Reload();

        Assert.Null(result.Data);
        Assert.NotNull(result.Error);
    }
}

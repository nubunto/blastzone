using System.Text;
using Blastzone.Engine.Data;
using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Data;

public class MoveDefinitionLoaderTests
{
    static string GameData(string relative) => Path.Combine(AppContext.BaseDirectory, "GameData", relative);
    static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    const string Jab = """
        {
          // A test jab: two Hit Groups, a capsule then a circle.
          "name": "Test Jab",
          "kind": "grounded",
          "startupTicks": 3, "activeTicks": 2, "recoveryTicks": 10,
          "hitboxes": [
            { "hitGroup": 0, "activeFrom": 3, "activeTo": 4, "x1": 4, "y1": 10, "x2": 9, "y2": 10, "radius": 2.5,
              "damage": 3, "baseKnockback": 8, "knockbackGrowth": 40, "angle": 45, "hitlagMultiplier": 1 },
            { "hitGroup": 1, "activeFrom": 4, "activeTo": 4, "x1": 11, "y1": 10, "x2": 11, "y2": 10, "radius": 1.5,
              "damage": 1.5, "baseKnockback": 0, "knockbackGrowth": 100, "angle": 30, "hitlagMultiplier": 0.5 }
          ]
        }
        """;

    const string Aerial = """
        {
          "name": "Test Air",
          "kind": "aerial",
          "startupTicks": 4, "activeTicks": 6, "recoveryTicks": 12, "landingLagTicks": 9,
          "hitboxes": [
            { "hitGroup": 0, "activeFrom": 4, "activeTo": 9, "x1": 0, "y1": 8, "x2": 0, "y2": 8, "radius": 7,
              "damage": 8, "baseKnockback": 20, "knockbackGrowth": 90, "angle": 40, "hitlagMultiplier": 1 }
          ]
        }
        """;

    [Fact]
    public void A_move_definition_loads_its_frame_data_and_hitboxes_as_exact_fixed_point()
    {
        var move = GameDataLoader.LoadMove(Bytes(Jab), "jab.json");

        Assert.Equal("Test Jab", move.Name);
        Assert.False(move.Aerial);
        Assert.Equal((3, 2, 10, 0), (move.StartupTicks, move.ActiveTicks, move.RecoveryTicks, move.LandingLagTicks));
        Assert.Equal(15, move.TotalTicks);
        Assert.Equal(2, move.Hitboxes.Length);
        Assert.Equal(new HitboxDefinition(0, 3, 4, new Capsule(F(4), F(10), F(9), F(10), F("2.5")),
            F(3), F(8), F(40), F(45), F(1)), move.Hitboxes[0]);
        Assert.Equal(F("1.5"), move.Hitboxes[1].Damage);
        Assert.Equal(F("0.5"), move.Hitboxes[1].HitlagMultiplier);
        Assert.Equal(1, move.MaxHitGroup);
    }

    [Fact]
    public void An_aerial_has_landing_lag()
    {
        var move = GameDataLoader.LoadMove(Bytes(Aerial), "air.json");

        Assert.True(move.Aerial);
        Assert.Equal(9, move.LandingLagTicks);
    }

    [Theory]
    [InlineData("\"recoveryTicks\": 10,", "\"recoveryTicks\": 10, \"recoveryTicsk\": 1,", "recoveryTicsk")]
    [InlineData("\"radius\": 2.5,", "\"radius\": 2.5, \"radiuss\": 1,", "hitboxes[0].radiuss")]
    [InlineData("\"kind\": \"grounded\",", "\"kind\": \"grounded\", \"landingLagTicks\": 3,", "landingLagTicks")]
    public void Unknown_keys_are_errors(string from, string to, string expected)
    {
        var error = Assert.Throws<GameDataException>(() => GameDataLoader.LoadMove(Bytes(Jab.Replace(from, to)), "jab.json"));

        Assert.Contains("jab.json", error.Message);
        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData("\"damage\": 3,", "", "hitboxes[0].damage")]
    [InlineData("\"activeTicks\": 2,", "", "activeTicks")]
    public void Missing_keys_are_errors(string from, string to, string expected)
    {
        var error = Assert.Throws<GameDataException>(() => GameDataLoader.LoadMove(Bytes(Jab.Replace(from, to)), "jab.json"));

        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void An_aerial_without_landing_lag_is_an_error()
    {
        var error = Assert.Throws<GameDataException>(() =>
            GameDataLoader.LoadMove(Bytes(Aerial.Replace(" \"landingLagTicks\": 9,", "")), "air.json"));

        Assert.Contains("landingLagTicks", error.Message);
    }

    [Theory]
    [InlineData("\"activeFrom\": 3, \"activeTo\": 4", "\"activeFrom\": 2, \"activeTo\": 4")] // starts during startup
    [InlineData("\"activeFrom\": 3, \"activeTo\": 4", "\"activeFrom\": 3, \"activeTo\": 5")] // runs into recovery
    [InlineData("\"activeFrom\": 3, \"activeTo\": 4", "\"activeFrom\": 4, \"activeTo\": 3")] // backwards
    public void A_hitbox_must_be_active_inside_the_moves_active_window(string from, string to)
    {
        var error = Assert.Throws<GameDataException>(() => GameDataLoader.LoadMove(Bytes(Jab.Replace(from, to)), "jab.json"));

        Assert.Contains("hitboxes[0]", error.Message);
        Assert.Contains("active window", error.Message);
    }

    [Theory]
    [InlineData("\"kind\": \"grounded\"", "\"kind\": \"smash\"", "kind")]
    [InlineData("\"activeTicks\": 2", "\"activeTicks\": 0", "activeTicks")]
    [InlineData("\"startupTicks\": 3", "\"startupTicks\": -1", "startupTicks")]
    [InlineData("\"hitGroup\": 1", "\"hitGroup\": -1", "hitGroup")]
    [InlineData("\"radius\": 1.5", "\"radius\": 0", "radius")]
    [InlineData("\"damage\": 1.5", "\"damage\": -1", "damage")]
    public void Out_of_range_values_are_errors(string from, string to, string expected)
    {
        var error = Assert.Throws<GameDataException>(() => GameDataLoader.LoadMove(Bytes(Jab.Replace(from, to)), "jab.json"));

        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void The_content_hash_is_stable_and_changes_with_any_edit()
    {
        var a = GameDataLoader.LoadMove(Bytes(Jab), "jab.json");
        var b = GameDataLoader.LoadMove(Bytes(Jab), "other-name.json");
        var edited = GameDataLoader.LoadMove(Bytes(Jab.Replace("\"damage\": 3,", "\"damage\": 4,")), "jab.json");

        Assert.Equal(a.ContentHash, b.ContentHash);
        Assert.NotEqual(a.ContentHash, edited.ContentHash);
        Assert.Equal(GameDataLoader.ContentHash(Bytes(Jab)), a.ContentHash);
        Assert.Equal(0xcbf29ce484222325UL, GameDataLoader.ContentHash([])); // 64-bit FNV-1a offset basis
    }

    [Fact]
    public void A_move_set_slot_must_hold_the_right_kind_of_move()
    {
        var character = File.ReadAllText(GameData("Characters/kestrel.json"));
        var error = Assert.Throws<GameDataException>(() => GameDataLoader.LoadCharacter(Bytes(character), "kestrel.json",
            path => GameDataLoader.LoadMove(Bytes(path.EndsWith("aerial.json") ? Jab : Jab), path)));

        Assert.Contains("moves.aerial", error.Message);
        Assert.Contains("aerial", error.Message);
    }

    [Fact]
    public void Every_shipped_character_has_a_jab_a_tilt_and_an_aerial()
    {
        foreach (var file in new[] { "Characters/kestrel.json", "Characters/bastion.json" })
        {
            var c = GameDataLoaderTests.LoadShipped(file);
            Assert.False(c.Moves.Jab.Aerial);
            Assert.False(c.Moves.Tilt.Aerial);
            Assert.True(c.Moves.Aerial.Aerial);
            Assert.True(c.Moves.Aerial.LandingLagTicks > 0);
            Assert.All([c.Moves.Jab, c.Moves.Tilt, c.Moves.Aerial], m => Assert.NotEmpty(m.Hitboxes));
        }
    }
}

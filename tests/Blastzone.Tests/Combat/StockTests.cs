using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>Knockouts, Stocks, the Respawn Platform and the end of the Match.</summary>
public class StockTests
{
    static readonly StockSettings Stocks = Settings.Stocks;

    static Scenario TwoPlayers(MatchSettings? settings = null) => new(settings, Fast, Fast);

    static Scenario KnockOutPlayer1(MatchSettings? settings = null)
    {
        var s = TwoPlayers(settings).PlaceInAir(0, F(-219), F(40));
        s[0].VelocityX = F(-2);
        s[0].Damage = F(80);
        s.Hold(In.Left);
        return s;
    }

    [Fact]
    public void Every_player_starts_with_the_stock_count_setting()
    {
        var s = TwoPlayers(Settings with { Stocks = Stocks with { Stocks = 3 } });

        Assert.Equal((3, 3), (s[0].Stocks, s[1].Stocks));
    }

    [Fact]
    public void Crossing_a_blast_zone_is_a_knockout_that_costs_a_stock_and_resets_damage()
    {
        var s = KnockOutPlayer1();

        Assert.Equal(CharacterAction.KnockedOut, s.ActionOf(0));
        Assert.Equal(Stocks.Stocks - 1, s[0].Stocks);
        Assert.Equal(Fixed.Zero, s[0].Damage);
        Assert.Contains(new SimulationEvent(0, SimulationEventKind.Knockout, 0, -1, F(Stocks.Stocks - 1)), s.Match.Events.ToArray());
    }

    [Fact]
    public void After_the_respawn_delay_the_character_appears_on_its_respawn_platform_with_intangibility()
    {
        var s = KnockOutPlayer1();
        s.Hold(In.Neutral, Stocks.RespawnDelayTicks - 1);
        Assert.Equal(CharacterAction.KnockedOut, s.ActionOf(0));

        s.Hold(In.Neutral);
        Assert.Equal(CharacterAction.RespawnPlatform, s.ActionOf(0));
        var respawn = s.Match.Stage.Respawns[0];
        Assert.Equal((respawn.X, respawn.Y, respawn.Facing), (s[0].PositionX, s[0].PositionY, s[0].Facing));
        Assert.Equal(Stocks.RespawnIntangibilityTicks, s[0].IntangibleTicks);
        Assert.Contains(s.Match.Events.ToArray(), e => e.Kind == SimulationEventKind.Respawn && e.Character == 0);
    }

    [Fact]
    public void The_respawn_platform_holds_the_character_until_its_timer_runs_out()
    {
        var s = KnockOutPlayer1();
        s.Hold(In.Neutral, Stocks.RespawnDelayTicks);
        var y = s[0].PositionY;

        s.Hold(In.Neutral, Stocks.RespawnPlatformTicks - 1);
        Assert.Equal(CharacterAction.RespawnPlatform, s.ActionOf(0));
        Assert.Equal(y, s[0].PositionY);

        s.Hold(In.Neutral);
        Assert.Equal(CharacterAction.Airborne, s.ActionOf(0));
    }

    [Fact]
    public void Any_input_drops_the_character_off_the_respawn_platform()
    {
        var s = KnockOutPlayer1();
        s.Hold(In.Neutral, Stocks.RespawnDelayTicks + 10);

        s.Hold(In.Right);

        Assert.Equal(CharacterAction.Airborne, s.ActionOf(0));
        Assert.True(s[0].VelocityX > Fixed.Zero);
    }

    [Fact]
    public void Knocked_out_characters_are_not_moved_or_hit()
    {
        var s = KnockOutPlayer1();
        var (x, y) = (s[0].PositionX, s[0].PositionY);

        s.Hold(In.Right, 10);

        Assert.Equal((x, y), (s[0].PositionX, s[0].PositionY));
        Assert.Equal(CharacterAction.KnockedOut, s.ActionOf(0));
    }

    [Fact]
    public void Losing_the_last_stock_eliminates_the_player_and_ends_the_match_with_the_winner()
    {
        var s = KnockOutPlayer1(Settings with { Stocks = Stocks with { Stocks = 1 } });

        Assert.Equal(CharacterAction.Eliminated, s.ActionOf(0));
        Assert.Equal(0, s[0].Stocks);
        Assert.Equal(2, s.Match.State.Header.Result); // seat 1 + 1
        Assert.Contains(new SimulationEvent(0, SimulationEventKind.MatchEnd, 1, -1, Fixed.Zero), s.Match.Events.ToArray());
    }

    [Fact]
    public void After_the_match_ends_nothing_moves()
    {
        var s = KnockOutPlayer1(Settings with { Stocks = Stocks with { Stocks = 1 } });
        var x = s[1].PositionX;

        s.HoldFor(1, In.Right, 30);

        Assert.Equal(x, s[1].PositionX);
        Assert.Empty(s.Match.Events.ToArray());
    }

    [Fact]
    public void Both_last_stocks_lost_on_the_same_tick_is_a_draw()
    {
        var s = TwoPlayers(Settings with { Stocks = Stocks with { Stocks = 1 } });
        s.PlaceInAir(0, F(-221), F(40)).PlaceInAir(1, F(221), F(40));

        s.Step(In.Neutral, In.Neutral);

        Assert.Equal(-1, s.Match.State.Header.Result);
        Assert.Contains(new SimulationEvent(0, SimulationEventKind.MatchEnd, -1, -1, Fixed.Zero), s.Match.Events.ToArray());
    }

    [Fact]
    public void A_single_player_match_runs_until_that_player_is_out_of_stocks()
    {
        var s = Scenario.Of(Fast);
        s.Hold(In.Neutral, 10);

        Assert.Equal(0, s.Match.State.Header.Result);
    }
}

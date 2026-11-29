using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>Starting moves: jab, tilt and aerial selection, the Buffer Window and Landing Lag.</summary>
public class AttackTests
{
    [Fact]
    public void Attack_with_a_neutral_stick_on_the_ground_is_a_jab()
    {
        var s = Scenario.Of(Fast);

        s.Hold(In.Attack);

        Assert.Equal(CharacterAction.Attack, s.ActionOf(0));
        Assert.Equal((int)MoveSlot.Jab, s[0].Move);
    }

    [Fact]
    public void Attack_with_the_stick_past_the_walk_threshold_is_a_tilt_facing_the_stick()
    {
        var s = Scenario.Of(Fast);

        s.Hold(In.Stick(-30, 0, InputButtons.Attack));

        Assert.Equal(CharacterAction.Attack, s.ActionOf(0));
        Assert.Equal((int)MoveSlot.Tilt, s[0].Move);
        Assert.Equal(-1, s[0].Facing);
    }

    [Fact]
    public void Attack_in_the_air_is_the_aerial_whatever_the_stick()
    {
        var s = Scenario.Of(Fast).PlaceInAir(0, F(0), F(80));

        s.Hold(In.Stick(127, -127, InputButtons.Attack));

        Assert.Equal(CharacterAction.AerialAttack, s.ActionOf(0));
        Assert.Equal((int)MoveSlot.Aerial, s[0].Move);
    }

    [Fact]
    public void A_grounded_move_ends_after_its_total_ticks()
    {
        var s = Scenario.Of(Fast);
        var total = Moves.Jab.TotalTicks; // 15

        s.Hold(In.Attack).Hold(In.Neutral, total - 1);
        Assert.Equal(CharacterAction.Attack, s.ActionOf(0));

        s.Hold(In.Neutral);
        Assert.Equal(CharacterAction.Idle, s.ActionOf(0));
    }

    [Fact]
    public void An_attack_pressed_during_landing_lag_is_buffered_and_starts_when_actionable()
    {
        var s = Scenario.Of(Fast).PlaceInAir(0, F(0), F("0.2"));
        s.Hold(In.Neutral, 2);
        Assert.Equal(CharacterAction.Landing, s.ActionOf(0));

        s.Hold(In.Attack).Hold(In.Neutral, Fast.LandingTicks);

        Assert.Equal(CharacterAction.Attack, s.ActionOf(0));
    }

    [Fact]
    public void An_attack_press_outside_the_buffer_window_is_dropped()
    {
        var s = Scenario.Of(Fast);
        s.Hold(In.Attack).Hold(In.Neutral, 2); // in the jab, 12 Ticks of it left
        s.Hold(In.Attack).Hold(In.Neutral, 13); // pressed 12 Ticks early: past the 6-Tick Buffer Window

        Assert.Equal(CharacterAction.Idle, s.ActionOf(0));
    }

    [Fact]
    public void Landing_during_an_aerial_applies_its_landing_lag()
    {
        var s = Scenario.Of(Fast).PlaceInAir(0, F(0), F(3));

        s.Hold(In.Attack);
        s.RunUntil(x => x.ActionOf(0) != CharacterAction.AerialAttack, maxTicks: 30);

        Assert.Equal(CharacterAction.Landing, s.ActionOf(0));
        Assert.Equal(Moves.Aerial.LandingLagTicks, s[0].ActionDuration);
    }

    [Fact]
    public void An_aerial_that_ends_in_the_air_returns_to_airborne()
    {
        var s = Scenario.Of(Fast).PlaceInAir(0, F(0), F(150));

        s.Hold(In.Attack).Hold(In.Neutral, Moves.Aerial.TotalTicks);

        Assert.Equal(CharacterAction.Airborne, s.ActionOf(0));
    }
}

using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>Hit detection and resolution: damage, Hitlag, Hitstun, knockback, Hit Groups, Intangibility.</summary>
public class HitTests
{
    const int Main = MainPlatform;

    /// <summary>Player 1 at x 0 facing right, Player 2 at <paramref name="gap"/> facing left, both standing.</summary>
    static Scenario Duel(CharacterAttributes? p1 = null, CharacterAttributes? p2 = null, int gap = 12, MatchSettings? settings = null)
    {
        var s = new Scenario(settings, p1 ?? Fast, p2 ?? Fast);
        s.PlaceOnGround(0, Main, F(0), 1).PlaceOnGround(1, Main, F(gap), -1);
        return s;
    }

    static Fixed Abs(Fixed f) => f < Fixed.Zero ? -f : f;

    [Fact]
    public void Knockback_follows_the_standard_formula_with_p_after_damage()
    {
        // p = 5 (0% + 5 damage), d = 5, w = 75, g = 50, b = 10:
        // ((((5/10 + 5*5/20) * 200/175) * 1.4 + 18) * 50/100) + 10 = 20.4
        var kb = Match.Knockback(CombatDefaults, percentAfter: F(5), damage: F(5), weight: F(75), growth: F(50), baseKnockback: F(10));

        Assert.True(Abs(kb - F("20.4")) < F("0.0001"), $"knockback {kb}");
    }

    [Fact]
    public void A_jab_hits_on_its_first_active_tick_and_deals_its_damage()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 2); // move Ticks 0-2: startup
        Assert.Equal(Fixed.Zero, s[1].Damage);

        s.Hold(In.Neutral); // move Tick 3: active
        Assert.Equal(F(5), s[1].Damage);
        Assert.Equal(CharacterAction.Hitstun, s.ActionOf(1));
    }

    [Fact]
    public void A_hitbox_out_of_reach_misses()
    {
        var s = Duel(gap: 20);
        s.Hold(In.Attack).Hold(In.Neutral, 10);

        Assert.Equal(Fixed.Zero, s[1].Damage);
    }

    [Fact]
    public void Hitlag_freezes_attacker_and_target_for_the_same_ticks()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 3);
        // floor((5 / 3 + 3) * 1) = 4
        Assert.Equal(4, s[0].HitlagTicks);
        Assert.Equal(4, s[1].HitlagTicks);
        var (x, y, moveTick) = (s[1].PositionX, s[1].PositionY, s[0].ActionTick);

        s.Hold(In.Neutral, 4);
        Assert.Equal((x, y), (s[1].PositionX, s[1].PositionY));
        Assert.Equal(moveTick, s[0].ActionTick);
        Assert.Equal(0, s[1].HitlagTicks);

        s.Hold(In.Neutral);
        Assert.NotEqual((x, y), (s[1].PositionX, s[1].PositionY));
    }

    [Fact]
    public void Hitlag_is_capped()
    {
        var settings = Settings with { Combat = CombatDefaults with { HitlagMaxTicks = 2 } };
        var s = Duel(settings: settings);
        s.Hold(In.Attack).Hold(In.Neutral, 3);

        Assert.Equal(2, s[1].HitlagTicks);
    }

    [Fact]
    public void Hitstun_lasts_floor_of_knockback_times_the_setting_after_hitlag()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 3).Hold(In.Neutral, 4); // hit, then 4 Ticks of Hitlag

        // knockback 20.4: floor(20.4 * 0.4) = 8 Ticks the target can't act, then it acts on the 9th.
        s.Hold(In.Neutral, 8);
        Assert.True(CharacterActions.IsHitstun(s.ActionOf(1)), $"{s.ActionOf(1)}");
        s.Hold(In.Neutral);
        Assert.False(CharacterActions.IsHitstun(s.ActionOf(1)), $"{s.ActionOf(1)}");
    }

    [Fact]
    public void A_launched_character_moves_along_the_angle_mirrored_by_the_attackers_facing()
    {
        var right = Duel();
        right.Hold(In.Attack).Hold(In.Neutral, 3);
        Assert.True(right[1].KnockbackX > Fixed.Zero && right[1].KnockbackY > Fixed.Zero);
        Assert.True(Abs(right[1].KnockbackX - right[1].KnockbackY) < F("0.001")); // 45 degrees, to lookup-table precision
        // Launch speed = 20.4 * 0.03 = 0.612
        var speed = FixedMath.Sqrt(right[1].KnockbackX * right[1].KnockbackX + right[1].KnockbackY * right[1].KnockbackY);
        Assert.True(Abs(speed - F("0.612")) < F("0.001"), $"speed {speed}");

        var left = Duel(gap: -12);
        left.PlaceOnGround(0, Main, F(0), -1).PlaceOnGround(1, Main, F(-12), 1);
        left.Hold(In.Attack).Hold(In.Neutral, 3);
        Assert.True(left[1].KnockbackX < Fixed.Zero && left[1].KnockbackY > Fixed.Zero);
    }

    [Fact]
    public void A_hit_zeroes_the_targets_own_velocity_and_knockback_decays_every_tick()
    {
        var s = Duel();
        s[1].VelocityX = F(-1);
        s.Hold(In.Attack).Hold(In.Neutral, 3);
        Assert.Equal(Fixed.Zero, s[1].VelocityX);
        var before = s[1].KnockbackX;

        s.Hold(In.Neutral, 5); // 4 Hitlag Ticks, then 1 Tick of flight
        Assert.True(s[1].KnockbackX < before, $"{s[1].KnockbackX} >= {before}");
    }

    [Fact]
    public void Knockback_grows_with_damage_percent_and_shrinks_with_weight()
    {
        Fixed LaunchX(CharacterAttributes target, Fixed percent)
        {
            var s = Duel(p2: target);
            s[1].Damage = percent;
            s.Hold(In.Attack).Hold(In.Neutral, 3);
            return s[1].KnockbackX;
        }

        Assert.True(LaunchX(Fast, F(100)) > LaunchX(Fast, F(0)));
        Assert.True(LaunchX(Heavy, F(100)) < LaunchX(Fast, F(100)));
    }

    [Fact]
    public void A_hit_that_does_not_launch_upward_keeps_a_grounded_target_on_the_ground_sliding()
    {
        var flat = Fast with { Moves = Moves with { Jab = Moves.Jab with { Hitboxes = [Moves.Jab.Hitboxes[0] with { Angle = F(0) }] } } };
        var s = Duel(p1: flat);
        s.Hold(In.Attack).Hold(In.Neutral, 3);

        Assert.Equal(CharacterAction.GroundHitstun, s.ActionOf(1));
        Assert.Equal(Fixed.Zero, s[1].KnockbackY);
        Assert.Equal(Main, s[1].Platform);

        var x = s[1].PositionX;
        s.Hold(In.Neutral, 6);
        Assert.True(s[1].PositionX > x);
        Assert.Equal(Fixed.Zero, s[1].PositionY);
    }

    [Fact]
    public void Landing_during_hitstun_drops_vertical_knockback_and_keeps_hitstun_on_the_ground()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 3).Hold(In.Neutral, 4);
        s.RunUntil(x => x[1].Platform >= 0, maxTicks: 8);

        Assert.Equal(CharacterAction.GroundHitstun, s.ActionOf(1));
        Assert.Equal(Fixed.Zero, s[1].KnockbackY);
        Assert.True(s[1].KnockbackX > Fixed.Zero);
    }

    [Fact]
    public void No_actions_or_drift_during_hitstun()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 3).Hold(In.Neutral, 4);

        s.HoldFor(1, In.Stick(-127, 0, InputButtons.Jump));
        Assert.Equal(CharacterAction.Hitstun, s.ActionOf(1));
        Assert.Equal(Fixed.Zero, s[1].VelocityX);
        Assert.Equal(0, s[1].JumpsUsed);
    }

    [Fact]
    public void A_hit_group_hits_a_target_once_per_move_even_across_its_active_ticks()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 20);

        Assert.Equal(F(5), s[1].Damage); // active on move Ticks 3 and 4, still one hit
    }

    [Fact]
    public void The_first_listed_hitbox_of_a_hit_group_wins_when_several_overlap()
    {
        var s = Duel(gap: 14); // the tilt's 12% tip and 8% body both overlap the target
        s.Hold(In.Stick(60, 0, InputButtons.Attack)).Hold(In.Neutral, 5);

        Assert.Equal(F(12), s[1].Damage);
    }

    [Fact]
    public void An_intangible_target_is_not_hit()
    {
        var s = Duel();
        s[1].IntangibleTicks = 30;
        s.Hold(In.Attack).Hold(In.Neutral, 10);

        Assert.Equal(Fixed.Zero, s[1].Damage);
    }

    [Fact]
    public void A_hit_emits_a_tick_tagged_event()
    {
        var s = Duel();
        s.Hold(In.Attack).Hold(In.Neutral, 3);

        var e = Assert.Single(s.Match.Events.ToArray());
        Assert.Equal(new SimulationEvent(3, SimulationEventKind.Hit, 0, 1, F(5)), e);
    }
}

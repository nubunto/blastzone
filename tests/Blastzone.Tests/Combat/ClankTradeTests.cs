using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>Hitboxes meeting Hitboxes (Clank) and simultaneous hits (Trade).</summary>
public class ClankTradeTests
{
    static PlayerInput Attack => In.Attack;

    static Scenario OnGround(CharacterAttributes p1, CharacterAttributes p2, MatchSettings? settings = null)
    {
        var s = new Scenario(settings, p1, p2);
        s.PlaceOnGround(0, MainPlatform, F(0), 1).PlaceOnGround(1, MainPlatform, F(12), -1);
        return s;
    }

    static Scenario InAir(MatchSettings? settings = null)
    {
        var s = new Scenario(settings, Fast, Fast);
        s.PlaceInAir(0, F(0), F(120)).PlaceInAir(1, F(12), F(120));
        s[1].Facing = -1;
        return s;
    }

    static CharacterAttributes WithJabDamage(int damage) =>
        Fast with { Moves = Moves with { Jab = Moves.Jab with { Hitboxes = [Moves.Jab.Hitboxes[0] with { Damage = F(damage) }] } } };

    [Fact]
    public void Hitboxes_of_similar_damage_clank_cancelling_both_attacks_with_a_rebound()
    {
        var s = OnGround(Fast, Fast);
        s.Step(Attack, Attack).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral);

        Assert.Equal((CharacterAction.Rebound, CharacterAction.Rebound), (s.ActionOf(0), s.ActionOf(1)));
        Assert.Equal((Fixed.Zero, Fixed.Zero), (s[0].Damage, s[1].Damage));
        Assert.Contains(new SimulationEvent(3, SimulationEventKind.Clank, 0, 1, Fixed.Zero), s.Match.Events.ToArray());
    }

    [Fact]
    public void A_rebound_lasts_the_rebound_ticks()
    {
        var s = OnGround(Fast, Fast);
        s.Step(Attack, Attack).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral);
        s.Step(In.Neutral, In.Neutral);
        for (var t = 0; t < CombatDefaults.ClankHitlagTicks + CombatDefaults.ReboundTicks - 1; t++)
            s.Step(In.Neutral, In.Neutral);
        Assert.Equal(CharacterAction.Rebound, s.ActionOf(0));

        s.Step(In.Neutral, In.Neutral);
        Assert.Equal(CharacterAction.Idle, s.ActionOf(0));
    }

    [Fact]
    public void Past_the_clank_threshold_only_the_weaker_attack_is_cancelled_and_the_stronger_hits()
    {
        var s = OnGround(Fast, WithJabDamage(20)); // 5 vs 20: 15 apart, threshold 9
        s.Step(Attack, Attack).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral);

        Assert.Equal(F(20), s[0].Damage);
        Assert.Equal(Fixed.Zero, s[1].Damage);
        Assert.Equal(CharacterAction.Hitstun, s.ActionOf(0));
        Assert.Equal(CharacterAction.Attack, s.ActionOf(1));
    }

    [Fact]
    public void Aerials_do_not_clank_by_default_so_overlapping_aerials_trade()
    {
        var s = InAir();
        for (var t = 0; t < 5; t++)
            s.Step(t == 0 ? Attack : In.Neutral, t == 0 ? Attack : In.Neutral);

        Assert.Equal((F(10), F(10)), (s[0].Damage, s[1].Damage));
        Assert.Equal((CharacterAction.Hitstun, CharacterAction.Hitstun), (s.ActionOf(0), s.ActionOf(1)));
        var events = s.Match.Events.ToArray();
        Assert.Contains(new SimulationEvent(4, SimulationEventKind.Hit, 0, 1, F(10)), events);
        Assert.Contains(new SimulationEvent(4, SimulationEventKind.Hit, 1, 0, F(10)), events);
    }

    [Fact]
    public void With_aerials_clank_on_overlapping_aerials_clank_in_the_air()
    {
        var s = InAir(Settings with { Combat = CombatDefaults with { AerialsClank = true } });
        for (var t = 0; t < 5; t++)
            s.Step(t == 0 ? Attack : In.Neutral, t == 0 ? Attack : In.Neutral);

        Assert.Equal((CharacterAction.AirRebound, CharacterAction.AirRebound), (s.ActionOf(0), s.ActionOf(1)));
        Assert.Equal((Fixed.Zero, Fixed.Zero), (s[0].Damage, s[1].Damage));
    }

    [Fact]
    public void A_jab_hitting_a_character_whose_jab_is_still_in_startup_is_a_plain_hit()
    {
        var s = OnGround(Fast, Fast);
        s.Step(Attack, In.Neutral).Step(In.Neutral, Attack).Step(In.Neutral, In.Neutral).Step(In.Neutral, In.Neutral);

        Assert.Equal(F(5), s[1].Damage);
        Assert.Equal(Fixed.Zero, s[0].Damage);
        Assert.Equal(CharacterAction.Hitstun, s.ActionOf(1));
    }
}

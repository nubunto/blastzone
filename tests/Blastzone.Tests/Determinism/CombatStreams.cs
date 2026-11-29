using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Determinism;

/// <summary>A scripted Match: its setup and a Tick-major input stream.</summary>
public sealed record ScriptedMatch(string Name, MatchSettings Settings, Stage Stage, CharacterAttributes[] Characters, PlayerInput[] Stream)
{
    public int Players => Characters.Length;
    public int Ticks => Stream.Length / Players;
    public Match Create() => new(Settings, Stage, Characters);
    public ReadOnlySpan<PlayerInput> InputsAt(int tick) => Stream.AsSpan(tick * Players, Players);
    public override string ToString() => Name;
}

/// <summary>
/// Hand-written combat scripts (checked by <see cref="MovementCoverage"/>): attacks, hits, Clank, Trade,
/// Knockouts, respawns and the end of a Match. They play on a small Stage without ledges, with the Players
/// starting close together, so every interaction happens at a known Tick.
/// </summary>
public static class CombatStreams
{
    /// <summary>One solid platform with no grabbable ledges; Players 1 and 2 start 12 units apart.</summary>
    public static Stage Arena => new()
    {
        Name = "Combat Arena",
        Platforms = [new Platform(F(-40), F(40), F(0), F(-20), Solid: true, GrabbableLedges: false)],
        Spawns = [new SpawnPoint(F(-6), F(0), 1), new SpawnPoint(F(6), F(0), -1), new SpawnPoint(F(-30), F(0), 1), new SpawnPoint(F(30), F(0), -1)],
        Respawns = [new SpawnPoint(F(-20), F(60), 1), new SpawnPoint(F(20), F(60), -1), new SpawnPoint(F(-30), F(60), 1), new SpawnPoint(F(30), F(60), -1)],
        BlastZone = new Rect(F(-150), F(150), F(-100), F(150)),
    };

    static readonly PlayerInput N = In.Neutral;
    static PlayerInput S(int x, int y = 0, ushort b = 0) => In.Stick(x, y, b);
    const ushort J = InputButtons.Jump, A = InputButtons.Attack;

    sealed class Script
    {
        public readonly List<PlayerInput> Inputs = [];
        public Script Hold(PlayerInput input, int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
                Inputs.Add(input);
            return this;
        }
        /// <summary>Neutral until the script reaches <paramref name="tick"/>.</summary>
        public Script Until(int tick) => Hold(N, tick - Inputs.Count);
    }

    /// <summary>From the respawn platform: double jump away and drift off the <paramref name="side"/> of the Stage.</summary>
    static Script FallOff(Script s, int side) => s.Hold(S(127 * side, 0, J)).Hold(S(127 * side), 80);

    /// <summary>
    /// 4 Players, 2 Stocks each. Players 1 and 2 Clank jabs, Trade aerials, then Player 1 jabs and tilts
    /// Player 2. Players 3 and 4 run off the Stage, respawn and fall off again (eliminated), then Player 2
    /// does the same, and the Match ends with Player 1 the winner.
    /// </summary>
    public static ScriptedMatch Full()
    {
        var p1 = new Script()
            .Until(10).Hold(S(0, 0, A))                   // jab into Player 2's jab: Clank
            .Until(40).Hold(S(0, 0, J))                   // short hop...
            .Until(44).Hold(S(0, 0, A))                   // ...and aerial: Trade with Player 2
            .Until(120).Hold(S(60), 18)                   // walk back in
            .Until(150).Hold(S(0, 0, A))                  // jab
            .Until(190).Hold(S(60, 0, A));                // tilt
        var p2 = new Script()
            .Until(10).Hold(S(0, 0, A))
            .Until(38).Hold(S(0, 0, J))                   // Heavy's Jump Squat is 2 Ticks longer
            .Until(44).Hold(S(0, 0, A))
            .Until(120).Hold(S(-60), 18)
            .Until(300).Hold(S(127), 60)                  // run off the right side: Knockout
            .Until(470);
        FallOff(p2, 1);                                   // respawn, fall off again: eliminated, Match over
        var p3 = new Script().Until(20).Hold(S(-127), 60).Until(200);
        FallOff(p3, -1);
        var p4 = new Script().Until(20).Hold(S(127), 60).Until(200);
        FallOff(p4, 1);

        var settings = Settings with { Stocks = Settings.Stocks with { Stocks = 2 } };
        return new ScriptedMatch("combat", settings, Arena, [Fast, Heavy, Fast, Heavy], Interleave(800, p1, p2, p3, p4));
    }

    /// <summary>With aerials allowed to Clank: two aerials meet in the air and both Characters rebound.</summary>
    public static ScriptedMatch AerialClank()
    {
        var p1 = new Script().Until(10).Hold(S(0, 0, J)).Until(14).Hold(S(0, 0, A));
        var p2 = new Script().Until(8).Hold(S(0, 0, J)).Until(14).Hold(S(0, 0, A));
        var settings = Settings with { Combat = CombatDefaults with { AerialsClank = true } };
        return new ScriptedMatch("aerial-clank", settings, Arena, [Fast, Heavy], Interleave(200, p1, p2));
    }

    static PlayerInput[] Interleave(int ticks, params Script[] scripts)
    {
        var stream = new PlayerInput[ticks * scripts.Length];
        for (var tick = 0; tick < ticks; tick++)
            for (var p = 0; p < scripts.Length; p++)
                stream[tick * scripts.Length + p] = tick < scripts[p].Inputs.Count ? scripts[p].Inputs[tick] : default;
        return stream;
    }
}

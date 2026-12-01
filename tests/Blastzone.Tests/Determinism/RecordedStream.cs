using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Tests.Determinism;

/// <summary>
/// The brief's recorded 10,000-Tick input stream: one Match on the test Stage that goes through movement and
/// combat. The first part is the hand-written movement script (<see cref="ScriptedStreams"/>); after it, four
/// simple bots chase each other and attack, so the stream also holds hits, Clanks, Trades, Knockouts,
/// respawns and the end of the Match.
/// </summary>
/// <remarks>
/// The bots read the state while the stream is recorded, the way a Player watches the screen. The result is a
/// plain input array: playing it back never consults a bot, so it is a recording like any Replay's (ADR 0010).
/// Bots use integer and fixed-point logic only, so the recording is identical on every platform.
/// </remarks>
public static class RecordedStream
{
    public const int Ticks = InputStreams.DefaultTicks;

    /// <summary>Enough Stocks for the Match to run most of the stream before one Player is left.</summary>
    public static MatchSettings Settings => ScriptedStreams.Settings with
    {
        Stocks = ScriptedStreams.Settings.Stocks with { Stocks = StockCount },
        Combat = ScriptedStreams.Settings.Combat with { AerialsClank = true }, // so aerials rebound in the air too
    };

    public const int StockCount = 8;

    static readonly Lazy<ScriptedMatch> Cached = new(Record);

    public static ScriptedMatch Match => Cached.Value;

    static ScriptedMatch Record()
    {
        var characters = new[] { TestData.Fast, TestData.Heavy, TestData.Fast, TestData.Heavy };
        var script = ScriptedStreams.Generate(ticks: ScriptedStreams.ScriptedTicks);
        var match = new Match(Settings, TestData.Stage, characters);
        var stream = new PlayerInput[Ticks * 4];
        var random = 0x5EED_B07_0000_0001UL;
        var inputs = new PlayerInput[4];
        for (var tick = 0; tick < Ticks; tick++)
        {
            for (var p = 0; p < 4; p++)
                inputs[p] = tick < ScriptedStreams.ScriptedTicks ? script[tick * 4 + p] : Bot(match, p, tick, ref random);
            inputs.CopyTo(stream, tick * 4);
            match.Step(inputs);
        }
        return new ScriptedMatch("recorded", Settings, TestData.Stage, characters, stream);
    }

    /// <summary>Walks at the nearest opponent; close up, attacks on every other Tick; jumps back when off the Stage.</summary>
    static PlayerInput Bot(Match match, int self, int tick, ref ulong random)
    {
        var r = Next(ref random);
        var characters = match.State.Characters;
        ref readonly var me = ref characters[self];
        if (CharacterActions.IsOut(me.CurrentAction))
            return default;

        var stage = match.Stage.Platforms[0];
        var offStage = me.PositionX < stage.Left || me.PositionX > stage.Right;
        if (offStage)
        {
            // Recover: hold toward the center and jump now and then.
            var toCenter = me.PositionX < Fixed.Zero ? (sbyte)127 : (sbyte)-127;
            return new PlayerInput { StickX = toCenter, StickY = 0, Buttons = (r & 15) == 0 ? InputButtons.Jump : (ushort)0 };
        }

        var target = -1;
        var best = Fixed.MaxValue;
        for (var o = 0; o < match.CharacterCount; o++)
        {
            if (o == self || CharacterActions.IsOut(characters[o].CurrentAction))
                continue;
            var d = Abs(characters[o].PositionX - me.PositionX) + Abs(characters[o].PositionY - me.PositionY);
            if (d < best)
            {
                best = d;
                target = o;
            }
        }
        if (target < 0 || (r & 63) == 0)
            return default;

        var dx = characters[target].PositionX - me.PositionX;
        var dy = characters[target].PositionY - me.PositionY;
        var toward = dx < Fixed.Zero ? -1 : 1;
        var close = Abs(dx) < Fixed.FromInt(16) && Abs(dy) < Fixed.FromInt(14);
        if (!close)
        {
            var jump = dy > Fixed.FromInt(20) && (r & 7) == 0;
            return new PlayerInput { StickX = (sbyte)(toward * ((r & 3) == 0 ? 60 : 127)), Buttons = jump ? InputButtons.Jump : (ushort)0 };
        }
        if ((tick & 1) != 0)
            return default; // release, so the next Attack is a fresh press
        return ((r >> 8) & 7) switch
        {
            0 => new PlayerInput { StickX = (sbyte)(toward * 60), Buttons = InputButtons.Attack },  // tilt
            1 => new PlayerInput { Buttons = InputButtons.Jump },                                    // hop, aerial next press
            _ => new PlayerInput { StickX = (sbyte)toward, Buttons = InputButtons.Attack },         // turn and jab
        };
    }

    static Fixed Abs(Fixed v) => v < Fixed.Zero ? -v : v;

    static ulong Next(ref ulong state)
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    }
}

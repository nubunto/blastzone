using Blastzone.Simulation;

namespace Blastzone.Tests.Determinism;

/// <summary>
/// Brief, first vertical slice: "A test runs a recorded 10,000-Tick input stream twice and gets identical state
/// hashes on every Tick." The stream is <see cref="RecordedStream"/>: movement and combat in one Match.
/// </summary>
public class RecordedStreamTests
{
    [Fact]
    public void The_recorded_stream_is_10000_ticks()
    {
        Assert.Equal(10_000, RecordedStream.Match.Ticks);
    }

    [Fact]
    public void The_recorded_stream_covers_every_movement_and_combat_option_in_one_match()
    {
        var scripted = RecordedStream.Match;
        var match = scripted.Create();
        var coverage = new MovementCoverage(match.CharacterCount);
        for (var tick = 0; tick < scripted.Ticks; tick++)
        {
            match.Step(scripted.InputsAt(tick));
            coverage.Observe(match);
        }

        Assert.Empty(coverage.Missing);
    }

    [Fact]
    public void The_recorded_match_ends_late_in_the_stream()
    {
        // Most of the stream is live play, not a finished Match standing still.
        var scripted = RecordedStream.Match;
        var match = scripted.Create();
        var endedAt = -1;
        for (var tick = 0; tick < scripted.Ticks && endedAt < 0; tick++)
        {
            match.Step(scripted.InputsAt(tick));
            if (match.State.Header.Result != 0)
                endedAt = tick;
        }

        Assert.InRange(endedAt, 8_000, scripted.Ticks - 1);
    }

    [Fact]
    public void The_recorded_stream_run_twice_gives_identical_hashes_on_every_tick()
    {
        var first = ScriptedStreamTests.StraightPlayback(RecordedStream.Match);
        var second = ScriptedStreamTests.StraightPlayback(RecordedStream.Match);

        Assert.Equal(10_000, first.Length);
        for (var tick = 0; tick < first.Length; tick++)
            Assert.True(first[tick] == second[tick], $"Hashes diverge at Tick {tick}");
    }
}

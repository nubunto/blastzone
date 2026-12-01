using Blastzone.Simulation;

namespace Blastzone.Tests.Determinism;

/// <summary>Determinism and Rollback over scripted streams that exercise the whole movement and combat set.</summary>
public class ScriptedStreamTests
{
    const int RollbackTicks = 8;

    /// <summary>The movement script padded with pseudo-random input, the two combat scripts, then the recorded stream.</summary>
    public static IEnumerable<ScriptedMatch> All()
    {
        yield return new ScriptedMatch("movement", ScriptedStreams.Settings, TestData.Stage,
            [TestData.Fast, TestData.Heavy, TestData.Fast, TestData.Heavy], ScriptedStreams.Generate());
        yield return CombatStreams.Full();
        yield return CombatStreams.AerialClank();
        yield return RecordedStream.Match;
    }

    public static TheoryData<string> Names => new(All().Select(m => m.Name));

    static ScriptedMatch Named(string name) => All().Single(m => m.Name == name);

    public static ulong[] StraightPlayback(ScriptedMatch scripted)
    {
        var match = scripted.Create();
        var hashes = new ulong[scripted.Ticks];
        for (var tick = 0; tick < hashes.Length; tick++)
        {
            match.Step(scripted.InputsAt(tick));
            hashes[tick] = match.State.ComputeHash();
        }
        return hashes;
    }

    [Fact]
    public void The_scripts_cover_every_movement_and_combat_option()
    {
        var missing = new HashSet<string>(MovementCoverage.All);
        foreach (var scripted in All())
        {
            var match = scripted.Create();
            var coverage = new MovementCoverage(match.CharacterCount);
            var ticks = scripted.Name == "movement" ? ScriptedStreams.ScriptedTicks : scripted.Ticks;
            for (var tick = 0; tick < ticks; tick++)
            {
                match.Step(scripted.InputsAt(tick));
                coverage.Observe(match);
            }
            missing.IntersectWith(coverage.Missing);
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void The_combat_script_ends_its_match_with_player_1_the_winner()
    {
        var scripted = CombatStreams.Full();
        var match = scripted.Create();
        for (var tick = 0; tick < scripted.Ticks; tick++)
            match.Step(scripted.InputsAt(tick));

        Assert.Equal(1, match.State.Header.Result);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_scripted_stream_run_twice_gives_identical_hashes_on_every_tick(string name)
    {
        var first = StraightPlayback(Named(name));
        var second = StraightPlayback(Named(name));

        for (var tick = 0; tick < first.Length; tick++)
            Assert.True(first[tick] == second[tick], $"Hashes diverge at Tick {tick}");
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Rolling_back_8_ticks_on_every_tick_matches_straight_playback(string name)
    {
        var scripted = Named(name);
        var straight = StraightPlayback(scripted);

        var match = scripted.Create();
        var snapshots = new MatchState[RollbackTicks + 1];
        for (var i = 0; i < snapshots.Length; i++)
            snapshots[i] = match.CreateSnapshotBuffer();

        for (var tick = 0; tick < scripted.Ticks; tick++)
        {
            match.SaveSnapshot(snapshots[tick % snapshots.Length]);
            match.Step(scripted.InputsAt(tick));
            if (tick + 1 < RollbackTicks)
                continue;

            var from = tick + 1 - RollbackTicks;
            match.RestoreSnapshot(snapshots[from % snapshots.Length]);
            for (var t = from; t <= tick; t++)
                match.Step(scripted.InputsAt(t));

            Assert.True(straight[tick] == match.State.ComputeHash(), $"Rollback diverges at Tick {tick}");
        }
    }
}

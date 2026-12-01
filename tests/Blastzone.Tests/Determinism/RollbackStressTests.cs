using Blastzone.Simulation;

namespace Blastzone.Tests.Determinism;

/// <summary>
/// Brief, first vertical slice: "A Rollback test restores a snapshot from 8 Ticks earlier, re-simulates, and
/// matches straight playback hash for hash." Run over the recorded 10,000-Tick stream at every Tick, so
/// rollbacks start in every state the Match goes through (checked below), with both the same inputs and
/// corrected mispredictions.
/// </summary>
public class RollbackStressTests
{
    const int RollbackTicks = 8;

    static readonly Lazy<ulong[]> Straight = new(() => ScriptedStreamTests.StraightPlayback(RecordedStream.Match));

    /// <summary>The conditions a rollback must start from at least once.</summary>
    static readonly string[] RequiredStarts =
    [
        "Hitlag", "Hitstun", "GroundHitstun", "Rebound", "AirRebound", "KnockedOut", "RespawnPlatform",
        "LedgeHang", "LedgeGetup", "LedgeRoll", "Trumped", "Attack", "AerialAttack", "Eliminated", "MatchOver",
    ];

    static IEnumerable<string> Conditions(MatchState state, int characters)
    {
        if (state.Header.Result != 0)
            yield return "MatchOver";
        for (var i = 0; i < characters; i++)
        {
            var c = state.Characters[i];
            if (c.HitlagTicks > 0)
                yield return "Hitlag";
            yield return c.CurrentAction.ToString();
        }
    }

    [Fact]
    public void Rolling_back_8_ticks_from_every_tick_of_the_recorded_stream_matches_straight_playback()
    {
        var scripted = RecordedStream.Match;
        var straight = Straight.Value;
        var match = scripted.Create();
        var snapshots = Ring(match);
        var starts = new HashSet<string>();

        for (var tick = 0; tick < scripted.Ticks; tick++)
        {
            match.SaveSnapshot(snapshots[tick % snapshots.Length]);
            match.Step(scripted.InputsAt(tick));
            if (tick + 1 < RollbackTicks)
                continue;

            var from = tick + 1 - RollbackTicks;
            var snapshot = snapshots[from % snapshots.Length];
            starts.UnionWith(Conditions(snapshot, match.CharacterCount));
            match.RestoreSnapshot(snapshot);
            for (var t = from; t <= tick; t++)
            {
                match.Step(scripted.InputsAt(t));
                Assert.True(straight[t] == match.State.ComputeHash(), $"Rollback from Tick {from} diverges at Tick {t}");
            }
        }

        Assert.Empty(RequiredStarts.Except(starts));
    }

    [Fact]
    public void Correcting_mispredicted_inputs_after_8_ticks_matches_straight_playback_of_the_true_stream()
    {
        // Netplay: Players 3 and 4 are remote. Their inputs for the last 8 Ticks are predicted by repeating the
        // last input that arrived (from 8 Ticks ago); then the true inputs arrive and the Match rolls back.
        var scripted = RecordedStream.Match;
        var straight = Straight.Value;
        var match = scripted.Create();
        var snapshot = match.CreateSnapshotBuffer();
        var predicted = new PlayerInput[scripted.Players];
        var mispredictions = 0;

        for (var confirmed = 0; confirmed + RollbackTicks <= scripted.Ticks; confirmed++)
        {
            // State before Tick `confirmed`, which is straight playback up to here.
            match.SaveSnapshot(snapshot);
            var lastArrived = confirmed == 0 ? default : scripted.InputsAt(confirmed - 1)[2..].ToArray();
            var wrong = false;
            for (var t = confirmed; t < confirmed + RollbackTicks; t++)
            {
                scripted.InputsAt(t).CopyTo(predicted);
                for (var remote = 2; remote < 4; remote++)
                {
                    var guess = lastArrived is null ? default : lastArrived[remote - 2];
                    wrong |= !predicted[remote].Equals(guess);
                    predicted[remote] = guess;
                }
                match.Step(predicted);
            }
            if (wrong && match.State.ComputeHash() != straight[confirmed + RollbackTicks - 1])
                mispredictions++;

            match.RestoreSnapshot(snapshot);
            for (var t = confirmed; t < confirmed + RollbackTicks; t++)
            {
                match.Step(scripted.InputsAt(t));
                Assert.True(straight[t] == match.State.ComputeHash(), $"Corrected rollback from Tick {confirmed} diverges at Tick {t}");
            }
            // Advance the confirmed state by one Tick for the next round.
            match.RestoreSnapshot(snapshot);
            match.Step(scripted.InputsAt(confirmed));
        }

        Assert.True(mispredictions > 500, $"Only {mispredictions} predictions changed the state; the test would prove little.");
    }

    static MatchState[] Ring(Match match)
    {
        var snapshots = new MatchState[RollbackTicks + 1];
        for (var i = 0; i < snapshots.Length; i++)
            snapshots[i] = match.CreateSnapshotBuffer();
        return snapshots;
    }
}

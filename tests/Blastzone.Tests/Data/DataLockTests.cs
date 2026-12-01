using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Data;

/// <summary>
/// ADR 0010: Replays and netplay rely on the Move Definition hashes a Match started with. A Match whose data
/// changed mid-Match (hot reload) runs on data no recording describes, so it is marked and can never be
/// recorded or played online.
/// </summary>
public class DataLockTests
{
    static CharacterAttributes Stronger() => Fast with
    {
        Moves = Fast.Moves with { Jab = Fast.Moves.Jab with { ContentHash = 99 } },
    };

    [Fact]
    public void A_fresh_match_is_recordable_and_keeps_its_starting_data_hash()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Heavy]);

        Assert.True(match.Recordable);
        Assert.Equal(match.DataHash, match.StartingDataHash);
    }

    [Fact]
    public void Reloading_different_data_mid_match_makes_it_unrecordable()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Heavy]);
        var starting = match.DataHash;

        match.ReplaceCharacters([Stronger(), Heavy]);

        Assert.False(match.Recordable);
        Assert.Equal(starting, match.StartingDataHash);
    }

    [Fact]
    public void Reloading_back_to_the_starting_data_does_not_make_it_recordable_again()
    {
        // Ticks already ran on the other data.
        var match = new Match(Settings, TestData.Stage, [Fast, Heavy]);
        match.ReplaceCharacters([Stronger(), Heavy]);

        match.ReplaceCharacters([Fast, Heavy]);

        Assert.Equal(match.StartingDataHash, match.DataHash);
        Assert.False(match.Recordable);
    }

    [Fact]
    public void Reloading_identical_data_keeps_it_recordable()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Heavy]);

        match.ReplaceCharacters([Fast, Heavy]);

        Assert.True(match.Recordable);
    }

    [Fact]
    public void A_rollback_does_not_clear_the_mark()
    {
        var match = new Match(Settings, TestData.Stage, [Fast, Heavy]);
        var snapshot = match.CreateSnapshotBuffer();
        match.SaveSnapshot(snapshot);
        match.ReplaceCharacters([Stronger(), Heavy]);

        match.RestoreSnapshot(snapshot);

        Assert.False(match.Recordable);
    }
}

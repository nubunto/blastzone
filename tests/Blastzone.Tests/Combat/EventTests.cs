using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>Simulation events are Tick-tagged and survive Rollback without being played twice (ADR 0014).</summary>
public class EventTests
{
    static Scenario Duel()
    {
        var s = new Scenario(null, Fast, Fast);
        s.PlaceOnGround(0, MainPlatform, F(0), 1).PlaceOnGround(1, MainPlatform, F(12), -1);
        return s;
    }

    [Fact]
    public void Re_simulating_after_a_rollback_emits_the_same_events()
    {
        var s = Duel();
        var snapshot = s.Match.CreateSnapshotBuffer();
        s.Match.SaveSnapshot(snapshot);

        s.Hold(In.Attack).Hold(In.Neutral, 3);
        var first = s.Match.Events.ToArray();

        s.Match.RestoreSnapshot(snapshot);
        s.Hold(In.Attack).Hold(In.Neutral, 3);

        Assert.NotEmpty(first);
        Assert.Equal(first, s.Match.Events.ToArray());
    }
}

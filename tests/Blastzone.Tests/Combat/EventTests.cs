using Blastzone.Engine.Render;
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

    [Fact]
    public void The_event_feed_passes_each_event_once_even_when_a_rollback_emits_it_again()
    {
        var feed = new EventFeed();
        var hit = new SimulationEvent(3, SimulationEventKind.Hit, 0, 1, F(5));

        Assert.Equal([hit], feed.Accept([hit]));
        Assert.Empty(feed.Accept([hit]));
        Assert.Equal([hit with { Tick = 40 }], feed.Accept([hit with { Tick = 40 }]));
    }

    [Fact]
    public void The_event_feed_forgets_ticks_older_than_the_rollback_window()
    {
        var feed = new EventFeed();
        var hit = new SimulationEvent(3, SimulationEventKind.Hit, 0, 1, F(5));
        feed.Accept([hit]);

        feed.Forget(olderThan: 10);

        Assert.Equal(0, feed.Remembered);
    }
}

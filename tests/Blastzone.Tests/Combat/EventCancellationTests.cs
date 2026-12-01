using Blastzone.Engine.Render;
using Blastzone.Simulation;
using static Blastzone.Tests.TestData;

namespace Blastzone.Tests.Combat;

/// <summary>
/// ADR 0014: an event a re-simulation no longer emits is cancelled. The feed is told the complete event list of
/// each simulated Tick, so when a Tick is simulated again it can report events that started and events that
/// no longer happened.
/// </summary>
public class EventCancellationTests
{
    static readonly SimulationEvent Hit = new(3, SimulationEventKind.Hit, 0, 1, F(5));
    static readonly SimulationEvent Clank = new(3, SimulationEventKind.Clank, 0, 1, F(0));

    [Fact]
    public void A_tick_seen_for_the_first_time_starts_all_its_events()
    {
        var feed = new EventFeed();

        var changes = feed.Accept(3, [Hit, Clank]);

        Assert.Equal([Hit, Clank], changes.Started);
        Assert.Empty(changes.Cancelled);
    }

    [Fact]
    public void Re_simulating_a_tick_with_the_same_events_changes_nothing()
    {
        var feed = new EventFeed();
        feed.Accept(3, [Hit]);

        var changes = feed.Accept(3, [Hit]);

        Assert.Empty(changes.Started);
        Assert.Empty(changes.Cancelled);
    }

    [Fact]
    public void Re_simulating_a_tick_without_an_event_cancels_it()
    {
        var feed = new EventFeed();
        feed.Accept(3, [Hit, Clank]);

        var changes = feed.Accept(3, [Clank]);

        Assert.Empty(changes.Started);
        Assert.Equal([Hit], changes.Cancelled);
    }

    [Fact]
    public void Re_simulating_a_tick_with_no_events_at_all_cancels_what_it_had()
    {
        var feed = new EventFeed();
        feed.Accept(3, [Hit]);

        var changes = feed.Accept(3, []);

        Assert.Equal([Hit], changes.Cancelled);
    }

    [Fact]
    public void A_cancelled_event_that_happens_again_starts_again()
    {
        var feed = new EventFeed();
        feed.Accept(3, [Hit]);
        feed.Accept(3, []);

        var changes = feed.Accept(3, [Hit]);

        Assert.Equal([Hit], changes.Started);
    }

    [Fact]
    public void A_new_event_on_a_re_simulated_tick_starts()
    {
        var feed = new EventFeed();
        feed.Accept(3, []);

        var changes = feed.Accept(3, [Hit]);

        Assert.Equal([Hit], changes.Started);
        Assert.Empty(changes.Cancelled);
    }

    [Fact]
    public void Events_tagged_with_another_tick_are_rejected()
    {
        var feed = new EventFeed();

        Assert.Throws<ArgumentException>(() => feed.Accept(4, [Hit]));
    }

    [Fact]
    public void Forgotten_ticks_are_no_longer_remembered()
    {
        var feed = new EventFeed();
        feed.Accept(3, [Hit]);

        feed.Forget(olderThan: 10);

        Assert.Equal(0, feed.Remembered);
    }

    static Scenario Duel()
    {
        var s = new Scenario(null, Fast, Fast);
        s.PlaceOnGround(0, MainPlatform, F(0), 1).PlaceOnGround(1, MainPlatform, F(12), -1);
        return s;
    }

    [Fact]
    public void A_hit_a_rollback_removes_is_cancelled_in_presentation()
    {
        // Player 1's jab was predicted; the true input says Player 1 never attacked.
        var s = Duel();
        var effects = new Effects(2);
        var snapshot = s.Match.CreateSnapshotBuffer();
        s.Match.SaveSnapshot(snapshot);
        for (var t = 0; t < 6; t++)
        {
            s.Match.Step([t == 0 ? In.Attack : In.Neutral, In.Neutral]);
            effects.Consume(s.Match);
        }
        Assert.Equal(1, effects.Hits);
        Assert.True(effects.HitFlash(1));

        s.Match.RestoreSnapshot(snapshot);
        for (var t = 0; t < 6; t++)
        {
            s.Match.Step([In.Neutral, In.Neutral]);
            effects.Consume(s.Match);
        }

        Assert.Equal(0, effects.Hits);
        Assert.False(effects.HitFlash(1));
    }

    [Fact]
    public void A_hit_re_simulated_by_a_rollback_is_presented_once()
    {
        var s = Duel();
        var effects = new Effects(2);
        var snapshot = s.Match.CreateSnapshotBuffer();
        s.Match.SaveSnapshot(snapshot);
        for (var pass = 0; pass < 2; pass++)
        {
            s.Match.RestoreSnapshot(snapshot);
            for (var t = 0; t < 6; t++)
            {
                s.Match.Step([t == 0 ? In.Attack : In.Neutral, In.Neutral]);
                effects.Consume(s.Match);
            }
        }

        Assert.Equal(1, effects.Hits);
        Assert.True(effects.HitFlash(1));
    }
}

using Blastzone.Simulation;

namespace Blastzone.Engine.Render;

/// <summary>What changed in presentation after a Tick was simulated (ADR 0014).</summary>
/// <param name="Started">Events to present now: not seen on this Tick before.</param>
/// <param name="Cancelled">Events presented earlier for this Tick that its latest simulation no longer emits.</param>
public sealed record EventChanges(List<SimulationEvent> Started, List<SimulationEvent> Cancelled);

/// <summary>
/// Presentation's view of Simulation events (ADR 0014). After simulating a Tick, give the feed that Tick and
/// its complete event list (<see cref="Match.Events"/>, even when empty). A Rollback simulates Ticks again:
/// events emitted again are not presented twice, and events the re-simulation no longer emits are reported as
/// cancelled, so presentation can stop them (cut a sound, remove a flash, undo a counter).
/// </summary>
/// <remarks>
/// Identity within a Tick is (kind, Character, other Character). <see cref="SimulationEvent.Value"/> is not
/// part of it: a hit that still happens but deals different damage is the same hit, and the feed keeps the
/// newest value. Presentation reacts immediately rather than waiting for a Tick to leave the rollback
/// window, so effects never lag behind the Simulation; cancelling is the price.
/// </remarks>
public sealed class EventFeed
{
    readonly Dictionary<long, List<SimulationEvent>> _byTick = [];

    /// <summary>How many events are remembered across all Ticks.</summary>
    public int Remembered => _byTick.Values.Sum(l => l.Count);

    /// <summary>Every remembered event that currently stands: presented and not cancelled.</summary>
    public IEnumerable<SimulationEvent> Live => _byTick.Values.SelectMany(l => l);

    /// <summary>Records the complete event list of <paramref name="tick"/>'s latest simulation.</summary>
    public EventChanges Accept(long tick, ReadOnlySpan<SimulationEvent> events)
    {
        foreach (var e in events)
            if (e.Tick != tick)
                throw new ArgumentException($"Event of Tick {e.Tick} given as Tick {tick}.", nameof(events));

        var previous = _byTick.TryGetValue(tick, out var list) ? list : [];
        var unmatched = new List<SimulationEvent>(previous);
        var started = new List<SimulationEvent>();
        var current = new List<SimulationEvent>(events.Length);
        foreach (var e in events)
        {
            current.Add(e);
            var at = unmatched.FindIndex(p => SameIdentity(p, e));
            if (at >= 0)
                unmatched.RemoveAt(at);
            else
                started.Add(e);
        }
        _byTick[tick] = current;
        return new EventChanges(started, unmatched);
    }

    static bool SameIdentity(SimulationEvent a, SimulationEvent b) =>
        a.Kind == b.Kind && a.Character == b.Character && a.Other == b.Other;

    /// <summary>Drops Ticks before <paramref name="olderThan"/>, which no Rollback can reach any more.</summary>
    public void Forget(long olderThan)
    {
        foreach (var tick in _byTick.Keys.Where(t => t < olderThan).ToList())
            _byTick.Remove(tick);
    }
}

/// <summary>
/// Presentation state built from Simulation events: counters, and whether each Player was hit or Clanked
/// recently, for a short flash. Feed it after every simulated Tick, including re-simulated ones.
/// </summary>
public sealed class Effects(int players)
{
    /// <summary>How long a hit or Clank flash lasts, in Ticks.</summary>
    public const int FlashTicks = 8;
    /// <summary>Events older than this many Ticks can no longer be re-emitted by a Rollback.</summary>
    public const int RememberTicks = 120;

    readonly EventFeed _feed = new();
    long _tick;

    public int Players { get; } = players;
    public int Hits { get; private set; }
    public int Clanks { get; private set; }
    public int Knockouts { get; private set; }

    /// <summary>Takes in the events of the Tick <paramref name="match"/> just simulated.</summary>
    public void Consume(Match match)
    {
        _tick = match.State.Header.Tick;
        var changes = _feed.Accept(_tick - 1, match.Events);
        foreach (var e in changes.Started)
            Count(e, +1);
        foreach (var e in changes.Cancelled)
            Count(e, -1);
        _feed.Forget(_tick - RememberTicks);
    }

    void Count(SimulationEvent e, int delta)
    {
        switch (e.Kind)
        {
            case SimulationEventKind.Hit: Hits += delta; break;
            case SimulationEventKind.Clank: Clanks += delta; break;
            case SimulationEventKind.Knockout: Knockouts += delta; break;
        }
    }

    /// <summary>Flashes come from the events that currently stand, so a cancelled hit stops flashing.</summary>
    public bool HitFlash(int player) => Recent(e => e.Kind == SimulationEventKind.Hit && e.Other == player);

    public bool ClankFlash(int player) =>
        Recent(e => e.Kind == SimulationEventKind.Clank && (e.Character == player || e.Other == player));

    bool Recent(Func<SimulationEvent, bool> match)
    {
        foreach (var e in _feed.Live)
            if (_tick - e.Tick <= FlashTicks && match(e))
                return true;
        return false;
    }
}

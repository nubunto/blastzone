using Blastzone.Simulation;

namespace Blastzone.Engine.Render;

/// <summary>
/// Presentation's view of Simulation events (ADR 0014): a Rollback re-simulates Ticks and emits their events
/// again, so each event passes once, keyed by its Tick and identity (kind, Character, other Character).
/// Cancelling an event a re-simulation no longer emits is not done yet: nothing presented lasts long enough to need it.
/// </summary>
public sealed class EventFeed
{
    readonly HashSet<(long Tick, SimulationEventKind Kind, int Character, int Other)> _seen = [];

    /// <summary>How many event identities are remembered.</summary>
    public int Remembered => _seen.Count;

    /// <summary>The events not seen before, in order.</summary>
    public List<SimulationEvent> Accept(ReadOnlySpan<SimulationEvent> events)
    {
        var fresh = new List<SimulationEvent>();
        foreach (var e in events)
            if (_seen.Add((e.Tick, e.Kind, e.Character, e.Other)))
                fresh.Add(e);
        return fresh;
    }

    /// <summary>Drops identities from Ticks before <paramref name="olderThan"/>, which no Rollback can reach any more.</summary>
    public void Forget(long olderThan) => _seen.RemoveWhere(k => k.Tick < olderThan);
}

/// <summary>
/// Presentation state built from de-duplicated Simulation events: when each Player was last hit or Clanked,
/// for a short flash. Feed it after every Simulation Tick.
/// </summary>
public sealed class Effects(int players)
{
    /// <summary>How long a hit or Clank flash lasts, in Ticks.</summary>
    public const int FlashTicks = 8;
    /// <summary>Events older than this many Ticks can no longer be re-emitted by a Rollback.</summary>
    public const int RememberTicks = 120;

    readonly EventFeed _feed = new();
    readonly long[] _lastHit = Enumerable.Repeat(long.MinValue / 2, players).ToArray();
    readonly long[] _lastClank = Enumerable.Repeat(long.MinValue / 2, players).ToArray();
    long _tick;

    public int Hits { get; private set; }
    public int Clanks { get; private set; }
    public int Knockouts { get; private set; }

    public void Consume(Match match)
    {
        _tick = match.State.Header.Tick;
        foreach (var e in _feed.Accept(match.Events))
        {
            switch (e.Kind)
            {
                case SimulationEventKind.Hit:
                    _lastHit[e.Other] = e.Tick;
                    Hits++;
                    break;
                case SimulationEventKind.Clank:
                    _lastClank[e.Character] = e.Tick;
                    _lastClank[e.Other] = e.Tick;
                    Clanks++;
                    break;
                case SimulationEventKind.Knockout:
                    Knockouts++;
                    break;
            }
        }
        _feed.Forget(_tick - RememberTicks);
    }

    public bool HitFlash(int player) => _tick - _lastHit[player] <= FlashTicks;
    public bool ClankFlash(int player) => _tick - _lastClank[player] <= FlashTicks;
}

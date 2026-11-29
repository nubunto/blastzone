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

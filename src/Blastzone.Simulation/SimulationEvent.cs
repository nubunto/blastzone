using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

public enum SimulationEventKind { Hit, Clank, Knockout, Respawn, MatchEnd }

/// <summary>
/// Something presentation may react to, tagged with the Tick it happened on (ADR 0014). A Rollback re-simulates
/// Ticks and emits their events again, so consumers de-duplicate by (<see cref="Tick"/>, <see cref="Kind"/>,
/// <see cref="Character"/>, <see cref="Other"/>).
/// </summary>
/// <param name="Character">Hit: the attacker. Clank: the lower seat. Knockout, Respawn: the Character. MatchEnd: the winning seat, or -1.</param>
/// <param name="Other">Hit: the target. Clank: the other seat. Otherwise -1.</param>
/// <param name="Value">Hit: the damage dealt. Knockout: Stocks left. Otherwise zero.</param>
public readonly record struct SimulationEvent(long Tick, SimulationEventKind Kind, int Character, int Other, Fixed Value);

# Presentation effects come from Tick-tagged Simulation events

The Simulation never plays sounds or spawns effects directly. It emits events tagged with their Tick, and presentation (audio, visual effects) consumes them. During Rollback the same Ticks are re-simulated, so presentation de-duplicates events by Tick and identity: an event plays once, and an event a re-simulation no longer emits is cancelled where possible. Otherwise every Rollback would replay sounds.

## Consequences

- After simulating a Tick, presentation hands `EventFeed` that Tick and its complete event list, even when empty. When a Tick is simulated again, the feed reports the events that started and the events that were cancelled (presented before, no longer emitted). Identity within a Tick is (kind, Character, other Character).
- Presentation reacts at once and undoes cancelled events, rather than waiting until a Tick leaves the rollback window: waiting would delay every hit effect by the rollback window. Anything presented must therefore be undoable (counters go back down, flashes are derived from the events that currently stand).
- Ticks older than the rollback window are forgotten; their events can no longer change.

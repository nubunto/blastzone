# Move Definition hot reload and the data hash

Development (Debug) builds watch the Game data folder while running. Use `--data src/Blastzone.Game/Data` to edit the source files directly; by default the game watches the copy next to the executable.

- Any `*.json` change under the folder triggers a reload once writes have been quiet for 200 ms.
- The reload rereads every Character file and the Move Definitions it names, through the same loader as at startup: `Utf8JsonReader`, unknown and missing keys are errors, and Hitboxes must sit inside the move's active window.
- On success, `Match.ReplaceCharacters` swaps the data in between Ticks. Simulation state is untouched, so a move in progress continues on the new data from its current Tick (and ends at once if the new move is shorter).
- On any error (bad JSON, validation, IO), the error is logged to stderr and the running Match keeps its old data.
- Release builds compile the watcher out.

## The data hash

- Each `MoveDefinition.ContentHash` is the 64-bit FNV-1a of the file's exact bytes. Any edit changes it, including whitespace and comments.
- `MoveSet.ContentHash` folds a Character's jab, tilt and aerial hashes in slot order.
- `Match.DataHash` folds every seat's `MoveSet.ContentHash` in seat order. The game prints it at startup and on every hot reload (`hash old -> new`).

A hot reload therefore changes `Match.DataHash` mid-Match. Under ADR 0010, a Replay or netplay session records and compares these hashes. A Match that was hot-reloaded is running on data no recording describes, so hot reload is a development-only tool and must stay out of Replay and netplay builds.

The Simulation state hash (`MatchState.ComputeHash`) does not include the data hash: it covers state only.

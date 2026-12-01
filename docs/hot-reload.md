# Hot reload and the data hash

Development (Debug) builds watch the Game data folder while running. Use `--data src/Blastzone.Game/Data` to edit the source files directly; by default the game watches the copy next to the executable.

- Any `*.json` change under the folder triggers a reload once writes have been quiet for 200 ms.
- The reload rereads `settings.json`, the Stage, every Character file and the Move Definitions it names, through the same loader as at startup: `Utf8JsonReader`, unknown and missing keys are errors, and Hitboxes must sit inside the move's active window.
- If the Stage file changed, the Match restarts on the new data: everyone back at their spawn, full Stocks, 0%. Swapping geometry under Characters mid-Match would leave platform and ledge references dangling.
- Otherwise `Match.ReplaceSettings` and `Match.ReplaceCharacters` swap the data in between Ticks. Simulation state is untouched, so a move in progress continues on the new data from its current Tick (and ends at once if the new move is shorter). `maxCharacters` can't change mid-Match (the state arrays are sized by it); such an edit is rejected and needs a restart.
- On any error (bad JSON, validation, IO), the error is logged to stderr and the running Match keeps its old data.
- Release builds compile the watcher out.

## The data hash

- Each `MoveDefinition.ContentHash` is the 64-bit FNV-1a of the file's exact bytes. Any edit changes it, including whitespace and comments.
- `MoveSet.ContentHash` folds a Character's jab, tilt and aerial hashes in slot order.
- `MatchSettings.ContentHash` and `Stage.ContentHash` are the same FNV-1a of their files' bytes.
- `Match.DataHash` folds the settings hash, the Stage hash, then every seat's `MoveSet.ContentHash` in seat order. The game prints it at startup and on every hot reload (`hash old -> new`).

A hot reload therefore changes `Match.DataHash` mid-Match. Under ADR 0010, a Replay or netplay session records and compares these hashes. A Match that was hot-reloaded is running on data no recording describes, so hot reload is a development-only tool and must stay out of Replay and netplay builds.

`Match.StartingDataHash` keeps the hash the Match started with. The first reload that changes `DataHash` sets `Match.Recordable` to false for good: reloading the original data again, or a Rollback, does not clear it, because Ticks already ran on other data. A Match restarted by a Stage reload is marked with `Match.MarkUnrecordable()` too, since the session already ran on other data. Replay recording and netplay must refuse a Match that is not `Recordable`; the game prints a note when that happens.

The Simulation state hash (`MatchState.ComputeHash`) does not include the data hash: it covers state only.

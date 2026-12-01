using System.Text.Json;

namespace Blastzone.Engine.Data;

/// <summary>
/// Rereads settings, the Stage, the Character files and their Move Definitions for hot reload (development
/// builds). A reload either yields all of it, fully validated, or an error message and nothing, so the running
/// Match keeps its old data.
/// </summary>
public sealed class GameDataReloader(string folder, string stageFile, string[] characterFiles)
{
    public sealed record Result(GameDataLoader.GameData? Data, string? Error);

    public string Folder => folder;

    public Result Reload()
    {
        try
        {
            return new Result(GameDataLoader.LoadFolder(folder, stageFile, characterFiles), null);
        }
        catch (Exception e) when (e is GameDataException or JsonException or IOException or UnauthorizedAccessException)
        {
            return new Result(null, e.Message);
        }
    }
}

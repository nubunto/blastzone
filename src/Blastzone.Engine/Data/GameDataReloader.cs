using System.Text.Json;
using Blastzone.Simulation;

namespace Blastzone.Engine.Data;

/// <summary>
/// Rereads Character files and their Move Definitions for hot reload (development builds). A reload either
/// yields every Character, fully validated, or an error message and nothing, so the running Match keeps its old data.
/// </summary>
public sealed class GameDataReloader(string folder, string[] characterFiles)
{
    public sealed record Result(CharacterAttributes[]? Characters, string? Error);

    public string Folder => folder;

    public Result Reload()
    {
        try
        {
            return new Result(GameDataLoader.LoadCharacters(folder, characterFiles), null);
        }
        catch (Exception e) when (e is GameDataException or JsonException or IOException or UnauthorizedAccessException)
        {
            return new Result(null, e.Message);
        }
    }
}

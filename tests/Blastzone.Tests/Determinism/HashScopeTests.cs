using System.Reflection;
using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Tests.Determinism;

/// <summary>
/// The state hash must cover all Simulation state, or two machines can drift apart with equal hashes and a
/// Rollback can restore a state the hash says is right but isn't. Reflection is fine here (Tests assembly).
/// </summary>
public class HashScopeTests
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static TheoryData<string> HeaderFields => new(typeof(MatchHeader).GetFields(Instance).Select(f => f.Name));
    public static TheoryData<string> CharacterFields => new(typeof(CharacterState).GetFields(Instance).Select(f => f.Name));

    static object Changed(object value) => value switch
    {
        int i => i + 1,
        long l => l + 1,
        ulong u => u ^ 1,
        Fixed f => Fixed.FromRaw(f.Raw + 1),
        _ => throw new NotSupportedException($"Add a way to change a {value.GetType()} field to {nameof(HashScopeTests)}."),
    };

    static Match Played()
    {
        var match = TestMatches.Create();
        var stream = InputStreams.Generate(ticks: 200);
        for (var tick = 0; tick < 200; tick++)
            match.Step(TestMatches.InputsAt(stream, tick));
        return match;
    }

    [Theory]
    [MemberData(nameof(HeaderFields))]
    public void Changing_any_header_field_changes_the_hash(string name)
    {
        var match = Played();
        var before = match.State.ComputeHash();
        var field = typeof(MatchHeader).GetField(name, Instance)!;

        object boxed = match.State.Header;
        field.SetValue(boxed, Changed(field.GetValue(boxed)!));
        match.State.Header = (MatchHeader)boxed;

        Assert.NotEqual(before, match.State.ComputeHash());
    }

    [Theory]
    [MemberData(nameof(CharacterFields))]
    public void Changing_any_character_field_of_any_seat_changes_the_hash(string name)
    {
        var field = typeof(CharacterState).GetField(name, Instance)!;
        for (var seat = 0; seat < TestData.Settings.MaxCharacters; seat++)
        {
            var match = Played();
            var before = match.State.ComputeHash();

            object boxed = match.State.Characters[seat];
            field.SetValue(boxed, Changed(field.GetValue(boxed)!));
            match.State.Characters[seat] = (CharacterState)boxed;

            Assert.True(before != match.State.ComputeHash(), $"{name} of seat {seat} is not in the hash");
        }
    }

    [Fact]
    public void Match_state_keeps_everything_in_its_hashed_block()
    {
        // A field added to MatchState itself would live outside the hashed, snapshotted bytes.
        var fields = typeof(MatchState).GetFields(Instance).Select(f => f.Name).Order(StringComparer.Ordinal);

        Assert.Equal(new[] { "_memory", "<MaxCharacters>k__BackingField" }.Order(StringComparer.Ordinal), fields);
    }

    [Fact]
    public void Match_keeps_no_simulation_state_outside_the_state_block()
    {
        // Every field of Match is either immutable data or scratch reset at the start of every Tick. A new field
        // fails here until it is classified; if it carries state between Ticks, it belongs in MatchState.
        string[] data = ["_settings", "_stage", "_platforms", "_ledges", "_characters"];
        string[] perTickScratch = ["_events", "_eventCount", "_frozen", "_struck"];
        string[] stateBlock = ["<State>k__BackingField"];
        // About the Match, not its state (ADR 0010): which data it started on and whether that changed.
        string[] recordingMetadata = ["<StartingDataHash>k__BackingField", "<Recordable>k__BackingField"];

        var fields = typeof(Match).GetFields(Instance).Select(f => f.Name).Order(StringComparer.Ordinal);

        Assert.Equal(data.Concat(perTickScratch).Concat(stateBlock).Concat(recordingMetadata).Order(StringComparer.Ordinal), fields);
    }
}

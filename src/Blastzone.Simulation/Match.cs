using System;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

/// <summary>
/// Advances a Match one Tick at a time from Player inputs alone (ADR 0001). Settings, the Stage and
/// Character attributes are immutable data; everything that changes lives in <see cref="State"/>.
/// </summary>
public sealed partial class Match
{
    MatchSettings _settings;
    readonly Stage _stage;
    readonly Platform[] _platforms;
    readonly Ledge[] _ledges;
    CharacterAttributes[] _characters;

    /// <param name="characters">The Character each Player drives, by seat.</param>
    public Match(MatchSettings settings, Stage stage, CharacterAttributes[] characters)
    {
        if (characters.Length == 0 || characters.Length > settings.MaxCharacters)
            throw new ArgumentException($"A Match needs 1 to {settings.MaxCharacters} Characters.", nameof(characters));
        if (stage.Spawns.Length < characters.Length || stage.Respawns.Length < characters.Length)
            throw new ArgumentException($"Stage '{stage.Name}' needs a spawn and a respawn point for each of {characters.Length} Players.", nameof(stage));
        if (settings.MaxCharacters * MaxHitGroups > 64)
            throw new ArgumentException($"At most {64 / MaxHitGroups} Characters fit the Hit Group mask.", nameof(settings));
        CheckMoves(characters);

        _settings = settings;
        _stage = stage;
        _platforms = stage.Platforms;
        _ledges = stage.Ledges;
        _characters = characters;
        State = new MatchState(settings.MaxCharacters);
        State.Header.CharacterCount = characters.Length;
        for (var i = 0; i < characters.Length; i++)
        {
            Spawn(ref State.Characters[i], i);
            State.Characters[i].Stocks = settings.Stocks.Stocks;
        }
        var n = settings.MaxCharacters;
        _events = new SimulationEvent[n * n * 2 + n * 2 + 1];
        _frozen = new bool[n];
        _struck = new bool[n];
        StartingDataHash = DataHash;
    }

    public MatchState State { get; }
    public MatchSettings Settings => _settings;
    public Stage Stage => _stage;
    public ReadOnlySpan<Ledge> Ledges => _ledges;
    public int CharacterCount => _characters.Length;
    public CharacterAttributes Attributes(int character) => _characters[character];

    /// <summary>
    /// The settings and Stage content hashes, then every Character's Move Definition hashes in seat order, folded
    /// together (ADR 0006, ADR 0010). Replays and netplay compare it; a hot reload changes it, since the Match now
    /// runs on different data.
    /// </summary>
    public ulong DataHash
    {
        get
        {
            var hash = 14695981039346656037UL;
            void Fold(ulong value)
            {
                for (var shift = 0; shift < 64; shift += 8)
                    hash = unchecked((hash ^ ((value >> shift) & 0xFF)) * 1099511628211UL);
            }
            Fold(_settings.ContentHash);
            Fold(_stage.ContentHash);
            foreach (var c in _characters)
                Fold(c.Moves.ContentHash);
            return hash;
        }
    }

    /// <summary>The <see cref="DataHash"/> the Match started with: what a Replay or netplay session records (ADR 0010).</summary>
    public ulong StartingDataHash { get; }

    /// <summary>
    /// False once the Match ran on data other than its starting data (a hot reload changed <see cref="DataHash"/>).
    /// Such a Match can never be used for a Replay or netplay (ADR 0010): no recording describes its data. The
    /// mark is not Simulation state: a Rollback or reloading the original data does not clear it.
    /// </summary>
    public bool Recordable { get; private set; } = true;

    /// <summary>
    /// Swaps in reloaded Character data (development hot reload). State is untouched: a move in progress continues
    /// on the new data from its current Tick, and ends at once if the new move is shorter.
    /// </summary>
    public void ReplaceCharacters(CharacterAttributes[] characters)
    {
        if (characters.Length != _characters.Length)
            throw new ArgumentException($"The Match has {_characters.Length} Characters, not {characters.Length}.", nameof(characters));
        CheckMoves(characters);
        _characters = characters;
        if (DataHash != StartingDataHash)
            Recordable = false;
    }

    /// <summary>
    /// Swaps in reloaded settings (development hot reload). State is untouched; the next Tick runs on the new
    /// values. The Character capacity can't change, since the state arrays are sized by it (ADR 0011).
    /// </summary>
    public void ReplaceSettings(MatchSettings settings)
    {
        if (settings.MaxCharacters != _settings.MaxCharacters)
            throw new ArgumentException($"maxCharacters can't change mid-Match ({_settings.MaxCharacters} -> {settings.MaxCharacters}); restart the game.", nameof(settings));
        _settings = settings;
        if (DataHash != StartingDataHash)
            Recordable = false;
    }

    /// <summary>
    /// Marks the Match as never usable for Replays or netplay (ADR 0010), e.g. one restarted by a Stage hot reload
    /// in a session that already ran on other data.
    /// </summary>
    public void MarkUnrecordable() => Recordable = false;

    static void CheckMoves(CharacterAttributes[] characters)
    {
        foreach (var c in characters)
            foreach (var slot in new[] { MoveSlot.Jab, MoveSlot.Tilt, MoveSlot.Aerial })
                if (c.Moves[slot].MaxHitGroup >= MaxHitGroups)
                    throw new ArgumentException($"{c.Name}'s {c.Moves[slot].Name} uses Hit Group {c.Moves[slot].MaxHitGroup}; at most {MaxHitGroups - 1} is allowed.", nameof(characters));
    }

    /// <summary>The Collision Box of a Character in its current action: (left, right, bottom, top).</summary>
    public Rect CollisionBox(int character)
    {
        ref readonly var c = ref State.Characters[character];
        return BoxAt(_characters[character], c.CurrentAction, c.PositionX, c.PositionY);
    }

    static Rect BoxAt(CharacterAttributes a, CharacterAction action, Fixed x, Fixed y)
    {
        var size = a.Box(CharacterActions.Box(action));
        var half = size.Width / Fixed.FromInt(2);
        return new Rect(x - half, x + half, y, y + size.Height);
    }

    /// <summary>Simulates one Tick. <paramref name="inputs"/>[i] drives Character i; missing inputs are neutral.</summary>
    public void Step(ReadOnlySpan<PlayerInput> inputs)
    {
        if (inputs.Length > State.MaxCharacters)
            throw new ArgumentException($"{inputs.Length} inputs for {State.MaxCharacters} Characters.", nameof(inputs));

        _eventCount = 0;
        if (State.Header.Result != 0)
        {
            State.Header.Tick++; // the Match is over: nothing moves
            return;
        }
        Array.Clear(_frozen);
        Array.Clear(_struck);

        for (var i = 0; i < _characters.Length; i++)
        {
            var input = i < inputs.Length ? inputs[i] : default;
            StepCharacter(i, input);
        }
        ResolveHits();
        ResolveBlastZones();

        // Frozen Characters don't advance; Hitstun and rebounds begun this Tick start counting after Hitlag.
        var characters = State.Characters;
        for (var i = 0; i < _characters.Length; i++)
            if (!_frozen[i] && !_struck[i])
                characters[i].ActionTick++;
        State.Header.Tick++;
    }

    void StepCharacter(int index, PlayerInput input)
    {
        ref var c = ref State.Characters[index];
        var a = _characters[index];

        if (CharacterActions.IsOut(c.CurrentAction))
        {
            if (c.CurrentAction == CharacterAction.KnockedOut && c.ActionTick >= c.ActionDuration)
                Respawn(ref c, index);
            RememberInput(ref c, input);
            return;
        }
        if (c.HitlagTicks > 0)
        {
            // Frozen in Hitlag: presses still go into the Buffer Window, nothing else happens.
            c.HitlagTicks--;
            _frozen[index] = true;
            UpdateBuffers(ref c, input);
            ExpireBuffers(ref c);
            RememberInput(ref c, input);
            return;
        }

        // Timers count down at the start of the Tick, so a value set during a Tick reads exactly at its end.
        if (c.IntangibleTicks > 0)
            c.IntangibleTicks--;
        if (c.LedgeCooldown > 0)
            c.LedgeCooldown--;

        UpdateBuffers(ref c, input);
        Think(ref c, a, index, input);
        Move(ref c, a);
        if (c.CurrentAction is CharacterAction.Airborne or CharacterAction.Helpless)
            TryGrabLedge(ref c, a, index);

        ExpireBuffers(ref c);
        RememberInput(ref c, input);
    }

    static void RememberInput(ref CharacterState c, PlayerInput input)
    {
        c.PreviousStickX = input.StickX;
        c.PreviousStickY = input.StickY;
        c.PreviousButtons = input.Buttons;
    }

    /// <summary>Puts a Character at its spawn point, standing if the spawn is on a platform top.</summary>
    void Spawn(ref CharacterState c, int index)
    {
        var spawn = _stage.Spawns[index];
        c = default;
        c.PositionX = spawn.X;
        c.PositionY = spawn.Y;
        c.Facing = spawn.Facing;
        c.Platform = -1;
        c.IgnoredPlatform = -1;
        c.Ledge = -1;
        c.CurrentAction = CharacterAction.Airborne;
        for (var p = 0; p < _platforms.Length; p++)
        {
            var platform = _platforms[p];
            if (spawn.Y == platform.Top && spawn.X >= platform.Left && spawn.X <= platform.Right)
            {
                c.Platform = p;
                c.CurrentAction = CharacterAction.Idle;
                break;
            }
        }
    }

    /// <summary>A state block with this Match's layout, for holding Rollback snapshots.</summary>
    public MatchState CreateSnapshotBuffer() => new(State.MaxCharacters);

    public void SaveSnapshot(MatchState into) => State.CopyTo(into);

    public void RestoreSnapshot(MatchState from) => from.CopyTo(State);
}

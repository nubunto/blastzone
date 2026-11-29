using System;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

/// <summary>Which of a Character's moves. Stored as an int in <see cref="CharacterState.Move"/>.</summary>
public enum MoveSlot { Jab, Tilt, Aerial }

/// <summary>
/// One Hitbox of a Move Definition (glossary: Hitbox). Active on move Ticks <see cref="ActiveFrom"/> to
/// <see cref="ActiveTo"/> inclusive, counted from 0 on the Tick the move starts. The shape is relative to the
/// Ground Probe for a Character facing right, like a Hurtbox; <see cref="Angle"/> is in degrees, 0 pointing
/// forward and 90 up, mirrored with the attacker's facing.
/// </summary>
public readonly record struct HitboxDefinition(
    int HitGroup,
    int ActiveFrom,
    int ActiveTo,
    Capsule Shape,
    Fixed Damage,
    Fixed BaseKnockback,
    Fixed KnockbackGrowth,
    Fixed Angle,
    Fixed HitlagMultiplier);

/// <summary>
/// The data describing one move (ADR 0006): its frame data and Hitboxes, converted to fixed-point at load time.
/// <see cref="ContentHash"/> identifies the exact file content it came from, for Replays and netplay (ADR 0010).
/// </summary>
public sealed record MoveDefinition
{
    public required string Name { get; init; }
    /// <summary>True for an aerial: used in the air, ends airborne, and landing during it applies <see cref="LandingLagTicks"/>.</summary>
    public required bool Aerial { get; init; }
    public required int StartupTicks { get; init; }
    public required int ActiveTicks { get; init; }
    public required int RecoveryTicks { get; init; }
    /// <summary>Landing Lag when landing during this aerial; 0 for grounded moves.</summary>
    public required int LandingLagTicks { get; init; }
    public required HitboxDefinition[] Hitboxes { get; init; }
    /// <summary>64-bit FNV-1a of the Move Definition file's bytes.</summary>
    public required ulong ContentHash { get; init; }

    public int TotalTicks => StartupTicks + ActiveTicks + RecoveryTicks;

    /// <summary>The highest Hit Group id used, or -1 with no Hitboxes.</summary>
    public int MaxHitGroup
    {
        get
        {
            var max = -1;
            foreach (var h in Hitboxes)
                if (h.HitGroup > max)
                    max = h.HitGroup;
            return max;
        }
    }
}

/// <summary>The moves of one Character: a jab, one tilt and one aerial for the first vertical slice.</summary>
public sealed record MoveSet
{
    public required MoveDefinition Jab { get; init; }
    public required MoveDefinition Tilt { get; init; }
    public required MoveDefinition Aerial { get; init; }

    public MoveDefinition this[MoveSlot slot] => slot switch
    {
        MoveSlot.Jab => Jab,
        MoveSlot.Tilt => Tilt,
        MoveSlot.Aerial => Aerial,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    /// <summary>The content hashes folded in slot order, so any edit to any move changes it.</summary>
    public ulong ContentHash
    {
        get
        {
            var hash = 14695981039346656037UL;
            foreach (var move in new[] { Jab, Tilt, Aerial })
                for (var shift = 0; shift < 64; shift += 8)
                    hash = unchecked((hash ^ ((move.ContentHash >> shift) & 0xFF)) * 1099511628211UL);
            return hash;
        }
    }
}

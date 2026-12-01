using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

/// <summary>
/// Match-wide values a Game supplies to the Simulation (ADR 0005). Nothing here has a default in code:
/// the Game's settings data provides every value.
/// </summary>
public sealed record MatchSettings
{
    /// <summary>Identifies the exact file content these settings came from (ADR 0010); 0 when built in code.</summary>
    public ulong ContentHash { get; init; }
    /// <summary>Fixed capacity of the Character array (ADR 0011).</summary>
    public required int MaxCharacters { get; init; }
    public required StickSettings Stick { get; init; }
    public required BufferWindows Buffer { get; init; }
    public required AirDodgeSettings AirDodge { get; init; }
    public required LedgeSettings Ledge { get; init; }
    public required CombatSettings Combat { get; init; }
    public required StockSettings Stocks { get; init; }

    /// <summary>A grounded Character at or below this horizontal speed stops at an edge in Teeter instead of leaving it.</summary>
    public required Fixed TeeterMaxSpeed { get; init; }
    /// <summary>How close the Collision Box must be to a wall for a Wall Jump.</summary>
    public required Fixed WallJumpReach { get; init; }
}

/// <summary>Stick thresholds, in stick units (0 to 127).</summary>
public sealed record StickSettings
{
    /// <summary>Below this deflection the stick counts as neutral horizontally.</summary>
    public required int WalkThreshold { get; init; }
    /// <summary>A horizontal tap must reach this deflection (dash, Wall Jump).</summary>
    public required int TapThreshold { get; init; }
    /// <summary>A tap only counts if the previous Tick's deflection in that direction was below this.</summary>
    public required int TapOriginMax { get; init; }
    /// <summary>A down tap must reach this deflection (fast-fall, drop-through).</summary>
    public required int DownTapThreshold { get; init; }
    /// <summary>Deflection that picks a ledge option (getup, drop) while hanging.</summary>
    public required int LedgeThreshold { get; init; }
    /// <summary>Deflection below which a directional Air Dodge is neutral.</summary>
    public required int AirDodgeThreshold { get; init; }
}

/// <summary>Buffer Window per action type, in Ticks (glossary: Buffer Window).</summary>
public sealed record BufferWindows
{
    public required int Jump { get; init; }
    /// <summary>Air Dodge and ledge roll.</summary>
    public required int Shield { get; init; }
    /// <summary>Horizontal taps: dash, Dash Dance, Wall Jump.</summary>
    public required int Dash { get; init; }
    /// <summary>Down taps: fast-fall, drop-through.</summary>
    public required int Down { get; init; }
    /// <summary>Attack presses: jab, tilt, aerial.</summary>
    public required int Attack { get; init; }
}

/// <summary>The knobs Air Dodge presets (Melee, Ultimate, Rivals 2 style) are built from, as data.</summary>
public sealed record AirDodgeSettings
{
    /// <summary>True: the stick picks one of 8 directions. False: always neutral (no movement).</summary>
    public required bool Directional { get; init; }
    /// <summary>True: velocity is set to zero when the Air Dodge ends.</summary>
    public required bool ZeroVelocityAtEnd { get; init; }
    /// <summary>True: the Character is Helpless after the Air Dodge until it lands or grabs a ledge.</summary>
    public required bool HelplessAfter { get; init; }
}

public sealed record LedgeSettings
{
    /// <summary>Ledge Trump: a newcomer takes an occupied ledge. Off: Ledge Hog blocks the newcomer.</summary>
    public required bool Trump { get; init; }
    /// <summary>Intangibility on the first ledge grab since landing.</summary>
    public required int IntangibilityTicks { get; init; }
    /// <summary>Each regrab since landing gives this many fewer Intangibility Ticks.</summary>
    public required int RegrabIntangibilityShrinkTicks { get; init; }
    /// <summary>Intangibility left over from the ledge is kept for at most this many Ticks after dropping or jumping off.</summary>
    public required int ExitIntangibilityTicks { get; init; }
    /// <summary>Ticks after dropping or jumping off before the Character can grab a ledge again.</summary>
    public required int RegrabCooldownTicks { get; init; }
    /// <summary>Velocity given to a trumped holder, pointing away from the Stage.</summary>
    public required Fixed TrumpVelocityX { get; init; }
    public required Fixed TrumpVelocityY { get; init; }
    /// <summary>Ticks a trumped holder can't act.</summary>
    public required int TrumpStunTicks { get; init; }
    /// <summary>Ticks after being trumped before the Character can grab a ledge again.</summary>
    public required int TrumpRegrabCooldownTicks { get; init; }
}

/// <summary>
/// The knobs of hit resolution (ADR 0005). Knockback uses the standard platform-fighter formula with every
/// coefficient here: with p the target's % after the hit, d the damage, w the target's weight and g the growth,
/// knockback = ((((p / PercentDivisor + p * d / DamageDivisor) * WeightNumerator / (w + WeightOffset)) * Multiplier
/// + Additive) * g / GrowthDivisor) + base knockback.
/// </summary>
public sealed record CombatSettings
{
    public required Fixed PercentDivisor { get; init; }
    public required Fixed DamageDivisor { get; init; }
    public required Fixed WeightNumerator { get; init; }
    public required Fixed WeightOffset { get; init; }
    public required Fixed Multiplier { get; init; }
    public required Fixed Additive { get; init; }
    public required Fixed GrowthDivisor { get; init; }
    /// <summary>Launch speed in units per Tick for each point of knockback.</summary>
    public required Fixed LaunchSpeedPerKnockback { get; init; }
    /// <summary>Launch speed lost every Tick, along the launch direction.</summary>
    public required Fixed LaunchDecay { get; init; }
    /// <summary>Hitstun Ticks = floor(knockback * this).</summary>
    public required Fixed HitstunPerKnockback { get; init; }
    /// <summary>Hitlag Ticks = floor((damage / HitlagDamageDivisor + HitlagBase) * Hitbox multiplier), at most HitlagMaxTicks.</summary>
    public required Fixed HitlagDamageDivisor { get; init; }
    public required Fixed HitlagBase { get; init; }
    public required int HitlagMaxTicks { get; init; }
    /// <summary>Hitboxes whose damage differs by at most this much Clank: both attacks are cancelled.</summary>
    public required Fixed ClankDamageThreshold { get; init; }
    /// <summary>Hitlag on both Characters when their Hitboxes collide.</summary>
    public required int ClankHitlagTicks { get; init; }
    /// <summary>Ticks a Character whose attack was cancelled by a Hitbox collision can't act.</summary>
    public required int ReboundTicks { get; init; }
    /// <summary>False: aerial Hitboxes never collide with other Hitboxes, so those overlaps can only Trade.</summary>
    public required bool AerialsClank { get; init; }
}

/// <summary>Stocks and respawning (glossary: Stock, Knockout, Respawn Platform).</summary>
public sealed record StockSettings
{
    public required int Stocks { get; init; }
    /// <summary>Ticks between a Knockout and appearing on the Respawn Platform.</summary>
    public required int RespawnDelayTicks { get; init; }
    /// <summary>Longest a Character can stay on the Respawn Platform before it drops.</summary>
    public required int RespawnPlatformTicks { get; init; }
    /// <summary>Intangibility given on appearing on the Respawn Platform.</summary>
    public required int RespawnIntangibilityTicks { get; init; }
}

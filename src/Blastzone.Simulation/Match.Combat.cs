using System;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

// Hits, Clank, Trade, Knockouts, Stocks and respawning. Every Tick, all Characters move first; then every hit
// is found from that state and applied at once, so two Characters hitting each other on one Tick both get hit
// (Trade); then Blast Zones are checked.
public sealed partial class Match
{
    /// <summary>Hit Groups per move the <see cref="CharacterState.HitGroupsHit"/> mask has room for, per target.</summary>
    public const int MaxHitGroups = 16;

    readonly SimulationEvent[] _events;
    int _eventCount;
    /// <summary>Per Tick, not state: Characters that spent this Tick frozen in Hitlag.</summary>
    readonly bool[] _frozen;
    /// <summary>Per Tick, not state: Characters whose Hitstun or rebound began this Tick and starts counting after Hitlag.</summary>
    readonly bool[] _struck;

    /// <summary>The events of the last Tick simulated (ADR 0014).</summary>
    public ReadOnlySpan<SimulationEvent> Events => _events.AsSpan(0, _eventCount);

    void Emit(SimulationEventKind kind, int character, int other, Fixed value)
    {
        if (_eventCount < _events.Length)
            _events[_eventCount++] = new SimulationEvent(State.Header.Tick, kind, character, other, value);
    }

    /// <summary>
    /// The standard platform-fighter knockback formula, with every coefficient a setting:
    /// ((((p / A + p * d / B) * C / (w + D)) * E + F) * g / G) + b, with p the target's % after the hit.
    /// </summary>
    public static Fixed Knockback(CombatSettings s, Fixed percentAfter, Fixed damage, Fixed weight, Fixed growth, Fixed baseKnockback)
    {
        var p = percentAfter;
        var scaled = (p / s.PercentDivisor + p * damage / s.DamageDivisor) * s.WeightNumerator / (weight + s.WeightOffset);
        return (scaled * s.Multiplier + s.Additive) * growth / s.GrowthDivisor + baseKnockback;
    }

    /// <summary>Hitlag Ticks for a Hitbox: floor((d / divisor + base) * multiplier), capped.</summary>
    public static int Hitlag(CombatSettings s, HitboxDefinition hitbox)
    {
        var ticks = ((hitbox.Damage / s.HitlagDamageDivisor + s.HitlagBase) * hitbox.HitlagMultiplier).FloorToInt();
        return ticks < s.HitlagMaxTicks ? ticks : s.HitlagMaxTicks;
    }

    MoveDefinition CurrentMove(int index) => _characters[index].Moves[(MoveSlot)State.Characters[index].Move];

    static bool IsAttacking(in CharacterState c) => c.CurrentAction is CharacterAction.Attack or CharacterAction.AerialAttack;

    static bool IsActive(in CharacterState c, HitboxDefinition h) => c.ActionTick >= h.ActiveFrom && c.ActionTick <= h.ActiveTo;

    /// <summary>A shape relative to the Ground Probe, facing right, placed in the world.</summary>
    static Capsule ToWorld(Capsule local, in CharacterState c)
    {
        var f = Fixed.FromInt(c.Facing);
        return new Capsule(c.PositionX + local.X1 * f, c.PositionY + local.Y1, c.PositionX + local.X2 * f, c.PositionY + local.Y2, local.Radius);
    }

    /// <summary>Writes the world-space Hitboxes active this Tick for <paramref name="character"/>; returns how many.</summary>
    public int ActiveHitboxes(int character, Span<Capsule> into)
    {
        ref readonly var c = ref State.Characters[character];
        if (!IsAttacking(c))
            return 0;
        var count = 0;
        foreach (var h in CurrentMove(character).Hitboxes)
            if (IsActive(c, h) && count < into.Length)
                into[count++] = ToWorld(h.Shape, c);
        return count;
    }

    bool CanHit(int i) => IsAttacking(State.Characters[i]) && !_frozen[i];

    bool HitsHurtbox(Capsule hitbox, int target)
    {
        ref readonly var t = ref State.Characters[target];
        foreach (var h in _characters[target].Hurtboxes)
            if (Geometry.Overlaps(hitbox, ToWorld(h, t)))
                return true;
        return false;
    }

    void ResolveHits()
    {
        var n = _characters.Length;
        var characters = State.Characters;
        Span<bool> cancelled = stackalloc bool[n];

        // Clank first: attacking Hitboxes that meet cancel the weaker attack, or both when close in damage.
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++)
            {
                if (!CanHit(i) || !CanHit(j))
                    continue;
                var mi = CurrentMove(i);
                var mj = CurrentMove(j);
                if (!_settings.Combat.AerialsClank && (mi.Aerial || mj.Aerial))
                    continue;
                if (!FirstClash(i, mi, j, mj, out var di, out var dj))
                    continue;
                var diff = di - dj;
                if (diff < Fixed.Zero)
                    diff = -diff;
                var close = diff <= _settings.Combat.ClankDamageThreshold;
                cancelled[i] |= close || di < dj;
                cancelled[j] |= close || dj < di;
                Emit(SimulationEventKind.Clank, i, j, Fixed.Zero);
                foreach (var k in (ReadOnlySpan<int>)[i, j])
                {
                    ref var c = ref characters[k];
                    c.HitlagTicks = Max(c.HitlagTicks, _settings.Combat.ClankHitlagTicks);
                }
            }
        for (var k = 0; k < n; k++)
            if (cancelled[k])
                Rebound(k);

        // Then every hit, found from the same state and applied together (Trade).
        Span<int> hitAttacker = stackalloc int[n * n];
        Span<int> hitTarget = stackalloc int[n * n];
        Span<int> hitBox = stackalloc int[n * n];
        var hits = 0;
        for (var i = 0; i < n; i++)
        {
            if (cancelled[i] || !CanHit(i))
                continue;
            ref readonly var attacker = ref characters[i];
            var boxes = CurrentMove(i).Hitboxes;
            for (var j = 0; j < n; j++)
            {
                if (j == i || CharacterActions.IsOut(characters[j].CurrentAction) || characters[j].IntangibleTicks > 0)
                    continue;
                for (var b = 0; b < boxes.Length; b++)
                {
                    var h = boxes[b];
                    if (!IsActive(attacker, h) || (attacker.HitGroupsHit & HitBit(j, h.HitGroup)) != 0)
                        continue;
                    if (!HitsHurtbox(ToWorld(h.Shape, attacker), j))
                        continue;
                    // The first listed Hitbox that connects wins; one hit per attacker and target per Tick.
                    hitAttacker[hits] = i;
                    hitTarget[hits] = j;
                    hitBox[hits] = b;
                    hits++;
                    break;
                }
            }
        }
        for (var k = 0; k < hits; k++)
            ApplyHit(hitAttacker[k], hitTarget[k], CurrentMove(hitAttacker[k]).Hitboxes[hitBox[k]]);
    }

    /// <summary>The first pair of active Hitboxes of two attacks that overlap, in listed order.</summary>
    bool FirstClash(int i, MoveDefinition mi, int j, MoveDefinition mj, out Fixed damageI, out Fixed damageJ)
    {
        ref readonly var ci = ref State.Characters[i];
        ref readonly var cj = ref State.Characters[j];
        foreach (var hi in mi.Hitboxes)
        {
            if (!IsActive(ci, hi))
                continue;
            foreach (var hj in mj.Hitboxes)
            {
                if (IsActive(cj, hj) && Geometry.Overlaps(ToWorld(hi.Shape, ci), ToWorld(hj.Shape, cj)))
                {
                    damageI = hi.Damage;
                    damageJ = hj.Damage;
                    return true;
                }
            }
        }
        damageI = damageJ = Fixed.Zero;
        return false;
    }

    static int Max(int a, int b) => a > b ? a : b;

    static ulong HitBit(int target, int hitGroup) => 1UL << (target * MaxHitGroups + hitGroup);

    void Rebound(int index)
    {
        ref var c = ref State.Characters[index];
        var grounded = CharacterActions.IsGrounded(c.CurrentAction);
        Enter(ref c, grounded ? CharacterAction.Rebound : CharacterAction.AirRebound, _settings.Combat.ReboundTicks);
        _struck[index] = true;
    }

    void ApplyHit(int attackerIndex, int targetIndex, HitboxDefinition h)
    {
        var s = _settings.Combat;
        ref var attacker = ref State.Characters[attackerIndex];
        ref var target = ref State.Characters[targetIndex];
        attacker.HitGroupsHit |= HitBit(targetIndex, h.HitGroup);

        target.Damage += h.Damage;
        var knockback = Knockback(s, target.Damage, h.Damage, _characters[targetIndex].Weight, h.KnockbackGrowth, h.BaseKnockback);
        var hitlag = Hitlag(s, h);
        attacker.HitlagTicks = Max(attacker.HitlagTicks, hitlag);
        target.HitlagTicks = Max(target.HitlagTicks, hitlag);

        // The angle points forward from the attacker: mirrored when it faces left.
        var degrees = attacker.Facing > 0 ? h.Angle : Fixed.FromInt(180) - h.Angle;
        var radians = degrees * FixedMath.Pi / Fixed.FromInt(180);
        var speed = knockback * s.LaunchSpeedPerKnockback;
        var kx = speed * FixedMath.Cos(radians);
        var ky = speed * FixedMath.Sin(radians);
        var hitstun = (knockback * s.HitstunPerKnockback).FloorToInt();

        target.VelocityX = Fixed.Zero;
        target.VelocityY = Fixed.Zero;
        target.FastFalling = 0;
        if (CharacterActions.IsGrounded(target.CurrentAction) && target.Platform >= 0 && ky <= Fixed.Zero)
        {
            ky = Fixed.Zero;
            Enter(ref target, CharacterAction.GroundHitstun, hitstun);
        }
        else
        {
            target.Platform = -1;
            target.Ledge = -1;
            Enter(ref target, CharacterAction.Hitstun, hitstun);
        }
        target.KnockbackX = kx;
        target.KnockbackY = ky;
        _struck[targetIndex] = true;
        Emit(SimulationEventKind.Hit, attackerIndex, targetIndex, h.Damage);
    }

    /// <summary>Loses knockback speed along its direction; the setting is speed per Tick.</summary>
    void DecayKnockback(ref CharacterState c)
    {
        if (c.KnockbackX == Fixed.Zero && c.KnockbackY == Fixed.Zero)
            return;
        var speed = FixedMath.Sqrt(c.KnockbackX * c.KnockbackX + c.KnockbackY * c.KnockbackY);
        var decay = _settings.Combat.LaunchDecay;
        if (speed <= decay)
        {
            c.KnockbackX = Fixed.Zero;
            c.KnockbackY = Fixed.Zero;
            return;
        }
        var scale = (speed - decay) / speed;
        c.KnockbackX *= scale;
        c.KnockbackY *= scale;
    }

    void ResolveBlastZones()
    {
        var characters = State.Characters;
        var anyKnockout = false;
        for (var i = 0; i < _characters.Length; i++)
        {
            ref var c = ref characters[i];
            if (CharacterActions.IsOut(c.CurrentAction) || _stage.BlastZone.Contains(c.PositionX, c.PositionY))
                continue;
            KnockOut(ref c, i);
            anyKnockout = true;
        }
        if (anyKnockout)
            CheckMatchEnd();
    }

    void KnockOut(ref CharacterState c, int index)
    {
        var stocks = c.Stocks - 1;
        var (stickX, stickY, buttons) = (c.PreviousStickX, c.PreviousStickY, c.PreviousButtons);
        var respawn = _stage.Respawns[index];
        c = default;
        c.Stocks = stocks;
        c.PreviousStickX = stickX;
        c.PreviousStickY = stickY;
        c.PreviousButtons = buttons;
        c.PositionX = respawn.X;
        c.PositionY = respawn.Y;
        c.Facing = respawn.Facing;
        c.Platform = -1;
        c.IgnoredPlatform = -1;
        c.Ledge = -1;
        Enter(ref c, stocks > 0 ? CharacterAction.KnockedOut : CharacterAction.Eliminated, _settings.Stocks.RespawnDelayTicks);
        Emit(SimulationEventKind.Knockout, index, -1, Fixed.FromInt(stocks));
    }

    /// <summary>Puts a knocked-out Character on its Respawn Platform, with Intangibility.</summary>
    void Respawn(ref CharacterState c, int index)
    {
        var respawn = _stage.Respawns[index];
        c.PositionX = respawn.X;
        c.PositionY = respawn.Y;
        c.Facing = respawn.Facing;
        c.VelocityX = Fixed.Zero;
        c.VelocityY = Fixed.Zero;
        c.IntangibleTicks = _settings.Stocks.RespawnIntangibilityTicks;
        Enter(ref c, CharacterAction.RespawnPlatform, _settings.Stocks.RespawnPlatformTicks);
        Emit(SimulationEventKind.Respawn, index, -1, Fixed.Zero);
    }

    /// <summary>The Match ends when at most one Player has Stocks left (or, alone, when that Player has none).</summary>
    void CheckMatchEnd()
    {
        var alive = 0;
        var winner = -1;
        for (var i = 0; i < _characters.Length; i++)
            if (State.Characters[i].Stocks > 0)
            {
                alive++;
                winner = i;
            }
        var over = _characters.Length > 1 ? alive <= 1 : alive == 0;
        if (!over)
            return;
        State.Header.Result = winner >= 0 ? winner + 1 : -1;
        Emit(SimulationEventKind.MatchEnd, winner, -1, Fixed.Zero);
    }
}

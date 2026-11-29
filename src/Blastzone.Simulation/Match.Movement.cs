using Blastzone.Simulation.Numerics;

namespace Blastzone.Simulation;

// Per-Tick Character logic: Think picks the action and sets velocity from input, Move applies velocity and
// resolves Stage collision.
public sealed partial class Match
{
    static void Enter(ref CharacterState c, CharacterAction action, int duration = 0)
    {
        c.CurrentAction = action;
        c.ActionTick = 0;
        c.ActionDuration = duration;
    }

    /// <summary>Records presses and taps of this Tick into the Buffer Window counters.</summary>
    void UpdateBuffers(ref CharacterState c, PlayerInput input)
    {
        var stick = _settings.Stick;
        if (input.StickX >= stick.TapThreshold && c.PreviousStickX < stick.TapOriginMax)
        {
            c.BufferedTapRight = BufferTicks(_settings.Buffer.Dash);
            c.BufferedTapLeft = 0;
        }
        if (input.StickX <= -stick.TapThreshold && -c.PreviousStickX < stick.TapOriginMax)
        {
            c.BufferedTapLeft = BufferTicks(_settings.Buffer.Dash);
            c.BufferedTapRight = 0;
        }
        if (input.StickY <= -stick.DownTapThreshold && -c.PreviousStickY < stick.TapOriginMax)
            c.BufferedTapDown = BufferTicks(_settings.Buffer.Down);
        if (input.Holds(InputButtons.Jump) && (c.PreviousButtons & InputButtons.Jump) == 0)
            c.BufferedJump = BufferTicks(_settings.Buffer.Jump);
        if (input.Holds(InputButtons.Shield) && (c.PreviousButtons & InputButtons.Shield) == 0)
            c.BufferedShield = BufferTicks(_settings.Buffer.Shield);
        if (input.Holds(InputButtons.Attack) && (c.PreviousButtons & InputButtons.Attack) == 0)
            c.BufferedAttack = BufferTicks(_settings.Buffer.Attack);
    }

    /// <summary>
    /// Counter value for a fresh press: usable on the Tick it happens and for <paramref name="window"/> Ticks after,
    /// since counters count down at the end of every Tick.
    /// </summary>
    static int BufferTicks(int window) => window + 1;

    static void ExpireBuffers(ref CharacterState c)
    {
        if (c.BufferedJump > 0) c.BufferedJump--;
        if (c.BufferedShield > 0) c.BufferedShield--;
        if (c.BufferedTapLeft > 0) c.BufferedTapLeft--;
        if (c.BufferedTapRight > 0) c.BufferedTapRight--;
        if (c.BufferedTapDown > 0) c.BufferedTapDown--;
        if (c.BufferedAttack > 0) c.BufferedAttack--;
    }

    /// <summary>The buffered horizontal tap direction (-1, +1), or 0 if none.</summary>
    static int BufferedTap(in CharacterState c) => c.BufferedTapRight > 0 ? 1 : c.BufferedTapLeft > 0 ? -1 : 0;

    static void ConsumeTap(ref CharacterState c)
    {
        c.BufferedTapLeft = 0;
        c.BufferedTapRight = 0;
    }

    void Think(ref CharacterState c, CharacterAttributes a, int index, PlayerInput input)
    {
        var walk = _settings.Stick.WalkThreshold;

        // Timed transitions first, so the next action already runs on this Tick.
        switch (c.CurrentAction)
        {
            case CharacterAction.Landing:
                if (c.ActionTick >= c.ActionDuration)
                    Enter(ref c, CharacterAction.Idle);
                break;
            case CharacterAction.Dash:
                if (c.ActionTick >= a.DashTicks)
                    Enter(ref c, input.StickX * c.Facing >= walk ? CharacterAction.Run : CharacterAction.Idle);
                break;
            case CharacterAction.RunTurn:
                if (c.ActionTick >= c.ActionDuration)
                {
                    c.Facing = -c.Facing;
                    Enter(ref c, input.StickX * c.Facing >= walk ? CharacterAction.Run : CharacterAction.Idle);
                }
                break;
            case CharacterAction.JumpSquat:
                if (c.ActionTick >= a.JumpSquatTicks)
                {
                    // Still holding jump at take-off: full hop. Released: short hop.
                    var height = input.Holds(InputButtons.Jump) ? a.FullHopHeight : a.ShortHopHeight;
                    c.VelocityY = a.JumpVelocity(height);
                    c.Platform = -1;
                    Enter(ref c, CharacterAction.Airborne);
                    return; // the take-off Tick moves at full jump speed, gravity starts next Tick
                }
                ApplyTraction(ref c, a);
                return;
            case CharacterAction.AirDodge:
                if (c.ActionTick >= a.AirDodgeTicks)
                {
                    if (_settings.AirDodge.ZeroVelocityAtEnd)
                    {
                        c.VelocityX = Fixed.Zero;
                        c.VelocityY = Fixed.Zero;
                    }
                    Enter(ref c, _settings.AirDodge.HelplessAfter ? CharacterAction.Helpless : CharacterAction.Airborne);
                }
                break;
        }

        switch (c.CurrentAction)
        {
            case CharacterAction.Trumped or CharacterAction.Hitstun or CharacterAction.AirRebound:
                if (c.ActionTick >= c.ActionDuration)
                    Enter(ref c, CharacterAction.Airborne);
                break;
            case CharacterAction.GroundHitstun or CharacterAction.Rebound:
                if (c.ActionTick >= c.ActionDuration)
                    Enter(ref c, CharacterAction.Idle);
                break;
            case CharacterAction.Attack:
                if (c.ActionTick >= a.Moves[(MoveSlot)c.Move].TotalTicks)
                    Enter(ref c, CharacterAction.Idle);
                break;
            case CharacterAction.AerialAttack:
                if (c.ActionTick >= a.Moves[(MoveSlot)c.Move].TotalTicks)
                    Enter(ref c, CharacterAction.Airborne);
                break;
            case CharacterAction.RespawnPlatform:
                // Held still until its Timer runs out or the Player does anything; then it drops away.
                if (c.ActionTick < c.ActionDuration && !AnyInput(input))
                {
                    c.VelocityX = Fixed.Zero;
                    c.VelocityY = Fixed.Zero;
                    return;
                }
                Enter(ref c, CharacterAction.Airborne);
                break;
        }

        if (CharacterActions.IsOnLedge(c.CurrentAction))
            ThinkLedge(ref c, a, input);
        else if (CharacterActions.IsGrounded(c.CurrentAction))
            ThinkGround(ref c, a, input);
        else
            ThinkAir(ref c, a, input);
    }

    bool AnyInput(PlayerInput input)
    {
        var walk = _settings.Stick.WalkThreshold;
        return input.Buttons != 0 || input.StickX >= walk || input.StickX <= -walk || input.StickY >= walk || input.StickY <= -walk;
    }

    static void StartMove(ref CharacterState c, MoveSlot slot, CharacterAction action)
    {
        c.BufferedAttack = 0;
        c.Move = (int)slot;
        c.HitGroupsHit = 0;
        Enter(ref c, action);
    }

    void ThinkGround(ref CharacterState c, CharacterAttributes a, PlayerInput input)
    {
        var walk = _settings.Stick.WalkThreshold;
        var action = c.CurrentAction;
        var actionable = action is CharacterAction.Idle or CharacterAction.Walk or CharacterAction.Teeter;

        if (c.BufferedJump > 0 && (actionable || action is CharacterAction.Dash or CharacterAction.Run or CharacterAction.RunTurn))
        {
            c.BufferedJump = 0;
            Enter(ref c, CharacterAction.JumpSquat);
            ApplyTraction(ref c, a);
            return;
        }

        if (c.BufferedAttack > 0 && actionable)
        {
            // Jab with a neutral stick; past the walk threshold, a tilt toward the stick.
            if (input.StickX >= walk || input.StickX <= -walk)
            {
                c.Facing = input.StickX > 0 ? 1 : -1;
                StartMove(ref c, MoveSlot.Tilt, CharacterAction.Attack);
            }
            else
                StartMove(ref c, MoveSlot.Jab, CharacterAction.Attack);
            ApplyTraction(ref c, a);
            return;
        }

        if (actionable || action == CharacterAction.Dash)
        {
            var tap = BufferedTap(c);
            if (tap != 0 && (actionable || tap == -c.Facing))
            {
                // A dash, or a Dash Dance turnaround during the initial dash.
                ConsumeTap(ref c);
                c.Facing = tap;
                c.VelocityX = Fixed.FromInt(tap) * a.DashInitialSpeed;
                Enter(ref c, CharacterAction.Dash);
                return;
            }
        }

        if (c.BufferedTapDown > 0 && actionable && !_platforms[c.Platform].Solid)
        {
            // Drop through the platform: ignore it for landing until the Ground Probe is below it.
            c.BufferedTapDown = 0;
            c.IgnoredPlatform = c.Platform;
            c.Platform = -1;
            Enter(ref c, CharacterAction.Airborne);
            return;
        }

        switch (action)
        {
            case CharacterAction.Idle:
                if (input.StickX >= walk || input.StickX <= -walk)
                {
                    Enter(ref c, CharacterAction.Walk);
                    Walk(ref c, a, input);
                }
                else
                    ApplyTraction(ref c, a);
                break;
            case CharacterAction.Walk:
                if (input.StickX >= walk || input.StickX <= -walk)
                    Walk(ref c, a, input);
                else
                {
                    Enter(ref c, CharacterAction.Idle);
                    ApplyTraction(ref c, a);
                }
                break;
            case CharacterAction.Teeter:
                // Standing at an edge. Only walking away from it (or a dash, jump...) leaves Teeter.
                if (input.StickX * TeeterSide(c) <= -walk)
                {
                    Enter(ref c, CharacterAction.Walk);
                    Walk(ref c, a, input);
                }
                else
                    c.VelocityX = Fixed.Zero;
                break;
            case CharacterAction.Dash:
                if (c.ActionTick > 0)
                    c.VelocityX = FixedMath.MoveToward(c.VelocityX, Fixed.FromInt(c.Facing) * a.RunSpeed, a.RunAcceleration);
                break;
            case CharacterAction.Run:
                if (input.StickX * c.Facing >= walk)
                    c.VelocityX = FixedMath.MoveToward(c.VelocityX, Fixed.FromInt(c.Facing) * a.RunSpeed, a.RunAcceleration);
                else
                {
                    Enter(ref c, input.StickX * c.Facing <= -walk ? CharacterAction.RunTurn : CharacterAction.Idle, a.RunTurnTicks);
                    ApplyTraction(ref c, a);
                }
                break;
            default:
                ApplyTraction(ref c, a);
                break;
        }
    }

    /// <summary>Which edge of its platform a teetering Character stands at: -1 left, +1 right.</summary>
    int TeeterSide(in CharacterState c) => c.PositionX >= _platforms[c.Platform].Right ? 1 : -1;

    static void Walk(ref CharacterState c, CharacterAttributes a, PlayerInput input)
    {
        var direction = input.StickX > 0 ? 1 : -1;
        c.Facing = direction;
        var deflection = input.StickX > 0 ? input.StickX : -input.StickX;
        var target = Fixed.FromInt(direction) * a.WalkSpeed * Fixed.FromInt(deflection) / Fixed.FromInt(sbyte.MaxValue);
        var faster = direction > 0 ? c.VelocityX > target : c.VelocityX < target;
        c.VelocityX = FixedMath.MoveToward(c.VelocityX, target, faster ? a.Traction : a.WalkAcceleration);
    }

    void ThinkAir(ref CharacterState c, CharacterAttributes a, PlayerInput input)
    {
        if (c.CurrentAction == CharacterAction.Airborne)
        {
            var tap = BufferedTap(c);
            if (a.CanWallJump && tap != 0 && WallWithinReach(c, a, tap))
            {
                ConsumeTap(ref c);
                c.Facing = -tap;
                c.FastFalling = 0;
                c.VelocityX = Fixed.FromInt(-tap) * a.WallJumpSpeedX;
                c.VelocityY = a.WallJumpSpeedY;
                return;
            }
            if (c.BufferedJump > 0 && c.JumpsUsed < a.AirJumps)
            {
                c.BufferedJump = 0;
                c.JumpsUsed++;
                c.FastFalling = 0;
                c.VelocityY = a.JumpVelocity(a.DoubleJumpHeight);
                c.VelocityX = DriftTarget(a, input);
                return; // like take-off, the jump Tick moves at full jump speed
            }
            if (c.BufferedAttack > 0)
                StartMove(ref c, MoveSlot.Aerial, CharacterAction.AerialAttack);
            else if (c.BufferedShield > 0 && c.AirDodgeUsed == 0)
            {
                c.BufferedShield = 0;
                StartAirDodge(ref c, a, input);
                return;
            }
            if (c.BufferedTapDown > 0 && c.VelocityY <= Fixed.Zero && c.FastFalling == 0)
            {
                c.BufferedTapDown = 0;
                c.FastFalling = 1;
            }
        }

        else if (c.CurrentAction is CharacterAction.Hitstun or CharacterAction.AirRebound)
        {
            // No drift and no actions: only gravity acts on the Character's own velocity.
            ApplyGravity(ref c, a);
            return;
        }

        else if (c.CurrentAction == CharacterAction.AirDodge)
        {
            // Dodge velocity is plain velocity: it decays, ignores gravity, and carries into a landing
            // (wavedash, waveland) like any other velocity would.
            if (c.ActionTick > 0)
            {
                c.VelocityX *= a.AirDodgeDecay;
                c.VelocityY *= a.AirDodgeDecay;
            }
            return;
        }

        Drift(ref c, a, input);
        ApplyGravity(ref c, a);
    }

    void StartAirDodge(ref CharacterState c, CharacterAttributes a, PlayerInput input)
    {
        c.AirDodgeUsed = 1;
        c.FastFalling = 0;
        var (dx, dy) = _settings.AirDodge.Directional ? EightWayDirection(input) : (0, 0);
        var speed = dx != 0 && dy != 0 ? a.AirDodgeSpeed * FixedMath.Sqrt(Fixed.Half) : a.AirDodgeSpeed;
        c.VelocityX = Fixed.FromInt(dx) * speed;
        c.VelocityY = Fixed.FromInt(dy) * speed;
        c.IntangibleTicks = c.IntangibleTicks > a.AirDodgeIntangibilityTicks ? c.IntangibleTicks : a.AirDodgeIntangibilityTicks;
        Enter(ref c, CharacterAction.AirDodge);
    }

    /// <summary>The stick snapped to one of 8 directions, or (0, 0) below the Air Dodge threshold.</summary>
    (int x, int y) EightWayDirection(PlayerInput input)
    {
        int ax = input.StickX < 0 ? -input.StickX : input.StickX;
        int ay = input.StickY < 0 ? -input.StickY : input.StickY;
        if (ax < _settings.Stick.AirDodgeThreshold && ay < _settings.Stick.AirDodgeThreshold)
            return (0, 0);
        // Sector edges at 22.5 degrees from each axis: tan(22.5) ~ 0.4142. Geometry, not a gameplay value.
        var x = ax * 10000 >= ay * 4142 ? (input.StickX < 0 ? -1 : 1) : 0;
        var y = ay * 10000 >= ax * 4142 ? (input.StickY < 0 ? -1 : 1) : 0;
        return (x, y);
    }

    /// <summary>Whether a solid wall on <paramref name="side"/> (-1 left, +1 right) is within Wall Jump reach of the Collision Box.</summary>
    bool WallWithinReach(in CharacterState c, CharacterAttributes a, int side)
    {
        var box = BoxAt(a, c.CurrentAction, c.PositionX, c.PositionY);
        foreach (var p in _platforms)
        {
            if (!p.Solid || box.Top <= p.Bottom || box.Bottom >= p.Top)
                continue;
            var gap = side > 0 ? p.Left - box.Right : box.Left - p.Right;
            if (gap >= Fixed.Zero && gap <= _settings.WallJumpReach)
                return true;
        }
        return false;
    }

    Fixed DriftTarget(CharacterAttributes a, PlayerInput input)
    {
        var walk = _settings.Stick.WalkThreshold;
        if (input.StickX < walk && input.StickX > -walk)
            return Fixed.Zero;
        return a.AirSpeed * Fixed.FromInt(input.StickX) / Fixed.FromInt(sbyte.MaxValue);
    }

    /// <summary>Air control: accelerate toward the stick's share of air speed, air friction above it or with no stick.</summary>
    void Drift(ref CharacterState c, CharacterAttributes a, PlayerInput input)
    {
        var target = DriftTarget(a, input);
        var accelerating = target != Fixed.Zero
            && (target > Fixed.Zero ? c.VelocityX < target : c.VelocityX > target);
        c.VelocityX = FixedMath.MoveToward(c.VelocityX, target, accelerating ? a.AirAcceleration : a.AirFriction);
    }

    static void ApplyTraction(ref CharacterState c, CharacterAttributes a) =>
        c.VelocityX = FixedMath.MoveToward(c.VelocityX, Fixed.Zero, a.Traction);

    static void ApplyGravity(ref CharacterState c, CharacterAttributes a)
    {
        c.VelocityY = c.FastFalling != 0
            ? -a.FastFallSpeed
            : FixedMath.Max(c.VelocityY - a.Gravity, -a.MaxFallSpeed);
    }

    /// <summary>
    /// Moves by the Character's own velocity plus its knockback velocity, kept apart so knockback can decay on
    /// its own. A collision that stops the Character on an axis (landing, a wall, a ceiling) ends knockback on it.
    /// </summary>
    void Move(ref CharacterState c, CharacterAttributes a)
    {
        if (CharacterActions.IsOnLedge(c.CurrentAction))
        {
            c.KnockbackX = Fixed.Zero;
            c.KnockbackY = Fixed.Zero;
        }
        if (c.KnockbackX == Fixed.Zero && c.KnockbackY == Fixed.Zero)
        {
            MoveByVelocity(ref c, a);
            return;
        }
        var (kx, ky) = (c.KnockbackX, c.KnockbackY);
        var totalX = c.VelocityX + kx;
        var totalY = c.VelocityY + ky;
        c.VelocityX = totalX;
        c.VelocityY = totalY;
        MoveByVelocity(ref c, a);
        if (c.VelocityX == totalX)
            c.VelocityX = totalX - kx;
        else
            c.KnockbackX = Fixed.Zero;
        if (c.VelocityY == totalY)
            c.VelocityY = totalY - ky;
        else
            c.KnockbackY = Fixed.Zero;
        DecayKnockback(ref c);
    }

    void MoveByVelocity(ref CharacterState c, CharacterAttributes a)
    {
        if (CharacterActions.IsOnLedge(c.CurrentAction))
            MoveOnLedge(ref c, a);
        else if (CharacterActions.IsGrounded(c.CurrentAction))
            MoveGrounded(ref c, a);
        else
            MoveAirborne(ref c, a);
    }

    void MoveGrounded(ref CharacterState c, CharacterAttributes a)
    {
        c.PositionX += c.VelocityX;
        PushOutOfWalls(ref c, a);

        var platform = _platforms[c.Platform];
        if (c.PositionX >= platform.Left && c.PositionX <= platform.Right)
            return;

        // Attacks and rebounds stop at the edge. Slow movement stops there in Teeter; dashes, runs,
        // fast slides and Hitstun go off it.
        var stopsAtEdge = c.CurrentAction is CharacterAction.Attack or CharacterAction.Rebound;
        if (stopsAtEdge || (c.CurrentAction is not (CharacterAction.Dash or CharacterAction.Run or CharacterAction.GroundHitstun)
            && FixedMath.Abs(c.VelocityX) <= _settings.TeeterMaxSpeed))
        {
            c.PositionX = c.PositionX < platform.Left ? platform.Left : platform.Right;
            c.VelocityX = Fixed.Zero;
            if (!stopsAtEdge && c.CurrentAction != CharacterAction.Teeter)
                Enter(ref c, CharacterAction.Teeter);
            return;
        }

        // The Ground Probe left the platform: the Character leaves the edge (ADR 0009).
        c.Platform = -1;
        c.VelocityY = Fixed.Zero;
        if (c.CurrentAction == CharacterAction.GroundHitstun)
            Enter(ref c, CharacterAction.Hitstun, RemainingTicks(c));
        else
            Enter(ref c, CharacterAction.Airborne);
    }

    void MoveAirborne(ref CharacterState c, CharacterAttributes a)
    {
        c.PositionX += c.VelocityX;
        PushOutOfWalls(ref c, a);

        var previousY = c.PositionY;
        var previousTop = BoxAt(a, c.CurrentAction, c.PositionX, previousY).Top;
        c.PositionY += c.VelocityY;

        if (c.VelocityY <= Fixed.Zero)
        {
            var landOn = -1;
            for (var p = 0; p < _platforms.Length; p++)
            {
                var platform = _platforms[p];
                if (p == c.IgnoredPlatform || c.PositionX < platform.Left || c.PositionX > platform.Right)
                    continue;
                if (previousY >= platform.Top && c.PositionY <= platform.Top
                    && (landOn < 0 || platform.Top > _platforms[landOn].Top))
                    landOn = p;
            }
            if (landOn >= 0)
            {
                Land(ref c, a, landOn);
                return;
            }
        }
        else
        {
            var box = BoxAt(a, c.CurrentAction, c.PositionX, c.PositionY);
            foreach (var platform in _platforms)
            {
                if (platform.Solid && Overlaps(box, platform) && previousTop <= platform.Bottom)
                {
                    c.PositionY = platform.Bottom - (box.Top - box.Bottom);
                    c.VelocityY = Fixed.Zero;
                    box = BoxAt(a, c.CurrentAction, c.PositionX, c.PositionY);
                }
            }
        }

        if (c.IgnoredPlatform >= 0 && c.PositionY < _platforms[c.IgnoredPlatform].Top)
            c.IgnoredPlatform = -1;

        // Falling past a corner with the Ground Probe outside the platform: the box slides off the side.
        PushOutOfWalls(ref c, a);
    }

    void Land(ref CharacterState c, CharacterAttributes a, int platform)
    {
        c.PositionY = _platforms[platform].Top;
        c.VelocityY = Fixed.Zero;
        c.Platform = platform;
        c.IgnoredPlatform = -1;
        c.JumpsUsed = 0;
        c.AirDodgeUsed = 0;
        c.FastFalling = 0;
        c.Regrabs = 0;
        c.Ledge = -1;

        if (c.CurrentAction == CharacterAction.Hitstun)
        {
            // Landing in Hitstun: vertical knockback ends (see Move) and the rest of the Hitstun slides on the ground.
            Enter(ref c, CharacterAction.GroundHitstun, RemainingTicks(c));
            return;
        }
        var lag = c.CurrentAction switch
        {
            CharacterAction.AerialAttack => a.Moves[(MoveSlot)c.Move].LandingLagTicks,
            CharacterAction.AirDodge => a.AirDodgeLandingTicks,
            CharacterAction.Helpless => a.HelplessLandingTicks,
            _ => a.LandingTicks,
        };
        if (lag > 0)
            Enter(ref c, CharacterAction.Landing, lag);
        else
            Enter(ref c, CharacterAction.Idle);
    }

    static int RemainingTicks(in CharacterState c) => c.ActionDuration > c.ActionTick ? c.ActionDuration - c.ActionTick : 0;

    static bool Overlaps(Rect box, Platform p) =>
        box.Right > p.Left && box.Left < p.Right && box.Top > p.Bottom && box.Bottom < p.Top;

    /// <summary>Pushes the Collision Box sideways out of any solid platform it overlaps.</summary>
    void PushOutOfWalls(ref CharacterState c, CharacterAttributes a)
    {
        foreach (var platform in _platforms)
        {
            if (!platform.Solid)
                continue;
            var box = BoxAt(a, c.CurrentAction, c.PositionX, c.PositionY);
            if (!Overlaps(box, platform))
                continue;
            var half = (box.Right - box.Left) / Fixed.FromInt(2);
            var center = (platform.Left + platform.Right) / Fixed.FromInt(2);
            if (c.PositionX < center)
            {
                c.PositionX = platform.Left - half;
                if (c.VelocityX > Fixed.Zero)
                    c.VelocityX = Fixed.Zero;
            }
            else
            {
                c.PositionX = platform.Right + half;
                if (c.VelocityX < Fixed.Zero)
                    c.VelocityX = Fixed.Zero;
            }
        }
    }
}

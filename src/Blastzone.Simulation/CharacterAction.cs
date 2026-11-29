namespace Blastzone.Simulation;

/// <summary>What a Character is doing. Stored as an int in <see cref="CharacterState.Action"/>.</summary>
public enum CharacterAction
{
    Idle,
    Walk,
    Dash,
    Run,
    RunTurn,
    Teeter,
    JumpSquat,
    Landing,
    Airborne,
    Helpless,
    AirDodge,
    LedgeHang,
    LedgeGetup,
    LedgeRoll,
    Trumped,
    /// <summary>A grounded move (jab or tilt); <see cref="CharacterState.Move"/> says which.</summary>
    Attack,
    /// <summary>An aerial; landing during it applies the move's Landing Lag.</summary>
    AerialAttack,
    /// <summary>Launched and unable to act (glossary: Hitstun), airborne.</summary>
    Hitstun,
    /// <summary>Hitstun on the ground: knockback that didn't launch upward, or a landing during Hitstun. Slides.</summary>
    GroundHitstun,
    /// <summary>Recoiling from a Clank on the ground: the attack is cancelled and the Character can't act.</summary>
    Rebound,
    /// <summary>Recoiling from a Clank in the air.</summary>
    AirRebound,
    /// <summary>Knocked out, waiting to respawn. Not on the Stage: no Hurtboxes, no movement.</summary>
    KnockedOut,
    /// <summary>Standing on the Respawn Platform with Intangibility until its Timer runs out or the Player acts.</summary>
    RespawnPlatform,
    /// <summary>Out of Stocks: out of the Match.</summary>
    Eliminated,
}

public static class CharacterActions
{
    public static bool IsGrounded(CharacterAction a) => a is CharacterAction.Idle or CharacterAction.Walk
        or CharacterAction.Dash or CharacterAction.Run or CharacterAction.RunTurn or CharacterAction.Teeter
        or CharacterAction.JumpSquat or CharacterAction.Landing or CharacterAction.Attack
        or CharacterAction.GroundHitstun or CharacterAction.Rebound;

    /// <summary>Not on the Stage at all: no Hurtboxes, Hitboxes or movement.</summary>
    public static bool IsOut(CharacterAction a) => a is CharacterAction.KnockedOut or CharacterAction.Eliminated;

    public static bool IsHitstun(CharacterAction a) => a is CharacterAction.Hitstun or CharacterAction.GroundHitstun;

    public static bool IsOnLedge(CharacterAction a) =>
        a is CharacterAction.LedgeHang or CharacterAction.LedgeGetup or CharacterAction.LedgeRoll;

    public static BoxKind Box(CharacterAction a) => a switch
    {
        CharacterAction.JumpSquat or CharacterAction.Landing => BoxKind.Crouching,
        CharacterAction.Airborne or CharacterAction.Helpless or CharacterAction.AirDodge or CharacterAction.Trumped
            or CharacterAction.AerialAttack or CharacterAction.Hitstun or CharacterAction.AirRebound => BoxKind.Airborne,
        CharacterAction.LedgeHang or CharacterAction.LedgeGetup or CharacterAction.LedgeRoll => BoxKind.Ledge,
        _ => BoxKind.Standing,
    };
}

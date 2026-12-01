using Blastzone.Simulation;
using Blastzone.Simulation.Numerics;

namespace Blastzone.Engine.Data;

/// <summary>
/// Reads Game data (settings, Characters, Stages) into Simulation types, converting every number to
/// fixed-point once at load time (ADR 0004, ADR 0006). Hand-written mapping, no reflection (ADR 0002).
/// </summary>
public static class GameDataLoader
{
    /// <summary>The Air Dodge preset used when settings don't name one.</summary>
    public const string DefaultAirDodgePreset = "melee";

    public static MatchSettings LoadSettings(ReadOnlySpan<byte> utf8, string source)
    {
        var root = JsonData.Parse(utf8, source);
        var stick = root["stick"];
        var buffer = root["bufferWindow"];
        var bufferDefault = buffer["default"].Int;
        int Window(string action) => buffer.Has(action) ? buffer[action].Int : bufferDefault;
        var ledge = root["ledge"];

        var presetName = root.Has("airDodge") ? root["airDodge"].String : DefaultAirDodgePreset;
        AirDodgeSettings? airDodge = null;
        foreach (var (name, preset) in root["airDodgePresets"].Members)
        {
            var knobs = new AirDodgeSettings
            {
                Directional = preset["directional"].Bool,
                ZeroVelocityAtEnd = preset["zeroVelocityAtEnd"].Bool,
                HelplessAfter = preset["helplessAfter"].Bool,
            };
            if (name == presetName)
                airDodge = knobs;
        }
        if (airDodge is null)
            throw new GameDataException($"{source}: Air Dodge preset '{presetName}' is not in 'airDodgePresets'.");

        var settings = new MatchSettings
        {
            ContentHash = ContentHash(utf8),
            MaxCharacters = root["maxCharacters"].Int,
            Stick = new StickSettings
            {
                WalkThreshold = stick["walkThreshold"].Int,
                TapThreshold = stick["tapThreshold"].Int,
                TapOriginMax = stick["tapOriginMax"].Int,
                DownTapThreshold = stick["downTapThreshold"].Int,
                LedgeThreshold = stick["ledgeThreshold"].Int,
                AirDodgeThreshold = stick["airDodgeThreshold"].Int,
            },
            Buffer = new BufferWindows
            {
                Jump = Window("jump"),
                Shield = Window("shield"),
                Dash = Window("dash"),
                Down = Window("down"),
                Attack = Window("attack"),
            },
            AirDodge = airDodge,
            Ledge = new LedgeSettings
            {
                Trump = ledge["trump"].Bool,
                IntangibilityTicks = ledge["intangibilityTicks"].Int,
                RegrabIntangibilityShrinkTicks = ledge["regrabIntangibilityShrinkTicks"].Int,
                ExitIntangibilityTicks = ledge["exitIntangibilityTicks"].Int,
                RegrabCooldownTicks = ledge["regrabCooldownTicks"].Int,
                TrumpVelocityX = ledge["trumpVelocityX"].Fixed,
                TrumpVelocityY = ledge["trumpVelocityY"].Fixed,
                TrumpStunTicks = ledge["trumpStunTicks"].Int,
                TrumpRegrabCooldownTicks = ledge["trumpRegrabCooldownTicks"].Int,
            },
            Combat = LoadCombat(root["combat"]),
            Stocks = new StockSettings
            {
                Stocks = Positive(root["stocks"]["count"]),
                RespawnDelayTicks = NonNegative(root["stocks"]["respawnDelayTicks"]),
                RespawnPlatformTicks = NonNegative(root["stocks"]["respawnPlatformTicks"]),
                RespawnIntangibilityTicks = NonNegative(root["stocks"]["respawnIntangibilityTicks"]),
            },
            TeeterMaxSpeed = root["teeterMaxSpeed"].Fixed,
            WallJumpReach = root["wallJumpReach"].Fixed,
        };
        root.RejectUnknownKeys();
        return settings;
    }

    static CombatSettings LoadCombat(JsonData combat)
    {
        var knockback = combat["knockback"];
        var hitlag = combat["hitlag"];
        var clank = combat["clank"];
        return new CombatSettings
        {
            PercentDivisor = knockback["percentDivisor"].Fixed,
            DamageDivisor = knockback["damageDivisor"].Fixed,
            WeightNumerator = knockback["weightNumerator"].Fixed,
            WeightOffset = knockback["weightOffset"].Fixed,
            Multiplier = knockback["multiplier"].Fixed,
            Additive = knockback["additive"].Fixed,
            GrowthDivisor = knockback["growthDivisor"].Fixed,
            LaunchSpeedPerKnockback = knockback["launchSpeedPerKnockback"].Fixed,
            LaunchDecay = knockback["launchDecay"].Fixed,
            HitstunPerKnockback = combat["hitstunPerKnockback"].Fixed,
            HitlagDamageDivisor = hitlag["damageDivisor"].Fixed,
            HitlagBase = hitlag["base"].Fixed,
            HitlagMaxTicks = NonNegative(hitlag["maxTicks"]),
            ClankDamageThreshold = clank["damageThreshold"].Fixed,
            ClankHitlagTicks = NonNegative(clank["hitlagTicks"]),
            ReboundTicks = NonNegative(clank["reboundTicks"]),
            AerialsClank = clank["aerialsClank"].Bool,
        };
    }

    static int NonNegative(JsonData value)
    {
        var n = value.Int;
        if (n < 0)
            throw value.Error("must not be negative.");
        return n;
    }

    static int Positive(JsonData value)
    {
        var n = value.Int;
        if (n <= 0)
            throw value.Error("must be at least 1.");
        return n;
    }

    static Fixed PositiveFixed(JsonData value)
    {
        var n = value.Fixed;
        if (n <= Fixed.Zero)
            throw value.Error("must be greater than 0.");
        return n;
    }

    static Fixed NonNegativeFixed(JsonData value)
    {
        var n = value.Fixed;
        if (n < Fixed.Zero)
            throw value.Error("must not be negative.");
        return n;
    }

    /// <summary>64-bit FNV-1a over the bytes of a data file: the Move Definition hash (ADR 0006, ADR 0010).</summary>
    public static ulong ContentHash(ReadOnlySpan<byte> utf8)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in utf8)
            hash = unchecked((hash ^ b) * 1099511628211UL);
        return hash;
    }

    /// <summary>
    /// Reads one Move Definition. Hitbox Ticks count from 0 on the Tick the move starts, and every Hitbox must be
    /// active inside the move's active window. <c>landingLagTicks</c> is required for aerials and unknown elsewhere.
    /// </summary>
    public static MoveDefinition LoadMove(ReadOnlySpan<byte> utf8, string source)
    {
        var root = JsonData.Parse(utf8, source);
        var kind = root["kind"];
        var aerial = kind.String switch
        {
            "grounded" => false,
            "aerial" => true,
            _ => throw kind.Error($"must be \"grounded\" or \"aerial\", not \"{kind.String}\"."),
        };
        var startup = NonNegative(root["startupTicks"]);
        var active = Positive(root["activeTicks"]);
        var recovery = NonNegative(root["recoveryTicks"]);
        var landingLag = aerial ? NonNegative(root["landingLagTicks"]) : 0;
        var hitboxes = new List<HitboxDefinition>();
        foreach (var h in root["hitboxes"].Items)
        {
            var from = NonNegative(h["activeFrom"]);
            var to = NonNegative(h["activeTo"]);
            if (from < startup || to >= startup + active || to < from)
                throw h.Error($"must be active inside the move's active window (Ticks {startup} to {startup + active - 1}), not {from} to {to}.");
            hitboxes.Add(new HitboxDefinition(
                HitGroup: NonNegative(h["hitGroup"]),
                ActiveFrom: from,
                ActiveTo: to,
                Shape: new Capsule(h["x1"].Fixed, h["y1"].Fixed, h["x2"].Fixed, h["y2"].Fixed, PositiveFixed(h["radius"])),
                Damage: NonNegativeFixed(h["damage"]),
                BaseKnockback: NonNegativeFixed(h["baseKnockback"]),
                KnockbackGrowth: NonNegativeFixed(h["knockbackGrowth"]),
                Angle: h["angle"].Fixed,
                HitlagMultiplier: NonNegativeFixed(h["hitlagMultiplier"])));
        }
        var move = new MoveDefinition
        {
            Name = root["name"].String,
            Aerial = aerial,
            StartupTicks = startup,
            ActiveTicks = active,
            RecoveryTicks = recovery,
            LandingLagTicks = landingLag,
            Hitboxes = hitboxes.ToArray(),
            ContentHash = ContentHash(utf8),
        };
        root.RejectUnknownKeys();
        return move;
    }

    /// <summary>
    /// Reads a Character. Its <c>moves</c> name a Move Definition file per slot; <paramref name="loadMove"/> turns
    /// that path (relative to the data folder) into a Move Definition.
    /// </summary>
    public static CharacterAttributes LoadCharacter(ReadOnlySpan<byte> utf8, string source, Func<string, MoveDefinition> loadMove)
    {
        var root = JsonData.Parse(utf8, source);
        var movesJson = root["moves"];
        MoveDefinition Move(string slot, bool aerial)
        {
            var path = movesJson[slot];
            var move = loadMove(path.String);
            if (move.Aerial != aerial)
                throw path.Error($"must name {(aerial ? "an aerial" : "a grounded move")}, but '{path.String}' is {(move.Aerial ? "an aerial" : "grounded")}.");
            return move;
        }
        var moves = new MoveSet { Jab = Move("jab", false), Tilt = Move("tilt", false), Aerial = Move("aerial", true) };
        var ground = root["ground"];
        var air = root["air"];
        var jump = root["jump"];
        var dodge = root["airDodge"];
        var wall = root["wallJump"];
        var ledge = root["ledge"];
        var boxes = root["collisionBoxes"];
        static BoxSize Box(JsonData box) => new(box["width"].Fixed, box["height"].Fixed);

        var hurtboxes = new List<Capsule>();
        foreach (var h in root["hurtboxes"].Items)
            hurtboxes.Add(new Capsule(h["x1"].Fixed, h["y1"].Fixed, h["x2"].Fixed, h["y2"].Fixed, h["radius"].Fixed));

        var character = new CharacterAttributes
        {
            Name = root["name"].String,
            Weight = PositiveFixed(root["weight"]),
            Moves = moves,
            WalkSpeed = ground["walkSpeed"].Fixed,
            WalkAcceleration = ground["walkAcceleration"].Fixed,
            DashInitialSpeed = ground["dashInitialSpeed"].Fixed,
            DashTicks = ground["dashTicks"].Int,
            RunSpeed = ground["runSpeed"].Fixed,
            RunAcceleration = ground["runAcceleration"].Fixed,
            RunTurnTicks = ground["runTurnTicks"].Int,
            Traction = ground["traction"].Fixed,
            AirSpeed = air["airSpeed"].Fixed,
            AirAcceleration = air["airAcceleration"].Fixed,
            AirFriction = air["airFriction"].Fixed,
            Gravity = air["gravity"].Fixed,
            MaxFallSpeed = air["maxFallSpeed"].Fixed,
            FastFallSpeed = air["fastFallSpeed"].Fixed,
            JumpSquatTicks = jump["jumpSquatTicks"].Int,
            FullHopHeight = jump["fullHopHeight"].Fixed,
            ShortHopHeight = jump["shortHopHeight"].Fixed,
            DoubleJumpHeight = jump["doubleJumpHeight"].Fixed,
            AirJumps = jump["airJumps"].Int,
            LandingTicks = jump["landingTicks"].Int,
            HelplessLandingTicks = jump["helplessLandingTicks"].Int,
            AirDodgeSpeed = dodge["speed"].Fixed,
            AirDodgeDecay = dodge["decay"].Fixed,
            AirDodgeTicks = dodge["ticks"].Int,
            AirDodgeIntangibilityTicks = dodge["intangibilityTicks"].Int,
            AirDodgeLandingTicks = dodge["landingTicks"].Int,
            CanWallJump = wall["enabled"].Bool,
            WallJumpSpeedX = wall["speedX"].Fixed,
            WallJumpSpeedY = wall["speedY"].Fixed,
            LedgeGrabHalfWidth = ledge["grabHalfWidth"].Fixed,
            LedgeGrabBottom = ledge["grabBottom"].Fixed,
            LedgeGrabTop = ledge["grabTop"].Fixed,
            LedgeHangOffsetX = ledge["hangOffsetX"].Fixed,
            LedgeHangOffsetY = ledge["hangOffsetY"].Fixed,
            LedgeActionableTicks = ledge["actionableTicks"].Int,
            LedgeGetupTicks = ledge["getupTicks"].Int,
            LedgeGetupDistance = ledge["getupDistance"].Fixed,
            LedgeGetupIntangibilityTicks = ledge["getupIntangibilityTicks"].Int,
            LedgeRollTicks = ledge["rollTicks"].Int,
            LedgeRollDistance = ledge["rollDistance"].Fixed,
            LedgeRollIntangibilityTicks = ledge["rollIntangibilityTicks"].Int,
            LedgeJumpHeight = ledge["jumpHeight"].Fixed,
            StandingBox = Box(boxes["standing"]),
            CrouchingBox = Box(boxes["crouching"]),
            AirborneBox = Box(boxes["airborne"]),
            LedgeBox = Box(boxes["ledge"]),
            Hurtboxes = hurtboxes.ToArray(),
        };
        root.RejectUnknownKeys();
        return character;
    }

    public static Stage LoadStage(ReadOnlySpan<byte> utf8, string source)
    {
        var root = JsonData.Parse(utf8, source);
        var platforms = new List<Platform>();
        foreach (var p in root["platforms"].Items)
            platforms.Add(new Platform(p["left"].Fixed, p["right"].Fixed, p["top"].Fixed, p["bottom"].Fixed,
                p["solid"].Bool, p["grabbableLedges"].Bool));
        var spawns = new List<SpawnPoint>();
        foreach (var s in root["spawns"].Items)
            spawns.Add(new SpawnPoint(s["x"].Fixed, s["y"].Fixed, s["facing"].Int));
        var respawns = new List<SpawnPoint>();
        foreach (var s in root["respawns"].Items)
            respawns.Add(new SpawnPoint(s["x"].Fixed, s["y"].Fixed, s["facing"].Int));
        var blast = root["blastZone"];

        var stage = new Stage
        {
            ContentHash = ContentHash(utf8),
            Name = root["name"].String,
            Platforms = platforms.ToArray(),
            Spawns = spawns.ToArray(),
            Respawns = respawns.ToArray(),
            BlastZone = new Rect(blast["left"].Fixed, blast["right"].Fixed, blast["bottom"].Fixed, blast["top"].Fixed),
        };
        root.RejectUnknownKeys();
        return stage;
    }

    /// <summary>The Game's data as loaded from a data folder.</summary>
    public sealed record GameData(MatchSettings Settings, Stage Stage, CharacterAttributes[] Characters);

    /// <summary>Loads settings.json, one Stage and the named Character files from <paramref name="folder"/>.</summary>
    public static GameData LoadFolder(string folder, string stageFile, params string[] characterFiles)
    {
        T Load<T>(string relative, Func<byte[], string, T> parse)
        {
            var path = Path.Combine(folder, relative);
            return parse(File.ReadAllBytes(path), relative);
        }
        var settings = Load("settings.json", (b, s) => LoadSettings(b, s));
        var stage = Load(stageFile, (b, s) => LoadStage(b, s));
        return new GameData(settings, stage, LoadCharacters(folder, characterFiles));
    }

    /// <summary>Loads the named Character files and the Move Definitions they name from <paramref name="folder"/>.</summary>
    public static CharacterAttributes[] LoadCharacters(string folder, params string[] characterFiles)
    {
        T Load<T>(string relative, Func<byte[], string, T> parse) => parse(File.ReadAllBytes(Path.Combine(folder, relative)), relative);
        return characterFiles.Select(f => Load(f, (b, s) => LoadCharacter(b, s, m => Load(m, (mb, ms) => LoadMove(mb, ms))))).ToArray();
    }
}

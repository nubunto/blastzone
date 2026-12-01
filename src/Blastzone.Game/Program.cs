using Blastzone.Engine.Data;
using Blastzone.Engine.Input;
using Blastzone.Engine.Render;
using Blastzone.Simulation;
using Brutal.SdlApi;

// Options (for automated checks):
//   --frames N         close the window after N rendered frames
//   --screenshot PATH  save the last rendered frame as a PNG
//   --debug            start with the debug display (F1) on
//   --demo             drive both Players with a canned input pattern instead of the devices
//   --data DIR         load Game data from DIR (default: the Data folder next to the executable). Debug builds
//                      watch it and hot-reload settings, the Stage, Character and Move Definition files when they
//                      change (a Stage change restarts the Match), so pointing
//                      it at src/Blastzone.Game/Data lets you edit the source files while the game runs.
var maxFrames = IntOption("--frames") ?? -1;
var screenshotPath = StringOption("--screenshot");
var debug = args.Contains("--debug");
var demo = args.Contains("--demo");

var dataFolder = Path.GetFullPath(StringOption("--data") ?? Path.Combine(AppContext.BaseDirectory, "Data"));
string[] characterFiles = ["Characters/kestrel.json", "Characters/bastion.json"];
const string stageFile = "Stages/proving-grounds.json";
var data = GameDataLoader.LoadFolder(dataFolder, stageFile, characterFiles);
// Player 1 (keyboard) plays Kestrel, Player 2 (first gamepad) plays Bastion.
var match = new Match(data.Settings, data.Stage, data.Characters);
var previous = match.CreateSnapshotBuffer();
match.SaveSnapshot(previous);
var effects = new Effects(match.CharacterCount);
Console.WriteLine($"Data: {dataFolder}, data hash {match.DataHash:x16}");

#if DEBUG
// Hot reload (development builds only): any JSON change under the data folder rereads settings, the Stage, the
// Characters and their Move Definitions once the writes settle. Settings and Characters swap in between Ticks; a
// changed Stage restarts the Match on it. A file that fails to parse or validate is logged and the old data kept.
var reloader = new GameDataReloader(dataFolder, stageFile, characterFiles);
using var watcher = new FileSystemWatcher(dataFolder, "*.json") { IncludeSubdirectories = true };
long lastChangeNs = 0;
void OnChange(object _, FileSystemEventArgs __) => Interlocked.Exchange(ref lastChangeNs, (long)Sdl.PInvoke.GetTicksNS());
watcher.Changed += OnChange;
watcher.Created += OnChange;
watcher.Renamed += OnChange;
watcher.EnableRaisingEvents = true;
void HotReload(ulong now)
{
    var changed = Interlocked.Read(ref lastChangeNs);
    if (changed == 0 || now - (ulong)changed < 200_000_000UL)
        return; // wait until the editor has finished writing
    Interlocked.CompareExchange(ref lastChangeNs, 0, changed);
    var result = reloader.Reload();
    if (result.Data is not { } reloaded)
    {
        Console.Error.WriteLine($"Hot reload failed, keeping the old data: {result.Error}");
        return;
    }
    var before = match.DataHash;
    if (reloaded.Stage.ContentHash != match.Stage.ContentHash)
    {
        try
        {
            var restarted = new Match(reloaded.Settings, reloaded.Stage, reloaded.Characters);
            restarted.MarkUnrecordable(); // this session already ran on other data (ADR 0010)
            match = restarted;
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine($"Hot reload failed, keeping the old data: {e.Message}");
            return;
        }
        previous = match.CreateSnapshotBuffer();
        match.SaveSnapshot(previous);
        effects = new Effects(match.CharacterCount);
        Console.WriteLine($"Hot reload: Stage changed, Match restarted. Data hash {before:x16} -> {match.DataHash:x16}");
    }
    else
    {
        try
        {
            match.ReplaceSettings(reloaded.Settings);
            match.ReplaceCharacters(reloaded.Characters);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine($"Hot reload failed, keeping the old data: {e.Message}");
            return;
        }
        Console.WriteLine($"Hot reload: data hash {before:x16} -> {match.DataHash:x16}");
    }
    if (!match.Recordable)
        Console.WriteLine("This Match no longer runs on its starting data: it can't be used for Replays or netplay (ADR 0010).");
}
#else
static void HotReload(ulong now) { }
#endif

Renderer.PrepareSdl();
Sdl.Init.Initialize(SdlInitFlags.Video | SdlInitFlags.Gamepad);
SdlGamepad? gamepad = null;
try
{
    using var window = Sdl.Video.CreateWindow("Blastzone", 1280, 720, SdlWindowFlags.Vulkan | SdlWindowFlags.HighPixelDensity);
    using var renderer = new Renderer(window);

    var timeline = new InputTimeline(new TickClock(Sdl.PInvoke.GetTicksNS()), gamepadId: 0);
    OpenFirstGamepad();

    var camera = new Camera(CenterX: 0, CenterY: 28, HalfHeight: 68);
    const int maxTicksPerFrame = 5; // after a long stall, catch up over several frames instead of all at once
    var shapes = new List<Shape>();
    var inputs = new PlayerInput[match.CharacterCount];
    long simulated = 0;
    var running = true;
    var frame = 0;
    while (running && (maxFrames < 0 || frame < maxFrames))
    {
        while (Sdl.Events.PollEvent(out var ev))
        {
            if (ev.type is SdlEventType.Quit or SdlEventType.WindowCloseRequested)
                running = false;
            else if (ev.type == SdlEventType.KeyDown && ev.key.scancode == SdlScancode.Escape)
                running = false;
            else if (ev.type == SdlEventType.KeyDown && ev.key.scancode == SdlScancode.F1 && ev.key.repeat == 0)
                debug = !debug;
            else if (ev.type == SdlEventType.GamepadAdded && timeline.GamepadId == 0)
                OpenFirstGamepad();
            else if (InputEvent.FromSdl(ev) is { } input)
                timeline.Add(input);
        }

        var now = Sdl.PInvoke.GetTicksNS();
        HotReload(now);
        var due = timeline.Clock.CompletedTicks(now);
        for (var step = 0; step < maxTicksPerFrame && simulated < due; step++)
        {
            var local = timeline.Sample(simulated);
            inputs[0] = demo ? Demo(0, simulated) : local.Keyboard;
            if (inputs.Length > 1)
                inputs[1] = demo ? Demo(1, simulated) : local.Gamepad;
            match.SaveSnapshot(previous);
            match.Step(inputs);
            effects.Consume(match);
            simulated++;
        }

        var alpha = simulated < due ? 1 : timeline.Clock.Interpolation(now, simulated);
        MatchView.Build(match, previous, alpha, debug, shapes, effects);
        var lastFrame = maxFrames >= 0 && frame == maxFrames - 1;
        renderer.DrawFrame(camera, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(shapes), lastFrame ? screenshotPath : null);
        frame++;
    }

    Console.WriteLine($"Rendered {frame} frames, simulated {simulated} Ticks, gamepad: {(gamepad is null ? "none" : Sdl.Gamepad.GetGamepadName(gamepad.Value))}");
    for (var i = 0; i < match.CharacterCount; i++)
    {
        var c = match.State.Characters[i];
        Console.WriteLine($"  Player {i + 1} {match.Attributes(i).Name}: {c.CurrentAction} at ({c.PositionX}, {c.PositionY})");
    }
    if (screenshotPath is not null)
        Console.WriteLine($"Screenshot: {screenshotPath}");

    void OpenFirstGamepad()
    {
        var ids = Sdl.Gamepad.GetGamepads();
        if (ids.Length == 0)
            return;
        gamepad = Sdl.Gamepad.OpenGamepad(ids[0]);
        timeline.GamepadId = ids[0];
    }
}
finally
{
    if (gamepad is { } open)
        Sdl.Gamepad.CloseGamepad(open);
    Sdl.Init.Quit();
}

// A canned 4-second loop: Player 1 dashes in and jabs, tilts and short-hop aerials; Player 2 walks in and tilts.
static PlayerInput Demo(int player, long tick)
{
    var t = (int)(tick % 240);
    if (player == 0)
        return t switch
        {
            < 4 => new PlayerInput { StickX = 127 },
            < 50 => default,
            < 51 => new PlayerInput { Buttons = InputButtons.Attack },
            < 80 => default,
            < 81 => new PlayerInput { StickX = 60, Buttons = InputButtons.Attack },
            < 120 => default,
            < 121 => new PlayerInput { Buttons = InputButtons.Jump },
            < 125 => default,
            < 126 => new PlayerInput { Buttons = InputButtons.Attack },
            < 170 => default,
            < 184 => new PlayerInput { StickX = -127 },
            _ => default,
        };
    return t switch
    {
        < 50 => new PlayerInput { StickX = -60 },
        < 95 => default,
        < 96 => new PlayerInput { StickX = -60, Buttons = InputButtons.Attack },
        < 180 => default,
        < 230 => new PlayerInput { StickX = 60 },
        _ => default,
    };
}

int? IntOption(string name) => StringOption(name) is { } value ? int.Parse(value) : null;

string? StringOption(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

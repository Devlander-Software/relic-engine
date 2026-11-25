# Devlander Relic Engine

Data-driven, room-by-room adventure toolkit for Unity. You describe rooms as small character grids, gate progress with
readable item conditions (`sword | (seeds & boots)`), and the engine handles room data validation, saves, doors,
dialogue and a "can the player actually finish this?" reachability solver. Rendering, art, items and rules stay in your game.

> Status: **0.1.0, private.** The API may change before 1.0. See [PUBLISHING.md](PUBLISHING.md) before making it public.

## What it does

- **Rooms and worlds**: `RoomDefBase` / `WorldDefBase` ScriptableObjects. A room is `Rows` strings of `Cols` characters
  (default 10 x 8, `RoomGrid.Current`); doorways sit on the middle tiles of each edge and are validated against neighbours.
- **Conditions**: `ConditionEvaluator` parses `&`, `|`, `!`, parentheses, `item:N` counts, `f.flag` story flags and named verbs
  you define (`cut = "sword | gloves"`).
- **Inventory and saves**: integer-keyed `Inventory` (you supply an `IItemCatalog`), `SaveFile` for atomic JSON saves,
  `Persistent` markers for "this chest stays open".
- **Doors**: locked, boss and shutter doors behind `IDoorHost` so your game decides what a key is.
- **Dialogue**: conditional dialogue graphs with structured effects (`DialogueSession`, `IDialogueHost`).
- **Room loop**: `RoomSession` builds every room of your worlds through your `IRoomFactory`, then handles edge exits,
  camera slides, stairs down and back up, warps, and the player's spot as a saveable `RoomRef`.
- **Reachability**: `RoomFlood` flood-fills a world with an inventory so a test can prove a game is completable.
- **Camera and sound hooks**: `CameraRig` slides between rooms (any pitch/FOV); `SoundHub` counts plays and falls back to placeholders.
- **Input**: `InputBindings` maps actions to keys, gamepad buttons and axes, with remapping, saved bindings and HUD
  labels. It reads Unity's legacy Input Manager or, when `com.unity.inputsystem` is installed, the Input System.

The engine knows nothing about your art, camera style, items or story. Anything that does is behind an interface or a settings object.

## Install

The package is private. Use one of:

**Local path** (a checkout next to your project). In `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.devlander.relic-engine": "file:../../relic-engine/com.devlander.relic-engine"
  }
}
```

The path is relative to your project's `Packages` folder. If the package sits inside `Packages/` itself, use
`"file:com.devlander.relic-engine"`.

**Private git URL**:

```json
{
  "dependencies": {
    "com.devlander.relic-engine": "https://example.invalid/relic-engine.git?path=/Packages/com.devlander.relic-engine#v0.1.0"
  }
}
```

(Replace the placeholder with your repository and a version tag. Git access uses your own credentials.)

To run the package's tests, add it to `testables` in the same manifest:

```json
"testables": ["com.devlander.relic-engine"]
```

and add `com.unity.test-framework` as a dependency.

There are two test assemblies: `Devlander.RelicEngine.Tests.Editor` (EditMode: data, reachability, saves, input, audio
state, world validation) and `Devlander.RelicEngine.Tests.Runtime` (PlayMode: doors, chests, shops, altars, breakables and
thrown objects). From the command line, with the project closed in the Editor:

```sh
Unity -batchmode -nographics -projectPath <your project> -runTests -testPlatform EditMode \
  -assemblyNames Devlander.RelicEngine.Tests.Editor -testResults editmode.xml
Unity -batchmode -nographics -projectPath <your project> -runTests -testPlatform PlayMode \
  -assemblyNames Devlander.RelicEngine.Tests.Runtime -testResults playmode.xml
```

PlayMode tests place their objects far from the origin, so a game that builds its own world when play starts doesn't get
in their way.

A third assembly, `Devlander.RelicEngine.Tests.InputSystem` (EditMode), tests `InputSystemSource` with simulated devices.
It compiles only when `com.unity.inputsystem` is installed. Add `com.unity.inputsystem` to `testables` too, so the Input
System's test fixture is available.

## Quick start

```csharp
using System.Collections.Generic;
using Devlander.RelicEngine;

// 1. Tell the engine about your items (ids are your own numbers; 0 is "no item").
public sealed class Items : IItemCatalog
{
    public static readonly Items Instance = new Items();
    public bool TryParse(string key, out int id) { /* "sword" -> 1 */ id = key == "sword" ? 1 : 0; return id != 0; }
    public int MaxCount(int id) => int.MaxValue;
}

// 2. Evaluate conditions.
var verbs = new Dictionary<string, string> { ["cut"] = "sword" };
var conditions = new ConditionEvaluator(new ConditionVocabulary(Items.Instance, verbs));
var inventory = new Inventory(Items.Instance);
inventory.Add(1);
bool canCut = conditions.Evaluate("cut & !f.cursed", inventory);   // true

// 3. Derive your room and world assets.
public class MyRoom : RoomDefBase
{
    static readonly TileSet Set = new TileSet(".#PLBSb", t => t == '#' ? null : t == 'b' ? "cut" : "");
    protected override TileSet Tiles => Set;
}
public class MyWorld : WorldDefBase { }

// 4. Run the rooms (in your game's MonoBehaviour). The factory fills each room; RoomEntered is where your game
//    moves the player and handles music, lighting and saving.
sealed class RoomContent : IRoomFactory
{
    public void Build(RoomInstance room) { /* tiles, doors and props under room.Root */ }
}

var session = new RoomSession(new RoomContent(), CameraRig.Create(Camera.main));
session.RoomEntered += (previous, next) => player.position = session.EntryPosition;
session.Build(overworld);           // the overworld and every world its stairs lead to
session.WarpToStart(overworld);

// Every frame:
session.Tick(Time.deltaTime);       // the room being left disappears when the camera slide ends
session.TakeExit(player.position);  // slides into the next room once the player crosses an edge
if (onStairsDown) session.TakeStairsDown(player.position);
if (onStairsUp) session.TakeStairsUp();
```

To save the player's place, store `session.CurrentRef()` and `session.SaveStairs()`. To load, call
`session.RestoreStairs(saved.stairs)` and then `session.TryEnter(saved.room)`.

## Common use cases

- Prove a game is beatable in a test: implement `IFloodRules`, call `RoomFlood.Flood` in a loop that collects items.
- Change the room size: set `RoomGrid.Current = new RoomGrid(12, 9, 1f)` once at startup.
- Use a flat camera: pass your own `CameraRigSettings` to `CameraRig.Create`.
- Add post-processing or other camera effects yourself after `CameraRig.Create`; the engine has no render-pipeline dependency.
- Use the Input System: install `com.unity.inputsystem`. When Active Input Handling is "Input System Package (New)",
  `new InputBindings()` reads the keyboard, mouse and every `Gamepad` through `InputSystemSource`, including on-screen
  and virtual gamepads. With "Both", legacy input stays the default, so pass `new InputSystemSource()` yourself. The same
  `KeyCode` bindings, saved bindings and HUD labels work either way. `JoystickButton0`-`9` follow the standard gamepad
  layout (A, B, X, Y, LB, RB, Back, Start, L3, R3), and `Horizontal`/`Vertical` read the left stick. Add other axes with
  `SetAxis("RightTrigger", () => Gamepad.current?.rightTrigger.ReadValue() ?? 0f)`.

## API reference

| Type | Purpose |
|---|---|
| `ConditionEvaluator`, `ConditionVocabulary` | Parse and evaluate condition strings |
| `Inventory`, `IItemCatalog` | Items, counts, flags, per-world counters |
| `RoomGrid` | Room dimensions, tile size, tile centres and tile lookups |
| `TileSet` | Allowed tile characters and their pass conditions |
| `RoomDefBase`, `WorldDefBase` | Room and world data, doorway and layout validation |
| `RoomSession`, `IRoomFactory`, `RoomInstance`, `RoomExit`, `RoomSessionSettings` | Room loop: building, edge exits, slides, stairs, warps, save refs |
| `RoomFlood`, `IFloodRules`, `TileNode` | Reachability flood fill |
| `Door`, `IDoorHost`, `DoorBuild`, `DoorKind` | Locked, boss and shutter doors |
| `NpcDef`, `DialogueNode`, `DialogueChoice`, `DialogueEffect`, `DialogueSession`, `IDialogueHost` | Dialogue |
| `SaveFile`, `RoomRef`, `Persistent`, `IPersistenceHost`, `IPersistentRestorable` | Saving |
| `IActor`, `IInteractable`, `IPrompt` | Interaction contracts |
| `CameraRig`, `CameraRigSettings` | Room camera |
| `SoundHub` | Sound hooks and play counts |
| `InputBindings`, `InputActionBinding`, `IInputSource` | Remappable actions, saved bindings, HUD labels |
| `UnityInputSource`, `InputSystemSource`, `InputSystemMap` | Input from the legacy Input Manager or the Input System, and the KeyCode-to-Input System tables |
| `AnimDriver` | Animator state driver |

All runtime code is in the `Devlander.RelicEngine` namespace and assembly `Devlander.RelicEngine.Runtime`.

## Compatibility

- Unity 6000.5 or newer (developed on 6000.5.4f1). Nothing in the runtime assembly depends on a render pipeline.
- Editor inspectors live in `Devlander.RelicEngine.Editor`.
- Tests need `com.unity.test-framework` (1.6.0 tested).
- Optional: `com.unity.inputsystem` 1.0.0 or newer (1.19.0 tested). `InputSystemSource` and its tests compile only when
  it is installed, and projects without it are unaffected.
- Serialization: `RoomDefBase` fields (`rows`, `stairsTo`) and `WorldDefBase` fields (`width`, `height`, `rooms`, `start`, `indoor`, `theme`)
  keep their names; a game's derived asset keeps working when it moves its base class into this package.

## Troubleshooting

- **"unknown name" from a condition**: the name is not an item key from your `IItemCatalog`, a verb in the vocabulary, or an `f.` flag.
- **Room "needs N rows"**: `RoomGrid.Current` differs from the room's data. Set it before assets are validated.
- **A derived room shows "unknown tile"**: add the character to your `TileSet` legend.
- **Rooms overlap, or the player arrives in the wrong place**: set `RoomGrid.Current` before `RoomSession.Build`. The
  session reads it for room sizes and tile positions.
- **Stairs up do nothing after a warp**: this is by design. A warp into another world drops the stairs that no longer
  lead out of it.
- **`InvalidOperationException` from `UnityEngine.Input`**: Active Input Handling is the Input System only, but the
  bindings use legacy input. Install `com.unity.inputsystem`, so `new InputBindings()` picks `InputSystemSource`, or pass
  one yourself.
- **A gamepad button does nothing with the Input System**: only `JoystickButton0`-`9` (and `Joystick1Button0`-`9` and up)
  map, onto the standard layout. Buttons 10-19 have no standard meaning.

## Contributing

Private for now. Open an issue or a pull request in the package repository once it has a home.

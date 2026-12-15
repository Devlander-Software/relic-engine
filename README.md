# Devlander Relic Engine

Data-driven, room-by-room adventure toolkit for Unity. You describe rooms as small character grids, gate progress with
readable item conditions (`sword | (seeds & boots)`), and the engine handles room data validation, the room-to-room loop,
saves, doors, puzzles, dialogue and a "can the player actually finish this?" reachability check. Rendering, art, items
and rules stay in your game.

> Status: **0.3.0, private.** MIT licensed. The API may change before 1.0. See [PUBLISHING.md](PUBLISHING.md) before
> making it public.

## What it does

- **Rooms and worlds**: `RoomDefBase` / `WorldDefBase` ScriptableObjects. A room is `Rows` strings of `Cols` characters
  (default 10 x 8, `RoomGrid.Current`); doorways sit on the middle tiles of each edge and are validated against neighbours.
  Rooms lie on the XZ plane for 3D games, or on XY for 2D games (`RoomPlane`).
- **Room loop**: `RoomSession` builds every room of your worlds through your `IRoomFactory`, then handles edge exits,
  camera slides, stairs down and back up, warps, and the player's spot as a saveable `RoomRef`.
- **Conditions**: `ConditionEvaluator` parses `&`, `|`, `!`, parentheses, `item:N` counts, `f.flag` story flags and named verbs
  you define (`cut = "sword | gloves"`).
- **Inventory and saves**: integer-keyed `Inventory` (you supply an `IItemCatalog`), `SaveFile` for crash-safe JSON saves,
  a versioned save model (`AdventureSaveState`, `SaveMigrator<T>`), and `Persistent` markers for "this chest stays open".
- **Doors and puzzles**: locked, boss and shutter doors behind `IDoorHost`, so your game decides what a key is. Shutters
  can wait for the room's puzzles (`IRoomRequirement`: torches, switches), and there are anchor posts for a grappling hook.
- **Things to use**: chests, shop counters, talking signs and reward altars as base classes (`LootContainerBase`,
  `ShopCounterBase`, `BarkSpeakerBase`, `MilestoneAltarBase`).
- **Breakables and hazards**: obstacles that break from the right kind of damage, lifting and throwing, pits, water, dig
  spots and tool-cleared obstacles.
- **Health**: `HealthState` for hit points, invulnerability, knockback and stun.
- **Dialogue**: conditional dialogue graphs with structured effects (`DialogueSession`, `IDialogueHost`).
- **Reachability**: `RoomFlood` flood-fills a world with an inventory, and `ProgressionSolver` repeats it while
  collecting items, so a test can prove a game is completable and that each gate needs its item.
- **Map, warps and pause**: dungeon map and compass grids (`DungeonMapState`), discovered warp points and instrument
  triggers (`WarpRegistry`, `ISongTrigger`), and pause pages (`PauseSubscreen`).
- **Camera, sound and settings**: `CameraRig` slides between rooms (any pitch/FOV); `SoundHub` plays sounds and area
  music, with volumes, mute and placeholder sounds; `GameSettings` saves audio levels and key bindings.
- **Input**: `InputBindings` maps actions to keys, gamepad buttons and axes, with remapping, saved bindings and HUD
  labels. It reads Unity's legacy Input Manager or, when `com.unity.inputsystem` is installed, the Input System.

The engine knows nothing about your art, camera style, items or story. Anything that does is behind an interface or a settings object.

## Install

The package is private, so installing it needs read access to the repository. The package sits at the repository root.

**Local path**, for a checkout of this repository next to your project. In `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.devlander.relic-engine": "file:../../relic-engine"
  }
}
```

The path is relative to your project's `Packages` folder: with `games/MyGame` and `games/relic-engine` side by side, it
is `../../relic-engine`.

**Git URL**:

```json
{
  "dependencies": {
    "com.devlander.relic-engine": "https://github.com/Devlander-Software/relic-engine.git#v0.3.0"
  }
}
```

`#v0.3.0` pins a release tag; leave the `#...` part off to follow `main`. No `?path=` is needed, and Git uses your own
credentials.

The package uses Unity's built-in physics, 2D physics, audio, animation and JSON serialization modules, which
`package.json` declares.
`com.unity.inputsystem` is optional (see Common use cases).

### Running the package's tests

Add the package to `testables` in the same manifest:

```json
"testables": ["com.devlander.relic-engine"]
```

and add `com.unity.test-framework` as a dependency.

There are two test assemblies: `Devlander.RelicEngine.Tests.Editor` (EditMode: data, reachability, saves, input, audio
state, world validation, the room loop, and checks that this README's quick start compiles and its API reference is
complete) and `Devlander.RelicEngine.Tests.Runtime` (PlayMode: doors, chests, shops, altars, breakables and thrown
objects). From the command line, with the project closed in the Editor:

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

## CI

[![Tests](https://github.com/Devlander-Software/relic-engine/actions/workflows/tests.yml/badge.svg)](https://github.com/Devlander-Software/relic-engine/actions/workflows/tests.yml)

`.github/workflows/tests.yml` runs the EditMode tests on every push and pull request with GameCI's
`game-ci/unity-test-runner` in package mode on Unity 6000.5.4f1, and uploads the results as the `editmode-test-results`
artifact. It needs three repository secrets:

| Secret | What it is |
|---|---|
| `UNITY_LICENSE` | The contents of a Unity licence file (`.ulf`); GameCI's activation guide shows how to get one. |
| `UNITY_EMAIL` | The email of the Unity account the licence belongs to. |
| `UNITY_PASSWORD` | That account's password. |

Until `UNITY_LICENSE` is set, the test job is skipped and the run shows a warning instead of failing. The PlayMode and
Input System tests run locally (see Running the package's tests).

## Quick start

`ReadmeQuickStartTests` compiles and runs this code, so it stays correct. `player`, `overworld`, `onStairsDown` and
`onStairsUp` stand for your game's own player transform, world asset and stairs checks.

```csharp
using System.Collections.Generic;
using Devlander.RelicEngine;
using UnityEngine;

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

## Verbs the engine assumes

Two base classes ask for a named verb rather than an item, so your game decides what it takes. Define each one you use
in your `ConditionVocabulary`. Otherwise evaluating it throws `FormatException: unknown name`.

| Verb | Asked for by | Example definition |
|---|---|---|
| `lift` | `BreakableObstacleBase.LiftCondition`, for obstacles that can be picked up | `verbs["lift"] = "gloves"` |
| `dig` | `DigSpotBase.RequiredCondition` | `verbs["dig"] = "spade"` |

To use a different verb or a direct condition, override the property.

## Sample

**Minimal Adventure** is a two-room adventure built entirely in code, with no scenes, prefabs or art: open a chest for
the key, unlock the door, and find the treasure in the next room. Import it from the Samples tab of Devlander Relic
Engine in Package Manager, then use **Tools > Relic Engine > Samples > Play Minimal Adventure**. It saves each time a
room is entered, and **Continue Minimal Adventure** picks up from that save. **Check Minimal Adventure** runs its
reachability check and a save round trip. For CI, this exits with 0 when the world can be finished and the save keeps
an opened chest:

```sh
Unity -batchmode -nographics -projectPath <your project> \
  -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure.Editor.MinimalAdventureMenu.CheckAndExit
```

**Minimal Adventure 2D** is the same adventure on the XY plane, for 2D games: sprites made in code, an orthographic
`CameraRig` that fits each room, 2D colliders on walls, chests and doors, and a player moved by a `Rigidbody2D`. Play it
with **Tools > Relic Engine > Samples > Play Minimal Adventure 2D**. **Check Minimal Adventure 2D** runs the same
reachability check and confirms both rooms build as 2D; `Adventure2DMenu.CheckAndExit` is its batchmode version.

The use cases below that the samples show name the sample file to look at.

## Common use cases

- Prove a game is beatable in a test: implement `IFloodRules` (how the player moves) and an `ICollectableSource` (what
  can be picked up, and when), then call `ProgressionSolver.Solve`. It floods, collects everything it can get, and
  repeats until nothing changes. Set `Withhold` to prove that a gate needs its item, and add trades (`NpcDef.Progress`)
  through `ExtraProgress`. See `MinimalAdventureWorld.Check`.
- Lock a door behind a key: put `L` on both tiles of a doorway. In play, `Door.Create` builds the door and your
  `IDoorHost.TryUnlock` spends the key. In the reachability check, `IFloodRules.CanPassDoor` asks for one key per locked
  door in the world (`lockedDoors`). See `MinimalAdventureBootstrap` and `MinimalFloodRules`.
- Add your own tiles: list them in your room class's `TileSet` with what it takes to walk through them (`null` for solid).
  The sample's chests, `K` and `T`, are solid, so the flood walks around them. See `MinimalRoom`.
- Paint a room: select the room asset, open Paint in its inspector, pick a tile from the palette (each tile's colour and
  description come from your `TileSet`'s `Describe`), and click or drag on the grid. Right-click a cell to pick its tile.
  Each stroke is one undo step, validation problems are outlined on the cells they name, and `rows` stays editable as
  text.
- Write rooms as text in code (tests, prototypes, generated levels): create rooms and worlds with
  `ScriptableObject.CreateInstance`, set `rows`, `width`, `height`, `rooms` and `start`, check them with `Validate()`, and
  destroy them when done. See `MinimalAdventureWorld.Build`.
- Turn tiles into objects: register a builder for each tile character in a `TileBuilderRegistry` (`Skip` the ones that
  need nothing), then call `RoomBuildPipeline.Build(room.World, room.Def, room.Root.transform, registry, settings)` from
  `IRoomFactory.Build`. It places each tile at `RoomGrid.Current.TileCenter` on either plane, builds one door per doorway
  through `settings.DoorHost`, saves locked and boss doors, and hands each builder the tile's `PersistentId` for saved
  objects. `settings.EachTile` runs for every tile first (floors). `RoomBuildPipeline.FindUnknownTiles` lets a test
  check that every tile of every room has a builder. See `MinimalAdventureWorld.BuildRoom`.
- Make a room's shutters wait for a puzzle: give the room objects that implement `IRoomRequirement` (or derive from
  `PuzzleTriggerBase`), and have `IDoorHost.IsShutterClosed(roomRoot)` return true while the player is in that room and
  `RoomPuzzle.AllRequirementsMet(roomRoot)` is false. Add your own checks, such as enemies left.
- Keep a chest open after loading: give it a `Persistent` with an id unique to its tile (`Persistent.Add(go, id)`, for
  example `$"{world.Id}/{room.Id}/{col},{row}"`) and set `Persistent.Host` to your save manager. On load, call
  `Persistent.RestoreAll(roomRoots, doneIds)`. `LootContainerBase` and the other bases mark themselves done when used.
  See `MinimalAdventureWorld.BuildRoom` (ids from `RoomBuildPipeline`) and `MinimalAdventureBootstrap.TryContinue`.
- Save and load an adventure: derive a `[Serializable]` class from `AdventureSaveState` for your own fields (coins,
  health), and keep one `SaveMigrator<T>` with the format's version. To save, fill your fields, call
  `inventory.CaptureState(save)` and `warpRegistry.CaptureState(save)` (discovered warp points go in `warps`), set
  `done`, `room` and `stairsBack` (`RoomSession.CurrentRef` and `SaveStairs`), and call `migrator.Save(saveFile, save)`.
  To load, `migrator.Load(saveFile)`, then `inventory.RestoreState(save)`, `warpRegistry.RestoreState(save)` (after
  registering the warp points) and `Persistent.RestoreAll`. When the format changes, raise the version and `Add` a step
  from the old version. See `MinimalSaves` and `MinimalAdventureBootstrap.SaveNow` and `TryContinue`.
- Rename a world or room without breaking saves: the engine's save keys (visited rooms, dungeon counters, `RoomRef`
  and warp ids) use `WorldDefBase.Id` and `RoomDefBase.Id`, which are the asset name while the `id` field is blank. Set
  `id` to the current name, then rename the asset. Build your own keys from `Id` as well. The world inspector reports
  rooms of one world, or linked worlds, that share an id.
- Change the room size: set `RoomGrid.Current = new RoomGrid(12, 10, 1f)` once at startup. Both counts must be even and
  at least 4, so each edge has two middle doorway tiles.
- Give one world rooms of another size (a cramped cave below a wide overworld): tick Own Grid on the world and set its
  tiles and tile size, or call `world.SetGrid(new RoomGrid(6, 6, 1f))`. Validation, flooding, `RoomSession` and
  `RoomBuildPipeline` read each world's rooms at its own grid, and stairs can join worlds of different sizes. In your own
  code, read a world's rooms inside `using (RoomGrid.Use(world.Grid))`, and the current room's grid from
  `RoomSession.CurrentGrid` (`RoomEntered` already runs at the entered room's grid).
- Use a flat camera: pass your own `CameraRigSettings` to `CameraRig.Create`.
- Make a 2D game: set `RoomGrid.Current = new RoomGrid(16, 10, 1f, RoomPlane.XY)` before anything is built, and create
  the camera with `new CameraRigSettings { Orthographic = true }` (an `OrthographicSize` of 0 fits the room). Tiles,
  doors, edge exits and camera poses then use X east and Y north, with the camera looking along +Z, and doors get a
  `BoxCollider2D`. Thrown objects and song triggers find 2D colliders too (thrown objects fly in the plane from where
  they're thrown, with `OnHitTarget2D` and `IsWorldGeometry2D` for your own checks). See the Minimal Adventure 2D sample:
  `Adventure2DWorld` (the grid, `BuildRoom` and the 2D build check), `Adventure2DBootstrap` (the orthographic rig and
  `Physics2D` queries) and `Player2D` (a `Rigidbody2D` player).
- Add post-processing or other camera effects yourself after `CameraRig.Create`; the engine has no render-pipeline dependency.
- Use the Input System: install `com.unity.inputsystem`. When Active Input Handling is "Input System Package (New)",
  `new InputBindings()` reads the keyboard, mouse and every `Gamepad` through `InputSystemSource`, including on-screen
  and virtual gamepads. With "Both", legacy input stays the default, so pass `new InputSystemSource()` yourself. The same
  `KeyCode` bindings, saved bindings and HUD labels work either way. `JoystickButton0`-`9` follow the standard gamepad
  layout (A, B, X, Y, LB, RB, Back, Start, L3, R3), and `Horizontal`/`Vertical` read the left stick. Add other axes with
  `SetAxis("RightTrigger", () => Gamepad.current?.rightTrigger.ReadValue() ?? 0f)`.

## API reference

All runtime code is in the `Devlander.RelicEngine` namespace and assembly `Devlander.RelicEngine.Runtime`. Every public
type is listed here; `ReadmeQuickStartTests` fails if one is missing. Every public type and member, in the runtime and
editor assemblies, also carries XML documentation (`///` comments), so your IDE shows it on hover and in completion.

**Rooms and worlds**

| Type | Purpose |
|---|---|
| `RoomGrid`, `RoomGrid.Scope`, `RoomPlane` | Room size in tiles, tile size, and the plane rooms lie on (XZ for 3D, XY for 2D). `TileCenter`, `TryGetTile`, `OnPlane`, `PlanePosition` and `EdgeCenter` convert between tiles and positions. `RoomGrid.Current` is the grid in use: the game's (`Default`), or a world's own inside `using (RoomGrid.Use(world.Grid))`. |
| `TileSet` | The tile characters a room may use, what passing each one takes (`""` always, `null` never, or a condition), and each tile's description and colour (`Describe`) for the inspector's legend and the room painter. |
| `RoomDefBase`, `RoomDefBase.Side` | A room as rows of tile characters, with doorway, start-tile and layout checks, and the `Id` its save keys use. Derive it for your rooms. |
| `WorldDefBase` | A grid of rooms with a start cell and the `Id` its save keys use, optionally with rooms of its own size (`ownGrid`, `SetGrid`, `Grid`). `LinkedWorlds` follows stairs; `Validate` checks that doorways match. |

**Room loop**

| Type | Purpose |
|---|---|
| `RoomSession` | Builds every room of a set of worlds and runs the loop: edge exits, camera slides, stairs, warps and save references. `RestoreDug` calls back once per dug tile of a built room, for redrawing holes after a load. |
| `IRoomFactory` | Your code that fills a room's root object with its tiles, doors and props. |
| `RoomInstance` | One built room: its world, data, grid cell, centre and root object. |
| `RoomExit` | An edge crossing: the side, the room beyond and where to arrive in it. |
| `RoomSessionSettings` | Entry inset, spacing between worlds, and the slide time used without a `CameraRig`. |
| `RoomBuildPipeline`, `RoomBuildSettings`, `RoomBuildResult` | Builds a room under its root: one door per doorway through `Door.Create` and your `IDoorHost`, then every tile through a registry. The result lists the doors and the tiles with no builder. |
| `TileBuilderRegistry`, `TileBuildContext` | Which code builds each tile character, and what a builder gets: world, room, root, column, row, position and persistent id. |
| `PersistentIds` | The id formats saves use: `<world id>/<room id>/<col>,<row>` for tiles, `<world id>/<room id>/door-<side>` for doors and `<world id>/<room id>/dig/<col>,<row>` for dug tiles (`ForDug`, read back with `TryParseDug`). |

**Conditions and items**

| Type | Purpose |
|---|---|
| `ConditionEvaluator`, `ConditionVocabulary` | Parse and evaluate condition strings; the vocabulary names your items and verbs. |
| `Inventory`, `IItemCatalog` | Item counts, story flags, visited rooms and per-world counters; the catalog maps item names to ids. |

**Reachability**

| Type | Purpose |
|---|---|
| `RoomFlood`, `IFloodRules`, `TileNode` | Flood fill of what a player can reach with an inventory. Your rules decide doors, pits, stairs and special moves. |
| `ProgressionSolver`, `ICollectableSource`, `Collectable` | Flood, collect what can be got, repeat until nothing changes. Your source lists the collectables and says when each can be got. |
| `ProgressionOptions`, `ProgressionResult` | An item to hold back, extra progress such as trades, and the iteration limit; the result has the reached tiles, final inventory, and collected, held-back and uncollected lists. |

**Saving**

| Type | Purpose |
|---|---|
| `SaveFile` | One save slot as JSON, written so a crash never loses the last good save. |
| `AdventureSaveState`, `SavedItem` | What every adventure saves: items, flags, per-world counters, visited rooms, done ids, discovered warp points (`warps`), the room and the stairs. Derive it for your game's own fields. `Inventory.CaptureState` and `RestoreState` fill and read it, and `WarpRegistry.CaptureState` and `RestoreState` do the same for `warps`. |
| `SaveMigrator<T>` | The save format's version and the steps that bring older saves up to date. `Load` migrates as it loads, `Save` stamps the version, and a save from a newer build loads with a warning. |
| `RoomRef` | A saved spot: world id, room cell and position in the room. |
| `Persistent`, `IPersistenceHost`, `IPersistentRestorable` | Marks an object whose change (opened, broken, collected) is saved, and restores it on load; `Persistent.RestoreAll` restores every done one under a set of roots. |

**Doors and puzzles**

| Type | Purpose |
|---|---|
| `Door`, `DoorKind`, `DoorBuild`, `IDoorHost` | Locked, boss and shutter doors. The host decides keys, prompts and sounds; `DoorBuild` is what you dress. |
| `IRoomRequirement`, `PuzzleTriggerBase`, `RoomPuzzle` | Room puzzles a shutter can wait for (torches, switches); `RoomPuzzle.AllRequirementsMet` checks a room. |
| `IHookTarget`, `HookPostBase` | Anchor posts for a grappling hook. |

**Things to use**

| Type | Purpose |
|---|---|
| `IActor`, `IInteractable`, `IPrompt` | Who uses things, what can be used, and the hint shown while facing it. |
| `InteractionPrompts` | Global interact key label hook (`KeyLabel`) and `"<key>: <verb>"` formatter (`Format`) so remapping updates every prompt. |
| `LootContainerBase` | A chest that opens once, swings its lid and gives a reward. |
| `ShopCounterBase` | A counter that shows a ware, takes payment (with configurable `CurrencyName`) and can sell out. |
| `BarkSpeakerBase` | A sign or character that cycles through lines. |
| `MilestoneAltarBase`, `MilestoneAltarBase.Milestone` | An altar that grants one-time rewards as a collectible count reaches each threshold, with `OnAllMilestonesClaimed` when finished. |

**Breakables, lifting and throwing**

| Type | Purpose |
|---|---|
| `DamageKind`, `IDamageReceiver` | A kind of damage (an id and a name) and anything that can be hit. The engine defines only `DamageKind.Throw`; a game defines its own, such as `new DamageKind(0, "Sword")`. |
| `IBreakableObstacle`, `BreakableObstacleBase` | Obstacles that break from chosen kinds of damage, and can be lifted (the `lift` verb), with a 3D or 2D collider. |
| `ILiftable`, `ThrownObstacleBase` | Lifting an obstacle overhead, and its flight when thrown: 3D physics on XZ; on XY it flies in the plane and finds 2D and 3D colliders. |

**Hazards**

| Type | Purpose |
|---|---|
| `IPitWalker`, `PitLogic`, `PitZoneBase` | Pits that make actors fall and respawn. |
| `ISwimmer`, `WaterLogic`, `WaterZoneBase` | Swimming and diving rules, and water zones. |
| `IDigTarget`, `DigSpotBase` | Spots that can be dug up once (the `dig` verb), saved through `Persistent`. |
| `ToolObstacleBase` | Obstacles cleared by a tool, saved through `Persistent`. |

**Health**

| Type | Purpose |
|---|---|
| `HealthState` | Hit points, invulnerability with blinking, knockback, stun and hit flash. Call `Step` every frame. |

**Dialogue**

| Type | Purpose |
|---|---|
| `NpcDef`, `DialogueNode`, `DialogueChoice`, `DialogueEffect` | A character's conversation graph, with conditions and effects. |
| `DialogueSession`, `IDialogueHost` | Runs a conversation; the host supplies conditions, sounds and saving. |

**Map, warps and songs**

| Type | Purpose |
|---|---|
| `DungeonMapState`, `DungeonCellState`, `DungeonRoomMarkers` | A world's map grid from visited rooms, map and compass items, and room markers. |
| `WarpRegistry`, `WarpPoint` | Warp points across worlds, which ones have been discovered, and cycling between them. `CaptureState` writes the discovered ids into a save's `warps`; `RestoreState` reads them back, skipping ids with no registered point, and returns how many it restored. |
| `ISongTrigger`, `SongTriggerUtility` | Objects that react when an instrument is played nearby, found by 3D colliders, and 2D ones too on XY. |

**Camera, sound and animation**

| Type | Purpose |
|---|---|
| `CameraRig`, `CameraRigSettings` | The room camera: perspective (pitch, field of view, a separate side-view pitch) or orthographic (`OrthographicSize`, 0 fits the room), with distance and slide time. On the XY plane it faces the room head-on. |
| `SoundHub` | Sound effects and looping area music, with volumes, mute, ducking, play counts and placeholder sounds. |
| `AnimDriver` | Plays Animator states by name, with one-shot states that return to the loop. |

**Input, pause and settings**

| Type | Purpose |
|---|---|
| `InputBindings`, `InputActionBinding`, `InputBindingSnapshot` | Remappable actions: keys, gamepad buttons and axes, saved bindings and HUD labels. |
| `IInputSource`, `UnityInputSource` | Where input comes from. `UnityInputSource` reads the legacy Input Manager. |
| `InputSystemSource`, `InputSystemMap` | Input through the Input System package (compiled only when it's installed), and the KeyCode-to-Input System tables. |
| `PauseSubscreen` | Pause open/close state and wrapping pages; your game freezes time and draws them. |
| `GameSettings`, `GameSettingsData` | Saves audio levels and key bindings as JSON. |

**Editor** (namespace `Devlander.RelicEngine.Editor`, assembly `Devlander.RelicEngine.Editor`)

| Type | Purpose |
|---|---|
| `RoomDefBaseEditor` | The room inspector: a paintable grid (pick a tile from the palette, click or drag; right-click picks a cell's tile), the tile legend, and validation problems outlined on their cells. |
| `RoomPainter` | The painter's operations as plain methods: `Paint`, `PaintLine`, `Line`, `Fit`, `TryGetTile` and `CellsNamedBy`. |
| `WorldDefBaseEditor` | The world inspector: an interactive room grid with problems marked. |
| `WorldValidationUtility`, `WorldValidationReport`, `DoorwayMismatch` | The checks behind the world inspector and **Tools > Relic Engine > Validate Selected World**, including `CheckIds` for save ids that are shared or unusable. |

## Compatibility

- Unity 6000.5 or newer (developed on 6000.5.4f1). Nothing in the runtime assembly depends on a render pipeline.
- Rooms lie on the XZ plane unless `RoomGrid.Current.Plane` is `XY`. Set the grid before building rooms or creating the
  camera; doors remember the plane they were made on.
- Uses Unity's built-in physics, 2D physics, audio, animation and JSON serialization modules, declared in `package.json`.
- Doors and breakables use 3D colliders on the XZ plane and 2D colliders on XY (doors get a `BoxCollider2D`; lifting
  switches off a `Collider2D`). `ThrownObstacleBase` and `SongTriggerUtility` find what they touch with
  `Physics.OverlapSphere`, and on XY with `Physics2D.OverlapCircleAll` as well, so 2D colliders come first and 3D ones
  still work.
- Editor inspectors live in `Devlander.RelicEngine.Editor`.
- Tests need `com.unity.test-framework` (1.6.0 tested).
- Optional: `com.unity.inputsystem` 1.0.0 or newer (1.19.0 tested). `InputSystemSource` and its tests compile only when
  it is installed, and projects without it are unaffected.
- Serialization: `RoomDefBase` fields (`rows`, `stairsTo`) and `WorldDefBase` fields (`width`, `height`, `rooms`, `start`, `indoor`, `theme`)
  keep their names; a game's derived asset keeps working when it moves its base class into this package.

## Troubleshooting

- **`FormatException: unknown name` from a condition**: the name is not an item key from your `IItemCatalog`, a verb in
  the vocabulary, or an `f.` flag. For `lift` or `dig`, see Verbs the engine assumes.
- **`ArgumentException` from `new RoomGrid`**: both counts must be even and at least 4, and the tile size positive.
- **Room "needs N rows"**: `RoomGrid.Current` differs from the room's data. Set it before assets are validated. For a world
  with its own grid, read its rooms inside `RoomGrid.Use(world.Grid)`.
- **A derived room shows "unknown tile"**: add the character to your `TileSet` legend. Give it a description and colour with
  `Describe` so the room inspector's Tile legend explains it.
- **Rooms overlap, or the player arrives in the wrong place**: set `RoomGrid.Current` before `RoomSession.Build`. The
  session reads it for room sizes and tile positions.
- **Stairs up do nothing after a warp**: this is by design. A warp into another world drops the stairs that no longer
  lead out of it.
- **`InvalidOperationException` from `UnityEngine.Input`**: Active Input Handling is the Input System only, but the
  bindings use legacy input. Install `com.unity.inputsystem`, so `new InputBindings()` picks `InputSystemSource`, or pass
  one yourself.
- **A gamepad button does nothing with the Input System**: only `JoystickButton0`-`9` (and `Joystick1Button0`-`9` and up)
  map, onto the standard layout. Buttons 10-19 have no standard meaning.
- **A save forgets visited rooms, keys or opened chests after an asset was renamed**: the keys used the old asset name.
  Set the world's or room's `id` to the old name.
- **Package Manager can't resolve the git URL**: check that your Git credentials can read the private repository, and
  that the tag after `#` exists.

## License

MIT. See [LICENSE](LICENSE).

## Contributing

Private for now. Report bugs and request features as issues in the `Devlander-Software/relic-engine` repository, and run
the EditMode and PlayMode tests before sending a change.

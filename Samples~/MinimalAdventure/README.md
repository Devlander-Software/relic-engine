# Minimal Adventure

A two-room adventure built entirely in code, with no scenes, prefabs or art. Open the chest for the key, unlock the door,
and find the treasure in the next room.

## Run it

- **Tools > Relic Engine > Samples > Play Minimal Adventure** opens a new, unsaved scene with the sample in it and presses
  Play. Or add `MinimalAdventureBootstrap` to an empty GameObject in an empty scene and press Play yourself.
- Move with WASD, the arrow keys or the left stick. Open and unlock with E, Space or the south gamepad button.
- **Tools > Relic Engine > Samples > Check Minimal Adventure** runs the reachability check and logs whether the world can
  be finished. For scripts and CI:

  ```sh
  Unity -batchmode -nographics -projectPath <project> \
    -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure.Editor.MinimalAdventureMenu.CheckAndExit
  ```

  It exits with 0 when the world can be finished and 1 when it can't.

## What each file shows

| File | Engine feature |
|---|---|
| `MinimalItems.cs` | `IItemCatalog`: item ids and the names condition strings use |
| `MinimalRoom.cs`, `MinimalWorld.cs` | `RoomDefBase` with a `TileSet` of your own tiles (two chests), and `WorldDefBase` |
| `MinimalAdventureWorld.cs` | Rooms written as text, `WorldDefBase.Validate`, and the reachability check: `ProgressionSolver` with `IFloodRules` and an `ICollectableSource` (`MinimalChests`) |
| `MinimalAdventureBootstrap.cs` | `RoomSession` with an `IRoomFactory` (rooms, edge exits, camera slides), `Door.Create` with an `IDoorHost`, `InputBindings` (legacy input or the Input System) and HUD labels |
| `MinimalChest.cs` | `LootContainerBase`: a chest that opens once and gives an item |

The sample sets `RoomGrid.Current` to its 10 x 8 grid while it runs, and puts the previous grid back afterwards. It uses
primitive shapes coloured through `Material.color`, so it needs no assets in any render pipeline.

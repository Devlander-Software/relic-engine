# Minimal Adventure

A two-room adventure built entirely in code, with no scenes, prefabs or art. Open the chest for the key, unlock the door,
and find the treasure in the next room. It saves each time you enter a room, so you can stop and continue.

## Run it

- **Tools > Relic Engine > Samples > Play Minimal Adventure** opens a new, unsaved scene with the sample in it and presses
  Play. Or add `MinimalAdventureBootstrap` to an empty GameObject in an empty scene and press Play yourself.
- **Tools > Relic Engine > Samples > Continue Minimal Adventure** does the same but loads the save: the items you held,
  the chests you opened and the doors you unlocked, in the last room you entered. It's greyed out until there is a save.
  (On the bootstrap, that's the **Continue Save** checkbox.)
- Move with WASD, the arrow keys or the left stick. Open and unlock with E, Space or the south gamepad button.
- **Tools > Relic Engine > Samples > Check Minimal Adventure** runs the check and logs the result: whether the world can be
  finished, and a save round trip (open the key chest, save, load into a fresh inventory, and confirm the chest is still
  open and the key still held). For scripts and CI:

  ```sh
  Unity -batchmode -nographics -projectPath <project> \
    -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure.Editor.MinimalAdventureMenu.CheckAndExit
  ```

  It exits with 0 when both pass and 1 when either fails.

The save is `relic-engine-minimal-adventure.json` in `Application.persistentDataPath`, a file of its own, so it never
touches your game's saves. The check's round trip uses a temporary file and deletes it.

## What each file shows

| File | Engine feature |
|---|---|
| `MinimalItems.cs` | `IItemCatalog`: item ids and the names condition strings use |
| `MinimalRoom.cs`, `MinimalWorld.cs` | `RoomDefBase` with a `TileSet` of your own tiles (two chests), and `WorldDefBase` |
| `MinimalAdventureWorld.cs` | Rooms written as text and `WorldDefBase.Validate`; `BuildRoom`, which turns tiles into objects with `RoomBuildPipeline` and a `TileBuilderRegistry` so chests and doors get `PersistentIds`; and the check: `ProgressionSolver` with `IFloodRules` and an `ICollectableSource` (`MinimalChests`), plus the save round trip |
| `MinimalSaves.cs` | A save class derived from `AdventureSaveState` with a field of its own, a `SaveMigrator<T>` and a `SaveFile` |
| `MinimalAdventureBootstrap.cs` | `RoomSession` with an `IRoomFactory` (rooms, edge exits, camera slides), `Door.Create` with an `IDoorHost`, saving on `RoomEntered` and continuing (`IPersistenceHost`, `Inventory.CaptureState` and `RestoreState`, `Persistent.RestoreAll`, `RoomSession.CurrentRef` and `TryEnter`), `InputBindings` (legacy input or the Input System) and HUD labels |
| `MinimalChest.cs` | `LootContainerBase`: a chest that opens once, gives an item, and stays open after a load |

The sample sets `RoomGrid.Current` to its 10 x 8 grid while it runs, and puts the previous grid back afterwards. It uses
primitive shapes coloured through `Material.color`, so it needs no assets in any render pipeline.

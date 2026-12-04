# Minimal Adventure 2D

The Minimal Adventure on the XY plane, for 2D games: the same two rooms, built entirely in code with no scenes, prefabs or
imported art. Open the chest for the key, unlock the door, and find the treasure in the next room. It shows the engine's
2D side, which otherwise only its tests use: `RoomPlane.XY`, an orthographic `CameraRig` and 2D colliders.

## Run it

- **Tools > Relic Engine > Samples > Play Minimal Adventure 2D** opens a new, unsaved scene with the sample in it and
  presses Play. Or add `Adventure2DBootstrap` to an empty GameObject in an empty scene and press Play yourself.
- Move with WASD, the arrow keys or the left stick. Open and unlock with E, Space or the south gamepad button.
- **Tools > Relic Engine > Samples > Check Minimal Adventure 2D** runs the check and logs the result: whether the world
  can be finished (`ProgressionSolver`, the same check as the 3D sample), and whether both rooms build as 2D (walls,
  chests and the door with 2D colliders, no 3D colliders, every sprite on the room's plane). For scripts and CI:

  ```sh
  Unity -batchmode -nographics -projectPath <project> \
    -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure2D.Editor.Adventure2DMenu.CheckAndExit
  ```

  It exits with 0 when both pass and 1 when either fails.

## What each file shows

| File | Engine feature |
|---|---|
| `Items2D.cs` | `IItemCatalog`: item ids and the names condition strings use |
| `Room2D.cs`, `World2D.cs` | `RoomDefBase` with a `TileSet` of your own tiles (two chests), and `WorldDefBase` |
| `Adventure2DWorld.cs` | A `RoomGrid` on `RoomPlane.XY`; rooms written as text; `BuildRoom`, which turns tiles into sprites with `BoxCollider2D`s through `RoomBuildPipeline` (doors from `Door.Create` get a `BoxCollider2D` on XY); and the check: `ProgressionSolver` with `IFloodRules` and an `ICollectableSource`, plus the 2D build check |
| `Adventure2DBootstrap.cs` | `RoomSession` on the XY plane with an orthographic `CameraRig` (`CameraRigSettings.Orthographic`, an `OrthographicSize` of 0 fits each room), edge exits, `IDoorHost`, `Physics2D` overlap queries for what's in reach, and `InputBindings` |
| `Player2D.cs` | A player moved by a top-down `Rigidbody2D` (no gravity), so walls, chests and doors stop it |
| `Chest2D.cs` | `LootContainerBase` in 2D: it opens once, gives an item, and darkens its lid instead of swinging it |

Sprites are a one-unit white square made in code (`Adventure2DWorld.Square`, from `Texture2D.whiteTexture`) and tinted
with `SpriteRenderer.color`, so the sample needs no assets. It sets `RoomGrid.Current` to its 10 x 8 grid of one-unit
tiles while it runs, and puts the previous grid back afterwards. The 3D Minimal Adventure sample shows saving and
continuing; this one leaves saving out to stay small.

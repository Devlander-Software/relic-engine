using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// A grid of rooms. rooms[y * width + x], with y = 0 the southern row; an empty slot means no room there. Derive a
    /// ScriptableObject from this to give your game a typed accessor and an asset-menu entry.
    /// </summary>
    public abstract class WorldDefBase : ScriptableObject
    {
        /// <summary>
        /// Rooms across, west to east.
        /// </summary>
        public int width = 3;
        /// <summary>
        /// Rooms deep, south to north.
        /// </summary>
        public int height = 3;
        /// <summary>
        /// The rooms, row by row from the south-west corner: rooms[y * width + x]. A null entry is an empty cell.
        /// </summary>
        public RoomDefBase[] rooms;
        /// <summary>
        /// The grid cell of the starting room. It must contain a player start tile (P).
        /// </summary>
        [Tooltip("Grid cell of the starting room; it must contain a player start tile (P).")]
        public Vector2Int start;
        /// <summary>
        /// Indoors: a game may use this to pick dimmer light and different materials.
        /// </summary>
        [Tooltip("Indoors: a game may use this to pick dimmer light and different materials.")]
        public bool indoor;
        /// <summary>
        /// A game-defined theme name for colours and light.
        /// </summary>
        [Tooltip("A game-defined theme name for colours and light.")]
        public string theme = "";
        [Tooltip("The id saves use for this world: visited rooms, dungeon counters, saved spots, warp and Persistent ids. " +
                 "Blank uses the asset name. To rename the asset without breaking saves, first set this to the current name.")]
        /// <summary>
        /// The id saves use for this world (visited rooms, dungeon counters, saved spots, warp and Persistent ids);
        /// blank uses the asset name. Read it through Id. To rename the asset without breaking saves, first set this to
        /// the current name.
        /// </summary>
        public string id = "";

        /// <summary>
        /// The id save keys use: id, or the asset name when id is blank. Linked worlds need different ids.
        /// </summary>
        public string Id => string.IsNullOrWhiteSpace(id) ? name : id.Trim();

        /// <summary>
        /// Gives this world rooms of their own size (gridTiles, gridTileSize). Off, its rooms use the game's grid
        /// (RoomGrid.Default).
        /// </summary>
        [Tooltip("Give this world rooms of their own size. Off: its rooms use the game's grid (RoomGrid.Current).")]
        public bool ownGrid;
        /// <summary>
        /// With ownGrid: tiles across (x) and deep (y), each even and at least 4.
        /// </summary>
        [Tooltip("With Own Grid: tiles across (x) and deep (y), each even and at least 4.")]
        public Vector2Int gridTiles = new Vector2Int(10, 8);
        /// <summary>
        /// With ownGrid: the size of a tile in world units.
        /// </summary>
        [Tooltip("With Own Grid: the size of a tile in world units.")]
        public float gridTileSize = 1.5f;

        [System.NonSerialized] RoomGrid ownGridCache;

        /// <summary>
        /// The grid this world's rooms use: its own (on the game's plane) when ownGrid is set, otherwise the game's
        /// grid, RoomGrid.Default. The engine reads a world's rooms inside RoomGrid.Use(world.Grid); do the same in
        /// your own code. An own grid RoomGrid can't take falls back to the game's grid, and Validate reports it.
        /// </summary>
        public RoomGrid Grid => ownGrid && TryGetOwnGrid(out var grid, out _) ? grid : RoomGrid.Default;

        /// <summary>
        /// For a world made in code: gives it rooms of this size, or the game's grid again with null. The grid must lie
        /// on the game's plane.
        /// </summary>
        public void SetGrid(RoomGrid grid)
        {
            if (grid == null)
            {
                ownGrid = false;
                return;
            }

            if (grid.Plane != RoomGrid.Default.Plane)
            {
                throw new System.ArgumentException($"a world's grid must lie on the game's plane ({RoomGrid.Default.Plane})", nameof(grid));
            }

            ownGrid = true;
            gridTiles = new Vector2Int(grid.Cols, grid.Rows);
            gridTileSize = grid.TileSize;
            ownGridCache = grid;
        }

        /// <summary>
        /// This world's own grid from gridTiles and gridTileSize, or why RoomGrid can't take them.
        /// </summary>
        public bool TryGetOwnGrid(out RoomGrid grid, out string error)
        {
            var plane = RoomGrid.Default.Plane;
            var cached = ownGridCache;
            if (cached != null && cached.Cols == gridTiles.x && cached.Rows == gridTiles.y && cached.TileSize == gridTileSize && cached.Plane == plane)
            {
                grid = cached;
                error = null;
                return true;
            }

            if (gridTiles.x < 4 || gridTiles.y < 4 || gridTiles.x % 2 != 0 || gridTiles.y % 2 != 0 || gridTileSize <= 0f)
            {
                grid = null;
                error = $"its own grid needs even sizes of at least 4 and a positive tile size (has {gridTiles.x} x {gridTiles.y}, tile {gridTileSize})";
                return false;
            }

            ownGridCache = grid = new RoomGrid(gridTiles.x, gridTiles.y, gridTileSize, plane);
            error = null;
            return true;
        }

        /// <summary>
        /// This world and every world its stairs lead to, transitively; this one first.
        /// </summary>
        public List<WorldDefBase> LinkedWorlds()
        {
            var found = new List<WorldDefBase> { this };
            for (int i = 0; i < found.Count; i++)
            {
                if (found[i].rooms == null) continue;
                foreach (var room in found[i].rooms)
                {
                    if (room != null && room.stairsTo != null && !found.Contains(room.stairsTo))
                    {
                        found.Add(room.stairsTo);
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The rooms array exists and has one slot per grid cell. A world still being set up may not; GetRoom then
        /// returns null for every cell and Validate reports the problem.
        /// </summary>
        public bool RoomsMatchSize => rooms != null && width > 0 && height > 0 && rooms.Length == width * height;

        /// <summary>
        /// The room at a grid cell, or null for an empty cell, a cell off the grid, or a rooms array that doesn't match
        /// width x height.
        /// </summary>
        public RoomDefBase GetRoom(int x, int y) =>
            RoomsMatchSize && x >= 0 && y >= 0 && x < width && y < height ? rooms[y * width + x] : null;

        /// <summary>
        /// The grid step across an edge: west is (-1, 0), north is (0, 1).
        /// </summary>
        public static Vector2Int Step(RoomDefBase.Side side) => side switch
        {
            RoomDefBase.Side.West => Vector2Int.left,
            RoomDefBase.Side.East => Vector2Int.right,
            RoomDefBase.Side.North => Vector2Int.up,
            _ => Vector2Int.down,
        };

        /// <summary>
        /// Problems with the world, its rooms (at this world's grid) and their doorways.
        /// </summary>
        public List<string> Validate()
        {
            using (RoomGrid.Use(Grid))
            {
                var errors = ValidateRooms();
                if (ownGrid && !TryGetOwnGrid(out _, out var gridError)) errors.Insert(0, gridError);
                return errors;
            }
        }

        List<string> ValidateRooms()
        {
            var errors = new List<string>();
            if (rooms == null || rooms.Length != width * height)
            {
                errors.Add($"needs {width * height} room slots, has {rooms?.Length ?? 0}");
                return errors;
            }

            var startRoom = GetRoom(start.x, start.y);
            if (startRoom == null)
            {
                errors.Add($"start cell ({start.x},{start.y}) has no room");
            }

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var room = GetRoom(x, y);
                    if (room == null)
                    {
                        continue;
                    }

                    var roomErrors = room.Validate();
                    foreach (var e in roomErrors)
                    {
                        errors.Add($"{room.name} ({x},{y}): {e}");
                    }

                    if (roomErrors.Count > 0)
                    {
                        continue;
                    }

                    // Every doorway leads into a neighbour whose facing doorway is also open, and vice versa.
                    foreach (RoomDefBase.Side side in System.Enum.GetValues(typeof(RoomDefBase.Side)))
                    {
                        var step = Step(side);
                        var neighbour = GetRoom(x + step.x, y + step.y);
                        bool here = room.HasDoor(side);
                        bool there = neighbour != null && neighbour.Validate().Count == 0 && neighbour.HasDoor(RoomDefBase.Opposite(side));
                        if (here && neighbour == null)
                        {
                            errors.Add($"{room.name} ({x},{y}): {side} doorway leads off the map");
                        }
                        else if (here != there && neighbour != null)
                        {
                            errors.Add($"{room.name} ({x},{y}): {side} doorway doesn't match {neighbour.name}");
                        }
                    }
                }
            }

            if (startRoom != null && startRoom.Validate().Count == 0 && !startRoom.TryFindStart(out _))
            {
                errors.Add($"start room {startRoom.name} has no player start (P)");
            }

            return errors;
        }
    }
}

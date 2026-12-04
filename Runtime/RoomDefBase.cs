using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// One room's layout as a character grid: RoomGrid.Current.Rows strings of Cols characters, north row first.
    /// Doorways are the two middle tiles of an edge. A doorway is open floor, or a door (L locked, B boss, S shutter)
    /// on both of its tiles. A game derives from this to add its own tiles' meaning and per-room content, and supplies
    /// the TileSet that says which characters exist and what passes them.
    /// </summary>
    public abstract class RoomDefBase : ScriptableObject
    {
        /// <summary>
        /// Open floor.
        /// </summary>
        public const char Floor = '.';
        /// <summary>
        /// A wall: never passable. Outside the room counts as wall too.
        /// </summary>
        public const char Wall = '#';
        /// <summary>
        /// Where the player starts in the start room. Walkable like floor.
        /// </summary>
        public const char Start = 'P';
        /// <summary>
        /// A locked door, on both tiles of a doorway: a key opens it for good.
        /// </summary>
        public const char LockedDoor = 'L';
        /// <summary>
        /// A boss door, on both tiles of a doorway: the boss key opens it for good.
        /// </summary>
        public const char BossDoor = 'B';
        /// <summary>
        /// A shutter, on both tiles of a doorway: closed while its room's puzzle is unsolved
        /// (IDoorHost.IsShutterClosed).
        /// </summary>
        public const char Shutter = 'S';
        /// <summary>
        /// A ladder in a side-view room: climbs north and south.
        /// </summary>
        public const char Ladder = '=';

        /// <summary>
        /// An edge of a room; each has a doorway on its two middle tiles.
        /// </summary>
        public enum Side { West, East, North, South }

        [Tooltip("North row first, one character per tile. . floor  # wall  P player start  L locked door  B boss door  " +
                 "S shutter (doorways only)  = ladder (side-view). The game's own tiles are listed in the Tile legend below.")]
        /// <summary>
        /// The room's tiles: one string per row, north row first, one character per tile. The engine counts rows from
        /// the south (At).
        /// </summary>
        public string[] rows = new string[RoomGrid.Current.Rows];

        /// <summary>
        /// Where this room's stairs (a game-defined tile) lead: that world's start room. Null for none.
        /// </summary>
        [Tooltip("Where this room's stairs (a game-defined tile) lead: that world's start room.")]
        public WorldDefBase stairsTo;

        /// <summary>
        /// A side-view 2D passage: gravity pulls south, ladders (=) climb north and south, and the camera looks
        /// straight down.
        /// </summary>
        [Tooltip("Side-view 2D passage: gravity pulls south (-Z), ladders (=) climb north/south, and camera views straight down.")]
        public bool sideView;

        [Tooltip("The id saves use for this room within its world: warp and Persistent ids. Blank uses the asset name. " +
                 "To rename the asset without breaking saves, first set this to the current name.")]
        /// <summary>
        /// The id saves use for this room within its world (warp and Persistent ids); blank uses the asset name. Read
        /// it through Id. To rename the asset without breaking saves, first set this to the current name.
        /// </summary>
        public string id = "";

        /// <summary>
        /// The id save keys use: id, or the asset name when id is blank. The rooms of one world need different ids.
        /// </summary>
        public string Id => string.IsNullOrWhiteSpace(id) ? name : id.Trim();

        /// <summary>
        /// The characters this game's rooms may use.
        /// </summary>
        protected abstract TileSet Tiles { get; }

        /// <summary>
        /// The characters this room's game may use, and what each needs to walk through.
        /// </summary>
        public TileSet TileSet => Tiles;

        /// <summary>
        /// Whether a character is a door: locked, boss or shutter.
        /// </summary>
        public static bool IsDoor(char c) => c == LockedDoor || c == BossDoor || c == Shutter;

        /// <summary>
        /// Tile at (col, row): col 0 is the west edge, row 0 the south edge.
        /// </summary>
        public char At(int col, int row) => rows[RoomGrid.Current.Rows - 1 - row][col];

        /// <summary>
        /// The edge across the room: west for east, north for south.
        /// </summary>
        public static Side Opposite(Side side) => side switch
        {
            Side.West => Side.East,
            Side.East => Side.West,
            Side.North => Side.South,
            _ => Side.North,
        };

        /// <summary>
        /// The two doorway tiles on a side, and the tile just inside each one (where the player arrives).
        /// </summary>
        public static (Vector2Int door, Vector2Int inside)[] DoorCells(Side side)
        {
            var grid = RoomGrid.Current;
            int lastCol = grid.Cols - 1;
            int lastRow = grid.Rows - 1;
            int midCol = grid.Cols / 2;    // doorway columns midCol-1 and midCol
            int midRow = grid.Rows / 2;    // doorway rows midRow-1 and midRow
            switch (side)
            {
                case Side.West: return new[] { (new Vector2Int(0, midRow - 1), new Vector2Int(1, midRow - 1)), (new Vector2Int(0, midRow), new Vector2Int(1, midRow)) };
                case Side.East: return new[] { (new Vector2Int(lastCol, midRow - 1), new Vector2Int(lastCol - 1, midRow - 1)), (new Vector2Int(lastCol, midRow), new Vector2Int(lastCol - 1, midRow)) };
                case Side.North: return new[] { (new Vector2Int(midCol - 1, lastRow), new Vector2Int(midCol - 1, lastRow - 1)), (new Vector2Int(midCol, lastRow), new Vector2Int(midCol, lastRow - 1)) };
                default: return new[] { (new Vector2Int(midCol - 1, 0), new Vector2Int(midCol - 1, 1)), (new Vector2Int(midCol, 0), new Vector2Int(midCol, 1)) };
            }
        }

        /// <summary>
        /// A doorway that leads somewhere: open floor or a door.
        /// </summary>
        public bool HasDoor(Side side)
        {
            foreach (var (door, _) in DoorCells(side))
            {
                if (!Tiles.OpensDoorway(At(door.x, door.y)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The door on a side, if its doorway holds one.
        /// </summary>
        public bool TryGetDoor(Side side, out char door)
        {
            var cells = DoorCells(side);
            door = At(cells[0].door.x, cells[0].door.y);
            return IsDoor(door);
        }

        /// <summary>
        /// Finds the first tile with this character, column by column from the west edge, each from the south edge.
        /// </summary>
        /// <returns>False, with cell left at its default, when the room has no such tile.</returns>
        public bool TryFind(char tile, out Vector2Int cell)
        {
            var grid = RoomGrid.Current;
            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    if (At(c, r) == tile)
                    {
                        cell = new Vector2Int(c, r);
                        return true;
                    }
                }
            }

            cell = default;
            return false;
        }

        /// <summary>
        /// Finds the player start (P).
        /// </summary>
        public bool TryFindStart(out Vector2Int cell) => TryFind(Start, out cell);

        /// <summary>
        /// How many tiles of the room hold this character.
        /// </summary>
        public int Count(char c)
        {
            int n = 0;
            foreach (var row in rows)
            {
                foreach (var ch in row)
                {
                    if (ch == c) n++;
                }
            }

            return n;
        }

        /// <summary>
        /// Problems with this room on its own; neighbours are checked by WorldDefBase.Validate.
        /// </summary>
        public List<string> Validate()
        {
            var grid = RoomGrid.Current;
            var tiles = Tiles;
            var errors = new List<string>();
            if (rows == null || rows.Length != grid.Rows)
            {
                errors.Add($"needs {grid.Rows} rows, has {rows?.Length ?? 0}");
                return errors;
            }

            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] == null || rows[i].Length != grid.Cols)
                {
                    errors.Add($"row {i} needs {grid.Cols} characters, has {rows[i]?.Length ?? 0}");
                    continue;
                }

                foreach (var ch in rows[i])
                {
                    if (!tiles.IsKnown(ch))
                    {
                        errors.Add($"row {i} has unknown tile '{ch}'");
                    }
                }
            }

            if (errors.Count > 0)
            {
                return errors;
            }

            // Edges are solid except at doorways; a doorway is open (or the same door) on both tiles or on neither.
            var doorTiles = new HashSet<Vector2Int>();
            foreach (Side side in System.Enum.GetValues(typeof(Side)))
            {
                var cells = DoorCells(side);
                char a = At(cells[0].door.x, cells[0].door.y);
                char b = At(cells[1].door.x, cells[1].door.y);
                if (tiles.OpensDoorway(a) != tiles.OpensDoorway(b) || (IsDoor(a) || IsDoor(b)) && a != b)
                {
                    errors.Add($"{side} doorway is half open, or has two different doors");
                }

                foreach (var (door, inside) in cells)
                {
                    doorTiles.Add(door);
                    if (tiles.OpensDoorway(a) && tiles.OpensDoorway(b) && !tiles.Walkable(At(inside.x, inside.y)))
                    {
                        errors.Add($"{side} doorway is blocked just inside, at tile ({inside.x},{inside.y})");
                    }
                }
            }

            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    char tile = At(c, r);
                    bool edge = c == 0 || r == 0 || c == grid.Cols - 1 || r == grid.Rows - 1;
                    bool doorway = doorTiles.Contains(new Vector2Int(c, r));
                    if (edge && !doorway && tiles.Walkable(tile))
                    {
                        errors.Add($"edge tile ({c},{r}) is open but is not a doorway");
                    }

                    if (IsDoor(tile) && !doorway)
                    {
                        errors.Add($"door '{tile}' at ({c},{r}) is not in a doorway");
                    }
                }
            }

            if (Count(Start) > 1)
            {
                errors.Add("more than one player start");
            }

            ValidateContent(errors);
            return errors;
        }

        /// <summary>
        /// A game's own checks (a chest needs an item, a shop counter needs wares...). Add messages to errors.
        /// </summary>
        protected virtual void ValidateContent(List<string> errors)
        {
        }
    }
}

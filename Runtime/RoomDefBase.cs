using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // One room's layout as a character grid: RoomGrid.Current.Rows strings of Cols characters, north row first.
    // Doorways are the two middle tiles of an edge. A doorway is open floor, or a door (L locked, B boss, S shutter)
    // on both of its tiles. A game derives from this to add its own tiles' meaning and per-room content, and
    // supplies the TileSet that says which characters exist and what passes them.
    public abstract class RoomDefBase : ScriptableObject
    {
        public const char Floor = '.';
        public const char Wall = '#';
        public const char Start = 'P';
        public const char LockedDoor = 'L';
        public const char BossDoor = 'B';
        public const char Shutter = 'S';
        public const char Ladder = '=';

        public enum Side { West, East, North, South }

        [Tooltip("North row first, one character per tile. . floor  # wall  P player start  L locked door  B boss door  " +
                 "S shutter (doorways only)  = ladder (side-view). The game's own tiles are listed in the Tile legend below.")]
        public string[] rows = new string[RoomGrid.Current.Rows];

        [Tooltip("Where this room's stairs (a game-defined tile) lead: that world's start room.")]
        public WorldDefBase stairsTo;

        [Tooltip("Side-view 2D passage: gravity pulls south (-Z), ladders (=) climb north/south, and camera views straight down.")]
        public bool sideView;

        [Tooltip("The id saves use for this room within its world: warp and Persistent ids. Blank uses the asset name. " +
                 "To rename the asset without breaking saves, first set this to the current name.")]
        public string id = "";

        // The id save keys use: id, or the asset name when id is blank. The rooms of one world need different ids.
        public string Id => string.IsNullOrWhiteSpace(id) ? name : id.Trim();

        // The characters this game's rooms may use.
        protected abstract TileSet Tiles { get; }

        public TileSet TileSet => Tiles;

        public static bool IsDoor(char c) => c == LockedDoor || c == BossDoor || c == Shutter;

        // Tile at (col, row): col 0 is the west edge, row 0 the south edge.
        public char At(int col, int row) => rows[RoomGrid.Current.Rows - 1 - row][col];

        public static Side Opposite(Side side) => side switch
        {
            Side.West => Side.East,
            Side.East => Side.West,
            Side.North => Side.South,
            _ => Side.North,
        };

        // The two doorway tiles on a side, and the tile just inside each one (where the player arrives).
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

        // A doorway that leads somewhere: open floor or a door.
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

        // The door on a side, if its doorway holds one.
        public bool TryGetDoor(Side side, out char door)
        {
            var cells = DoorCells(side);
            door = At(cells[0].door.x, cells[0].door.y);
            return IsDoor(door);
        }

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

        public bool TryFindStart(out Vector2Int cell) => TryFind(Start, out cell);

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

        // Problems with this room on its own; neighbours are checked by WorldDefBase.Validate.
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

        // A game's own checks (a chest needs an item, a shop counter needs wares...). Add messages to errors.
        protected virtual void ValidateContent(List<string> errors)
        {
        }
    }
}

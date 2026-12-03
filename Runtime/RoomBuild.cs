using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // The Persistent ids saves use, in the formats every game built on the engine has used so far.
    public static class PersistentIds
    {
        // "<world id>/<room id>": the start of every id in a room.
        public static string ForRoom(WorldDefBase world, RoomDefBase room)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (room == null) throw new ArgumentNullException(nameof(room));
            return $"{world.Id}/{room.Id}";
        }

        // "<world id>/<room id>/<col>,<row>": an object on a tile.
        public static string ForTile(string roomId, int col, int row) => $"{roomId}/{col},{row}";

        // "<world id>/<room id>/door-<side>": the door in one of a room's doorways.
        public static string ForDoor(string roomId, RoomDefBase.Side side) => $"{roomId}/door-{side}";

        // "<world id>/<room id>/dig/<col>,<row>": a tile that has been dug.
        public static string ForDug(string roomId, int col, int row) => $"{roomId}/dig/{col},{row}";

        // Reads an id made by ForDug: the room's id ("<world id>/<room id>") and the dug cell. False for any other id,
        // and for one whose cell isn't two non-negative whole numbers.
        public static bool TryParseDug(string id, out string roomId, out Vector2Int cell)
        {
            roomId = null;
            cell = default;
            if (string.IsNullOrEmpty(id)) return false;
            int at = id.IndexOf("/dig/", StringComparison.Ordinal);
            if (at <= 0) return false;
            string[] parts = id.Substring(at + "/dig/".Length).Split(',');
            if (parts.Length != 2
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int col)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int row))
            {
                return false;
            }

            roomId = id.Substring(0, at);
            cell = new Vector2Int(col, row);
            return true;
        }
    }

    // One tile being built: where it is, what it is, and the id its saved state uses.
    public readonly struct TileBuildContext
    {
        public TileBuildContext(WorldDefBase world, RoomDefBase room, Transform root, int column, int row, char tile,
            Vector3 localPosition, string roomId)
        {
            World = world;
            Room = room;
            Root = root;
            Column = column;
            Row = row;
            Tile = tile;
            LocalPosition = localPosition;
            RoomId = roomId;
            PersistentId = PersistentIds.ForTile(roomId, column, row);
        }

        public WorldDefBase World { get; }
        public RoomDefBase Room { get; }
        public Transform Root { get; }           // the room's root, at the room's centre
        public int Column { get; }               // 0 is the west edge
        public int Row { get; }                  // 0 is the south edge
        public char Tile { get; }
        public Vector3 LocalPosition { get; }    // the tile's centre relative to Root: RoomGrid.Current.TileCenter
        public string RoomId { get; }            // "<world id>/<room id>"
        public string PersistentId { get; }      // "<world id>/<room id>/<col>,<row>": give it to Persistent.Add for a saved object
    }

    // Which code builds each tile character. Register a builder per character, or several characters at once; Skip
    // marks characters that need nothing of their own (plain floor, the player start).
    public sealed class TileBuilderRegistry
    {
        static readonly Action<TileBuildContext> Nothing = _ => { };
        readonly Dictionary<char, Action<TileBuildContext>> builders = new Dictionary<char, Action<TileBuildContext>>();

        // Registers the builder for each character in tiles, replacing one registered before.
        public TileBuilderRegistry Add(string tiles, Action<TileBuildContext> build)
        {
            if (string.IsNullOrEmpty(tiles)) throw new ArgumentException("name at least one tile character", nameof(tiles));
            if (build == null) throw new ArgumentNullException(nameof(build));
            foreach (char tile in tiles) builders[tile] = build;
            return this;
        }

        public TileBuilderRegistry Add(char tile, Action<TileBuildContext> build) => Add(tile.ToString(), build);

        // Tiles that are known but build nothing themselves.
        public TileBuilderRegistry Skip(string tiles) => Add(tiles, Nothing);

        public bool Contains(char tile) => builders.ContainsKey(tile);

        public bool TryGet(char tile, out Action<TileBuildContext> build) => builders.TryGetValue(tile, out build);

        public IEnumerable<char> Tiles => builders.Keys;
    }

    // How RoomBuildPipeline builds doors, and what runs for every tile.
    public sealed class RoomBuildSettings
    {
        // Doors are built through Door.Create with this host; null builds no doors.
        public IDoorHost DoorHost;
        public int DoorLayer;
        // Dresses each door's model (see DoorBuild). Optional.
        public Action<DoorBuild> DressDoor;
        // Runs for every tile, before the tile's own builder: floors, for example.
        public Action<TileBuildContext> EachTile;
    }

    // What a build made and found.
    public sealed class RoomBuildResult
    {
        public int TilesBuilt { get; internal set; }
        public List<Door> Doors { get; } = new List<Door>();
        // Cells whose tile has no builder in the registry (and isn't a door in a doorway); they get only EachTile.
        public List<Vector2Int> UnknownTiles { get; } = new List<Vector2Int>();
    }

    // Builds a room under its root: one door per doorway that holds one, then every tile through a TileBuilderRegistry.
    // Tiles go column by column from the west edge, each column from the south edge, so a room builds the same way every
    // time. Positions come from RoomGrid.Current, on its plane (XZ or XY). Locked and boss doors get a Persistent with
    // PersistentIds.ForDoor; shutters open again by themselves, so they aren't saved.
    public static class RoomBuildPipeline
    {
        public static RoomBuildResult Build(WorldDefBase world, RoomDefBase room, Transform root, TileBuilderRegistry registry,
            RoomBuildSettings settings = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (room == null) throw new ArgumentNullException(nameof(room));
            if (root == null) throw new ArgumentNullException(nameof(root));
            if (registry == null) throw new ArgumentNullException(nameof(registry));

            using (RoomGrid.Use(world.Grid))
            {
                return BuildAtGrid(world, room, root, registry, settings);
            }
        }

        static RoomBuildResult BuildAtGrid(WorldDefBase world, RoomDefBase room, Transform root, TileBuilderRegistry registry, RoomBuildSettings settings)
        {
            var result = new RoomBuildResult();
            var grid = RoomGrid.Current;
            if (!Fits(room, grid))
            {
                Debug.LogWarning($"RoomBuildPipeline: {room.name} doesn't match the {grid.Cols} x {grid.Rows} room grid; nothing built.");
                return result;
            }

            string roomId = PersistentIds.ForRoom(world, room);
            if (settings?.DoorHost != null)
            {
                foreach (RoomDefBase.Side side in Enum.GetValues(typeof(RoomDefBase.Side)))
                {
                    if (!room.TryGetDoor(side, out char tile) || !Door.TryGetKind(tile, out var kind)) continue;
                    var door = Door.Create(root, kind, side, settings.DoorHost, settings.DoorLayer, settings.DressDoor);
                    if (kind != DoorKind.Shutter) Persistent.Add(door.gameObject, PersistentIds.ForDoor(roomId, side));
                    result.Doors.Add(door);
                }
            }

            var doorways = DoorwayCells(room);
            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    char tile = room.At(c, r);
                    var context = new TileBuildContext(world, room, root, c, r, tile, grid.TileCenter(c, r), roomId);
                    settings?.EachTile?.Invoke(context);
                    if (registry.TryGet(tile, out var build)) build(context);
                    else if (!(RoomDefBase.IsDoor(tile) && doorways.Contains(new Vector2Int(c, r)))) result.UnknownTiles.Add(new Vector2Int(c, r));
                    result.TilesBuilt++;
                }
            }

            return result;
        }

        // The cells of a room whose tile has no builder (door tiles in doorways count as built), at world's grid (or
        // RoomGrid.Current without one). Lets a test check every room of a game without building it.
        public static List<Vector2Int> FindUnknownTiles(RoomDefBase room, TileBuilderRegistry registry, WorldDefBase world = null)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));
            if (registry == null) throw new ArgumentNullException(nameof(registry));
            using (RoomGrid.Use(world != null ? world.Grid : null))
            {
                return FindUnknownAtGrid(room, registry);
            }
        }

        static List<Vector2Int> FindUnknownAtGrid(RoomDefBase room, TileBuilderRegistry registry)
        {
            var unknown = new List<Vector2Int>();
            var grid = RoomGrid.Current;
            if (!Fits(room, grid)) return unknown;

            var doorways = DoorwayCells(room);
            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    char tile = room.At(c, r);
                    if (!registry.Contains(tile) && !(RoomDefBase.IsDoor(tile) && doorways.Contains(new Vector2Int(c, r))))
                    {
                        unknown.Add(new Vector2Int(c, r));
                    }
                }
            }

            return unknown;
        }

        static HashSet<Vector2Int> DoorwayCells(RoomDefBase room)
        {
            var cells = new HashSet<Vector2Int>();
            foreach (RoomDefBase.Side side in Enum.GetValues(typeof(RoomDefBase.Side)))
            {
                if (!room.TryGetDoor(side, out _)) continue;
                foreach (var (door, _) in RoomDefBase.DoorCells(side)) cells.Add(door);
            }

            return cells;
        }

        static bool Fits(RoomDefBase room, RoomGrid grid)
        {
            if (room.rows == null || room.rows.Length != grid.Rows) return false;
            foreach (var row in room.rows)
            {
                if (row == null || row.Length != grid.Cols) return false;
            }

            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// The Persistent ids saves use, in the formats every game built on the engine has used so far.
    /// </summary>
    public static class PersistentIds
    {
        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;": the start of every id in a room.
        /// </summary>
        public static string ForRoom(WorldDefBase world, RoomDefBase room)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (room == null) throw new ArgumentNullException(nameof(room));
            return $"{world.Id}/{room.Id}";
        }

        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;/&lt;col&gt;,&lt;row&gt;": an object on a tile.
        /// </summary>
        public static string ForTile(string roomId, int col, int row) => $"{roomId}/{col},{row}";

        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;/door-&lt;side&gt;": the door in one of a room's doorways.
        /// </summary>
        public static string ForDoor(string roomId, RoomDefBase.Side side) => $"{roomId}/door-{side}";

        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;/dig/&lt;col&gt;,&lt;row&gt;": a tile that has been dug.
        /// </summary>
        public static string ForDug(string roomId, int col, int row) => $"{roomId}/dig/{col},{row}";

        /// <summary>
        /// Reads an id made by ForDug: the room's id ("&lt;world id&gt;/&lt;room id&gt;") and the dug cell. False for
        /// any other id, and for one whose cell isn't two non-negative whole numbers.
        /// </summary>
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

    /// <summary>
    /// One tile being built: where it is, what it is, and the id its saved state uses.
    /// </summary>
    public readonly struct TileBuildContext
    {
        /// <summary>
        /// The context for one tile; PersistentId is built from roomId, column and row.
        /// </summary>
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

        /// <summary>
        /// The world being built.
        /// </summary>
        public WorldDefBase World { get; }
        /// <summary>
        /// The room being built.
        /// </summary>
        public RoomDefBase Room { get; }
        /// <summary>
        /// the room's root, at the room's centre
        /// </summary>
        public Transform Root { get; }
        /// <summary>
        /// 0 is the west edge
        /// </summary>
        public int Column { get; }
        /// <summary>
        /// 0 is the south edge
        /// </summary>
        public int Row { get; }
        /// <summary>
        /// The tile's character.
        /// </summary>
        public char Tile { get; }
        /// <summary>
        /// the tile's centre relative to Root: RoomGrid.Current.TileCenter
        /// </summary>
        public Vector3 LocalPosition { get; }
        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;"
        /// </summary>
        public string RoomId { get; }
        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;/&lt;col&gt;,&lt;row&gt;": give it to Persistent.Add for a saved object
        /// </summary>
        public string PersistentId { get; }
    }

    /// <summary>
    /// Which code builds each tile character. Register a builder per character, or several characters at once; Skip
    /// marks characters that need nothing of their own (plain floor, the player start).
    /// </summary>
    public sealed class TileBuilderRegistry
    {
        static readonly Action<TileBuildContext> Nothing = _ => { };
        readonly Dictionary<char, Action<TileBuildContext>> builders = new Dictionary<char, Action<TileBuildContext>>();

        /// <summary>
        /// Registers the builder for each character in tiles, replacing one registered before.
        /// </summary>
        public TileBuilderRegistry Add(string tiles, Action<TileBuildContext> build)
        {
            if (string.IsNullOrEmpty(tiles)) throw new ArgumentException("name at least one tile character", nameof(tiles));
            if (build == null) throw new ArgumentNullException(nameof(build));
            foreach (char tile in tiles) builders[tile] = build;
            return this;
        }

        /// <summary>
        /// Registers the builder for one character, replacing one registered before. Returns this, so calls chain.
        /// </summary>
        public TileBuilderRegistry Add(char tile, Action<TileBuildContext> build) => Add(tile.ToString(), build);

        /// <summary>
        /// Tiles that are known but build nothing themselves.
        /// </summary>
        public TileBuilderRegistry Skip(string tiles) => Add(tiles, Nothing);

        /// <summary>
        /// Whether a builder (or Skip) is registered for the character.
        /// </summary>
        public bool Contains(char tile) => builders.ContainsKey(tile);

        /// <summary>
        /// The builder registered for a character, if any.
        /// </summary>
        public bool TryGet(char tile, out Action<TileBuildContext> build) => builders.TryGetValue(tile, out build);

        /// <summary>
        /// Every character with a builder (or Skip).
        /// </summary>
        public IEnumerable<char> Tiles => builders.Keys;
    }

    /// <summary>
    /// How RoomBuildPipeline builds doors, and what runs for every tile.
    /// </summary>
    public sealed class RoomBuildSettings
    {
        /// <summary>
        /// Doors are built through Door.Create with this host; null builds no doors.
        /// </summary>
        public IDoorHost DoorHost;
        /// <summary>
        /// The physics layer for door colliders.
        /// </summary>
        public int DoorLayer;
        /// <summary>
        /// Dresses each door's model (see DoorBuild). Optional.
        /// </summary>
        public Action<DoorBuild> DressDoor;
        /// <summary>
        /// Runs for every tile, before the tile's own builder: floors, for example.
        /// </summary>
        public Action<TileBuildContext> EachTile;
    }

    /// <summary>
    /// What a build made and found.
    /// </summary>
    public sealed class RoomBuildResult
    {
        /// <summary>
        /// How many tiles the build went through: every tile of the room when it matched the grid.
        /// </summary>
        public int TilesBuilt { get; internal set; }
        /// <summary>
        /// The doors built, one per doorway that holds one.
        /// </summary>
        public List<Door> Doors { get; } = new List<Door>();
        /// <summary>
        /// Cells whose tile has no builder in the registry (and isn't a door in a doorway); they get only EachTile.
        /// </summary>
        public List<Vector2Int> UnknownTiles { get; } = new List<Vector2Int>();
    }

    /// <summary>
    /// Builds a room under its root: one door per doorway that holds one, then every tile through a
    /// TileBuilderRegistry. Tiles go column by column from the west edge, each column from the south edge, so a room
    /// builds the same way every time. Positions come from RoomGrid.Current, on its plane (XZ or XY). Locked and boss
    /// doors get a Persistent with PersistentIds.ForDoor; shutters open again by themselves, so they aren't saved.
    /// </summary>
    public static class RoomBuildPipeline
    {
        /// <summary>
        /// Builds a room's doors and tiles under root, at world's grid.
        /// </summary>
        /// <param name="world">The world the room belongs to; its Id goes into the saved ids, and its Grid sets the
        /// tile positions.</param>
        /// <param name="room">The room to build. One that doesn't match the grid builds nothing, with a
        /// warning.</param>
        /// <param name="root">The room's root, at the room's centre.</param>
        /// <param name="registry">Which code builds each tile character.</param>
        /// <param name="settings">The door host and door dressing, and what runs for every tile. Optional: without a
        /// door host no doors are built.</param>
        /// <returns>The doors built and the tiles that had no builder.</returns>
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

        /// <summary>
        /// The cells of a room whose tile has no builder (door tiles in doorways count as built), at world's grid (or
        /// RoomGrid.Current without one). Lets a test check every room of a game without building it.
        /// </summary>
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

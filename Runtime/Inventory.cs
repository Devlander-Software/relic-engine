using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// How a game names and limits its items. The engine only ever sees integer ids; id 0 is "no item".
    /// </summary>
    public interface IItemCatalog
    {
        /// <summary>
        /// Resolves the key used in condition strings ("sword", "gloves") to an item id.
        /// </summary>
        bool TryParse(string key, out int id);

        /// <summary>
        /// The most of an item you can carry (int.MaxValue for no limit).
        /// </summary>
        int MaxCount(int id);
    }

    /// <summary>
    /// Flags describing notable uncollected / undefeated features in a dungeon room (revealed by a compass).
    /// </summary>
    [Flags]
    public enum DungeonRoomMarkers
    {
        /// <summary>
        /// Nothing to mark.
        /// </summary>
        None = 0,
        /// <summary>
        /// A chest that hasn't been opened.
        /// </summary>
        UncollectedChest = 1 << 0,
        /// <summary>
        /// A key that hasn't been picked up.
        /// </summary>
        UncollectedKey = 1 << 1,
        /// <summary>
        /// A boss that hasn't been beaten.
        /// </summary>
        Boss = 1 << 2,
        /// <summary>
        /// The world's start room (BuildGrid adds it).
        /// </summary>
        Start = 1 << 3,
    }

    /// <summary>
    /// Per-cell view of a WorldDefBase for mini-maps and dungeon map overlays.
    /// </summary>
    public struct DungeonCellState
    {
        /// <summary>
        /// The room's grid cell, west to east.
        /// </summary>
        public int X;
        /// <summary>
        /// The room's grid cell, south to north.
        /// </summary>
        public int Y;
        /// <summary>
        /// The room, or null for an empty cell.
        /// </summary>
        public RoomDefBase Room;
        /// <summary>
        /// Whether the player has been in the room.
        /// </summary>
        public bool Visited;
        /// <summary>
        /// Whether the player is in the room now.
        /// </summary>
        public bool Current;
        /// <summary>
        /// Whether the map shows the room: visited, or the world's map is held.
        /// </summary>
        public bool Revealed;
        /// <summary>
        /// Whether the world's compass is held, so Markers may be shown.
        /// </summary>
        public bool ShowMarkers;
        /// <summary>
        /// What the game's probe reported in the room, plus Start for the start room. Show them only with ShowMarkers
        /// (HasChest, HasKey and HasBoss check it).
        /// </summary>
        public DungeonRoomMarkers Markers;
        /// <summary>
        /// Whether the room has a doorway on its west edge.
        /// </summary>
        public bool HasDoorWest;
        /// <summary>
        /// Whether the room has a doorway on its east edge.
        /// </summary>
        public bool HasDoorEast;
        /// <summary>
        /// Whether the room has a doorway on its north edge.
        /// </summary>
        public bool HasDoorNorth;
        /// <summary>
        /// Whether the room has a doorway on its south edge.
        /// </summary>
        public bool HasDoorSouth;

        /// <summary>
        /// Whether the cell holds a room.
        /// </summary>
        public bool Exists => Room != null;
        /// <summary>
        /// Whether to show an unopened chest: the compass is held and the room has one.
        /// </summary>
        public bool HasChest => ShowMarkers && (Markers & DungeonRoomMarkers.UncollectedChest) != 0;
        /// <summary>
        /// Whether to show a key still to find: the compass is held and the room has one.
        /// </summary>
        public bool HasKey => ShowMarkers && (Markers & DungeonRoomMarkers.UncollectedKey) != 0;
        /// <summary>
        /// Whether to show a boss: the compass is held and the room has one still to beat.
        /// </summary>
        public bool HasBoss => ShowMarkers && (Markers & DungeonRoomMarkers.Boss) != 0;
        /// <summary>
        /// Whether this is the world's start room.
        /// </summary>
        public bool IsStart => (Markers & DungeonRoomMarkers.Start) != 0;
    }

    /// <summary>
    /// Builds a world's map grid from visited rooms, dungeon map/compass items, and a game-supplied marker probe.
    /// </summary>
    public static class DungeonMapState
    {
        /// <summary>
        /// One cell per grid cell of the world, at the world's own room size.
        /// </summary>
        /// <param name="world">The world to map.</param>
        /// <param name="inventory">What the player has: visited rooms, and the world's map and compass. Null shows
        /// nothing.</param>
        /// <param name="currentGridCell">The player's cell, marked Current; off the grid for none.</param>
        /// <param name="mapItemKey">The dungeon item name of the world's map, which reveals every room.</param>
        /// <param name="compassItemKey">The dungeon item name of the world's compass, which shows markers.</param>
        /// <param name="probeMarkers">Reports what's left in a room (world, room, x, y). Optional.</param>
        /// <returns>The grid, indexed [x, y], or null for a world with no cells.</returns>
        public static DungeonCellState[,] BuildGrid(
            WorldDefBase world,
            Inventory inventory,
            Vector2Int currentGridCell,
            string mapItemKey,
            string compassItemKey,
            Func<WorldDefBase, RoomDefBase, int, int, DungeonRoomMarkers> probeMarkers = null)
        {
            if (world == null || world.width <= 0 || world.height <= 0)
            {
                return null;
            }

            using var scope = RoomGrid.Use(world.Grid);   // doorways are read at the world's room size
            var grid = new DungeonCellState[world.width, world.height];
            bool hasMap = inventory != null && inventory.HasDungeonItem(world.Id, mapItemKey);
            bool hasCompass = inventory != null && inventory.HasDungeonItem(world.Id, compassItemKey);

            for (int x = 0; x < world.width; x++)
            {
                for (int y = 0; y < world.height; y++)
                {
                    var room = world.GetRoom(x, y);
                    if (room == null)
                    {
                        continue;
                    }

                    bool visited = inventory != null && inventory.IsRoomVisited(world.Id, x, y);
                    var markers = probeMarkers != null ? probeMarkers(world, room, x, y) : DungeonRoomMarkers.None;
                    if (x == world.start.x && y == world.start.y)
                    {
                        markers |= DungeonRoomMarkers.Start;
                    }

                    grid[x, y] = new DungeonCellState
                    {
                        X = x,
                        Y = y,
                        Room = room,
                        Visited = visited,
                        Current = x == currentGridCell.x && y == currentGridCell.y,
                        Revealed = visited || hasMap,
                        ShowMarkers = hasCompass,
                        Markers = markers,
                        HasDoorWest = room.HasDoor(RoomDefBase.Side.West),
                        HasDoorEast = room.HasDoor(RoomDefBase.Side.East),
                        HasDoorNorth = room.HasDoor(RoomDefBase.Side.North),
                        HasDoorSouth = room.HasDoor(RoomDefBase.Side.South),
                    };
                }
            }

            return grid;
        }

        /// <summary>
        /// Summarizes room discovery and remaining compass markers across a built grid.
        /// </summary>
        public static void Summarize(
            DungeonCellState[,] grid,
            out int totalRooms,
            out int visitedRooms,
            out int chestRooms,
            out int keyRooms,
            out bool bossAlive)
        {
            totalRooms = 0;
            visitedRooms = 0;
            chestRooms = 0;
            keyRooms = 0;
            bossAlive = false;
            if (grid == null)
            {
                return;
            }

            int w = grid.GetLength(0);
            int h = grid.GetLength(1);
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    var cell = grid[x, y];
                    if (!cell.Exists) continue;
                    totalRooms++;
                    if (cell.Visited) visitedRooms++;
                    if (cell.HasChest) chestRooms++;
                    if (cell.HasKey) keyRooms++;
                    if (cell.HasBoss) bossAlive = true;
                }
            }
        }
    }

    /// <summary>
    /// Item counts, story flags, visited rooms and per-world ("dungeon") counters. A count above one is a tier
    /// (gloves:2) or a stack (key:3). The world strings are world ids (WorldDefBase.Id).
    /// </summary>
    public class Inventory
    {
        /// <summary>
        /// The id that means no item.
        /// </summary>
        public const int NoItem = 0;

        readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        readonly Dictionary<string, int> dungeon = new Dictionary<string, int>();
        readonly HashSet<string> visited = new HashSet<string>();

        /// <summary>
        /// The game's items: their ids, names and limits.
        /// </summary>
        public IItemCatalog Catalog { get; }

        /// <summary>
        /// Story flags (met someone, a companion joined...). Conditions read them as "f.&lt;name&gt;".
        /// </summary>
        public readonly HashSet<string> Flags = new HashSet<string>();

        /// <summary>
        /// An empty inventory for the game's catalog.
        /// </summary>
        public Inventory(IItemCatalog catalog)
        {
            Catalog = catalog ?? throw new System.ArgumentNullException(nameof(catalog));
        }

        /// <summary>
        /// How many of an item the player holds.
        /// </summary>
        public int Count(int id) => counts.TryGetValue(id, out var n) ? n : 0;

        /// <summary>
        /// Whether the player holds at least count of an item.
        /// </summary>
        public bool Has(int id, int count = 1) => Count(id) >= count;

        /// <summary>
        /// Adds items, up to the catalog's MaxCount.
        /// </summary>
        public void Add(int id, int count = 1)
        {
            counts[id] = (int)System.Math.Min((long)Count(id) + count, Catalog.MaxCount(id));
        }

        /// <summary>
        /// Takes items away. False, taking none, when there aren't enough.
        /// </summary>
        public bool Remove(int id, int count = 1)
        {
            if (!Has(id, count))
            {
                return false;
            }

            counts[id] = Count(id) - count;
            return true;
        }

        /// <summary>
        /// Every item id with its count.
        /// </summary>
        public IEnumerable<KeyValuePair<int, int>> All => counts;

        /// <summary>
        /// Dungeon items (keys, maps, compasses...), per world: "&lt;world id&gt;|&lt;item name&gt;" -&gt; count. Item
        /// names are strings so saves stay readable.
        /// </summary>
        public int InDungeon(string world, string item) => dungeon.TryGetValue(world + "|" + item, out var n) ? n : 0;

        /// <summary>
        /// Whether the player holds at least one of a dungeon item in a world.
        /// </summary>
        public bool HasDungeonItem(string world, string item) =>
            !string.IsNullOrEmpty(world) && !string.IsNullOrEmpty(item) && InDungeon(world, item) > 0;

        /// <summary>
        /// Adds dungeon items (keys, a map, a compass) in a world.
        /// </summary>
        public void AddInDungeon(string world, string item, int count = 1)
        {
            dungeon[world + "|" + item] = InDungeon(world, item) + count;
        }

        /// <summary>
        /// Uses up one dungeon item in a world. False when there is none.
        /// </summary>
        public bool RemoveInDungeon(string world, string item)
        {
            if (InDungeon(world, item) <= 0) return false;
            dungeon[world + "|" + item] = InDungeon(world, item) - 1;
            return true;
        }

        /// <summary>
        /// Every dungeon item, as "&lt;world id&gt;|&lt;item name&gt;" with its count.
        /// </summary>
        public IEnumerable<KeyValuePair<string, int>> DungeonEntries => dungeon;

        /// <summary>
        /// From a save: "&lt;world id&gt;|&lt;item&gt;" with its count.
        /// </summary>
        public void SetDungeonEntry(string key, int count)
        {
            dungeon[key] = count;
        }

        static string VisitKey(string world, int x, int y) => $"{world}|{x},{y}";

        /// <summary>
        /// Records a visited room coordinate in the given world; returns true if it had not been visited before.
        /// </summary>
        public bool VisitRoom(string world, int x, int y) =>
            !string.IsNullOrEmpty(world) && visited.Add(VisitKey(world, x, y));

        /// <summary>
        /// Whether the player has been in the room at a world's grid cell.
        /// </summary>
        public bool IsRoomVisited(string world, int x, int y) =>
            !string.IsNullOrEmpty(world) && visited.Contains(VisitKey(world, x, y));

        /// <summary>
        /// How many rooms of a world the player has been in.
        /// </summary>
        public int VisitedCount(string world)
        {
            if (string.IsNullOrEmpty(world)) return 0;
            string prefix = world + "|";
            int n = 0;
            foreach (var entry in visited)
            {
                if (entry.StartsWith(prefix, StringComparison.Ordinal)) n++;
            }

            return n;
        }

        /// <summary>
        /// Every visited room, as "&lt;world id&gt;|&lt;x&gt;,&lt;y&gt;".
        /// </summary>
        public IEnumerable<string> VisitedEntries => visited;

        /// <summary>
        /// From a save: "&lt;world id&gt;|&lt;x&gt;,&lt;y&gt;".
        /// </summary>
        public void AddVisitedEntry(string key)
        {
            if (!string.IsNullOrEmpty(key)) visited.Add(key);
        }

        /// <summary>
        /// Empties the inventory: items, flags, dungeon items and visited rooms.
        /// </summary>
        public void Clear()
        {
            counts.Clear();
            Flags.Clear();
            dungeon.Clear();
            visited.Clear();
        }

        /// <summary>
        /// Writes the items, flags, per-world counters and visited rooms into a save, replacing what the save held for
        /// them. Counts of zero are left out. The save's other fields (done ids, room, stairs) are untouched.
        /// </summary>
        public void CaptureState(AdventureSaveState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.items = new List<SavedItem>();
            foreach (var pair in counts)
            {
                if (pair.Value > 0) state.items.Add(new SavedItem { item = pair.Key, count = pair.Value });
            }

            state.flags = new List<string>(Flags);
            state.dungeon = new List<string>();
            foreach (var pair in dungeon)
            {
                if (pair.Value > 0) state.dungeon.Add($"{pair.Key}={pair.Value}");
            }

            state.visited = new List<string>(visited);
        }

        /// <summary>
        /// A new save holding this inventory.
        /// </summary>
        public AdventureSaveState CaptureState()
        {
            var state = new AdventureSaveState();
            CaptureState(state);
            return state;
        }

        /// <summary>
        /// Replaces this inventory's contents with what a save holds. Counts are capped by the catalog as Add caps
        /// them, and per-world entries that don't parse ("&lt;world id&gt;|&lt;item&gt;=&lt;count&gt;") are skipped.
        /// </summary>
        public void RestoreState(AdventureSaveState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            Clear();
            if (state.items != null)
            {
                foreach (var saved in state.items)
                {
                    if (saved != null && saved.count > 0) Add(saved.item, saved.count);
                }
            }

            if (state.flags != null)
            {
                foreach (var flag in state.flags)
                {
                    if (!string.IsNullOrEmpty(flag)) Flags.Add(flag);
                }
            }

            if (state.dungeon != null)
            {
                foreach (var entry in state.dungeon)
                {
                    int eq = entry != null ? entry.LastIndexOf('=') : -1;
                    if (eq > 0 && int.TryParse(entry.Substring(eq + 1), out int count)) SetDungeonEntry(entry.Substring(0, eq), count);
                }
            }

            if (state.visited != null)
            {
                foreach (var entry in state.visited) AddVisitedEntry(entry);
            }
        }

        /// <summary>
        /// A copy with the same items, flags, dungeon items and visited rooms.
        /// </summary>
        public Inventory Clone()
        {
            var copy = new Inventory(Catalog);
            foreach (var pair in counts) copy.counts[pair.Key] = pair.Value;
            copy.Flags.UnionWith(Flags);
            foreach (var pair in dungeon) copy.dungeon[pair.Key] = pair.Value;
            copy.visited.UnionWith(visited);
            return copy;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // How a game names and limits its items. The engine only ever sees integer ids; id 0 is "no item".
    public interface IItemCatalog
    {
        // Resolves the key used in condition strings ("sword", "gloves") to an item id.
        bool TryParse(string key, out int id);

        // The most of an item you can carry (int.MaxValue for no limit).
        int MaxCount(int id);
    }

    // Flags describing notable uncollected / undefeated features in a dungeon room (revealed by a compass).
    [Flags]
    public enum DungeonRoomMarkers
    {
        None = 0,
        UncollectedChest = 1 << 0,
        UncollectedKey = 1 << 1,
        Boss = 1 << 2,
        Start = 1 << 3,
    }

    // Per-cell view of a WorldDefBase for mini-maps and dungeon map overlays.
    public struct DungeonCellState
    {
        public int X;
        public int Y;
        public RoomDefBase Room;
        public bool Visited;
        public bool Current;
        public bool Revealed;
        public bool ShowMarkers;
        public DungeonRoomMarkers Markers;
        public bool HasDoorWest;
        public bool HasDoorEast;
        public bool HasDoorNorth;
        public bool HasDoorSouth;

        public bool Exists => Room != null;
        public bool HasChest => ShowMarkers && (Markers & DungeonRoomMarkers.UncollectedChest) != 0;
        public bool HasKey => ShowMarkers && (Markers & DungeonRoomMarkers.UncollectedKey) != 0;
        public bool HasBoss => ShowMarkers && (Markers & DungeonRoomMarkers.Boss) != 0;
        public bool IsStart => (Markers & DungeonRoomMarkers.Start) != 0;
    }

    // Builds a world's map grid from visited rooms, dungeon map/compass items, and a game-supplied marker probe.
    public static class DungeonMapState
    {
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

        // Summarizes room discovery and remaining compass markers across a built grid.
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

    // Item counts, story flags, visited rooms and per-world ("dungeon") counters. A count above one is a tier (gloves:2) or a stack (key:3).
    // The world strings are world ids (WorldDefBase.Id).
    public class Inventory
    {
        public const int NoItem = 0;

        readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        readonly Dictionary<string, int> dungeon = new Dictionary<string, int>();
        readonly HashSet<string> visited = new HashSet<string>();

        public IItemCatalog Catalog { get; }

        // Story flags (met someone, a companion joined...). Conditions read them as "f.<name>".
        public readonly HashSet<string> Flags = new HashSet<string>();

        public Inventory(IItemCatalog catalog)
        {
            Catalog = catalog ?? throw new System.ArgumentNullException(nameof(catalog));
        }

        public int Count(int id) => counts.TryGetValue(id, out var n) ? n : 0;

        public bool Has(int id, int count = 1) => Count(id) >= count;

        public void Add(int id, int count = 1)
        {
            counts[id] = (int)System.Math.Min((long)Count(id) + count, Catalog.MaxCount(id));
        }

        public bool Remove(int id, int count = 1)
        {
            if (!Has(id, count))
            {
                return false;
            }

            counts[id] = Count(id) - count;
            return true;
        }

        public IEnumerable<KeyValuePair<int, int>> All => counts;

        // Dungeon items (keys, maps, compasses...), per world: "<world id>|<item name>" -> count. Item names are strings so saves stay readable.
        public int InDungeon(string world, string item) => dungeon.TryGetValue(world + "|" + item, out var n) ? n : 0;

        public bool HasDungeonItem(string world, string item) =>
            !string.IsNullOrEmpty(world) && !string.IsNullOrEmpty(item) && InDungeon(world, item) > 0;

        public void AddInDungeon(string world, string item, int count = 1)
        {
            dungeon[world + "|" + item] = InDungeon(world, item) + count;
        }

        public bool RemoveInDungeon(string world, string item)
        {
            if (InDungeon(world, item) <= 0) return false;
            dungeon[world + "|" + item] = InDungeon(world, item) - 1;
            return true;
        }

        public IEnumerable<KeyValuePair<string, int>> DungeonEntries => dungeon;

        // From a save: "<world id>|<item>" with its count.
        public void SetDungeonEntry(string key, int count)
        {
            dungeon[key] = count;
        }

        static string VisitKey(string world, int x, int y) => $"{world}|{x},{y}";

        // Records a visited room coordinate in the given world; returns true if it had not been visited before.
        public bool VisitRoom(string world, int x, int y) =>
            !string.IsNullOrEmpty(world) && visited.Add(VisitKey(world, x, y));

        public bool IsRoomVisited(string world, int x, int y) =>
            !string.IsNullOrEmpty(world) && visited.Contains(VisitKey(world, x, y));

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

        public IEnumerable<string> VisitedEntries => visited;

        // From a save: "<world id>|<x>,<y>".
        public void AddVisitedEntry(string key)
        {
            if (!string.IsNullOrEmpty(key)) visited.Add(key);
        }

        public void Clear()
        {
            counts.Clear();
            Flags.Clear();
            dungeon.Clear();
            visited.Clear();
        }

        // Writes the items, flags, per-world counters and visited rooms into a save, replacing what the save held for them.
        // Counts of zero are left out. The save's other fields (done ids, room, stairs) are untouched.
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

        // A new save holding this inventory.
        public AdventureSaveState CaptureState()
        {
            var state = new AdventureSaveState();
            CaptureState(state);
            return state;
        }

        // Replaces this inventory's contents with what a save holds. Counts are capped by the catalog as Add caps them,
        // and per-world entries that don't parse ("<world id>|<item>=<count>") are skipped.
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

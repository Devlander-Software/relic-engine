using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// One tile: world, room cell (X, Y) and tile (C, R).
    /// </summary>
    public readonly struct TileNode : IEquatable<TileNode>
    {
        /// <summary>
        /// The world the tile is in.
        /// </summary>
        public readonly WorldDefBase World;
        /// <summary>
        /// The room's grid cell in the world (X east, Y north) and the tile in the room (C column from the west edge, R
        /// row from the south edge).
        /// </summary>
        public readonly int X, Y, C, R;
        /// <summary>
        /// The tile (c, r) of the room at grid cell (x, y) of world w.
        /// </summary>
        public TileNode(WorldDefBase w, int x, int y, int c, int r) { World = w; X = x; Y = y; C = c; R = r; }
        /// <summary>
        /// Same world, room cell and tile.
        /// </summary>
        public bool Equals(TileNode o) => World == o.World && X == o.X && Y == o.Y && C == o.C && R == o.R;
        /// <summary>
        /// Same world, room cell and tile.
        /// </summary>
        public override bool Equals(object obj) => obj is TileNode o && Equals(o);
        /// <summary>
        /// A hash of the world, room cell and tile.
        /// </summary>
        public override int GetHashCode() => HashCode.Combine(World != null ? World.GetHashCode() : 0, X, Y, C, R);
    }

    /// <summary>
    /// The game's rules for moving around, as seen by the flood fill.
    /// </summary>
    public interface IFloodRules
    {
        /// <summary>
        /// Evaluates TileSet pass conditions against what the player carries.
        /// </summary>
        ConditionEvaluator Conditions { get; }

        /// <summary>
        /// True for the tile that leads down to the room's stairsTo world.
        /// </summary>
        bool IsStairs(char tile);

        /// <summary>
        /// True for a pit tile; a hop (PitSpan) clears that many of them in a straight line inside one room.
        /// </summary>
        bool IsPit(char tile);
        /// <summary>
        /// How many pit tiles in a row a hop clears with these items (0: none).
        /// </summary>
        int PitSpan(Inventory items);

        /// <summary>
        /// Whether the inventory opens this door tile (locked/boss/shutter). lockedDoors: how many locked doors the
        /// world has.
        /// </summary>
        bool CanPassDoor(char door, WorldDefBase world, RoomDefBase room, Inventory items, int lockedDoors);

        /// <summary>
        /// Extra ways to move from a reached tile (a grappling hook, a teleport). May be empty.
        /// </summary>
        IEnumerable<TileNode> ExtraMoves(TileNode from, RoomDefBase room, Inventory items);
    }

    /// <summary>
    /// Works out what a player can reach from room data alone: flood-fill the tiles they can pass with what they carry.
    /// Games wrap this in a loop that collects items and repeats until nothing new turns up.
    /// </summary>
    public static class RoomFlood
    {
        /// <summary>
        /// The four tile steps: west, east, north, south.
        /// </summary>
        public static readonly Vector2Int[] Steps = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };

        /// <summary>
        /// Each world is flooded at its own grid (WorldDefBase.Grid), so stairs can lead between worlds of different
        /// sizes.
        /// </summary>
        public static HashSet<TileNode> Flood(WorldDefBase start, List<WorldDefBase> worlds, Inventory items, IFloodRules rules)
        {
            var reached = new HashSet<TileNode>();
            var valid = new HashSet<RoomDefBase>();
            var locks = new Dictionary<WorldDefBase, int>();
            foreach (var world in worlds)
            {
                if (world == null) continue;
                int doorTiles = 0;
                if (world.RoomsMatchSize)   // a world still being set up has no rooms to reach
                {
                    using (RoomGrid.Use(world.Grid))
                    {
                        foreach (var room in world.rooms)
                        {
                            if (room == null || room.Validate().Count > 0) continue;
                            valid.Add(room);
                            doorTiles += room.Count(RoomDefBase.LockedDoor);
                        }
                    }
                }

                locks[world] = doorTiles / 2;   // a locked door fills both tiles of its doorway
            }

            var queue = new Queue<TileNode>();
            void Enter(WorldDefBase world)
            {
                using (RoomGrid.Use(world.Grid))
                {
                    var room = world.GetRoom(world.start.x, world.start.y);
                    if (room != null && valid.Contains(room) && room.TryFindStart(out var cell))
                    {
                        var node = new TileNode(world, world.start.x, world.start.y, cell.x, cell.y);
                        if (reached.Add(node)) queue.Enqueue(node);
                    }
                }
            }

            if (start != null) Enter(start);
            Action<WorldDefBase> enter = Enter;
            while (queue.Count > 0)
            {
                var n = queue.Dequeue();
                using (RoomGrid.Use(n.World.Grid))
                {
                    FloodFrom(n, valid, locks, items, rules, reached, queue, enter);
                }
            }

            return reached;
        }

        // One reached tile's neighbours, at its world's grid (the caller's scope).
        static void FloodFrom(TileNode n, HashSet<RoomDefBase> valid, Dictionary<WorldDefBase, int> locks, Inventory items, IFloodRules rules,
            HashSet<TileNode> reached, Queue<TileNode> queue, Action<WorldDefBase> enter)
        {
            var grid = RoomGrid.Current;
            {
                var here = n.World.GetRoom(n.X, n.Y);
                char standing = here.At(n.C, n.R);
                if (rules.IsStairs(standing) && here.stairsTo != null)
                {
                    enter(here.stairsTo);
                }

                foreach (var landing in rules.ExtraMoves(n, here, items))
                {
                    if (reached.Add(landing)) queue.Enqueue(landing);
                }

                if (here.sideView)
                {
                    FloodSideView(n, here, grid, valid, locks, items, rules, reached, queue);
                    return;
                }

                foreach (var step in Steps)
                {
                    int nx = n.X, ny = n.Y, nc = n.C + step.x, nr = n.R + step.y;

                    // Stepping off the edge from a doorway leads to the facing doorway tile of the neighbour.
                    if (nc < 0) { nx--; nc = grid.Cols - 1; }
                    else if (nc >= grid.Cols) { nx++; nc = 0; }
                    else if (nr < 0) { ny--; nr = grid.Rows - 1; }
                    else if (nr >= grid.Rows) { ny++; nr = 0; }

                    var room = n.World.GetRoom(nx, ny);
                    if (room == null || !valid.Contains(room)) continue;

                    // A hop clears pit tiles within a room, up to the span the inventory allows.
                    if (rules.IsPit(room.At(nc, nr)))
                    {
                        if (nx != n.X || ny != n.Y) continue;
                        int span = rules.PitSpan(items);
                        int pits = 0;
                        while (pits < span && InRoom(nc, nr) && rules.IsPit(room.At(nc, nr)))
                        {
                            pits++;
                            nc += step.x;
                            nr += step.y;
                        }

                        if (pits == 0 || !InRoom(nc, nr) || rules.IsPit(room.At(nc, nr))) continue;
                    }

                    char tile = room.At(nc, nr);
                    bool pass;
                    if (RoomDefBase.IsDoor(tile))
                    {
                        pass = rules.CanPassDoor(tile, n.World, room, items, locks[n.World]);
                    }
                    else
                    {
                        pass = rules.Conditions.Evaluate(room.TileSet.PassCondition(tile) ?? "false", items);
                    }

                    if (!pass) continue;

                    var next = new TileNode(n.World, nx, ny, nc, nr);
                    if (reached.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }

        /// <summary>
        /// Whether (c, r) is a tile of a room at RoomGrid.Current.
        /// </summary>
        public static bool InRoom(int c, int r) => c >= 0 && r >= 0 && c < RoomGrid.Current.Cols && r < RoomGrid.Current.Rows;

        // Side-view traversal: gravity pulls in -Z (row - 1), ladders (=) allow vertical climbing, and a hop
        // (PitSpan > 0) reaches 1 tile upward/diagonally or across a 1-tile (or 2-tile with span >= 2) horizontal gap.
        static void FloodSideView(
            TileNode n,
            RoomDefBase here,
            RoomGrid grid,
            HashSet<RoomDefBase> valid,
            Dictionary<WorldDefBase, int> locks,
            Inventory items,
            IFloodRules rules,
            HashSet<TileNode> reached,
            Queue<TileNode> queue)
        {
            bool IsPassable(char tile, WorldDefBase w, RoomDefBase r)
            {
                if (RoomDefBase.IsDoor(tile)) return rules.CanPassDoor(tile, w, r, items, locks[w]);
                if (rules.IsPit(tile)) return false;
                return rules.Conditions.Evaluate(r.TileSet.PassCondition(tile) ?? "false", items);
            }

            bool IsSupported(int c, int r)
            {
                if (here.At(c, r) == RoomDefBase.Ladder) return true;
                if (r <= 0) return false;
                char below = here.At(c, r - 1);
                if (below == RoomDefBase.Ladder) return true;
                if (rules.IsPit(below)) return false;
                return !IsPassable(below, n.World, here);
            }

            void TryStep(int dc, int dr)
            {
                int nx = n.X, ny = n.Y, nc = n.C + dc, nr = n.R + dr;
                if (nc < 0) { nx--; nc = grid.Cols - 1; }
                else if (nc >= grid.Cols) { nx++; nc = 0; }
                else if (nr < 0) { ny--; nr = grid.Rows - 1; }
                else if (nr >= grid.Rows) { ny++; nr = 0; }

                var room = n.World.GetRoom(nx, ny);
                if (room == null || !valid.Contains(room)) return;
                if (!IsPassable(room.At(nc, nr), n.World, room)) return;

                var next = new TileNode(n.World, nx, ny, nc, nr);
                if (reached.Add(next)) queue.Enqueue(next);
            }

            // Gravity pulls downward (-Z).
            TryStep(0, -1);

            // Ladders (=) climb upward (+Z), including stepping straight out a North doorway above a ladder.
            char standing = here.At(n.C, n.R);
            if (standing == RoomDefBase.Ladder || (n.R == grid.Rows - 1 && n.R > 0 && here.At(n.C, n.R - 1) == RoomDefBase.Ladder))
            {
                TryStep(0, 1);
            }

            if (!IsSupported(n.C, n.R))
            {
                return;
            }

            TryStep(-1, 0);
            TryStep(1, 0);

            int span = rules.PitSpan(items);
            if (span <= 0)
            {
                return;
            }

            TryStep(0, 1);
            for (int dx = -1; dx <= 1; dx += 2)
            {
                int hc = n.C + dx, hr = n.R + 1;
                if (InRoom(hc, hr) && IsPassable(here.At(hc, hr), n.World, here)
                    && ((InRoom(n.C, hr) && IsPassable(here.At(n.C, hr), n.World, here))
                        || (InRoom(hc, n.R) && IsPassable(here.At(hc, n.R), n.World, here))))
                {
                    var hopUp = new TileNode(n.World, n.X, n.Y, hc, hr);
                    if (reached.Add(hopUp)) queue.Enqueue(hopUp);
                }

                int g1 = n.C + dx, g2 = n.C + dx * 2;
                if (InRoom(g1, n.R) && IsPassable(here.At(g1, n.R), n.World, here)
                    && InRoom(g2, n.R) && IsPassable(here.At(g2, n.R), n.World, here))
                {
                    var gap = new TileNode(n.World, n.X, n.Y, g2, n.R);
                    if (reached.Add(gap)) queue.Enqueue(gap);

                    int g3 = n.C + dx * 3;
                    if (span >= 2 && InRoom(g3, n.R) && IsPassable(here.At(g3, n.R), n.World, here))
                    {
                        var longGap = new TileNode(n.World, n.X, n.Y, g3, n.R);
                        if (reached.Add(longGap)) queue.Enqueue(longGap);
                    }
                }
            }
        }

        /// <summary>
        /// Every tile of every valid room of a world, at the world's grid (visit runs inside its scope).
        /// </summary>
        public static void ForEachTile(WorldDefBase world, Action<TileNode, char> visit)
        {
            if (world == null) return;
            using (RoomGrid.Use(world.Grid))
            {
                var grid = RoomGrid.Current;
                for (int x = 0; x < world.width; x++)
                {
                    for (int y = 0; y < world.height; y++)
                    {
                        var room = world.GetRoom(x, y);
                        if (room == null || room.Validate().Count > 0) continue;
                        for (int c = 0; c < grid.Cols; c++)
                        {
                            for (int r = 0; r < grid.Rows; r++)
                            {
                                visit(new TileNode(world, x, y, c, r), room.At(c, r));
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Whether a reached tile is next to n, one step west, east, north or south in the same room. For things used
        /// from beside them, such as chests.
        /// </summary>
        /// <param name="reached">The tiles a flood reached.</param>
        /// <param name="n">The tile to check around.</param>
        public static bool NextToReached(HashSet<TileNode> reached, TileNode n)
        {
            foreach (var step in Steps)
            {
                if (reached.Contains(new TileNode(n.World, n.X, n.Y, n.C + step.x, n.R + step.y)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}

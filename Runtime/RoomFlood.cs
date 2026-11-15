using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // One tile: world, room cell (X, Y) and tile (C, R).
    public readonly struct TileNode : IEquatable<TileNode>
    {
        public readonly WorldDefBase World;
        public readonly int X, Y, C, R;
        public TileNode(WorldDefBase w, int x, int y, int c, int r) { World = w; X = x; Y = y; C = c; R = r; }
        public bool Equals(TileNode o) => World == o.World && X == o.X && Y == o.Y && C == o.C && R == o.R;
        public override bool Equals(object obj) => obj is TileNode o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(World != null ? World.GetHashCode() : 0, X, Y, C, R);
    }

    // The game's rules for moving around, as seen by the flood fill.
    public interface IFloodRules
    {
        ConditionEvaluator Conditions { get; }

        // True for the tile that leads down to the room's stairsTo world.
        bool IsStairs(char tile);

        // True for a pit tile; a hop (PitSpan) clears that many of them in a straight line inside one room.
        bool IsPit(char tile);
        int PitSpan(Inventory items);

        // Whether the inventory opens this door tile (locked/boss/shutter). lockedDoors: how many locked doors the world has.
        bool CanPassDoor(char door, WorldDefBase world, RoomDefBase room, Inventory items, int lockedDoors);

        // Extra ways to move from a reached tile (a grappling hook, a teleport). May be empty.
        IEnumerable<TileNode> ExtraMoves(TileNode from, RoomDefBase room, Inventory items);
    }

    // Works out what a player can reach from room data alone: flood-fill the tiles they can pass with what they carry.
    // Games wrap this in a loop that collects items and repeats until nothing new turns up.
    public static class RoomFlood
    {
        public static readonly Vector2Int[] Steps = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };

        public static HashSet<TileNode> Flood(WorldDefBase start, List<WorldDefBase> worlds, Inventory items, IFloodRules rules)
        {
            var grid = RoomGrid.Current;
            var reached = new HashSet<TileNode>();
            var valid = new HashSet<RoomDefBase>();
            var locks = new Dictionary<WorldDefBase, int>();
            foreach (var world in worlds)
            {
                int doorTiles = 0;
                foreach (var room in world.rooms)
                {
                    if (room == null || room.Validate().Count > 0) continue;
                    valid.Add(room);
                    doorTiles += room.Count(RoomDefBase.LockedDoor);
                }

                locks[world] = doorTiles / 2;   // a locked door fills both tiles of its doorway
            }

            var queue = new Queue<TileNode>();
            void Enter(WorldDefBase world)
            {
                var room = world.GetRoom(world.start.x, world.start.y);
                if (room != null && valid.Contains(room) && room.TryFindStart(out var cell))
                {
                    var node = new TileNode(world, world.start.x, world.start.y, cell.x, cell.y);
                    if (reached.Add(node)) queue.Enqueue(node);
                }
            }

            Enter(start);
            while (queue.Count > 0)
            {
                var n = queue.Dequeue();
                var here = n.World.GetRoom(n.X, n.Y);
                char standing = here.At(n.C, n.R);
                if (rules.IsStairs(standing) && here.stairsTo != null)
                {
                    Enter(here.stairsTo);
                }

                foreach (var landing in rules.ExtraMoves(n, here, items))
                {
                    if (reached.Add(landing)) queue.Enqueue(landing);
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

            return reached;
        }

        public static bool InRoom(int c, int r) => c >= 0 && r >= 0 && c < RoomGrid.Current.Cols && r < RoomGrid.Current.Rows;

        public static void ForEachTile(WorldDefBase world, Action<TileNode, char> visit)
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

using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The sample's two rooms, written as text, and the check that proves they can be finished.
    //
    //   West (start)          East
    //   ##########            ##########
    //   #........#            #........#
    //   #.K......#            #......T.#
    //   #........L            .........#
    //   #.P......L            .........#
    //   #........#            #........#
    //   #........#            #........#
    //   ##########            ##########
    //
    // P is where the player starts, K a chest with the key, L a locked door filling the doorway, T a chest with the
    // treasure. Rows are listed north first; the engine counts rows from the south.
    public static class MinimalAdventureWorld
    {
        // The rows above are 10 x 8 tiles. The tile size only sets how big the rooms are in world units.
        public static RoomGrid Grid { get; } = new RoomGrid(10, 8, 1.5f);

        static readonly string[] West =
        {
            "##########",
            "#........#",
            "#.K......#",
            "#........L",
            "#.P......L",
            "#........#",
            "#........#",
            "##########",
        };

        static readonly string[] East =
        {
            "##########",
            "#........#",
            "#......T.#",
            ".........#",
            ".........#",
            "#........#",
            "#........#",
            "##########",
        };

        // Makes the world and its rooms as in-memory assets. Free them with Destroy.
        public static MinimalWorld Build()
        {
            var world = ScriptableObject.CreateInstance<MinimalWorld>();
            world.name = "Minimal World";
            world.width = 2;
            world.height = 1;
            world.rooms = new RoomDefBase[] { Room("West", West), Room("East", East) };   // rooms[y * width + x]
            world.start = new Vector2Int(0, 0);
            return world;
        }

        public static void Destroy(MinimalWorld world)
        {
            if (world == null) return;
            foreach (var room in world.rooms ?? Array.Empty<RoomDefBase>()) Free(room);
            Free(world);
        }

        // Proves the world can be finished, the way a game's test would. ProgressionSolver floods what the player can
        // reach with what they carry, opens every chest next to a reached tile, and repeats until nothing new turns up.
        public static CompletionReport Check(MinimalWorld world)
        {
            var report = new CompletionReport();
            var savedGrid = RoomGrid.Current;
            RoomGrid.Current = Grid;
            try
            {
                report.Problems.AddRange(world.Validate());
                if (report.Problems.Count > 0) return report;

                var solved = ProgressionSolver.Solve(world, new Inventory(MinimalItems.Instance), new MinimalFloodRules(), new MinimalChests());
                foreach (var chest in solved.Collected)
                {
                    report.Steps.Add($"open the chest in {world.GetRoom(chest.Node.X, chest.Node.Y).name} for the {MinimalItems.Name(chest.Item)}");
                }

                var rooms = new HashSet<Vector2Int>();
                foreach (var node in solved.Reached) rooms.Add(new Vector2Int(node.X, node.Y));
                report.RoomsReached = rooms.Count;
                report.Completable = solved.Items.Has(MinimalItems.Treasure);
                if (!report.Completable) report.Problems.Add("the treasure can't be reached");
            }
            finally
            {
                RoomGrid.Current = savedGrid;
            }

            return report;
        }

        static MinimalRoom Room(string name, string[] rows)
        {
            var room = ScriptableObject.CreateInstance<MinimalRoom>();
            room.name = name;
            room.rows = (string[])rows.Clone();
            return room;
        }

        static void Free(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }
    }

    // What the reachability check found.
    public sealed class CompletionReport
    {
        public readonly List<string> Steps = new List<string>();
        public readonly List<string> Problems = new List<string>();
        public bool Completable;
        public int RoomsReached;

        public override string ToString() => Completable
            ? $"completable: {string.Join(", then ", Steps)}."
            : $"NOT completable: {string.Join("; ", Problems)}. Got as far as: {string.Join(", then ", Steps)}.";
    }

    // The chests the check can open: one item each, from any reached tile next to them.
    public sealed class MinimalChests : ICollectableSource
    {
        public IEnumerable<Collectable> Collectables(IReadOnlyList<WorldDefBase> worlds)
        {
            var found = new List<Collectable>();
            foreach (var world in worlds)
            {
                RoomFlood.ForEachTile(world, (node, tile) =>
                {
                    int item = MinimalRoom.ItemIn(tile);
                    if (item != Inventory.NoItem) found.Add(new Collectable(node, item));
                });
            }

            return found;
        }

        public bool CanCollect(Collectable chest, HashSet<TileNode> reached, Inventory items) => RoomFlood.NextToReached(reached, chest.Node);

        public void Grant(Collectable chest, Inventory items) => items.Add(chest.Item, chest.Count);
    }

    // How the check moves around: no stairs, pits or special moves, and a locked door needs one key per locked door in
    // its world (a key is used up when a door opens).
    public sealed class MinimalFloodRules : IFloodRules
    {
        public ConditionEvaluator Conditions { get; } = new ConditionEvaluator(new ConditionVocabulary(MinimalItems.Instance));

        public bool IsStairs(char tile) => false;
        public bool IsPit(char tile) => false;
        public int PitSpan(Inventory items) => 0;

        public bool CanPassDoor(char door, WorldDefBase world, RoomDefBase room, Inventory items, int lockedDoors) =>
            door == RoomDefBase.LockedDoor && items.Count(MinimalItems.Key) >= lockedDoors;

        public IEnumerable<TileNode> ExtraMoves(TileNode from, RoomDefBase room, Inventory items) => Array.Empty<TileNode>();
    }
}

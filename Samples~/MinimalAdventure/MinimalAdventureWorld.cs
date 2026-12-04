using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The sample's two rooms, written as text, how their tiles become objects, and the check that proves they can be
    // finished and that a save keeps what the player did.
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

        static readonly Color WallColor = new Color(0.45f, 0.45f, 0.5f);
        static readonly Color WoodColor = new Color(0.55f, 0.36f, 0.2f);
        static readonly Color LidColor = new Color(0.75f, 0.55f, 0.25f);
        static readonly Color DoorColor = new Color(0.4f, 0.22f, 0.12f);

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

        // Builds one room's walls, chests and doors under root through RoomBuildPipeline, so each chest and locked door
        // gets a Persistent with its id from PersistentIds ("<world id>/<room id>/<col>,<row>" and "/door-<side>"). Opening
        // a chest or unlocking a door marks that id done; Persistent.RestoreAll opens them again after a load. Without a
        // door host no doors are built.
        public static RoomBuildResult BuildRoom(WorldDefBase world, RoomDefBase room, Transform root, IChestOwner owner,
            IDoorHost doors = null)
        {
            var tiles = new TileBuilderRegistry()
                .Skip("" + RoomDefBase.Floor + RoomDefBase.Start)   // the floor is one slab under the whole room
                .Add(RoomDefBase.Wall, t => Shape(t.Root, "Wall", t.LocalPosition + Vector3.up * (RoomGrid.Current.TileSize / 2f),
                    Vector3.one * RoomGrid.Current.TileSize, WallColor, solid: true))
                .Add("" + MinimalRoom.KeyChest + MinimalRoom.TreasureChest, t => CreateChest(t, owner));

            return RoomBuildPipeline.Build(world, room, root, tiles, new RoomBuildSettings
            {
                DoorHost = doors,
                DressDoor = build => Shape(build.Model, "Planks", new Vector3(0f, build.TileSize / 2f, 0f), build.Size, DoorColor, solid: false),
            });
        }

        // Proves the world can be finished, the way a game's test would, and that a save keeps an opened chest.
        // ProgressionSolver floods what the player can reach with what they carry, opens every chest next to a reached
        // tile, and repeats until nothing new turns up.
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

                CheckSaveRoundTrip(world, report);
            }
            finally
            {
                RoomGrid.Current = savedGrid;
            }

            return report;
        }

        // The round trip a player makes: open the key chest, save, load into a fresh inventory, and check that the chest's
        // id is done, the key is held, and a rebuilt room shows the chest open. It saves to a temporary file, never the
        // player's own save.
        static void CheckSaveRoundTrip(MinimalWorld world, CompletionReport report)
        {
            var start = world.GetRoom(world.start.x, world.start.y);
            var file = new SaveFile("minimal-adventure-check.json")
            {
                Path = Path.Combine(Application.temporaryCachePath, "relic-engine-minimal-adventure-check.json"),
            };
            var player = new CheckPlayer();
            var previousHost = Persistent.Host;
            GameObject built = null;
            try
            {
                Persistent.Host = player;
                built = new GameObject("Minimal Adventure save check");
                BuildRoom(world, start, built.transform, player);
                var chest = built.GetComponentsInChildren<MinimalChest>().FirstOrDefault(c => c.Item == MinimalItems.Key);
                if (chest == null)
                {
                    report.Problems.Add("the save check found no key chest");
                    return;
                }

                string id = chest.GetComponent<Persistent>().Id;
                chest.Interact(null);   // gives the key and marks the chest's id done

                var save = new MinimalSave();
                player.Items.CaptureState(save);
                save.done = new List<string>(player.Done);
                MinimalSaves.Migrator.Save(file, save);

                var loaded = MinimalSaves.Migrator.Load(file);
                var fresh = new Inventory(MinimalItems.Instance);
                if (loaded != null) fresh.RestoreState(loaded);
                bool done = loaded != null && loaded.done.Contains(id);
                bool held = fresh.Has(MinimalItems.Key);

                Object.DestroyImmediate(built);
                built = new GameObject("Minimal Adventure save check");
                BuildRoom(world, start, built.transform, player);
                if (loaded != null) Persistent.RestoreAll(new[] { built }, loaded.done);
                bool open = built.GetComponentsInChildren<MinimalChest>().Any(c => c.Item == MinimalItems.Key && c.Opened);

                report.SaveRoundTrip = done && held && open;
                if (report.SaveRoundTrip) report.Steps.Add($"save and load: the key chest ({id}) stays open and the key is still held");
                else report.Problems.Add($"the save round trip lost something (chest done: {done}, key held: {held}, chest open again: {open})");
            }
            finally
            {
                Persistent.Host = previousHost;
                if (built != null) Object.DestroyImmediate(built);
                file.Delete();
            }
        }

        static void CreateChest(TileBuildContext tile, IChestOwner owner)
        {
            var chest = new GameObject("Chest").transform;
            chest.SetParent(tile.Root, false);
            chest.localPosition = tile.LocalPosition;
            Shape(chest, "Base", new Vector3(0f, 0.3f, 0f), new Vector3(1f, 0.6f, 0.8f), WoodColor, solid: true);
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(chest, false);
            hinge.localPosition = new Vector3(0f, 0.6f, 0.4f);   // the top of the back edge
            Shape(hinge, "Lid", new Vector3(0f, 0.1f, -0.4f), new Vector3(1.05f, 0.2f, 0.85f), LidColor, solid: false);
            chest.gameObject.AddComponent<MinimalChest>().Setup(owner, MinimalRoom.ItemIn(tile.Tile), hinge);
            Persistent.Add(chest.gameObject, tile.PersistentId);
        }

        static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();

        // A coloured cube. Not solid ones lose their collider. Materials are shared per colour (and made from the
        // render pipeline's default material), so this works in edit mode too and needs no assets.
        public static void Shape(Transform parent, string name, Vector3 localPosition, Vector3 size, Color color, bool solid)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            if (!Materials.TryGetValue(color, out var material) || material == null)
            {
                material = new Material(renderer.sharedMaterial) { color = color };
                Materials[color] = material;
            }

            renderer.sharedMaterial = material;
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

        // Stands in for the game in the save check: it takes the chest's item and remembers what's done.
        sealed class CheckPlayer : IChestOwner, IPersistenceHost
        {
            public readonly Inventory Items = new Inventory(MinimalItems.Instance);
            public readonly HashSet<string> Done = new HashSet<string>();

            public string InteractLabel => "E";
            public void Give(int item) => Items.Add(item);
            public void MarkDone(string id) => Done.Add(id);
            public bool IsDone(string id) => Done.Contains(id);
        }
    }

    // What the check found: whether the world can be finished, and whether a save keeps what the player did.
    public sealed class CompletionReport
    {
        public readonly List<string> Steps = new List<string>();
        public readonly List<string> Problems = new List<string>();
        public bool Completable;
        public bool SaveRoundTrip;
        public int RoomsReached;

        // Both parts of the check passed.
        public bool Passed => Completable && SaveRoundTrip;

        public override string ToString()
        {
            string steps = string.Join(", then ", Steps);
            if (Passed) return $"completable, and its save works: {steps}.";
            string verdict = Completable ? "completable, but its save check failed" : "NOT completable";
            return $"{verdict}: {string.Join("; ", Problems)}. Got as far as: {steps}.";
        }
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

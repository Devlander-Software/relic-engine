using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Samples.MinimalAdventure2D
{
    // The 2D sample's two rooms, written as text, on the XY plane (x east, y north); how their tiles become sprites and
    // 2D colliders; and the check that proves they can be finished and build as 2D.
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
    public static class Adventure2DWorld
    {
        // 10 x 8 tiles of one unit each, on the XY plane, so rooms face an orthographic camera looking along +Z.
        public static RoomGrid Grid { get; } = new RoomGrid(10, 8, 1f, RoomPlane.XY);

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

        static Sprite square;

        // A one-unit white square made in code (no imported art). SpriteRenderer.color tints it.
        public static Sprite Square
        {
            get
            {
                if (square == null)
                {
                    var texture = Texture2D.whiteTexture;
                    square = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);
                    square.name = "Square";
                }

                return square;
            }
        }

        // Makes the world and its rooms as in-memory assets. Free them with Destroy.
        public static World2D Build()
        {
            var world = ScriptableObject.CreateInstance<World2D>();
            world.name = "Minimal World 2D";
            world.width = 2;
            world.height = 1;
            world.rooms = new RoomDefBase[] { Room("West", West), Room("East", East) };   // rooms[y * width + x]
            world.start = new Vector2Int(0, 0);
            return world;
        }

        public static void Destroy(World2D world)
        {
            if (world == null) return;
            foreach (var room in world.rooms ?? Array.Empty<RoomDefBase>()) Free(room);
            Free(world);
        }

        // Builds one room under root through RoomBuildPipeline: a sprite with a BoxCollider2D for each wall and chest, and
        // a door in each doorway that holds one, which Door.Create gives a BoxCollider2D on the XY plane. Without a door
        // host no doors are built.
        public static RoomBuildResult BuildRoom(WorldDefBase world, RoomDefBase room, Transform root, IChestOwner owner,
            IDoorHost doors = null)
        {
            var tiles = new TileBuilderRegistry()
                .Skip("" + RoomDefBase.Floor + RoomDefBase.Start)   // the floor is one sprite under the whole room
                .Add(RoomDefBase.Wall, t => Tile(t.Root, "Wall", t.LocalPosition, Vector2.one * RoomGrid.Current.TileSize, WallColor, 0, solid: true))
                .Add("" + Room2D.KeyChest + Room2D.TreasureChest, t => CreateChest(t, owner));

            return RoomBuildPipeline.Build(world, room, root, tiles, new RoomBuildSettings
            {
                DoorHost = doors,
                DressDoor = build => Tile(build.Model, "Planks", Vector3.zero, new Vector2(build.Size.x, build.Size.y), DoorColor, 3, solid: false),
            });
        }

        // A tinted square on the room's plane, size in world units; higher sortingOrders draw on top. Solid ones get a
        // BoxCollider2D that fits the sprite.
        public static SpriteRenderer Tile(Transform parent, string name, Vector3 localPosition, Vector2 size, Color color, int order, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var sprite = go.AddComponent<SpriteRenderer>();
            sprite.sprite = Square;
            sprite.color = color;
            sprite.sortingOrder = order;
            if (solid) go.AddComponent<BoxCollider2D>().size = Vector2.one;
            return sprite;
        }

        // Proves the world can be finished, the way a game's test would, and that its rooms build as 2D. ProgressionSolver
        // floods what the player can reach with what they carry, opens every chest next to a reached tile, and repeats until
        // nothing new turns up; the flood reads rooms tile by tile, so it's the same on either plane.
        public static Report2D Check(World2D world)
        {
            var report = new Report2D();
            var savedGrid = RoomGrid.Current;
            RoomGrid.Current = Grid;
            try
            {
                report.Problems.AddRange(world.Validate());
                if (report.Problems.Count > 0) return report;

                var solved = ProgressionSolver.Solve(world, new Inventory(Items2D.Instance), new FloodRules2D(), new Chests2D());
                foreach (var chest in solved.Collected)
                {
                    report.Steps.Add($"open the chest in {world.GetRoom(chest.Node.X, chest.Node.Y).name} for the {Items2D.Name(chest.Item)}");
                }

                var rooms = new HashSet<Vector2Int>();
                foreach (var node in solved.Reached) rooms.Add(new Vector2Int(node.X, node.Y));
                report.RoomsReached = rooms.Count;
                report.Completable = solved.Items.Has(Items2D.Treasure);
                if (!report.Completable) report.Problems.Add("the treasure can't be reached");

                CheckBuild(world, report);
            }
            finally
            {
                RoomGrid.Current = savedGrid;
            }

            return report;
        }

        // Builds every room the way play does and checks it's 2D through and through: walls, chests and doors have 2D
        // colliders, nothing has a 3D one, and every sprite lies on the room's plane.
        static void CheckBuild(World2D world, Report2D report)
        {
            var root = new GameObject("Minimal Adventure 2D build check").transform;
            var host = new CheckHost();
            try
            {
                for (int x = 0; x < world.width; x++)
                {
                    for (int y = 0; y < world.height; y++)
                    {
                        var room = world.GetRoom(x, y);
                        if (room == null) continue;
                        var roomRoot = new GameObject(room.name).transform;
                        roomRoot.SetParent(root, false);
                        var built = BuildRoom(world, room, roomRoot, host, host);
                        if (built.UnknownTiles.Count > 0) report.Problems.Add($"{room.name} has tiles with no builder at {string.Join(", ", built.UnknownTiles)}");
                    }
                }

                int walls = root.GetComponentsInChildren<Transform>(true).Count(t => t.name == "Wall" && t.GetComponent<BoxCollider2D>() != null);
                int chests = root.GetComponentsInChildren<Chest2D>(true).Count(c => c.GetComponent<BoxCollider2D>() != null);
                var doors = root.GetComponentsInChildren<Door>(true);
                bool doors2D = doors.Length > 0 && doors.All(d => d.Plane == RoomPlane.XY && d.GetComponent<BoxCollider2D>() != null);
                int colliders3D = root.GetComponentsInChildren<Collider>(true).Length;
                bool flat = root.GetComponentsInChildren<SpriteRenderer>(true).All(s => Mathf.Abs(s.transform.position.z - root.position.z) < 0.001f);

                report.Built2D = doors2D && colliders3D == 0 && flat && walls > 0 && chests == 2;
                if (report.Built2D)
                {
                    report.Steps.Add($"build both rooms on the XY plane: {walls} walls, {chests} chests and {doors.Length} door with 2D colliders, no 3D colliders");
                }
                else
                {
                    report.Problems.Add($"the 2D build is off (doors with 2D colliders: {doors2D}, 3D colliders: {colliders3D}, flat: {flat}, walls: {walls}, chests: {chests})");
                }
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }

        static void CreateChest(TileBuildContext tile, IChestOwner owner)
        {
            var chest = Tile(tile.Root, "Chest", tile.LocalPosition, new Vector2(0.8f, 0.6f), WoodColor, 1, solid: true);
            var lid = Tile(chest.transform, "Lid", new Vector3(0f, 0.3f, 0f), new Vector2(1.05f, 0.4f), LidColor, 2, solid: false);
            chest.gameObject.AddComponent<Chest2D>().Setup(owner, Room2D.ItemIn(tile.Tile), lid);
        }

        static Room2D Room(string name, string[] rows)
        {
            var room = ScriptableObject.CreateInstance<Room2D>();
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

        // Stands in for the game in the build check.
        sealed class CheckHost : IChestOwner, IDoorHost
        {
            public string InteractLabel => "E";
            public void Give(int item) { }
            public string PromptFor(DoorKind kind) => null;
            public bool IsShutterClosed(Transform roomRoot) => false;
            public bool TryUnlock(DoorKind kind) => false;
            public void ShutterMoved(Door door, bool closed) { }
            public void Opened(Door door) { }
        }
    }

    // What the check found: whether the world can be finished, and whether its rooms build as 2D.
    public sealed class Report2D
    {
        public readonly List<string> Steps = new List<string>();
        public readonly List<string> Problems = new List<string>();
        public bool Completable;
        public bool Built2D;
        public int RoomsReached;

        // Both parts of the check passed.
        public bool Passed => Completable && Built2D;

        public override string ToString()
        {
            string steps = string.Join(", then ", Steps);
            if (Passed) return $"completable, and its rooms build in 2D: {steps}.";
            string verdict = Completable ? "completable, but its 2D build check failed" : "NOT completable";
            return $"{verdict}: {string.Join("; ", Problems)}. Got as far as: {steps}.";
        }
    }

    // The chests the check can open: one item each, from any reached tile next to them.
    public sealed class Chests2D : ICollectableSource
    {
        public IEnumerable<Collectable> Collectables(IReadOnlyList<WorldDefBase> worlds)
        {
            var found = new List<Collectable>();
            foreach (var world in worlds)
            {
                RoomFlood.ForEachTile(world, (node, tile) =>
                {
                    int item = Room2D.ItemIn(tile);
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
    public sealed class FloodRules2D : IFloodRules
    {
        public ConditionEvaluator Conditions { get; } = new ConditionEvaluator(new ConditionVocabulary(Items2D.Instance));

        public bool IsStairs(char tile) => false;
        public bool IsPit(char tile) => false;
        public int PitSpan(Inventory items) => 0;

        public bool CanPassDoor(char door, WorldDefBase world, RoomDefBase room, Inventory items, int lockedDoors) =>
            door == RoomDefBase.LockedDoor && items.Count(Items2D.Key) >= lockedDoors;

        public IEnumerable<TileNode> ExtraMoves(TileNode from, RoomDefBase room, Inventory items) => Array.Empty<TileNode>();
    }
}

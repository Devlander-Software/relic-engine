using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

// README.md's quick start, copied here so it keeps compiling. Keep the two in step: the type names and the numbered
// steps match the README.
namespace Devlander.RelicEngine.Tests.ReadmeQuickStart
{
    // 1. Tell the engine about your items (ids are your own numbers; 0 is "no item").
    public sealed class Items : IItemCatalog
    {
        public static readonly Items Instance = new Items();
        public bool TryParse(string key, out int id) { /* "sword" -> 1 */ id = key == "sword" ? 1 : 0; return id != 0; }
        public int MaxCount(int id) => int.MaxValue;
    }

    // 3. Derive your room and world assets.
    public class MyRoom : RoomDefBase
    {
        static readonly TileSet Set = new TileSet(".#PLBSb", t => t == '#' ? null : t == 'b' ? "cut" : "");
        protected override TileSet Tiles => Set;
    }

    public class MyWorld : WorldDefBase { }

    // 4. The factory fills each room.
    sealed class RoomContent : IRoomFactory
    {
        public void Build(RoomInstance room) { /* tiles, doors and props under room.Root */ }
    }

    public class ReadmeQuickStartTests
    {
        [Test]
        public void TheQuickStartRuns()
        {
            var savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1.5f);
            var created = new List<Object>();
            try
            {
                // 2. Evaluate conditions.
                var verbs = new Dictionary<string, string> { ["cut"] = "sword" };
                var conditions = new ConditionEvaluator(new ConditionVocabulary(Items.Instance, verbs));
                var inventory = new Inventory(Items.Instance);
                inventory.Add(1);
                bool canCut = conditions.Evaluate("cut & !f.cursed", inventory);   // true
                Assert.IsTrue(canCut, "the README says this is true");

                // What the README leaves to the game: a player, a camera, a world and its stairs checks.
                var playerObject = new GameObject("Player");
                created.Add(playerObject);
                var player = playerObject.transform;
                var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
                created.Add(cameraObject);
                cameraObject.AddComponent<Camera>();
                var overworld = OneRoomWorld(created);
                bool onStairsDown = false, onStairsUp = false;

                // 4. Run the rooms.
                var session = new RoomSession(new RoomContent(), CameraRig.Create(Camera.main));
                session.RoomEntered += (previous, next) => player.position = session.EntryPosition;
                session.Build(overworld);           // the overworld and every world its stairs lead to
                session.WarpToStart(overworld);

                // Every frame:
                session.Tick(Time.deltaTime);       // the room being left disappears when the camera slide ends
                session.TakeExit(player.position);  // slides into the next room once the player crosses an edge
                if (onStairsDown) session.TakeStairsDown(player.position);
                if (onStairsUp) session.TakeStairsUp();

                Assert.IsNotNull(session.Current);
                Assert.AreEqual(session.EntryPosition, player.position, "RoomEntered moved the player");
                session.Clear();
            }
            finally
            {
                foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
                RoomGrid.Current = savedGrid;
            }
        }

        [Test]
        public void EveryPublicTypeIsInTheApiReference()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RoomDefBase).Assembly);
            Assert.IsNotNull(package, "the engine is installed as a package");
            string readme = File.ReadAllText(Path.Combine(package.resolvedPath, "README.md"));

            var missing = new List<string>();
            foreach (var assembly in new[] { typeof(RoomDefBase).Assembly, typeof(Devlander.RelicEngine.Editor.WorldValidationUtility).Assembly })
            {
                foreach (var type in assembly.GetExportedTypes())
                {
                    string name = type.IsNested ? $"{type.DeclaringType.Name}.{type.Name}" : type.Name;
                    int arity = name.IndexOf('`');   // a generic type is written with its parameters: `SaveMigrator<T>`
                    bool listed = arity < 0 ? readme.Contains($"`{name}`") : readme.Contains($"`{name.Substring(0, arity)}<");
                    if (!listed) missing.Add(name);
                }
            }

            Assert.IsEmpty(missing, "Add these public types to the README's API reference: " + string.Join(", ", missing));
        }

        // A 10 x 8 room walled in, with the player start in the middle.
        static MyWorld OneRoomWorld(List<Object> created)
        {
            var room = ScriptableObject.CreateInstance<MyRoom>();
            created.Add(room);
            room.name = "Start";
            room.rows = new[]
            {
                "##########",
                "#........#",
                "#........#",
                "#...P....#",
                "#........#",
                "#........#",
                "#........#",
                "##########",
            };

            var world = ScriptableObject.CreateInstance<MyWorld>();
            created.Add(world);
            world.name = "Overworld";
            world.width = 1;
            world.height = 1;
            world.rooms = new RoomDefBase[] { room };
            world.start = Vector2Int.zero;
            return world;
        }
    }
}

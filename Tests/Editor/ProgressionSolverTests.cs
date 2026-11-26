using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Tests
{
    // One room in three walled sections. A chest in each: the sword (left), the gloves (middle), the key (right).
    // The sword opens the gate G into the middle; the gloves move the rock R into the right. n is a trader's spot.
    public sealed class SolverRoom : RoomDefBase
    {
        public const char Gate = 'G', Rock = 'R', Chest = 'c', Trader = 'n';

        static readonly TileSet Set = new TileSet(".#PGRcn", tile => tile switch
        {
            Gate => "sword",
            Rock => "gloves",
            Wall or Chest or Trader => null,
            _ => "",
        });

        protected override TileSet Tiles => Set;
    }

    public class ProgressionSolverTests
    {
        static readonly string[] Rows =
        {
            "##########",
            "#..#..#..#",
            "#c.#.c#c.#",
            "#..G..R..#",
            "#P.#..#..#",
            "#n.#..#..#",
            "#..#..#..#",
            "##########",
        };

        // Chest tiles (col, row) and what they hold.
        static readonly Vector2Int SwordChest = new Vector2Int(1, 5), GlovesChest = new Vector2Int(5, 5), KeyChest = new Vector2Int(7, 5);
        static readonly Vector2Int TraderSpot = new Vector2Int(1, 2);

        // The chests in this world, opened from any reached tile next to them.
        sealed class ChestSource : ICollectableSource
        {
            readonly Dictionary<Vector2Int, int> chests;

            public ChestSource(Dictionary<Vector2Int, int> chests) => this.chests = chests;

            public IEnumerable<Collectable> Collectables(IReadOnlyList<WorldDefBase> worlds)
            {
                var found = new List<Collectable>();
                foreach (var world in worlds)
                {
                    RoomFlood.ForEachTile(world, (node, tile) =>
                    {
                        if (tile == SolverRoom.Chest && chests.TryGetValue(new Vector2Int(node.C, node.R), out int item)) found.Add(new Collectable(node, item));
                    });
                }

                return found;
            }

            public bool CanCollect(Collectable collectable, HashSet<TileNode> reached, Inventory items) => RoomFlood.NextToReached(reached, collectable.Node);

            public void Grant(Collectable collectable, Inventory items) => items.Add(collectable.Item, collectable.Count);
        }

        RoomGrid savedGrid;
        TestWorld world;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var room = ScriptableObject.CreateInstance<SolverRoom>();
            room.name = "Sections";
            room.rows = (string[])Rows.Clone();
            world = ScriptableObject.CreateInstance<TestWorld>();
            world.name = "W";
            world.width = 1;
            world.height = 1;
            world.rooms = new RoomDefBase[] { room };
            created.Add(room);
            created.Add(world);
            Assert.IsEmpty(world.Validate());
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            RoomGrid.Current = savedGrid;
        }

        TileNode At(Vector2Int tile) => new TileNode(world, 0, 0, tile.x, tile.y);

        static ChestSource AllChests() => new ChestSource(new Dictionary<Vector2Int, int>
        {
            [SwordChest] = TestCatalog.Sword,
            [GlovesChest] = TestCatalog.Gloves,
            [KeyChest] = TestCatalog.Key,
        });

        [Test]
        public void AChainOfTwoGatedItemsSolves()
        {
            var start = TestCatalog.NewInventory();
            var result = ProgressionSolver.Solve(world, start, new TestFloodRules(), AllChests());

            CollectionAssert.AreEqual(new[] { TestCatalog.Sword, TestCatalog.Gloves, TestCatalog.Key }, result.Collected.Select(c => c.Item).ToArray(),
                "each chest opens once the one before it has given its item");
            Assert.IsEmpty(result.Uncollected);
            Assert.IsEmpty(result.Withheld);
            Assert.AreEqual(4, result.Iterations, "three passes that each open a chest, then one that finds nothing new");
            Assert.IsFalse(result.HitIterationLimit);
            Assert.IsTrue(result.Reaches(At(new Vector2Int(8, 1))), "the right-hand section");
            Assert.IsTrue(result.Items.Has(TestCatalog.Key));
            Assert.IsFalse(start.Has(TestCatalog.Sword), "the inventory passed in is left alone");
        }

        [Test]
        public void WithholdingTheFirstItemBlocksTheSecond()
        {
            var result = ProgressionSolver.Solve(world, TestCatalog.NewInventory(), new TestFloodRules(), AllChests(),
                new ProgressionOptions { Withhold = TestCatalog.Sword });

            CollectionAssert.AreEqual(new[] { TestCatalog.Sword }, result.Withheld.Select(c => c.Item).ToArray(), "reached, but held back");
            Assert.IsEmpty(result.Collected);
            CollectionAssert.AreEqual(new[] { TestCatalog.Gloves, TestCatalog.Key }, result.Uncollected.Select(c => c.Item).ToArray());
            Assert.IsFalse(result.Reaches(At(new Vector2Int(4, 1))), "the gate stays shut");
            Assert.AreEqual(1, result.Iterations);
        }

        [Test]
        public void ATradeUnlocksProgress()
        {
            // No chest holds the sword here: the smith by the start hands it over.
            var noSword = new ChestSource(new Dictionary<Vector2Int, int> { [GlovesChest] = TestCatalog.Gloves, [KeyChest] = TestCatalog.Key });
            var conditions = TestCatalog.NewEvaluator();
            var smith = new NpcDef
            {
                Id = "smith",
                Name = "Smith",
                Nodes = new[]
                {
                    new DialogueNode
                    {
                        Condition = "!sword",
                        Text = "Take this blade.",
                        Choices = new[] { new DialogueChoice { Text = "Thank you", AdvancesLogic = true, Effect = new DialogueEffect { Give = TestCatalog.Sword } } },
                    },
                    new DialogueNode { Condition = "sword", Text = "Use it well." },
                },
            };

            var alone = ProgressionSolver.Solve(world, TestCatalog.NewInventory(), new TestFloodRules(), noSword);
            Assert.IsEmpty(alone.Collected, "without the trade, the gate holds");

            var options = new ProgressionOptions();
            options.ExtraProgress.Add((reached, items) => RoomFlood.NextToReached(reached, At(TraderSpot)) && smith.Progress(items, conditions));
            var traded = ProgressionSolver.Solve(world, TestCatalog.NewInventory(), new TestFloodRules(), noSword, options);
            Assert.IsTrue(traded.Items.Has(TestCatalog.Sword));
            CollectionAssert.AreEqual(new[] { TestCatalog.Gloves, TestCatalog.Key }, traded.Collected.Select(c => c.Item).ToArray());
            Assert.IsEmpty(traded.Uncollected);
        }

        [Test]
        public void ProgressThatNeverSettlesStopsAtTheLimit()
        {
            var options = new ProgressionOptions { MaxIterations = 5 };
            options.ExtraProgress.Add((reached, items) => true);
            var result = ProgressionSolver.Solve(world, TestCatalog.NewInventory(), new TestFloodRules(), AllChests(), options);
            Assert.IsTrue(result.HitIterationLimit);
            Assert.AreEqual(5, result.Iterations);
        }

        [Test]
        public void EmptyChestsOpenWithoutGivingAnything()
        {
            var empty = new ChestSource(new Dictionary<Vector2Int, int> { [SwordChest] = Inventory.NoItem });
            var result = ProgressionSolver.Solve(world, TestCatalog.NewInventory(), new TestFloodRules(), empty);
            Assert.AreEqual(1, result.Collected.Count);
            Assert.IsEmpty(result.Withheld);
            Assert.AreEqual(1, result.Iterations, "opening it changed nothing, so the first pass is the last");
        }

        [Test]
        public void MissingArgumentsThrow()
        {
            var rules = new TestFloodRules();
            Assert.Throws<ArgumentNullException>(() => ProgressionSolver.Solve(null, TestCatalog.NewInventory(), rules, AllChests()));
            Assert.Throws<ArgumentNullException>(() => ProgressionSolver.Solve(world, null, rules, AllChests()));
            Assert.Throws<ArgumentNullException>(() => ProgressionSolver.Solve(world, TestCatalog.NewInventory(), null, AllChests()));
            Assert.Throws<ArgumentNullException>(() => ProgressionSolver.Solve(world, TestCatalog.NewInventory(), rules, null));
        }
    }
}

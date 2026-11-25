using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class DungeonMapStateTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East, North = RoomDefBase.Side.North, South = RoomDefBase.Side.South;

        RoomGrid savedGrid;

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
        }

        [TearDown]
        public void TearDown()
        {
            RoomGrid.Current = savedGrid;
            Layout.DestroyAll();
        }

        //   (0,1) Boss    (1,1) empty
        //   (0,0) Start   (1,0) Chest
        static TestWorld Dungeon()
        {
            var start = Layout.Room("Start", new[] { East, North }, start: true);
            var chest = Layout.Room("Chest", new[] { West });
            var boss = Layout.Room("Boss", new[] { South });
            return Layout.World("Dungeon", 2, 2, start, chest, boss, null);
        }

        // Stands in for the game's probe: which rooms still hold something the compass shows.
        static DungeonRoomMarkers Probe(WorldDefBase world, RoomDefBase room, int x, int y) =>
            room.name == "Chest" ? DungeonRoomMarkers.UncollectedChest
            : room.name == "Boss" ? DungeonRoomMarkers.Boss
            : DungeonRoomMarkers.None;

        [Test]
        public void WithoutTheMapOnlyVisitedRoomsAreRevealed()
        {
            var world = Dungeon();
            var items = TestCatalog.NewInventory();
            items.VisitRoom(world.name, 0, 0);
            var grid = DungeonMapState.BuildGrid(world, items, new Vector2Int(0, 0), "Map", "Compass", Probe);

            Assert.AreEqual(2, grid.GetLength(0));
            Assert.AreEqual(2, grid.GetLength(1));
            Assert.IsTrue(grid[0, 0].Visited && grid[0, 0].Revealed && grid[0, 0].Current && grid[0, 0].IsStart);
            Assert.IsTrue(grid[1, 0].Exists);
            Assert.IsFalse(grid[1, 0].Revealed, "not visited and no map");
            Assert.IsFalse(grid[1, 1].Exists, "an empty slot");
            Assert.IsTrue(grid[0, 0].HasDoorEast && grid[0, 0].HasDoorNorth);
            Assert.IsFalse(grid[0, 0].HasDoorWest || grid[0, 0].HasDoorSouth);
            Assert.IsFalse(grid[1, 0].HasChest, "markers need the compass");
        }

        [Test]
        public void TheMapRevealsEveryRoomAndTheCompassShowsMarkers()
        {
            var world = Dungeon();
            var items = TestCatalog.NewInventory();
            items.AddInDungeon(world.name, "Map");
            var mapOnly = DungeonMapState.BuildGrid(world, items, new Vector2Int(1, 0), "Map", "Compass", Probe);
            Assert.IsTrue(mapOnly[1, 0].Revealed && mapOnly[0, 1].Revealed);
            Assert.IsFalse(mapOnly[1, 0].Visited);
            Assert.IsTrue(mapOnly[1, 0].Current);
            Assert.IsFalse(mapOnly[1, 0].HasChest);

            items.AddInDungeon(world.name, "Compass");
            var both = DungeonMapState.BuildGrid(world, items, new Vector2Int(1, 0), "Map", "Compass", Probe);
            Assert.IsTrue(both[1, 0].HasChest);
            Assert.IsTrue(both[0, 1].HasBoss);
            Assert.IsFalse(both[0, 0].HasChest || both[0, 0].HasBoss);
            Assert.IsTrue(both[0, 0].IsStart, "the start marker doesn't need the compass");
        }

        [Test]
        public void SummarizeCountsRoomsVisitsAndMarkers()
        {
            var world = Dungeon();
            var items = TestCatalog.NewInventory();
            items.VisitRoom(world.name, 0, 0);
            items.VisitRoom(world.name, 1, 0);
            items.AddInDungeon(world.name, "Compass");
            var grid = DungeonMapState.BuildGrid(world, items, Vector2Int.zero, "Map", "Compass", Probe);

            DungeonMapState.Summarize(grid, out int total, out int visited, out int chests, out int keys, out bool boss);
            Assert.AreEqual(3, total);
            Assert.AreEqual(2, visited);
            Assert.AreEqual(1, chests);
            Assert.AreEqual(0, keys);
            Assert.IsTrue(boss);
        }

        [Test]
        public void MissingInputsGiveAnEmptyMap()
        {
            Assert.IsNull(DungeonMapState.BuildGrid(null, TestCatalog.NewInventory(), Vector2Int.zero, "Map", "Compass"));
            DungeonMapState.Summarize(null, out int total, out int visited, out int chests, out int keys, out bool boss);
            Assert.AreEqual(0, total + visited + chests + keys);
            Assert.IsFalse(boss);

            var grid = DungeonMapState.BuildGrid(Dungeon(), null, Vector2Int.zero, "Map", "Compass");
            Assert.IsTrue(grid[0, 0].Exists);
            Assert.IsFalse(grid[1, 0].Revealed, "no inventory: nothing visited and no map");
            Assert.AreEqual(DungeonRoomMarkers.None, grid[1, 0].Markers, "no probe: no markers");
        }
    }
}

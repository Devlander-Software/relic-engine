using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class RoomTransitionTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East, North = RoomDefBase.Side.North, South = RoomDefBase.Side.South;

        RoomGrid savedGrid;

        [SetUp]
        public void SetUp() => savedGrid = RoomGrid.Current;

        [TearDown]
        public void TearDown()
        {
            RoomGrid.Current = savedGrid;
            Layout.DestroyAll();
        }

        static TestWorld TwoRooms(char doorway = '.', System.Action<char[,]> editA = null, System.Action<char[,]> editB = null)
        {
            var a = Layout.Room("A", new[] { East }, doorway, editA, start: true);
            var b = Layout.Room("B", new[] { West }, doorway, editB);
            return Layout.World("W", 2, 1, a, b);
        }

        static bool Reaches(TestWorld world, Inventory items, int roomX, int c, int r)
        {
            var reached = RoomFlood.Flood(world, world.LinkedWorlds(), items, new TestFloodRules());
            return reached.Contains(new TileNode(world, roomX, 0, c, r));
        }

        // ---- doorways -------------------------------------------------------------------------------

        [Test]
        public void DoorwaysSitOnTheMiddleTilesOfEachEdge()
        {
            Assert.AreEqual(new[] { new Vector2Int(0, 3), new Vector2Int(0, 4) }, RoomDefBase.DoorCells(West).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(9, 3), new Vector2Int(9, 4) }, RoomDefBase.DoorCells(East).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(4, 7), new Vector2Int(5, 7) }, RoomDefBase.DoorCells(North).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(4, 0), new Vector2Int(5, 0) }, RoomDefBase.DoorCells(South).Select(d => d.door).ToArray());
        }

        [Test]
        public void ArrivalTileIsJustInsideTheDoorway()
        {
            foreach (var side in new[] { West, East, North, South })
            {
                foreach (var (door, inside) in RoomDefBase.DoorCells(side))
                {
                    Assert.AreEqual(1, Mathf.Abs(door.x - inside.x) + Mathf.Abs(door.y - inside.y), $"{side} {door}");
                }
            }
        }

        [Test]
        public void OppositeSidesPairUp()
        {
            Assert.AreEqual(East, RoomDefBase.Opposite(West));
            Assert.AreEqual(West, RoomDefBase.Opposite(East));
            Assert.AreEqual(South, RoomDefBase.Opposite(North));
            Assert.AreEqual(North, RoomDefBase.Opposite(South));
        }

        [Test]
        public void RoomSizeIsConfigurable()
        {
            RoomGrid.Current = new RoomGrid(12, 6, 2f);
            Assert.AreEqual(new[] { new Vector2Int(0, 2), new Vector2Int(0, 3) }, RoomDefBase.DoorCells(West).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(11, 2), new Vector2Int(11, 3) }, RoomDefBase.DoorCells(East).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(5, 5), new Vector2Int(6, 5) }, RoomDefBase.DoorCells(North).Select(d => d.door).ToArray());
            Assert.AreEqual(24f, RoomGrid.Current.RoomWidth);

            var room = Layout.Room("wide", new[] { East }, start: true);
            Assert.IsEmpty(room.Validate());
            Assert.AreEqual(6, room.rows.Length);
            Assert.AreEqual(12, room.rows[0].Length);
        }

        [Test]
        public void ThirtyTwoByThirtyTwoRoomsValidateAndFlood()
        {
            RoomGrid.Current = new RoomGrid(32, 32, 1f);
            Assert.AreEqual(new[] { new Vector2Int(0, 15), new Vector2Int(0, 16) }, RoomDefBase.DoorCells(West).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(31, 15), new Vector2Int(31, 16) }, RoomDefBase.DoorCells(East).Select(d => d.door).ToArray());
            Assert.AreEqual(new[] { new Vector2Int(15, 31), new Vector2Int(16, 31) }, RoomDefBase.DoorCells(North).Select(d => d.door).ToArray());

            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B", new[] { West });
            var world = Layout.World("Big", 2, 1, a, b);
            Assert.IsEmpty(world.Validate());
            Assert.IsTrue(RoomFlood.Flood(world, world.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules())
                .Contains(new TileNode(world, 1, 0, 20, 20)), "reaches deep inside the second room");
        }

        [Test]
        public void WidescreenPresetIsSixteenByNine()
        {
            var grid = RoomGrid.Widescreen(2f);
            Assert.AreEqual(32, grid.Cols);
            Assert.AreEqual(18, grid.Rows);
            Assert.AreEqual(16f / 9f, grid.RoomWidth / grid.RoomDepth, 1e-4f);
        }

        [TestCase(9, 8)]
        [TestCase(10, 7)]
        [TestCase(2, 8)]
        [TestCase(16, 3)]
        public void OddOrTinyGridsAreRejected(int cols, int rows)
        {
            Assert.Throws<System.ArgumentException>(() => new RoomGrid(cols, rows, 1f));
        }

        [Test]
        public void NonPositiveTileSizeIsRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new RoomGrid(10, 8, 0f));
        }

        // ---- validation -----------------------------------------------------------------------------

        [Test]
        public void MatchingDoorwaysValidate()
        {
            Assert.IsEmpty(TwoRooms().Validate());
        }

        [Test]
        public void AOneSidedDoorwayIsReported()
        {
            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B");   // no west doorway
            var errors = Layout.World("W", 2, 1, a, b).Validate();
            Assert.That(errors, Has.Some.Contains("doorway doesn't match"));
        }

        [Test]
        public void ADoorwayOffTheMapIsReported()
        {
            var errors = Layout.World("W", 1, 1, Layout.Room("A", new[] { East }, start: true)).Validate();
            Assert.That(errors, Has.Some.Contains("leads off the map"));
        }

        [Test]
        public void AHalfOpenDoorwayIsReported()
        {
            var room = Layout.Room("A", new[] { East }, start: true, edit: t => t[9, 4] = RoomDefBase.Wall);
            Assert.That(room.Validate(), Has.Some.Contains("half open"));
        }

        [Test]
        public void StartRoomNeedsAPlayerStart()
        {
            var world = Layout.World("W", 1, 1, Layout.Room("A"));
            Assert.That(world.Validate(), Has.Some.Contains("no player start"));
        }

        [Test]
        public void UnknownTilesAreReported()
        {
            var room = Layout.Room("A", edit: t => t[3, 3] = 'Z');
            Assert.That(room.Validate(), Has.Some.Contains("unknown tile 'Z'"));
        }

        [Test]
        public void WrongSizedRoomsAreReported()
        {
            var room = Layout.Room("A");
            room.rows = room.rows.Take(5).ToArray();
            Assert.That(room.Validate(), Has.Some.Contains("needs 8 rows"));
        }

        // ---- moving between rooms (flood fill) ------------------------------------------------------

        [Test]
        public void WalkingOffTheEdgeEntersTheFacingDoorwayOfTheNeighbour()
        {
            var world = TwoRooms();
            var items = TestCatalog.NewInventory();
            Assert.IsTrue(Reaches(world, items, 0, 9, 3), "east doorway of A");
            Assert.IsTrue(Reaches(world, items, 1, 0, 3), "west doorway of B (same row)");
            Assert.IsTrue(Reaches(world, items, 1, 0, 4), "second doorway tile keeps its row");
            Assert.IsTrue(Reaches(world, items, 1, 5, 4), "and the floor inside B");
        }

        [Test]
        public void WallsStopTheFlood()
        {
            var world = Layout.World("W", 2, 1, Layout.Room("A", new[] { East }, start: true), Layout.Room("B", new[] { West }));
            var reached = RoomFlood.Flood(world, world.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules());
            Assert.IsFalse(reached.Contains(new TileNode(world, 0, 0, 0, 0)), "wall corner");
            Assert.IsFalse(reached.Contains(new TileNode(world, 0, 0, 0, 5)), "west wall");
        }

        [Test]
        public void ATileConditionGatesTheRoomBeyond()
        {
            // A gate column across room A needs the sword.
            var world = TwoRooms(editA: t => { for (int r = 1; r < 7; r++) t[5, r] = TestRoom.Gate; });
            Assert.IsFalse(Reaches(world, TestCatalog.NewInventory(), 1, 0, 3), "no sword: stuck in A");

            var armed = TestCatalog.NewInventory();
            armed.Add(TestCatalog.Sword);
            Assert.IsTrue(Reaches(world, armed, 1, 0, 3), "with the sword the gate opens");
        }

        [Test]
        public void LockedDoorsWaitForTheirKeys()
        {
            var world = TwoRooms(RoomDefBase.LockedDoor);
            var items = TestCatalog.NewInventory();
            Assert.IsFalse(Reaches(world, items, 1, 0, 3), "locked");

            // The flood counts every locked-door tile pair in the world (both sides of a doorway), so it asks for
            // both keys: strict, never wrong.
            items.AddInDungeon("W", "Key", 2);
            Assert.IsTrue(Reaches(world, items, 1, 0, 3), "keys for this world open it");

            var otherWorldKeys = TestCatalog.NewInventory();
            otherWorldKeys.AddInDungeon("Elsewhere", "Key", 2);
            Assert.IsFalse(Reaches(world, otherWorldKeys, 1, 0, 3), "another world's keys don't");
        }

        [Test]
        public void ShuttersDoNotStopTheFlood()
        {
            Assert.IsTrue(Reaches(TwoRooms(RoomDefBase.Shutter), TestCatalog.NewInventory(), 1, 0, 3));
        }

        [Test]
        public void StairsLeadToTheLinkedWorldsStartRoom()
        {
            var below = Layout.World("Below", 1, 1, Layout.Room("Cellar", start: true));
            var up = Layout.Room("Up", start: true, edit: t => t[4, 4] = TestRoom.Down);
            up.stairsTo = below;
            var above = Layout.World("Above", 1, 1, up);

            Assert.AreEqual(new WorldDefBase[] { above, below }, above.LinkedWorlds());
            var reached = RoomFlood.Flood(above, above.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules());
            Assert.IsTrue(reached.Contains(new TileNode(below, 0, 0, 2, 2)), "the cellar start tile");
        }

        [Test]
        public void AWorldWithoutStairsIsNotLinked()
        {
            var lone = Layout.World("Lone", 1, 1, Layout.Room("A", start: true));
            Assert.AreEqual(1, lone.LinkedWorlds().Count);
        }

        [Test]
        public void NextToReachedChecksTheFourNeighbours()
        {
            var world = Layout.World("W", 1, 1, Layout.Room("A", start: true));
            var reached = RoomFlood.Flood(world, world.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules());
            Assert.IsTrue(RoomFlood.NextToReached(reached, new TileNode(world, 0, 0, 0, 2)), "wall beside the floor");
            Assert.IsFalse(RoomFlood.NextToReached(new System.Collections.Generic.HashSet<TileNode>(), new TileNode(world, 0, 0, 0, 2)));
        }

        // ---- half-set-up data ---------------------------------------------------------------------------

        [Test]
        public void AWorldWhoseRoomsArrayDoesNotMatchItsSizeHasNoRoomsAndDoesNotThrow()
        {
            var world = Layout.World("Half", 2, 1, Layout.Room("A", start: true));   // two cells, one slot
            Assert.IsFalse(world.RoomsMatchSize);
            Assert.IsNull(world.GetRoom(0, 0));
            Assert.IsTrue(world.Validate().Any(e => e.Contains("room slots")), "Validate still reports it");

            var items = TestCatalog.NewInventory();
            Assert.IsEmpty(RoomFlood.Flood(world, world.LinkedWorlds(), items, new TestFloodRules()));
            int tiles = 0;
            RoomFlood.ForEachTile(world, (node, tile) => tiles++);
            Assert.AreEqual(0, tiles);
            Assert.IsNull(DungeonMapState.BuildGrid(world, items, Vector2Int.zero, "Map", "Compass")[0, 0].Room);
            Assert.AreEqual(0, new WarpRegistry().RegisterFromWorlds(new[] { world }, RoomDefBase.Start, null));

            world.rooms = null;
            Assert.IsNull(world.GetRoom(0, 0));
            Assert.AreEqual(1, world.LinkedWorlds().Count);
            Assert.IsEmpty(RoomFlood.Flood(world, world.LinkedWorlds(), items, new TestFloodRules()));
        }

        [Test]
        public void FloodSkipsMissingWorlds()
        {
            var world = Layout.World("W", 1, 1, Layout.Room("A", start: true));
            var worlds = new System.Collections.Generic.List<WorldDefBase> { world, null };
            Assert.IsNotEmpty(RoomFlood.Flood(world, worlds, TestCatalog.NewInventory(), new TestFloodRules()));
            Assert.IsEmpty(RoomFlood.Flood(null, worlds, TestCatalog.NewInventory(), new TestFloodRules()));
            Assert.DoesNotThrow(() => RoomFlood.ForEachTile(null, (node, tile) => { }));
        }

        [Test]
        public void WarpRegistrySkipsRoomsWhoseLayoutIsBroken()
        {
            var good = Layout.Room("Good", new[] { East }, start: true);
            var broken = Layout.Room("Broken", new[] { West });
            broken.rows[1] = "#";   // too short: reading it tile by tile used to throw
            var world = Layout.World("W", 2, 1, good, broken);
            Assert.AreEqual(1, new WarpRegistry().RegisterFromWorlds(new[] { world }, RoomDefBase.Start, null));
        }

        // ---- save ids -------------------------------------------------------------------------------

        sealed class EmptyRooms : IRoomFactory
        {
            public void Build(RoomInstance room)
            {
            }
        }

        [Test]
        public void ABlankIdFallsBackToTheAssetName()
        {
            var world = TwoRooms();
            var room = world.GetRoom(0, 0);
            Assert.AreEqual("W", world.Id);
            Assert.AreEqual("A", room.Id);
            Assert.AreEqual("W/A/1,2", WarpPoint.MakeId(world.Id, room.Id, 1, 2), "keys come out as they did before ids existed");

            world.id = "  ";
            room.id = " ";
            Assert.AreEqual("W", world.Id, "whitespace counts as blank");
            Assert.AreEqual("A", room.Id);

            world.id = " vault ";
            room.id = "entry";
            Assert.AreEqual("vault", world.Id, "a set id is trimmed");
            Assert.AreEqual("entry", room.Id);
        }

        [Test]
        public void ACustomIdIsUsedInSaveKeys()
        {
            var world = TwoRooms(editA: tiles => tiles[3, 3] = TestRoom.Gate);
            var a = world.GetRoom(0, 0);
            world.id = "vault";
            a.id = "entry";

            // The dungeon map reads visits and the map item under the world's id, not its asset name.
            var none = new Vector2Int(-1, -1);
            var items = TestCatalog.NewInventory();
            items.VisitRoom("W", 1, 0);
            items.AddInDungeon("W", "Map");
            var byName = DungeonMapState.BuildGrid(world, items, none, "Map", "Compass");
            Assert.IsFalse(byName[1, 0].Visited || byName[0, 0].Revealed, "keys under the asset name don't count once an id is set");
            items.VisitRoom("vault", 1, 0);
            items.AddInDungeon("vault", "Map");
            var byId = DungeonMapState.BuildGrid(world, items, none, "Map", "Compass");
            Assert.IsTrue(byId[1, 0].Visited);
            Assert.IsTrue(byId[0, 0].Revealed, "the map reveals the unvisited room");

            // Warp ids and their world use the ids; the display name stays the room's name.
            var warps = new WarpRegistry();
            Assert.AreEqual(1, warps.RegisterFromWorlds(new[] { world }, TestRoom.Gate, null));
            var point = warps.All[0];
            Assert.AreEqual("vault/entry/3,3", point.Id);
            Assert.AreEqual("vault", point.WorldId);
            Assert.AreEqual("A", point.DisplayName);
            Assert.AreEqual(1, warps.DiscoverInRoom("vault", 0, 0));
            Assert.IsTrue(warps.TryGetInRoom("vault", 0, 0, out _));

            // A saved spot names its world by id, and the session finds the world by that id.
            var session = new RoomSession(new EmptyRooms());
            try
            {
                session.Build(world);
                var saved = session.GetRoom(world, new Vector2Int(1, 0)).ToRef(Vector3.zero);
                Assert.AreEqual("vault", saved.world);
                Assert.AreSame(world, session.FindWorld("vault"));
                Assert.IsNull(session.FindWorld("W"), "the asset name isn't the world's id once one is set");
                Assert.IsTrue(session.TryResolve(saved, out var resolved) && resolved.Def == world.GetRoom(1, 0));
            }
            finally
            {
                session.Clear();
            }
        }

        // ---- tile legend ----------------------------------------------------------------------------

        [Test]
        public void TilesCarryDescriptionsAndColours()
        {
            var tiles = new TileSet(".#PLBS~=", tile => tile == RoomDefBase.Wall ? null : tile == '~' ? "swim" : "");
            Assert.AreSame(tiles, tiles.Describe('~', "water", Color.blue), "Describe chains");
            Assert.AreEqual("water", tiles.DescriptionOf('~'));
            Assert.AreEqual(Color.blue, tiles.ColorOf('~'));
            Assert.IsTrue(tiles.IsDescribed('~'));
            Assert.Throws<System.ArgumentException>(() => tiles.Describe('x', "not in the legend", Color.red));

            Assert.AreEqual("floor", tiles.DescriptionOf(RoomDefBase.Floor), "the engine's own tiles have defaults");
            Assert.AreEqual("shutter (doorways only)", tiles.DescriptionOf(RoomDefBase.Shutter));
            Assert.AreEqual("", TileSet.Basic.DescriptionOf('q'));
            Assert.AreEqual(tiles.ColorOf(RoomDefBase.Wall), TileSet.Basic.ColorOf(RoomDefBase.Wall));
            Assert.AreNotEqual(tiles.ColorOf(RoomDefBase.Floor), tiles.ColorOf(RoomDefBase.Wall));
            Assert.AreEqual(tiles.ColorOf('k'), new TileSet("k", _ => "").ColorOf('k'), "an undescribed tile always gets the same colour");
            Assert.AreNotEqual(tiles.ColorOf('k'), tiles.ColorOf('m'));

            tiles.Describe(RoomDefBase.Floor, "grass", Color.green);
            Assert.AreEqual("grass", tiles.DescriptionOf(RoomDefBase.Floor), "a game can describe the engine's tiles too");

            Assert.AreEqual("~  water (needs swim)", Devlander.RelicEngine.Editor.RoomDefBaseEditor.LegendEntry(tiles, '~'));
            Assert.AreEqual("#  wall (blocks)", Devlander.RelicEngine.Editor.RoomDefBaseEditor.LegendEntry(tiles, RoomDefBase.Wall));
            Assert.AreEqual(".  grass", Devlander.RelicEngine.Editor.RoomDefBaseEditor.LegendEntry(tiles, RoomDefBase.Floor));
            Assert.AreEqual("q  (no description)", Devlander.RelicEngine.Editor.RoomDefBaseEditor.LegendEntry(new TileSet("q", _ => ""), 'q'));
        }

        // ---- per-world grids ------------------------------------------------------------------------

        [Test]
        public void GridScopesNestAndRestore()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var game = RoomGrid.Current;
            var small = new RoomGrid(6, 6, 1f);
            var wide = new RoomGrid(12, 8, 1f);
            using (RoomGrid.Use(small))
            {
                Assert.AreSame(small, RoomGrid.Current);
                Assert.AreSame(game, RoomGrid.Default, "the game's grid stays the default");
                using (RoomGrid.Use(wide)) Assert.AreSame(wide, RoomGrid.Current);
                Assert.AreSame(small, RoomGrid.Current, "the outer scope's grid is back");
                using (RoomGrid.Use(null)) Assert.AreSame(small, RoomGrid.Current, "a null grid changes nothing");
            }

            Assert.AreSame(game, RoomGrid.Current);
            default(RoomGrid.Scope).Dispose();
            Assert.AreSame(game, RoomGrid.Current, "an empty scope ends nothing");
        }

        [Test]
        public void AWorldUsesItsOwnGridOrTheGames()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var world = Layout.World("W", 1, 1, Layout.Room("A", start: true));
            var plain = Layout.World("P", 1, 1, Layout.Room("B", start: true));
            Assert.AreSame(RoomGrid.Default, world.Grid);

            world.SetGrid(new RoomGrid(6, 6, 2f));
            Assert.IsTrue(world.ownGrid);
            Assert.AreEqual((6, 6, 2f), (world.Grid.Cols, world.Grid.Rows, world.Grid.TileSize));
            Assert.AreSame(world.Grid, world.Grid, "the grid is made once");
            using (RoomGrid.Use(world.Grid))
            {
                Assert.AreSame(RoomGrid.Default, plain.Grid, "a world without its own grid gets the game's, even inside another world's scope");
            }

            world.gridTiles = new Vector2Int(7, 6);
            Assert.AreSame(RoomGrid.Default, world.Grid, "an own grid RoomGrid can't take falls back to the game's");
            StringAssert.Contains("its own grid needs even sizes", world.Validate()[0]);

            world.SetGrid(null);
            Assert.IsFalse(world.ownGrid);
            Assert.Throws<System.ArgumentException>(() => world.SetGrid(new RoomGrid(6, 6, 1f, RoomPlane.XY)), "a world's grid lies on the game's plane");
        }

        [Test]
        public void LinkedWorldsOfDifferentSizesValidateAndFlood()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var top = Layout.Room("Top", start: true, edit: tiles => tiles[5, 5] = TestRoom.Down);
            var overworld = Layout.World("Overworld", 1, 1, top);
            var small = new RoomGrid(6, 6, 1f);
            TestRoom west, east;
            using (RoomGrid.Use(small))
            {
                west = Layout.Room("West", new[] { East }, start: true);
                east = Layout.Room("East", new[] { West });
                CollectionAssert.AreEqual(new[] { new Vector2Int(0, 2), new Vector2Int(0, 3) }, RoomDefBase.DoorCells(West).Select(d => d.door).ToArray(),
                    "doorway cells follow the grid in use: rows 2 and 3 of 6");
            }

            CollectionAssert.AreEqual(new[] { new Vector2Int(0, 3), new Vector2Int(0, 4) }, RoomDefBase.DoorCells(West).Select(d => d.door).ToArray(),
                "and rows 3 and 4 of 8 at the game's grid");
            var cave = Layout.World("Cave", 2, 1, west, east);
            cave.SetGrid(small);
            top.stairsTo = cave;

            Assert.IsEmpty(overworld.Validate());
            Assert.IsEmpty(cave.Validate(), "the cave's rooms are checked at its own size");
            Assert.IsNotEmpty(west.Validate(), "at the game's grid its 6 x 6 rooms don't fit");

            var reached = RoomFlood.Flood(overworld, overworld.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules());
            Assert.IsTrue(reached.Contains(new TileNode(overworld, 0, 0, 8, 6)), "the overworld floods at 10 x 8");
            Assert.IsTrue(reached.Contains(new TileNode(cave, 0, 0, 2, 2)), "the stairs lead to the cave's start tile");
            Assert.IsTrue(reached.Contains(new TileNode(cave, 1, 0, 0, 2)), "through the cave's own doorway");
            Assert.IsTrue(reached.Contains(new TileNode(cave, 1, 0, 4, 4)));
            Assert.IsFalse(reached.Any(n => n.World == cave && (n.C > 5 || n.R > 5)), "no cave tile beyond its 6 x 6 rooms");

            int caveTiles = 0;
            RoomFlood.ForEachTile(cave, (node, tile) => caveTiles++);
            Assert.AreEqual(2 * 36, caveTiles, "ForEachTile walks each room at its world's size");
        }
    }
}

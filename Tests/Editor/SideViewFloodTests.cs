using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Devlander.RelicEngine.Tests
{
    // Side-view rooms: gravity pulls toward row 0, ladders (=) climb, and a hop (PitSpan) jumps up one tile or across
    // gaps. Rooms here are 10 x 8 with wall edges, so row 0 is the floor and the hero stands on row 1.
    public class SideViewFloodTests
    {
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

        static TestWorld SideRoom(Action<char[,]> edit, int startCol = 2, int startRow = 1)
        {
            var room = Layout.Room("Side", edit: tiles =>
            {
                tiles[startCol, startRow] = RoomDefBase.Start;
                edit?.Invoke(tiles);
            });
            room.sideView = true;
            return Layout.World("W", 1, 1, room);
        }

        static HashSet<TileNode> Flood(TestWorld world, int span = 0) =>
            RoomFlood.Flood(world, world.LinkedWorlds(), TestCatalog.NewInventory(), new TestFloodRules { Span = span });

        static bool Has(HashSet<TileNode> reached, TestWorld world, int c, int r) =>
            reached.Contains(new TileNode(world, 0, 0, c, r));

        [Test]
        public void TheHeroFallsAndOnlyWalksOnceSupported()
        {
            var world = SideRoom(null, startCol: 2, startRow: 5);
            var reached = Flood(world);
            Assert.IsTrue(Has(reached, world, 2, 1), "falls to the floor");
            Assert.IsTrue(Has(reached, world, 8, 1), "walks along the floor");
            Assert.IsFalse(Has(reached, world, 3, 5), "can't walk sideways in mid-air");
            Assert.IsFalse(Has(reached, world, 2, 6), "can't rise without a ladder or a hop");
        }

        [Test]
        public void LaddersClimbToALedge()
        {
            Action<char[,]> ledge = tiles =>
            {
                for (int c = 6; c <= 8; c++) tiles[c, 4] = RoomDefBase.Wall;   // stand on row 5
            };

            var noLadder = SideRoom(ledge);
            Assert.IsFalse(Has(Flood(noLadder), noLadder, 7, 5), "the ledge is out of reach");

            var withLadder = SideRoom(tiles =>
            {
                ledge(tiles);
                for (int r = 1; r <= 5; r++) tiles[5, r] = RoomDefBase.Ladder;
            });
            var reached = Flood(withLadder);
            Assert.IsTrue(Has(reached, withLadder, 5, 5), "climbs the ladder");
            Assert.IsTrue(Has(reached, withLadder, 7, 5), "steps off the ladder onto the ledge");
        }

        [Test]
        public void ALadderLeadsOutThroughANorthDoorway()
        {
            var lower = Layout.Room("Lower", new[] { RoomDefBase.Side.North }, edit: tiles =>
            {
                tiles[2, 1] = RoomDefBase.Start;
                for (int r = 1; r <= 6; r++) tiles[5, r] = RoomDefBase.Ladder;   // up to the doorway tile at (5,7)
            });
            lower.sideView = true;
            var upper = Layout.Room("Upper", new[] { RoomDefBase.Side.South });
            var world = Layout.World("W", 1, 2, lower, upper);
            Assert.IsEmpty(world.Validate());

            var reached = Flood(world);
            Assert.IsTrue(reached.Contains(new TileNode(world, 0, 0, 5, 7)), "the doorway above the ladder");
            Assert.IsTrue(reached.Contains(new TileNode(world, 0, 1, 5, 0)), "into the room to the north");
        }

        [Test]
        public void AHopClimbsAOneTileStepButNotATwoTileWall()
        {
            var step = SideRoom(tiles => tiles[4, 1] = RoomDefBase.Wall);
            Assert.IsFalse(Has(Flood(step, span: 0), step, 6, 1), "can't pass the step without a hop");
            Assert.IsTrue(Has(Flood(step, span: 1), step, 6, 1), "hops onto the step and drops off the far side");

            var wall = SideRoom(tiles =>
            {
                tiles[4, 1] = RoomDefBase.Wall;
                tiles[4, 2] = RoomDefBase.Wall;
            });
            Assert.IsFalse(Has(Flood(wall, span: 1), wall, 6, 1), "a two-tile wall is too high to hop");
        }

        [Test]
        public void HopsCrossGapsUpToTheirSpan()
        {
            // A gap is open floor over a pit: nothing to stand on.
            var oneWide = SideRoom(tiles => tiles[4, 0] = TestRoom.Pit);
            Assert.IsFalse(Has(Flood(oneWide, span: 0), oneWide, 6, 1));
            Assert.IsTrue(Has(Flood(oneWide, span: 1), oneWide, 6, 1), "a hop clears one tile");

            var twoWide = SideRoom(tiles =>
            {
                tiles[4, 0] = TestRoom.Pit;
                tiles[5, 0] = TestRoom.Pit;
            });
            Assert.IsFalse(Has(Flood(twoWide, span: 1), twoWide, 7, 1), "one tile of hop can't clear two");
            Assert.IsTrue(Has(Flood(twoWide, span: 2), twoWide, 7, 1), "a span of two clears two");
        }

        [Test]
        public void APitInTheWalkingRowIsNeverEntered()
        {
            var world = SideRoom(tiles => tiles[4, 1] = TestRoom.Pit);
            var reached = Flood(world);
            Assert.IsTrue(Has(reached, world, 3, 1));
            Assert.IsFalse(Has(reached, world, 4, 1), "a pit is never entered");
            Assert.IsFalse(Has(reached, world, 5, 1));

            // Known limit, kept on purpose: the flood is conservative here. A hop can rise above the pit but has no
            // support there, so the far side stays unreachable even with Spring Boots. Gaps over a pit row (above) work.
            Assert.IsFalse(Has(Flood(world, span: 2), world, 5, 1));
        }
    }
}

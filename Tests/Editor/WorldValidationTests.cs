using System.Linq;
using Devlander.RelicEngine.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    // The world inspector's analysis (WorldValidationUtility), which reports problems per cell instead of throwing.
    public class WorldValidationTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East, North = RoomDefBase.Side.North;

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

        [Test]
        public void AValidWorldHasNoErrors()
        {
            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B", new[] { West });
            var report = WorldValidationUtility.Analyze(Layout.World("W", 2, 1, a, b));
            Assert.IsTrue(report.IsValid, string.Join("\n", report.Errors));
            Assert.AreEqual(2, report.RoomCount);
            Assert.IsFalse(report.StartProblem);
            Assert.IsEmpty(report.DoorwayMismatches);
            Assert.IsTrue(report.IsRoomLayoutValid(new Vector2Int(1, 0)));
            Assert.IsFalse(report.HasCellProblem(new Vector2Int(0, 0)));
        }

        [Test]
        public void AOneSidedDoorwayIsReportedFromBothSides()
        {
            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B");   // no west doorway to meet it
            var report = WorldValidationUtility.Analyze(Layout.World("W", 2, 1, a, b));

            Assert.IsFalse(report.IsValid);
            Assert.AreEqual(2, report.DoorwayMismatches.Count);
            var first = report.DoorwayMismatches[0];
            Assert.AreSame(a, first.Room);
            Assert.AreEqual(East, first.Side);
            Assert.AreSame(b, first.Neighbour);
            Assert.IsFalse(first.OffMap);
            Assert.IsTrue(report.HasCellProblem(new Vector2Int(0, 0)) && report.HasCellProblem(new Vector2Int(1, 0)));
        }

        [Test]
        public void ADoorwayOffTheMapIsReported()
        {
            var report = WorldValidationUtility.Analyze(Layout.World("W", 1, 1, Layout.Room("A", new[] { North }, start: true)));
            Assert.AreEqual(1, report.DoorwayMismatches.Count);
            Assert.IsTrue(report.DoorwayMismatches[0].OffMap);
            Assert.AreEqual(North, report.DoorwayMismatches[0].Side);
            Assert.IsNull(report.DoorwayMismatches[0].Neighbour);
        }

        [Test]
        public void BrokenWorldsAndRoomsAreReportedNotThrown()
        {
            var half = WorldValidationUtility.Analyze(Layout.World("Half", 2, 1, Layout.Room("A", start: true)));
            Assert.IsFalse(half.IsValid);
            Assert.IsTrue(half.Errors.Any(e => e.Contains("room slots")));

            var broken = Layout.Room("Broken", start: true);
            broken.rows[1] = "#";
            var report = WorldValidationUtility.Analyze(Layout.World("W", 1, 1, broken));
            Assert.IsFalse(report.IsRoomLayoutValid(Vector2Int.zero));
            Assert.IsTrue(report.Errors.Any(e => e.Contains("row 1 needs")));

            Assert.IsFalse(WorldValidationUtility.Analyze(null).IsValid);
        }

        [Test]
        public void StartProblemsAreFlagged()
        {
            var noStart = Layout.Room("A");
            var report = WorldValidationUtility.Analyze(Layout.World("W", 1, 1, noStart));
            Assert.IsTrue(report.StartProblem);
            Assert.IsTrue(report.Errors.Any(e => e.Contains("no player start")));
        }

        [Test]
        public void DoorwaysAreDescribed()
        {
            var room = Layout.Room("A", new[] { East, West }, start: true, edit: tiles =>
            {
                foreach (var (cell, _) in RoomDefBase.DoorCells(West)) tiles[cell.x, cell.y] = RoomDefBase.LockedDoor;
            });
            Assert.AreEqual("open", WorldValidationUtility.DescribeDoorway(room, East));
            Assert.AreEqual("door 'L'", WorldValidationUtility.DescribeDoorway(room, West));
            Assert.AreEqual("closed", WorldValidationUtility.DescribeDoorway(room, North));
            Assert.AreEqual("none", WorldValidationUtility.DescribeDoorway(null, North));
        }
    }
}

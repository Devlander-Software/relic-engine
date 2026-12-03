using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Tests
{
    // RoomSession with a fake room factory: building, edge exits, slides, stairs, warps and saves.
    public class RoomSessionTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East;
        const RoomDefBase.Side North = RoomDefBase.Side.North, South = RoomDefBase.Side.South;

        // Puts one child under each room, and notes whether the root was active while it built.
        sealed class FakeFactory : IRoomFactory
        {
            public readonly List<RoomInstance> Built = new List<RoomInstance>();
            public readonly List<bool> ActiveWhileBuilding = new List<bool>();

            public void Build(RoomInstance room)
            {
                Built.Add(room);
                ActiveWhileBuilding.Add(room.Root.activeSelf);
                new GameObject("Content").transform.SetParent(room.Root.transform, false);
            }
        }

        [Serializable]
        public sealed class SaveStub
        {
            public RoomRef room;
            public List<RoomRef> stairs = new List<RoomRef>();
        }

        RoomGrid savedGrid;
        FakeFactory factory;
        RoomSession session;
        readonly List<Object> extra = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f);   // rooms 10 x 8 units: edges at x = +-5 and z = +-4
            factory = new FakeFactory();
            session = new RoomSession(factory);
        }

        [TearDown]
        public void TearDown()
        {
            session.Clear();
            foreach (var o in extra) if (o != null) Object.DestroyImmediate(o);
            extra.Clear();
            RoomGrid.Current = savedGrid;
            Layout.DestroyAll();
        }

        static void AssertNear(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.Less(Vector3.Distance(expected, actual), 1e-4f, $"{message} expected {expected}, was {actual}");
        }

        // A then B in a row, open to each other; A is the start room.
        static TestWorld TwoRooms(out TestRoom a, out TestRoom b)
        {
            a = Layout.Room("A", new[] { East }, start: true);
            b = Layout.Room("B", new[] { West });
            return Layout.World("Row", 2, 1, a, b);
        }

        [Test]
        public void BuildsEveryRoomOfTheLinkedWorldsInactiveAndInPlace()
        {
            var top = Layout.Room("Top", new[] { East }, start: true);
            var east = Layout.Room("East", new[] { West });
            var cave = Layout.Room("Cave", start: true);
            var overworld = Layout.World("Overworld", 2, 1, top, east);
            var caveWorld = Layout.World("CaveWorld", 1, 1, cave);
            top.stairsTo = caveWorld;

            session.Build(overworld);

            CollectionAssert.AreEqual(new WorldDefBase[] { overworld, caveWorld }, session.Worlds.ToArray());
            Assert.AreEqual(3, factory.Built.Count);
            Assert.IsTrue(factory.ActiveWhileBuilding.All(active => active), "a room's content is built while its root is active");
            foreach (var room in session.AllRooms)
            {
                Assert.IsFalse(room.Root.activeSelf, $"{room} waits inactive until it is entered");
                Assert.AreEqual($"Room {room.Def.name}", room.Root.name);
                Assert.AreEqual(room.Center, room.Root.transform.position);
                Assert.AreEqual(1, room.Root.transform.childCount);
            }

            var eastRoom = session.GetRoom(overworld, new Vector2Int(1, 0));
            Assert.AreSame(east, eastRoom.Def);
            Assert.AreEqual(new Vector3(10f, 0f, 0f), eastRoom.Center, "one room east of the start room");
            Assert.AreEqual(new Vector3(0f, 0f, 1000f), session.StartRoom(caveWorld).Center, "the next world sits one WorldOffset away");
            Assert.IsNull(session.GetRoom(overworld, new Vector2Int(2, 0)));
            Assert.IsNull(session.Current);
            Assert.AreSame(caveWorld, session.FindWorld("CaveWorld"));
            Assert.IsNull(session.FindWorld("Nowhere"));
        }

        [Test]
        public void StartingEntersTheStartRoomAtThePlayerStart()
        {
            var world = TwoRooms(out _, out _);
            session.Build(world);

            Assert.IsTrue(session.WarpToStart(world));
            var start = session.StartRoom(world);
            Assert.AreSame(start, session.Current);
            Assert.IsTrue(start.Root.activeSelf);
            Assert.AreEqual(RoomGrid.Current.TileCenter(2, 2), session.EntryLocal, "Layout puts the player start at tile (2,2)");
            Assert.AreEqual(new Vector3(-2.5f, 0f, -1.5f), session.EntryLocal);
            Assert.AreEqual(start.Center + session.EntryLocal, session.EntryPosition);
            Assert.IsFalse(session.Transitioning);
        }

        [Test]
        public void RoomEnteredReportsTheRoomLeftAndTheRoomEntered()
        {
            var world = TwoRooms(out _, out _);
            session.Build(world);
            var seen = new List<(RoomInstance previous, RoomInstance next, RoomInstance current)>();
            session.RoomEntered += (previous, next) => seen.Add((previous, next, session.Current));

            session.WarpToStart(world);
            var a = session.Current;
            session.TakeExit(a.Center + new Vector3(5.5f, 0f, 0f));
            var b = session.Current;
            session.WarpToStart(world);
            session.WarpToStart(world);   // again, into the room it's already in

            Assert.AreEqual(4, seen.Count);
            Assert.AreEqual(((RoomInstance)null, a, a), seen[0], "the first room has nothing before it");
            Assert.AreEqual((a, b, b), seen[1]);
            Assert.AreEqual((b, a, a), seen[2]);
            Assert.AreEqual((a, a, a), seen[3], "re-entering reports the same room twice");
            Assert.IsTrue(a.Root.activeSelf, "re-entering doesn't put the room away");
            Assert.IsFalse(session.Transitioning);
        }

        // A plus-shaped world: the start room in the middle and one room on each side of it.
        [TestCase(RoomDefBase.Side.West, -5.2f, 1f, 3.2f, 1f)]
        [TestCase(RoomDefBase.Side.East, 5.2f, -1.5f, -3.2f, -1.5f)]
        [TestCase(RoomDefBase.Side.North, 0.5f, 4.1f, 0.5f, -2.2f)]
        [TestCase(RoomDefBase.Side.South, -0.5f, -4.1f, -0.5f, 2.2f)]
        public void EdgeExitsInAllFourDirections(RoomDefBase.Side side, float x, float z, float entryX, float entryZ)
        {
            var middle = Layout.Room("Middle", new[] { West, East, North, South }, start: true);
            var world = Layout.World("Plus", 3, 3,
                null, Layout.Room("South", new[] { North }), null,
                Layout.Room("West", new[] { East }), middle, Layout.Room("East", new[] { West }),
                null, Layout.Room("North", new[] { South }), null);
            world.start = new Vector2Int(1, 1);
            session.Build(world);
            session.WarpToStart(world);
            var from = session.Current;
            var crossing = from.Center + new Vector3(x, 0.3f, z);

            Assert.IsTrue(session.TryFindExit(crossing, out var exit));
            Assert.AreEqual(side, exit.Side);
            Assert.AreEqual(side.ToString(), exit.Room.Def.name);
            Assert.AreEqual(from.Cell + WorldDefBase.Step(side), exit.Room.Cell);
            AssertNear(new Vector3(entryX, 0f, entryZ), exit.Entry, "EntryInset (1.8) inside the far edge, on the floor:");

            Assert.IsTrue(session.TakeExit(crossing));
            Assert.AreSame(exit.Room, session.Current);
            AssertNear(exit.Entry, session.EntryLocal);
            Assert.AreSame(from, session.Leaving, "an edge crossing slides");
        }

        // The tiles cover [-half, +half): a position exactly on the east or north edge is past the last tile, so it has
        // crossed into the neighbour, and one exactly on the west or south edge is on the first tile, so it hasn't. Before,
        // a climber that stopped exactly on the north edge had no tile under it and no exit either, and fell.
        [Test]
        public void ExactlyOnAnEdgeCrossesWhereTheTilesEnd()
        {
            var middle = Layout.Room("Middle", new[] { West, East, North, South }, start: true);
            var world = Layout.World("Plus", 3, 3,
                null, Layout.Room("South", new[] { North }), null,
                Layout.Room("West", new[] { East }), middle, Layout.Room("East", new[] { West }),
                null, Layout.Room("North", new[] { South }), null);
            world.start = new Vector2Int(1, 1);
            session.Build(world);
            session.WarpToStart(world);
            var center = session.Current.Center;
            var onEast = center + new Vector3(5f, 0f, 0.5f);
            var onNorth = center + new Vector3(0.5f, 0f, 4f);
            var onWest = center + new Vector3(-5f, 0f, 0.5f);
            var onSouth = center + new Vector3(0.5f, 0f, -4f);

            Assert.IsTrue(session.TryFindExit(onEast, out var exit), "exactly on the east edge");
            Assert.AreEqual(RoomDefBase.Side.East, exit.Side);
            Assert.IsTrue(session.TryFindExit(onNorth, out exit), "exactly on the north edge");
            Assert.AreEqual(RoomDefBase.Side.North, exit.Side);
            Assert.IsFalse(session.TryFindExit(onWest, out _), "exactly on the west edge");
            Assert.IsFalse(session.TryFindExit(onSouth, out _), "exactly on the south edge");

            Assert.IsFalse(session.TryGetTile(onEast, out _), "no tile exactly on the east edge");
            Assert.IsFalse(session.TryGetTile(onNorth, out _), "no tile exactly on the north edge");
            Assert.IsTrue(session.TryGetTile(onWest, out var cell) && cell.x == 0, "the first column is exactly on the west edge");
            Assert.IsTrue(session.TryGetTile(onSouth, out cell) && cell.y == 0, "the first row is exactly on the south edge");
        }

        [Test]
        public void RestoreDugCallsBackOncePerDugCellOfABuiltRoom()
        {
            var world = TwoRooms(out var a, out var b);
            var unbuilt = Layout.World("Elsewhere", 1, 1, Layout.Room("Far", start: true));
            session.Build(world);
            string aId = PersistentIds.ForRoom(world, a), bId = PersistentIds.ForRoom(world, b);
            var done = new List<string>
            {
                PersistentIds.ForDug(aId, 2, 3),
                PersistentIds.ForTile(aId, 2, 3),                                       // a chest, not a hole
                PersistentIds.ForDug(bId, 0, 7),
                PersistentIds.ForDug(aId, 2, 3),                                        // listed twice
                PersistentIds.ForDug(PersistentIds.ForRoom(unbuilt, unbuilt.GetRoom(0, 0)), 1, 1),   // a world not built
                PersistentIds.ForDug(aId, 10, 0),                                       // off the 10 x 8 grid
                aId + "/dig/x,1",
            };

            var calls = new List<(RoomInstance room, Vector2Int cell)>();
            int restored = session.RestoreDug(done, (room, cell) => calls.Add((room, cell)));

            Assert.AreEqual(2, restored);
            Assert.AreEqual(2, calls.Count);
            Assert.AreSame(a, calls[0].room.Def);
            Assert.AreEqual(new Vector2Int(2, 3), calls[0].cell);
            Assert.AreSame(b, calls[1].room.Def);
            Assert.AreEqual(new Vector2Int(0, 7), calls[1].cell);

            Assert.AreEqual(0, session.RestoreDug(null, (room, cell) => calls.Add((room, cell))));
            Assert.Throws<ArgumentNullException>(() => session.RestoreDug(done, null));
        }

        [Test]
        public void NoExitOffTheMapOrIntoAnEmptyCell()
        {
            var only = Layout.Room("Only", new[] { East, North }, start: true);
            var world = Layout.World("Corner", 2, 2, only, null, null, null);
            session.Build(world);
            Assert.IsFalse(session.TryFindExit(new Vector3(5.5f, 0f, 0f), out _), "no room entered yet");

            session.WarpToStart(world);
            var start = session.Current;
            Assert.IsFalse(session.TryFindExit(new Vector3(5.5f, 0f, 0f), out _), "east, into an empty cell");
            Assert.IsFalse(session.TryFindExit(new Vector3(0f, 0f, 4.5f), out _), "north, into an empty cell");
            Assert.IsFalse(session.TryFindExit(new Vector3(-5.5f, 0f, 0f), out _), "west, off the map");
            Assert.IsFalse(session.TryFindExit(new Vector3(0f, 0f, -4.5f), out _), "south, off the map");
            Assert.IsFalse(session.TryFindExit(new Vector3(4.9f, 0f, 3.9f), out _), "still inside");
            Assert.IsFalse(session.TakeExit(new Vector3(5.5f, 0f, 0f)));
            Assert.AreSame(start, session.Current);
            Assert.IsFalse(session.Transitioning);
        }

        [Test]
        public void TheOldRoomDeactivatesAfterTheSlide()
        {
            var world = TwoRooms(out _, out _);
            session.Build(world);
            session.WarpToStart(world);
            var a = session.Current;

            Assert.IsTrue(session.TakeExit(a.Center + new Vector3(5.5f, 0f, 0f)));
            var b = session.Current;
            Assert.AreSame(a, session.Leaving);
            Assert.IsTrue(session.Transitioning);
            Assert.IsTrue(a.Root.activeSelf && b.Root.activeSelf, "both rooms show while the camera slides");

            session.Tick(0.2f);   // the default slide takes 0.35 s
            Assert.IsTrue(a.Root.activeSelf);
            session.Tick(0.2f);
            Assert.IsFalse(a.Root.activeSelf, "put away once the slide is over");
            Assert.IsNull(session.Leaving);
            Assert.IsFalse(session.Transitioning);
            Assert.IsTrue(b.Root.activeSelf);

            session.WarpToStart(world);
            Assert.IsFalse(b.Root.activeSelf, "a snap puts the old room away at once");
            Assert.IsTrue(a.Root.activeSelf);
            Assert.IsFalse(session.Transitioning);
        }

        [Test]
        public void ANewSlidePutsAwayTheRoomStillShowingUnlessItIsComingBack()
        {
            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B", new[] { West, East });
            var c = Layout.Room("C", new[] { West });
            var world = Layout.World("Row", 3, 1, a, b, c);
            session.Build(world);
            session.WarpToStart(world);
            var ra = session.Current;

            session.TakeExit(ra.Center + new Vector3(5.5f, 0f, 0f));
            var rb = session.Current;
            session.TakeExit(rb.Center + new Vector3(5.5f, 0f, 0f));
            var rc = session.Current;
            Assert.IsFalse(ra.Root.activeSelf, "A was still showing and is put away");
            Assert.AreSame(rb, session.Leaving);

            session.TakeExit(rc.Center + new Vector3(-5.5f, 0f, 0f));   // straight back, mid-slide
            Assert.AreSame(rb, session.Current);
            Assert.IsTrue(rb.Root.activeSelf, "B is coming back into view, so it stays");
            Assert.AreSame(rc, session.Leaving);
            session.Tick(1f);
            Assert.IsFalse(rc.Root.activeSelf);
            Assert.IsTrue(rb.Root.activeSelf);
        }

        [Test]
        public void StairsDownThenUpReturnsToTheSameSpot()
        {
            var top = Layout.Room("Top", start: true);
            var cave = Layout.Room("Cave", start: true);
            var overworld = Layout.World("Overworld", 1, 1, top);
            var caveWorld = Layout.World("CaveWorld", 1, 1, cave);
            top.stairsTo = caveWorld;
            session.Build(overworld);
            session.WarpToStart(overworld);
            var topRoom = session.Current;
            var onTheStairs = topRoom.Center + new Vector3(1.5f, 0.25f, 0.5f);

            Assert.IsTrue(session.TakeStairsDown(onTheStairs));
            Assert.AreSame(session.StartRoom(caveWorld), session.Current);
            Assert.AreEqual(session.StartSpot(caveWorld), session.EntryLocal, "at the cave's player start");
            Assert.AreEqual(1, session.StairsDepth);
            Assert.IsFalse(session.Transitioning, "stairs snap");
            Assert.IsFalse(topRoom.Root.activeSelf);
            Assert.IsFalse(session.TakeStairsDown(session.Current.Center), "the cave room has no stairs down");

            Assert.IsTrue(session.TakeStairsUp());
            Assert.AreSame(topRoom, session.Current);
            AssertNear(onTheStairs, session.EntryPosition, "back where the actor stood:");
            Assert.AreEqual(0, session.StairsDepth);
            Assert.IsFalse(session.TakeStairsUp(), "no stairs left to go back up");
            Assert.AreSame(topRoom, session.Current);
        }

        [Test]
        public void WarpsKeepTheWayUpOnlyWhileItStillLeadsOut()
        {
            var top = Layout.Room("Top", start: true);
            var caveStart = Layout.Room("CaveStart", new[] { East }, start: true);
            var caveEnd = Layout.Room("CaveEnd", new[] { West });
            var deep = Layout.Room("Deep", start: true);
            var overworld = Layout.World("Overworld", 1, 1, top);
            var caveWorld = Layout.World("CaveWorld", 2, 1, caveStart, caveEnd);
            var deepWorld = Layout.World("DeepWorld", 1, 1, deep);
            top.stairsTo = caveWorld;
            caveStart.stairsTo = deepWorld;
            session.Build(overworld);
            session.WarpToStart(overworld);

            session.TakeStairsDown(session.Current.Center);
            session.TakeStairsDown(session.Current.Center);
            Assert.AreEqual(2, session.StairsDepth);

            Assert.IsTrue(session.WarpTo(deepWorld, Vector2Int.zero, Vector3.zero));
            Assert.AreEqual(2, session.StairsDepth, "a warp inside the same world keeps the way up");

            Assert.IsTrue(session.WarpTo(new WarpPoint("cave-end", "Cave End", "CaveWorld", new Vector2Int(1, 0), new Vector2Int(5, 4), new Vector3(1f, 0f, 1f))));
            Assert.AreSame(caveEnd, session.Current.Def);
            Assert.AreEqual(new Vector3(1f, 0f, 1f), session.EntryLocal, "lands at the warp point's landing offset");
            Assert.AreEqual(1, session.StairsDepth, "the stairs down into the deep no longer lead out of the cave");
            Assert.IsTrue(session.TakeStairsUp());
            Assert.AreSame(top, session.Current.Def);

            session.TakeStairsDown(session.Current.Center);
            Assert.IsTrue(session.WarpToStart(overworld));
            Assert.AreEqual(0, session.StairsDepth, "no way up out of the overworld");

            session.TakeStairsDown(session.Current.Center);
            session.ClearStairs();
            Assert.IsFalse(session.TakeStairsUp());

            LogAssert.Expect(LogType.Warning, new Regex(@"no room at \(4,4\) in CaveWorld"));
            Assert.IsFalse(session.WarpTo(caveWorld, new Vector2Int(4, 4), Vector3.zero));
            Assert.AreSame(caveStart, session.Current.Def);
        }

        [Test]
        public void RoomRefsRoundTripThroughASave()
        {
            var top = Layout.Room("Top", new[] { East }, start: true);
            var east = Layout.Room("East", new[] { West });
            var cave = Layout.Room("Cave", start: true);
            var overworld = Layout.World("Overworld", 2, 1, top, east);
            var caveWorld = Layout.World("CaveWorld", 1, 1, cave);
            east.stairsTo = caveWorld;
            session.Build(overworld);
            session.WarpToStart(overworld);
            session.TakeExit(session.Current.Center + new Vector3(5.5f, 0f, 0f));
            var onTheStairs = session.Current.Center + new Vector3(-1f, 0f, 2f);
            session.TakeStairsDown(onTheStairs);
            Assert.IsNull(new RoomSession(factory).CurrentRef(), "nothing to save before a room is entered");

            var saved = session.CurrentRef();
            Assert.AreEqual("CaveWorld", saved.world);
            Assert.AreEqual(Vector2Int.zero, saved.Cell);
            var json = JsonUtility.ToJson(new SaveStub { room = saved, stairs = session.SaveStairs() });
            var loaded = JsonUtility.FromJson<SaveStub>(json);

            // A new session over the same worlds, as after a restart, comes back to the same place.
            var restarted = new RoomSession(new FakeFactory());
            try
            {
                restarted.Build(overworld);
                restarted.RestoreStairs(loaded.stairs);
                Assert.IsTrue(restarted.TryEnter(loaded.room));
                Assert.AreSame(caveWorld, restarted.Current.World);
                Assert.AreEqual(session.Current.Cell, restarted.Current.Cell);
                Assert.AreEqual(session.EntryLocal, restarted.EntryLocal);
                Assert.AreEqual(1, restarted.StairsDepth);
                Assert.IsTrue(restarted.TakeStairsUp());
                Assert.AreSame(east, restarted.Current.Def);
                AssertNear(onTheStairs, restarted.EntryPosition);

                Assert.IsFalse(restarted.TryResolve(new RoomRef("Nowhere", Vector2Int.zero, Vector3.zero), out _));
                Assert.IsFalse(restarted.TryResolve(new RoomRef("Overworld", new Vector2Int(7, 0), Vector3.zero), out _));
                Assert.IsFalse(restarted.TryResolve(null, out _));
                Assert.IsFalse(restarted.TryEnter(new RoomRef("Nowhere", Vector2Int.zero, Vector3.zero)));
                Assert.AreSame(east, restarted.Current.Def, "an unknown room changes nothing");

                restarted.RestoreStairs(new[] { new RoomRef("Nowhere", Vector2Int.zero, Vector3.zero), loaded.stairs[0] });
                Assert.AreEqual(1, restarted.StairsDepth, "saved stairs whose room is gone are skipped");
            }
            finally
            {
                restarted.Clear();
            }
        }

        [Test]
        public void TheCameraSnapsAndSlidesWithEachRoomsView()
        {
            var a = Layout.Room("A", new[] { East }, start: true);
            var b = Layout.Room("B", new[] { West });
            b.sideView = true;
            var world = Layout.World("Row", 2, 1, a, b);
            var cameraObject = new GameObject("Camera");
            extra.Add(cameraObject);
            var rig = CameraRig.Create(cameraObject.AddComponent<Camera>(),
                new CameraRigSettings { Pitch = 60f, SideViewPitch = 90f, Distance = 10f, SlideTime = 1f });
            session.CameraRig = rig;
            session.Build(world);

            session.WarpToStart(world);
            var ra = session.Current;
            Assert.AreEqual(ra.Center, rig.Focus);
            Assert.IsFalse(rig.Sliding);
            Assert.IsFalse(rig.SideView);
            var overA = cameraObject.transform.position;

            session.TakeExit(ra.Center + new Vector3(5.5f, 0f, 0f));
            var rb = session.Current;
            Assert.IsTrue(rig.Sliding);
            Assert.IsTrue(rig.SideView, "B is a side-view room");
            Assert.AreEqual(rb.Center, rig.Focus);
            AssertNear(overA, cameraObject.transform.position, "the slide hasn't started moving yet:");

            session.Tick(0.5f);
            Assert.IsTrue(ra.Root.activeSelf, "A stays for the rig's 1 s slide, not the 0.35 s default");
            rig.Advance(1f);
            Assert.IsFalse(rig.Sliding);
            AssertNear(rb.Center + new Vector3(0f, 10f, 0f), cameraObject.transform.position, "looking straight down from 10 units:");
            session.Tick(0.5f);
            Assert.IsFalse(ra.Root.activeSelf);

            session.WarpToStart(world);
            Assert.IsFalse(rig.Sliding, "warps snap");
            Assert.IsFalse(rig.SideView);
            AssertNear(overA, cameraObject.transform.position);
        }

        [Test]
        public void WithNoSlideTimeAnEdgeCrossingSnaps()
        {
            var world = TwoRooms(out _, out _);
            var cameraObject = new GameObject("Camera");
            extra.Add(cameraObject);
            var rig = CameraRig.Create(cameraObject.AddComponent<Camera>(), new CameraRigSettings { SlideTime = 0f });
            session.CameraRig = rig;
            session.Build(world);
            session.WarpToStart(world);
            var a = session.Current;

            session.TakeExit(a.Center + new Vector3(5.5f, 0f, 0f));
            Assert.IsFalse(rig.Sliding);
            Assert.AreEqual(session.Current.Center, rig.Focus);
            Assert.IsFalse(a.Root.activeSelf);
            Assert.IsFalse(session.Transitioning);
        }

        [Test]
        public void TileAtReadsTheCurrentRoom()
        {
            var room = Layout.Room("A", start: true, edit: tiles => tiles[7, 5] = TestRoom.Down);
            var other = Layout.Room("Far", start: true);
            room.stairsTo = Layout.World("FarWorld", 1, 1, other);
            var world = Layout.World("W", 1, 1, room);
            session.Build(world);
            Assert.AreEqual(RoomDefBase.Wall, session.TileAt(Vector3.zero), "no room entered yet");

            session.WarpToStart(world);
            var grid = RoomGrid.Current;
            var center = session.Current.Center;
            Assert.AreEqual(RoomDefBase.Start, session.TileAt(center + grid.TileCenter(2, 2)));
            Assert.AreEqual(TestRoom.Down, session.TileAt(center + grid.TileCenter(7, 5)));
            Assert.AreEqual(RoomDefBase.Wall, session.TileAt(center + new Vector3(6f, 0f, 0f)), "outside the room");
            Assert.IsTrue(session.TryGetTile(center + new Vector3(-4.99f, 0f, -3.99f), out var cell));
            Assert.AreEqual(new Vector2Int(0, 0), cell, "the south-west corner");
            Assert.IsTrue(session.TryGetTile(center + new Vector3(4.99f, 0f, 3.99f), out cell));
            Assert.AreEqual(new Vector2Int(9, 7), cell, "the north-east corner");

            session.TakeStairsDown(center);
            Assert.AreEqual(RoomDefBase.Start, session.TileAt(session.Current.Center + grid.TileCenter(2, 2)), "in a world 1000 units away");

            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    Assert.IsTrue(grid.TryGetTile(grid.TileCenter(c, r), out var back));
                    Assert.AreEqual(new Vector2Int(c, r), back);
                }
            }
        }

        [Test]
        public void BrokenDataBuildsNothingAndDoesNotThrow()
        {
            var half = Layout.World("Half", 2, 1, Layout.Room("Lonely", start: true));   // one slot for two cells
            var noStart = Layout.World("NoStart", 2, 1, null, Layout.Room("B"));
            var top = Layout.Room("Top", start: true);
            top.stairsTo = noStart;
            var world = Layout.World("W", 1, 1, top);

            session.Build(new WorldDefBase[] { world, half, null, world, noStart });
            CollectionAssert.AreEqual(new WorldDefBase[] { world, half, noStart }, session.Worlds.ToArray(), "null and repeated worlds are skipped");
            CollectionAssert.AreEqual(new[] { "Top", "B" }, factory.Built.Select(r => r.Def.name).ToArray());
            Assert.IsNull(session.StartRoom(half));
            Assert.AreEqual(Vector3.zero, session.StartSpot(half));
            Assert.AreEqual(Vector3.zero, session.StartSpot(null));

            LogAssert.Expect(LogType.Warning, new Regex(@"no room at \(0,0\) in Half"));
            Assert.IsFalse(session.WarpToStart(half));
            Assert.IsNull(session.Current);

            session.WarpToStart(world);
            Assert.IsFalse(session.TakeStairsDown(session.Current.Center), "the stairs lead to a world whose start cell is empty");
            Assert.AreEqual(0, session.StairsDepth);
            Assert.AreSame(top, session.Current.Def);
        }

        [Test]
        public void ClearAndRebuildDestroyTheRooms()
        {
            var world = TwoRooms(out _, out _);
            session.Build(world);
            session.WarpToStart(world);
            var firstRoots = session.AllRooms.Select(r => r.Root).ToList();

            session.Build(world);
            Assert.IsTrue(firstRoots.All(root => root == null), "building again replaces the rooms");
            Assert.IsNull(session.Current);
            Assert.AreEqual(2, session.AllRooms.Count());

            var secondRoots = session.AllRooms.Select(r => r.Root).ToList();
            session.Clear();
            Assert.IsTrue(secondRoots.All(root => root == null));
            Assert.IsEmpty(session.Worlds);
            Assert.IsEmpty(session.AllRooms);
            Assert.IsNull(session.Current);
            Assert.AreEqual(0, session.StairsDepth);
        }

        [Test]
        public void WorldsOfDifferentSizesBuildEnterAndExitAtTheirOwnSize()
        {
            var top = Layout.Room("Top", start: true, edit: tiles => tiles[5, 5] = TestRoom.Down);
            var overworld = Layout.World("Overworld", 1, 1, top);
            var small = new RoomGrid(6, 6, 1f);
            TestRoom west, east;
            using (RoomGrid.Use(small))
            {
                west = Layout.Room("West", new[] { East }, start: true);
                east = Layout.Room("East", new[] { West });
            }

            var cave = Layout.World("Cave", 2, 1, west, east);
            cave.SetGrid(small);
            top.stairsTo = cave;
            session.Build(overworld);

            var caveEast = session.GetRoom(cave, new Vector2Int(1, 0));
            AssertNear(new Vector3(6f, 0f, 1000f), caveEast.Center, "the cave's rooms sit one 6-unit room apart");
            Assert.AreSame(RoomGrid.Default, session.CurrentGrid, "before any room, the game's grid");

            session.Enter(session.StartRoom(overworld), Vector3.zero, slide: false);
            Assert.AreSame(RoomGrid.Default, session.CurrentGrid);
            RoomGrid seenInHandler = null;
            session.RoomEntered += (previous, next) => seenInHandler = RoomGrid.Current;
            Assert.IsTrue(session.TakeStairsDown(Vector3.zero));
            Assert.AreSame(small, session.CurrentGrid);
            Assert.AreSame(small, seenInHandler, "RoomEntered runs at the entered room's grid");
            Assert.AreSame(RoomGrid.Default, RoomGrid.Current, "and the game's grid is back afterwards");
            AssertNear(small.TileCenter(2, 2), session.EntryLocal, "the cave's start tile, at its size");
            Assert.AreEqual(RoomDefBase.Start, session.TileAt(session.Current.Center + small.TileCenter(2, 2)));

            Assert.IsFalse(session.TryFindExit(session.Current.Center + new Vector3(2.9f, 0f, 0f), out _), "still inside a 6-unit room");
            Assert.IsTrue(session.TryFindExit(session.Current.Center + new Vector3(3.1f, 0f, -0.5f), out var exit));
            Assert.AreSame(caveEast, exit.Room);
            AssertNear(new Vector3(-3f + session.Settings.EntryInset, 0f, -0.5f), exit.Entry, "arriving inside the next cave room's west edge");
        }
    }
}

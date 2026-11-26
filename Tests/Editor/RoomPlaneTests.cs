using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Tests
{
    // Rooms on the XY plane (2D games) and orthographic cameras, with the XZ default left as it was.
    public class RoomPlaneTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East;
        const RoomDefBase.Side North = RoomDefBase.Side.North, South = RoomDefBase.Side.South;

        RoomGrid savedGrid;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp() => savedGrid = RoomGrid.Current;

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            RoomGrid.Current = savedGrid;
            Layout.DestroyAll();
        }

        static void AssertNear(Vector3 expected, Vector3 actual, string message = null) =>
            Assert.Less(Vector3.Distance(expected, actual), 1e-4f, $"{message} expected {expected}, was {actual}");

        T Make<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            created.Add(go);
            return go.AddComponent<T>();
        }

        Transform Root(string name)
        {
            var go = new GameObject(name);
            created.Add(go);
            return go.transform;
        }

        [Test]
        public void XZIsTheDefaultAndKeepsItsPositions()
        {
            var grid = new RoomGrid(10, 8, 1.5f);
            Assert.AreEqual(RoomPlane.XZ, grid.Plane);
            Assert.AreEqual(new Vector3(-3.75f, 0f, -0.75f), grid.TileCenter(2, 3));
            Assert.IsTrue(grid.TryGetTile(new Vector3(-3.75f, 5f, -0.75f), out var cell));
            Assert.AreEqual(new Vector2Int(2, 3), cell, "height above the floor doesn't matter");
            Assert.AreEqual(Vector3.up, grid.Normal);
            Assert.AreEqual(new Vector3(7.5f, 0f, 0f), grid.EdgeCenter(East));
            Assert.AreEqual(new Vector3(0f, 0f, 6f), grid.EdgeCenter(North));
            Assert.AreEqual(new Vector3(1f, 0f, 2f), grid.OnPlane(1f, 2f));
            Assert.AreEqual(new Vector2(1f, 2f), grid.PlanePosition(new Vector3(1f, 9f, 2f)));
            Assert.AreEqual(RoomPlane.XZ, RoomGrid.Widescreen().Plane);
        }

        [Test]
        public void XYPutsNorthAlongY()
        {
            var grid = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            Assert.AreEqual(RoomPlane.XY, grid.Plane);
            Assert.AreEqual(new Vector3(-2.5f, -0.5f, 0f), grid.TileCenter(2, 3));
            Assert.IsTrue(grid.TryGetTile(new Vector3(-2.5f, -0.5f, 3f), out var cell));
            Assert.AreEqual(new Vector2Int(2, 3), cell, "depth along Z doesn't matter");
            Assert.IsFalse(grid.TryGetTile(new Vector3(0f, 4.5f, 0f), out _), "past the north edge");
            Assert.AreEqual(Vector3.back, grid.Normal, "toward a camera looking along +Z");
            Assert.AreEqual(new Vector3(0f, 4f, 0f), grid.EdgeCenter(North));
            Assert.AreEqual(new Vector3(-5f, 0f, 0f), grid.EdgeCenter(West));
            Assert.AreEqual(new Vector3(1f, 2f, 0f), grid.OnPlane(1f, 2f));
            Assert.AreEqual(new Vector2(1f, 2f), grid.PlanePosition(new Vector3(1f, 2f, 9f)));
            Assert.AreEqual(RoomPlane.XY, RoomGrid.Widescreen(1f, RoomPlane.XY).Plane);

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
        public void DoorsSitOnTheEdgesOfAnXYRoom()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            var room = Root("Room");
            float t = Door.Thickness;
            var expected = new Dictionary<RoomDefBase.Side, (Vector3 position, Vector3 size)>
            {
                [West] = (new Vector3(-(5f - t / 2f), 0f, 0f), new Vector3(t, 2f, 1f)),
                [East] = (new Vector3(5f - t / 2f, 0f, 0f), new Vector3(t, 2f, 1f)),
                [North] = (new Vector3(0f, 4f - t / 2f, 0f), new Vector3(2f, t, 1f)),
                [South] = (new Vector3(0f, -(4f - t / 2f), 0f), new Vector3(2f, t, 1f)),
            };

            foreach (var pair in expected)
            {
                DoorBuild built = null;
                var door = Door.Create(room, DoorKind.Locked, pair.Key, null, 0, b => built = b);
                AssertNear(pair.Value.position, door.transform.localPosition, $"{pair.Key} door:");
                Assert.AreEqual(pair.Value.size, built.Size, $"{pair.Key} door spans its doorway");
                Assert.AreEqual(RoomPlane.XY, built.Plane);
                Assert.AreEqual(RoomPlane.XY, door.Plane);
            }
        }

        [Test]
        public void DoorsOnTheXZPlaneStayWhereTheyWere()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1.5f);
            var room = Root("Room");
            DoorBuild built = null;
            var east = Door.Create(room, DoorKind.Locked, East, null, 0, b => built = b);
            Assert.AreEqual(new Vector3(7.5f - Door.Thickness / 2f, 0f, 0f), east.transform.localPosition);
            Assert.AreEqual(new Vector3(Door.Thickness, 1.5f, 3f), built.Size);
            var box = east.GetComponent<BoxCollider>();
            Assert.AreEqual(new Vector3(0f, 0.75f, 0f), box.center, "standing on the floor");
            Assert.AreEqual(RoomPlane.XZ, built.Plane);

            var north = Door.Create(room, DoorKind.Locked, North, null, 0, null);
            Assert.AreEqual(new Vector3(0f, 0f, 6f - Door.Thickness / 2f), north.transform.localPosition);
        }

        [Test]
        public void AnOrthographicRigFitsTheRoom()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            var fitted = Make<Camera>("Fitted");
            CameraRig.Create(fitted, new CameraRigSettings { Orthographic = true });
            Assert.IsTrue(fitted.orthographic);
            float fit = Mathf.Max(8f / 2f, 10f / 2f / fitted.aspect);
            Assert.AreEqual(fit, fitted.orthographicSize, 1e-4f, "the whole room fits, height or width");
            Assert.AreEqual(fit, CameraRig.FitSize(fitted.aspect), 1e-4f);

            var sized = Make<Camera>("Sized");
            CameraRig.Create(sized, new CameraRigSettings { Orthographic = true, OrthographicSize = 3f });
            Assert.AreEqual(3f, sized.orthographicSize, 1e-4f);

            var perspective = Make<Camera>("Perspective");
            CameraRig.Create(perspective, new CameraRigSettings { Fov = 33f });
            Assert.IsFalse(perspective.orthographic);
            Assert.AreEqual(33f, perspective.fieldOfView, 1e-4f);
        }

        [Test]
        public void XYCameraPosesFaceTheRoom()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            var cam = Make<Camera>("Camera");
            var rig = CameraRig.Create(cam, new CameraRigSettings { Orthographic = true, Distance = 10f, SlideTime = 1f });
            Assert.AreEqual(Quaternion.identity, cam.transform.rotation);

            rig.Snap(new Vector3(10f, 8f, 0f));
            AssertNear(new Vector3(10f, 8f, -10f), cam.transform.position, "Distance back along -Z:");
            Assert.AreEqual(Quaternion.identity, cam.transform.rotation, "looking along +Z, north up");

            rig.SlideTo(new Vector3(20f, 8f, 0f), sideView: true);
            Assert.IsTrue(rig.Sliding);
            rig.Advance(1f);
            AssertNear(new Vector3(20f, 8f, -10f), cam.transform.position);
            Assert.AreEqual(Quaternion.identity, cam.transform.rotation, "side view changes nothing on XY");
        }

        [Test]
        public void ARoomSessionUsesTheXYPlane()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            var below = Layout.Room("Below", new[] { North }, start: true);
            var above = Layout.Room("Above", new[] { South });
            var world = Layout.World("Tower", 1, 2, below, above);   // rooms[y * width + x]: Below at y 0, Above at y 1
            var session = new RoomSession(new NoContent());
            try
            {
                session.Build(world);
                session.WarpToStart(world);
                var start = session.Current;
                Assert.AreEqual(Vector3.zero, start.Center);
                Assert.AreEqual(new Vector3(0f, 8f, 0f), session.GetRoom(world, new Vector2Int(0, 1)).Center, "the room to the north is up along Y");
                Assert.AreEqual(new Vector3(-2.5f, -1.5f, 0f), session.EntryLocal, "Layout's player start, tile (2,2)");
                Assert.AreEqual(RoomDefBase.Start, session.TileAt(start.Center + RoomGrid.Current.TileCenter(2, 2)));

                Assert.IsTrue(session.TryFindExit(new Vector3(0.5f, 4.2f, 0f), out var exit));
                Assert.AreEqual(North, exit.Side);
                Assert.AreSame(above, exit.Room.Def);
                AssertNear(new Vector3(0.5f, -4f + 1.8f, 0f), exit.Entry, "EntryInset above the far room's south edge:");
                Assert.IsFalse(session.TryFindExit(new Vector3(5.5f, 0f, 0f), out _), "east is off the map");
                Assert.IsFalse(session.TryFindExit(new Vector3(0f, 3.9f, 7f), out _), "Z doesn't count on XY");
            }
            finally
            {
                session.Clear();
            }
        }

        sealed class NoContent : IRoomFactory
        {
            public void Build(RoomInstance room)
            {
            }
        }
    }
}

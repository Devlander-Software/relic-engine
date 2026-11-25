using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    public class DoorTests
    {
        sealed class Host : IDoorHost
        {
            public bool ShutterClosed = true;
            public bool AllowUnlock;
            public int UnlockTries;
            public readonly List<bool> ShutterMoves = new List<bool>();
            public readonly List<Door> Opened = new List<Door>();

            public string PromptFor(DoorKind kind) => kind == DoorKind.Locked ? "Unlock" : null;
            public bool IsShutterClosed(Transform roomRoot) => ShutterClosed;

            public bool TryUnlock(DoorKind kind)
            {
                UnlockTries++;
                return AllowUnlock;
            }

            public void ShutterMoved(Door door, bool closed) => ShutterMoves.Add(closed);
            void IDoorHost.Opened(Door door) => Opened.Add(door);
        }

        readonly TestObjects objects = new TestObjects();
        Transform room;
        Host host;
        PersistenceSpy persistence;

        [SetUp]
        public void SetUp()
        {
            room = objects.Make("Room").transform;
            host = new Host();
            persistence = new PersistenceSpy();
            Persistent.Host = persistence;
        }

        [TearDown]
        public void TearDown()
        {
            Persistent.Host = null;
            objects.DestroyAll();
        }

        [Test]
        public void CreatePutsTheDoorOnItsEdgeAndAsksTheGameForTheModel()
        {
            DoorBuild build = null;
            var door = Door.Create(room, DoorKind.Locked, RoomDefBase.Side.West, host, 0, b => build = b);
            var grid = RoomGrid.Current;

            Assert.AreEqual(-(grid.RoomWidth / 2f - Door.Thickness / 2f), door.transform.localPosition.x, 1e-4f);
            Assert.AreEqual(0f, door.transform.localPosition.z, 1e-4f);
            Assert.IsNotNull(build, "the build callback dresses the door");
            Assert.IsTrue(build.WestEast);
            Assert.AreEqual(-1f, build.Sign);
            Assert.AreEqual(DoorKind.Locked, door.Kind);
            Assert.IsTrue(door.Closed);
            Assert.AreEqual("Unlock", door.Prompt);

            var size = door.GetComponent<BoxCollider>().size;
            Assert.AreEqual(Door.Thickness, size.x, 1e-4f);
            Assert.AreEqual(grid.TileSize * 2f, size.z, 1e-4f, "a doorway is two tiles wide");
        }

        [UnityTest]
        public IEnumerator AShutterOpensAndClosesWithItsHost()
        {
            var door = Door.Create(room, DoorKind.Shutter, RoomDefBase.Side.North, host, 0, null);
            var box = door.GetComponent<BoxCollider>();

            host.ShutterClosed = false;
            yield return null;
            Assert.IsFalse(door.Closed);
            Assert.IsFalse(box.enabled, "an open shutter can be walked through");
            CollectionAssert.AreEqual(new[] { false }, host.ShutterMoves);

            host.ShutterClosed = true;
            yield return null;
            Assert.IsTrue(door.Closed);
            Assert.IsTrue(box.enabled);
            CollectionAssert.AreEqual(new[] { false, true }, host.ShutterMoves);

            Assert.IsFalse(door.Interact(new NoActor()), "shutters ignore interaction");
        }

        [UnityTest]
        public IEnumerator ALockedDoorOpensForGoodOnceUnlocked()
        {
            var door = Door.Create(room, DoorKind.Locked, RoomDefBase.Side.East, host, 0, null);
            Persistent.Add(door.gameObject, "W/A/door-East");
            var actor = new NoActor();

            Assert.IsTrue(door.Interact(actor), "a refused unlock still counts as handled");
            Assert.AreEqual(1, host.UnlockTries);
            Assert.IsTrue(door.Closed);
            Assert.IsEmpty(persistence.Done);

            host.AllowUnlock = true;
            Assert.IsTrue(door.Interact(actor));
            Assert.IsFalse(door.Closed);
            CollectionAssert.AreEqual(new[] { "W/A/door-East" }, persistence.Done);
            Assert.AreEqual(1, host.Opened.Count);

            yield return null;
            Assert.IsTrue(door == null, "the door is removed");
        }
    }
}

using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    // Doors and breakables in a 2D game: rooms on the XY plane, with 2D physics colliders.
    public class TwoDColliderTests
    {
        sealed class ShutterHost : IDoorHost
        {
            public bool ShutterClosed = true;
            public int Moves;

            public string PromptFor(DoorKind kind) => null;
            public bool IsShutterClosed(Transform roomRoot) => ShutterClosed;
            public bool TryUnlock(DoorKind kind) => false;
            public void ShutterMoved(Door door, bool closed) => Moves++;
            public void Opened(Door door) { }
        }

        sealed class Pot : BreakableObstacleBase
        {
            public int Shattered;
            public override bool Liftable => true;
            public override bool BreaksFrom(DamageKind damage) => damage == DamageKind.Sword;
            protected override void OnShatter() => Shattered++;
        }

        readonly TestObjects objects = new TestObjects();
        RoomGrid savedGrid;

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
        }

        [TearDown]
        public void TearDown()
        {
            RoomGrid.Current = savedGrid;
            objects.DestroyAll();
        }

        [UnityTest]
        public IEnumerator A2DShutterTogglesItsCollider()
        {
            var room = objects.Make("Room").transform;
            var host = new ShutterHost();
            var door = Door.Create(room, DoorKind.Shutter, RoomDefBase.Side.East, host, 0, null);

            var box = door.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(box, "a 2D collider on the XY plane");
            Assert.IsNull(door.GetComponent<BoxCollider>(), "and no 3D one");
            Assert.AreEqual(new Vector2(Door.Thickness, 2f), box.size, "the doorway's two tiles");
            Assert.IsTrue(box.enabled);

            host.ShutterClosed = false;
            yield return null;
            Assert.IsFalse(door.Closed);
            Assert.IsFalse(box.enabled, "an open shutter lets the player through");

            host.ShutterClosed = true;
            yield return null;
            Assert.IsTrue(door.Closed);
            Assert.IsTrue(box.enabled);
            Assert.AreEqual(2, host.Moves);
        }

        [Test]
        public void DoorsOnTheXZPlaneKeepTheir3DCollider()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var room = objects.Make("Room").transform;
            var door = Door.Create(room, DoorKind.Shutter, RoomDefBase.Side.North, new ShutterHost(), 0, null);
            Assert.IsNotNull(door.GetComponent<BoxCollider>());
            Assert.IsNull(door.GetComponent<BoxCollider2D>());
        }

        [Test]
        public void Lifting2DBreakableDisablesItsCollider()
        {
            var holder = objects.Make("Holder").transform;
            var go = objects.Make("Pot");
            var collider = go.AddComponent<BoxCollider2D>();
            var pot = go.AddComponent<Pot>();

            pot.Lift(holder);
            Assert.IsFalse(collider.enabled, "carried overhead, it no longer blocks");
            Assert.AreSame(holder, go.transform.parent);
        }

        [UnityTest]
        public IEnumerator A2DBreakableBreaksFromItsDamage()
        {
            var go = objects.Make("Pot");
            go.AddComponent<BoxCollider2D>();
            var pot = go.AddComponent<Pot>();

            Assert.IsFalse(pot.Hit(DamageKind.Blast));
            Assert.IsTrue(pot.Hit(DamageKind.Sword));
            Assert.AreEqual(1, pot.Shattered);
            yield return null;
            Assert.IsTrue(pot == null, "a broken pot is removed");
        }
    }
}

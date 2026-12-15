using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    // Doors, breakables, thrown objects and song triggers in a 2D game: rooms on the XY plane, with 2D physics colliders.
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
            public Vector3 ShatteredAt;
            public override bool Liftable => true;
            public override bool BreaksFrom(DamageKind damage) => damage == TestDamage.Sword || damage == DamageKind.Throw;

            protected override void OnShatter()
            {
                Shattered++;
                ShatteredAt = transform.position;
            }
        }

        sealed class Throwable : ThrownObstacleBase
        {
            protected override int HitMask => ~0;
        }

        sealed class Target : MonoBehaviour, IDamageReceiver
        {
            public readonly List<DamageKind> Hits = new List<DamageKind>();
            public void Hit(Vector3 fromPosition, int damage, DamageKind kind) => Hits.Add(kind);
        }

        sealed class Statue : MonoBehaviour, ISongTrigger
        {
            public int Calls;
            public int LastMelody;

            public bool OnSongPlayed(IActor actor, int melodyId)
            {
                Calls++;
                LastMelody = melodyId;
                return true;
            }
        }

        readonly TestObjects objects = new TestObjects();
        RoomGrid savedGrid;

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            Time.captureDeltaTime = 1f / 60f;   // the same frame time on every machine
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            RoomGrid.Current = savedGrid;
            objects.DestroyAll();
        }

        // Waits until the thing is gone, or gives up after some real seconds.
        static IEnumerator UntilGone(Object thing, float seconds = 5f)
        {
            float giveUp = Time.realtimeSinceStartup + seconds;
            while (thing != null && Time.realtimeSinceStartup < giveUp)
            {
                yield return null;
            }
        }

        // A pot thrown east from offset, in a room of its own.
        Pot Throw(Vector3 offset = default)
        {
            var room = objects.Make("Room").transform;
            var go = objects.Make("Pot", offset);
            var pot = go.AddComponent<Pot>();
            go.AddComponent<Throwable>().Launch(pot, room, go.transform.position, Vector3.right);
            return pot;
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

            Assert.IsFalse(pot.Hit(TestDamage.Blast));
            Assert.IsTrue(pot.Hit(TestDamage.Sword));
            Assert.AreEqual(1, pot.Shattered);
            yield return null;
            Assert.IsTrue(pot == null, "a broken pot is removed");
        }

        [UnityTest]
        public IEnumerator AThrowOnTheXYPlaneFliesInThePlaneAndLandsWhereItStops()
        {
            var pot = Throw(new Vector3(0f, 1f, 0f));
            var thrown = pot.GetComponent<Throwable>();
            Assert.AreEqual(RoomPlane.XY, thrown.FlightPlane);
            Assert.AreEqual(PlayModeSpace.Origin.y + 1f, pot.transform.position.y, 1e-4f, "no throwing height on XY: it keeps its row");

            yield return UntilGone(pot);
            Assert.IsTrue(pot == null, "shattered and removed");
            Assert.AreEqual(1, pot.Shattered);
            Assert.AreEqual(5f, pot.ShatteredAt.x - PlayModeSpace.Origin.x, 11f / 60f, "it flew its range (to within one frame)");
            Assert.AreEqual(PlayModeSpace.Origin.y + 1f, pot.ShatteredAt.y, 1e-4f, "it doesn't drop to a floor at y = 0");
            Assert.AreEqual(PlayModeSpace.Origin.z, pot.ShatteredAt.z, 1e-4f, "and stays on the room's plane");
        }

        [UnityTest]
        public IEnumerator AThrownPotHitsA2DDamageReceiverInItsPath()
        {
            var targetObject = objects.Make("Target", new Vector3(2f, 0f, 0f));
            targetObject.AddComponent<BoxCollider2D>();
            var target = targetObject.AddComponent<Target>();
            Physics2D.SyncTransforms();

            var pot = Throw();
            yield return UntilGone(pot);
            CollectionAssert.AreEqual(new[] { DamageKind.Throw }, target.Hits);
            Assert.Less(pot.ShatteredAt.x - PlayModeSpace.Origin.x, 2f, "it broke on the target, short of its range");
        }

        [UnityTest]
        public IEnumerator AThrownPotBreaksA2DBreakable()
        {
            var otherObject = objects.Make("Other pot", new Vector3(2f, 0f, 0f));
            otherObject.AddComponent<BoxCollider2D>();
            var other = otherObject.AddComponent<Pot>();
            Physics2D.SyncTransforms();

            var pot = Throw();
            yield return UntilGone(pot);
            yield return null;
            Assert.AreEqual(1, other.Shattered, "the pot it hit breaks too");
            Assert.IsTrue(other == null);
        }

        [Test]
        public void ASongReachesA2DTriggerOnceAndPassesTheMelody()
        {
            var statueObject = objects.Make("Statue", new Vector3(1f, 1f, 0f));
            statueObject.AddComponent<BoxCollider2D>();
            statueObject.AddComponent<CircleCollider2D>();
            var statue = statueObject.AddComponent<Statue>();
            Physics2D.SyncTransforms();

            Assert.IsTrue(SongTriggerUtility.TriggerNearby(PlayModeSpace.Origin, 3f, ~0, new NoActor(), 42));
            Assert.AreEqual(1, statue.Calls, "two colliders, one trigger, one song");
            Assert.AreEqual(42, statue.LastMelody);

            Assert.IsFalse(SongTriggerUtility.TriggerNearby(PlayModeSpace.Origin + new Vector3(10f, 0f, 0f), 3f, ~0, new NoActor(), 42),
                "out of range");
            Assert.AreEqual(1, statue.Calls);
        }

        [Test]
        public void OnTheXZPlaneASongIgnores2DColliders()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            var statueObject = objects.Make("Statue", new Vector3(1f, 0f, 0f));
            statueObject.AddComponent<BoxCollider2D>();
            var statue = statueObject.AddComponent<Statue>();
            Physics2D.SyncTransforms();

            Assert.IsFalse(SongTriggerUtility.TriggerNearby(PlayModeSpace.Origin, 3f, ~0, new NoActor(), 0));
            Assert.AreEqual(0, statue.Calls);
        }
    }
}

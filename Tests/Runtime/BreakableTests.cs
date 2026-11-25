using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    public class BreakableTests
    {
        sealed class Pot : BreakableObstacleBase
        {
            public int Shattered;
            public Vector3 ShatteredAt;

            public override bool BreaksFrom(DamageKind damage) => damage == DamageKind.Sword || damage == DamageKind.Throw;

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

        readonly TestObjects objects = new TestObjects();
        PersistenceSpy persistence;

        [SetUp]
        public void SetUp()
        {
            persistence = new PersistenceSpy();
            Persistent.Host = persistence;
            Time.captureDeltaTime = 1f / 60f;   // the same frame time on every machine
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            Persistent.Host = null;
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
        public IEnumerator APotBreaksOnlyFromItsDamageKinds()
        {
            var go = objects.Make("Pot");
            var pot = go.AddComponent<Pot>();
            Persistent.Add(go, "W/A/1,1");

            Assert.IsFalse(pot.Hit(DamageKind.Blast));
            Assert.AreEqual(0, pot.Shattered);
            Assert.IsTrue(pot.Hit(DamageKind.Sword));
            Assert.AreEqual(1, pot.Shattered);
            Assert.IsTrue(persistence.Done.Contains("W/A/1,1"));

            yield return null;
            Assert.IsTrue(pot == null, "a broken pot is removed");
        }

        [Test]
        public void LiftingCarriesThePotAboveTheHolder()
        {
            var holder = objects.Make("Holder", new Vector3(3f, 0f, 2f)).transform;
            var go = objects.Make("Pot");
            var collider = go.AddComponent<BoxCollider>();
            var pot = go.AddComponent<Pot>();
            Assert.AreEqual("lift", pot.LiftCondition, "the verb a game defines for lifting");

            pot.Lift(holder);
            Assert.IsFalse(collider.enabled);
            Assert.AreSame(holder, go.transform.parent);
            Assert.Less(Vector3.Distance(pot.CarryOffset, go.transform.localPosition), 1e-4f);
        }

        [UnityTest]
        public IEnumerator AThrownPotShattersOnTheFloorAtTheEndOfItsRange()
        {
            var pot = Throw();
            Assert.AreEqual(0.8f, pot.transform.position.y, 1e-4f, "it flies at throwing height");

            yield return UntilGone(pot);
            Assert.IsTrue(pot == null, "shattered and removed");
            Assert.AreEqual(1, pot.Shattered);
            Assert.AreEqual(5f, pot.ShatteredAt.x - PlayModeSpace.Origin.x, 11f / 60f, "it flew its range (to within one frame)");
            Assert.AreEqual(0f, pot.ShatteredAt.y, 1e-4f, "it lands on the floor");
        }

        // Regression: range used to be summed from per-frame nudges. 5000 units from the origin at 10,000 frames a
        // second, float rounding on each nudge left the pot about 0.3 short of its range.
        [UnityTest]
        public IEnumerator AThrowFliesItsFullRangeAtAVeryHighFrameRateFarFromTheOrigin()
        {
            Time.captureDeltaTime = 0.0001f;
            var pot = Throw();
            yield return UntilGone(pot, 30f);
            Assert.IsTrue(pot == null, "shattered and removed");
            Assert.GreaterOrEqual(pot.ShatteredAt.x - PlayModeSpace.Origin.x, 5f - 1e-3f);
            Assert.Less(pot.ShatteredAt.x - PlayModeSpace.Origin.x, 5f + 0.01f);
        }

        // A thrown component added ahead of the throw waits for Launch instead of using up its range on the spot.
        [UnityTest]
        public IEnumerator NothingMovesUntilLaunch()
        {
            var room = objects.Make("Room").transform;
            var go = objects.Make("Pot");
            var pot = go.AddComponent<Pot>();
            var thrown = go.AddComponent<Throwable>();
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsFalse(thrown.Launched);
            Assert.AreEqual(0f, thrown.Travelled);
            Assert.AreEqual(PlayModeSpace.Origin, go.transform.position);

            thrown.Launch(pot, room, go.transform.position, Vector3.right);
            yield return UntilGone(pot);
            Assert.AreEqual(5f, pot.ShatteredAt.x - PlayModeSpace.Origin.x, 11f / 60f, "the full range is still there");
        }

        [UnityTest]
        public IEnumerator AThrownPotHitsADamageReceiverInItsPath()
        {
            var room = objects.Make("Room").transform;
            var targetObject = objects.Make("Target", new Vector3(2f, 0.8f, 0f));
            targetObject.AddComponent<BoxCollider>();
            var target = targetObject.AddComponent<Target>();
            Physics.SyncTransforms();

            var go = objects.Make("Pot");
            var pot = go.AddComponent<Pot>();
            go.AddComponent<Throwable>().Launch(pot, room, go.transform.position, Vector3.right);

            yield return UntilGone(pot);
            CollectionAssert.AreEqual(new[] { DamageKind.Throw }, target.Hits);
            Assert.Less(pot.ShatteredAt.x - PlayModeSpace.Origin.x, 2f, "it broke on the target, short of its range");
        }

        [UnityTest]
        public IEnumerator AThrownPotBreaksAnotherBreakable()
        {
            var room = objects.Make("Room").transform;
            var otherObject = objects.Make("Other pot", new Vector3(2f, 0.8f, 0f));
            otherObject.AddComponent<BoxCollider>();
            var other = otherObject.AddComponent<Pot>();
            Physics.SyncTransforms();

            var go = objects.Make("Pot");
            var pot = go.AddComponent<Pot>();
            go.AddComponent<Throwable>().Launch(pot, room, go.transform.position, Vector3.right);

            yield return UntilGone(pot);
            yield return null;
            Assert.AreEqual(1, other.Shattered, "the pot it hit breaks too");
            Assert.IsTrue(other == null);
        }
    }
}

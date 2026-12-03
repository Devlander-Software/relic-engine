using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class WarpSongTests
    {
        sealed class TestActor : MonoBehaviour, IActor { }

        sealed class TestTrigger : MonoBehaviour, ISongTrigger
        {
            public int Calls;
            public int LastMelody;
            public bool Result = true;

            public bool OnSongPlayed(IActor actor, int melodyId)
            {
                Calls++;
                LastMelody = melodyId;
                return Result;
            }
        }

        static WarpRegistry ThreeStones()
        {
            var reg = new WarpRegistry();
            reg.Register(new WarpPoint("Overworld/Meadow/1,1", "Meadow", "Overworld", new Vector2Int(1, 1), new Vector2Int(1, 1), Vector3.zero));
            reg.Register(new WarpPoint("Sunken Vault/Entry/1,1", "Entry", "Sunken Vault", new Vector2Int(1, 0), new Vector2Int(1, 1), Vector3.zero));
            reg.Register(new WarpPoint("Gale Spire/Entry/1,1", "Spire", "Gale Spire", new Vector2Int(1, 0), new Vector2Int(1, 1), Vector3.zero));
            return reg;
        }

        [Test]
        public void WarpRegistry_DiscoveredPointsRoundTripThroughASave()
        {
            var reg = ThreeStones();
            reg.Discover("Gale Spire/Entry/1,1");
            reg.Discover("Overworld/Meadow/1,1");
            var save = new AdventureSaveState();
            reg.CaptureState(save);
            CollectionAssert.AreEqual(new[] { "Overworld/Meadow/1,1", "Gale Spire/Entry/1,1" }, save.warps,
                "the discovered ids, in the order the points were registered");

            var loaded = JsonUtility.FromJson<AdventureSaveState>(JsonUtility.ToJson(save));
            var fresh = ThreeStones();
            fresh.Discover("Sunken Vault/Entry/1,1");   // restoring replaces what was discovered before
            Assert.AreEqual(2, fresh.RestoreState(loaded));
            Assert.IsTrue(fresh.IsDiscovered("Overworld/Meadow/1,1"));
            Assert.IsTrue(fresh.IsDiscovered("Gale Spire/Entry/1,1"));
            Assert.IsFalse(fresh.IsDiscovered("Sunken Vault/Entry/1,1"));
            Assert.AreEqual(2, fresh.DiscoveredCount);

            var none = new AdventureSaveState();
            new WarpRegistry().CaptureState(none);
            Assert.IsNotNull(none.warps);
            Assert.IsEmpty(none.warps, "nothing discovered saves an empty list");
        }

        [Test]
        public void WarpRegistry_RestoreSkipsIdsWithNoRegisteredPoint()
        {
            var reg = ThreeStones();
            var save = new AdventureSaveState
            {
                warps = new List<string> { "Overworld/Meadow/1,1", "Removed World/Room/2,2", "", null, "Overworld/Meadow/1,1" },
            };

            Assert.AreEqual(1, reg.RestoreState(save), "unknown, empty and repeated ids don't count");
            Assert.AreEqual(1, reg.DiscoveredCount);
            Assert.IsFalse(reg.IsDiscovered("Removed World/Room/2,2"));

            Assert.AreEqual(0, reg.RestoreState(new AdventureSaveState { warps = null }), "a save without the list restores nothing");
            Assert.AreEqual(0, reg.DiscoveredCount);
            Assert.Throws<System.ArgumentNullException>(() => reg.CaptureState(null));
            Assert.Throws<System.ArgumentNullException>(() => reg.RestoreState(null));
        }

        [Test]
        public void WarpRegistry_DiscoversAndCyclesBetweenDiscoveredPoints()
        {
            var reg = new WarpRegistry();
            var meadow = new WarpPoint("Overworld/Meadow/1,1", "Meadow", "Overworld", new Vector2Int(1, 1), new Vector2Int(1, 1), Vector3.right);
            var vault = new WarpPoint("Sunken Vault/Entry/1,1", "Entry", "Sunken Vault", new Vector2Int(1, 0), new Vector2Int(1, 1), Vector3.forward);
            var spire = new WarpPoint("Gale Spire/Entry/1,1", "Spire", "Gale Spire", new Vector2Int(1, 0), new Vector2Int(1, 1), Vector3.left);

            reg.Register(meadow);
            reg.Register(vault);
            reg.Register(spire);

            Assert.AreEqual(3, reg.Count);
            Assert.AreEqual(0, reg.DiscoveredCount);
            Assert.IsFalse(reg.TryGetNextDiscovered("Overworld", new Vector2Int(0, 0), out _));

            Assert.IsTrue(reg.Discover(meadow.Id));
            Assert.IsFalse(reg.Discover(meadow.Id));
            Assert.AreEqual(1, reg.DiscoveredCount);

            // Only one discovered: returns Meadow from anywhere.
            Assert.IsTrue(reg.TryGetNextDiscovered("Overworld", new Vector2Int(0, 1), out var next));
            Assert.AreEqual(meadow.Id, next.Id);

            // Discover Vault (leave Spire undiscovered): cycles Meadow <-> Vault and never returns Spire.
            Assert.AreEqual(1, reg.DiscoverInRoom("Sunken Vault", 1, 0));
            Assert.IsTrue(reg.TryGetNextDiscovered("Overworld", new Vector2Int(1, 1), out next));
            Assert.AreEqual(vault.Id, next.Id);
            Assert.IsTrue(reg.TryGetNextDiscovered("Sunken Vault", new Vector2Int(1, 0), out next));
            Assert.AreEqual(meadow.Id, next.Id);

            // Outside any warp room: returns first discovered.
            Assert.IsTrue(reg.TryGetNextDiscovered("Thornwood", new Vector2Int(1, 2), out next));
            Assert.AreEqual(meadow.Id, next.Id);
        }

        [Test]
        public void WarpRegistry_RestoreDiscovered_PreservesOnlyKnownIds()
        {
            var reg = new WarpRegistry();
            reg.Register(new WarpPoint("w1/r1/1,1", "R1", "w1", Vector2Int.zero, Vector2Int.one, Vector3.zero));
            reg.Register(new WarpPoint("w2/r2/1,1", "R2", "w2", Vector2Int.zero, Vector2Int.one, Vector3.zero));

            reg.RestoreDiscovered(new[] { "w2/r2/1,1" });
            Assert.IsFalse(reg.IsDiscovered("w1/r1/1,1"));
            Assert.IsTrue(reg.IsDiscovered("w2/r2/1,1"));
            Assert.AreEqual(1, reg.DiscoveredCount);
        }

        [Test]
        public void SongTriggerUtility_DeduplicatesCollidersAndPassesMelody()
        {
            var actorGo = new GameObject("Actor");
            var actor = actorGo.AddComponent<TestActor>();

            var targetGo = new GameObject("Trigger");
            targetGo.transform.position = Vector3.forward;
            var colA = targetGo.AddComponent<BoxCollider>();
            var colB = targetGo.AddComponent<SphereCollider>();
            colA.size = Vector3.one;
            colB.radius = 0.5f;
            var trig = targetGo.AddComponent<TestTrigger>();

            Physics.SyncTransforms();
            try
            {
                bool hit = SongTriggerUtility.TriggerNearby(Vector3.zero, 3f, ~0, actor, 42);
                Assert.IsTrue(hit);
                Assert.AreEqual(1, trig.Calls);
                Assert.AreEqual(42, trig.LastMelody);
            }
            finally
            {
                Object.DestroyImmediate(actorGo);
                Object.DestroyImmediate(targetGo);
            }
        }
    }
}

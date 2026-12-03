using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Tests
{
    // A game's save: the engine's part plus its own fields.
    [Serializable]
    public class TestSave : AdventureSaveState
    {
        public int coins;
        public int gems = -1;   // "added in version 2": older saves don't have it
        public string steps = "";
    }

    // AdventureSaveState, Inventory.CaptureState and RestoreState, SaveMigrator and Persistent.RestoreAll.
    public class SaveStateTests
    {
        readonly List<Object> created = new List<Object>();
        SaveFile file;

        [SetUp]
        public void SetUp()
        {
            file = new SaveFile("ignored.json") { Path = Path.Combine(Application.temporaryCachePath, "relic-engine-test-savestate.json") };
            file.Delete();
        }

        [TearDown]
        public void TearDown()
        {
            file.Delete();
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        sealed class KeepsItself : MonoBehaviour, IPersistentRestorable
        {
            public bool Restored;
            public bool RestoreDone() { Restored = true; return true; }
        }

        static Inventory Stocked()
        {
            var items = TestCatalog.NewInventory();
            items.Add(TestCatalog.Sword);
            items.Add(TestCatalog.Key, 2);
            items.Add(TestCatalog.Gloves);
            items.Remove(TestCatalog.Gloves);   // a count of 0 isn't saved
            items.Flags.Add("met-elder");
            items.AddInDungeon("vault", "Key", 2);
            items.AddInDungeon("vault", "Map");
            items.RemoveInDungeon("vault", "Map");   // 0 again
            items.VisitRoom("vault", 1, 0);
            items.VisitRoom("overworld", 0, 0);
            return items;
        }

        [Test]
        public void AnInventoryRoundTripsThroughASave()
        {
            var save = new TestSave { coins = 12 };
            Stocked().CaptureState(save);

            CollectionAssert.AreEquivalent(new[] { (TestCatalog.Sword, 1), (TestCatalog.Key, 2) }, save.items.Select(i => (i.item, i.count)));
            CollectionAssert.AreEqual(new[] { "met-elder" }, save.flags);
            CollectionAssert.AreEqual(new[] { "vault|Key=2" }, save.dungeon, "counts of zero are left out");
            CollectionAssert.AreEquivalent(new[] { "vault|1,0", "overworld|0,0" }, save.visited);

            var loaded = JsonUtility.FromJson<TestSave>(JsonUtility.ToJson(save));
            var items = TestCatalog.NewInventory();
            items.RestoreState(loaded);
            Assert.AreEqual(12, loaded.coins, "the game's own fields ride along");
            Assert.AreEqual(1, items.Count(TestCatalog.Sword));
            Assert.AreEqual(2, items.Count(TestCatalog.Key));
            Assert.AreEqual(0, items.Count(TestCatalog.Gloves));
            Assert.IsTrue(items.Flags.SetEquals(new[] { "met-elder" }));
            Assert.AreEqual(2, items.InDungeon("vault", "Key"));
            Assert.AreEqual(0, items.InDungeon("vault", "Map"));
            Assert.IsTrue(items.IsRoomVisited("vault", 1, 0) && items.IsRoomVisited("overworld", 0, 0));
            Assert.AreEqual(1, items.VisitedCount("vault"));

            var fresh = TestCatalog.NewInventory().CaptureState();
            Assert.IsEmpty(fresh.items);
            Assert.IsEmpty(fresh.dungeon);
        }

        [Test]
        public void RestoringReplacesTheInventoryAndSkipsWhatDoesNotParse()
        {
            var items = Stocked();
            var save = new AdventureSaveState
            {
                items = new List<SavedItem> { null, new SavedItem { item = TestCatalog.Key, count = 5 }, new SavedItem { item = TestCatalog.Sword, count = 0 } },
                flags = new List<string> { "a", "", null },
                dungeon = new List<string> { "cave|Key=1", "nonsense", "cave|Map=x", "=3", null },
                visited = new List<string> { "cave|2,1", "", null },
                done = null,
                room = null,
                stairsBack = null,
            };

            items.RestoreState(save);
            Assert.AreEqual(3, items.Count(TestCatalog.Key), "counts are capped by the catalog");
            Assert.AreEqual(0, items.Count(TestCatalog.Sword), "what the inventory held before is gone");
            Assert.IsTrue(items.Flags.SetEquals(new[] { "a" }));
            Assert.AreEqual(1, items.InDungeon("cave", "Key"));
            Assert.AreEqual(0, items.InDungeon("vault", "Key"));
            CollectionAssert.AreEqual(new[] { "cave|Key=1" }, items.DungeonEntries.Select(e => $"{e.Key}={e.Value}"));
            CollectionAssert.AreEqual(new[] { "cave|2,1" }, items.VisitedEntries);

            Assert.DoesNotThrow(() => items.RestoreState(new AdventureSaveState { items = null, flags = null, dungeon = null, visited = null }));
            Assert.Throws<ArgumentNullException>(() => items.RestoreState(null));
            Assert.Throws<ArgumentNullException>(() => items.CaptureState(null));
        }

        // How a game moves data into a field added later: here, a version 1 save kept discovered warps as "warp:<id>" story
        // flags, and the step to version 2 moves them into warps.
        [Test]
        public void AStepCanMoveFlagsIntoTheWarpList()
        {
            var migrator = new SaveMigrator<TestSave>(2).Add(1, s =>
            {
                foreach (var flag in s.flags)
                {
                    if (flag.StartsWith("warp:", StringComparison.Ordinal)) s.warps.Add(flag.Substring("warp:".Length));
                }

                s.flags.RemoveAll(f => f.StartsWith("warp:", StringComparison.Ordinal));
            });
            File.WriteAllText(file.Path, "{\"version\":1,\"flags\":[\"met-elder\",\"warp:Overworld/Meadow/1,1\",\"warp:Vault/Entry/1,1\"]}");

            var loaded = migrator.Load(file);
            Assert.AreEqual(2, loaded.version);
            CollectionAssert.AreEqual(new[] { "met-elder" }, loaded.flags);
            CollectionAssert.AreEqual(new[] { "Overworld/Meadow/1,1", "Vault/Entry/1,1" }, loaded.warps,
                "a version 1 save, which has no warps key, loads with an empty list for the step to fill");

            var reg = new WarpRegistry();
            reg.Register(new WarpPoint("Overworld/Meadow/1,1", "Meadow", "Overworld", new Vector2Int(1, 1), new Vector2Int(1, 1), Vector3.zero));
            Assert.AreEqual(1, reg.RestoreState(loaded), "only the registered stone restores");
        }

        [Test]
        public void StepsRunInOrderFromTheSavedVersion()
        {
            var migrator = new SaveMigrator<TestSave>(3)
                .Add(0, s => s.steps += "0")
                .Add(1, s => { s.steps += "1"; s.gems = 0; })
                .Add(2, s => s.steps += "2");

            var fromOne = new TestSave { version = 1 };
            Assert.IsTrue(migrator.Migrate(fromOne));
            Assert.AreEqual("12", fromOne.steps);
            Assert.AreEqual(0, fromOne.gems);
            Assert.AreEqual(3, fromOne.version);

            var unknown = new TestSave { version = 0 };
            migrator.Migrate(unknown);
            Assert.AreEqual("012", unknown.steps, "version 0, the oldest format, runs every step");

            var current = new TestSave { version = 3 };
            Assert.IsTrue(migrator.Migrate(current));
            Assert.AreEqual("", current.steps, "a current save needs nothing");

            var gaps = new SaveMigrator<TestSave>(4).Add(2, s => s.steps += "2");
            var old = new TestSave { version = 1 };
            gaps.Migrate(old);
            Assert.AreEqual("2", old.steps, "versions without a step only added fields");
            Assert.AreEqual(4, old.version);
        }

        [Test]
        public void ASaveFromANewerBuildIsLeftAsItIsWithAWarning()
        {
            var migrator = new SaveMigrator<TestSave>(2).Add(1, s => s.steps += "1");
            var newer = new TestSave { version = 5, coins = 3 };
            LogAssert.Expect(LogType.Warning, new Regex("version 5, newer than this build's 2"));
            Assert.IsFalse(migrator.Migrate(newer));
            Assert.AreEqual(5, newer.version);
            Assert.AreEqual("", newer.steps);
            Assert.AreEqual(3, newer.coins);
        }

        [Test]
        public void StepsAreChecked()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SaveMigrator<TestSave>(-1));
            var migrator = new SaveMigrator<TestSave>(2).Add(1, s => { });
            Assert.Throws<ArgumentOutOfRangeException>(() => migrator.Add(2, s => { }), "the current version has no step after it");
            Assert.Throws<ArgumentOutOfRangeException>(() => migrator.Add(-1, s => { }));
            Assert.Throws<ArgumentException>(() => migrator.Add(1, s => { }), "one step per version");
            Assert.Throws<ArgumentNullException>(() => migrator.Add(0, null));
            Assert.Throws<ArgumentNullException>(() => migrator.Migrate(null));
            Assert.Throws<ArgumentNullException>(() => migrator.Load(null));
        }

        [Test]
        public void LoadMigratesAndSaveStampsTheVersion()
        {
            var migrator = new SaveMigrator<TestSave>(2).Add(1, s => s.gems = 0);
            Assert.IsNull(migrator.Load(file), "nothing saved yet");

            // A version 1 save, written before gems existed.
            File.WriteAllText(file.Path, "{\"version\":1,\"coins\":7,\"flags\":[\"met-elder\"],\"room\":{\"world\":\"vault\",\"x\":1,\"y\":0,\"local\":{\"x\":0.5,\"y\":0.0,\"z\":-1.0}}}");
            var loaded = migrator.Load(file);
            Assert.AreEqual(2, loaded.version);
            Assert.AreEqual(0, loaded.gems, "the step filled the new field");
            Assert.AreEqual(7, loaded.coins);
            CollectionAssert.AreEqual(new[] { "met-elder" }, loaded.flags);
            Assert.AreEqual("vault", loaded.room.world);
            Assert.AreEqual(new Vector2Int(1, 0), loaded.room.Cell);
            Assert.AreEqual(new Vector3(0.5f, 0f, -1f), loaded.room.local);
            Assert.IsNotNull(loaded.items, "lists missing from the file are empty, not null");

            var save = new TestSave { version = 0, gems = 4 };
            migrator.Save(file, save);
            Assert.AreEqual(2, save.version);
            var written = JsonUtility.FromJson<TestSave>(File.ReadAllText(file.Path));
            Assert.AreEqual(2, written.version);
            Assert.AreEqual(4, written.gems);
        }

        GameObject Make(string name, Transform parent = null, string id = null, bool keeps = false)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            else created.Add(go);
            if (id != null) Persistent.Add(go, id);
            if (keeps) go.AddComponent<KeepsItself>();
            return go;
        }

        [Test]
        public void RestoreAllRestoresTheDoneObjectsUnderTheRoots()
        {
            var roomA = Make("Room A");
            var chest = Make("chest", roomA.transform, "w/a/1,1", keeps: true);
            var pot = Make("pot", roomA.transform, "w/a/2,2");
            var untouched = Make("rock", roomA.transform, "w/a/3,3");
            var roomB = Make("Room B");
            roomB.SetActive(false);   // rooms wait inactive until entered
            var bush = Make("bush", roomB.transform, "w/b/1,1");
            Make("seed", bush.transform, "w/b/1,1/seed");   // goes with its parent
            var outside = Make("outside", null, "w/c/1,1");

            var done = new HashSet<string> { "w/a/1,1", "w/a/2,2", "w/b/1,1", "w/b/1,1/seed", "w/c/1,1" };
            int restored = Persistent.RestoreAll(new[] { roomA, null, roomB }, done);

            Assert.AreEqual(3, restored, "the chest, the pot and the bush; the seed went with the bush");
            Assert.IsTrue(chest != null && chest.GetComponent<KeepsItself>().Restored, "a restorable object stays and shows its done state");
            Assert.IsTrue(pot == null, "an object nothing keeps is removed");
            Assert.IsTrue(untouched != null);
            Assert.IsTrue(bush == null, "inactive rooms are included");
            Assert.IsTrue(outside != null, "objects outside the roots are left alone");

            Assert.AreEqual(0, Persistent.RestoreAll(null, done));
            Assert.AreEqual(0, Persistent.RestoreAll(new[] { roomA }, null));
            Assert.AreEqual(0, Persistent.RestoreAll(new[] { roomA }, new List<string>()));
        }
    }
}

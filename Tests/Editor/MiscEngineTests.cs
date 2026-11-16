using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Devlander.RelicEngine.Tests
{
    public class MiscEngineTests
    {
        [Serializable]
        class Payload
        {
            public int coins;
            public string[] done;
        }

        [Test]
        public void SaveFileRoundTripsAndDeletes()
        {
            string path = Path.Combine(Application.temporaryCachePath, "relic-engine-test-save.json");
            var file = new SaveFile("ignored.json") { Path = path };
            file.Delete();
            Assert.IsFalse(file.Exists);
            Assert.IsNull(file.Load<Payload>());

            file.Save(new Payload { coins = 7, done = new[] { "a", "b" } });
            Assert.IsTrue(file.Exists);
            var back = file.Load<Payload>();
            Assert.AreEqual(7, back.coins);
            Assert.AreEqual(new[] { "a", "b" }, back.done);
            Assert.IsFalse(File.Exists(path + ".tmp"), "no temp file left behind");

            file.Save(new Payload { coins = 9, done = new string[0] });   // overwrite
            Assert.AreEqual(9, file.Load<Payload>().coins);

            file.Delete();
            Assert.IsFalse(file.Exists);
        }

        [Test]
        public void UnreadableSaveLoadsAsNull()
        {
            string path = Path.Combine(Application.temporaryCachePath, "relic-engine-test-bad.json");
            File.WriteAllText(path, "{ not json");
            var file = new SaveFile("x") { Path = path };
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("couldn't read"));
            Assert.IsNull(file.Load<Payload>());
            file.Delete();
        }

        sealed class Host : IPersistenceHost
        {
            public readonly System.Collections.Generic.List<string> Done = new System.Collections.Generic.List<string>();
            public void MarkDone(string id) => Done.Add(id);
            public bool IsDone(string id) => Done.Contains(id);
        }

        sealed class KeepsItself : MonoBehaviour, IPersistentRestorable
        {
            public bool Restored;
            public bool RestoreDone() { Restored = true; return true; }
        }

        [Test]
        public void PersistentReportsDoneAndRestoresOrRemoves()
        {
            var host = new Host();
            Persistent.Host = host;
            try
            {
                var plain = new GameObject("plain");
                Persistent.Add(plain, "w/r/1,1");
                Persistent.MarkDone(plain);
                Assert.AreEqual(new[] { "w/r/1,1" }, host.Done);

                var untracked = new GameObject("untracked");
                Persistent.MarkDone(untracked);
                Assert.AreEqual(1, host.Done.Count, "objects without an id report nothing");

                var keeper = new GameObject("keeper");
                Persistent.Add(keeper, "w/r/2,2");
                var k = keeper.AddComponent<KeepsItself>();

                plain.GetComponent<Persistent>().Restore();
                keeper.GetComponent<Persistent>().Restore();
                Assert.IsTrue(plain == null, "no restorable: removed");
                Assert.IsTrue(k.Restored);
                Assert.IsTrue(keeper != null, "a restorable that returns true keeps the object");

                UnityEngine.Object.DestroyImmediate(keeper);
                UnityEngine.Object.DestroyImmediate(untracked);
            }
            finally
            {
                Persistent.Host = null;
            }
        }

        sealed class DialogueHost : IDialogueHost
        {
            public Inventory Inventory { get; } = TestCatalog.NewInventory();
            public ConditionEvaluator Conditions { get; } = TestCatalog.NewEvaluator();
            public int Moves, Selects, Effects, Ends;
            public void DialogueMoved() => Moves++;
            public void DialogueSelected() => Selects++;
            public void DialogueEffectApplied() => Effects++;
            public void DialogueEnded() => Ends++;
        }

        static NpcDef Smith() => new NpcDef
        {
            Id = "smith",
            Name = "Smith",
            Nodes = new[]
            {
                new DialogueNode   // 0: entry once you hold a sword
                {
                    Condition = "sword",
                    Text = "Nice blade.",
                },
                new DialogueNode   // 1: entry otherwise (first matching entry wins, in order)
                {
                    Text = "Need a hand?",
                    Choices = new[]
                    {
                        new DialogueChoice { Text = "Trade key for sword", Condition = "key", Next = 2, AdvancesLogic = true,
                            Effect = new DialogueEffect { Take = TestCatalog.Key, Give = TestCatalog.Sword, SetFlags = new[] { "traded" } } },
                        new DialogueChoice { Text = "No thanks" },
                    },
                },
                new DialogueNode { Text = "Pleasure." },   // 2: continuation, never an opening
            },
        };

        [Test]
        public void DialogueStartPicksTheFirstOpeningWhoseConditionHolds()
        {
            var host = new DialogueHost();
            var smith = Smith();
            Assert.AreEqual(1, smith.Start(host.Inventory, host.Conditions));
            host.Inventory.Add(TestCatalog.Sword);
            Assert.AreEqual(0, smith.Start(host.Inventory, host.Conditions));
        }

        [Test]
        public void DialogueChoicesAreFilteredByCondition()
        {
            var host = new DialogueHost();
            var session = new DialogueSession(host, Smith());
            Assert.AreEqual(1, session.Choices.Length, "no key: only 'No thanks'");
            host.Inventory.Add(TestCatalog.Key);
            Assert.AreEqual(2, session.Choices.Length);
        }

        [Test]
        public void SelectingAChoiceAppliesItsEffectAndAdvances()
        {
            var host = new DialogueHost();
            host.Inventory.Add(TestCatalog.Key);
            var session = new DialogueSession(host, Smith());
            session.Select(0);

            Assert.IsTrue(host.Inventory.Has(TestCatalog.Sword));
            Assert.IsFalse(host.Inventory.Has(TestCatalog.Key));
            Assert.IsTrue(host.Inventory.Flags.Contains("traded"));
            Assert.AreEqual(1, host.Effects);
            Assert.AreEqual(1, host.Selects);
            Assert.AreEqual("Pleasure.", session.Text);
            Assert.AreEqual(0, host.Ends);
        }

        [Test]
        public void ALineWithNoNextEndsTheConversation()
        {
            var host = new DialogueHost();
            var session = new DialogueSession(host, Smith());
            session.Select(0);   // "No thanks": no effect, no next
            Assert.AreEqual(1, host.Ends);
            Assert.AreEqual(0, host.Effects);
        }

        [Test]
        public void ChoiceHighlightWraps()
        {
            var host = new DialogueHost();
            host.Inventory.Add(TestCatalog.Key);
            var session = new DialogueSession(host, Smith());
            session.Move(1);
            Assert.AreEqual(1, session.ChoiceIndex);
            session.Move(1);
            Assert.AreEqual(0, session.ChoiceIndex);
            session.Move(-1);
            Assert.AreEqual(1, session.ChoiceIndex);
            Assert.AreEqual(3, host.Moves);
        }

        [Test]
        public void ProgressTakesOneBeneficialChoiceAndRefusesWhenItCannot()
        {
            var host = new DialogueHost();
            var smith = Smith();
            Assert.IsFalse(smith.Progress(host.Inventory, host.Conditions), "nothing to trade");
            host.Inventory.Add(TestCatalog.Key);
            Assert.IsTrue(smith.Progress(host.Inventory, host.Conditions));
            Assert.IsTrue(host.Inventory.Has(TestCatalog.Sword));
            Assert.IsFalse(smith.Progress(host.Inventory, host.Conditions), "the sword changes which opening applies");
        }

        [Test]
        public void CameraRigPosesFromItsSettings()
        {
            var go = new GameObject("cam");
            try
            {
                var cam = go.AddComponent<Camera>();
                var rig = CameraRig.Create(cam, new CameraRigSettings { Pitch = 90f, Distance = 10f, Fov = 40f, SlideTime = 1f });
                Assert.AreEqual(40f, cam.fieldOfView);
                rig.Snap(new Vector3(5f, 0f, 5f));
                // Looking straight down from 10 units: directly above the focus.
                Assert.AreEqual(5f, go.transform.position.x, 1e-3f);
                Assert.AreEqual(10f, go.transform.position.y, 1e-3f);
                Assert.AreEqual(5f, go.transform.position.z, 1e-3f);
                Assert.AreEqual(1f, rig.SlideTime);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RoomGridRejectsNull()
        {
            Assert.Throws<System.ArgumentNullException>(() => RoomGrid.Current = null);
        }

        sealed class MockPitWalker : MonoBehaviour, IPitWalker
        {
            public bool CanFall { get; set; } = true;
            public bool CanFallIntoPit => CanFall;
            public Vector3 RespawnPosition => new Vector3(1f, 0f, 1f);
            public int Falls { get; private set; }
            public Vector3 LastRespawn { get; private set; }

            public void FallIntoPit(Vector3 respawnPosition)
            {
                Falls++;
                LastRespawn = respawnPosition;
            }
        }

        [Test]
        public void PitLogicChecksFallAndRespawns()
        {
            var go = new GameObject("walker");
            try
            {
                var walker = go.AddComponent<MockPitWalker>();
                Assert.IsFalse(PitLogic.CheckFall(walker, isOverPit: false), "not over pit: no fall");
                Assert.AreEqual(0, walker.Falls);

                walker.CanFall = false;
                Assert.IsFalse(PitLogic.CheckFall(walker, isOverPit: true), "airborne or invulnerable: no fall");
                Assert.AreEqual(0, walker.Falls);

                walker.CanFall = true;
                Assert.IsTrue(PitLogic.CheckFall(walker, isOverPit: true), "vulnerable walker over pit falls");
                Assert.AreEqual(1, walker.Falls);
                Assert.AreEqual(new Vector3(1f, 0f, 1f), walker.LastRespawn);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WaterLogicEvaluatesSwimmingConditions()
        {
            Assert.IsFalse(WaterLogic.EvaluateSwimming(canSwim: false, isAirborne: false, isPulling: false, isWaterTile: true));
            Assert.IsFalse(WaterLogic.EvaluateSwimming(canSwim: true, isAirborne: true, isPulling: false, isWaterTile: true));
            Assert.IsFalse(WaterLogic.EvaluateSwimming(canSwim: true, isAirborne: false, isPulling: true, isWaterTile: true));
            Assert.IsFalse(WaterLogic.EvaluateSwimming(canSwim: true, isAirborne: false, isPulling: false, isWaterTile: false));
            Assert.IsTrue(WaterLogic.EvaluateSwimming(canSwim: true, isAirborne: false, isPulling: false, isWaterTile: true));
        }

        sealed class MockActor : MonoBehaviour, IActor { }

        sealed class TestDigSpot : DigSpotBase
        {
            public bool HasSpade { get; set; } = true;
            public int DugEvents { get; private set; }
            public int RestoreEvents { get; private set; }

            public override bool CanDig(IActor actor) => HasSpade;
            protected override void OnDug(IActor actor) => DugEvents++;
            protected override void OnRestoreDug() => RestoreEvents++;
        }

        [Test]
        public void DigSpotDigsOnceAndSurvivesSave()
        {
            var host = new Host();
            Persistent.Host = host;
            var go = new GameObject("spot");
            var actorGo = new GameObject("actor");
            try
            {
                Persistent.Add(go, "w/r/dig/1,1");
                var spot = go.AddComponent<TestDigSpot>();
                var actor = actorGo.AddComponent<MockActor>();

                spot.HasSpade = false;
                Assert.IsFalse(spot.TryDig(actor), "cannot dig without spade");
                Assert.IsFalse(spot.Dug);

                spot.HasSpade = true;
                Assert.IsTrue(spot.TryDig(actor), "digs with tool");
                Assert.IsTrue(spot.Dug);
                Assert.AreEqual(1, spot.DugEvents);
                Assert.Contains("w/r/dig/1,1", host.Done);

                Assert.IsFalse(spot.TryDig(actor), "dug spot cannot be dug again");
                Assert.AreEqual(1, spot.DugEvents);

                // Simulate restore on a fresh spot
                var restoredGo = new GameObject("restored");
                var restoredSpot = restoredGo.AddComponent<TestDigSpot>();
                Assert.IsTrue(restoredSpot.RestoreDone());
                Assert.IsTrue(restoredSpot.Dug);
                Assert.AreEqual(1, restoredSpot.RestoreEvents);
                UnityEngine.Object.DestroyImmediate(restoredGo);
            }
            finally
            {
                Persistent.Host = null;
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(actorGo);
            }
        }
    }
}

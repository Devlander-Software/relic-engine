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

        static SaveFile FreshSaveFile(string name)
        {
            var file = new SaveFile("ignored.json") { Path = Path.Combine(Application.temporaryCachePath, name) };
            file.Delete();
            return file;
        }

        static int CoinsIn(string path) => JsonUtility.FromJson<Payload>(File.ReadAllText(path)).coins;

        [Test]
        public void SavingKeepsThePreviousSaveAsABackupAndLeavesNoTempFile()
        {
            var file = FreshSaveFile("relic-engine-test-backup.json");
            file.Save(new Payload { coins = 1, done = new string[0] });
            Assert.IsFalse(File.Exists(file.BackupPath), "the first save has nothing to back up");

            file.Save(new Payload { coins = 2, done = new string[0] });
            Assert.AreEqual(2, file.Load<Payload>().coins);
            Assert.AreEqual(1, CoinsIn(file.BackupPath));
            Assert.IsFalse(File.Exists(file.TempPath), "no temp file left behind");

            file.Delete();
            Assert.IsFalse(File.Exists(file.Path) || File.Exists(file.TempPath) || File.Exists(file.BackupPath));
            Assert.IsFalse(file.Exists);
        }

        [Test]
        public void AnInterruptedSaveLoadsFromItsTempFile()
        {
            // The old SaveFile deleted the save before moving the .tmp in; a crash between the two left only the .tmp.
            var file = FreshSaveFile("relic-engine-test-interrupted.json");
            File.WriteAllText(file.TempPath, JsonUtility.ToJson(new Payload { coins = 5, done = new[] { "x" } }));
            Assert.IsTrue(file.Exists, "a leftover .tmp counts as a save to continue from");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"loaded .*\.tmp instead"));
            var back = file.Load<Payload>();
            Assert.AreEqual(5, back.coins);
            Assert.AreEqual(new[] { "x" }, back.done);
            file.Delete();
        }

        [Test]
        public void AnUnreadableSaveFallsBackToTheBackup()
        {
            var file = FreshSaveFile("relic-engine-test-fallback.json");
            file.Save(new Payload { coins = 3, done = new string[0] });
            file.Save(new Payload { coins = 4, done = new string[0] });
            File.WriteAllText(file.Path, "{ not json");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("couldn't read"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"loaded .*\.bak instead"));
            Assert.AreEqual(3, file.Load<Payload>().coins);
            file.Delete();
        }

        [Test]
        public void SavingOverAnUnreadableSaveKeepsTheReadableBackup()
        {
            var file = FreshSaveFile("relic-engine-test-keepbak.json");
            file.Save(new Payload { coins = 1, done = new string[0] });
            file.Save(new Payload { coins = 2, done = new string[0] });   // the backup now holds 1
            File.WriteAllText(file.Path, "{ not json");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("couldn't read"));
            file.Save(new Payload { coins = 3, done = new string[0] });
            Assert.AreEqual(3, file.Load<Payload>().coins);
            Assert.AreEqual(1, CoinsIn(file.BackupPath), "the unreadable save didn't replace the backup");
            file.Delete();
        }

        sealed class Host : IPersistenceHost
        {
            public readonly System.Collections.Generic.List<string> Done = new System.Collections.Generic.List<string>();
            public void MarkDone(string id) => Done.Add(id);
            public bool IsDone(string id) => Done.Contains(id);
        }

        [Test]
        public void PlayStartClearsSessionStateButKeepsVolumes()
        {
            try
            {
                SoundHub.MasterVolume = 0.5f;
                SoundHub.Play(901, null, null, null);
                SoundHub.PlayMusic(902, null, null, null);
                Persistent.Host = new Host();

                PlayStart.Reset(typeof(SoundHub));
                PlayStart.Reset(typeof(Persistent));

                Assert.AreEqual(0, SoundHub.Count(901));
                Assert.AreEqual(0, SoundHub.MusicCount(902));
                Assert.AreEqual(SoundHub.NoMusic, SoundHub.CurrentMusicId);
                Assert.IsNull(Persistent.Host);
                Assert.AreEqual(0.5f, SoundHub.MasterVolume, "volumes are settings, so they survive");
            }
            finally
            {
                SoundHub.ResetAudioSettings();
                SoundHub.StopMusic();
                SoundHub.ResetCounts();
                SoundHub.ResetMusicCounts();
                Persistent.Host = null;
            }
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
        public void SelectingAnUnaffordableChoiceDoesNothing()
        {
            var host = new DialogueHost();
            var npc = new NpcDef
            {
                Id = "merchant",
                Name = "Merchant",
                Nodes = new[]
                {
                    new DialogueNode
                    {
                        Text = "Trade key for sword?",
                        Choices = new[]
                        {
                            new DialogueChoice
                            {
                                Text = "Trade",
                                Next = 1,
                                Effect = new DialogueEffect { Take = TestCatalog.Key, Give = TestCatalog.Sword },
                            },
                            new DialogueChoice { Text = "Leave" },
                        },
                    },
                    new DialogueNode { Text = "Done." },
                },
            };

            var session = new DialogueSession(host, npc);
            Assert.IsFalse(session.CanSelect(0), "unaffordable choice cannot be selected");
            Assert.IsTrue(session.CanSelect(1), "plain choice can be selected");
            Assert.IsFalse(session.CanSelect(-1));
            Assert.IsFalse(session.CanSelect(2));

            session.Select(0);
            Assert.AreEqual(0, host.Effects, "no effect applied");
            Assert.AreEqual(0, host.Selects, "no selection reported");
            Assert.AreEqual(0, host.Ends, "conversation did not end");
            Assert.IsFalse(host.Inventory.Has(TestCatalog.Sword), "sword was not given");
            Assert.AreEqual("Trade key for sword?", session.Text, "conversation did not advance");

            host.Inventory.Add(TestCatalog.Key);
            Assert.IsTrue(session.CanSelect(0), "affordable choice can now be selected");
            session.Select(0);
            Assert.AreEqual(1, host.Effects);
            Assert.AreEqual(1, host.Selects);
            Assert.IsTrue(host.Inventory.Has(TestCatalog.Sword));
            Assert.AreEqual("Done.", session.Text);
        }

        [Test]
        public void SelectingAChoiceWithNoInventoryChangeDoesNotFireEffectApplied()
        {
            var host = new DialogueHost();
            var npc = new NpcDef
            {
                Id = "companion",
                Name = "Companion",
                Nodes = new[]
                {
                    new DialogueNode
                    {
                        Text = "Ready?",
                        Choices = new[]
                        {
                            new DialogueChoice
                            {
                                Text = "Follow me",
                                Next = 1,
                                Effect = new DialogueEffect { Take = Inventory.NoItem, Give = Inventory.NoItem, SetFlags = new[] { "follow" } },
                            },
                        },
                    },
                    new DialogueNode { Text = "Right behind you." },
                },
            };

            var session1 = new DialogueSession(host, npc);
            session1.Select(0);
            Assert.AreEqual(1, host.Effects, "flag was newly added");
            Assert.AreEqual(1, host.Selects);

            var session2 = new DialogueSession(host, npc);
            Assert.IsTrue(session2.CanSelect(0));
            session2.Select(0);
            Assert.AreEqual(1, host.Effects, "flag already set: inventory did not change so DialogueEffectApplied does not fire");
            Assert.AreEqual(2, host.Selects, "choice selection still advances");
            Assert.AreEqual("Right behind you.", session2.Text);
        }

        [Test]
        public void NpcDefValidateCatchesOutOfRangeNextAndBadConditions()
        {
            var eval = TestCatalog.NewEvaluator();
            Assert.IsEmpty(Smith().Validate(eval));

            var empty = new NpcDef { Id = "empty", Nodes = new DialogueNode[0] };
            Assert.IsNotEmpty(empty.Validate(eval));

            var broken = new NpcDef
            {
                Id = "broken",
                Nodes = new[]
                {
                    new DialogueNode
                    {
                        Condition = "unknown_item",
                        Text = "Hi",
                        Next = 5,
                        Choices = new[]
                        {
                            new DialogueChoice { Text = "Bad cond", Condition = "sword &", Next = 0 },
                            new DialogueChoice { Text = "Bad next", Next = -2 },
                            new DialogueChoice { Text = "Also bad", Next = 2 },
                        },
                    },
                },
            };

            var errors = broken.Validate(eval);
            Assert.AreEqual(5, errors.Count, "expected node condition, node next, choice 0 condition, choice 1 next, choice 2 next");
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

        sealed class PromptChest : LootContainerBase
        {
            protected override void OnOpened(IActor actor) { }
        }

        sealed class PromptShop : ShopCounterBase
        {
            protected override int Price => 5;
            protected override bool OneTimePurchase => true;
            protected override string WareDisplayName => "Potion";
            protected override string CurrencyName => "gems";
            protected override bool TrySpend(IActor actor, int price) => true;
            protected override void OnInsufficientFunds(IActor actor, int price) { }
            protected override void GrantPurchase(IActor actor) { }
        }

        sealed class PromptBark : BarkSpeakerBase
        {
            protected override string[] BarkLines => new[] { "Hello" };
            protected override void ShowLine(IActor actor, string text, float duration) { }
        }

        [Test]
        public void InteractionPromptsFollowsKeyLabelHookAndCurrencyName()
        {
            var go = new GameObject("prompts");
            try
            {
                var chest = go.AddComponent<PromptChest>();
                var shop = go.AddComponent<PromptShop>();
                var bark = go.AddComponent<PromptBark>();

                Assert.AreEqual("E: Open", chest.Prompt);
                Assert.AreEqual("E: Buy Potion for 5 gems", shop.Prompt);
                Assert.AreEqual("E: Talk", bark.Prompt);

                InteractionPrompts.KeyLabel = () => "F";
                Assert.AreEqual("F: Open", chest.Prompt);
                Assert.AreEqual("F: Buy Potion for 5 gems", shop.Prompt);
                Assert.AreEqual("F: Talk", bark.Prompt);

                InteractionPrompts.KeyLabel = () => "";
                Assert.AreEqual("E: Open", chest.Prompt, "empty key label falls back to E");

                InteractionPrompts.KeyLabel = null;
                Assert.AreEqual("E: Open", chest.Prompt, "null hook falls back to E");

                InteractionPrompts.KeyLabel = () => "Q";
                PlayStart.Reset(typeof(InteractionPrompts));
                Assert.AreEqual("E: Open", chest.Prompt, "PlayStart resets KeyLabel back to default");
            }
            finally
            {
                PlayStart.Reset(typeof(InteractionPrompts));
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        sealed class TestAltar : MilestoneAltarBase
        {
            public int Count;
            public readonly System.Collections.Generic.HashSet<string> Claimed = new System.Collections.Generic.HashSet<string>();
            public readonly System.Collections.Generic.List<(int count, int next)> NotReady = new System.Collections.Generic.List<(int, int)>();
            public readonly System.Collections.Generic.List<int> AllClaimedCounts = new System.Collections.Generic.List<int>();
            public bool OverrideAllClaimed;

            public void Init(string roomId) => RoomId = roomId;
            public override string Prompt => InteractionPrompts.Format("Offer");
            protected override int CurrentCount => Count;
            protected override Milestone[] GetMilestones() => new[] { new Milestone(3, "first", "One") };
            protected override bool IsMilestoneDone(string key) => Claimed.Contains(key);
            protected override void MarkMilestoneDone(string key) => Claimed.Add(key);
            protected override void GrantMilestoneReward(IActor actor, Milestone milestone) { }
            protected override void OnNoMilestoneReady(IActor actor, int currentCount, int nextThreshold) => NotReady.Add((currentCount, nextThreshold));
            protected override void OnAllMilestonesClaimed(IActor actor, int currentCount)
            {
                AllClaimedCounts.Add(currentCount);
                if (!OverrideAllClaimed) base.OnAllMilestonesClaimed(actor, currentCount);
            }
        }

        [Test]
        public void MilestoneAltarDistinguishesAllClaimedAndKeepsLegacyFallback()
        {
            var go = new GameObject("altar");
            var actorGo = new GameObject("actor");
            try
            {
                var altar = go.AddComponent<TestAltar>();
                altar.Init("room");
                var actor = actorGo.AddComponent<MockActor>();

                altar.Count = 1;
                Assert.IsTrue(altar.Interact(actor));
                Assert.AreEqual(new[] { (1, 3) }, altar.NotReady);
                Assert.IsEmpty(altar.AllClaimedCounts);

                altar.Count = 3;
                Assert.IsTrue(altar.Interact(actor));
                Assert.IsTrue(altar.Claimed.Contains("room/altar/first"));

                // Default implementation keeps calling OnNoMilestoneReady(..., 0).
                altar.NotReady.Clear();
                altar.Interact(actor);
                Assert.AreEqual(new[] { 3 }, altar.AllClaimedCounts);
                Assert.AreEqual(new[] { (3, 0) }, altar.NotReady);

                // Custom override handles all-claimed directly without falling back to OnNoMilestoneReady.
                altar.NotReady.Clear();
                altar.OverrideAllClaimed = true;
                altar.Interact(actor);
                Assert.AreEqual(new[] { 3, 3 }, altar.AllClaimedCounts);
                Assert.IsEmpty(altar.NotReady);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(actorGo);
            }
        }

        [Test]
        public void PitZoneNullableRespawnTreatsOriginAsValidCoordinate()
        {
            var pitGo = new GameObject("pit");
            var walkerGo = new GameObject("walker");
            try
            {
                pitGo.transform.position = new Vector3(10f, 0f, 10f);
                var pit = pitGo.AddComponent<PitZoneBase>();
                var walker = walkerGo.AddComponent<MockPitWalker>();

                Assert.IsTrue(pit.TryTriggerFall(walker));
                Assert.AreEqual(new Vector3(10f, 0f, 10f), walker.LastRespawn, "null uses pit position + RespawnOffset");

                Assert.IsTrue(pit.TryTriggerFall(walker, (Vector3?)Vector3.zero));
                Assert.AreEqual(Vector3.zero, walker.LastRespawn, "explicit Vector3.zero is honored as a respawn coordinate");

                var custom = new Vector3(2f, 0f, -4f);
                Assert.IsTrue(pit.TryTriggerFall(walker, (Vector3?)custom));
                Assert.AreEqual(custom, walker.LastRespawn);

#pragma warning disable 0618
                Assert.IsTrue(pit.TryTriggerFall(walker, Vector3.zero));
                Assert.AreEqual(new Vector3(10f, 0f, 10f), walker.LastRespawn, "obsolete overload keeps legacy Vector3.zero fallback");
#pragma warning restore 0618
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(pitGo);
                UnityEngine.Object.DestroyImmediate(walkerGo);
            }
        }

        [Test]
        public void DamageKindsAreEqualByIdAndGamesDefineTheirOwn()
        {
            var sword = new DamageKind(0, "Sword");
            var fire = new DamageKind(5, "Fire");
            Assert.AreEqual(sword, new DamageKind(0, "Blade"), "the id decides, not the name");
            Assert.IsTrue(sword == new DamageKind(0, null) && sword != fire && !(sword != new DamageKind(0, "Sword")));
            Assert.AreNotEqual(DamageKind.Throw, sword);
            Assert.AreEqual(-1, DamageKind.Throw.Id, "the engine's own kind stays out of the game's ids");
            Assert.AreEqual("Throw", DamageKind.Throw.ToString());
            Assert.AreEqual(sword, default(DamageKind), "an unset kind is the game's first");
            Assert.AreEqual("Fire", fire.ToString());
            Assert.AreEqual("damage 9", new DamageKind(9, null).ToString());
            Assert.AreEqual(2, new System.Collections.Generic.HashSet<DamageKind> { sword, fire, new DamageKind(5, "Flame") }.Count);
            Assert.IsFalse(sword.Equals("Sword"));
        }
    }
}

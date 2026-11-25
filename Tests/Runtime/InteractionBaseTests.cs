using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class InteractionBaseTests
    {
        sealed class Chest : LootContainerBase
        {
            public int Rewards;
            public void UseLid(Transform lid) => Lid = lid;
            protected override void OnOpened(IActor actor) => Rewards++;
        }

        sealed class Counter : ShopCounterBase
        {
            public int Coins;
            public int Bought;
            public int Refused;
            public bool OneTime = true;

            public void UseWare(Transform ware) => Ware = ware;
            protected override int Price => 3;
            protected override bool OneTimePurchase => OneTime;
            protected override string WareDisplayName => "Bombs";

            protected override bool TrySpend(IActor actor, int price)
            {
                if (Coins < price) return false;
                Coins -= price;
                return true;
            }

            protected override void OnInsufficientFunds(IActor actor, int price) => Refused++;
            protected override void GrantPurchase(IActor actor) => Bought++;
        }

        sealed class Sign : BarkSpeakerBase
        {
            public string[] Lines = { "one", "two" };
            public readonly List<string> Shown = new List<string>();
            protected override string[] BarkLines => Lines;
            protected override void ShowLine(IActor actor, string text, float duration) => Shown.Add(text);
        }

        sealed class Altar : MilestoneAltarBase
        {
            public int Count;
            public readonly HashSet<string> Claimed = new HashSet<string>();
            public readonly List<string> Granted = new List<string>();
            public readonly List<(int count, int next)> NotReady = new List<(int count, int next)>();

            public void InRoom(string roomId) => RoomId = roomId;
            public override string Prompt => "Offer";
            protected override int CurrentCount => Count;

            protected override Milestone[] GetMilestones() => new[]
            {
                new Milestone(2, "first", "A gift"),
                new Milestone(4, "second", "Another gift"),
            };

            protected override bool IsMilestoneDone(string key) => Claimed.Contains(key);
            protected override void MarkMilestoneDone(string key) => Claimed.Add(key);
            protected override void GrantMilestoneReward(IActor actor, Milestone milestone) => Granted.Add(milestone.Id);
            protected override void OnNoMilestoneReady(IActor actor, int currentCount, int nextThreshold) => NotReady.Add((currentCount, nextThreshold));
        }

        readonly TestObjects objects = new TestObjects();
        readonly NoActor actor = new NoActor();
        GameObject thing;
        PersistenceSpy persistence;

        [SetUp]
        public void SetUp()
        {
            thing = objects.Make("Thing");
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
        public void AChestOpensOnceGivesItsRewardOnceAndIsRemembered()
        {
            var lid = new GameObject("Lid").transform;
            lid.SetParent(thing.transform, false);
            var chest = thing.AddComponent<Chest>();
            chest.UseLid(lid);
            Persistent.Add(thing, "W/A/3,4");
            Assert.AreEqual("E: Open", chest.Prompt);

            Assert.IsTrue(chest.Interact(actor));
            Assert.IsFalse(chest.Interact(actor), "already open");
            Assert.AreEqual(1, chest.Rewards);
            Assert.IsTrue(chest.Opened);
            Assert.IsNull(chest.Prompt);
            Assert.IsTrue(persistence.Done.Contains("W/A/3,4"));
            Assert.Less(Quaternion.Angle(Quaternion.Euler(-110f, 0f, 0f), lid.localRotation), 0.01f, "the lid swings open");
        }

        [Test]
        public void ALoadedSaveOpensTheChestWithoutGivingTheRewardAgain()
        {
            var chest = thing.AddComponent<Chest>();
            Assert.IsTrue(chest.RestoreDone(), "an opened chest stays in the world");
            Assert.IsTrue(chest.Opened);
            Assert.AreEqual(0, chest.Rewards);
            Assert.IsFalse(chest.Interact(actor));
        }

        [Test]
        public void AShopCounterChargesAndSellsOut()
        {
            var ware = new GameObject("Ware").transform;
            ware.SetParent(thing.transform, false);
            var counter = thing.AddComponent<Counter>();
            counter.UseWare(ware);
            Persistent.Add(thing, "W/A/counter");
            Assert.AreEqual("E: Buy Bombs for 3 coins", counter.Prompt);

            counter.Coins = 2;
            Assert.IsTrue(counter.Interact(actor), "too poor: handled, with the game's message");
            Assert.AreEqual(1, counter.Refused);
            Assert.AreEqual(0, counter.Bought);
            Assert.IsFalse(counter.SoldOut);

            counter.Coins = 5;
            Assert.IsTrue(counter.Interact(actor));
            Assert.AreEqual(1, counter.Bought);
            Assert.AreEqual(2, counter.Coins);
            Assert.IsTrue(counter.SoldOut);
            Assert.IsFalse(ware.gameObject.activeSelf, "the ware disappears");
            Assert.IsTrue(persistence.Done.Contains("W/A/counter"));
            Assert.AreEqual("Sold out", counter.Prompt);
            Assert.IsFalse(counter.Interact(actor));
        }

        [Test]
        public void ARepeatablePurchaseNeverSellsOut()
        {
            var counter = thing.AddComponent<Counter>();
            counter.OneTime = false;
            counter.Coins = 6;
            Assert.IsTrue(counter.Interact(actor));
            Assert.IsTrue(counter.Interact(actor));
            Assert.AreEqual(2, counter.Bought);
            Assert.IsFalse(counter.SoldOut);
            Assert.IsEmpty(persistence.Done);
        }

        [Test]
        public void ASpeakerCyclesThroughItsLines()
        {
            var sign = thing.AddComponent<Sign>();
            for (int i = 0; i < 3; i++) Assert.IsTrue(sign.Interact(actor));
            CollectionAssert.AreEqual(new[] { "one", "two", "one" }, sign.Shown);
            Assert.AreEqual("E: Talk", sign.Prompt);

            sign.Lines = new string[0];
            Assert.IsFalse(sign.Interact(actor), "nothing to say");
        }

        [Test]
        public void AnAltarGrantsEachMilestoneOnceInOrder()
        {
            var altar = thing.AddComponent<Altar>();
            altar.InRoom("W/Shrine");

            altar.Count = 1;
            altar.Interact(actor);
            CollectionAssert.AreEqual(new[] { (1, 2) }, altar.NotReady, "one short of the first milestone");

            altar.Count = 5;
            altar.Interact(actor);
            altar.Interact(actor);
            CollectionAssert.AreEqual(new[] { "first", "second" }, altar.Granted);
            CollectionAssert.AreEquivalent(new[] { "W/Shrine/altar/first", "W/Shrine/altar/second" }, altar.Claimed);

            altar.Interact(actor);
            Assert.AreEqual((5, 0), altar.NotReady[1], "once everything is claimed, the next threshold comes through as 0");
        }
    }
}

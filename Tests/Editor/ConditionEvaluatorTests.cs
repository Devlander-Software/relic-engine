using System;
using NUnit.Framework;

namespace Devlander.RelicEngine.Tests
{
    public class ConditionEvaluatorTests
    {
        ConditionEvaluator eval;

        [SetUp]
        public void SetUp()
        {
            eval = TestCatalog.NewEvaluator(
                ("cut", "sword | gloves"),
                ("strong", "gloves:2"),
                ("loop-a", "loop-b"),
                ("loop-b", "loop-a"));
        }

        static Inventory With(params (int item, int count)[] items)
        {
            var inv = TestCatalog.NewInventory();
            foreach (var (item, count) in items) inv.Add(item, count);
            return inv;
        }

        [Test]
        public void EmptyAndNullAreAlwaysMet()
        {
            var none = TestCatalog.NewInventory();
            Assert.IsTrue(eval.Evaluate("", none));
            Assert.IsTrue(eval.Evaluate(null, none));
            Assert.IsTrue(eval.Evaluate("   ", none));
        }

        [Test]
        public void ItemNamesNeedTheItem()
        {
            Assert.IsTrue(eval.Evaluate("sword", With((TestCatalog.Sword, 1))));
            Assert.IsFalse(eval.Evaluate("sword", TestCatalog.NewInventory()));
        }

        [Test]
        public void AndOrNotAndParentheses()
        {
            var sword = With((TestCatalog.Sword, 1));
            Assert.IsFalse(eval.Evaluate("sword & gloves", sword));
            Assert.IsTrue(eval.Evaluate("sword | gloves", sword));
            Assert.IsTrue(eval.Evaluate("!gloves & (sword | key)", sword));
            Assert.IsFalse(eval.Evaluate("!(sword | gloves)", sword));
        }

        [Test]
        public void AndBindsTighterThanOr()
        {
            // sword | (key & false): true because of the sword.  (sword | key) & false would be false.
            Assert.IsTrue(eval.Evaluate("sword | key & false", With((TestCatalog.Sword, 1))));
            Assert.IsFalse(eval.Evaluate("(sword | key) & false", With((TestCatalog.Sword, 1))));
        }

        [Test]
        public void CountsAreTiers()
        {
            var gloves2 = With((TestCatalog.Gloves, 2));
            Assert.IsTrue(eval.Evaluate("gloves:2", gloves2));
            Assert.IsFalse(eval.Evaluate("gloves:3", gloves2));
            Assert.IsTrue(eval.Evaluate("strong", gloves2));
            Assert.IsFalse(eval.Evaluate("strong", With((TestCatalog.Gloves, 1))));
        }

        [Test]
        public void VerbsExpandToTheirCondition()
        {
            Assert.IsTrue(eval.Evaluate("cut", With((TestCatalog.Gloves, 1))));
            Assert.IsFalse(eval.Evaluate("cut", TestCatalog.NewInventory()));
        }

        [Test]
        public void StoryFlagsAreReadWithAnFPrefix()
        {
            var inv = TestCatalog.NewInventory();
            Assert.IsFalse(eval.Evaluate("f.met-elder", inv));
            inv.Flags.Add("met-elder");
            Assert.IsTrue(eval.Evaluate("f.met-elder", inv));
        }

        [Test]
        public void NamesMayContainUnderscores()
        {
            var conditions = TestCatalog.NewEvaluator(("spring_boots", "sword"));
            var inv = TestCatalog.NewInventory();
            Assert.DoesNotThrow(() => conditions.Check("spring_boots & !f.met_owl"));
            Assert.IsFalse(conditions.Evaluate("spring_boots", inv));

            inv.Add(TestCatalog.Sword);
            Assert.IsTrue(conditions.Evaluate("spring_boots & !f.met_owl", inv));
            inv.Flags.Add("met_owl");
            Assert.IsFalse(conditions.Evaluate("spring_boots & !f.met_owl", inv));
        }

        [Test]
        public void CatalogCapsAreApplied()
        {
            var inv = TestCatalog.NewInventory();
            inv.Add(TestCatalog.Key, 10);
            Assert.AreEqual(3, inv.Count(TestCatalog.Key));
        }

        [TestCase("sword &")]
        [TestCase("(sword")]
        [TestCase("sword gloves")]
        [TestCase("sword:")]
        [TestCase("sord")]
        [TestCase("cut:2")]
        [TestCase("&")]
        public void MalformedExpressionsThrowFormatException(string expression)
        {
            Assert.Throws<FormatException>(() => eval.Check(expression));
            Assert.Throws<FormatException>(() => eval.Evaluate(expression, TestCatalog.NewInventory()));
        }

        [Test]
        public void RecursiveVerbsAreStoppedNotStackOverflowed()
        {
            Assert.Throws<InvalidOperationException>(() => eval.Evaluate("loop-a", TestCatalog.NewInventory()));
        }

        [Test]
        public void VerbsAddedLaterAreSeen()
        {
            Assert.Throws<FormatException>(() => eval.Check("late"));
            eval.Vocabulary.Verbs["late"] = "sword";
            Assert.DoesNotThrow(() => eval.Check("late"));
        }

        [Test]
        public void CloneIsIndependent()
        {
            var a = With((TestCatalog.Sword, 1));
            a.Flags.Add("x");
            a.AddInDungeon("w", "Key");
            var b = a.Clone();
            b.Remove(TestCatalog.Sword);
            b.Flags.Clear();
            Assert.IsTrue(a.Has(TestCatalog.Sword));
            Assert.IsTrue(a.Flags.Contains("x"));
            Assert.AreEqual(1, b.InDungeon("w", "Key"));
        }
    }
}

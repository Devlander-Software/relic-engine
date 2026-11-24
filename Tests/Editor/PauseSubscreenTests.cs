using NUnit.Framework;

namespace Devlander.RelicEngine.Tests
{
    public class PauseSubscreenTests
    {
        [Test]
        public void Toggle_OpensAndCloses_AndCloseResetsThePage()
        {
            var pause = new PauseSubscreen(2);
            Assert.IsFalse(pause.IsOpen);
            pause.Toggle();
            Assert.IsTrue(pause.IsOpen);
            pause.NextPage();
            Assert.AreEqual(PauseSubscreen.MapPage, pause.Page);
            pause.Toggle();
            Assert.IsFalse(pause.IsOpen);
            Assert.AreEqual(PauseSubscreen.InventoryPage, pause.Page);
        }

        [Test]
        public void SetPage_DoesNothingUntilOpen_AndWraps()
        {
            var pause = new PauseSubscreen(2);
            pause.SetPage(1);
            Assert.AreEqual(0, pause.Page);
            pause.Open();
            pause.PreviousPage();
            Assert.AreEqual(1, pause.Page, "previous from the first page wraps");
            pause.NextPage();
            Assert.AreEqual(0, pause.Page);
        }

        [Test]
        public void DefaultPageCount_IncludesSettingsPage()
        {
            var pause = new PauseSubscreen();
            Assert.AreEqual(3, pause.PageCount);
            pause.Open();
            pause.SetPage(PauseSubscreen.SettingsPage);
            Assert.AreEqual(PauseSubscreen.SettingsPage, pause.Page);
            pause.NextPage();
            Assert.AreEqual(PauseSubscreen.InventoryPage, pause.Page);
        }
    }
}

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Pause / subscreen bookkeeping. The game decides which pages exist and what they draw.
    /// Opening this does not freeze time; the game does that.
    /// </summary>
    public sealed class PauseSubscreen
    {
        public const int InventoryPage = 0;
        public const int MapPage = 1;
        public const int SettingsPage = 2;

        public PauseSubscreen(int pageCount = 3)
        {
            PageCount = pageCount < 1 ? 1 : pageCount;
        }

        public bool IsOpen { get; private set; }
        public int Page { get; private set; }
        public int PageCount { get; }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open() => IsOpen = true;

        public void Close()
        {
            IsOpen = false;
            Page = InventoryPage;
        }

        public void SetPage(int page)
        {
            if (!IsOpen) return;
            Page = ((page % PageCount) + PageCount) % PageCount;
        }

        public void NextPage() => SetPage(Page + 1);

        public void PreviousPage() => SetPage(Page - 1);
    }
}

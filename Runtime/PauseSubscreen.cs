namespace Devlander.RelicEngine
{
    /// <summary>
    /// Pause / subscreen bookkeeping. The game decides which pages exist and what they draw.
    /// Opening this does not freeze time; the game does that.
    /// </summary>
    public sealed class PauseSubscreen
    {
        /// <summary>
        /// The first page, where Close leaves it.
        /// </summary>
        public const int InventoryPage = 0;
        /// <summary>
        /// The second page.
        /// </summary>
        public const int MapPage = 1;
        /// <summary>
        /// The third page.
        /// </summary>
        public const int SettingsPage = 2;

        /// <summary>
        /// A pause screen with pageCount pages (at least 1).
        /// </summary>
        public PauseSubscreen(int pageCount = 3)
        {
            PageCount = pageCount < 1 ? 1 : pageCount;
        }

        /// <summary>
        /// Whether the pause screen is showing.
        /// </summary>
        public bool IsOpen { get; private set; }
        /// <summary>
        /// The page shown, from 0 to PageCount - 1.
        /// </summary>
        public int Page { get; private set; }
        /// <summary>
        /// How many pages there are.
        /// </summary>
        public int PageCount { get; }

        /// <summary>
        /// Opens it if closed, closes it if open.
        /// </summary>
        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        /// <summary>
        /// Shows it, at Page (the first page after a Close).
        /// </summary>
        public void Open() => IsOpen = true;

        /// <summary>
        /// Hides it and goes back to the first page.
        /// </summary>
        public void Close()
        {
            IsOpen = false;
            Page = InventoryPage;
        }

        /// <summary>
        /// Shows a page, wrapping round past either end. Does nothing while closed.
        /// </summary>
        public void SetPage(int page)
        {
            if (!IsOpen) return;
            Page = ((page % PageCount) + PageCount) % PageCount;
        }

        /// <summary>
        /// The next page, wrapping to the first.
        /// </summary>
        public void NextPage() => SetPage(Page + 1);

        /// <summary>
        /// The previous page, wrapping to the last.
        /// </summary>
        public void PreviousPage() => SetPage(Page - 1);
    }
}

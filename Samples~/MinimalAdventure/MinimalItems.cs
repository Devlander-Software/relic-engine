namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The sample's items. The engine only sees integer ids; the names are what condition strings use.
    public sealed class MinimalItems : IItemCatalog
    {
        public const int Key = 1;
        public const int Treasure = 2;

        public static readonly MinimalItems Instance = new MinimalItems();

        public bool TryParse(string key, out int id)
        {
            switch (key)
            {
                case "key": id = Key; return true;
                case "treasure": id = Treasure; return true;
                default: id = Inventory.NoItem; return false;
            }
        }

        public int MaxCount(int id) => id == Key ? 9 : 1;

        public static string Name(int id) => id == Key ? "key" : id == Treasure ? "treasure" : "nothing";
    }
}

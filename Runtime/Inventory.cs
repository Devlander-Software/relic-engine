using System.Collections.Generic;

namespace Devlander.RelicEngine
{
    // How a game names and limits its items. The engine only ever sees integer ids; id 0 is "no item".
    public interface IItemCatalog
    {
        // Resolves the key used in condition strings ("sword", "gloves") to an item id.
        bool TryParse(string key, out int id);

        // The most of an item you can carry (int.MaxValue for no limit).
        int MaxCount(int id);
    }

    // Item counts, story flags and per-world ("dungeon") counters. A count above one is a tier (gloves:2) or a stack (key:3).
    public class Inventory
    {
        public const int NoItem = 0;

        readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        readonly Dictionary<string, int> dungeon = new Dictionary<string, int>();

        public IItemCatalog Catalog { get; }

        // Story flags (met someone, a companion joined...). Conditions read them as "f.<name>".
        public readonly HashSet<string> Flags = new HashSet<string>();

        public Inventory(IItemCatalog catalog)
        {
            Catalog = catalog ?? throw new System.ArgumentNullException(nameof(catalog));
        }

        public int Count(int id) => counts.TryGetValue(id, out var n) ? n : 0;

        public bool Has(int id, int count = 1) => Count(id) >= count;

        public void Add(int id, int count = 1)
        {
            counts[id] = (int)System.Math.Min((long)Count(id) + count, Catalog.MaxCount(id));
        }

        public bool Remove(int id, int count = 1)
        {
            if (!Has(id, count))
            {
                return false;
            }

            counts[id] = Count(id) - count;
            return true;
        }

        public IEnumerable<KeyValuePair<int, int>> All => counts;

        // Dungeon items (keys, maps...), per world: "<world>|<item name>" -> count. Item names are strings so saves stay readable.
        public int InDungeon(string world, string item) => dungeon.TryGetValue(world + "|" + item, out var n) ? n : 0;

        public void AddInDungeon(string world, string item, int count = 1)
        {
            dungeon[world + "|" + item] = InDungeon(world, item) + count;
        }

        public bool RemoveInDungeon(string world, string item)
        {
            if (InDungeon(world, item) <= 0) return false;
            dungeon[world + "|" + item] = InDungeon(world, item) - 1;
            return true;
        }

        public IEnumerable<KeyValuePair<string, int>> DungeonEntries => dungeon;

        // From a save: "<world>|<item>" with its count.
        public void SetDungeonEntry(string key, int count)
        {
            dungeon[key] = count;
        }

        public void Clear()
        {
            counts.Clear();
            Flags.Clear();
            dungeon.Clear();
        }

        public Inventory Clone()
        {
            var copy = new Inventory(Catalog);
            foreach (var pair in counts) copy.counts[pair.Key] = pair.Value;
            copy.Flags.UnionWith(Flags);
            foreach (var pair in dungeon) copy.dungeon[pair.Key] = pair.Value;
            return copy;
        }
    }
}

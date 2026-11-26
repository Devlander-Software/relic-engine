using System;
using System.Collections.Generic;

namespace Devlander.RelicEngine
{
    // Something a player can pick up or earn at a tile: a chest's item, a key on the floor, a boss's reward.
    public readonly struct Collectable
    {
        public readonly TileNode Node;
        public readonly int Item;
        public readonly int Count;

        public Collectable(TileNode node, int item, int count = 1)
        {
            Node = node;
            Item = item;
            Count = count;
        }

        public override string ToString() => $"item {Item} x{Count} at {Node.World?.name} ({Node.X},{Node.Y}) tile ({Node.C},{Node.R})";
    }

    // The game's collectables, for ProgressionSolver.
    public interface ICollectableSource
    {
        // Every collectable in these worlds, in the order each pass should try them.
        IEnumerable<Collectable> Collectables(IReadOnlyList<WorldDefBase> worlds);

        // Whether the player can get this one with the tiles reached and what they carry right now.
        bool CanCollect(Collectable collectable, HashSet<TileNode> reached, Inventory items);

        // Adds what it gives to the inventory. Most games call items.Add(collectable.Item, collectable.Count); a game
        // that counts keys per world uses Inventory.AddInDungeon instead.
        void Grant(Collectable collectable, Inventory items);
    }

    public sealed class ProgressionOptions
    {
        // An item that is never handed out, to prove that a gate needs it. Inventory.NoItem holds nothing back.
        public int Withhold = Inventory.NoItem;

        // Other ways to make progress, run each pass after the flood and before the collectables, such as trading with
        // the characters the player can reach (NpcDef.Progress). Each returns true when it changed the inventory.
        public readonly List<Func<HashSet<TileNode>, Inventory, bool>> ExtraProgress = new List<Func<HashSet<TileNode>, Inventory, bool>>();

        // A safety stop for rules that keep changing the inventory forever.
        public int MaxIterations = 1000;
    }

    public sealed class ProgressionResult
    {
        // Every tile reachable at the end, with the final inventory.
        public HashSet<TileNode> Reached { get; internal set; }
        public Inventory Items { get; internal set; }

        // Collectables picked up, in order; ones that were reached but held back by ProgressionOptions.Withhold; and ones
        // never reached.
        public List<Collectable> Collected { get; } = new List<Collectable>();
        public List<Collectable> Withheld { get; } = new List<Collectable>();
        public List<Collectable> Uncollected { get; } = new List<Collectable>();

        // Flood passes run, the last one being the pass that found nothing new.
        public int Iterations { get; internal set; }

        // True if the solve stopped at ProgressionOptions.MaxIterations instead of settling.
        public bool HitIterationLimit { get; internal set; }

        public bool Reaches(TileNode node) => Reached.Contains(node);
    }

    // Works out everything a player can reach and collect, from the room data alone. Each pass floods the worlds with what
    // the player carries (RoomFlood), runs the extra progress callbacks, then hands out every collectable that can be got
    // now. Collectables later in the list see what earlier ones gave in the same pass. It stops after a pass that changes
    // nothing. Use it in a test to prove a game can be finished, and with Withhold to prove that a gate needs its item.
    public static class ProgressionSolver
    {
        public static ProgressionResult Solve(WorldDefBase start, Inventory startItems, IFloodRules rules, ICollectableSource source,
            ProgressionOptions options = null)
        {
            if (start == null) throw new ArgumentNullException(nameof(start));
            if (startItems == null) throw new ArgumentNullException(nameof(startItems));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (source == null) throw new ArgumentNullException(nameof(source));
            options ??= new ProgressionOptions();

            var worlds = start.LinkedWorlds();
            var items = startItems.Clone();
            var all = new List<Collectable>(source.Collectables(worlds));
            var taken = new HashSet<(TileNode node, int item)>();
            var result = new ProgressionResult { Items = items };

            while (true)
            {
                result.Iterations++;
                var reached = RoomFlood.Flood(start, worlds, items, rules);
                result.Reached = reached;
                bool progressed = false;

                foreach (var extra in options.ExtraProgress)
                {
                    if (extra != null && extra(reached, items)) progressed = true;
                }

                foreach (var collectable in all)
                {
                    if (taken.Contains((collectable.Node, collectable.Item)) || !source.CanCollect(collectable, reached, items)) continue;

                    taken.Add((collectable.Node, collectable.Item));
                    if (collectable.Item == Inventory.NoItem)
                    {
                        result.Collected.Add(collectable);   // an empty chest: opened, nothing to give
                        continue;
                    }

                    if (collectable.Item == options.Withhold)
                    {
                        result.Withheld.Add(collectable);
                        continue;
                    }

                    source.Grant(collectable, items);
                    result.Collected.Add(collectable);
                    progressed = true;
                }

                if (!progressed) break;
                if (result.Iterations >= options.MaxIterations)
                {
                    result.HitIterationLimit = true;
                    break;
                }
            }

            foreach (var collectable in all)
            {
                if (!taken.Contains((collectable.Node, collectable.Item))) result.Uncollected.Add(collectable);
            }

            return result;
        }
    }
}

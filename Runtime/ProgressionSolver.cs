using System;
using System.Collections.Generic;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Something a player can pick up or earn at a tile: a chest's item, a key on the floor, a boss's reward.
    /// </summary>
    public readonly struct Collectable
    {
        /// <summary>
        /// The tile it lies on.
        /// </summary>
        public readonly TileNode Node;
        /// <summary>
        /// The item it gives (an IItemCatalog id).
        /// </summary>
        public readonly int Item;
        /// <summary>
        /// How many of the item it gives.
        /// </summary>
        public readonly int Count;

        /// <summary>
        /// count of item, found on node.
        /// </summary>
        public Collectable(TileNode node, int item, int count = 1)
        {
            Node = node;
            Item = item;
            Count = count;
        }

        /// <summary>
        /// "item &lt;id&gt; x&lt;count&gt; at &lt;world&gt; (x,y) tile (c,r)", for test messages.
        /// </summary>
        public override string ToString() => $"item {Item} x{Count} at {Node.World?.name} ({Node.X},{Node.Y}) tile ({Node.C},{Node.R})";
    }

    /// <summary>
    /// The game's collectables, for ProgressionSolver.
    /// </summary>
    public interface ICollectableSource
    {
        /// <summary>
        /// Every collectable in these worlds, in the order each pass should try them.
        /// </summary>
        IEnumerable<Collectable> Collectables(IReadOnlyList<WorldDefBase> worlds);

        /// <summary>
        /// Whether the player can get this one with the tiles reached and what they carry right now.
        /// </summary>
        bool CanCollect(Collectable collectable, HashSet<TileNode> reached, Inventory items);

        /// <summary>
        /// Adds what it gives to the inventory. Most games call items.Add(collectable.Item, collectable.Count); a game
        /// that counts keys per world uses Inventory.AddInDungeon instead.
        /// </summary>
        void Grant(Collectable collectable, Inventory items);
    }

    /// <summary>
    /// Optional settings for ProgressionSolver.Solve.
    /// </summary>
    public sealed class ProgressionOptions
    {
        /// <summary>
        /// An item that is never handed out, to prove that a gate needs it. Inventory.NoItem holds nothing back.
        /// </summary>
        public int Withhold = Inventory.NoItem;

        /// <summary>
        /// Other ways to make progress, run each pass after the flood and before the collectables, such as trading with
        /// the characters the player can reach (NpcDef.Progress). Each returns true when it changed the inventory.
        /// </summary>
        public readonly List<Func<HashSet<TileNode>, Inventory, bool>> ExtraProgress = new List<Func<HashSet<TileNode>, Inventory, bool>>();

        /// <summary>
        /// A safety stop for rules that keep changing the inventory forever.
        /// </summary>
        public int MaxIterations = 1000;
    }

    /// <summary>
    /// What ProgressionSolver.Solve found: where the player got, what they ended up carrying, and which collectables
    /// they got.
    /// </summary>
    public sealed class ProgressionResult
    {
        /// <summary>
        /// Every tile reachable at the end, with the final inventory.
        /// </summary>
        public HashSet<TileNode> Reached { get; internal set; }
        /// <summary>
        /// The inventory at the end: what the player started with, plus everything collected and traded for.
        /// </summary>
        public Inventory Items { get; internal set; }

        /// <summary>
        /// Collectables picked up, in order; ones that were reached but held back by ProgressionOptions.Withhold; and
        /// ones never reached.
        /// </summary>
        public List<Collectable> Collected { get; } = new List<Collectable>();
        /// <summary>
        /// Collectables that were reached but held back by ProgressionOptions.Withhold.
        /// </summary>
        public List<Collectable> Withheld { get; } = new List<Collectable>();
        /// <summary>
        /// Collectables never reached.
        /// </summary>
        public List<Collectable> Uncollected { get; } = new List<Collectable>();

        /// <summary>
        /// Flood passes run, the last one being the pass that found nothing new.
        /// </summary>
        public int Iterations { get; internal set; }

        /// <summary>
        /// True if the solve stopped at ProgressionOptions.MaxIterations instead of settling.
        /// </summary>
        public bool HitIterationLimit { get; internal set; }

        /// <summary>
        /// Whether the player can get to a tile.
        /// </summary>
        public bool Reaches(TileNode node) => Reached.Contains(node);
    }

    /// <summary>
    /// Works out everything a player can reach and collect, from the room data alone. Each pass floods the worlds with
    /// what the player carries (RoomFlood), runs the extra progress callbacks, then hands out every collectable that
    /// can be got now. Collectables later in the list see what earlier ones gave in the same pass. It stops after a
    /// pass that changes nothing. Use it in a test to prove a game can be finished, and with Withhold to prove that a
    /// gate needs its item.
    /// </summary>
    public static class ProgressionSolver
    {
        /// <summary>
        /// Floods, collects and repeats until a pass changes nothing (or MaxIterations passes).
        /// </summary>
        /// <param name="start">The world the player starts in, at its start tile; worlds its stairs lead to are flooded
        /// too.</param>
        /// <param name="startItems">What the player starts with. It is copied, not changed.</param>
        /// <param name="rules">How the player moves: doors, pits, stairs and extra moves.</param>
        /// <param name="source">What can be collected, and when.</param>
        /// <param name="options">An item to withhold, extra progress callbacks and an iteration limit.
        /// Optional.</param>
        /// <returns>Where the player got, the final inventory, and what was collected, withheld or never
        /// reached.</returns>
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

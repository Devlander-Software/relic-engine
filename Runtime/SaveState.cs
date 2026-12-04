using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// One item and how many of it, in a save. item is the IItemCatalog id.
    /// </summary>
    [Serializable]
    public class SavedItem
    {
        /// <summary>
        /// The item's id in the game's IItemCatalog.
        /// </summary>
        public int item;
        /// <summary>
        /// How many of it.
        /// </summary>
        public int count;
    }

    /// <summary>
    /// The part of a save every adventure needs: item counts, story flags, per-world counters, visited rooms, which
    /// Persistent objects are done, discovered warp points, where to continue and the stairs back up. Derive a
    /// [Serializable] class from it for your game's own fields (coins, health...) and save it with a SaveMigrator,
    /// which stamps the version. The field names are the JSON keys, so keep them.
    /// </summary>
    [Serializable]
    public class AdventureSaveState
    {
        /// <summary>
        /// The save format's version; SaveMigrator.Save sets it. 0 means unknown: the oldest format.
        /// </summary>
        public int version;
        /// <summary>
        /// Item counts (Inventory.CaptureState leaves out counts of zero).
        /// </summary>
        public List<SavedItem> items = new List<SavedItem>();
        /// <summary>
        /// Story flags.
        /// </summary>
        public List<string> flags = new List<string>();
        /// <summary>
        /// per-world counters: "&lt;world id&gt;|&lt;item&gt;=&lt;count&gt;"
        /// </summary>
        public List<string> dungeon = new List<string>();
        /// <summary>
        /// visited rooms: "&lt;world id&gt;|&lt;x&gt;,&lt;y&gt;"
        /// </summary>
        public List<string> visited = new List<string>();
        /// <summary>
        /// ids of Persistent objects that are done
        /// </summary>
        public List<string> done = new List<string>();
        /// <summary>
        /// discovered WarpPoint ids (WarpRegistry.CaptureState)
        /// </summary>
        public List<string> warps = new List<string>();
        /// <summary>
        /// where to continue
        /// </summary>
        public RoomRef room;
        /// <summary>
        /// where each stairs up leads, innermost last
        /// </summary>
        public List<RoomRef> stairsBack = new List<RoomRef>();
    }

    /// <summary>
    /// Brings saves written by older builds up to date. Register one step per format change: the step from version n
    /// turns a version-n state into version n + 1. Load runs the steps a save needs, in order, and stamps it with
    /// CurrentVersion; a version with no step only added fields, which load with their defaults. A step sees the save
    /// loaded into today's class: fields removed since are gone, so keep an old field (unused) while a step reads it.
    /// </summary>
    public sealed class SaveMigrator<T> where T : AdventureSaveState
    {
        readonly Dictionary<int, Action<T>> steps = new Dictionary<int, Action<T>>();

        /// <summary>
        /// A migrator for a format at currentVersion (0 or more). Add a step for each older version that needs
        /// converting.
        /// </summary>
        public SaveMigrator(int currentVersion)
        {
            if (currentVersion < 0) throw new ArgumentOutOfRangeException(nameof(currentVersion), "a save version can't be negative");
            CurrentVersion = currentVersion;
        }

        /// <summary>
        /// The version this build writes.
        /// </summary>
        public int CurrentVersion { get; }

        /// <summary>
        /// Registers the step from fromVersion to fromVersion + 1. Returns this, so steps chain.
        /// </summary>
        public SaveMigrator<T> Add(int fromVersion, Action<T> step)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            if (fromVersion < 0 || fromVersion >= CurrentVersion)
            {
                throw new ArgumentOutOfRangeException(nameof(fromVersion), $"a step starts at a version from 0 to {CurrentVersion - 1}");
            }

            if (steps.ContainsKey(fromVersion)) throw new ArgumentException($"a step from version {fromVersion} is already registered", nameof(fromVersion));
            steps[fromVersion] = step;
            return this;
        }

        /// <summary>
        /// Runs the steps from state.version up to CurrentVersion and stamps the state. A save newer than this build is
        /// left as it is, with a warning, and false is returned: the fields this build knows still load, and the rest
        /// are dropped at the next save.
        /// </summary>
        public bool Migrate(T state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (state.version > CurrentVersion)
            {
                Debug.LogWarning($"SaveMigrator: the save is version {state.version}, newer than this build's {CurrentVersion}. Loading the fields this build knows.");
                return false;
            }

            for (int v = Mathf.Max(0, state.version); v < CurrentVersion; v++)
            {
                if (steps.TryGetValue(v, out var step)) step(state);
                state.version = v + 1;
            }

            state.version = CurrentVersion;
            return true;
        }

        /// <summary>
        /// Loads a save and migrates it. Null when there is nothing to load (see SaveFile.Load).
        /// </summary>
        public T Load(SaveFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            var state = file.Load<T>();
            if (state != null) Migrate(state);
            return state;
        }

        /// <summary>
        /// Stamps the state with CurrentVersion and saves it.
        /// </summary>
        public void Save(SaveFile file, T state)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.version = CurrentVersion;
            file.Save(state);
        }
    }
}

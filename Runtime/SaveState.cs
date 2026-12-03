using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // One item and how many of it, in a save. item is the IItemCatalog id.
    [Serializable]
    public class SavedItem
    {
        public int item;
        public int count;
    }

    // The part of a save every adventure needs: item counts, story flags, per-world counters, visited rooms, which
    // Persistent objects are done, discovered warp points, where to continue and the stairs back up. Derive a
    // [Serializable] class from it for your game's own fields (coins, health...) and save it with a SaveMigrator, which
    // stamps the version. The field names are the JSON keys, so keep them.
    [Serializable]
    public class AdventureSaveState
    {
        // The save format's version; SaveMigrator.Save sets it. 0 means unknown: the oldest format.
        public int version;
        public List<SavedItem> items = new List<SavedItem>();
        public List<string> flags = new List<string>();
        public List<string> dungeon = new List<string>();        // per-world counters: "<world id>|<item>=<count>"
        public List<string> visited = new List<string>();        // visited rooms: "<world id>|<x>,<y>"
        public List<string> done = new List<string>();           // ids of Persistent objects that are done
        public List<string> warps = new List<string>();          // discovered WarpPoint ids (WarpRegistry.CaptureState)
        public RoomRef room;                                     // where to continue
        public List<RoomRef> stairsBack = new List<RoomRef>();   // where each stairs up leads, innermost last
    }

    // Brings saves written by older builds up to date. Register one step per format change: the step from version n
    // turns a version-n state into version n + 1. Load runs the steps a save needs, in order, and stamps it with
    // CurrentVersion; a version with no step only added fields, which load with their defaults. A step sees the save
    // loaded into today's class: fields removed since are gone, so keep an old field (unused) while a step reads it.
    public sealed class SaveMigrator<T> where T : AdventureSaveState
    {
        readonly Dictionary<int, Action<T>> steps = new Dictionary<int, Action<T>>();

        public SaveMigrator(int currentVersion)
        {
            if (currentVersion < 0) throw new ArgumentOutOfRangeException(nameof(currentVersion), "a save version can't be negative");
            CurrentVersion = currentVersion;
        }

        // The version this build writes.
        public int CurrentVersion { get; }

        // Registers the step from fromVersion to fromVersion + 1. Returns this, so steps chain.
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

        // Runs the steps from state.version up to CurrentVersion and stamps the state. A save newer than this build is
        // left as it is, with a warning, and false is returned: the fields this build knows still load, and the rest are
        // dropped at the next save.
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

        // Loads a save and migrates it. Null when there is nothing to load (see SaveFile.Load).
        public T Load(SaveFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            var state = file.Load<T>();
            if (state != null) Migrate(state);
            return state;
        }

        // Stamps the state with CurrentVersion and saves it.
        public void Save(SaveFile file, T state)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.version = CurrentVersion;
            file.Save(state);
        }
    }
}

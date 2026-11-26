using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // Receives the ids of world objects whose change should survive saving.
    public interface IPersistenceHost
    {
        void MarkDone(string id);
        bool IsDone(string id);
    }

    // Implemented by a component that knows how to show its "done" state when a save is loaded
    // (an opened chest, a sold-out counter). Return true if the object should stay in the world.
    public interface IPersistentRestorable
    {
        bool RestoreDone();
    }

    // Marks a world object whose change should survive saving: Id is "<world id>/<room id>/<col>,<row>" (or "/door-<side>").
    // The game saves the ids that are done. On load, an object with a done id is restored by its
    // IPersistentRestorable components, or removed if none keeps it.
    public class Persistent : MonoBehaviour
    {
        // Set by the game (usually in its manager's Awake) so MarkDone can reach it.
        public static IPersistenceHost Host { get; set; }

        // With domain reload turned off (Enter Play Mode Options), Host would still point at the previous play
        // session's manager. Clear it when play starts, before any scene loads; the game sets it again in Awake.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionState() => Host = null;

        public string Id;

        public static void Add(GameObject go, string id)
        {
            go.AddComponent<Persistent>().Id = id;
        }

        // Records that this object's change has happened (collected, opened, broken, beaten).
        public static void MarkDone(GameObject go)
        {
            var p = go != null ? go.GetComponent<Persistent>() : null;
            if (p != null && Host != null)
            {
                Host.MarkDone(p.Id);
            }
        }

        // Checks whether a persistence id has been marked done.
        public static bool IsDone(string id)
        {
            return Host != null && !string.IsNullOrEmpty(id) && Host.IsDone(id);
        }

        // Checks whether this GameObject's Persistent component is marked done.
        public static bool IsDone(GameObject go)
        {
            var p = go != null ? go.GetComponent<Persistent>() : null;
            return p != null && IsDone(p.Id);
        }

        // After loading: restores every Persistent under these roots (inactive objects included) whose id is in doneIds,
        // such as each room's root and the save's done list. Returns how many were restored. A Persistent removed along
        // with a restored parent is skipped.
        public static int RestoreAll(IEnumerable<GameObject> roots, ICollection<string> doneIds)
        {
            if (roots == null || doneIds == null || doneIds.Count == 0) return 0;
            int restored = 0;
            var found = new List<Persistent>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                root.GetComponentsInChildren(true, found);
                foreach (var p in found)
                {
                    if (p == null || string.IsNullOrEmpty(p.Id) || !doneIds.Contains(p.Id)) continue;
                    p.Restore();
                    restored++;
                }
            }

            return restored;
        }

        // Puts the object into its done state when a save is loaded.
        public void Restore()
        {
            bool keep = false;
            foreach (var restorable in GetComponents<IPersistentRestorable>())
            {
                keep |= restorable.RestoreDone();
            }

            if (!keep)
            {
                DestroyImmediate(gameObject);
            }
        }
    }
}

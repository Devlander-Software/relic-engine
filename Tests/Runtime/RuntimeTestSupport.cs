using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    // PlayMode tests run inside the host project, and a host game may build its own world around the origin when play
    // starts (Relic Hollow does). Test objects sit far away, at ground height, so physics queries only find what a test
    // made. (ThrownObstacleBase flies at an absolute height above y = 0.)
    static class PlayModeSpace
    {
        public static readonly Vector3 Origin = new Vector3(5000f, 0f, 5000f);
    }

    sealed class NoActor : IActor
    {
        public Transform transform => null;
    }

    sealed class PersistenceSpy : IPersistenceHost
    {
        public readonly HashSet<string> Done = new HashSet<string>();
        public void MarkDone(string id) => Done.Add(id);
        public bool IsDone(string id) => Done.Contains(id);
    }

    // GameObjects made by one test, placed relative to PlayModeSpace.Origin and destroyed afterwards.
    sealed class TestObjects
    {
        readonly List<GameObject> made = new List<GameObject>();

        public GameObject Make(string name, Vector3 offset = default)
        {
            var go = new GameObject(name);
            go.transform.position = PlayModeSpace.Origin + offset;
            made.Add(go);
            return go;
        }

        public void DestroyAll()
        {
            foreach (var go in made)
            {
                if (go != null) Object.Destroy(go);
            }

            made.Clear();
        }
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure.Editor
{
    public static class MinimalAdventureMenu
    {
        // Runs the reachability check and logs whether the sample world can be finished.
        [MenuItem("Tools/Relic Engine/Samples/Check Minimal Adventure")]
        public static void CheckFromMenu()
        {
            var report = RunCheck();
            if (report.Completable) Debug.Log($"Minimal Adventure is {report}");
            else Debug.LogError($"Minimal Adventure is {report}");
        }

        // The same check for scripts and CI, exiting 0 when the world can be finished and 1 when it can't:
        //   Unity -batchmode -nographics -projectPath <project>
        //     -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure.Editor.MinimalAdventureMenu.CheckAndExit
        public static void CheckAndExit()
        {
            var report = RunCheck();
            Debug.Log($"MINIMAL ADVENTURE CHECK {(report.Completable ? "PASS" : "FAIL")}: {report.RoomsReached} room(s) reached, {report}");
            EditorApplication.Exit(report.Completable ? 0 : 1);
        }

        // Opens a new, empty, unsaved scene with only the sample in it, and plays it.
        [MenuItem("Tools/Relic Engine/Samples/Play Minimal Adventure")]
        public static void Play()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Minimal Adventure").AddComponent<MinimalAdventureBootstrap>();
            EditorApplication.EnterPlaymode();
        }

        static CompletionReport RunCheck()
        {
            var world = MinimalAdventureWorld.Build();
            try
            {
                return MinimalAdventureWorld.Check(world);
            }
            finally
            {
                MinimalAdventureWorld.Destroy(world);
            }
        }
    }
}

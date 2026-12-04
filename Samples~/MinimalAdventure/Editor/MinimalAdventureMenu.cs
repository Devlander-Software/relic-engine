using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure.Editor
{
    public static class MinimalAdventureMenu
    {
        // Runs the check and logs whether the sample world can be finished and its save keeps an opened chest.
        [MenuItem("Tools/Relic Engine/Samples/Check Minimal Adventure")]
        public static void CheckFromMenu()
        {
            var report = RunCheck();
            if (report.Passed) Debug.Log($"Minimal Adventure is {report}");
            else Debug.LogError($"Minimal Adventure is {report}");
        }

        // The same check for scripts and CI, exiting 0 when the world can be finished and the save round trip works, and
        // 1 otherwise:
        //   Unity -batchmode -nographics -projectPath <project>
        //     -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure.Editor.MinimalAdventureMenu.CheckAndExit
        public static void CheckAndExit()
        {
            var report = RunCheck();
            Debug.Log($"MINIMAL ADVENTURE CHECK {(report.Passed ? "PASS" : "FAIL")}: {report.RoomsReached} room(s) reached, {report}");
            EditorApplication.Exit(report.Passed ? 0 : 1);
        }

        // Opens a new, empty, unsaved scene with only the sample in it, and plays it from the start.
        [MenuItem("Tools/Relic Engine/Samples/Play Minimal Adventure")]
        public static void Play() => StartPlaying(continueSave: false);

        // The same, picking up from the sample's save (written each time a room is entered).
        [MenuItem("Tools/Relic Engine/Samples/Continue Minimal Adventure")]
        public static void Continue() => StartPlaying(continueSave: true);

        [MenuItem("Tools/Relic Engine/Samples/Continue Minimal Adventure", true)]
        static bool CanContinue() => !EditorApplication.isPlaying && MinimalSaves.Exists;

        static void StartPlaying(bool continueSave)
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // A serialized field, so it survives entering Play mode.
            new GameObject("Minimal Adventure").AddComponent<MinimalAdventureBootstrap>().continueSave = continueSave;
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

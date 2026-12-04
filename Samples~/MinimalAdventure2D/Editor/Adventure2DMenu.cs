using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure2D.Editor
{
    public static class Adventure2DMenu
    {
        // Runs the check and logs whether the 2D world can be finished and its rooms build as 2D.
        [MenuItem("Tools/Relic Engine/Samples/Check Minimal Adventure 2D")]
        public static void CheckFromMenu()
        {
            var report = RunCheck();
            if (report.Passed) Debug.Log($"Minimal Adventure 2D is {report}");
            else Debug.LogError($"Minimal Adventure 2D is {report}");
        }

        // The same check for scripts and CI, exiting 0 when both parts pass and 1 otherwise:
        //   Unity -batchmode -nographics -projectPath <project>
        //     -executeMethod Devlander.RelicEngine.Samples.MinimalAdventure2D.Editor.Adventure2DMenu.CheckAndExit
        public static void CheckAndExit()
        {
            var report = RunCheck();
            Debug.Log($"MINIMAL ADVENTURE 2D CHECK {(report.Passed ? "PASS" : "FAIL")}: {report.RoomsReached} room(s) reached, {report}");
            EditorApplication.Exit(report.Passed ? 0 : 1);
        }

        // Opens a new, empty, unsaved scene with only the sample in it, and plays it.
        [MenuItem("Tools/Relic Engine/Samples/Play Minimal Adventure 2D")]
        public static void Play()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Minimal Adventure 2D").AddComponent<Adventure2DBootstrap>();
            EditorApplication.EnterPlaymode();
        }

        static Report2D RunCheck()
        {
            var world = Adventure2DWorld.Build();
            try
            {
                return Adventure2DWorld.Check(world);
            }
            finally
            {
                Adventure2DWorld.Destroy(world);
            }
        }
    }
}

// Batch: Unity.exe -batchmode -projectPath <raidsim> -executeMethod ffxivsim.Localization.EditorTools.UiSnapshot.Run -snapshotScene <scene path> -snapshotOut <dir>
// (no -quit; the runner exits the editor when done)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ffxivsim.Localization.EditorTools
{
    [InitializeOnLoad]
    public static class UiSnapshot
    {
        const string Key = "UiSnapshot.Out";

        static UiSnapshot()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                string dir = SessionState.GetString(Key, "");
                if (change != PlayModeStateChange.EnteredPlayMode || dir == "")
                    return;
                SessionState.SetString(Key, "");
                new GameObject("UiSnapshotRunner").AddComponent<UiSnapshotRunner>().outputDir = dir;
            };
        }

        public static void Run()
        {
            string scene = Arg("-snapshotScene", "Assets/FFXIV/Fights/NecronEX/Scenes/memento_mori.unity");
            string dir = Arg("-snapshotOut", System.IO.Path.GetFullPath("Temp/UiSnapshot"));
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            SessionState.SetString(Key, dir);
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name, string fallback)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name)
                    return args[i + 1];
            return fallback;
        }
    }
}

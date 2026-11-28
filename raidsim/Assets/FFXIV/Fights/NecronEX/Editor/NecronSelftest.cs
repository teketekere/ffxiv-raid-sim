// Batch: Unity.exe -batchmode -projectPath <raidsim> -executeMethod ffxivsim.NecronEX.EditorTools.NecronSelftest.Run
// (no -quit: the runner exits the editor with 0 = all OK, 1 = some variant failed, 2 = setup error)
// Menu: Tools > Necron EX > Run Self-test (enters play mode in the open editor)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ffxivsim.NecronEX.EditorTools
{
    [InitializeOnLoad]
    public static class NecronSelftest
    {
        const string Scene = "Assets/FFXIV/Fights/NecronEX/Scenes/memento_mori.unity";
        const string Key = "NecronSelftest.Pending";

        static NecronSelftest()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        [MenuItem("Tools/Necron EX/Run Self-test")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false))
                return;
            SessionState.SetBool(Key, false);
            new GameObject("NecronSelftestRunner").AddComponent<NecronSelftestRunner>();
        }
    }
}

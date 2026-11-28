// Batch: Unity.exe -batchmode -projectPath <raidsim> -executeMethod ffxivsim.Practice.EditorTools.PracticeSelftest.Run
//        [-practiceFight necron|enuo] [-practiceScene <scene>] [-practiceDrills id1,id2] [-practiceReport <file>] [-practiceSpeed 4]
// (no -quit; the runner exits the editor with 0 = OK, 1 = failure, 2 = setup error)
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ffxivsim.Practice.Tests;

namespace ffxivsim.Practice.EditorTools
{
    [InitializeOnLoad]
    public static class PracticeSelftest
    {
        const string Key = "ffxivsim.PracticeSelftest.args";

        static PracticeSelftest()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                string args = SessionState.GetString(Key, "");
                if (change != PlayModeStateChange.EnteredPlayMode || args == "")
                    return;
                SessionState.SetString(Key, "");
                string[] a = args.Split('\n');
                var r = new GameObject("PracticeSelftestRunner").AddComponent<PracticeSelftestRunner>();
                r.onlyDrills = a[0];
                r.reportPath = a[1];
                r.speed = float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
            };
        }

        [MenuItem("Tools/Practice/Run Self-test (all drills)")]
        public static void Run()
        {
            string scene = Arg("-practiceScene", (PracticeFights.Find(Arg("-practiceFight", "necron")) ?? Necron.NecronFight.Def).scenePath);
            string drills = Arg("-practiceDrills", "");
            string report = Arg("-practiceReport", "");
            string speed = Arg("-practiceSpeed", "4");
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            SessionState.SetString(Key, drills + "\n" + report + "\n" + speed);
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

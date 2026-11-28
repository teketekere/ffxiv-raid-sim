// raidsim's fight dropdown loads scenes by name, which only works for scenes in the build list.
// The build list lives in an upstream file (ProjectSettings/EditorBuildSettings.asset), so the
// practice scenes are added only while play mode runs and the original list is put back after.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace ffxivsim.Practice.EditorTools
{
    [InitializeOnLoad]
    public static class PracticeBuildScenes
    {
        const string Key = "ffxivsim.PracticeBuildScenes.added";

        static PracticeBuildScenes()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingEditMode) Add();
                else if (change == PlayModeStateChange.EnteredEditMode) Restore();
            };
        }

        static void Add()
        {
            var list = EditorBuildSettings.scenes.ToList();
            var added = new List<string>();
            foreach (PracticeFight f in PracticeFights.All)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(f.scenePath) == null) continue;
                if (list.Any(s => s.path == f.scenePath)) continue;
                list.Add(new EditorBuildSettingsScene(f.scenePath, true));
                added.Add(f.scenePath);
            }
            if (added.Count == 0) return;
            EditorBuildSettings.scenes = list.ToArray();
            SessionState.SetString(Key, string.Join("|", added));
        }

        static void Restore()
        {
            string added = SessionState.GetString(Key, "");
            if (added == "") return;
            SessionState.SetString(Key, "");
            var remove = new HashSet<string>(added.Split('|'));
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Where(s => !remove.Contains(s.path)).ToArray();
        }
    }
}

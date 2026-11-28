// Adds the fork's practice fights (極永遠の闇 …) to raidsim's fight dropdown in every scene,
// at runtime, so the upstream FightSelection prefab stays untouched.
// The scenes are loaded by name, so they must be in the build scene list: in the editor
// Editor/PracticeBuildScenes.cs adds them for the duration of play mode.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using dev.susybaka.raidsim.UI;

namespace ffxivsim.Practice
{
    public static class FightMenuExtension
    {
        static readonly FieldInfo currentSceneField = typeof(FightSelector).GetField("currentScene", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo originalSceneField = typeof(FightSelector).GetField("originalScene", BindingFlags.Instance | BindingFlags.NonPublic);

        static readonly HashSet<int> done = new HashSet<int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            // The menu bar may be enabled / created after the scene has loaded, so a tiny watcher
            // looks for FightSelectors it has not extended yet (twice a second, cheap).
            var go = new GameObject("[ffxivsim] FightMenuExtension");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<Watcher>();
        }

        sealed class Watcher : MonoBehaviour
        {
            float next;
            void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.5f;
                foreach (FightSelector fs in FindObjectsByType<FightSelector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (done.Add(fs.GetInstanceID()))
                        Extend(fs, SceneManager.GetActiveScene());
            }
        }

        public static string SceneName(PracticeFight f) => Path.GetFileNameWithoutExtension(f.scenePath);

        static void Extend(FightSelector fs, Scene active)
        {
            TMP_Dropdown dd = fs.GetComponentInChildren<TMP_Dropdown>(true);
            if (dd == null || fs.scenes == null) return;
            foreach (PracticeFight f in PracticeFights.All)
            {
                string name = SceneName(f);
                int idx = fs.scenes.FindIndex(s => s.scene == name || s.scene == f.scenePath);
                if (idx < 0)
                {
                    // dropdown index i loads scenes[i]: line the two lists up before appending
                    int cur = Mathf.Clamp(fs.currentSceneIndex, 0, Mathf.Max(0, fs.scenes.Count - 1));
                    while (fs.scenes.Count < dd.options.Count && fs.scenes.Count > 0)
                        fs.scenes.Add(fs.scenes[cur]);
                    while (dd.options.Count < fs.scenes.Count)
                        dd.options.Add(new TMP_Dropdown.OptionData("—"));
                    idx = fs.scenes.Count;
                    fs.scenes.Add(new FightSelector.TimelineScene(name));
                    dd.options.Add(new TMP_Dropdown.OptionData(f.name));
                }
                if (active.path == f.scenePath || active.name == name)
                {
                    fs.currentSceneIndex = idx;
                    currentSceneField?.SetValue(fs, fs.scenes[idx]);
                    originalSceneField?.SetValue(fs, fs.scenes[idx]);
                    dd.SetValueWithoutNotify(idx);
                }
                Debug.Log($"[FightMenuExtension] {fs.name}: '{f.name}' at {idx} (scene '{active.path}', current {fs.currentSceneIndex}, dropdown {dd.value}/{dd.options.Count})");
            }
            dd.RefreshShownValue();
        }
    }
}

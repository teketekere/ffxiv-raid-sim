// Play-mode helper: renders the current UI to PNG files and dumps every visible TMP text,
// so the Japanese UI can be checked from batch mode (see Editor/UiSnapshot.cs).
// Captures run in LateUpdate with a late execution order, i.e. after JapaneseLocalization has
// re-applied translations to texts that upstream code rewrites every frame.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using dev.susybaka.raidsim.UI;

namespace ffxivsim.Localization
{
    [DefaultExecutionOrder(10000)]
    public class UiSnapshotRunner : MonoBehaviour
    {
        public string outputDir;
        /// <summary>Optional practice shots: "drill:seconds,drill:seconds" (e.g. "mm:9,gc:14").</summary>
        public string practiceShots = "";
        string request;

        IEnumerator Start()
        {
            Directory.CreateDirectory(outputDir);
            yield return new WaitForSecondsRealtime(5f);
            yield return Shot("01_fight");

            var runner = ffxivsim.Practice.PracticeRunner.Instance;
            if (runner != null && !string.IsNullOrEmpty(practiceShots))
            {
                // the panel settings live in PlayerPrefs (shared with normal play): put them back afterwards
                bool hint0 = runner.Hint, auto0 = runner.Autopilot, stop0 = runner.StopOnFail;
                string drill0 = runner.DrillId;
                yield return PracticeShots(runner);
                runner.Hint = hint0; runner.Autopilot = auto0; runner.StopOnFail = stop0; runner.DrillId = drill0;
            }

            ConfigMenu config = FindFirstObjectByType<ConfigMenu>(FindObjectsInactive.Include);
            if (config != null)
            {
                config.ToggleConfigMenu();
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("02_settings");
            }
            else
                Debug.LogWarning("[UiSnapshot] ConfigMenu not found");

            Debug.Log($"[UiSnapshot] done -> {outputDir}");
#if UNITY_EDITOR
            if (Application.isBatchMode)
                UnityEditor.EditorApplication.Exit(0);
#endif
        }

        IEnumerator PracticeShots(ffxivsim.Practice.PracticeRunner runner)
        {
            runner.Hint = true;
            runner.StopOnFail = false;
            foreach (string spec in practiceShots.Split(','))
            {
                string[] kv = spec.Split(':');
                float at = kv.Length > 1 ? float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture) : 8f;
                // "drill:sec:m" = the player stands still (shows the hint marker and miss marks)
                runner.Autopilot = !(kv.Length > 2 && kv[2] == "m");
                runner.DrillId = kv[0];
                runner.Retry();
                float waited = 0;
                while ((runner.Sim == null || runner.Sim.t < at) && waited < at + 20)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                yield return Shot($"03_{kv[0]}_{at:0.#}");
            }
        }

        IEnumerator Shot(string name)
        {
            request = name;
            while (request != null)
                yield return null;
        }

        void LateUpdate()
        {
            if (request == null)
                return;
            Capture(request);
            Dump(request);
            request = null;
        }

        void Capture(string name)
        {
            const int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            // Overlay canvases are not drawn by cameras: move them onto the top camera for the shot.
            Camera[] cams = FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => c.enabled && c.gameObject.activeInHierarchy).OrderBy(c => c.depth).ToArray();
            Camera top = cams.LastOrDefault();
            var restore = new List<Canvas>();
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && top != null)
                {
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = top;
                    c.planeDistance = Mathf.Max(top.nearClipPlane + 0.05f, 0.5f);
                    restore.Add(c);
                }
            }
            Canvas.ForceUpdateCanvases();
            foreach (Camera cam in cams)
            {
                RenderTexture prev = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = prev;
            }
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(outputDir, name + ".png"), tex.EncodeToPNG());
            foreach (Canvas c in restore)
                c.renderMode = RenderMode.ScreenSpaceOverlay;
            Destroy(tex);
            rt.Release();
        }

        void Dump(string name)
        {
            var lines = FindObjectsByType<TMP_Text>(FindObjectsSortMode.None)
                .Where(t => t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text))
                .Select(t => $"{HierPath(t.transform)}\t{t.GetParsedText().Replace("\n", "\\n")}")
                .OrderBy(s => s)
                .ToArray();
            File.WriteAllLines(Path.Combine(outputDir, name + "_texts.txt"), lines);
        }

        static string HierPath(Transform t) => t.parent == null ? t.name : HierPath(t.parent) + "/" + t.name;
    }
}

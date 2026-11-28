// Japanese UI for the fork, without touching upstream files.
//  1) Registers Noto Sans JP (OFL, see ../Fonts/NotoSansJP-OFL.txt) as a global TextMeshPro fallback,
//     so any Japanese text can render.
//  2) Attaches a TMP text preprocessor to every TMP text: English strings found in
//     Resources/ffxivsim/ja.txt are swapped for Japanese at draw time. The underlying `.text`
//     stays English, so upstream code that reads or rewrites it every frame keeps working
//     and nothing flickers.
//
// Table format (UTF-8, one entry per line, TAB separated):
//   English<TAB>日本語                  exact match of the whole text (after trimming)
//   re:Regex<TAB>置換                   .NET regex over the whole text ($1 etc. allowed)
//   sub:English<TAB>日本語              substring replacement (applied after exact/regex)
//   # comment / empty lines ignored. "\n" and "\t" escapes are allowed on both sides.
//
// Language switch: PlayerPrefs "ffxivsim.language" ("ja" default, "en" = upstream English).
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ffxivsim.Localization
{
    [DefaultExecutionOrder(-1000)]
    public class JapaneseLocalization : MonoBehaviour, ITextPreprocessor
    {
        public const string PrefKey = "ffxivsim.language";
        const string FontResource = "ffxivsim/NotoSansJP-Regular";
        const string TableResource = "ffxivsim/ja";

        public static JapaneseLocalization Instance { get; private set; }
        public static bool Enabled => PlayerPrefs.GetString(PrefKey, "ja") == "ja";

        readonly Dictionary<string, string> exact = new Dictionary<string, string>();
        readonly List<(Regex rx, string to)> patterns = new List<(Regex, string)>();
        readonly List<(string from, string to)> substrings = new List<(string, string)>();
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly HashSet<TMP_Text> pending = new HashSet<TMP_Text>();
        TMP_FontAsset jpFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (!Enabled || Instance != null)
                return;
            var go = new GameObject("[ffxivsim] JapaneseLocalization");
            DontDestroyOnLoad(go);
            go.AddComponent<JapaneseLocalization>();
        }

        void Awake()
        {
            Instance = this;
            LoadFont();
            LoadTable();
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.quitting += RemoveFallback;
        }

        void OnDestroy()
        {
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.quitting -= RemoveFallback;
            RemoveFallback();
            if (Instance == this)
                Instance = null;
        }

        // ---- font ----

        void LoadFont() => jpFont = EnsureFont();

        static TMP_FontAsset sharedFont;

        /// <summary>
        /// Registers Noto Sans JP as a global TMP fallback (once). Also used by the practice UI,
        /// which needs Japanese glyphs even when the upstream UI stays English.
        /// </summary>
        public static TMP_FontAsset EnsureFont()
        {
            if (sharedFont == null)
            {
                Font font = Resources.Load<Font>(FontResource);
                if (font == null)
                {
                    Debug.LogError($"[JapaneseLocalization] Font '{FontResource}' not found");
                    return null;
                }
                sharedFont = TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                sharedFont.name = "NotoSansJP-Regular (ffxivsim runtime)";
                Application.quitting += () =>
                {
                    if (TMP_Settings.fallbackFontAssets != null)
                        TMP_Settings.fallbackFontAssets.Remove(sharedFont);
                };
            }
            // TMP_Settings is an upstream asset: only change it in memory and undo on quit / exit play mode.
            List<TMP_FontAsset> fallbacks = TMP_Settings.fallbackFontAssets;
            if (fallbacks == null)
                TMP_Settings.fallbackFontAssets = fallbacks = new List<TMP_FontAsset>();
            if (!fallbacks.Contains(sharedFont))
                fallbacks.Add(sharedFont);
            return sharedFont;
        }

        void RemoveFallback()
        {
            if (jpFont != null && TMP_Settings.fallbackFontAssets != null)
                TMP_Settings.fallbackFontAssets.Remove(jpFont);
        }

        // ---- table ----

        void LoadTable()
        {
            TextAsset table = Resources.Load<TextAsset>(TableResource);
            if (table == null)
            {
                Debug.LogError($"[JapaneseLocalization] Table '{TableResource}' not found");
                return;
            }
            foreach (string raw in table.text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0)
                    continue;
                string from = Unescape(line.Substring(0, tab));
                string to = Unescape(line.Substring(tab + 1));
                if (from.StartsWith("re:"))
                    patterns.Add((new Regex("^(?:" + from.Substring(3) + ")$", RegexOptions.Singleline | RegexOptions.CultureInvariant), to));
                else if (from.StartsWith("sub:"))
                    substrings.Add((from.Substring(4), to));
                else
                    exact[Normalize(from)] = to;
            }
            Debug.Log($"[JapaneseLocalization] {exact.Count} exact, {patterns.Count} regex, {substrings.Count} substring entries");
        }

        static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t");
        // Upstream strings often carry stray spaces, \r or zero-width spaces.
        static string Normalize(string s) => s.Replace("\r", "").Replace("​", "").Trim();

        public string Translate(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            if (cache.TryGetValue(text, out string cached))
                return cached;
            string key = Normalize(text);
            string result = null;
            if (exact.TryGetValue(key, out string hit))
                result = hit;
            else
            {
                foreach (var (rx, to) in patterns)
                {
                    if (rx.IsMatch(key))
                    {
                        result = rx.Replace(key, to);
                        break;
                    }
                }
            }
            string s = result ?? text;
            foreach (var (from, to) in substrings)
                if (s.Contains(from))
                    s = s.Replace(from, to);
            if (cache.Count > 20000)
                cache.Clear();
            cache[text] = s;
            return s;
        }

        // ITextPreprocessor: called by TMP whenever it parses `.text`.
        public string PreprocessText(string text) => Translate(text);

        // ---- attaching ----

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Attach(t);
        }

        // Texts created after the scene loaded (popups, list entries, dropdown items) show up here.
        void OnTextChanged(Object obj)
        {
            if (obj is TMP_Text t && !ReferenceEquals(t.textPreprocessor, this))
                pending.Add(t);
        }

        void LateUpdate()
        {
            if (pending.Count == 0)
                return;
            var batch = new List<TMP_Text>(pending);
            pending.Clear();
            foreach (TMP_Text t in batch)
                Attach(t);
        }

        void Attach(TMP_Text t)
        {
            if (t == null || ReferenceEquals(t.textPreprocessor, this))
                return;
            // Leave what the user types alone (and anything else that already has a preprocessor).
            if (t.textPreprocessor != null || t.GetComponentInParent<TMP_InputField>(true) != null)
                return;
            t.textPreprocessor = this;
            if (Translate(t.text) != t.text)
                t.ForceMeshUpdate(true, true);
        }
    }
}

// Screen HUD for a practice run (port of drawHud / showResult in ffxiv-sim):
// boss cast bar, hint notes, miss banners, raid-wide flash and the end-of-run result.
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ffxivsim.Practice
{
    public sealed class PracticeHud
    {
        readonly RectTransform root;
        readonly RectTransform castRoot;
        readonly TextMeshProUGUI castName;
        readonly RectTransform castFill;
        readonly RectTransform notesRoot;
        readonly List<TextMeshProUGUI> notes = new List<TextMeshProUGUI>();
        readonly RectTransform bannersRoot;
        readonly List<TextMeshProUGUI> banners = new List<TextMeshProUGUI>();
        readonly Image flash;
        readonly RectTransform result;
        readonly TextMeshProUGUI resultTitle, resultBody;

        public PracticeHud(Transform canvas)
        {
            root = UiKit.Rect("PracticeHud", canvas).Stretch();

            flash = UiKit.Img("RaidwideFlash", root, new Color(1f, 0.2f, 0.33f, 0f));
            flash.rectTransform.Stretch();
            flash.raycastTarget = false;

            // cast bar: top centre, under the menu bar
            castRoot = UiKit.Rect("CastBar", root).Place(0.5f, 1f, new Vector2(0, -92), new Vector2(440, 46));
            castName = UiKit.Text("Name", castRoot, "", 24, Color.white, TextAlignmentOptions.Bottom);
            castName.rectTransform.Place(0.5f, 1f, Vector2.zero, new Vector2(600, 30));
            castName.outlineWidth = 0.2f;
            castName.outlineColor = new Color32(0, 0, 0, 255);
            var bg = UiKit.Img("Back", castRoot, new Color(0, 0, 0, 0.65f));
            bg.rectTransform.Place(0.5f, 0f, new Vector2(0, 2), new Vector2(444, 14));
            bg.raycastTarget = false;
            var fill = UiKit.Img("Fill", bg.transform, new Color32(255, 179, 71, 255));
            fill.raycastTarget = false;
            castFill = fill.rectTransform;
            castFill.anchorMin = new Vector2(0, 0);
            castFill.anchorMax = new Vector2(0, 1);
            castFill.offsetMin = new Vector2(2, 2);
            castFill.offsetMax = new Vector2(-2, -2);
            castRoot.gameObject.SetActive(false);

            // notes: stacked under the cast bar
            notesRoot = UiKit.Rect("Notes", root).Place(0.5f, 1f, new Vector2(0, -146), new Vector2(900, 300));
            var v = notesRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 6;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = v.childForceExpandHeight = false;

            // miss banners: above the hotbars
            bannersRoot = UiKit.Rect("Banners", root).Place(0.5f, 0f, new Vector2(0, 230), new Vector2(900, 140));
            var vb = bannersRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            vb.spacing = 6;
            vb.childAlignment = TextAnchor.LowerCenter;
            vb.childControlWidth = vb.childControlHeight = true;
            vb.childForceExpandWidth = vb.childForceExpandHeight = false;

            // result
            var box = UiKit.Img("Result", root, new Color32(16, 12, 24, 235));
            box.gameObject.AddComponent<Outline>().effectColor = UiKit.Border;
            result = box.rectTransform.Place(0.5f, 0.5f, new Vector2(0, 80), new Vector2(520, 200));
            resultTitle = UiKit.Text("Title", result, "", 38, UiKit.Accent, TextAlignmentOptions.Center);
            resultTitle.rectTransform.Place(0.5f, 1f, new Vector2(0, -18), new Vector2(500, 50));
            resultBody = UiKit.Text("Body", result, "", 21, UiKit.TextCol, TextAlignmentOptions.Top);
            resultBody.rectTransform.Place(0.5f, 1f, new Vector2(0, -78), new Vector2(500, 110));
            resultBody.textWrappingMode = TextWrappingModes.Normal;
            result.gameObject.SetActive(false);
        }

        public void Hide()
        {
            castRoot.gameObject.SetActive(false);
            foreach (var n in notes) n.transform.parent.gameObject.SetActive(false);
            foreach (var b in banners) b.transform.parent.gameObject.SetActive(false);
            flash.color = new Color(1f, 0.2f, 0.33f, 0f);
            result.gameObject.SetActive(false);
        }

        public void Update(Sim sim)
        {
            // cast bar (latest cast that is still running)
            CastInfo cast = null;
            for (int i = sim.casts.Count - 1; i >= 0; i--)
            {
                var c = sim.casts[i];
                if (sim.t >= c.start && sim.t <= c.end + 0.3f) { cast = c; break; }
            }
            castRoot.gameObject.SetActive(cast != null);
            if (cast != null)
            {
                float k = Mathf.Clamp01((sim.t - cast.start) / Mathf.Max(0.01f, cast.end - cast.start));
                if (castName.text != cast.name) castName.text = cast.name;
                castFill.anchorMax = new Vector2(k, 1);
            }

            // notes
            var shown = sim.notes.Where(n => sim.t >= n.from).ToList();
            Fill(notes, notesRoot, shown.Count, 21, new Color32(10, 8, 18, 215));
            for (int i = 0; i < shown.Count; i++)
                Set(notes[i], shown[i].text, PracticeRenderer.Col(shown[i].color ?? "#ffe08a"));

            // miss banners (last 3 within 2.5 s)
            var recent = sim.banners.Where(b => sim.t - b.t < 2.5f).Skip(System.Math.Max(0, sim.banners.Count(b => sim.t - b.t < 2.5f) - 3)).ToList();
            Fill(banners, bannersRoot, recent.Count, 24, new Color32(120, 10, 20, 225));
            for (int i = 0; i < recent.Count; i++)
                Set(banners[i], "× " + recent[i].msg, Color.white);

            // raid-wide flash
            float ft = sim.t - sim.raidFlash;
            flash.color = new Color(1f, 0.2f, 0.33f, ft < 0.35f ? (0.35f - ft) * 0.6f : 0f);
        }

        public void ShowResult(Sim sim)
        {
            Actor me = sim.Player;
            int botFails = sim.actors.Where(a => !a.isPlayer).Sum(a => a.fails);
            resultTitle.text = me.fails == 0 ? "ノーミス！" : "終了";
            resultBody.text = $"あなた ({me.role}) のミス: <b>{me.fails}</b> 回"
                + (botFails > 0 ? $"\n<color=#afa5c3>ほかのメンバー起因のミス: {botFails} 回</color>" : "")
                + $"\n<color=#afa5c3>{PracticeRunner.RetryKeyLabel} でもう一度</color>";
            result.gameObject.SetActive(true);
        }

        public void HideResult() => result.gameObject.SetActive(false);

        static void Set(TextMeshProUGUI t, string text, Color color)
        {
            var box = t.transform.parent.gameObject;
            if (!box.activeSelf) box.SetActive(true);
            if (t.text != text) t.text = text;
            t.color = color;
        }

        static void Fill(List<TextMeshProUGUI> pool, RectTransform parent, int count, float size, Color bg)
        {
            while (pool.Count < count)
                pool.Add(UiKit.Pill("Pill", parent, size, bg));
            for (int i = count; i < pool.Count; i++)
            {
                var box = pool[i].transform.parent.gameObject;
                if (box.activeSelf) box.SetActive(false);
            }
        }
    }
}

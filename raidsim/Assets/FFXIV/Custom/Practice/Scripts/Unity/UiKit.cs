// Minimal runtime uGUI builder (no prefabs, so nothing upstream is touched).
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ffxivsim.Practice
{
    public static class UiKit
    {
        public static readonly Color PanelBg = new Color32(16, 12, 24, 215);
        public static readonly Color Border = new Color32(200, 170, 110, 255);
        public static readonly Color Field = new Color32(38, 32, 50, 255);
        public static readonly Color FieldHi = new Color32(70, 58, 92, 255);
        public static readonly Color TextCol = new Color32(240, 232, 255, 255);
        public static readonly Color Muted = new Color32(175, 165, 195, 255);
        public static readonly Color Accent = new Color32(255, 196, 92, 255);

        public static int UiLayer => LayerMask.NameToLayer("UI") >= 0 ? LayerMask.NameToLayer("UI") : 5;

        public static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }

        public static Canvas MakeCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Anchor at (ax, ay) (0..1) with the pivot there too, at offset pos, size.</summary>
        public static RectTransform Place(this RectTransform rt, float ax, float ay, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(ax, ay);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        public static Image Img(string name, Transform parent, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.textPreprocessor = IdentityPreprocessor.Instance;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        public static Button Button(string name, Transform parent, string label, UnityAction onClick, float size = 18)
        {
            var bg = Img(name, parent, Field);
            var outline = bg.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Border.r, Border.g, Border.b, 0.6f);
            var b = bg.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.5f, 1.4f, 1.6f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            b.colors = colors;
            b.targetGraphic = bg;
            var t = Text("Label", bg.transform, label, size, TextCol, TextAlignmentOptions.Center);
            t.rectTransform.Stretch();
            b.onClick.AddListener(onClick);
            return b;
        }

        public static Toggle Toggle(string name, Transform parent, string label, bool value, UnityAction<bool> onChange, float size = 17)
        {
            var root = Rect(name, parent);
            var tg = root.gameObject.AddComponent<Toggle>();
            var box = Img("Box", root, Field);
            box.rectTransform.Place(0, 0.5f, new Vector2(2, 0), new Vector2(20, 20));
            box.gameObject.AddComponent<Outline>().effectColor = new Color(Border.r, Border.g, Border.b, 0.7f);
            var check = Img("Check", box.transform, Accent);
            check.rectTransform.Stretch(4, 4, 4, 4);
            var t = Text("Label", root, label, size, TextCol);
            t.rectTransform.Stretch(30, 0, 0, 0);
            tg.targetGraphic = box;
            tg.graphic = check;
            tg.isOn = value;
            tg.onValueChanged.AddListener(onChange);
            return tg;
        }

        /// <summary>A TMP_Dropdown styled like the panel. Long lists scroll.</summary>
        public static TMP_Dropdown Dropdown(string name, Transform parent, List<string> options, int value, UnityAction<int> onChange, float size = 17, float listHeight = 420)
        {
            var go = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources());
            go.name = name;
            go.transform.SetParent(parent, false);
            var dd = go.GetComponent<TMP_Dropdown>();
            foreach (var img in go.GetComponentsInChildren<Image>(true))
                img.color = Field;
            ((Image)dd.targetGraphic).color = Field;
            go.AddComponent<Outline>().effectColor = new Color(Border.r, Border.g, Border.b, 0.6f);
            foreach (var t in go.GetComponentsInChildren<TMP_Text>(true))
            {
                t.textPreprocessor = IdentityPreprocessor.Instance;
                t.color = TextCol;
                t.fontSize = size;
            }
            // Ellipsis drops the whole line when the box is shorter than the JP fallback's line
            // height, so give the caption the full height of the field.
            dd.captionText.textWrappingMode = TextWrappingModes.NoWrap;
            dd.captionText.overflowMode = TextOverflowModes.Ellipsis;
            dd.captionText.rectTransform.offsetMin = new Vector2(10, 0);
            dd.captionText.rectTransform.offsetMax = new Vector2(-28, 0);
            // the default arrow has no sprite (a solid box): draw a text arrow instead
            Transform arrow = go.transform.Find("Arrow");
            if (arrow != null && arrow.TryGetComponent(out Image arrowImg))
            {
                arrowImg.color = Color.clear;
                var at = Text("Glyph", arrow, "▼", size * 0.8f, UiKit.Muted, TextAlignmentOptions.Center);
                at.rectTransform.Stretch();
            }
            // List template: taller rows, highlight colour, scrolls when long.
            RectTransform template = dd.template;
            template.sizeDelta = new Vector2(0, listHeight);
            template.GetComponent<Image>().color = new Color32(22, 18, 32, 250);
            var item = template.GetComponentInChildren<Toggle>(true);
            var itemRt = (RectTransform)item.transform;
            itemRt.sizeDelta = new Vector2(itemRt.sizeDelta.x, size + 12);
            var content = (RectTransform)itemRt.parent;
            content.sizeDelta = new Vector2(content.sizeDelta.x, size + 14);
            var itemBg = item.targetGraphic as Image;
            if (itemBg != null) itemBg.color = Field;
            var cb = item.colors;
            cb.highlightedColor = new Color(1.6f, 1.5f, 1.8f);
            cb.selectedColor = new Color(1.3f, 1.25f, 1.4f);
            item.colors = cb;
            if (item.graphic is Image chk) chk.color = Accent;
            var sr = template.GetComponent<ScrollRect>();
            if (sr != null) sr.scrollSensitivity = 30;
            dd.ClearOptions();
            dd.AddOptions(options);
            dd.SetValueWithoutNotify(Mathf.Clamp(value, 0, Mathf.Max(0, options.Count - 1)));
            dd.RefreshShownValue();
            dd.onValueChanged.AddListener(onChange);
            SetLayer(go.transform, UiLayer);
            return dd;
        }

        /// <summary>Dark box with a coloured text that sizes itself to the text.</summary>
        public static TextMeshProUGUI Pill(string name, Transform parent, float size, Color bg)
        {
            var img = Img(name, parent, bg);
            var h = img.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(12, 12, 4, 4);
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var f = img.gameObject.AddComponent<ContentSizeFitter>();
            f.horizontalFit = f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var t = Text("Text", img.transform, "", size, TextCol, TextAlignmentOptions.Center);
            return t;
        }
    }
}

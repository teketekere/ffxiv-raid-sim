// Draws a Sim onto the 3D arena floor (port of the drawing parts of ffxiv-sim src/render.ts):
// AoE telegraphs, hit flashes, decorations (glowing halves, hand icons, labels), tethers, orbs,
// field markers, the player's hint and status badges above heads.
using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace ffxivsim.Practice
{
    public sealed class PracticeRenderer : MonoBehaviour
    {
        static readonly Dictionary<string, (string text, string color)> Badges = new Dictionary<string, (string, string)>
        {
            ["rtn"] = ("頭割り", "#c58bff"),
            ["stack"] = ("頭割り", "#ffd65a"),
            ["cone2"] = ("扇ペア", "#7fc8ff"),
            ["cone4"] = ("扇4人", "#7fc8ff"),
            ["prox"] = ("距離減衰", "#9fe6ff"),
            ["pyretic"] = ("焔の枷", "#ff6a4a"),
            ["vuln"] = ("被ダメ↑", "#d08bff"),
            ["hunt"] = ("追跡①", "#ff5d8f"),
            ["hunt2"] = ("追跡②", "#ff9dbb"),
            ["line"] = ("直線頭割り", "#ffd65a"),
            ["conemark"] = ("扇", "#7fc8ff"),
            ["antikb"] = ("KB無効", "#7dff9a"),
            ["freezing"] = ("止まると凍結", "#9fe6ff"),
            ["tb"] = ("強攻撃", "#ff6a6a"),
            ["smite"] = ("闇の一撃", "#ff8de6"),
            ["wings"] = ("導きの翼", "#ffb26b"),
            ["blight2"] = ("4人頭割り", "#ffd65a"),
            ["blight4"] = ("ペア頭割り", "#ffd65a"),
            ["gcPuddle"] = ("設置", "#ff9a5a"),
            ["gcSpread"] = ("散開", "#ff9de0"),
        };

        /// <summary>Field markers already shown by raidsim itself (Waymark_A ...): not drawn again.</summary>
        public readonly HashSet<string> skipWaymarks = new HashSet<string>();

        Func<Vec, Vector3> toWorld;
        Material baseMat;
        MeshBuf floorBuf, aoeBuf, topBuf;
        readonly List<TextMeshPro> labels = new List<TextMeshPro>();
        int labelsUsed;
        readonly List<(GameObject go, Material mat)> orbs = new List<(GameObject, Material)>();
        int orbsUsed;

        public void Init(Func<Vec, Vector3> toWorld)
        {
            this.toWorld = toWorld;
            baseMat = new Material(Shader.Find("Sprites/Default")) { name = "ffxivsim practice telegraph" };
            floorBuf = Layer("Floor", 0.03f, 1);
            aoeBuf = Layer("AoE", 0.05f, 2);
            topBuf = Layer("Top", 0.07f, 3);
        }

        MeshBuf Layer(string name, float height, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var buf = new MeshBuf("ffxivsim " + name) { toWorld = toWorld, height = height };
            go.AddComponent<MeshFilter>().sharedMesh = buf.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(baseMat) { renderQueue = 3000 + order };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return buf;
        }

        public void Clear()
        {
            foreach (var b in new[] { floorBuf, aoeBuf, topBuf })
            {
                b.Clear();
                b.Apply();
            }
            foreach (var l in labels) l.gameObject.SetActive(false);
            foreach (var o in orbs) o.go.SetActive(false);
        }

        public void Draw(Sim sim, bool hint, Camera cam)
        {
            labelsUsed = 0;
            orbsUsed = 0;
            foreach (var b in new[] { floorBuf, aoeBuf, topBuf })
            {
                b.Clear();
                if (sim.arena.circle) { b.clipHw = b.clipHh = sim.arena.r; }
                else { b.clipHw = sim.arena.hw; b.clipHh = sim.arena.hh; }
            }
            Quaternion bill = cam != null ? cam.transform.rotation : Quaternion.identity;

            // ---- arena: dark base so the telegraphs read like the browser version ----
            Color32 arenaBase = Col(sim.arenaStyle == "adds" ? "rgba(10,22,38,0.62)" : "rgba(14,10,24,0.62)");
            if (sim.arena.circle)
                floorBuf.Disc(G.Zero, sim.arena.r, arenaBase, 72, false);
            else
            {
                float hw = sim.arena.hw, hh = sim.arena.hh;
                floorBuf.Quad(G.V(-hw, -hh), G.V(hw, -hh), G.V(hw, hh), G.V(-hw, hh), arenaBase, false);
                Color32 edge = Col("rgba(200,180,255,0.45)");
                floorBuf.Line(G.V(-hw, -hh), G.V(hw, -hh), 0.12f, edge, false);
                floorBuf.Line(G.V(hw, -hh), G.V(hw, hh), 0.12f, edge, false);
                floorBuf.Line(G.V(hw, hh), G.V(-hw, hh), 0.12f, edge, false);
                floorBuf.Line(G.V(-hw, hh), G.V(-hw, -hh), 0.12f, edge, false);
            }

            // ---- arena edge ----
            if (sim.arena.circle)
            {
                floorBuf.Ring(G.Zero, sim.arena.r, sim.arena.r + 12, Col("rgba(0,0,0,0.72)"), 72, false);
                floorBuf.Ring(G.Zero, sim.arena.r - 0.06f, sim.arena.r + 0.06f, Col("rgba(160,220,255,0.8)"), 72, false);
            }

            // ---- field markers ----
            foreach (var w in sim.waymarks)
            {
                if (skipWaymarks.Contains(w.label)) continue;
                Color32 c = Col(w.color, 0.85f);
                Color32 f = Col(w.color, 0.2f);
                const float r = 0.9f;
                if (w.square)
                {
                    floorBuf.Quad(w.pos + G.V(-r, -r), w.pos + G.V(r, -r), w.pos + G.V(r, r), w.pos + G.V(-r, r), f, false);
                    var sq = Shape.Rect(w.pos + G.V(0, r), 0, 2 * r, 2 * r);
                    floorBuf.StrokeShape(sq, c, 0.1f);
                }
                else
                {
                    floorBuf.Disc(w.pos, r * 1.1f, f, 32, false);
                    floorBuf.Ring(w.pos, r * 1.1f - 0.05f, r * 1.1f + 0.05f, c, 32, false);
                }
                Label(w.pos, 0.35f, w.label, w.color, 4.5f, bill);
            }

            // ---- decorations (no hit check) ----
            foreach (var d in sim.decor)
            {
                if (sim.t < d.from) continue;
                if (d.shape != null)
                {
                    Shape s = d.shape();
                    floorBuf.FillShape(s, Col(d.fill ?? "rgba(255,255,255,0.08)"));
                    if (d.stroke != null) floorBuf.StrokeShape(s, Col(d.stroke), 0.1f);
                }
                Vec? tp = d.textPos?.Invoke();
                if (d.icon == "hand" && tp.HasValue) Hand(tp.Value);
                if (d.text != null && tp.HasValue) Label(tp.Value, 1.2f, d.text(), d.textColor ?? "#f3e9ff", 4f, bill);
            }

            // ---- outer voids (portals) ----
            for (int i = 0; i < sim.portals.Count; i++)
                Void(sim.PortalPos(i), 1.4f, "#7b4dff", true, sim.t);

            // ---- AoEs ----
            foreach (var a in sim.aoes)
            {
                if (a.hidden || sim.t < a.showAt) continue;
                Shape s = a.shapeFn();
                float remain = a.resolveAt - sim.t;
                float urgent = remain < 0.6f ? 0.18f : 0;
                switch (a.style)
                {
                    case AoEStyle.Danger:
                    case AoEStyle.Bait:
                        aoeBuf.FillShape(s, Rgba(255, 118, 48, 0.26f + urgent));
                        aoeBuf.StrokeShape(s, Rgba(255, 170, 90, 0.95f), 0.12f);
                        break;
                    case AoEStyle.Stack:
                        aoeBuf.FillShape(s, Rgba(255, 214, 90, 0.2f + urgent));
                        aoeBuf.StrokeShape(s, Rgba(255, 230, 140, 0.95f), 0.12f);
                        break;
                    case AoEStyle.Spread:
                        aoeBuf.FillShape(s, Rgba(255, 120, 210, 0.14f + urgent));
                        aoeBuf.StrokeShape(s, Rgba(255, 160, 230, 0.9f), 0.12f);
                        break;
                    case AoEStyle.Tower:
                        aoeBuf.FillShape(s, Rgba(110, 200, 255, 0.22f + urgent));
                        aoeBuf.StrokeShape(s, Rgba(160, 225, 255, 1f), 0.18f);
                        break;
                }
            }
            foreach (var f in sim.flashes)
            {
                float k = 1 - (sim.t - f.t0) / f.dur;
                aoeBuf.FillShape(f.shape, Col(f.color, Mathf.Max(0, k) * 0.55f));
            }

            // ---- tethers ----
            foreach (var t in sim.tethers)
            {
                if (sim.t < t.from) continue;
                Vec a = t.a(), b = t.b();
                Color32 c = Col(t.color, 0.85f);
                if (t.dashed) topBuf.DashedLine(a, b, 0.15f, 0.5f, c);
                else topBuf.Line(a, b, 0.15f, c, false);
                if (t.arrow)
                {
                    Vec m = G.Lerp(a, b, 0.62f);
                    float ang = G.AngleOf(b - a);
                    topBuf.Tri(m + G.Polar(ang, 0.8f), m + G.Polar(ang + 143, 0.8f), m + G.Polar(ang - 143, 0.8f), c, false);
                }
                if (t.icon != null)
                {
                    // shape icon near the arrow head (where it goes off); lines into the boss stop short of it
                    Vec ip = G.Lerp(a, b, b.Len < 0.5f ? 0.72f : 0.85f);
                    Color32 ic = Col("#e7d4ff");
                    topBuf.Disc(ip, 1.3f, Col("#1a1024"), 28, false);
                    if (t.icon == "●") topBuf.Disc(ip, 0.8f, ic, 28, false);
                    else
                    {
                        topBuf.Ring(ip, 0.65f, 0.9f, ic, 28, false);
                        topBuf.Ring(ip, 0.2f, 0.4f, ic, 16, false);
                    }
                }
            }

            // ---- objects ----
            foreach (var o in sim.objs)
            {
                if (sim.t < o.from) continue;
                Vec p = o.pos();
                bool glow = o.glow == null || o.glow();
                if (o.kind == "orb")
                {
                    Orb(p, o.size * 0.3f, o.color ?? "#ffffff", glow ? 0.75f : 0.25f);
                    if (glow) topBuf.Disc(p, o.size * 0.6f, Col(o.color ?? "#ffffff", 0.35f), 32, false);
                }
                else if (o.kind == "void" || o.kind == "chaser")
                {
                    bool g = o.glow != null && o.glow();
                    Void(p, o.size * (g ? 1.7f : 1f), o.color ?? "#7b4dff", g, sim.t);
                }
                else
                {
                    floorBuf.Disc(p, o.size, Col(o.color ?? "#7b4dff", glow ? 0.8f : 0.5f), 32, false);
                    if (!string.IsNullOrEmpty(o.label)) Label(p, 1.5f, o.label, "#d9c7ff", 3.5f, bill);
                }
            }

            // ---- hint (own spot) ----
            Actor me = sim.Player;
            if (hint)
            {
                Vec? p = me.PlanPos();
                if (p.HasValue)
                {
                    Color32 g = Rgba(125, 255, 154, 0.85f);
                    topBuf.DashedLine(me.pos, p.Value, 0.09f, 0.4f, g);
                    topBuf.Ring(p.Value, 0.72f, 0.86f, g, 40, false);
                    // a marker above the spot, so it can be found when the floor is crowded or far away
                    if (G.Dist(me.pos, p.Value) > 0.6f)
                        Label(p.Value, 2.4f + 0.15f * Mathf.Sin(sim.t * 5f), "▼", "#7dff9a", 6f, bill);
                }
            }

            // ---- where the player missed (until the run ends) ----
            foreach (var (fp, ft) in sim.playerFailSpots)
            {
                float age = sim.t - ft;
                Color32 xc = Rgba(255, 70, 70, age < 4 ? 0.95f : 0.5f);
                const float s = 0.55f;
                topBuf.Line(fp + G.V(-s, -s), fp + G.V(s, s), 0.16f, xc, false);
                topBuf.Line(fp + G.V(-s, s), fp + G.V(s, -s), 0.16f, xc, false);
                topBuf.Ring(fp, 0.85f, 0.97f, xc, 28, false);
            }

            // ---- actors: fail flash and status badges ----
            foreach (var a in sim.actors)
            {
                if (sim.t - a.failFlash < 0.8f)
                    topBuf.Disc(a.pos, 1.6f, Rgba(255, 40, 40, 0.5f), 32, false);
                int row = 0;
                foreach (var kv in a.markers)
                {
                    if (kv.Value <= sim.t || !Badges.TryGetValue(kv.Key, out var bd)) continue;
                    Label(a.pos, 3.0f + row * 0.42f, bd.text, bd.color, 3.2f, bill);
                    row++;
                }
            }

            floorBuf.Apply();
            aoeBuf.Apply();
            topBuf.Apply();
            for (int i = labelsUsed; i < labels.Count; i++) if (labels[i].gameObject.activeSelf) labels[i].gameObject.SetActive(false);
            for (int i = orbsUsed; i < orbs.Count; i++) if (orbs[i].go.activeSelf) orbs[i].go.SetActive(false);
        }

        /// <summary>A "void" (無): dark disc with three spinning arcs (drawn over the arena edge too).</summary>
        void Void(Vec p, float size, string color, bool glow, float t)
        {
            if (glow) topBuf.Disc(p, size * 1.35f, Col("#d8b5ff", 0.28f), 32, false);
            topBuf.Disc(p, size, Col("#120a1c", 0.95f), 32, false);
            Color32 c = Col(color);
            for (int i = 0; i < 3; i++)
            {
                float a0 = t * 3 * Mathf.Rad2Deg + i * 120;
                float r = size * (0.45f + i * 0.18f);
                Arc(p, r - 0.05f, r + 0.05f, a0, 206, c);
            }
        }

        void Arc(Vec c, float r0, float r1, float fromDeg, float spanDeg, Color32 col)
        {
            int seg = Mathf.Max(4, Mathf.CeilToInt(spanDeg / 12));
            for (int i = 0; i < seg; i++)
            {
                float a = fromDeg + spanDeg * i / seg, b = fromDeg + spanDeg * (i + 1) / seg;
                topBuf.Quad(G.Polar(a, r0, c), G.Polar(a, r1, c), G.Polar(b, r1, c), G.Polar(b, r0, c), col, false);
            }
        }

        void Hand(Vec p)
        {
            const float r = 1.1f;
            Vec c = p + G.V(0, r * 0.3f);
            Color32 line = Col("#b48cff");
            for (int i = -2; i <= 2; i++)
                topBuf.Line(p + G.V(i * r * 0.28f, 0), p + G.V(i * r * 0.34f, -r * (i == 0 ? 1.1f : 0.9f)), 0.2f, line, false);
            topBuf.Disc(c, r * 0.7f, Col("#1a1020"), 24, false);
            topBuf.Ring(c, r * 0.7f - 0.06f, r * 0.7f + 0.06f, line, 24, false);
        }

        void Label(Vec p, float height, string text, string color, float size, Quaternion rot)
        {
            TextMeshPro t;
            if (labelsUsed < labels.Count) t = labels[labelsUsed];
            else
            {
                var go = new GameObject("Label");
                go.transform.SetParent(transform, false);
                t = go.AddComponent<TextMeshPro>();
                t.textPreprocessor = IdentityPreprocessor.Instance; // keep the localizer away from these
                t.alignment = TextAlignmentOptions.Center;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.rectTransform.sizeDelta = new Vector2(8, 1.5f);
                t.fontStyle = FontStyles.Bold;
                t.outlineWidth = 0.25f;
                t.outlineColor = new Color32(10, 8, 18, 255);
                t.sortingOrder = 10;
                labels.Add(t);
            }
            labelsUsed++;
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            t.transform.position = toWorld(p) + Vector3.up * height;
            t.transform.rotation = rot;
            t.fontSize = size;
            if (t.text != text) t.text = text;
            t.color = Col(color);
        }

        void Orb(Vec p, float radius, string color, float alpha)
        {
            (GameObject go, Material mat) o;
            if (orbsUsed < orbs.Count) o = orbs[orbsUsed];
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Orb";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                var mat = new Material(baseMat) { renderQueue = 3010 };
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                o = (go, mat);
                orbs.Add(o);
            }
            orbsUsed++;
            if (!o.go.activeSelf) o.go.SetActive(true);
            o.go.transform.position = toWorld(p) + Vector3.up * 1.2f;
            o.go.transform.localScale = Vector3.one * radius * 2;
            o.mat.color = Col(color, alpha);
        }

        // ---- colours ----

        static readonly Dictionary<string, Color32> colCache = new Dictionary<string, Color32>();

        public static Color32 Rgba(int r, int g, int b, float a) => new Color32((byte)r, (byte)g, (byte)b, (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255), 0, 255));

        /// <summary>CSS colour (#rgb, #rrggbb, #rrggbbaa, rgba(...)) with an extra alpha multiplier.</summary>
        public static Color32 Col(string css, float alphaMul = 1f)
        {
            if (!colCache.TryGetValue(css, out Color32 c))
            {
                c = new Color32(255, 255, 255, 255);
                string s = css.Trim();
                if (s.StartsWith("rgb"))
                {
                    int open = s.IndexOf('('), close = s.IndexOf(')');
                    string[] parts = s.Substring(open + 1, close - open - 1).Split(',');
                    float P(int i) => float.Parse(parts[i].Trim(), CultureInfo.InvariantCulture);
                    c = new Color32((byte)P(0), (byte)P(1), (byte)P(2), (byte)(parts.Length > 3 ? Mathf.RoundToInt(P(3) * 255) : 255));
                }
                else if (ColorUtility.TryParseHtmlString(s, out Color parsed))
                    c = parsed;
                colCache[css] = c;
            }
            if (alphaMul != 1f) c.a = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * alphaMul), 0, 255);
            return c;
        }
    }

    /// <summary>Marks a TMP text as "already handled" so the Japanese localizer does not touch it.</summary>
    public sealed class IdentityPreprocessor : ITextPreprocessor
    {
        public static readonly IdentityPreprocessor Instance = new IdentityPreprocessor();
        public string PreprocessText(string text) => text;
    }
}

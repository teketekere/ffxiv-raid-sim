// Small dynamic-mesh helper: shapes in sim coordinates are tessellated, clipped to a rectangle
// (the arena) and written as coloured triangles lying on the floor.
using System.Collections.Generic;
using UnityEngine;

namespace ffxivsim.Practice
{
    public sealed class MeshBuf
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Color32> cols = new List<Color32>();
        readonly List<int> tris = new List<int>();
        public readonly Mesh mesh;
        public System.Func<Vec, Vector3> toWorld;
        public float height;
        /// <summary>Clip rectangle in sim coordinates (half extents); infinite when &lt;= 0.</summary>
        public float clipHw, clipHh;

        public MeshBuf(string name)
        {
            mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
        }

        public void Clear()
        {
            verts.Clear();
            cols.Clear();
            tris.Clear();
        }

        public void Apply()
        {
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        // ---- triangles with clipping ----

        static readonly List<Vec> polyA = new List<Vec>(16), polyB = new List<Vec>(16);

        public void Tri(Vec a, Vec b, Vec c, Color32 col, bool clip = true)
        {
            if (!clip || clipHw <= 0)
            {
                Emit(a, b, c, col);
                return;
            }
            // Sutherland-Hodgman against the four sides of the clip rectangle.
            polyA.Clear();
            polyA.Add(a); polyA.Add(b); polyA.Add(c);
            ClipAxis(polyA, polyB, 0, -clipHw, true);
            ClipAxis(polyB, polyA, 0, clipHw, false);
            ClipAxis(polyA, polyB, 1, -clipHh, true);
            ClipAxis(polyB, polyA, 1, clipHh, false);
            for (int i = 1; i + 1 < polyA.Count; i++)
                Emit(polyA[0], polyA[i], polyA[i + 1], col);
        }

        static float Comp(Vec v, int axis) => axis == 0 ? v.x : v.y;

        static void ClipAxis(List<Vec> src, List<Vec> dst, int axis, float limit, bool keepGreater)
        {
            dst.Clear();
            int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                Vec cur = src[i], nxt = src[(i + 1) % n];
                float cv = Comp(cur, axis), nv = Comp(nxt, axis);
                bool cin = keepGreater ? cv >= limit : cv <= limit;
                bool nin = keepGreater ? nv >= limit : nv <= limit;
                if (cin) dst.Add(cur);
                if (cin != nin)
                {
                    float k = (limit - cv) / (nv - cv);
                    dst.Add(G.Lerp(cur, nxt, k));
                }
            }
        }

        void Emit(Vec a, Vec b, Vec c, Color32 col)
        {
            int i = verts.Count;
            verts.Add(W(a)); verts.Add(W(b)); verts.Add(W(c));
            cols.Add(col); cols.Add(col); cols.Add(col);
            // The material draws both faces (Cull Off), so winding does not matter.
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }

        Vector3 W(Vec v)
        {
            Vector3 p = toWorld(v);
            p.y += height;
            return p;
        }

        public void Quad(Vec a, Vec b, Vec c, Vec d, Color32 col, bool clip = true)
        {
            Tri(a, b, c, col, clip);
            Tri(a, c, d, col, clip);
        }

        /// <summary>Thick line segment.</summary>
        public void Line(Vec a, Vec b, float width, Color32 col, bool clip = true)
        {
            Vec d = b - a;
            float l = d.Len;
            if (l < 1e-5f) return;
            Vec n = new Vec(-d.y / l, d.x / l) * (width / 2);
            Quad(a + n, b + n, b - n, a - n, col, clip);
        }

        public void DashedLine(Vec a, Vec b, float width, float dash, Color32 col)
        {
            float l = G.Dist(a, b);
            for (float s = 0; s < l; s += dash * 2)
                Line(G.Lerp(a, b, s / l), G.Lerp(a, b, Mathf.Min(1, (s + dash) / l)), width, col, false);
        }

        public void Disc(Vec c, float r, Color32 col, int seg = 48, bool clip = true)
        {
            for (int i = 0; i < seg; i++)
                Tri(c, c + G.Polar(360f * i / seg, r), c + G.Polar(360f * (i + 1) / seg, r), col, clip);
        }

        public void Ring(Vec c, float r0, float r1, Color32 col, int seg = 64, bool clip = true)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = 360f * i / seg, a1 = 360f * (i + 1) / seg;
                Quad(c + G.Polar(a0, r0), c + G.Polar(a0, r1), c + G.Polar(a1, r1), c + G.Polar(a1, r0), col, clip);
            }
        }

        // ---- shapes ----

        public void FillShape(Shape s, Color32 fill)
        {
            switch (s.kind)
            {
                case ShapeKind.Circle: Disc(s.c, s.r, fill); break;
                case ShapeKind.Donut: Ring(s.c, s.r0, s.r1, fill, 72); break;
                case ShapeKind.Rect:
                {
                    var (a, b, c, d) = RectCorners(s);
                    Quad(a, b, c, d, fill);
                    break;
                }
                case ShapeKind.Cone:
                {
                    int seg = Mathf.Max(4, Mathf.CeilToInt(s.half * 2 / 4));
                    for (int i = 0; i < seg; i++)
                    {
                        float a0 = s.dir - s.half + s.half * 2 * i / seg;
                        float a1 = s.dir - s.half + s.half * 2 * (i + 1) / seg;
                        Tri(s.o, s.o + G.Polar(a0, s.r), s.o + G.Polar(a1, s.r), fill);
                    }
                    break;
                }
                case ShapeKind.Path:
                    for (int i = 0; i + 1 < s.pts.Length; i++) Line(s.pts[i], s.pts[i + 1], s.w, fill);
                    break;
            }
        }

        public void StrokeShape(Shape s, Color32 col, float w)
        {
            switch (s.kind)
            {
                case ShapeKind.Circle: Ring(s.c, s.r - w / 2, s.r + w / 2, col); break;
                case ShapeKind.Donut:
                    Ring(s.c, s.r0 - w / 2, s.r0 + w / 2, col);
                    if (s.r1 < 40) Ring(s.c, s.r1 - w / 2, s.r1 + w / 2, col);
                    break;
                case ShapeKind.Rect:
                {
                    var (a, b, c, d) = RectCorners(s);
                    Line(a, b, w, col); Line(b, c, w, col); Line(c, d, w, col); Line(d, a, w, col);
                    break;
                }
                case ShapeKind.Cone:
                {
                    Vec e0 = s.o + G.Polar(s.dir - s.half, s.r), e1 = s.o + G.Polar(s.dir + s.half, s.r);
                    Line(s.o, e0, w, col); Line(s.o, e1, w, col);
                    int seg = Mathf.Max(4, Mathf.CeilToInt(s.half * 2 / 4));
                    for (int i = 0; i < seg; i++)
                        Line(s.o + G.Polar(s.dir - s.half + s.half * 2 * i / seg, s.r), s.o + G.Polar(s.dir - s.half + s.half * 2 * (i + 1) / seg, s.r), w, col);
                    break;
                }
                case ShapeKind.Path:
                    break;
            }
        }

        static (Vec, Vec, Vec, Vec) RectCorners(Shape s)
        {
            Vec d = G.DirN(s.dir);
            Vec n = new Vec(-d.y, d.x) * (s.w / 2);
            Vec a = s.o + n, b = s.o + d * s.len + n, c = s.o + d * s.len - n, e = s.o - n;
            return (a, b, c, e);
        }
    }
}

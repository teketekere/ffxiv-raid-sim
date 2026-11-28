// Port of ffxiv-sim src/geom.ts (the browser practice tool).
// Coordinates: x = east (right), y = south (down), unit = yalm, arena centre = origin.
// Angles: north = 0 deg, increasing clockwise (as seen from above).
using System;
using System.Collections.Generic;

namespace ffxivsim.Practice
{
    [Serializable]
    public struct Vec
    {
        public float x, y;
        public Vec(float x, float y) { this.x = x; this.y = y; }
        public static Vec operator +(Vec a, Vec b) => new Vec(a.x + b.x, a.y + b.y);
        public static Vec operator -(Vec a, Vec b) => new Vec(a.x - b.x, a.y - b.y);
        public static Vec operator *(Vec a, float s) => new Vec(a.x * s, a.y * s);
        public float Len => (float)Math.Sqrt(x * x + y * y);
        public override string ToString() => $"({x:0.##},{y:0.##})";
    }

    public enum ShapeKind { Circle, Donut, Rect, Cone, Path }

    /// <summary>Same fields as the TS union type; only the ones of <see cref="kind"/> are used.</summary>
    public sealed class Shape
    {
        public ShapeKind kind;
        public Vec c;          // circle / donut centre
        public float r;        // circle / cone radius
        public float r0, r1;   // donut
        public Vec o;          // rect / cone origin
        public float dir;      // rect / cone direction (deg)
        public float len, w;   // rect length / width, path width
        public float half;     // cone half angle (deg)
        public Vec[] pts;      // path

        public static Shape Circle(Vec c, float r) => new Shape { kind = ShapeKind.Circle, c = c, r = r };
        public static Shape Donut(Vec c, float r0, float r1) => new Shape { kind = ShapeKind.Donut, c = c, r0 = r0, r1 = r1 };
        public static Shape Rect(Vec o, float dir, float len, float w) => new Shape { kind = ShapeKind.Rect, o = o, dir = dir, len = len, w = w };
        public static Shape Cone(Vec o, float dir, float half, float r) => new Shape { kind = ShapeKind.Cone, o = o, dir = dir, half = half, r = r };
        public static Shape Path(Vec[] pts, float w) => new Shape { kind = ShapeKind.Path, pts = pts, w = w };
    }

    public static class G
    {
        public static readonly Vec Zero = new Vec(0, 0);
        public static Vec V(float x, float y) => new Vec(x, y);
        public static float Dot(Vec a, Vec b) => a.x * b.x + a.y * b.y;
        public static float Len(Vec a) => a.Len;
        public static float Dist(Vec a, Vec b) => (a - b).Len;
        public static Vec Norm(Vec a)
        {
            float l = a.Len;
            return l < 1e-9f ? Zero : new Vec(a.x / l, a.y / l);
        }
        public static Vec Lerp(Vec a, Vec b, float t) => new Vec(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
        public static Vec Mid(Vec a, Vec b) => new Vec((a.x + b.x) / 2, (a.y + b.y) / 2);

        const float Deg = (float)(Math.PI / 180.0);

        /// <summary>North-0 clockwise angle -> unit vector.</summary>
        public static Vec DirN(float deg)
        {
            float r = deg * Deg;
            return new Vec((float)Math.Sin(r), -(float)Math.Cos(r));
        }
        public static Vec Polar(float deg, float r) => DirN(deg) * r;
        public static Vec Polar(float deg, float r, Vec c) => c + DirN(deg) * r;
        /// <summary>Angle of a vector (north 0, clockwise, 0..360).</summary>
        public static float AngleOf(Vec v)
        {
            float a = (float)(Math.Atan2(v.x, -v.y) / Deg);
            return (a + 360f) % 360f;
        }
        /// <summary>Signed difference a -> b in (-180, 180].</summary>
        public static float AngDiff(float a, float b)
        {
            float d = (((b - a) % 360f) + 360f) % 360f;
            if (d > 180f) d -= 360f;
            return d;
        }
        public static float NormDeg(float a) => ((a % 360f) + 360f) % 360f;
        public static Vec Rotate(Vec v, float deg)
        {
            float r = deg * Deg;
            float c = (float)Math.Cos(r), s = (float)Math.Sin(r);
            return new Vec(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        static float SegDist(Vec p, Vec a, Vec b)
        {
            Vec ab = b - a;
            float l2 = Dot(ab, ab);
            if (l2 < 1e-12f) return Dist(p, a);
            float t = Math.Max(0, Math.Min(1, Dot(p - a, ab) / l2));
            return Dist(p, a + ab * t);
        }

        /// <summary>Is p inside s? pad > 0 widens the test (body size etc.).</summary>
        public static bool InShape(Shape s, Vec p, float pad = 0)
        {
            switch (s.kind)
            {
                case ShapeKind.Circle:
                    return Dist(s.c, p) <= s.r + pad;
                case ShapeKind.Donut:
                {
                    float d = Dist(s.c, p);
                    return d >= s.r0 - pad && d <= s.r1 + pad;
                }
                case ShapeKind.Rect:
                {
                    Vec d = DirN(s.dir);
                    Vec lp = p - s.o;
                    float along = Dot(lp, d);
                    float perp = lp.x * -d.y + lp.y * d.x;
                    return along >= -pad && along <= s.len + pad && Math.Abs(perp) <= s.w / 2 + pad;
                }
                case ShapeKind.Cone:
                {
                    float r = Dist(s.o, p);
                    if (r > s.r + pad) return false;
                    if (r < 1e-6f) return true;
                    float a = AngleOf(p - s.o);
                    float diff = Math.Abs(AngDiff(s.dir, a));
                    float padDeg = r > 0 ? (float)(Math.Asin(Math.Min(1, pad / r)) / Deg) : 0;
                    return diff <= s.half + padDeg;
                }
                case ShapeKind.Path:
                    for (int i = 0; i + 1 < s.pts.Length; i++)
                        if (SegDist(p, s.pts[i], s.pts[i + 1]) <= s.w / 2 + pad) return true;
                    return false;
            }
            return false;
        }

        /// <summary>Rectangle from a towards b (extended past b by extra).</summary>
        public static Shape RectFromTo(Vec a, Vec b, float w, float extra = 0) => Shape.Rect(a, AngleOf(b - a), Dist(a, b) + extra, w);

        /// <summary>Long line through c (width w, direction dir).</summary>
        public static Shape LineThrough(Vec c, float dir, float w, float half = 26) => Shape.Rect(c - DirN(dir) * half, dir, half * 2, w);
    }

    /// <summary>Random helpers (Math.random() equivalents). Seedable so a run can be repeated.</summary>
    public static class Rng
    {
        static Random rnd = new Random();
        public static int Seed { get; private set; }
        public static void Reseed(int seed) { Seed = seed; rnd = new Random(seed); }
        public static float Value => (float)rnd.NextDouble();
        public static int Int(int n) => rnd.Next(n);
        public static T Pick<T>(IReadOnlyList<T> arr) => arr[Int(arr.Count)];
        public static T Pick<T>(params T[] arr) => arr[Int(arr.Length)];
        public static List<T> Shuffle<T>(IEnumerable<T> src)
        {
            var a = new List<T>(src);
            for (int i = a.Count - 1; i > 0; i--)
            {
                int j = Int(i + 1);
                (a[i], a[j]) = (a[j], a[i]);
            }
            return a;
        }
    }
}

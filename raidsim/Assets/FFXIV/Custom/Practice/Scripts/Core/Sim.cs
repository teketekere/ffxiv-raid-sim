// Port of ffxiv-sim src/sim.ts: a small event-driven simulation of one practice run.
// Mechanics schedule work with At(t, ...), spawn AoEs that are judged geometrically, and
// tell each party member where to stand with PlanAll(...).
// In Unity the actors' positions come from the real characters (ExternalMovement = true);
// the sim only judges hits and says where everyone should go.
using System;
using System.Collections.Generic;
using System.Linq;
using static ffxivsim.Practice.G;

namespace ffxivsim.Practice
{
    public enum Role { MT, ST, H1, H2, D1, D2, D3, D4 }

    public static class Roles
    {
        public static readonly Role[] All = { Role.MT, Role.ST, Role.H1, Role.H2, Role.D1, Role.D2, Role.D3, Role.D4 };
        public static bool IsTank(Role r) => r == Role.MT || r == Role.ST;
        public static bool IsHealer(Role r) => r == Role.H1 || r == Role.H2;
        public static bool IsDps(Role r) => r >= Role.D1;
        public static bool IsSupport(Role r) => !IsDps(r);
        public static int Idx(Role r) => (int)r;
    }

    public sealed class Knockback
    {
        public Vec from, to;
        public float t0, t1;
    }

    public sealed class Actor
    {
        public readonly Role role;
        public Vec pos;
        public bool isPlayer;
        /// <summary>Where this member should be (evaluated every frame), or null.</summary>
        public Func<Vec> plan;
        public float lastMoved = -99;
        public readonly Dictionary<string, float> markers = new Dictionary<string, float>(); // name -> end time
        public Knockback kb;
        public float failFlash = -99;
        public int fails;
        /// <summary>Set by Step when the sim itself moved the actor (knockback); the bridge copies it back.</summary>
        public bool forcedThisFrame;

        public Actor(Role role, Vec pos) { this.role = role; this.pos = pos; }
        public Vec? PlanPos() => plan == null ? (Vec?)null : plan();
    }

    public enum AoEStyle { Danger, Stack, Spread, Tower, Bait }

    public sealed class AoE
    {
        public int id;
        public Func<Shape> shapeFn;
        public float showAt, resolveAt;
        public AoEStyle style;
        public string label;
        public Action<List<Actor>, Shape> onResolve;
        public bool hidden;
        public bool done;
    }

    public sealed class Tether
    {
        public Func<Vec> a, b;
        public float from, until;
        public string color;
        public bool arrow, dashed;
        public string icon;
    }

    public sealed class Obj
    {
        public string kind; // void | orb | tower-add | bigadd | chaser
        public Func<Vec> pos;
        public float from, until, size;
        public string color, label;
        public Func<bool> glow;
    }

    public sealed class Flash
    {
        public Shape shape;
        public float t0, dur;
        public string color;
    }

    public enum LogKind { Fail, Info, Cast, PlayerFail }

    public sealed class LogEntry
    {
        public float t;
        public string msg;
        public LogKind kind;
    }

    public sealed class Arena
    {
        public bool circle;
        public float r, hw, hh;
        public static Arena Circle(float r) => new Arena { circle = true, r = r };
        public static Arena Rect(float hw, float hh) => new Arena { circle = false, hw = hw, hh = hh };
    }

    public sealed class Waymark
    {
        public string label;
        public Vec pos;
        public string color;
        public bool square;
        public Waymark(string label, Vec pos, string color, bool square) { this.label = label; this.pos = pos; this.color = color; this.square = square; }
    }

    /// <summary>Decoration without a hit check (glowing side, stored attacks, hand icons...).</summary>
    public sealed class Decor
    {
        public Func<Shape> shape;
        public float from, until;
        public string fill, stroke;
        public Func<string> text;
        public Func<Vec> textPos;
        public string textColor;
        /// <summary>"hand" = hand icon</summary>
        public string icon;
    }

    public sealed class Note
    {
        public string text;
        public float from, until;
        public string color;
    }

    public sealed class CastInfo
    {
        public string name;
        public float start, end;
    }

    public sealed class BossInfo
    {
        public Vec pos;
        public string name;
        public float r;
    }

    public sealed class Portal
    {
        public float angle, from, to, t0, t1;
    }

    public sealed class Sim
    {
        public const float MoveSpeed = 6f;
        /// <summary>Run speed of the party (y/s). The browser version uses MoveSpeed; the Unity host sets the characters' real speed.</summary>
        public float moveSpeed = MoveSpeed;
        public const float BodyR = 0.5f;
        public const float ArenaR = 20f;

        public float t;
        public readonly Role playerRole;
        public readonly List<Actor> actors;
        public List<AoE> aoes = new List<AoE>();
        public List<Tether> tethers = new List<Tether>();
        public List<Obj> objs = new List<Obj>();
        public List<Flash> flashes = new List<Flash>();
        public List<CastInfo> casts = new List<CastInfo>();
        public readonly List<LogEntry> log = new List<LogEntry>();
        public readonly List<(float t, string msg)> banners = new List<(float, string)>();
        /// <summary>Where the player stood at each of their misses (drawn on the floor until the run ends).</summary>
        public readonly List<(Vec pos, float t)> playerFailSpots = new List<(Vec, float)>();
        public float raidFlash = -99;
        public string phase = "";
        public float endTime;
        public List<Portal> portals = new List<Portal>();
        public string arenaStyle = "normal";
        public Arena arena = Arena.Circle(ArenaR);
        public BossInfo boss = new BossInfo { pos = Zero, name = "", r = 1.1f };
        public List<Waymark> waymarks = new List<Waymark>();
        public List<Decor> decor = new List<Decor>();
        public List<Note> notes = new List<Note>();
        public List<(float from, float until, Action fn)> frameHooks = new List<(float, float, Action)>();
        public Action<string> onPlayerFail;
        /// <summary>true: the player also walks to the planned spot (watch mode).</summary>
        public bool autopilot;
        /// <summary>true: positions are owned by the host (Unity); Step does not walk actors.</summary>
        public bool externalMovement;
        public float dt = 1f / 120f;

        struct Ev { public float t; public int seq; public Action fn; }
        readonly List<Ev> events = new List<Ev>();
        int seq;
        int nextId = 1;

        public Sim(Role playerRole)
        {
            this.playerRole = playerRole;
            actors = Roles.All.Select((r, i) => new Actor(r, Polar(i * 45, 4)) { isPlayer = r == playerRole }).ToList();
        }

        public Actor Player => Actor(playerRole);
        public Actor Actor(Role r) => actors[(int)r];

        // ---- scheduling ----
        public void At(float time, Action fn)
        {
            var ev = new Ev { t = time, seq = seq++, fn = fn };
            int i = events.Count;
            while (i > 0 && events[i - 1].t > time) i--;
            events.Insert(i, ev);
            if (time > endTime) endTime = time;
        }

        public void OnFrame(float from, float until, Action fn) => frameHooks.Add((from, until, fn));

        public void Cast(string name, float start, float end)
        {
            At(start, () =>
            {
                casts.Add(new CastInfo { name = name, start = start, end = end });
                log.Add(new LogEntry { t = t, msg = $"詠唱: {name}", kind = LogKind.Cast });
            });
        }

        public AoE Aoe(Func<Shape> shape, float showAt, float resolveAt, string label, AoEStyle style = AoEStyle.Danger,
            Action<List<Actor>, Shape> onResolve = null, bool hidden = false)
        {
            var a = new AoE
            {
                id = nextId++, shapeFn = shape, showAt = showAt, resolveAt = resolveAt, style = style,
                label = label, onResolve = onResolve, hidden = hidden,
            };
            float reg = Math.Min(showAt, resolveAt);
            if (reg <= t) aoes.Add(a);
            else At(reg, () => aoes.Add(a));
            At(resolveAt, () => ResolveAoE(a));
            return a;
        }

        public AoE Aoe(Shape shape, float showAt, float resolveAt, string label, AoEStyle style = AoEStyle.Danger,
            Action<List<Actor>, Shape> onResolve = null, bool hidden = false)
            => Aoe(() => shape, showAt, resolveAt, label, style, onResolve, hidden);

        void ResolveAoE(AoE a)
        {
            Shape shape = a.shapeFn();
            a.done = true;
            aoes.Remove(a);
            var hits = actors.Where(ac => InShape(shape, ac.pos, BodyR)).ToList();
            string color = a.style == AoEStyle.Stack ? "#ffd65a" : a.style == AoEStyle.Tower ? "#8fd3ff" : a.style == AoEStyle.Spread ? "#ff9de0" : "#ff7a3c";
            flashes.Add(new Flash { shape = shape, t0 = t, dur = 0.45f, color = color });
            if (a.onResolve != null) a.onResolve(hits, shape);
            else if (a.style == AoEStyle.Danger || a.style == AoEStyle.Bait)
                foreach (var h in hits) Fail(h, $"{a.label} に被弾");
        }

        public void AddTether(Tether x) => At(x.from, () => tethers.Add(x));
        public void AddObj(Obj o) => At(o.from, () => objs.Add(o));
        public void Mark(Role role, string name, float from, float until) => At(from, () => Actor(role).markers[name] = until);
        public bool HasMark(Actor a, string name) => a.markers.TryGetValue(name, out float u) && u > t;

        /// <summary>Set everyone's destination (fixed point per role).</summary>
        public void PlanAll(Func<Role, Vec?> fn)
        {
            foreach (var a in actors)
            {
                Vec? p = fn(a.role);
                a.plan = p.HasValue ? (() => p.Value) : (Func<Vec>)null;
            }
        }

        /// <summary>Set everyone's destination (evaluated every frame).</summary>
        public void PlanAllDyn(Func<Role, Actor, Func<Vec>> fn)
        {
            foreach (var a in actors) a.plan = fn(a.role, a);
        }

        public void Raidwide(string name, float time)
        {
            At(time, () =>
            {
                raidFlash = t;
                log.Add(new LogEntry { t = t, msg = $"全体攻撃: {name}", kind = LogKind.Info });
            });
        }

        public void Info(string msg) => log.Add(new LogEntry { t = t, msg = msg, kind = LogKind.Info });

        public void Fail(Actor a, string msg)
        {
            a.failFlash = t;
            a.fails++;
            if (a.isPlayer)
            {
                log.Add(new LogEntry { t = t, msg = $"あなた({a.role}): {msg}", kind = LogKind.PlayerFail });
                banners.Add((t, msg));
                playerFailSpots.Add((a.pos, t));
                onPlayerFail?.Invoke(msg);
            }
            else
                log.Add(new LogEntry { t = t, msg = $"{a.role}: {msg}", kind = LogKind.Fail });
        }

        public void KnockbackAll(float time, Vec from, float distance, string label, bool lethal = true)
        {
            At(time, () =>
            {
                foreach (var a in actors)
                {
                    if (HasMark(a, "antikb")) continue;
                    Vec d = a.pos - from;
                    Vec dir = d.Len < 0.01f ? new Vec(0, 1) : Norm(d);
                    a.kb = new Knockback { from = a.pos, to = a.pos + dir * distance, t0 = t, t1 = t + 0.4f };
                }
                At(time + 0.41f, () =>
                {
                    foreach (var a in actors)
                    {
                        if (Outside(a.pos, -0.01f))
                        {
                            if (lethal) Fail(a, $"{label} で場外に落下");
                            a.pos = Clamp(a.pos, 0.5f);
                            a.forcedThisFrame = true;
                        }
                    }
                });
            });
        }

        public Vec PortalPos(int i) => Polar(PortalAngle(i), ArenaR + 0.8f);
        public float PortalAngle(int i)
        {
            if (i >= portals.Count) return 0;
            var p = portals[i];
            if (t <= p.t0) return p.from;
            if (t >= p.t1) return p.to;
            float k = (t - p.t0) / (p.t1 - p.t0);
            float d = ((((p.to - p.from) % 360f) + 540f) % 360f) - 180f;
            return p.from + d * k;
        }

        /// <summary>Is p outside the arena (boundary pulled in by pad)?</summary>
        public bool Outside(Vec p, float pad = 0)
        {
            var A = arena;
            if (A.circle) return p.Len > A.r - pad;
            return Math.Abs(p.x) > A.hw - pad || Math.Abs(p.y) > A.hh - pad;
        }

        /// <summary>Keep p inside the arena (pad from the edge).</summary>
        public Vec Clamp(Vec p, float pad = 0)
        {
            var A = arena;
            if (A.circle)
            {
                float r = p.Len;
                return r > A.r - pad ? p * ((A.r - pad) / r) : p;
            }
            float cx = Math.Max(-(A.hw - pad), Math.Min(A.hw - pad, p.x));
            float cy = Math.Max(-(A.hh - pad), Math.Min(A.hh - pad, p.y));
            return new Vec(cx, cy);
        }

        /// <summary>Hint text shown on screen (stored attacks etc.).</summary>
        public void AddNote(string text, float from, float until, string color = null)
            => At(from, () => notes.Add(new Note { text = text, from = from, until = until, color = color }));

        public void AddDecor(Decor d) => At(d.from, () => decor.Add(d));

        // ---- one frame ----
        public void Step(float dt, Vec input)
        {
            this.dt = dt;
            t += dt;
            foreach (var a in actors)
            {
                a.forcedThisFrame = false;
                Vec before = a.pos;
                if (a.kb != null)
                {
                    float k = Math.Min(1, (t - a.kb.t0) / (a.kb.t1 - a.kb.t0));
                    a.pos = Lerp(a.kb.from, a.kb.to, k);
                    a.forcedThisFrame = true;
                    if (k >= 1) a.kb = null;
                    continue;
                }
                if (externalMovement)
                    continue;
                if (a.isPlayer && !(autopilot && input.Len == 0))
                {
                    if (input.Len > 0) a.pos = a.pos + Norm(input) * (moveSpeed * dt);
                }
                else
                {
                    Vec? target = a.PlanPos();
                    if (target.HasValue)
                    {
                        Vec d = target.Value - a.pos;
                        float l = d.Len;
                        float stepLen = moveSpeed * dt;
                        if (l > 0.02f) a.pos = l <= stepLen ? target.Value : a.pos + d * (stepLen / l);
                    }
                }
                a.pos = Clamp(a.pos, 0.5f);
                if (Dist(before, a.pos) > 1e-4f) a.lastMoved = t;
            }
            foreach (var h in frameHooks.ToArray())
                if (t >= h.from && t <= h.until) h.fn();
            while (events.Count > 0 && events[0].t <= t)
            {
                var ev = events[0];
                events.RemoveAt(0);
                ev.fn();
            }
            tethers.RemoveAll(x => x.until <= t);
            objs.RemoveAll(x => x.until <= t);
            flashes.RemoveAll(f => t - f.t0 >= f.dur);
            decor.RemoveAll(d => d.until <= t);
            notes.RemoveAll(n => n.until <= t);
            casts.RemoveAll(c => c.end + 0.3f <= t);
            frameHooks.RemoveAll(h => h.until < t);
            foreach (var a in actors)
            {
                if (a.markers.Count == 0) continue;
                foreach (var k in a.markers.Where(kv => kv.Value <= t).Select(kv => kv.Key).ToList())
                    a.markers.Remove(k);
            }
        }

        public bool Finished => t > endTime + 1.5f;
    }
}

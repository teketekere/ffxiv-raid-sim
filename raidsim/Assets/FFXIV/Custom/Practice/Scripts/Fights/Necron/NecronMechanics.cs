// Port of ffxiv-sim src/necron/mechanics.ts
// 極永遠の闇討滅戦 各ギミック
// ※ 範囲の大きさ・時間は攻略図 (game8 / wtfdig) と Lucrezia 氏の解説動画からの目測・推定です。
using System;
using System.Collections.Generic;
using System.Linq;
using static ffxivsim.Practice.G;
using static ffxivsim.Practice.Necron.S;
using static ffxivsim.Practice.Role;

namespace ffxivsim.Practice.Necron
{
    public enum Reap { In, Out }

    public sealed class FodHand
    {
        public Vec pos;
        public Func<float> dir;
    }

    public sealed class FodResult
    {
        public List<FodHand> hands = new List<FodHand>();
        /// <summary>ロールごとの担当の手</summary>
        public Dictionary<Role, Vec> own = new Dictionary<Role, Vec>();
        public float linesAt;
    }

    public static class M
    {
        // ---------------- 共通 ----------------

        /// <summary>長方形アリーナ内の安全地帯 (pref に最も近い点)</summary>
        public static Vec SafeSpotRect(IList<Shape> shapes, Vec pref, float margin = 1.2f)
        {
            Vec? best = null;
            float bestD = float.PositiveInfinity;
            for (float x = -HW + 1; x <= HW - 1; x += 0.5f)
            {
                for (float y = -HH + 1; y <= HH - 1; y += 0.5f)
                {
                    Vec p = V(x, y);
                    bool blocked = false;
                    foreach (var s in shapes)
                        if (InShape(s, p, margin)) { blocked = true; break; }
                    if (blocked) continue;
                    float d = Dist(p, pref);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = p;
                    }
                }
            }
            return best ?? pref;
        }

        /// <summary>8人を小さく固める位置 (i = 0..7)</summary>
        static Vec Huddle(Vec c, int i, float sp = 0.85f)
        {
            if (i == 0) return c;
            if (i <= 6) return Polar(60 * (i - 1), sp, c);
            return Polar(30, sp * 1.7f, c);
        }
        static int Idx(Role r) => (int)r;
        static int RandIdx(int n) => Rng.Int(n);

        static float FromBoss(Vec p) => AngleOf(p - BOSS);
        static float FromTo(Vec a, Vec b) => Dist(a, b) < 0.05f ? 180 : AngleOf(b - a);
        static Actor NearestTo(Sim sim, Vec p)
        {
            Actor best = sim.actors[0];
            foreach (var a in sim.actors)
                if (Dist(a.pos, p) < Dist(best.pos, p)) best = a;
            return best;
        }
        const float BIG = 60;

        /// <summary>長方形 (中心 x、幅 w) の縦帯</summary>
        static Shape VBand(float cx, float w) => Shape.Rect(V(cx, -HH - 4), 180, HH * 2 + 8, w);
        /// <summary>横帯 (中心 y、幅 h)</summary>
        static Shape HBand(float cy, float h) => Shape.Rect(V(-HW - 4, cy), 90, HW * 2 + 8, h);

        public static void Raidwide(Sim sim, string name, float start, float end)
        {
            sim.Cast(name, start, end);
            sim.Raidwide(name, end);
        }

        static void StackCheck(Sim sim, string label, Dictionary<Actor, int> hitsBy, float at)
        {
            sim.At(at, () =>
            {
                foreach (var a in sim.actors)
                {
                    hitsBy.TryGetValue(a, out int n);
                    if (n == 0) sim.Fail(a, $"{label}の頭割りに入っていない");
                    if (n >= 2) sim.Fail(a, $"{label}を重複して受けた");
                }
            });
        }

        /// <summary>しばらく残る床 (入るとミス)</summary>
        static void FloorHazard(Sim sim, Shape shape, float from, float until, string label)
        {
            sim.AddDecor(new Decor { shape = () => shape, from = from, until = until, fill = "rgba(40,10,60,0.45)", stroke = "rgba(160,90,255,0.5)" });
            var hit = new HashSet<Actor>();
            sim.OnFrame(from, until, () =>
            {
                foreach (var a in sim.actors)
                {
                    if (hit.Contains(a) || !InShape(shape, a.pos, 0)) continue;
                    hit.Add(a);
                    sim.Fail(a, $"{label}に入った");
                }
            });
        }

        static void HandIcon(Sim sim, Vec p, float from, float until, string text = null, string color = null)
            => sim.AddDecor(new Decor { icon = "hand", textPos = () => p, from = from, until = until, text = text == null ? null : (Func<string>)(() => text), textColor = color });

        // ---------------- 青の衝撃 (タンク強攻撃・2連続) ----------------

        const float SHOCK_HALF = 28;

        /// <summary>ヘイト1位に2連続。1発目 MT (北西の角)、2発目は ST が挑発して受ける (北東の角)。タンク以外は中央</summary>
        public static void BlueShockwave(Sim sim, float start, float end, bool noPlan = false, float gap = 3)
        {
            sim.Cast("青の衝撃", start, end);
            sim.Mark(MT, "tb", start, end + 0.1f);
            sim.Mark(ST, "tb", end, end + gap + 0.1f);
            if (!noPlan)
            {
                sim.At(start + 0.3f, () => sim.PlanAll(r =>
                {
                    if (r == MT) return SHOCK_MT;
                    if (r == ST) return SHOCK_ST;
                    return Huddle(V(0, 3), Idx(r));
                }));
            }
            ShockHit(sim, MT, start, end, "青の衝撃 (1発目)");
            ShockHit(sim, ST, end, end + gap, "青の衝撃 (2発目)");
        }

        static void ShockHit(Sim sim, Role tr, float show, float at, string label)
        {
            Actor t = sim.Actor(tr);
            sim.Aoe(() => Shape.Cone(BOSS, FromBoss(t.pos), SHOCK_HALF, BIG), show, at, label, AoEStyle.Bait, (hits, _) =>
            {
                var others = hits.Where(h => h != t).ToList();
                foreach (var h in others) sim.Fail(h, $"{label} ({tr}への扇) に巻き込まれた");
                if (others.Count > 0) sim.Fail(t, $"{label}: 扇を味方に当てた (角へ誘導)");
            });
        }

        // ---------------- 死の恐怖 (沼 → 手の直線を誘導) ----------------

        const float FOD_PUDDLE_R = 3;
        const float FOD_LINE_W = 5;

        /// <summary>沼 8 つ (上段 4 / 下段 4、ジグザグ)。mirror で左右反転</summary>
        static (Vec[] top, Vec[] bottom) FodPuddles(bool mirror)
        {
            Vec[] top = { V(-10.4f, -8.7f), V(-3.8f, -4.3f), V(3.6f, -8.7f), V(10.4f, -4.3f) };
            Vec[] bottom = { V(-10.4f, 4.3f), V(-3.8f, 8.7f), V(3.6f, 4.3f), V(10.4f, 8.7f) };
            Vec Mi(Vec v) => mirror ? V(-v.x, v.y) : v;
            Vec[] SortX(Vec[] a) => a.Select(Mi).OrderBy(p => p.x).ToArray();
            return (SortX(top), SortX(bottom));
        }

        /// <summary>沼から見た誘導方向: タンク・ヒーラー (外側の列) は東西へ真横、DPS (内側の列) は南北へ縦</summary>
        static Vec BaitDir(Vec p)
        {
            if (Math.Abs(p.x) > 7) return V(Math.Sign(p.x), 0);
            return V(0, p.y == 0 ? 1 : Math.Sign(p.y));
        }

        /// <summary>
        /// 死の恐怖: 全体攻撃 → 沼が8つ → 泥が降る (沼の中は被弾) → 手が出て一番近い人へ直線。
        /// 担当: 基本散開の上段 (MT D1 D2 ST) が上の沼4つ、下段 (H1 D3 D4 H2) が下の沼4つ、西から順に。
        /// </summary>
        public static FodResult FearOfDeath(Sim sim, float start, float end, bool coldGripNext = false, float? handsUntil = null)
        {
            sim.Cast("死の恐怖", start, end);
            sim.Raidwide("死の恐怖", end);
            var (top, bottom) = FodPuddles(Rng.Value < 0.5f);
            var res = new FodResult();
            var spot = new Dictionary<Role, Vec>();
            foreach (var r in Roles.All)
            {
                Vec p = (ROW[r] == 0 ? top : bottom)[COL[r]];
                res.own[r] = p;
                spot[r] = p + BaitDir(p) * (FOD_PUDDLE_R + 1.0f);
            }
            var puddles = top.Concat(bottom).ToArray();
            float appear = end + 0.5f;
            float mud = end + 3.5f;
            float linesAt = end + 5.5f;
            res.linesAt = linesAt;
            // 基本散開位置へ → 沼が見えたら担当の沼の外側へ
            sim.At(start + 0.4f, () => sim.PlanAll(r => V(COL_X[COL[r]], ROW[r] == 0 ? -10.5f : 2)));
            sim.At(appear + 0.1f, () => sim.PlanAll(r => spot[r]));
            foreach (var p in puddles)
            {
                sim.AddDecor(new Decor { shape = () => Shape.Circle(p, FOD_PUDDLE_R), from = appear, until = mud, fill = "rgba(60,20,90,0.65)", stroke = "#9b6bff" });
                sim.Aoe(Shape.Circle(p, FOD_PUDDLE_R), mud - 1.2f, mud, "死の恐怖(降り注ぐ泥)");
            }
            foreach (var p in puddles)
            {
                HandIcon(sim, p, mud, handsUntil ?? linesAt + 0.4f);
                Actor locked = null;
                Func<float> dir = () => FromTo(p, (locked ?? NearestTo(sim, p)).pos);
                res.hands.Add(new FodHand { pos = p, dir = dir });
                sim.Aoe(() => Shape.Rect(p, dir(), 45, FOD_LINE_W), mud + 0.6f, linesAt, "死を招く手(直線)", AoEStyle.Bait, (hits, _) =>
                {
                    Actor tgt = NearestTo(sim, p);
                    locked = tgt;
                    foreach (var h in hits) if (h != tgt) sim.Fail(h, $"{tgt.role} が誘導した手の直線に巻き込まれた");
                    if (hits.Any(h => h != tgt)) sim.Fail(tgt, "手の直線を味方の方へ誘導した");
                });
            }
            return res;
        }

        /// <summary>
        /// 導きの翼 (死の恐怖の後): 全員の足元に小さな円範囲。担当の手が生えていた場所に捨てると、
        /// そこから手が生えて一番近い人へ直線 (予兆あり)。捨てた直後に向きが決まるので、すぐ中央へ。
        /// </summary>
        public static void GuidingWingsOnHands(Sim sim, FodResult fod, float start, float end)
        {
            sim.Cast("導きの翼", start, end);
            foreach (var r in Roles.All) sim.Mark(r, "wings", start, end);
            const float R = 2.5f;
            float lockT = end + 0.3f;
            float fire = end + 3;
            // ボット: 担当の手の上 (外側寄り) へ
            sim.At(start + 0.3f, () => sim.PlanAll(r => fod.own[r] + BaitDir(fod.own[r]) * 1.5f));
            sim.At(end, () =>
            {
                var drops = sim.actors.Select(a => (a, p: a.pos)).ToList();
                foreach (var (a, p) in drops)
                {
                    sim.Aoe(Shape.Circle(p, R), sim.t, sim.t + 0.05f, "導きの翼", AoEStyle.Spread, (hits, _) =>
                    {
                        foreach (var h in hits) if (h != a) sim.Fail(h, $"{a.role} の導きの翼に巻き込まれた");
                    });
                    if (!fod.hands.Any(h => Dist(h.pos, p) <= R + 0.5f)) sim.Fail(a, "導きの翼を手(沼)の上に捨てていない");
                }
                // 翼を受けた手から、一番近い人へ直線
                foreach (var h in fod.hands)
                {
                    if (!drops.Any(d => Dist(d.p, h.pos) <= R + 0.5f)) continue;
                    float? dir = null;
                    Vec hp = h.pos;
                    sim.At(lockT, () => dir = FromTo(hp, NearestTo(sim, hp).pos));
                    HandIcon(sim, hp, sim.t, fire + 0.3f);
                    sim.Aoe(() => Shape.Rect(hp, dir ?? FromTo(hp, NearestTo(sim, hp).pos), 45, FOD_LINE_W), sim.t + 0.1f, fire, "死を招く手(2回目)");
                }
            });
            sim.At(lockT + 0.05f, () => sim.PlanAll(r => Huddle(V(0, 1), Idx(r), 1)));
        }

        // ---------------- 暗き死の腕 ----------------

        const float GRIP_LANE = 5; // 中央の安地の半幅 (フィールドを縦に3分割)

        /// <summary>両サイドから直線 → 黒く光った側が中央ごと広がる → 光っていない側へ</summary>
        public static void ColdGrip(Sim sim, float start, float end, float planDelay = 0.3f)
        {
            sim.Cast("暗き死の腕", start, end);
            char dark = Rng.Pick('W', 'E');
            float sx = dark == 'W' ? -1 : 1;
            float hit2 = end + 2.2f;
            sim.AddNote($"黒く光る腕: {(dark == 'W' ? "西" : "東")}側 → 2発目は{(dark == 'W' ? "東" : "西")}へ", start, hit2, "#d9b3ff");
            HandIcon(sim, V(sx * 4, -HH - 1.5f), start, hit2, "黒", "#d9b3ff");
            float w = HW - GRIP_LANE;
            var sides = new[] { VBand(-GRIP_LANE - w / 2, w), VBand(GRIP_LANE + w / 2, w) };
            foreach (var s in sides) sim.Aoe(s, start + 1, end, "暗き死の腕");
            // 2発目: 黒い側が中央まで広がる
            float w2 = HW + GRIP_LANE;
            sim.Aoe(VBand(sx * (HW - w2 / 2), w2), end + 0.02f, hit2, "暗き死の腕(拡大)");
            sim.At(start + planDelay, () => sim.PlanAll(r => V(Idx(r) % 2 == 1 ? 1.3f : -1.3f, -9 + (Idx(r) / 2) * 5)));
            sim.At(end + 0.05f, () => sim.PlanAll(r => V(-sx * (7.5f + (Idx(r) % 2) * 4), -9 + (Idx(r) / 2) * 5)));
        }

        // ---------------- メメント・モリ + 闇の一撃 ----------------

        const float MM_LANE = 5; // フィールドを縦に3分割した中央
        const float SMITE_R = 8;
        /// <summary>中央の列に手が出る 5 段</summary>
        static readonly float[] MM_SLOTS = { -12, -6, 0, 6, 12 };
        const float MM_HAND_W = 6;

        /// <summary>中央の列から横へ手の直線。白く光った側に 1 本、黒く光った側に 4 本 (同じ段には出ない)。</summary>
        static (int lightSlot, List<Shape> shapes) MmHands(Sim sim, float lx, float showAt, float resolveAt)
        {
            int lightSlot = RandIdx(MM_SLOTS.Length);
            var shapes = new List<Shape>();
            for (int k = 0; k < MM_SLOTS.Length; k++)
            {
                float y = MM_SLOTS[k];
                float side = k == lightSlot ? lx : -lx;
                var shape = Shape.Rect(V(side * MM_LANE, y), side > 0 ? 90 : 270, HW, MM_HAND_W);
                shapes.Add(shape);
                HandIcon(sim, V(side * (MM_LANE - 1), y), showAt - 0.3f, resolveAt + 0.3f);
                sim.Aoe(shape, showAt, resolveAt, "メメント・モリ(手の直線)");
            }
            return (lightSlot, shapes);
        }

        /// <summary>白黒の光り方 (表示のみ)</summary>
        static void MmGlow(Sim sim, float lx, float from, float until)
        {
            Shape Half(float sign) => VBand(sign * (MM_LANE + (HW - MM_LANE) / 2), HW - MM_LANE);
            sim.AddNote($"白: {(lx < 0 ? "西" : "東")} (6人) / 黒: {(lx < 0 ? "東" : "西")} (タンク)", from, until, "#ffffff");
            var light = Half(lx);
            var dark = Half(-lx);
            sim.AddDecor(new Decor { shape = () => light, from = from, until = until, fill = "rgba(255,255,255,0.10)", stroke = "rgba(255,255,255,0.35)" });
            sim.AddDecor(new Decor { shape = () => dark, from = from, until = until, fill = "rgba(20,0,40,0.35)", stroke = "rgba(160,90,255,0.4)" });
        }

        public static void MementoMori(Sim sim, float start, float end, float smiteStart, float smiteEnd)
        {
            sim.Cast("メメント・モリ", start, end);
            float lx = Rng.Pick(-1f, 1f); // 白く光った側
            MmGlow(sim, lx, start, smiteEnd);
            // 中央の直線 → 床が残る
            sim.Aoe(VBand(0, MM_LANE * 2), start + 1, end, "メメント・モリ(中央直線)");
            FloorHazard(sim, VBand(0, MM_LANE * 2), end, smiteEnd + 1, "メメント・モリの床");

            float handsAt = end + 1;
            float handsFire = smiteEnd - 0.5f;
            int lightSlot = MmHands(sim, lx, handsAt + 0.3f, handsFire).lightSlot;

            // 散開位置 (西側なら [外, 内]、東側なら [内, 外] — 左にある方が col 0。白黒が入れ替わってもスライド)
            float ColX(float side, int col) => (side < 0 ? new[] { -14.4f, -5.7f } : new[] { 5.7f, 14.4f })[col];
            // 白側の 3 段: 手の段を避けて前後に詰める
            float[] LightRows(bool adjusted)
            {
                if (!adjusted) return new[] { -14.2f, 0, 14.2f };
                float[][] table =
                {
                    new[] { -8.2f, 1.2f, 14.2f }, // 一番前の段に手 → DPS が後ろへ詰め、ヒーラーも少し後ろ
                    new[] { -14.2f, 0, 14.2f },
                    new[] { -14.2f, -5, 14.2f },  // 中央の段に手 → ヒーラーが前へ詰める
                    new[] { -14.2f, 0, 14.2f },
                    new[] { -14.2f, -1.2f, 8.2f },
                };
                return table[lightSlot];
            }
            Vec Pos(Role r, bool adjusted)
            {
                if (r == MT || r == ST) return V(ColX(-lx, r == MT ? 0 : 1), adjusted ? MM_SLOTS[lightSlot] : 0);
                int row = Array.FindIndex(MM_LIGHT, p => p.Contains(r));
                int col = Array.IndexOf(MM_LIGHT[row], r);
                return V(ColX(lx, col), LightRows(adjusted)[row]);
            }
            sim.At(start + 0.4f, () => sim.PlanAll(r => Pos(r, false)));
            sim.At(handsAt + 0.4f, () => sim.PlanAll(r => Pos(r, true)));

            // 闇の一撃: 全員に大きめの円
            sim.Cast("闇の一撃", smiteStart, smiteEnd);
            foreach (var r in Roles.All) sim.Mark(r, "smite", smiteStart, smiteEnd);
            foreach (var a in sim.actors)
            {
                var me = a;
                sim.Aoe(() => Shape.Circle(me.pos, SMITE_R), smiteStart, smiteEnd, "闇の一撃", AoEStyle.Spread, (hits, _) =>
                {
                    foreach (var h in hits) if (h != me) sim.Fail(h, $"{me.role} の闇の一撃に巻き込まれた");
                });
            }
        }

        // ---------------- 青き魂 + 二重波/四重波 ----------------

        const float REAP_CIRCLE = 15;
        const float REAP_DONUT = 11.5f;
        static string ReapName(Reap p) => p == Reap.Out ? "外 (ボス周りの円 + 中央直線)" : "内 (ドーナツ + 両サイド)";
        static string Jp(Reap p) => p == Reap.In ? "内" : "外";

        static Shape[] ReapShapes(Reap p)
        {
            if (p == Reap.Out) return new[] { Shape.Circle(BOSS, REAP_CIRCLE), VBand(0, 10) };
            return new[] { Shape.Donut(BOSS, REAP_DONUT, BIG), VBand(-10.75f, 8.5f), VBand(10.75f, 8.5f) };
        }

        static Reap RandomReap() => Rng.Pick(Reap.In, Reap.Out);

        /// <summary>青き魂: 攻撃の予約 (内 or 外)。結果は後の二重波/四重波で発動</summary>
        public static Reap SoulReaping(Sim sim, float start, float end, float until, Reap? pp = null)
        {
            Reap p = pp ?? RandomReap();
            sim.Cast("青き魂", start, end);
            sim.AddNote($"青き魂: {ReapName(p)}", start + 1, until, "#9fd8ff");
            return p;
        }

        /// <summary>ペア / 4人の立ち位置</summary>
        static Vec ReapSpot(Role r, Reap p, int kind)
        {
            Vec[] pts = p == Reap.In ? REAP_IN : REAP_OUT;
            if (kind == 2)
            {
                char lp = LpOf(r);
                Vec b = lp == 'W' ? Mid(pts[0], pts[1]) : Mid(pts[2], pts[3]);
                return Huddle(b, Array.IndexOf(LightParty(lp), r), 0.9f);
            }
            Vec spot = pts[PairIndex(r)];
            bool second = PairOf(r)[1] == r;
            if (!second) return spot;
            // 相方はボスから見て同じ方向に少しずらす (内: ボス寄り / 外: 外寄り)
            return spot + Norm(spot - BOSS) * (p == Reap.In ? -1 : 1);
        }

        /// <summary>
        /// 青の二重波 (4人頭割り×2) / 四重波 (ペア頭割り×4)。
        /// 詠唱完了で、予約した青き魂の範囲 + ボスから対象への扇頭割り。
        /// </summary>
        public static void Blight(Sim sim, float start, float end, int kind, Reap p, string name = null, bool noPlan = false, float? reapAt = null, float? planAt = null)
        {
            name = name ?? (kind == 2 ? "青の二重波" : "青の四重波");
            sim.Cast(name, start, end);
            Role[][] groups = kind == 2 ? new[] { LP_W, LP_E } : PAIRS;
            var targets = groups.Select(g => Rng.Pick(g)).ToList();
            foreach (var t in targets) sim.Mark(t, kind == 2 ? "blight2" : "blight4", start, end);
            // 立ち位置は青き魂の予約とロールだけで決まる。直前のギミックが終わっていれば planAt から先に向かう
            // (raidsim のキャラは秒速 5.5 なので、詠唱開始からでは対角から間に合わないことがある)
            if (!noPlan) sim.At(planAt ?? start + 0.3f, () => sim.PlanAll(r => ReapSpot(r, p, kind)));
            float rAt = reapAt ?? end;
            if (rAt == end)
                foreach (var s in ReapShapes(p)) sim.Aoe(s, end - 1.2f, end, $"青き魂({Jp(p)})");
            float half = kind == 2 ? 14 : 6;
            int need = kind == 2 ? 4 : 2;
            var hitsBy = new Dictionary<Actor, int>();
            foreach (var tr in targets)
            {
                Actor t = sim.Actor(tr);
                Role trc = tr;
                sim.Aoe(() => Shape.Cone(BOSS, FromBoss(t.pos), half, BIG), end - 2, end, name, AoEStyle.Stack, (hits, _) =>
                {
                    foreach (var a in hits) { hitsBy.TryGetValue(a, out int n); hitsBy[a] = n + 1; }
                    if (hits.Count < need) sim.Info($"{trc} の{name}: 人数不足 ({hits.Count}/{need})");
                });
            }
            StackCheck(sim, name, hitsBy, end + 0.01f);
        }

        // ---------------- 連なる青き魂 + 魂の輪転 ----------------

        /// <summary>
        /// 4つの攻撃 (各 内 or 外) を予約 → 魂の輪転で開始番号が変わる (順番は巡回のまま)。
        /// 式波の詠唱後、順に4回発動。4回目と同時に二重/四重の頭割り。
        /// </summary>
        public static void RelentlessReaping(Sim sim, float t0, float tRot, float tBlight, int kind)
        {
            sim.Cast("連なる青き魂", t0, t0 + 4);
            var seq = Enumerable.Range(0, 4).Select(_ => RandomReap()).ToArray();
            if (seq.All(x => x == seq[0])) seq[RandIdx(4)] = seq[0] == Reap.In ? Reap.Out : Reap.In;
            int shift = 1 + RandIdx(3);
            int[] order = Enumerable.Range(0, 4).Select(k => (k + shift) % 4).ToArray();
            const float STEP = 2.6f;
            float lastHit = tBlight + 1.8f + STEP * 3;
            sim.AddNote($"連なる青き魂: {string.Join(" ", seq.Select((p, i) => $"{i + 1}{Jp(p)}"))}", t0 + 1, lastHit, "#9fd8ff");
            float[] xs = { -12, -8, 8, 12 };
            for (int i = 0; i < 4; i++)
            {
                int ii = i;
                sim.AddDecor(new Decor
                {
                    textPos = () => V(xs[ii], -HH + 1.2f), from = t0 + 1 + ii * 0.6f, until = lastHit,
                    text = () => $"{ii + 1}{Jp(seq[ii])}",
                    textColor = seq[ii] == Reap.In ? "#8fffb0" : "#ffb08f",
                });
            }
            // ボット: 予約を見たら自分のペアの「内」位置で待機 (どちらへも近い)
            sim.At(t0 + 4.5f, () => sim.PlanAll(r => ReapSpot(r, Reap.In, 4)));
            sim.Cast("魂の輪転", tRot, tRot + 4);
            sim.AddNote($"魂の輪転: {shift + 1} から → {string.Join(" → ", order.Select(k => $"{k + 1}{Jp(seq[k])}"))}", tRot + 4, lastHit, "#ffe08a");
            string name = kind == 2 ? "青の式波・二重" : "青の式波・四重";
            // 4回目と同時に頭割り
            Blight(sim, tBlight, lastHit, kind, seq[order[3]], name, noPlan: true, reapAt: -1);
            for (int i = 0; i < 4; i++)
            {
                int ii = i;
                float hitT = tBlight + 1.8f + STEP * ii;
                Reap p = seq[order[ii]];
                foreach (var s in ReapShapes(p)) sim.Aoe(s, hitT - 0.5f, hitT, $"連なる青き魂 {ii + 1}回目({Jp(p)})");
                // ボット: 前の発動直後に次の位置へ
                float prev = ii == 0 ? tRot + 4.1f : tBlight + 1.8f + STEP * (ii - 1) + 0.05f;
                sim.At(prev, () => sim.PlanAll(r => ReapSpot(r, p, ii == 3 ? kind : 4)));
            }
        }

        // ---------------- 闇の巨腕 + 導きの翼 (+ 暗き死の腕) ----------------

        static readonly (string name, float y)[] LANES = { ("北", -10), ("中央", 0), ("南", 10) };
        /// <summary>導きの翼の散開 (安地の列の中で 2×2 を左右に): 列番号 → x</summary>
        static readonly float[] WINGS_X = { -10.5f, -6, 6, 10.5f };

        /// <summary>
        /// 闇の巨腕: ボスから東西の外周へ線 → その位置から巨大な腕が横一列 (幅10) を薙ぐ。2本、残り1列が安地 (北か中央のみ)。
        /// 導きの翼: 安地の列で散開して円を捨てる → 捨てた所から手が出て、一番近い人へ直線 (予兆あり)。
        /// </summary>
        public static void SpecterWings(Sim sim, float start, float end, float wStart, float wEnd)
        {
            sim.Cast("闇の巨腕", start, end);
            int safe = RandIdx(2); // 0 = 北, 1 = 中央
            var hit = new[] { 0, 1, 2 }.Where(k => k != safe).ToArray();
            var sides = Rng.Shuffle(new[] { -1f, 1f });
            float bandAt = end + 1.5f;
            for (int i = 0; i < hit.Length; i++)
            {
                float y = LANES[hit[i]].y;
                Vec from = V(sides[i] * (HW + 3), y);
                sim.AddTether(new Tether { a = () => BOSS, b = () => from, from = start, until = bandAt, color = "#b08cff", arrow = true });
                HandIcon(sim, from, start, bandAt + 0.3f);
                sim.Aoe(HBand(y, 10), start + 1.5f, bandAt, "闇の巨腕");
            }
            float lane = LANES[safe].y;
            Vec Spread(Role r) => V(WINGS_X[COL[r]], lane + (ROW[r] == 0 ? -2.6f : 2.6f));
            sim.At(start + 0.5f, () => sim.PlanAll(r => Spread(r)));

            // 導きの翼
            sim.Cast("導きの翼", wStart, wEnd);
            foreach (var r in Roles.All) sim.Mark(r, "wings", wStart, wEnd);
            const float R = 2.5f;
            float spawn = wEnd + 1;
            float lockT = wEnd + 2.5f;
            float fire = wEnd + 5;
            sim.At(wEnd, () =>
            {
                var shapes = new List<Func<Shape>>();
                foreach (var a in sim.actors)
                {
                    var me = a;
                    Vec p = a.pos;
                    sim.Aoe(Shape.Circle(p, R), sim.t, sim.t + 0.05f, "導きの翼", AoEStyle.Spread, (hits, _) =>
                    {
                        foreach (var h in hits) if (h != me) sim.Fail(h, $"{me.role} の導きの翼に巻き込まれた");
                    });
                    sim.AddDecor(new Decor { shape = () => Shape.Circle(p, 1.6f), from = sim.t, until = spawn, fill = "rgba(60,20,90,0.65)", stroke = "#9b6bff" });
                    HandIcon(sim, p, spawn, fire + 0.3f);
                    float? dir = null;
                    sim.At(lockT, () => dir = FromTo(p, NearestTo(sim, p).pos));
                    Func<Shape> shape = () => Shape.Rect(p, dir ?? FromTo(p, NearestTo(sim, p).pos), 45, 4);
                    shapes.Add(shape);
                    sim.Aoe(shape, spawn, fire, "死を招く手(直線)");
                }
                // ボット: 列の中央に集まって直線を誘導 → 向きが決まったら前後へ (北の列なら南へ)
                sim.PlanAll(r => Huddle(V(0, lane), Idx(r), 0.75f));
                float dy = lane < 0 ? 1 : Rng.Pick(-1f, 1f);
                sim.At(lockT + 0.05f, () =>
                {
                    var locked = shapes.Select(f => f()).ToList();
                    sim.PlanAll(r => SafeSpotRect(locked, V(Idx(r) % 2 == 1 ? 1.2f : -1.2f, lane + dy * (5.5f + (Idx(r) / 2) * 0.8f)), 1.0f));
                });
            });
        }

        // ---------------- 青の輪波 (玉のドーナツ) ----------------

        const float PLANET_IN = 3.2f;

        sealed class ArmSweep
        {
            public float castAt, at;
            public Shape[] shapes;
            public bool mid;
        }

        /// <summary>
        /// 1回目: 玉5つから順にドーナツ5回 (玉の中が安地)。2個目と3個目の間に闇の巨腕。
        /// 2回目: 玉4つから順にドーナツ4回。2・4回目と同時に巨腕。
        /// 返り値: 最後のドーナツの時刻
        /// </summary>
        public static float CircleOfLives(Sim sim, float T0, int variant)
        {
            sim.Cast("青の輪波", T0, T0 + 4);
            sim.Cast("青の輪波", T0 + 17, T0 + 21);
            Vec[] planets = variant == 1
                ? new[] { V(-10, -10.5f), V(10, -10.5f), V(0, 0), V(-10, 9.75f), V(10, 9.75f) }
                : new[] { V(-5.5f, -4.6f), V(5.5f, -4.6f), V(-5.5f, 4.6f), V(5.5f, 4.6f) };
            int n = planets.Length;
            const int C = 2;
            float[] fires = (variant == 1 ? new float[] { 6, 11, 22, 26, 30 } : new float[] { 6, 12, 22, 28 }).Select(x => T0 + x).ToArray();

            // 闇の巨腕
            var arms = new List<ArmSweep>();
            if (variant == 1)
            {
                bool mid = Rng.Value < 0.5f;
                arms.Add(new ArmSweep { castAt = T0 + 10, at = T0 + 12.5f, mid = mid, shapes = mid ? new[] { HBand(0, 10) } : new[] { HBand(-11.5f, 7), HBand(11.5f, 7) } });
            }
            else
            {
                foreach (int i in new[] { 1, 3 })
                {
                    bool mid = Rng.Value < 0.5f;
                    arms.Add(new ArmSweep { castAt = fires[i] - 5, at = fires[i], mid = mid, shapes = mid ? new[] { HBand(0, 8) } : new[] { HBand(-10.5f, 9), HBand(10.5f, 9) } });
                }
            }

            int[] order = null;
            for (int tries = 0; tries < 500; tries++)
            {
                order = Rng.Shuffle(Enumerable.Range(0, n)).ToArray();
                bool ok = true;
                for (int i = 1; i < order.Length; i++)
                    if (Dist(planets[order[i - 1]], planets[order[i]]) > 20.5f) { ok = false; break; }
                if (!ok) continue;
                // 中央の巨腕の直後に中央の玉で待つことはできない
                if (variant == 1 && arms[0].mid && order[1] == C) continue;
                break;
            }

            // 玉
            float GlowFrom(int i) => i == 0 ? T0 + 1.5f : fires[i - 1];
            for (int k = 0; k < n; k++)
            {
                int kk = k;
                Vec p = planets[k];
                sim.AddObj(new Obj
                {
                    kind = "orb", pos = () => p, from = T0 + 0.5f, until = fires[n - 1] + 0.5f, size = 2.2f, color = "#6fb6ff",
                    glow = () =>
                    {
                        for (int i = 0; i < order.Length; i++)
                            if (order[i] == kk && sim.t >= GlowFrom(i) && sim.t < fires[i]) return true;
                        return false;
                    },
                });
            }
            for (int i = 0; i < order.Length; i++)
            {
                Vec p = planets[order[i]];
                sim.Aoe(Shape.Donut(p, PLANET_IN, BIG), fires[i] - 1.5f, fires[i], $"青の輪波({i + 1}回目のドーナツ)");
            }

            foreach (var h in arms)
            {
                sim.Cast("闇の巨腕", h.castAt, h.at);
                float side = Rng.Pick(-1f, 1f);
                foreach (var s in h.shapes)
                {
                    float y = s.kind == ShapeKind.Rect ? s.o.y : 0;
                    HandIcon(sim, V(side * (HW + 2.5f), y), h.castAt, h.at + 0.3f);
                    sim.Aoe(s, h.at - 2, h.at, "闇の巨腕");
                }
            }

            // ボット: 次に光る玉の中へ (8人で固まる)。巨腕が通る前は帯に入らない / 横切らない
            const float EDGE_LIM = 6.8f; // 南北の端の巨腕 (|y| >= 8) を避ける位置
            for (int i = 0; i < order.Length; i++)
            {
                int ii = i;
                Vec p = planets[order[ii]];
                float startT = ii == 0 ? T0 + 0.3f : fires[ii - 1] + 0.05f;
                Vec? prev = ii == 0 ? (Vec?)null : planets[order[ii - 1]];
                ArmSweep arm = arms.FirstOrDefault(h => h.at > startT && h.at <= fires[ii] + 0.01f);
                sim.At(startT, () => sim.PlanAllDyn((r, a) => () =>
                {
                    int j = Idx(r);
                    bool pending = arm != null && sim.t < arm.at + 0.05f;
                    if (variant == 2)
                    {
                        float y = arm != null && sim.t >= arm.at - 2 ? (arm.mid ? Math.Sign(p.y) * 6.3f : Math.Sign(p.y) * 3f) : p.y;
                        return V(p.x - 1.05f + j * 0.3f, y);
                    }
                    if (pending && arm.mid)
                    {
                        // 中央の巨腕: 帯を横切るなら着弾を待つ
                        if (prev.HasValue && CrossesBand(prev.Value, p)) return Huddle(prev.Value, j, 0.8f);
                    }
                    else if (pending)
                    {
                        // 南北の端の巨腕: 端の列から縦に出て、帯の手前で待つ
                        if (Math.Abs(a.pos.y) > EDGE_LIM + 0.3f) return V(a.pos.x, Math.Sign(a.pos.y) * EDGE_LIM);
                        return V(p.x - 1.05f + j * 0.3f, Math.Max(-EDGE_LIM, Math.Min(EDGE_LIM, p.y)));
                    }
                    return Huddle(p, j, 0.8f);
                }));
            }
            return fires[n - 1];
        }
        static bool CrossesBand(Vec a, Vec b) => Math.Min(a.y, b.y) < 6 && Math.Max(a.y, b.y) > -6;

        // ---------------- 集団恐慌 (塔 4→2→3→3) ----------------

        /// <summary>
        /// 塔 (乗ると消える床) を 4人→2人→3人→3人。踏むと魔法耐性低下 4 秒 (消えてから次へ)。
        /// 2人塔の後にメメント・モリ。3人塔はタンク強攻撃 (青の衝撃) と同時。
        /// </summary>
        public static void MassMacabre(Sim sim, float T)
        {
            sim.Cast("集団恐慌", T, T + 5);
            float[] steps = { T + 6, T + 11, T + 20, T + 24.5f };
            const float VULN = 4;
            const float TOWER_R = 3;
            IEnumerable<int> TowersAt(int k) => MACABRE_TOWERS.Keys.OrderBy(x => x).Where(nn => Roles.All.Any(r => MACABRE_ORDER[r][k] == nn));
            string Label(int nn) => "①②③④⑤⑥⑦⑧⑨⑩"[nn - 1].ToString();
            for (int k = 0; k < 4; k++)
            {
                int kk = k;
                foreach (int nn in TowersAt(k))
                {
                    var tw = MACABRE_TOWERS[nn];
                    var owners = Roles.All.Where(r => MACABRE_ORDER[r][kk] == nn).ToList();
                    string lbl = Label(nn);
                    sim.AddDecor(new Decor { textPos = () => tw.pos + V(0, -TOWER_R - 0.9f), text = () => $"{lbl} {tw.n}人", from = T + 0.5f, until = steps[kk], textColor = "#bfe6ff" });
                    sim.Aoe(Shape.Circle(tw.pos, TOWER_R), kk == 0 ? T + 0.5f : steps[kk - 1], steps[kk], $"塔{lbl}", AoEStyle.Tower, (hits, _) =>
                    {
                        foreach (var r in owners) if (!hits.Contains(sim.Actor(r))) sim.Fail(sim.Actor(r), $"担当の塔{lbl}を踏んでいない");
                        foreach (var h in hits)
                        {
                            if (!owners.Contains(h.role)) sim.Fail(h, $"担当外の塔{lbl}を踏んだ");
                            if (sim.HasMark(h, "vuln")) sim.Fail(h, "魔法耐性低下中に塔を踏んだ");
                        }
                        if (hits.Count != tw.n) sim.Info($"塔{lbl}: {hits.Count}/{tw.n}人");
                        foreach (var h in hits) h.markers["vuln"] = sim.t + VULN;
                    });
                }
            }

            // メメント・モリ (2人塔の後)
            sim.Cast("メメント・モリ", T + 6, T + 11);
            float lx = Rng.Pick(-1f, 1f);
            float handsFire = T + 15;
            float floorEnd = T + 21.5f;
            MmGlow(sim, lx, T + 6, handsFire);
            Shape floor = VBand(0, MM_LANE * 2);
            sim.Aoe(floor, T + 7, T + 11.2f, "メメント・モリ(中央直線)");
            FloorHazard(sim, floor, T + 11.2f, floorEnd, "メメント・モリの床");
            var handShapes = MmHands(sim, lx, T + 12.3f, handsFire).shapes;

            // 3人塔はタンク強攻撃と同時
            BlueShockwave(sim, T + 15, T + 20, noPlan: true, gap: 4.5f);

            // ボット
            Vec TowerSpot(Role r, int k)
            {
                int nn = MACABRE_ORDER[r][k];
                if (nn == 0) return r == MT ? SHOCK_MT : SHOCK_ST;
                var mates = Roles.All.Where(x => MACABRE_ORDER[x][k] == nn).ToList();
                return Huddle(MACABRE_TOWERS[nn].pos, mates.IndexOf(r), 0.9f);
            }
            sim.At(T + 0.6f, () => sim.PlanAll(r => TowerSpot(r, 0)));
            sim.At(steps[0] + 0.05f, () => sim.PlanAll(r => TowerSpot(r, 1)));
            // 3人塔 1 つ目: 床を渡らず、同じ側で手の直線を避けてから塔へ
            sim.At(steps[1] + 0.05f, () =>
            {
                sim.PlanAllDyn((r, a) =>
                {
                    Vec goal = TowerSpot(r, 2);
                    Shape otherSide = VBand(-Math.Sign(goal.x) * (HW / 2), HW);
                    var blockers = new List<Shape>(handShapes) { floor, otherSide };
                    Vec wait = SafeSpotRect(blockers, goal, 1.0f);
                    return () => sim.t < handsFire + 0.05f ? wait : goal;
                });
            });
            // 3人塔 2 つ目: 床が消えるまで中央を渡らない
            sim.At(steps[2] + 0.05f, () =>
                sim.PlanAllDyn((r, a) =>
                {
                    Vec goal = TowerSpot(r, 3);
                    return () =>
                    {
                        if (sim.t < floorEnd + 0.05f && Math.Sign(a.pos.x) != Math.Sign(goal.x)) return V(Math.Sign(a.pos.x) * (MM_LANE + 1.2f), goal.y);
                        return goal;
                    };
                }));
        }

        // ---------------- グランドクロス ----------------

        const float GC_R = 9;
        const float GC_SPOT = 6;
        const float GC_PUDDLE = 2;

        /// <summary>返り値: ニュートンリング (フィールドが戻る) の時刻</summary>
        public static float GrandCross(Sim sim, float T, bool last = false)
        {
            sim.Cast("グランドクロス", T, T + 5);
            sim.Raidwide("放電", T + 5);
            sim.At(T + 0.3f, () => sim.PlanAll(r => Huddle(V(0, 0), Idx(r), 0.9f)));
            sim.At(T + 5, () =>
            {
                sim.arena = Arena.Circle(GC_R);
                foreach (var a in sim.actors) if (sim.Outside(a.pos, 0.5f)) sim.Fail(a, "グランドクロス: 足場の外にいた");
            });
            // 外周を回る玉 (回転レーザーの発射元)
            float orbEnd = T + 26;
            for (int i = 0; i < 4; i++)
            {
                int ii = i;
                sim.AddObj(new Obj { kind = "orb", pos = () => Polar(ii * 90 + (sim.t - T) * 14, GC_R + 3.5f), from = T + 5, until = orbEnd, size = 1.6f, color = "#7fc8ff" });
            }
            float Card(Role r) => Roles.IsDps(r) ? GC_ANGLE[r] + 45 : GC_ANGLE[r]; // ペアの十字
            float PairI(Role r) => Roles.IsDps(r) ? GC_ANGLE[r] : GC_ANGLE[r] - 45; // ペアの斜め

            // 足元の円範囲 (ランダムに数名・時間差で2回): 中央で1個 → 十字方向へ動いて2個目 → 斜めへ
            void Puddles(float t1)
            {
                var targets = Rng.Shuffle(Roles.All).Take(4).ToList();
                foreach (var r in targets) sim.Mark(r, "gcPuddle", t1 - 1, t1 + 1);
                foreach (float tt in new[] { t1, t1 + 1 })
                {
                    sim.At(tt, () =>
                    {
                        foreach (var r in targets)
                            sim.Aoe(Shape.Circle(sim.Actor(r).pos, GC_PUDDLE), sim.t, sim.t + 1.5f, "グランドクロス(設置)");
                    });
                }
                sim.At(t1 + 0.02f, () => sim.PlanAll(r => Polar(Card(r), 3)));
                sim.At(t1 + 1.02f, () => sim.PlanAll(r => Polar(PairI(r), GC_SPOT)));
            }
            Puddles(T + 6);

            // 回転レーザー (中央を通る直線)。1セット目は十字付近、2セット目は斜め付近
            void Laser(float show, float at, float baseDir)
            {
                float dir = baseDir + (Rng.Value * 16 - 8);
                sim.Aoe(Shape.Rect(Polar(dir, GC_R + 3), dir + 180, (GC_R + 3) * 2, 4), show, at, "グランドクロス(レーザー)");
            }
            float first = Rng.Pick(0f, 90f);
            Laser(T + 8, T + 9.5f, first);
            Laser(T + 9.5f, T + 11, first + 90);
            float d0 = Rng.Pick(45f, 135f);
            Laser(T + 13, T + 14.5f, d0);
            Laser(T + 14.5f, T + 16, d0 + 90);
            Laser(T + 16, T + 17.5f, Rng.Pick(45f, 135f));

            // 塔 + 散開 (X字の塔ならタンヒラに散開マーカー / 十字の塔なら DPS に散開マーカー)
            char set1 = Rng.Pick('X', '+');
            void TowerSet(float show, float at, char type)
            {
                var soakers = Roles.All.Where(r => type == 'X' ? Roles.IsDps(r) : !Roles.IsDps(r)).ToList();
                var marked = Roles.All.Where(r => !soakers.Contains(r)).ToList();
                foreach (var r in marked) sim.Mark(r, "gcSpread", show, at);
                foreach (var r in soakers)
                {
                    Role rr = r;
                    Vec c = Polar(type == 'X' ? PairI(r) : Card(r), GC_SPOT);
                    sim.Aoe(Shape.Circle(c, 2), show, at, "グランドクロス(塔)", AoEStyle.Tower, (hits, _) =>
                    {
                        if (!hits.Contains(sim.Actor(rr))) sim.Fail(sim.Actor(rr), "グランドクロス: 担当の塔を踏んでいない");
                        foreach (var h in hits) if (h.role != rr) sim.Fail(h, "グランドクロス: 他人の塔に入った");
                    });
                }
                foreach (var r in marked)
                {
                    Role rr = r;
                    Actor a = sim.Actor(r);
                    sim.Aoe(() => Shape.Circle(a.pos, 3), show, at, "グランドクロス(散開)", AoEStyle.Spread, (hits, _) =>
                    {
                        foreach (var h in hits) if (h != a) sim.Fail(h, $"{rr} の散開範囲に巻き込まれた");
                    });
                }
            }
            TowerSet(T + 8, T + 12.5f, set1);
            TowerSet(T + 13, T + 19.5f, set1 == 'X' ? '+' : 'X');
            sim.AddNote($"グランドクロス: 1回目の塔 {(set1 == 'X' ? "X字 (DPSが塔)" : "十字 (タンヒラが塔)")}", T + 8, T + 19.5f, "#9fd8ff");
            // ボット: 1セット目は斜めで待機 → タンヒラは基本方向へ / 2セット目は基本方向で待機 → DPS は斜めへ
            sim.At(T + 11.05f, () => sim.PlanAll(r => Polar(Roles.IsDps(r) ? PairI(r) : Card(r), GC_SPOT)));
            sim.At(T + 12.55f, () => sim.PlanAll(r => Polar(Card(r), GC_SPOT + (Roles.IsDps(r) ? -0.9f : 0))));
            sim.At(T + 17.55f, () => sim.PlanAll(r => Polar(Roles.IsDps(r) ? PairI(r) : Card(r), GC_SPOT)));
            sim.At(T + 19.55f, () => sim.PlanAll(r => Huddle(V(0, 0), Idx(r), 0.9f)));
            Puddles(T + 21.5f);
            sim.At(T + 25, () => sim.Info("大放電 (十字の直線・距離減衰): 斜めに離れて受ける"));
            if (last) return T + 26;
            Raidwide(sim, "ニュートンリング", T + 23, T + 28);
            sim.At(T + 28, () => sim.arena = Arena.Rect(HW, HH));
            return T + 28;
        }
    }
}

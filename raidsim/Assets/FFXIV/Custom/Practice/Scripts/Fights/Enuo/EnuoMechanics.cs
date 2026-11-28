// Port of ffxiv-sim src/mechanics.ts
// 極エヌオー討滅戦 各ギミック
// ※ 範囲の大きさ・詠唱時間は公開情報から読み取れなかったため概算です。
//   数値は各関数冒頭の定数で調整できます。
using System;
using System.Collections.Generic;
using System.Linq;
using static ffxivsim.Practice.G;
using static ffxivsim.Practice.Role;

namespace ffxivsim.Practice.Enuo
{
    public enum NgShape { Circle, Donut }
    public enum EmptinessType { Airy, Dense }
    public enum TowerGroup { TH, DPS }
    /// <summary>
    /// 外周の無2つから極太の直線。無が「2つ1組」に分かれると外側に細い2本、分かれないと中央を通る太い1本。
    ///   Center : 2組×2 (直交)       → 中央安地
    ///   Diamond: 2組×2 (45°)        → 中央安地 (ひし形)
    ///   H      : 2組 + 太1本 (直交)  → H字、2つ1組の側が安地
    ///   N      : 2組 + 太1本 (45°)   → N字、2つ1組の側が安地
    ///   Cross  : 太2本 (追跡の後)    → 十字/X字、四隅が安地
    /// </summary>
    public enum PassagePattern { Center, Diamond, N, H, Cross }

    public static class M
    {
        const float ARENA_R = Sim.ArenaR;

        // ---------------- 共通ヘルパー ----------------

        /// <summary>安全地帯探索: 形状すべてを margin 以上避けた点のうち pref に最も近い点</summary>
        public static Vec SafeSpot(IList<Shape> shapes, Vec pref, float margin = 1.5f, float maxR = 18.5f)
        {
            Vec? best = null;
            float bestD = float.PositiveInfinity;
            for (float x = -19; x <= 19; x += 0.5f)
            {
                for (float y = -19; y <= 19; y += 0.5f)
                {
                    Vec p = V(x, y);
                    if (p.Len > maxR) continue;
                    if (Blocked(shapes, p, margin)) continue;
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

        public static int CountSafe(IList<Shape> shapes, float margin = 1.5f, float maxR = 18.5f)
        {
            int n = 0;
            for (int x = -19; x <= 19; x++)
                for (int y = -19; y <= 19; y++)
                {
                    Vec p = V(x, y);
                    if (p.Len > maxR) continue;
                    if (!Blocked(shapes, p, margin)) n++;
                }
            return n;
        }

        static bool Blocked(IList<Shape> shapes, Vec p, float margin)
        {
            foreach (var s in shapes)
                if (InShape(s, p, margin)) return true;
            return false;
        }

        /// <summary>集合位置の周りに少しずらして並べる</summary>
        public static Vec ClusterPos(Vec center, int i, float spacing = 0.9f)
        {
            if (i == 0) return center;
            return Polar(90 + 120 * (i - 1), spacing, center);
        }

        /// <summary>その場で小さく動き続ける (ディープフリーズ対策)</summary>
        static Func<Vec> Jitter(Sim sim, Vec spot, float phase) => () => Polar(NormDeg(sim.t * 220 + phase), 0.9f, spot);

        static string ShapeName(NgShape s) => s == NgShape.Circle ? "円" : "ドーナツ";
        static string Icon(NgShape s) => s == NgShape.Circle ? "●" : "◎";
        static int Idx(Role r) => (int)r;
        static Func<Vec> Fixed(Vec p) => () => p;
        static readonly Role[] Healers = { H1, H2 };

        /// <summary>全体攻撃</summary>
        public static void Raidwide(Sim sim, string name, float start, float end, int hits = 1, float interval = 0.7f)
        {
            sim.Cast(name, start, end);
            for (int i = 0; i < hits; i++) sim.Raidwide(hits > 1 ? $"{name} ({i + 1}/{hits})" : name, end + i * interval);
        }

        // ---------------- 無の肥大 + 頭割り (Return to Nothing) ----------------

        sealed class RtnLayout
        {
            public float delta;      // 4:4 時、パーティ方向からの左右の開き(度)
            public float h, d, t;    // 4:4 時の中心からの距離
            public float hm, ho, d1, d2, st; // 1人頭割り時
        }
        // ボスと外周の間で受ける (前半。円なら無の反対側、ドーナツなら無の側。game8 の図)
        static readonly RtnLayout LAYOUT_P1 = new RtnLayout { delta = 30, h = 5, d = 8, t = 11, hm = 4, ho = 5.2f, d1 = 6.6f, d2 = 8, st = 9.6f };
        // 外周寄りで受ける (後半でボスが円のとき)
        static readonly RtnLayout LAYOUT_PORTAL = new RtnLayout { delta = 12, h = 15, d = 16.6f, t = 18.3f, hm = 14, ho = 15, d1 = 16.2f, d2 = 17.2f, st = 18.4f };
        // ボス中心ドーナツの内側で受ける (後半でボスがドーナツのとき)
        static readonly RtnLayout LAYOUT_BOSS_DONUT = new RtnLayout { delta = 50, h = 3.5f, d = 5, t = 6.3f, hm = 2.5f, ho = 3.5f, d1 = 4.5f, d2 = 5.5f, st = 6.5f };

        const float RTN_W = 5; // 頭割り直線の幅

        static Dictionary<Role, Vec> RtnPositions(float partyDir, RtnLayout lay, List<Role> marked)
        {
            var o = new Dictionary<Role, Vec>();
            Vec Perp(float ang, float r, float off) => Polar(ang, r) + DirN(ang + 90) * off;
            if (marked.Count == 2)
            {
                foreach (var (grp, sign) in new[] { (S.MT_GROUP, +1), (S.ST_GROUP, -1) })
                {
                    // ボスを見て左 = 角度 +方向 が MT 組
                    float ang = partyDir + sign * lay.delta;
                    var dps = grp.Where(Roles.IsDps).ToList();
                    foreach (var r in grp)
                    {
                        if (Roles.IsHealer(r)) o[r] = Polar(ang, lay.h);
                        else if (Roles.IsTank(r)) o[r] = Polar(ang, lay.t);
                        else o[r] = Perp(ang, lay.d, dps.IndexOf(r) == 0 ? -0.7f : 0.7f);
                    }
                }
            }
            else
            {
                Role hm = marked[0];
                Role ho = hm == H1 ? H2 : H1;
                o[hm] = Polar(partyDir, lay.hm);
                o[ho] = Polar(partyDir, lay.ho);
                o[D1] = Perp(partyDir, lay.d1, -0.7f);
                o[D2] = Perp(partyDir, lay.d1, 0.7f);
                o[D3] = Perp(partyDir, lay.d2, -0.7f);
                o[D4] = Perp(partyDir, lay.d2, 0.7f);
                o[MT] = Perp(partyDir, lay.st, -0.8f);
                o[ST] = Perp(partyDir, lay.st, 0.8f);
            }
            return o;
        }

        /// <summary>
        /// ヒーラー対象の頭割り。ヒーラーの背後(外周)に小型の無が出て、そこからヒーラーへ直線頭割り。
        /// 先頭(無に近い側)はタンクが受ける。1人なら8人、2人なら4:4。
        /// </summary>
        static void ReturnToNothing(Sim sim, float start, float end, int healers, Func<float> partyDir, RtnLayout lay)
        {
            var marked = healers == 2 ? new List<Role> { H1, H2 } : new List<Role> { Rng.Pick(Healers) };
            foreach (var r in marked) sim.Mark(r, "rtn", start + 0.5f, end);
            sim.At(start + 1.2f, () =>
            {
                var pos = RtnPositions(partyDir(), lay, marked);
                sim.PlanAll(r => pos[r]);
            });
            var hitsBy = new Dictionary<Actor, int>();
            int need = healers == 2 ? 4 : 8;
            // 1人: グレート・リターン (先頭2人が大ダメージ = タンク2人) / 2人: 先頭1人が大ダメージ
            int front = healers == 2 ? 1 : 2;
            sim.At(start + 0.5f, () =>
            {
                foreach (var r in marked)
                {
                    Role rr = r;
                    Actor h = sim.Actor(rr);
                    // 小さな無はヒーラーの背後(外周)に出て、ヒーラーの動きに付いてくる
                    Func<Vec> vp = () => Polar(h.pos.Len < 0.5f ? partyDir() : AngleOf(h.pos), ARENA_R + 0.5f);
                    sim.objs.Add(new Obj { kind = "void", pos = vp, from = sim.t, until = end + 0.6f, size = 1.1f, color = "#7b4dff" });
                    sim.Aoe(
                        // 外周から中央を通って反対側まで抜ける直線頭割り (game8 の図)
                        () =>
                        {
                            Vec o = vp();
                            return Shape.Rect(o, AngleOf(Zero - o), 2 * ARENA_R + 1, RTN_W);
                        },
                        sim.t, end, "無の肥大(頭割り)", AoEStyle.Stack,
                        (hits, shape) =>
                        {
                            foreach (var a in hits) hitsBy[a] = (hitsBy.TryGetValue(a, out int n) ? n : 0) + 1;
                            if (hits.Count < need) sim.Info($"{rr} の頭割り: 人数不足 ({hits.Count}/{need})");
                            Vec o = shape.kind == ShapeKind.Rect ? shape.o : Zero;
                            foreach (var a in hits.OrderBy(a => Dist(a.pos, o)).Take(front))
                                if (!Roles.IsTank(a.role)) sim.Fail(a, "タンク以外が頭割りの先頭(無側)で被弾");
                        });
                }
            });
            sim.At(end + 0.01f, () =>
            {
                foreach (var a in sim.actors)
                {
                    int n = hitsBy.TryGetValue(a, out int v) ? v : 0;
                    if (n == 0) sim.Fail(a, "無の肥大の頭割りに入っていない");
                    if (n >= 2) sim.Fail(a, "無の肥大の頭割りが重複");
                }
            });
        }

        /// <summary>
        /// 外周の無の円・ドーナツの大きさ。game8 の図では円は中央付近まで届き、
        /// ドーナツの安地も中央付近まで広がる (無から約20)。
        /// </summary>
        const float NG_PORTAL_R = 20;

        static Shape NgShapeAt(NgShape s, Vec c, float r) => s == NgShape.Circle ? Shape.Circle(c, r) : Shape.Donut(c, r, 50);

        /// <summary>前半 無の肥大: ボス→外周の無 に向けて範囲示唆。外周の無から 円 or ドーナツ。</summary>
        public static void NaughtGrowsP1(Sim sim, float start, float end, NgShape shape, int healers)
        {
            sim.Cast("無の肥大", start, end);
            float phi = 0;
            sim.At(start, () =>
            {
                phi = sim.PortalAngle(0);
                Vec ppos = Polar(phi, ARENA_R + 0.8f);
                sim.tethers.Add(new Tether { a = () => Zero, b = () => ppos, from = start, until = end, color = "#b08cff", arrow = true, icon = Icon(shape) });
                sim.Aoe(NgShapeAt(shape, ppos, NG_PORTAL_R), end - 2.5f, end, $"無の肥大({ShapeName(shape)})");
            });
            ReturnToNothing(sim, start, end, healers, () => shape == NgShape.Circle ? phi + 180 : phi, LAYOUT_P1);
        }

        /// <summary>
        /// 後半 無の肥大: 外周の無A → ボス → 外周の無B。矢印の行き先で発動。
        /// ボス・無B それぞれ 円/ドーナツ で 4通り (thaliak。ぬけまる氏の動画でも 円+円 が出る)。
        ///   無Bが円     → 無Bの反対側 / 無Bがドーナツ → 無Bの側
        ///   ボスがドーナツ → ボスの近く / ボスが円     → 外周寄り
        /// </summary>
        public static void NaughtGrowsP3(Sim sim, float start, float end, NgShape bossShape, NgShape bShape, int healers)
        {
            sim.Cast("無の肥大", start, end);
            float bAng = 0;
            sim.At(start, () =>
            {
                int src = Rng.Int(2);
                Vec aPos = sim.PortalPos(src);
                bAng = sim.PortalAngle(1 - src);
                Vec bPos = Polar(bAng, ARENA_R + 0.8f);
                sim.tethers.Add(new Tether { a = () => aPos, b = () => Zero, from = start, until = end, color = "#b08cff", arrow = true, icon = Icon(bossShape) });
                sim.tethers.Add(new Tether { a = () => Zero, b = () => bPos, from = start, until = end, color = "#b08cff", arrow = true, icon = Icon(bShape) });
                sim.Aoe(bossShape == NgShape.Circle ? Shape.Circle(Zero, 11) : Shape.Donut(Zero, 7.5f, 50),
                    end - 2.5f, end, $"無の肥大(ボス・{ShapeName(bossShape)})");
                sim.Aoe(NgShapeAt(bShape, bPos, NG_PORTAL_R), end - 2.5f, end, $"無の肥大(外周・{ShapeName(bShape)})");
            });
            ReturnToNothing(sim, start, end, healers, () => bShape == NgShape.Circle ? bAng + 180 : bAng,
                bossShape == NgShape.Donut ? LAYOUT_BOSS_DONUT : LAYOUT_PORTAL);
        }

        /// <summary>無の活性(移動のみ): 外周の無が移動する</summary>
        public static void NaughtWakes(Sim sim, float start, float end)
        {
            sim.Cast("無の活性", start, end);
            sim.At(start, () =>
            {
                var used = new List<float>();
                for (int i = 0; i < sim.portals.Count; i++)
                {
                    float to = 0;
                    for (int k = 0; k < 30; k++)
                    {
                        to = sim.PortalAngle(i) + Rng.Pick(90f, 135f, 180f, 225f, 270f);
                        float cand = to;
                        if (used.All(u => Math.Abs(AngDiff(u, cand)) >= 90)) break;
                    }
                    used.Add(to);
                    sim.portals[i] = new Portal { angle = to, from = sim.PortalAngle(i), to = NormDeg(to), t0 = start + 0.5f, t1 = end };
                }
            });
        }

        // ---------------- メルトダウン ----------------

        /// <summary>
        /// 詠唱完了で全員に「焔の枷」(2秒・動くと大ダメージ) と、足元に設置範囲。
        /// 設置は詠唱完了の約5秒後、その後に全員へ散開範囲。
        /// </summary>
        public static void Meltdown(Sim sim, float start, float end, float baitT, float spreadT, bool stackCenter = true)
        {
            sim.Cast("メルトダウン", start, end);
            const float CHAINS = 2;
            float pyEnd = end + CHAINS;
            if (stackCenter)
                sim.At(start + 0.2f, () => sim.PlanAll(r => ClusterPos(Polar(180, 1.6f), Idx(r) % 4, 1.1f + (Idx(r) >= 4 ? 0.9f : 0))));
            var snap = new Dictionary<Actor, Vec>();
            var warned = new HashSet<Actor>();
            var baits = new List<Shape>();
            sim.At(end, () =>
            {
                foreach (var a in sim.actors)
                {
                    a.markers["pyretic"] = pyEnd;
                    snap[a] = a.pos;
                    a.plan = Fixed(a.pos);
                    // 足元に設置 (動けないので詠唱完了時の位置)
                    var sh = Shape.Circle(a.pos, 4);
                    baits.Add(sh);
                    sim.Aoe(sh, sim.t, baitT, "メルトダウン(設置)", AoEStyle.Bait);
                }
            });
            sim.OnFrame(end + 0.15f, pyEnd - 0.05f, () =>
            {
                foreach (var a in sim.actors)
                {
                    if (warned.Contains(a)) continue;
                    if (Dist(a.pos, snap.TryGetValue(a, out Vec s) ? s : a.pos) > 0.15f)
                    {
                        warned.Add(a);
                        sim.Fail(a, "焔の枷 中に移動した");
                    }
                }
            });
            sim.At(pyEnd, () =>
            {
                foreach (var a in sim.actors)
                {
                    Actor me = a;
                    sim.Aoe(() => Shape.Circle(me.pos, 6), sim.t, spreadT, "メルトダウン(散開)", AoEStyle.Spread,
                        (hits, _) =>
                        {
                            foreach (var h in hits) if (h != me) sim.Fail(h, $"{me.role} の散開範囲に巻き込まれた");
                        });
                }
                // 設置範囲の外 (散開位置寄り) へ出て、設置が消えたら散開位置へ
                Vec Spot(Role r) => Polar(S.SPREAD_ANGLE[r], S.SPREAD_R);
                sim.PlanAll(r => SafeSpot(baits, Spot(r), 0.8f));
                sim.At(baitT + 0.05f, () => sim.PlanAll(r => Spot(r)));
            });
        }

        // ---------------- 拡散波動 / 収束波動 ----------------

        public static void Emptiness(Sim sim, float start, float end, EmptinessType? type = null)
        {
            EmptinessType ty = type ?? Rng.Pick(EmptinessType.Airy, EmptinessType.Dense);
            bool airy = ty == EmptinessType.Airy;
            string name = airy ? "拡散波動" : "収束波動";
            sim.Cast(name, start, end);
            Role[] targets = airy ? new[] { MT, ST, H1, H2 } : new[] { H1, H2 };
            int need = airy ? 2 : 4;
            float half = airy ? 20 : 30;
            foreach (var r in targets) sim.Mark(r, airy ? "cone2" : "cone4", start, end);
            sim.At(start + 0.3f, () =>
            {
                if (airy)
                    sim.PlanAll(r => Polar(S.PAIR_ANGLE[r], Roles.IsDps(r) ? 7.6f : 6));
                else
                    sim.PlanAll(r =>
                    {
                        Role[] grp = S.GroupOf(r);
                        float ang = S.DenseAngle(r);
                        if (Roles.IsHealer(r)) return Polar(ang, 5.5f);
                        return ClusterPos(Polar(ang, 7.4f), grp.Where(x => !Roles.IsHealer(x)).ToList().IndexOf(r) + 1, 1.1f);
                    });
            });
            var hitsBy = new Dictionary<Actor, int>();
            foreach (var r in targets)
            {
                Role rr = r;
                Actor tgt = sim.Actor(r);
                sim.Aoe(() => Shape.Cone(Zero, AngleOf(tgt.pos), half, 40), end - 2, end, name, AoEStyle.Stack,
                    (hits, _) =>
                    {
                        foreach (var a in hits) hitsBy[a] = (hitsBy.TryGetValue(a, out int n) ? n : 0) + 1;
                        if (hits.Count < need) sim.Info($"{rr} の扇頭割り: 人数不足 ({hits.Count}/{need})");
                    });
            }
            string kind = airy ? "拡散" : "収束";
            sim.At(end + 0.01f, () =>
            {
                foreach (var a in sim.actors)
                {
                    int n = hitsBy.TryGetValue(a, out int v) ? v : 0;
                    if (n == 0) sim.Fail(a, $"{kind}波動の頭割りに入っていない");
                    if (n >= 2) sim.Fail(a, $"{kind}波動を重複して受けた");
                }
            });
        }

        // ---------------- ディープフリーズ ----------------

        /// <summary>詠唱完了で全員に「凍結注意」(2秒、終了時に止まっていると凍結)。1秒後にヘイト1,2位へフレア(距離減衰)</summary>
        public static void DeepFreeze(Sim sim, float start, float end)
        {
            sim.Cast("ディープフリーズ", start, end);
            const float R = 15;
            float flareT = end + 1;
            float freezeT = end + 2;
            sim.Mark(MT, "prox", start + 0.5f, flareT);
            sim.Mark(ST, "prox", start + 0.5f, flareT);
            foreach (var r in Roles.All) sim.Mark(r, "freezing", end, freezeT);
            sim.At(start + 0.5f, () =>
            {
                var others = Roles.All.Where(r => !Roles.IsTank(r)).ToList();
                sim.PlanAll(r =>
                {
                    if (r == MT) return Polar(S.FREEZE_MT_ANGLE, S.FREEZE_MT_R);
                    if (r == ST) return Polar(S.FREEZE_ST_ANGLE, S.FREEZE_ST_R);
                    int i = others.IndexOf(r);
                    return Polar(S.FREEZE_OTHERS_ANGLE + (i - 2.5f) * 7, S.FREEZE_OTHERS_R);
                });
            });
            // 凍結注意の間は動き続ける
            sim.At(end - 0.6f, () =>
            {
                foreach (var a in sim.actors)
                {
                    Vec spot = a.PlanPos() ?? a.pos;
                    a.plan = Jitter(sim, spot, Idx(a.role) * 45);
                }
            });
            sim.At(flareT, () =>
            {
                foreach (var tr in new[] { MT, ST })
                {
                    Actor t = sim.Actor(tr);
                    sim.flashes.Add(new Flash { shape = Shape.Circle(t.pos, R), t0 = sim.t, dur = 0.5f, color = "#9fe6ff" });
                    foreach (var a in sim.actors)
                    {
                        if (a == t) continue;
                        if (Dist(a.pos, t.pos) < R) sim.Fail(a, $"ディープフリーズ({tr}のフレア・距離減衰)に近すぎる");
                    }
                }
            });
            sim.At(freezeT, () =>
            {
                foreach (var a in sim.actors)
                    if (sim.t - a.lastMoved > 0.3f) sim.Fail(a, "ディープフリーズ: 止まっていて凍結した");
            });
        }

        // ---------------- 混沌の激流 + 玉取り ----------------

        sealed class Ball
        {
            public float ang;
            public bool yellow, big, done;
            public Func<Vec> pos;
            public Obj obj;
            public Tether tether;
        }

        /// <summary>
        /// ボスの周りに黒い玉が10個、回転しながら出現 (最後の2個は最初の2個と重なる)。
        /// 詠唱完了で出現順に外向きの扇。扇が当たった外周に「無」ができ、最後の2発は最初の2個を大きくする。
        /// その後、外周の無が黄(速い)/紫(遅い)の線でボスへ向かって進む。触れると頭割り(ペア)+被魔法ダメージ上昇5秒。
        /// 黄4・紫4で、大きい2つは黄と紫が1つずつ。残りの色の並びは偏ることがある (thaliak / game8「複雑パターン」)。
        /// </summary>
        public static void Gaze(Sim sim, float start, float end, float burst1, float burst2)
        {
            sim.Cast("混沌の激流", start, end);
            const int CONE_N = 10;
            const float CONE_INT = 0.45f;
            const float CONE_HALF = 20;
            const float OUTER_R = 21.5f;
            const float VULN = 5;
            sim.At(start, () =>
            {
                float a0 = 45 * Rng.Int(8);
                int d = Rng.Pick(1, -1);
                float ConeDir(int k) => NormDeg(a0 + d * 45 * k);
                float FireT(int k) => end + CONE_INT * k;
                // ボス周りに回転しながら出る玉 (最初の1個は光っている)
                for (int k = 0; k < CONE_N; k++)
                {
                    float dir = ConeDir(k);
                    sim.AddObj(new Obj
                    {
                        kind = "orb", pos = Fixed(Polar(dir, 3.2f)), from = start + 0.45f * k, until = FireT(k),
                        size = k == 0 ? 0.75f : 0.5f, color = k == 0 ? "#fff1a8" : "#2a1240",
                    });
                    sim.Aoe(Shape.Cone(Zero, dir, CONE_HALF, 40), FireT(k) - 1.2f, FireT(k), "混沌の激流(扇)");
                }
                // 扇が当たった外周に無ができる。最後の2発で最初の2個が大きくなる
                for (int k = 0; k < 8; k++)
                {
                    float ang = ConeDir(k);
                    float bigAt = k < 2 ? FireT(8 + k) : float.PositiveInfinity;
                    sim.AddObj(new Obj
                    {
                        kind = "void", pos = Fixed(Polar(ang, OUTER_R)), from = FireT(k), until = FireT(CONE_N - 1) + 0.6f,
                        size = 1, color = "#5b3a9c", glow = k < 2 ? () => sim.t >= bigAt : (Func<bool>)null,
                    });
                }
                // 色の割り当て: 大玉2つは黄・紫1つずつ、小玉6つは黄3・紫3をランダムに
                int bigY = Rng.Int(2);
                var smallY = Rng.Shuffle(new[] { 2, 3, 4, 5, 6, 7 }).Take(3).ToList();
                bool IsYellow(int k) => k < 2 ? k == bigY : smallY.Contains(k);
                // ぬけまる式: 色ごとに「タンクの大玉」から時計回りに T → 近接 → 遠隔 → ヒーラー
                var ks = Enumerable.Range(0, 8).ToList();
                float yBase = ConeDir(bigY), pBase = ConeDir(1 - bigY);
                var yellowAngs = ks.Where(IsYellow).Select(ConeDir).OrderBy(a => NormDeg(a - yBase)).ToList();
                var purpleAngs = ks.Where(k => !IsYellow(k)).Select(ConeDir).OrderBy(a => NormDeg(a - pBase)).ToList();
                float release = FireT(CONE_N - 1) + 0.6f;
                const float touchR = 16.2f;
                float vY = (OUTER_R - touchR) / (burst1 - release);
                float vP = (OUTER_R - touchR) / (burst2 - release);
                var balls = new List<Ball>();
                foreach (int k in ks)
                {
                    float ang = ConeDir(k);
                    bool yellow = IsYellow(k);
                    float v = yellow ? vY : vP;
                    var b = new Ball { ang = ang, yellow = yellow, big = k < 2 };
                    b.pos = () => Polar(ang, Math.Max(0, OUTER_R - v * Math.Max(0, sim.t - release)));
                    balls.Add(b);
                    b.obj = new Obj
                    {
                        kind = "orb", pos = b.pos, from = release, until = burst2 + 8, size = b.big ? 1.6f : 0.9f,
                        color = yellow ? "#ffd23c" : "#b04dff", glow = () => !b.done,
                    };
                    sim.AddObj(b.obj);
                    b.tether = new Tether { a = () => Zero, b = b.pos, from = release, until = burst2 + 8, color = yellow ? "#ffd23c88" : "#b04dff88" };
                    sim.AddTether(b.tether);
                }
                sim.OnFrame(release, burst2 + 8, () =>
                {
                    foreach (var b in balls)
                    {
                        if (b.done) continue;
                        Vec p = b.pos();
                        Actor toucher = sim.actors.FirstOrDefault(a => Dist(a.pos, p) <= (b.big ? 2 : 1.6f));
                        if (toucher == null && p.Len > 2.5f) continue;
                        b.done = true;
                        string label = b.big ? "バイオレントバースト(大玉)" : "バースト(玉)";
                        float radius = b.big ? 4 : 3;
                        sim.objs.Remove(b.obj);
                        sim.tethers.Remove(b.tether);
                        sim.flashes.Add(new Flash { shape = Shape.Circle(p, radius), t0 = sim.t, dur = 0.45f, color = b.yellow ? "#ffd23c" : "#c77dff" });
                        if (toucher == null)
                        {
                            sim.Info($"{label} がボスに到達 (ビッグバースト: 全体大ダメージ)");
                            foreach (var a in sim.actors) sim.Fail(a, $"{label} の処理漏れ (ビッグバースト)");
                            continue;
                        }
                        var hits = sim.actors.Where(a => Dist(a.pos, p) <= radius).ToList();
                        if (hits.Count < 2) foreach (var a in hits) sim.Fail(a, $"{label}: 1人で受けて場外へ吹き飛ばされた");
                        foreach (var a in hits)
                        {
                            if (sim.HasMark(a, "vuln")) sim.Fail(a, $"{label}: 被魔法ダメージ上昇中に二度付け");
                            if (b.big && !Roles.IsTank(a.role)) sim.Fail(a, $"{label}: タンク以外が大玉に接触");
                        }
                        foreach (var a in hits) a.markers["vuln"] = sim.t + VULN;
                    }
                });
                // ---- ボット ----
                // 扇: 回転の逆側(最後の方に撃たれる扇)で待ち、発動した扇を追いかけるように回る
                // (Unity のボットは向きを補間しながら走るので、ブラウザ版の「1本後ろ」より半本ぶん余裕を取る)
                float ConeR(Role r) => 1.4f + Idx(r) * 0.2f;
                sim.PlanAll(r => Polar(NormDeg(a0 - d * 45), ConeR(r)));
                sim.At(end, () => sim.PlanAllDyn((r, _) => () =>
                {
                    float k = Math.Min(7, Math.Max(-1, (sim.t - end) / CONE_INT - 1.5f));
                    return Polar(NormDeg(a0 + d * 45 * k), ConeR(r));
                }));
                Vec PairSpot(Role r, bool yellow)
                {
                    int j = Array.FindIndex(S.ORB_PAIRS, p => p.Contains(r));
                    bool frontRole = S.ORB_PAIRS[j][0] == r;
                    return Polar((yellow ? yellowAngs : purpleAngs)[j], frontRole ? 14.6f : 13.6f);
                }
                sim.At(FireT(CONE_N - 1) + 0.1f, () => sim.PlanAll(r => PairSpot(r, true)));
                sim.At(burst1 + 0.4f, () => sim.PlanAll(r => PairSpot(r, false)));
            });
        }

        // ---------------- 無の渦 ----------------

        // ボスから少し曲がった曲線が8本 (短1・中4・長3)。6秒後に曲線、その2秒後に各先端の小さな無が爆発。
        // 安地: 短い曲線とその両隣は危険。それ以外の2本の曲線の間 (ボス寄り)。
        const float VAC_LINE_W = 2.2f;
        const float VAC_CIRCLE_R = 5;
        static float VacLen(char k) => k == 'S' ? 5 : k == 'M' ? 11 : 17;

        static (List<Vec[]> arms, List<Vec> tips) GenVacuum()
        {
            (List<Vec[]>, List<Vec>) last = (new List<Vec[]>(), new List<Vec>());
            for (int tries = 0; tries < 80; tries++)
            {
                float a0 = 45 * Rng.Int(8);
                float curl = Rng.Pick(1, -1) * 22;
                var kinds = new List<char> { 'S' };
                kinds.AddRange(Rng.Shuffle(new[] { 'M', 'M', 'M', 'M', 'L', 'L', 'L' }));
                var arms = new List<Vec[]>();
                var tips = new List<Vec>();
                for (int k = 0; k < 8; k++)
                {
                    float L = VacLen(kinds[k]);
                    var pts = new Vec[13];
                    for (int i = 0; i <= 12; i++)
                    {
                        float t = i / 12f;
                        pts[i] = Polar(a0 + 45 * k + curl * t * (L / 17), 0.8f + (L - 0.8f) * t);
                    }
                    arms.Add(pts);
                    tips.Add(pts[12]);
                }
                last = (arms, tips);
                if (CountSafe(VacuumShapes(arms, tips), 0.9f) >= 3) return last;
            }
            return last;
        }

        static List<Shape> VacuumShapes(List<Vec[]> arms, List<Vec> tips)
        {
            var o = arms.Select(pts => Shape.Path(pts, VAC_LINE_W)).ToList();
            o.AddRange(tips.Select(c => Shape.Circle(c, VAC_CIRCLE_R)));
            return o;
        }

        public static void Vacuum(Sim sim, float start, float castEnd, float linesT, float circlesT)
        {
            sim.Cast("無の渦", start, castEnd);
            sim.At(start, () =>
            {
                var (arms, tips) = GenVacuum();
                foreach (var pts in arms)
                    sim.Aoe(Shape.Path(pts, VAC_LINE_W), start + 0.5f, linesT, "無の渦(曲線)");
                foreach (var c in tips)
                {
                    sim.AddObj(new Obj { kind = "void", pos = Fixed(c), from = start + 0.5f, until = circlesT, size = 0.7f, color = "#7b4dff" });
                    sim.Aoe(Shape.Circle(c, VAC_CIRCLE_R), linesT - 0.01f, circlesT, "無の渦(先端の爆発)");
                }
                var shapes = VacuumShapes(arms, tips);
                // 各自、自分の散開方向に近い安地へ (狭いので1か所に固まらない)
                sim.At(castEnd + 0.3f, () => sim.PlanAll(r => SafeSpot(shapes, Polar(S.SPREAD_ANGLE[r], 6), 1.0f)));
            });
        }

        // ---------------- 後半 無の活性 (外周からの直線) ----------------

        const float PASS_W = 8;
        const float PASS_BIG_W = 9;
        const float PASS_OFF = 11;

        static List<(Shape shape, bool big)> PassageLines(PassagePattern pattern, float rot, bool mirror)
        {
            var defs = new List<(Vec c, float dir, float w, bool big)>();
            void Pair(float dir)
            {
                Vec n = DirN(dir + 90);
                defs.Add((n * PASS_OFF, dir, PASS_W, false));
                defs.Add((n * -PASS_OFF, dir, PASS_W, false));
            }
            void Big(float dir) => defs.Add((Zero, dir, PASS_BIG_W, true));
            switch (pattern)
            {
                case PassagePattern.Center: Pair(0); Pair(90); break;
                case PassagePattern.Diamond: Pair(0); Pair(45); break;
                case PassagePattern.H: Pair(0); Big(90); break;
                case PassagePattern.N: Pair(0); Big(45); break;
                case PassagePattern.Cross: Big(0); Big(90); break;
            }
            return defs.Select(l =>
            {
                Vec c = mirror ? V(-l.c.x, l.c.y) : l.c;
                float dir = mirror ? -l.dir : l.dir;
                c = Rotate(c, rot);
                dir += rot;
                return (LineThrough(c, NormDeg(dir), l.w), l.big);
            }).ToList();
        }

        public static void Passage(Sim sim, float start, float end, PassagePattern pattern, bool noPlan = false, float planDelay = 1.5f)
        {
            sim.Cast("無の活性", start, end);
            sim.At(start, () =>
            {
                float rot = pattern == PassagePattern.Cross ? Rng.Pick(0f, 45f) : 45 * Rng.Int(8);
                var lines = PassageLines(pattern, rot, Rng.Value < 0.5f);
                foreach (var (l, big) in lines)
                {
                    if (l.kind != ShapeKind.Rect) continue;
                    // 外周の無(起点)を表示
                    Vec o = l.o + DirN(l.dir) * (26 - (ARENA_R + 2.5f));
                    sim.AddObj(new Obj { kind = "void", pos = Fixed(o), from = start, until = end + 0.5f, size = big ? 1.6f : 0.9f, color = "#6a3fd0" });
                    sim.Aoe(l, end - 3, end, "無の活性(直線)");
                }
                var shapes = lines.Select(l => l.shape).ToList();
                if (!noPlan)
                    sim.At(start + planDelay, () => sim.PlanAllDyn((r, a) => Fixed(SafeSpot(shapes, a.pos, 1.4f))));
            });
        }

        // ---------------- シャドウホーリー ----------------

        public static void ShroudedHoly(Sim sim, float start, float end)
        {
            sim.Cast("シャドウホーリー", start, end);
            sim.Mark(H1, "stack", start, end);
            sim.Mark(H2, "stack", start, end);
            sim.At(start + 0.3f, () =>
            {
                sim.PlanAll(r =>
                {
                    Role[] grp = S.GroupOf(r);
                    Vec c = Polar(S.HolyAngle(r), 6);
                    if (Roles.IsHealer(r)) return c;
                    return ClusterPos(c, grp.Where(x => !Roles.IsHealer(x)).ToList().IndexOf(r) + 1, 1.3f);
                });
            });
            var hitsBy = new Dictionary<Actor, int>();
            foreach (var hr in Healers)
            {
                Role rr = hr;
                Actor h = sim.Actor(hr);
                sim.Aoe(() => Shape.Circle(h.pos, 5), start, end, "シャドウホーリー", AoEStyle.Stack,
                    (hits, _) =>
                    {
                        foreach (var a in hits) hitsBy[a] = (hitsBy.TryGetValue(a, out int n) ? n : 0) + 1;
                        if (hits.Count < 4) sim.Info($"{rr} のシャドウホーリー: 人数不足 ({hits.Count}/4)");
                    });
            }
            sim.At(end + 0.01f, () =>
            {
                foreach (var a in sim.actors)
                {
                    int n = hitsBy.TryGetValue(a, out int v) ? v : 0;
                    if (n == 0) sim.Fail(a, "シャドウホーリーの頭割りに入っていない");
                    if (n >= 2) sim.Fail(a, "シャドウホーリーを重複して受けた");
                }
            });
        }

        // ---------------- ディメンションゼロ ----------------

        /// <summary>直線頭割りの連続攻撃。1回目は3連、以降は4連 (回数が増える)。対象はランダムな1人 (thaliak)</summary>
        public static void DimensionZero(Sim sim, float start, float end, int hits = 3)
        {
            sim.Cast("ディメンションゼロ", start, end);
            Role tr = Rng.Pick(Roles.All);
            Actor tgt = sim.Actor(tr);
            sim.Mark(tr, "line", start, end + (hits - 1) * 0.8f + 0.1f);
            sim.At(start + 0.3f, () =>
            {
                var rest = Roles.All.Where(x => x != tr).ToList();
                sim.PlanAllDyn((r, _) =>
                {
                    if (r == tr) return Fixed(Polar(AngleOf(tgt.pos), 6));
                    int i = rest.IndexOf(r);
                    return () =>
                    {
                        float ang = AngleOf(tgt.pos);
                        return Polar(ang, 5 + (i % 4) * 0.9f) + DirN(ang + 90) * (i < 4 ? -0.8f : 0.8f);
                    };
                });
            });
            for (int k = 0; k < hits; k++)
            {
                int kk = k;
                sim.Aoe(() => Shape.Rect(Zero, AngleOf(tgt.pos), 40, 6),
                    k == 0 ? start : end + k * 0.8f - 0.8f, end + k * 0.8f,
                    $"ディメンションゼロ ({k + 1}/{hits})", AoEStyle.Stack,
                    (h, _) =>
                    {
                        foreach (var a in sim.actors) if (!h.Contains(a)) sim.Fail(a, $"ディメンションゼロ({kk + 1}発目)の頭割りに入っていない");
                    });
            }
        }

        // ---------------- 無の追跡 ----------------

        // 対角の基本方向に小さな無が2つ。それぞれ1人に線 → 詠唱完了で追跡開始。
        // 無は対象を追いかけ (プレイヤーとほぼ同じ速さ)、0.75秒ごとに予兆なしの円範囲を落とす。
        // 5発目で次の対象に線、さらに7発後 (計12発) に切り替え。2人目にも12発。
        // 速さはキャラの走る速さに対する比率 (ブラウザ版: 6.0 / 6.0)。
        public const float HUNT_INTERVAL = 0.75f, HUNT_RADIUS = 3, HUNT_SPEED_RATIO = 1.0f, HUNT_RING = 18;
        public const int HUNT_PER_TARGET = 12, HUNT_TETHER_AFTER = 5;

        public static void NaughtHunts(Sim sim, float start, List<Role> roles, float chaseStart)
        {
            sim.Cast("無の追跡", start, chaseStart);
            float c0 = Rng.Pick(0f, 90f);
            float[] corners = { c0, c0 + 180 };
            float switchT = chaseStart + HUNT_PER_TARGET * HUNT_INTERVAL;
            float endT = switchT + HUNT_PER_TARGET * HUNT_INTERVAL;
            for (int i = 0; i < 2; i++)
            {
                float c = corners[i];
                Actor first = sim.Actor(roles[i]);
                Actor second = sim.Actor(roles[2 + i]);
                Vec chaserPos = Polar(c, 13);
                Actor target = first;
                sim.AddObj(new Obj { kind = "chaser", pos = () => chaserPos, from = start, until = endT + 0.3f, size = 1.1f, color = "#8a5cff" });
                sim.AddTether(new Tether { a = () => chaserPos, b = () => first.pos, from = start, until = switchT, color = "#ff5d8f", arrow = true });
                float t2 = chaseStart + HUNT_TETHER_AFTER * HUNT_INTERVAL;
                sim.AddTether(new Tether { a = () => chaserPos, b = () => second.pos, from = t2, until = endT, color = "#ffd23c", dashed = true, arrow = true });
                sim.Mark(first.role, "hunt", start, switchT);
                sim.Mark(second.role, "hunt2", t2, endT);
                sim.At(switchT, () => target = second);
                // 追跡の移動
                sim.OnFrame(chaseStart, endT, () =>
                {
                    Vec dv = target.pos - chaserPos;
                    float l = dv.Len;
                    float step = HUNT_SPEED_RATIO * sim.moveSpeed * sim.dt;
                    if (l > 0.05f) chaserPos = chaserPos + dv * Math.Min(1, step / l);
                });
                // 予兆なしの円範囲
                for (int k = 0; k < HUNT_PER_TARGET * 2; k++)
                {
                    float t = chaseStart + (k + 1) * HUNT_INTERVAL;
                    sim.At(t, () =>
                    {
                        Vec p = chaserPos;
                        sim.Aoe(Shape.Circle(p, HUNT_RADIUS), t, t + 0.05f, "無の追跡", hidden: true);
                    });
                }

                // ---- ボット ----
                Func<Vec> Runner(Actor a, int dir) => () =>
                {
                    float r = a.pos.Len;
                    float ang = AngleOf(a.pos);
                    return Polar(ang + dir * (r < HUNT_RING - 2 ? 15 : 30), HUNT_RING);
                };
                sim.At(start + 0.5f, () => first.plan = Fixed(Polar(c + 90 * S.HUNT_DIR_FIRST, 4)));
                sim.At(chaseStart, () => first.plan = Runner(first, S.HUNT_DIR_FIRST));
                // 切り替え後も少し走ってから中央へ
                sim.At(switchT + 1.5f, () => first.plan = Fixed(Polar(AngleOf(first.pos), 2.5f)));
                // 2人目: 外周で、無の後ろ側(1人目と逆側)に構えておく。切り替わったら逆回りに走る
                //        (無が中央を横切らないように)
                sim.At(switchT - 4, () =>
                {
                    float back = S.HUNT_DIR_SECOND == S.HUNT_DIR_FIRST ? 150 : 45;
                    second.plan = () => Polar(AngleOf(chaserPos) - S.HUNT_DIR_FIRST * back, 15);
                });
                sim.At(switchT, () => second.plan = Runner(second, S.HUNT_DIR_SECOND));
            }
            // 担当外は中央付近で待機
            sim.At(start + 0.5f, () =>
            {
                var idle = Roles.All.Where(r => !roles.Take(2).Contains(r)).ToList();
                for (int i = 0; i < idle.Count; i++) sim.Actor(idle[i]).plan = Fixed(Polar(i * 60 + 30, 1.8f));
            });
        }

        // ---------------- 雑魚フェーズ ----------------

        public static void LoomingEmptiness(Sim sim, float start, float end)
        {
            sim.Cast("[ノックバック] Looming Emptiness", start, end);
            // 塔・扇の担当位置の方向で、中央の円を避けつつ待機
            sim.At(start + 0.3f, () => sim.PlanAll(r => Polar(ADD_SLOT_DEFAULT[r], 8.6f)));
            sim.Aoe(Shape.Circle(Zero, 7), start + 1, end, "中央の円範囲(即死)");
            // 雑魚フェーズは足場の端が無い (落下しない)
            sim.KnockbackAll(end, Zero, 10, "ノックバック", false);
            sim.At(end + 1, () =>
                sim.objs.Add(new Obj { kind = "bigadd", pos = () => Zero, from = sim.t, until = sim.t + 60, size = 3.2f, color = "#3a1d5c", label = "虚ろなる巨影" }));
        }

        static float SLOT(int k) => 22.5f + 45 * k;
        // ノックバック時の待機位置 (ぬけまる氏の動画): 東側は A から時計に MT D1 ST D2、西側は A から反時計に H2 D4 H1 D3
        static readonly Dictionary<Role, float> ADD_SLOT_DEFAULT = new Dictionary<Role, float>
        {
            [MT] = SLOT(0), [D1] = SLOT(1), [ST] = SLOT(2), [D2] = SLOT(3), [D3] = SLOT(4), [H1] = SLOT(5), [D4] = SLOT(6), [H2] = SLOT(7),
        };

        /// <summary>無の渦流 (扇) + 塔。towerGroup の担当が塔、残りに扇マーカー</summary>
        public static void VoidalTurbulence(Sim sim, float start, float end, TowerGroup towerGroup)
        {
            sim.Cast("無の渦流", start, end);
            // 塔は東西に2個ずつ (東 = スロット0〜3, 西 = 4〜7)。位置は毎回変わる
            var towerSlots = Rng.Shuffle(new[] { 0, 1, 2, 3 }).Take(2).Concat(Rng.Shuffle(new[] { 4, 5, 6, 7 }).Take(2)).OrderBy(x => x).ToList();
            var coneSlots = Enumerable.Range(0, 8).Where(k => !towerSlots.Contains(k)).ToList();
            Role[] towerRoles = towerGroup == TowerGroup.TH ? S.TOWER_PRIO_TH : S.TOWER_PRIO_DPS;
            Role[] coneRoles = towerGroup == TowerGroup.TH ? S.TOWER_PRIO_DPS : S.TOWER_PRIO_TH;
            var assign = new Dictionary<Role, int>();
            for (int i = 0; i < towerSlots.Count; i++) assign[towerRoles[i]] = towerSlots[i];
            for (int i = 0; i < coneSlots.Count; i++) assign[coneRoles[i]] = coneSlots[i];
            foreach (var r in coneRoles) sim.Mark(r, "conemark", start, end);
            sim.At(start + 0.4f, () => sim.PlanAll(r => Polar(SLOT(assign[r]), 15.5f)));
            for (int i = 0; i < towerSlots.Count; i++)
            {
                Role owner = towerRoles[i];
                Vec c = Polar(SLOT(towerSlots[i]), 15.5f);
                sim.Aoe(Shape.Circle(c, 3), start, end, "塔", AoEStyle.Tower, (hits, _) =>
                {
                    if (hits.Count == 0)
                    {
                        sim.Info($"塔({owner}担当)が踏まれなかった");
                        sim.Fail(sim.Actor(owner), "担当の塔を踏んでいない");
                    }
                    foreach (var a in hits)
                    {
                        if (!towerRoles.Contains(a.role)) sim.Fail(a, "担当外のロールで塔を踏んだ");
                        else if (hits.Count > 1 && a.role != owner) sim.Fail(a, "他人の塔に重なって踏んだ");
                    }
                });
            }
            foreach (var r in coneRoles)
            {
                Role rr = r;
                Actor a = sim.Actor(r);
                sim.Aoe(() => Shape.Cone(Zero, AngleOf(a.pos), 15, 40), end - 2.5f, end, $"{rr} の扇", AoEStyle.Danger,
                    (hits, _) =>
                    {
                        foreach (var h in hits) if (h != a) sim.Fail(h, $"{rr} の扇に巻き込まれた");
                    });
            }
            sim.At(end + 1.5f, () => sim.Info($"雑魚出現: {(towerGroup == TowerGroup.TH ? "タンク・ヒーラー" : "DPS")} の塔から (雑魚処理は未実装)"));
        }
    }
}

// Port of ffxiv-sim src/timeline.ts and the Enuo entry of src/fights.ts
// 極エヌオー タイムライン (Exia 氏の Enuo EX タイムラインを基準に秒数換算)
using System.Collections.Generic;
using System.Linq;
using static ffxivsim.Practice.G;

namespace ffxivsim.Practice.Enuo
{
    public static class EnuoFight
    {
        static NgShape Flip(NgShape s) => s == NgShape.Circle ? NgShape.Donut : NgShape.Circle;
        static NgShape RandShape() => Rng.Pick(NgShape.Circle, NgShape.Donut);
        static int RandHealers() => Rng.Pick(1, 2);

        static Portal FixedPortal(float a) => new Portal { angle = a, from = a, to = a, t0 = 0, t1 = 0 };
        static void SetP1Portal(Sim sim, float angle = 0) => sim.portals = new List<Portal> { FixedPortal(angle) };
        static void SetP3Portals(Sim sim)
        {
            float a = 45 * Rng.Int(8);
            float b = NormDeg(a + Rng.Pick(135f, 180f, 225f));
            sim.portals = new List<Portal> { FixedPortal(a), FixedPortal(b) };
        }

        static void Phase(Sim sim, float t, string name, string style = "normal")
            => sim.At(t, () => { sim.phase = name; sim.arenaStyle = style; });

        // ---------------- 前半 ----------------
        public static float BuildP1(Sim sim, float O = 0)
        {
            Phase(sim, O, "前半");
            sim.At(O, () => SetP1Portal(sim, 0));
            NgShape s1 = RandShape();
            int h1 = RandHealers();
            M.Raidwide(sim, "メテオレイン", O + 9, O + 14);
            M.NaughtGrowsP1(sim, O + 22, O + 30, s1, h1);
            M.NaughtWakes(sim, O + 36, O + 38);
            M.Meltdown(sim, O + 40, O + 44, O + 49, O + 51);
            M.Emptiness(sim, O + 52, O + 57);
            M.NaughtGrowsP1(sim, O + 60, O + 68, Flip(s1), h1 == 1 ? 2 : 1);
            M.Gaze(sim, O + 77, O + 84, O + 94, O + 100);
            M.Vacuum(sim, O + 107, O + 109, O + 115, O + 117);
            M.Emptiness(sim, O + 118, O + 122);
            M.DeepFreeze(sim, O + 128, O + 134);
            M.Raidwide(sim, "メテオレイン", O + 136, O + 141);
            M.Raidwide(sim, "無の領域 (フェーズ移行)", O + 149, O + 154);
            return O + 156;
        }

        // ---------------- 雑魚フェーズ ----------------
        public static float BuildAdds(Sim sim, float O = 0)
        {
            // O = 2:49 相当
            Phase(sim, O - 10, "雑魚フェーズ", "adds");
            sim.At(O - 10, () => sim.portals = new List<Portal>());
            TowerGroup first = Rng.Pick(TowerGroup.TH, TowerGroup.DPS);
            M.LoomingEmptiness(sim, O, O + 6);
            M.VoidalTurbulence(sim, O + 8, O + 15, first);
            // 2回目の塔は1回目の約27秒後 (thaliak のタイムライン)
            M.VoidalTurbulence(sim, O + 35, O + 42, first == TowerGroup.TH ? TowerGroup.DPS : TowerGroup.TH);
            sim.At(O + 50, () => sim.Info("雑魚・巨影を撃破 → 光の兆しを壊して脱出 (省略)"));
            return O + 55;
        }

        // ---------------- 後半 ----------------
        public static float BuildP3(Sim sim, float O = 0)
        {
            Phase(sim, O, "後半");
            sim.At(O, () =>
            {
                sim.portals = new List<Portal>();
                sim.objs.RemoveAll(o => o.kind == "bigadd");
                foreach (var a in sim.actors) a.plan = null;
            });
            M.Raidwide(sim, "ライトレス・ワールド", O + 0, O + 10, 6, 0.6f);
            M.Raidwide(sim, "アルマゲスト", O + 20, O + 25);
            sim.At(O + 25, () => SetP3Portals(sim));
            NgP3(sim, O + 31, O + 39);
            M.NaughtWakes(sim, O + 45, O + 47);
            var pats = PassagePair();
            M.Passage(sim, O + 49, O + 55, pats[0]);
            M.Passage(sim, O + 60, O + 66, pats[1]);
            M.ShroudedHoly(sim, O + 66, O + 72);
            NgP3(sim, O + 80, O + 88);
            M.DimensionZero(sim, O + 94, O + 99);
            // 無の渦 + メルトダウン
            M.Vacuum(sim, O + 110, O + 112, O + 118, O + 120);
            M.Meltdown(sim, O + 114, O + 118, O + 123, O + 125, false);
            M.Gaze(sim, O + 131, O + 138, O + 148, O + 154);
            M.Raidwide(sim, "アルマゲスト", O + 166, O + 171);
            M.NaughtWakes(sim, O + 179, O + 181);
            // 無の活性 + 無の追跡 ×2
            var order = Rng.Shuffle(Roles.All);
            HuntSet(sim, O + 183, order.Take(4).ToList());
            HuntSet(sim, O + 223, order.Skip(4).ToList());
            M.DimensionZero(sim, O + 259, O + 265, 4);
            M.Raidwide(sim, "アルマゲスト", O + 275, O + 280);
            NgP3(sim, O + 286, O + 294);
            M.NaughtWakes(sim, O + 300, O + 302);
            var pats2 = PassagePair();
            M.Passage(sim, O + 303, O + 310, pats2[0]);
            M.Passage(sim, O + 314, O + 321, pats2[1]);
            M.DeepFreeze(sim, O + 321, O + 327);
            NgP3(sim, O + 334, O + 342);
            M.DimensionZero(sim, O + 348, O + 353, 4);
            M.Raidwide(sim, "メテオレイン", O + 363, O + 368);
            M.Raidwide(sim, "メテオレイン", O + 373, O + 378);
            M.Raidwide(sim, "アルマゲスト (時間切れ)", O + 387, O + 396);
            return O + 397;
        }

        /// <summary>後半 無の肥大: ボス・外周それぞれ 円/ドーナツ の4通り + ヒラ1人/2人</summary>
        static void NgP3(Sim sim, float start, float end) => M.NaughtGrowsP3(sim, start, end, RandShape(), RandShape(), RandHealers());

        /// <summary>無の活性は2回1組。片方が「細4本 (中央安地)」、もう片方が「太1本+細2本」</summary>
        static List<PassagePattern> PassagePair()
            => Rng.Shuffle(new[] { Rng.Pick(PassagePattern.Center, PassagePattern.Diamond), Rng.Pick(PassagePattern.N, PassagePattern.H) });

        /// <summary>無の活性(中央安地) → 追跡 1番目(時計) → 2番目(反時計) → 無の活性(十字) → 拡散/収束</summary>
        public static void HuntSet(Sim sim, float T, List<Role> roles)
        {
            M.Passage(sim, T, T + 7, Rng.Pick(PassagePattern.Center, PassagePattern.Diamond), noPlan: true);
            M.NaughtHunts(sim, T, roles, T + 7);
            // 追跡は 12発×2人 (0.75秒間隔) = 18秒
            M.Passage(sim, T + 22, T + 29, PassagePattern.Cross, planDelay: 3.3f);
            M.Emptiness(sim, T + 30, T + 35);
        }

        // ---------------- 練習メニュー ----------------
        const float L = 3; // 開始までの猶予

        public static readonly List<Drill> Drills = new List<Drill>
        {
            new Drill("full", "通し", "通し (前半 → 雑魚 → 後半)", s => { float e = BuildP1(s, L); float e2 = BuildAdds(s, e + 15); BuildP3(s, e2 + 5); }),
            new Drill("p1", "通し", "前半フェーズのみ", s => BuildP1(s, L)),
            new Drill("adds", "通し", "雑魚フェーズ (塔・扇)", s => BuildAdds(s, L + 10)),
            new Drill("p3", "通し", "後半フェーズのみ", s => BuildP3(s, L)),

            new Drill("ng1", "前半", "無の肥大 (前半)", s => { SetP1Portal(s, 45 * Rng.Int(8)); M.NaughtGrowsP1(s, L, L + 8, RandShape(), RandHealers()); }),
            new Drill("melt", "前半", "メルトダウン", s => M.Meltdown(s, L, L + 4, L + 9, L + 11)),
            new Drill("empt", "前半", "拡散波動 / 収束波動", s => M.Emptiness(s, L, L + 5)),
            new Drill("gaze", "前半", "混沌の激流 (扇 + 玉取り)", s => M.Gaze(s, L, L + 7, L + 17, L + 23)),
            new Drill("vac", "前半", "無の渦", s => M.Vacuum(s, L, L + 2, L + 8, L + 10)),
            new Drill("freeze", "前半", "ディープフリーズ", s => M.DeepFreeze(s, L, L + 6)),

            new Drill("towers", "雑魚", "塔 + 扇 (無の渦流)", s => { s.arenaStyle = "adds"; M.VoidalTurbulence(s, L, L + 7, Rng.Pick(TowerGroup.TH, TowerGroup.DPS)); }),

            new Drill("ng3", "後半", "無の肥大 (後半・外周2つ)", s => { SetP3Portals(s); NgP3(s, L, L + 8); }),
            new Drill("pass", "後半", "無の活性 (直線4パターン)", s => { var p = PassagePair(); M.Passage(s, L, L + 6, p[0]); M.Passage(s, L + 9, L + 15, p[1]); }),
            new Drill("holy", "後半", "シャドウホーリー", s => M.ShroudedHoly(s, L, L + 6)),
            new Drill("dz", "後半", "ディメンションゼロ", s => M.DimensionZero(s, L, L + 5, Rng.Pick(3, 4))),
            new Drill("vacmelt", "後半", "無の渦 + メルトダウン", s => { M.Vacuum(s, L, L + 2, L + 8, L + 10); M.Meltdown(s, L + 4, L + 8, L + 13, L + 15, false); }),
            new Drill("hunt", "後半", "無の活性 + 無の追跡 (1セット)", s => HuntSet(s, L, Rng.Shuffle(Roles.All).Take(4).ToList())),
            new Drill("hunt-me", "後半", "無の追跡 (自分が必ず対象)", s =>
            {
                var others = Rng.Shuffle(Roles.All.Where(r => r != s.playerRole));
                var roles = Rng.Shuffle(new[] { s.playerRole, others[0], others[1], others[2] });
                HuntSet(s, L, roles);
            }),
        };

        static readonly List<Waymark> Waymarks = new List<Waymark>
        {
            new Waymark("A", V(0, -13), "#ff5b5b", false),
            new Waymark("B", V(13, 0), "#ffd84a", false),
            new Waymark("C", V(0, 13), "#4ab3ff", false),
            new Waymark("D", V(-13, 0), "#c66bff", false),
            new Waymark("1", V(-9.19f, -9.19f), "#ff5b5b", true),
            new Waymark("2", V(9.19f, -9.19f), "#ffd84a", true),
            new Waymark("3", V(9.19f, 9.19f), "#4ab3ff", true),
            new Waymark("4", V(-9.19f, 9.19f), "#c66bff", true),
        };

        public static readonly PracticeFight Def = new PracticeFight
        {
            id = "enuo",
            name = "極エヌオー討滅戦",
            scenePath = "Assets/FFXIV/Fights/EnuoEX/Scenes/enuo_ex.unity",
            drills = Drills,
            controlDrill = "freeze",
            setup = sim =>
            {
                sim.arena = Arena.Circle(Sim.ArenaR);
                sim.boss = new BossInfo { pos = Zero, name = "エヌオー", r = 1.1f };
                sim.waymarks = Waymarks;
            },
        };
    }
}

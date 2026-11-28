// Port of ffxiv-sim src/necron/timeline.ts and the Necron entry of src/fights.ts
// 極永遠の闇 タイムライン (game8 掲載のタイムラインを秒数換算)
using System;
using System.Collections.Generic;
using static ffxivsim.Practice.G;

namespace ffxivsim.Practice.Necron
{
    public static class NecronFight
    {
        static void Phase(Sim sim, float t, string name) => sim.At(t, () => sim.phase = name);

        // ---------------- 前半 (0:00 〜 ニュートンリング) ----------------
        public static float BuildP1(Sim sim, float O = 0)
        {
            Phase(sim, O, "前半");
            float t(float s) => O + s;
            M.BlueShockwave(sim, t(7), t(12));
            M.FearOfDeath(sim, t(23), t(28), coldGripNext: true);
            M.ColdGrip(sim, t(33), t(38), planDelay: 1.0f);
            M.Raidwide(sim, "暗気流", t(40), t(43));
            M.MementoMori(sim, t(46), t(51), t(54), t(59));
            var r1 = M.SoulReaping(sim, t(65), t(69), t(77));
            M.Blight(sim, t(72), t(77), 4, r1, planAt: t(69));
            var r2 = M.SoulReaping(sim, t(80), t(84), t(123));
            var fod = M.FearOfDeath(sim, t(87), t(92), handsUntil: t(105));
            M.GuidingWingsOnHands(sim, fod, t(98), t(101));
            M.BlueShockwave(sim, t(106), t(111));
            M.Blight(sim, t(118), t(123), 4, r2, planAt: t(114.3f)); // 青の衝撃の2発目 (t 114) の直後から
            return M.GrandCross(sim, t(149));
        }

        // ---------------- 雑魚フェーズ・エターナルダークネス (省略) ----------------
        public static float BuildInterlude(Sim sim, float O = 0)
        {
            Phase(sim, O, "雑魚フェーズ (省略)");
            sim.At(O, () => sim.Info("雑魚フェーズ: 死を招く手 (近い人に直線) と 死に誘う手 (タンクが外へ向ける) を倒す — 省略"));
            M.Raidwide(sim, "エターナルダークネス", O + 3, O + 8);
            sim.At(O + 8.5f, () => sim.Info("1人ずつ別空間で雑魚を倒して戻る (タンク: 沈黙 / ヒーラー: エスナ / DPS: 2体の範囲を避ける) — 省略"));
            return O + 12;
        }

        // ---------------- 後半 (5:32 〜) ----------------
        public static float BuildP2(Sim sim, float O = 0)
        {
            Phase(sim, O, "後半");
            float t(float g) => O + (g - 332); // g = game8 タイムラインの秒数
            M.SpecterWings(sim, t(332), t(337), t(341), t(344));
            M.ColdGrip(sim, t(347), t(352), planDelay: 2.1f);
            M.Raidwide(sim, "暗気流", t(355), t(358));
            M.RelentlessReaping(sim, t(361), t(379), t(385), 2);
            M.CircleOfLives(sim, t(410), 1);
            // 3個目のドーナツ中に青き魂 → ドーナツの後に頭割り (game8 のTLは二重、Lucrezia 氏の動画は四重 → ランダム扱い)
            var r = M.SoulReaping(sim, t(431), t(435), t(449));
            M.Blight(sim, t(444), t(449), Rng.Pick(2, 4), r, planAt: t(440.2f)); // 最後のドーナツ (t 440) の直後から
            M.MassMacabre(sim, t(459));
            M.ColdGrip(sim, t(486), t(491));
            M.Raidwide(sim, "暗気流", t(493), t(496));
            M.RelentlessReaping(sim, t(500), t(518), t(524), 4);
            M.FearOfDeath(sim, t(543), t(548));
            M.CircleOfLives(sim, t(556), 2);
            M.MementoMori(sim, t(587), t(592), t(595), t(600));
            M.ColdGrip(sim, t(601), t(606));
            M.Raidwide(sim, "暗気流", t(608), t(611));
            float end = M.GrandCross(sim, t(630), last: true);
            M.Raidwide(sim, "エターナルダークネス (時間切れ)", t(677), t(682));
            return Math.Max(end, t(682));
        }

        // ---------------- 練習メニュー ----------------
        const float L = 3;

        public static readonly List<Drill> Drills = new List<Drill>
        {
            new Drill("full", "通し", "通し (前半 → 後半)", s => { float e = BuildP1(s, L); float e2 = BuildInterlude(s, e + 3); BuildP2(s, e2 + 3); }),
            new Drill("p1", "通し", "前半のみ (〜グランドクロス)", s => BuildP1(s, L - 5)),
            new Drill("p2", "通し", "後半のみ (闇の巨腕〜)", s => BuildP2(s, L)),

            new Drill("shock", "前半", "青の衝撃 (タンク強攻撃)", s => M.BlueShockwave(s, L, L + 5)),
            new Drill("fod", "前半", "死の恐怖 (沼と手の誘導)", s => M.FearOfDeath(s, L, L + 5)),
            new Drill("grip", "前半", "暗き死の腕", s => M.ColdGrip(s, L, L + 5)),
            new Drill("mm", "前半", "メメント・モリ + 闇の一撃", s => M.MementoMori(s, L, L + 5, L + 8, L + 13)),
            new Drill("reap", "前半", "青き魂 + 二重波/四重波", s => { var p = M.SoulReaping(s, L, L + 4, L + 12); M.Blight(s, L + 7, L + 12, Rng.Pick(2, 4), p, planAt: L + 4); }),
            new Drill("fodw", "前半", "死の恐怖 + 導きの翼 → 青の衝撃 → 保存した青き魂", s =>
            {
                var p = M.SoulReaping(s, L, L + 4, L + 43);
                var fod = M.FearOfDeath(s, L + 7, L + 12, handsUntil: L + 25);
                M.GuidingWingsOnHands(s, fod, L + 18, L + 21);
                M.BlueShockwave(s, L + 26, L + 31);
                M.Blight(s, L + 38, L + 43, 4, p, planAt: L + 34.3f); // 青の衝撃の2発目の直後から
            }),
            new Drill("gc", "前半", "グランドクロス", s => M.GrandCross(s, L)),

            new Drill("specter", "後半", "闇の巨腕 + 導きの翼 + 暗き死の腕", s => { M.SpecterWings(s, L, L + 5, L + 9, L + 12); M.ColdGrip(s, L + 15, L + 20, planDelay: 2.1f); }),
            new Drill("relentless", "後半", "連なる青き魂 + 魂の輪転", s => M.RelentlessReaping(s, L, L + 8, L + 14, Rng.Pick(2, 4))),
            new Drill("circle1", "後半", "青の輪波 1回目 (ドーナツ5回 + 青き魂)", s => { M.CircleOfLives(s, L, 1); var p = M.SoulReaping(s, L + 21, L + 25, L + 39); M.Blight(s, L + 34, L + 39, Rng.Pick(2, 4), p, planAt: L + 30.2f); }),
            new Drill("macabre", "後半", "集団恐慌 (塔 4→2→3→3)", s => M.MassMacabre(s, L)),
            new Drill("circle2", "後半", "青の輪波 2回目 (ドーナツ4回 + 巨腕)", s => M.CircleOfLives(s, L, 2)),
        };

        static readonly List<Waymark> Waymarks = new List<Waymark>
        {
            new Waymark("A", S.WM_A, "#ff5b5b", false),
            new Waymark("B", S.WM_B, "#ffd84a", false),
            new Waymark("C", S.WM_C, "#4ab3ff", false),
            new Waymark("D", S.WM_D, "#c66bff", false),
            new Waymark("1", S.WM_1, "#ff5b5b", true),
            new Waymark("2", S.WM_2, "#ffd84a", true),
            new Waymark("3", S.WM_3, "#4ab3ff", true),
            new Waymark("4", S.WM_4, "#c66bff", true),
        };

        public static readonly PracticeFight Def = new PracticeFight
        {
            id = "necron",
            name = "極永遠の闇討滅戦",
            scenePath = "Assets/FFXIV/Fights/NecronEX/Scenes/necron_ex.unity",
            drills = Drills,
            controlDrill = "mm",
            setup = sim =>
            {
                sim.arena = Arena.Rect(S.HW, S.HH);
                sim.boss = new BossInfo { pos = S.BOSS, name = "永遠の闇", r = 2.2f };
                sim.waymarks = Waymarks;
                // 開始位置: 中央やや南に固まる
                for (int i = 0; i < sim.actors.Count; i++)
                    sim.actors[i].pos = V(-3 + (i % 4) * 2, 2 + (i / 4) * 2);
            },
        };
    }
}

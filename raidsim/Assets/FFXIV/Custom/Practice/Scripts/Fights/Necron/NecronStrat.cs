// Port of ffxiv-sim src/necron/strat.ts
// 極永遠の闇討滅戦 担当表 (ルクレ式 / Lucrezia 氏の解説動画・game8 掲載マクロ準拠)
// 座標: x = 東(右), y = 南(下)、単位ヤルム。アリーナ中央が原点、ボスは北端の外。
using System.Collections.Generic;
using System.Linq;
using static ffxivsim.Practice.G;
using static ffxivsim.Practice.Role;

namespace ffxivsim.Practice.Necron
{
    public static class S
    {
        /// <summary>アリーナ: 30×30 の正方形</summary>
        public const float HW = 15, HH = 15;
        public static readonly Vec BOSS = V(0, -17.5f);

        /// <summary>フィールドマーカー (game8 / Lucrezia 氏の動画の配置。図からの目測)</summary>
        public static readonly Vec WM_A = V(0, -9.9f), WM_B = V(7.5f, 0), WM_C = V(0, 9), WM_D = V(-7.5f, 0);
        public static readonly Vec WM_1 = V(-5.4f, -13.5f), WM_2 = V(5.4f, -13.5f), WM_3 = V(-2.7f, -9.9f), WM_4 = V(2.8f, -9.9f);

        /// <summary>
        /// 基本散開
        ///   MT  D1  D2  ST
        ///   H1  D3  D4  H2
        /// </summary>
        public static readonly Dictionary<Role, int> COL = new Dictionary<Role, int> { [MT] = 0, [H1] = 0, [D1] = 1, [D3] = 1, [D2] = 2, [D4] = 2, [ST] = 3, [H2] = 3 };
        public static readonly Dictionary<Role, int> ROW = new Dictionary<Role, int> { [MT] = 0, [D1] = 0, [D2] = 0, [ST] = 0, [H1] = 1, [D3] = 1, [D4] = 1, [H2] = 1 };
        /// <summary>ペア (並び = 青き魂のペア位置の番号 0..3: 左上・左下・右下・右上)</summary>
        public static readonly Role[][] PAIRS = { new[] { MT, D1 }, new[] { H1, D3 }, new[] { H2, D4 }, new[] { ST, D2 } };
        public static readonly Role[] LP_W = { MT, D1, H1, D3 };
        public static readonly Role[] LP_E = { D2, ST, D4, H2 };
        public static Role[] LightParty(char side) => side == 'W' ? LP_W : LP_E;
        public static char LpOf(Role r) => COL[r] < 2 ? 'W' : 'E';
        public static int PairIndex(Role r) => System.Array.FindIndex(PAIRS, p => p.Contains(r));
        public static Role[] PairOf(Role r) => PAIRS[PairIndex(r)];
        /// <summary>列番号 → x 座標 (散開)</summary>
        public static readonly float[] COL_X = { -12, -4.5f, 4.5f, 12 };

        /// <summary>青き魂 (頭割り) のペア位置: PAIRS の並び → 内 / 外</summary>
        public static readonly Vec[] REAP_IN = { V(-4.5f, -13.5f), V(-2.34f, -7.69f), V(2.34f, -7.69f), V(4.5f, -13.5f) };
        public static readonly Vec[] REAP_OUT = { V(-12.31f, -4.37f), V(-7.325f, -1.79f), V(7.325f, -1.79f), V(12.31f, -4.37f) };

        /// <summary>
        /// メメント・モリ + 闇の一撃
        ///   白(6人)        黒(2人)
        ///   D1  D2        MT  ST
        ///   H1  H2
        ///   D3  D4
        /// </summary>
        public static readonly Role[][] MM_LIGHT = { new[] { D1, D2 }, new[] { H1, H2 }, new[] { D3, D4 } };
        public static readonly Role[] MM_DARK = { MT, ST };

        /// <summary>グランドクロス: ペアの担当エリア (時計ずれ)。角度は 北=0°、時計回り。</summary>
        public static readonly Dictionary<Role, float> GC_ANGLE = new Dictionary<Role, float>
        {
            [MT] = 0, [D1] = 315, [ST] = 90, [D2] = 45, [H2] = 180, [D4] = 135, [H1] = 270, [D3] = 225,
        };

        /// <summary>
        /// 集団恐慌 (4→2→3→3)
        ///       ⑨    ⑦
        ///   ③    ①    ④
        ///   ⑤    ②    ⑥
        ///       ⑧    ⑩
        /// </summary>
        public static readonly Dictionary<int, (Vec pos, int n)> MACABRE_TOWERS = new Dictionary<int, (Vec, int)>
        {
            [1] = (V(0, -6), 4),
            [2] = (V(0, 6), 4),
            [3] = (V(-12, -3), 2),
            [4] = (V(12, -3), 2),
            [5] = (V(-12, 3.5f), 2),
            [6] = (V(12, 3.5f), 2),
            [7] = (V(8.5f, -11.5f), 3),
            [8] = (V(-8.5f, 11.5f), 3),
            [9] = (V(-8.5f, -11.5f), 3),
            [10] = (V(8.5f, 11.5f), 3),
        };
        /// <summary>各ロールが踏む塔 (0 = 踏まない / 強攻撃担当)</summary>
        public static readonly Dictionary<Role, int[]> MACABRE_ORDER = new Dictionary<Role, int[]>
        {
            [MT] = new[] { 1, 5, 0, 0 },
            [ST] = new[] { 1, 6, 0, 0 },
            [H1] = new[] { 2, 5, 8, 10 },
            [H2] = new[] { 2, 6, 7, 9 },
            [D1] = new[] { 1, 4, 7, 9 },
            [D2] = new[] { 1, 4, 7, 9 },
            [D3] = new[] { 2, 3, 8, 10 },
            [D4] = new[] { 2, 3, 8, 10 },
        };

        /// <summary>青の衝撃: 1発目 MT → 北西の角、2発目 ST → 北東の角</summary>
        public static readonly Vec SHOCK_MT = V(-14, -14), SHOCK_ST = V(14, -14);
    }
}

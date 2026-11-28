// Port of ffxiv-sim src/strat.ts
// 散開・頭割りの担当表 (ぬけまる式 / game8 掲載マクロ準拠)
// 固定の決まりに合わせて書き換えればボットの動きも変わります。
// 角度は 北=0°, 東=90°, 南=180°, 西=270° (時計回り)
using System.Collections.Generic;
using static ffxivsim.Practice.Role;

namespace ffxivsim.Practice.Enuo
{
    public static class S
    {
        /// <summary>4:4 の組分け (無の肥大・収束波動・シャドウホーリー)</summary>
        public static readonly Role[] MT_GROUP = { MT, H1, D1, D3 };
        public static readonly Role[] ST_GROUP = { ST, H2, D2, D4 };
        public static bool InMtGroup(Role r) => System.Array.IndexOf(MT_GROUP, r) >= 0;
        public static Role[] GroupOf(Role r) => InMtGroup(r) ? MT_GROUP : ST_GROUP;

        /// <summary>拡散波動(ペア): マップ基準 (MT=A/北)。 MTD3=A(北), H1D1=D(西), H2D4=B(東), STD2=C(南)</summary>
        public static readonly Dictionary<Role, float> PAIR_ANGLE = new Dictionary<Role, float>
        {
            [MT] = 0, [D3] = 0,
            [H2] = 90, [D4] = 90,
            [ST] = 180, [D2] = 180,
            [H1] = 270, [D1] = 270,
        };

        /// <summary>収束波動(4:4): MT組=西, ST組=東</summary>
        public static float DenseAngle(Role r) => InMtGroup(r) ? 270 : 90;

        /// <summary>シャドウホーリー: MT組=D(西), ST組=B(東)</summary>
        public static float HolyAngle(Role r) => InMtGroup(r) ? 270 : 90;

        /// <summary>
        /// メルトダウンの基本散開 (8方向) — 基本散開マクロ
        ///   D3  MT  D4
        ///   H1  〇  H2
        ///   D1  ST  D2
        /// マップ基準 (MT=A/北)。
        /// </summary>
        public static readonly Dictionary<Role, float> SPREAD_ANGLE = new Dictionary<Role, float>
        {
            [MT] = 0, [D4] = 45,
            [H2] = 90, [D2] = 135,
            [ST] = 180, [D1] = 225,
            [H1] = 270, [D3] = 315,
        };
        public const float SPREAD_R = 13;

        /// <summary>ディープフリーズ: MT=北西, ST=北東, 他=南</summary>
        public const float FREEZE_MT_ANGLE = 315, FREEZE_MT_R = 17;
        public const float FREEZE_ST_ANGLE = 45, FREEZE_ST_R = 17;
        public const float FREEZE_OTHERS_ANGLE = 180, FREEZE_OTHERS_R = 14;

        /// <summary>
        /// 混沌の激流 (玉取り): 大玉(タンク担当)を基準に時計回りで T → 近接 → 遠隔 → ヒーラー。
        /// 各ペアは「黄(速い玉)」を取った後、時計回り隣の「紫(遅い玉)」を取る。
        /// index: 0=タンク(大玉) 1=近接 2=遠隔 3=ヒーラー。 [先頭(外側), 後ろ(内側)]
        /// </summary>
        public static readonly Role[][] ORB_PAIRS =
        {
            new[] { MT, ST },
            new[] { D1, D2 },
            new[] { D3, D4 },
            new[] { H1, H2 },
        };

        /// <summary>雑魚フェーズ: 塔・扇は A から時計回りに優先順で埋める (MTD1>STD2>H1D3>H2D4)</summary>
        public static readonly Role[] TOWER_PRIO_TH = { MT, ST, H1, H2 };
        public static readonly Role[] TOWER_PRIO_DPS = { D1, D2, D3, D4 };

        /// <summary>無の追跡: 1番目=時計回り, 2番目=反時計回り</summary>
        public const int HUNT_DIR_FIRST = +1, HUNT_DIR_SECOND = -1;
    }
}

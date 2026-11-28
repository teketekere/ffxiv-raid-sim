// The practice menu (port of the side panel of ffxiv-sim index.html / main.ts):
// drill select (通し / 前半 / 後半 / 個別), role, hint / stop-on-miss / auto-watch, start-retry and pause.
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ffxivsim.Practice
{
    public sealed class PracticePanel
    {
        static readonly string[] RoleNames = { "MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4" };

        readonly PracticeRunner runner;
        readonly RectTransform root, body;
        readonly TextMeshProUGUI status;
        readonly TMP_Dropdown drill, role;
        const float Height = 366;
        readonly Button startBtn, pauseBtn, kbBtn;
        readonly TextMeshProUGUI pauseLabel, collapseLabel, kbLabel;
        bool collapsed;

        public PracticePanel(Transform canvas, PracticeRunner runner)
        {
            this.runner = runner;
            var fight = runner.Fight;

            var bgImg = UiKit.Img("PracticePanel", canvas, UiKit.PanelBg);
            bgImg.gameObject.AddComponent<Outline>().effectColor = new Color(UiKit.Border.r, UiKit.Border.g, UiKit.Border.b, 0.8f);
            root = bgImg.rectTransform.Place(0, 1, new Vector2(104, -470), new Vector2(380, Height));

            var title = UiKit.Text("Title", root, fight.name.Replace("討滅戦", "") + " ギミック練習", 21, UiKit.Accent);
            title.rectTransform.Place(0, 1, new Vector2(12, -8), new Vector2(320, 28));
            var collapse = UiKit.Button("Collapse", root, "－", ToggleCollapse, 18);
            ((RectTransform)collapse.transform).Place(1, 1, new Vector2(-8, -8), new Vector2(28, 26));
            collapseLabel = collapse.GetComponentInChildren<TextMeshProUGUI>();

            body = UiKit.Rect("Body", root).Stretch(0, 40, 0, 0);

            status = UiKit.Text("Status", body, "", 16, UiKit.Muted);
            status.rectTransform.Place(0, 1, new Vector2(12, 0), new Vector2(356, 22));

            var dl = UiKit.Text("DrillLabel", body, "ドリル", 16, UiKit.Muted);
            dl.rectTransform.Place(0, 1, new Vector2(12, -26), new Vector2(120, 20));
            var drills = fight.drills.Select(d => $"【{d.group}】{d.name}").ToList();
            int di = Mathf.Max(0, fight.drills.FindIndex(d => d.id == runner.DrillId));
            drill = UiKit.Dropdown("Drill", body, drills, di, i => runner.DrillId = fight.drills[i].id, 16, 470);
            ((RectTransform)drill.transform).Place(0, 1, new Vector2(12, -48), new Vector2(356, 32));
            ((RectTransform)drill.template).sizeDelta = new Vector2(150, 470); // wider than the field: long names

            var rl = UiKit.Text("RoleLabel", body, "担当ロール", 16, UiKit.Muted);
            rl.rectTransform.Place(0, 1, new Vector2(12, -92), new Vector2(110, 30));
            rl.alignment = TextAlignmentOptions.Left;
            role = UiKit.Dropdown("Role", body, RoleNames.ToList(), runner.CurrentRoleIndex(), i => runner.SetRole(i), 17, 300);
            ((RectTransform)role.transform).Place(0, 1, new Vector2(122, -90), new Vector2(110, 32));

            UiKit.Toggle("Hint", body, "担当位置のヒントを表示", runner.Hint, v => runner.Hint = v).rectTransform()
                .Place(0, 1, new Vector2(12, -132), new Vector2(356, 26));
            UiKit.Toggle("StopOnFail", body, "自分がミスしたら一時停止", runner.StopOnFail, v => runner.StopOnFail = v).rectTransform()
                .Place(0, 1, new Vector2(12, -160), new Vector2(356, 26));
            UiKit.Toggle("Auto", body, "オート見学 (自キャラも自動で動く)", runner.Autopilot, v => runner.Autopilot = v).rectTransform()
                .Place(0, 1, new Vector2(12, -188), new Vector2(356, 26));

            startBtn = UiKit.Button("Start", body, $"開始 / リトライ ({PracticeRunner.RetryKeyLabel})", runner.Retry, 18);
            ((RectTransform)startBtn.transform).Place(0, 1, new Vector2(12, -224), new Vector2(214, 36));
            pauseBtn = UiKit.Button("Pause", body, "一時停止", runner.TogglePause, 18);
            ((RectTransform)pauseBtn.transform).Place(0, 1, new Vector2(236, -224), new Vector2(132, 36));
            pauseLabel = pauseBtn.GetComponentInChildren<TextMeshProUGUI>();

            // アムレン / 堅実魔 (ノックバック無効 6 秒、リキャスト 120 秒)
            kbBtn = UiKit.Button("AntiKb", body, "", runner.UseAntiKb, 17);
            ((RectTransform)kbBtn.transform).Place(0, 1, new Vector2(12, -268), new Vector2(356, 32));
            kbLabel = kbBtn.GetComponentInChildren<TextMeshProUGUI>();

            var help = UiKit.Text("Help", body, "移動・カメラ・速度は raidsim の操作のまま", 14, UiKit.Muted);
            help.rectTransform.Place(0, 1, new Vector2(12, -306), new Vector2(356, 20));
        }

        void ToggleCollapse()
        {
            collapsed = !collapsed;
            body.gameObject.SetActive(!collapsed);
            root.sizeDelta = new Vector2(root.sizeDelta.x, collapsed ? 42 : Height);
            collapseLabel.text = collapsed ? "＋" : "－";
        }

        public void Refresh()
        {
            Sim sim = runner.Sim;
            bool playing = runner.TimelinePlaying;
            drill.interactable = !playing;
            role.interactable = !playing;
            int di = runner.Fight.drills.FindIndex(d => d.id == runner.DrillId);
            if (di >= 0 && drill.value != di)
                drill.SetValueWithoutNotify(di);
            if (role.value != runner.CurrentRoleIndex())
                role.SetValueWithoutNotify(runner.CurrentRoleIndex());
            pauseBtn.interactable = sim != null && !runner.Ended;
            string p = runner.Paused ? "再開" : "一時停止";
            if (pauseLabel.text != p) pauseLabel.text = p;
            float cd = runner.AntiKbCooldown;
            kbBtn.interactable = sim != null && !runner.Ended && cd <= 0;
            string kb = cd > 0 ? $"アムレン / 堅実魔 (あと {Mathf.CeilToInt(cd)} 秒)" : $"アムレン / 堅実魔 ({PracticeRunner.AntiKbKey})  ノックバック無効";
            if (kbLabel.text != kb) kbLabel.text = kb;

            string s;
            if (sim == null) s = "待機中 — 開始で練習スタート";
            else
            {
                float tt = Mathf.Max(0, sim.t);
                int mm = Mathf.FloorToInt(tt / 60);
                s = $"{mm}:{(tt % 60):00.0}  {sim.phase}   ミス {sim.Player.fails}";
                if (runner.Ended) s += "  (終了)";
            }
            if (status.text != s) status.text = s;
        }
    }

    static class RectExt
    {
        public static RectTransform rectTransform(this Component c) => (RectTransform)c.transform;
    }
}

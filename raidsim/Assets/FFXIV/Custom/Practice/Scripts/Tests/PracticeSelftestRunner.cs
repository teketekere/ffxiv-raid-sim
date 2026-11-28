// Play-mode self-test for the practice port (started by Editor/PracticeSelftest.cs).
// Every drill is played with the player on autopilot, i.e. everybody follows the strat's plan.
// A correct port judges that as 0 misses. A negative control (player parked in the middle,
// no autopilot) must produce misses, which proves the judging is live.
// Exit code: 0 = all OK, 1 = a check failed, 2 = setup error.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using dev.susybaka.raidsim.Core;

namespace ffxivsim.Practice.Tests
{
    public sealed class PracticeSelftestRunner : MonoBehaviour
    {
        public string onlyDrills = "";   // comma separated ids, empty = all
        public float speed = 4f;
        public string reportPath = "";
        public int role = 4;

        static readonly FieldInfo gameSpeed = typeof(FightTimeline).GetField("gameSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        readonly StringBuilder report = new StringBuilder();
        bool failed;

        IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(3f);
            var runner = PracticeRunner.Instance;
            if (runner == null || FightTimeline.Instance == null)
            {
                Log("SETUP ERROR: PracticeRunner / FightTimeline missing");
                Finish(2);
                yield break;
            }
            Application.runInBackground = true;
            bool hint = runner.Hint, stop = runner.StopOnFail, auto = runner.Autopilot;
            string drillPref = runner.DrillId;
            runner.StopOnFail = false;
            runner.log = true;
            runner.SetRole(role);
            yield return null;

            // negative control: the player stands still in the middle (Necron: メメント・モリ, Enuo: ディープフリーズ)
            runner.Autopilot = false;
            var ctrl = new Result();
            string ctrlId = runner.Fight.controlDrill ?? runner.Fight.drills[0].id;
            yield return RunInner(runner, ctrlId, ctrl, true);
            if (ctrl.player == 0) { failed = true; Log("CONTROL FAILED: parked player took no misses in " + ctrlId); }
            else Log($"control ok ({ctrlId}): parked player -> {ctrl.player} misses ({ctrl.firstPlayerMsg})");

            runner.Autopilot = true;
            var ids = runner.Fight.drills.Select(d => d.id).ToList();
            if (!string.IsNullOrEmpty(onlyDrills)) ids = onlyDrills.Split(',').Select(s => s.Trim()).Where(ids.Contains).ToList();
            foreach (string id in ids)
            {
                var r = new Result();
                yield return RunInner(runner, id, r, false);
                bool ok = r.player == 0 && r.bots == 0 && r.finished;
                if (!ok) failed = true;
                Log($"{(ok ? "OK  " : "FAIL")} {id,-11} t={r.t,6:0.0}s player={r.player} bots={r.bots}{(r.finished ? "" : " (timeout)")}{(r.msgs.Count > 0 ? "  :: " + string.Join(" / ", r.msgs.Take(6)) : "")}");
            }

            runner.Hint = hint; runner.StopOnFail = stop; runner.Autopilot = auto; runner.DrillId = drillPref;
            Finish(failed ? 1 : 0);
        }

        sealed class Result
        {
            public int player, bots;
            public float t;
            public bool finished;
            public string firstPlayerMsg = "";
            public List<string> msgs = new List<string>();
        }

        IEnumerator RunInner(PracticeRunner runner, string drill, Result res, bool park)
        {
            runner.DrillId = drill;
            runner.Retry();
            float wait = 0;
            while (runner.Sim == null && wait < 5) { wait += Time.unscaledDeltaTime; yield return null; }
            Sim sim = runner.Sim;
            if (sim == null) { res.msgs.Add("did not start"); yield break; }
            gameSpeed?.SetValue(FightTimeline.Instance, speed);
            // endTime grows while the drill runs (mechanics schedule their parts when they start)
            while (runner.Sim == sim && !runner.Ended && sim.t < sim.endTime + 15f)
            {
                if (park)
                {
                    var tf = runner.spotSelector.player.characterState.transform;
                    Vector3 w = runner.ToWorld(new Vec(0, 0));
                    w.y = tf.position.y;
                    tf.position = w;
                }
                yield return null;
            }
            res.finished = runner.Ended;
            res.t = sim.t;
            res.player = sim.Player.fails;
            res.bots = sim.actors.Where(a => !a.isPlayer).Sum(a => a.fails);
            res.msgs = sim.log.Where(e => e.kind == LogKind.Fail || e.kind == LogKind.PlayerFail).Select(e => $"{e.t:0.0} {e.msg}").ToList();
            res.firstPlayerMsg = sim.log.FirstOrDefault(e => e.kind == LogKind.PlayerFail)?.msg ?? "";
            gameSpeed?.SetValue(FightTimeline.Instance, 1f);
        }

        void Log(string s)
        {
            Debug.Log("[PracticeSelftest] " + s);
            report.AppendLine(s);
        }

        void Finish(int code)
        {
            Log(code == 0 ? "ALL OK" : $"EXIT {code}");
            if (!string.IsNullOrEmpty(reportPath)) File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
            else UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}

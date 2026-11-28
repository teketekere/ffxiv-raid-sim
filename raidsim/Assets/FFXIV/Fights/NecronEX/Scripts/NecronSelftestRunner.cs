// Play-mode self-test for the Necron EX trial (counterpart of ffxiv-sim's `npm run selftest`).
// Runs every Memento Mori variant (light side x hand row) with bots only and logs which bots took damage.
// A negative control (bots ignore the mechanic) runs first and must produce hits, so a pass is not vacuous.
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.UI;

namespace ffxivsim.NecronEX
{
    public class NecronSelftestRunner : MonoBehaviour
    {
        public float speed = 4f;
        public float runLength = 17f;   // game seconds per variant (2 s lead-in + mechanic)

        static readonly string[] RoleNames = { "MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4" };

        FightTimeline ft;
        NecronMementoMoriMechanic mech;
        List<string> lastHits;

        IEnumerator Start()
        {
            // Let the scene finish its own delayed setup (SpotSelector re-selects after ~1.1 s).
            yield return new WaitForSecondsRealtime(2f);

            ft = FightTimeline.Instance;
            mech = FindFirstObjectByType<NecronMementoMoriMechanic>(FindObjectsInactive.Include);
            if (ft == null || mech == null || mech.spotSelector == null)
            {
                Finish(2, "[NecronSelftest] FightTimeline, NecronMementoMoriMechanic or its SpotSelector missing");
                yield break;
            }

            var report = new StringBuilder("[NecronSelftest] results\n");
            int failures = 0;

            // Negative control: bots stand still, so the center line / hands must hit someone.
            mech.botsIgnoreMechanic = true;
            mech.log = true;
            StartCoroutine(DumpPositions(7f));
            yield return RunVariant(-1, 2);
            mech.botsIgnoreMechanic = false;
            mech.log = false;
            bool controlHit = lastHits.Count > 0;
            report.AppendLine($"  {(controlHit ? "OK  " : "FAIL")} control (bots ignore mechanic) -> hits: {(controlHit ? string.Join(" ", lastHits) : "none")}");
            if (!controlHit)
                failures++;

            // Negative control 2: no slide for the hands. With the light hand on the front row the dark side
            // has a hand on the middle row, where the tanks stand in the basic spread.
            mech.botsSkipAdjust = true;
            yield return RunVariant(-1, 0);
            mech.botsSkipAdjust = false;
            bool tanksHit = lastHits.Exists(h => h.StartsWith("MT")) && lastHits.Exists(h => h.StartsWith("ST"));
            report.AppendLine($"  {(tanksHit ? "OK  " : "FAIL")} control (no slide for hands) -> hits: {(lastHits.Count > 0 ? string.Join(" ", lastHits) : "none")}");
            if (!tanksHit)
                failures++;

            foreach (int side in new[] { -1, 1 })
            {
                for (int slot = 0; slot < mech.handRows.Length; slot++)
                {
                    yield return RunVariant(side, slot);
                    string label = $"white={(side < 0 ? "W" : "E")} slot={slot}";
                    report.AppendLine(lastHits.Count == 0 ? $"  OK   {label}" : $"  FAIL {label}: {string.Join(" ", lastHits)}");
                    if (lastHits.Count > 0)
                        failures++;
                }
            }

            report.AppendLine(failures == 0 ? "[NecronSelftest] ALL OK" : $"[NecronSelftest] {failures} check(s) failed");
            Finish(failures == 0 ? 0 : 1, report.ToString());
        }

        IEnumerator RunVariant(int side, int slot)
        {
            mech.forceLightSide = side;
            mech.forceLightSlot = slot;
            SpotSelector spots = mech.spotSelector;

            ParkPlayer();
            var bots = new List<(int role, CharacterState cs, long hp)>();
            for (int r = 0; r < 8 && r < spots.bots.Length; r++)
            {
                if (spots.bots[r] != null && spots.bots[r].gameObject.activeInHierarchy)
                    bots.Add((r, spots.bots[r].state, spots.bots[r].state.health));
            }

            ft.StartTimeline();
            Time.timeScale = speed;   // after StartTimeline; ResetTimeline puts it back to 1
            yield return new WaitForSeconds(runLength);

            lastHits = new List<string>();
            foreach (var b in bots)
                if (b.cs.dead || b.cs.health < b.hp)
                    lastHits.Add($"{RoleNames[b.role]}({b.hp}->{b.cs.health}{(b.cs.dead ? ",dead" : "")})");

            ft.ResetTimeline(0f);
            yield return new WaitForSecondsRealtime(1f);
        }

        IEnumerator DumpPositions(float after)
        {
            yield return new WaitForSeconds(after);
            var sb = new StringBuilder("[NecronSelftest] positions");
            sb.Append($" arenaOffset={ft.arenaOffset}");
            SpotSelector spots = mech.spotSelector;
            for (int r = 0; r < spots.bots.Length; r++)
                if (spots.bots[r] != null)
                    sb.Append($"\n  {RoleNames[r]} active={spots.bots[r].gameObject.activeInHierarchy} pos={spots.bots[r].transform.position} tag={spots.bots[r].tag} hp={spots.bots[r].state.health}");
            Debug.Log(sb.ToString());
        }

        // Keep the (idle) player out of the AoEs so only bots are judged.
        void ParkPlayer()
        {
            if (ft.player != null)
                ft.player.transform.position = ft.arenaOffset + new Vector3(0f, ft.player.transform.position.y, -40f);
        }

        void Finish(int code, string message)
        {
            Time.timeScale = 1f;
            Debug.Log(message);
#if UNITY_EDITOR
            if (Application.isBatchMode)
                UnityEditor.EditorApplication.Exit(code);
#endif
        }
    }
}

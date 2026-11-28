// Necron EX (極永遠の闇) — メメント・モリ + 闇の一撃 (ルクレ式)
// Ported from ffxiv-sim src/necron/mechanics.ts (mementoMori) as a code-driven trial.
// Local-only experiment; not intended for upstream.
//
// Coordinates follow ffxiv-sim: V(x, y) with x = east, y = south, arena 30x30, boss at the north edge.
// Unity: X = east, Z = north, so V(x, y) -> (x, 0, -y) + arenaOffset. Yaw 0 = north, 90 = east (same as ffxiv-sim's rect dir).
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.Mechanics;
using dev.susybaka.raidsim.UI;
using static dev.susybaka.raidsim.Core.GlobalData;

namespace ffxivsim.NecronEX
{
    public class NecronMementoMoriMechanic : FightMechanic
    {
        [Header("References")]
        public CharacterState boss;
        [Tooltip("Bots in role order MT, ST, H1, H2, D1, D2, D3, D4 come from SpotSelector.bots.")]
        public SpotSelector spotSelector;
        [Tooltip("Line AoE prefab: root has a BoxCollider + DamageTrigger and extends along local +Z from its origin.")]
        public GameObject lineAoePrefab;
        public float prefabBaseWidth = 5.4f;
        public float prefabBaseLength = 22f;

        [Header("Arena (ffxiv-sim units)")]
        public float halfWidth = 15f;
        public float halfHeight = 15f;

        [Header("Timing (seconds from trigger)")]
        public float castTime = 5f;         // メメント・モリ cast; center line resolves at the end
        public float smiteStart = 8f;       // 闇の一撃 cast start
        public float smiteEnd = 13f;        // 闇の一撃 resolves; hands fire slightly before

        [Header("Shapes")]
        public float laneHalfWidth = 5f;    // center column = field split in 3
        public float handWidth = 6f;
        public float[] handRows = { -12f, -6f, 0f, 6f, 12f };

        [Header("Debug")]
        [Tooltip("-1 = west, 1 = east, 0 = random")] public int forceLightSide = 0;
        [Tooltip("-1 = random")] public int forceLightSlot = -1;
        [Tooltip("Self-test negative control: bots stay where they are.")] public bool botsIgnoreMechanic = false;
        [Tooltip("Self-test negative control: bots keep the basic spread and never slide for the hands.")] public bool botsSkipAdjust = false;

        // Role indices in SpotSelector order
        const int MT = 0, ST = 1, H1 = 2, H2 = 3, D1 = 4, D2 = 5, D3 = 6, D4 = 7;
        // 白(6人): rows D1 D2 / H1 H2 / D3 D4 ; 黒: MT ST
        static readonly int[][] LightRows = { new[] { D1, D2 }, new[] { H1, H2 }, new[] { D3, D4 } };

        readonly List<GameObject> spawned = new List<GameObject>();
        readonly Transform[] botTargets = new Transform[8];
        Coroutine routine;

        public override void TriggerMechanic(ActionInfo actionInfo)
        {
            if (!CanTrigger(actionInfo))
                return;
            Cleanup();
            routine = StartCoroutine(Run());
        }

        public override void InterruptMechanic(ActionInfo actionInfo)
        {
            base.InterruptMechanic(actionInfo);
            Cleanup();
        }

        void Cleanup()
        {
            if (routine != null)
                StopCoroutine(routine);
            routine = null;
            foreach (GameObject go in spawned)
                if (go != null)
                    Destroy(go);
            spawned.Clear();
            for (int i = 0; i < botTargets.Length; i++)
            {
                if (botTargets[i] == null)
                    continue;
                AIController bot = BotFor(i);
                if (bot != null && bot.botTimeline != null && bot.botTimeline.currentTarget == botTargets[i])
                    bot.botTimeline.currentTarget = null;
                Destroy(botTargets[i].gameObject);
                botTargets[i] = null;
            }
        }

        IEnumerator Run()
        {
            elapsed = 0f;
            floorY = DetectFloorY();
            int lx = forceLightSide != 0 ? Mathf.Sign(forceLightSide) > 0 ? 1 : -1 : (Random.value < 0.5f ? -1 : 1);
            int lightSlot = forceLightSlot >= 0 ? Mathf.Clamp(forceLightSlot, 0, handRows.Length - 1) : Random.Range(0, handRows.Length);

            Post($"メメント・モリ: 白 = {(lx < 0 ? "西" : "東")} (6人) / 黒 = {(lx < 0 ? "東" : "西")} (タンク)");
            spawned.Add(MakeGlow(lx, true));
            spawned.Add(MakeGlow(-lx, false));

            // 0.4s: basic spread
            yield return Until(0.4f);
            PlanAll(r => Pos(r, lx, lightSlot, false));

            // 1s: center line telegraph, resolves at end of cast
            yield return Until(1f);
            SpawnLine(V(0f, -halfHeight - 4f), 180f, halfHeight * 2f + 8f, laneHalfWidth * 2f, castTime - 1f, "メメント・モリ (中央直線)");

            // end + 1.3s: hands from the center lane outward
            yield return Until(castTime + 1.3f);
            float handsFire = smiteEnd - 0.5f;
            for (int k = 0; k < handRows.Length; k++)
            {
                int side = k == lightSlot ? lx : -lx;
                SpawnLine(V(side * laneHalfWidth, handRows[k]), side > 0 ? 90f : 270f, halfWidth, handWidth, handsFire - elapsed, "メメント・モリ (手の直線)");
            }
            Post($"手: 白側の {RowName(lightSlot)} に 1 本 → 黒側はその段だけ安地");

            // hands visible: adjust positions (slide forward/back)
            yield return Until(castTime + 1.4f);
            if (!botsSkipAdjust)
                PlanAll(r => Pos(r, lx, lightSlot, true));

            yield return Until(smiteStart);
            Post("闇の一撃: 全員に大きめの円 (散開のまま)");

            yield return Until(smiteEnd + 1.5f);
            Cleanup();
        }

        float elapsed;

        // Advances elapsed using FightTimeline.deltaTime (respects pause / timescale) until it reaches target.
        IEnumerator Until(float target)
        {
            while (elapsed < target)
            {
                elapsed += FightTimeline.deltaTime;
                yield return null;
            }
        }

        // ---- positions (ported 1:1 from ffxiv-sim) ----

        static float ColX(int side, int col) => side < 0 ? (col == 0 ? -14.4f : -5.7f) : (col == 0 ? 5.7f : 14.4f);

        float[] LightRowY(int lightSlot, bool adjusted)
        {
            if (!adjusted)
                return new[] { -14.2f, 0f, 14.2f };
            float[][] table =
            {
                new[] { -8.2f, 1.2f, 14.2f },   // front row hand: DPS slide back, healers a bit back
                new[] { -14.2f, 0f, 14.2f },
                new[] { -14.2f, -5f, 14.2f },   // middle row hand: healers slide forward
                new[] { -14.2f, 0f, 14.2f },
                new[] { -14.2f, -1.2f, 8.2f },
            };
            return table[lightSlot];
        }

        Vector2 Pos(int role, int lx, int lightSlot, bool adjusted)
        {
            if (role == MT || role == ST)
                return new Vector2(ColX(-lx, role == MT ? 0 : 1), adjusted ? handRows[lightSlot] : 0f);
            float[] rows = LightRowY(lightSlot, adjusted);
            for (int row = 0; row < LightRows.Length; row++)
            {
                int col = System.Array.IndexOf(LightRows[row], role);
                if (col >= 0)
                    return new Vector2(ColX(lx, col), rows[row]);
            }
            return Vector2.zero;
        }

        // ---- helpers ----

        Vector3 Center => FightTimeline.Instance != null ? FightTimeline.Instance.arenaOffset : Vector3.zero;
        // Floor height of the party (A8S's floor is at ~0.96, not at arenaOffset.y); set when the mechanic starts.
        float floorY;
        Vector3 V(float x, float y) => new Vector3(Center.x + x, floorY, Center.z - y);

        float DetectFloorY()
        {
            for (int r = 0; r < 8; r++)
            {
                AIController bot = BotFor(r);
                if (bot != null)
                    return bot.transform.position.y;
            }
            return FightTimeline.Instance != null && FightTimeline.Instance.player != null ? FightTimeline.Instance.player.transform.position.y : Center.y;
        }
        static string RowName(int k) => new[] { "最前段", "2段目", "中段", "4段目", "最後段" }[k];

        AIController BotFor(int role)
        {
            if (spotSelector == null || spotSelector.bots == null || role >= spotSelector.bots.Length)
                return null;
            AIController bot = spotSelector.bots[role];
            return bot != null && bot.gameObject.activeInHierarchy ? bot : null;
        }

        void PlanAll(System.Func<int, Vector2> pos)
        {
            if (botsIgnoreMechanic)
                return;
            for (int r = 0; r < 8; r++)
            {
                AIController bot = BotFor(r);
                if (bot == null || bot.botTimeline == null)
                    continue;
                if (botTargets[r] == null)
                    botTargets[r] = new GameObject($"MementoMori_Target_{r}").transform;
                Vector2 p = pos(r);
                botTargets[r].position = V(p.x, p.y);
                bot.botTimeline.currentTarget = botTargets[r];
            }
        }

        void SpawnLine(Vector3 origin, float yaw, float length, float width, float resolveIn, string name)
        {
            if (lineAoePrefab == null)
            {
                Debug.LogError("[NecronMementoMori] lineAoePrefab is not assigned", this);
                return;
            }
            Transform parent = FightTimeline.Instance != null ? FightTimeline.Instance.mechanicParent : null;
            GameObject go = Instantiate(lineAoePrefab, origin, Quaternion.Euler(0f, yaw, 0f), parent);
            go.transform.localScale = new Vector3(width / prefabBaseWidth, 1f, length / prefabBaseLength);
            go.name = name;
            if (go.TryGetComponent(out DamageTrigger dt))
            {
                dt.owner = boss;
                dt.damageName = name;
                dt.visualDelay = 0f;
                dt.triggerDelay = Mathf.Max(0.05f, resolveIn);
                dt.triggerDelayVariance = 0f;
                dt.onHit.AddListener(cs => Debug.Log($"[NecronMementoMori] {name} hit {cs?.characterName}"));
                // The prefab has initializeOnStart off; SpawnDamageTriggerMechanic arms it the same way.
                dt.log = log;
                dt.Initialize();
            }
            if (log && go.TryGetComponent(out Collider col))
            {
                Physics.SyncTransforms();
                Debug.Log($"[NecronMementoMori] spawned {name} bounds center={col.bounds.center} size={col.bounds.size} resolveIn={resolveIn:F2}");
            }
            spawned.Add(go);
        }

        GameObject MakeGlow(int side, bool light)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = light ? "MementoMori_Light" : "MementoMori_Dark";
            float w = halfWidth - laneHalfWidth;
            q.transform.position = V(side * (laneHalfWidth + w / 2f), 0f) + Vector3.up * 0.02f;
            q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(w, halfHeight * 2f, 1f);
            Shader shader = Shader.Find("Sprites/Default");
            Material m = new Material(shader);
            m.color = light ? new Color(1f, 1f, 1f, 0.18f) : new Color(0.25f, 0f, 0.45f, 0.35f);
            q.GetComponent<MeshRenderer>().sharedMaterial = m;
            return q;
        }

        void Post(string text)
        {
            ChatHandler.Instance.PostSystem(text);
            if (log)
                Debug.Log($"[NecronMementoMori] {text}", this);
        }
    }
}

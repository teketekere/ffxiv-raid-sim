// Runs a ported ffxiv-sim drill inside a raidsim fight scene.
//  - raidsim's 開始 / リセット (FightTimeline onPlay / onReset) start and stop the run.
//  - The sim reads the real positions of the player and the bots every frame, judges the
//    mechanics geometrically and tells each bot where to walk (BotTimeline.currentTarget).
//  - Misses are shown as banners / chat lines and deal non-lethal damage, so practice never
//    stops because somebody died.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using dev.susybaka.raidsim.Bots;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.Inputs;
using dev.susybaka.raidsim.UI;
using static dev.susybaka.raidsim.Core.GlobalData;

namespace ffxivsim.Practice
{
    [DefaultExecutionOrder(500)]
    public sealed class PracticeRunner : MonoBehaviour
    {
        public const string PauseLabel = "pause_fight_button"; // same label as raidsim's pause button
        const string Pref = "ffxivsim.practice.";

        [Tooltip("PracticeFights id")] public string fightId = "necron";
        public CharacterState boss;
        public SpotSelector spotSelector;
        [Tooltip("Fraction of max HP taken per miss (never lethal)")] public float missDamage = 0.3f;
        [Tooltip("Fraction of max HP regenerated per second")] public float regenPerSecond = 0.03f;
        public bool log;

        public static PracticeRunner Instance { get; private set; }
        public static KeyCode RetryKey { get; private set; } = KeyCode.R;
        public static string RetryKeyLabel => RetryKey.ToString();
        public static KeyCode AntiKbKey { get; private set; } = KeyCode.T;

        public PracticeFight Fight { get; private set; }
        public Sim Sim => sim;
        public bool Ended { get; private set; }
        public bool TimelinePlaying => FightTimeline.Instance != null && FightTimeline.Instance.playing;
        public bool Paused => FightTimeline.Instance != null && FightTimeline.Instance.paused;

        public string DrillId
        {
            get => PlayerPrefs.GetString(Pref + fightId + ".drill", "full");
            set => PlayerPrefs.SetString(Pref + fightId + ".drill", value);
        }
        public bool Hint { get => PlayerPrefs.GetInt(Pref + "hint", 1) == 1; set => PlayerPrefs.SetInt(Pref + "hint", value ? 1 : 0); }
        public bool StopOnFail { get => PlayerPrefs.GetInt(Pref + "stop", 0) == 1; set => PlayerPrefs.SetInt(Pref + "stop", value ? 1 : 0); }
        public bool Autopilot { get => PlayerPrefs.GetInt(Pref + "auto", 0) == 1; set => PlayerPrefs.SetInt(Pref + "auto", value ? 1 : 0); }

        Sim sim, idle;
        Vector3 center;
        float floorY;
        bool origCircle;
        Vector3 origBounds;
        Arena appliedArena;
        readonly Transform[] targets = new Transform[8];
        readonly int[] seenFails = new int[8];
        int seenLog;
        float regenAcc;
        Vector3 lastAutoPos;
        bool haveAutoPos;
        PracticeRenderer view;
        PracticeHud hud;
        PracticePanel panel;
        Camera cam;

        // ---- coordinates: sim (x east, y south) <-> world (x east, z north) ----
        public Vector3 ToWorld(Vec v) => new Vector3(center.x + v.x, floorY, center.z - v.y);
        public Vec ToSim(Vector3 p) => new Vec(p.x - center.x, center.z - p.z);

        void Awake()
        {
            Instance = this;
            Fight = PracticeFights.Find(fightId);
            if (Fight == null)
            {
                Debug.LogError($"[Practice] unknown fight '{fightId}'");
                enabled = false;
                return;
            }
            Localization.JapaneseLocalization.EnsureFont();
        }

        void Start()
        {
            FightTimeline ft = FightTimeline.Instance;
            center = ft.arenaOffset;
            floorY = DetectFloorY();
            origCircle = ft.isCircle;
            origBounds = ft.arenaBounds;
            ft.onPlay.AddListener(OnPlay);
            ft.onReset.AddListener(OnReset);
            RetryKey = PickKey(KeyCode.F5, KeyCode.R, KeyCode.F5, KeyCode.F6);
            AntiKbKey = PickKey(KeyCode.F7, KeyCode.T, KeyCode.G, KeyCode.F7);

            var viewGo = new GameObject("[ffxivsim] PracticeView");
            view = viewGo.AddComponent<PracticeRenderer>();
            view.Init(ToWorld);

            Canvas canvas = UiKit.MakeCanvas("[ffxivsim] PracticeUI", 40);
            hud = new PracticeHud(canvas.transform);
            panel = new PracticePanel(canvas.transform, this);

            for (int i = 0; i < 8; i++)
            {
                targets[i] = new GameObject($"PracticeTarget_{(Role)i}").transform;
                targets[i].SetParent(transform, false);
            }

            idle = new Sim(Role.D1);
            Fight.setup(idle);
            foreach (var w in idle.waymarks)
            {
                GameObject native = GameObject.Find("Waymark_" + w.label);
                if (native != null && native.activeInHierarchy) view.skipWaymarks.Add(w.label);
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (FightTimeline.Instance != null)
            {
                FightTimeline.Instance.onPlay.RemoveListener(OnPlay);
                FightTimeline.Instance.onReset.RemoveListener(OnReset);
            }
        }

        /// <summary>The party's real run speed (raidsim characters run a bit slower than 6 y/s).</summary>
        float PartySpeed()
        {
            CharacterState cs = spotSelector != null ? spotSelector.player.characterState : null;
            if (cs == null) return Sim.MoveSpeed;
            float v = cs.defaultSpeed > 0 ? cs.defaultSpeed : cs.currentSpeed;
            return v > 0.5f ? v : Sim.MoveSpeed;
        }

        float DetectFloorY()
        {
            if (spotSelector != null)
                foreach (var b in spotSelector.bots)
                    if (b != null) return b.transform.position.y;
            return center.y;
        }

        /// <summary>First candidate key raidsim has not bound (without modifiers).</summary>
        static KeyCode PickKey(KeyCode fallback, params KeyCode[] candidates)
        {
            bool used(KeyCode k) => KeyBind.Keys != null && KeyBind.Keys.Values.Any(b => b != null && b.keyCode == k && !b.alt && !b.control && !b.shift);
            foreach (var k in candidates)
                if (!used(k)) return k;
            return fallback;
        }

        // ---- anti-knockback (アムレン / 堅実魔): browser version's "1" key ----
        public const float AntiKbDuration = 6f, AntiKbRecast = 120f;
        float antiKbReadyAt = -999f;
        public float AntiKbCooldown => sim == null ? 0 : Mathf.Max(0, antiKbReadyAt - sim.t);

        public void UseAntiKb()
        {
            if (sim == null || Ended || AntiKbCooldown > 0) return;
            sim.Player.markers["antikb"] = sim.t + AntiKbDuration;
            antiKbReadyAt = sim.t + AntiKbRecast;
            Chat($"<color=#7dff9a>アムレン / 堅実魔: {AntiKbDuration:0} 秒間ノックバック無効</color>");
        }

        // ---- roles ----

        public int CurrentRoleIndex()
        {
            if (spotSelector == null || spotSelector.bots == null) return 4;
            for (int i = 0; i < spotSelector.bots.Length; i++)
                if (spotSelector.bots[i] != null && !spotSelector.bots[i].gameObject.activeSelf) return i;
            return 4;
        }

        public void SetRole(int i)
        {
            if (spotSelector == null || TimelinePlaying) return;
            spotSelector.Select(i);
            // keep raidsim's own role dropdown in sync
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "ClockSpotSelection")
                    foreach (var d in t.GetComponentsInChildren<TMP_Dropdown>(true)) d.SetValueWithoutNotify(i);
        }

        Transform ActorTransform(int i)
        {
            AIController bot = spotSelector.bots[i];
            if (bot != null && bot.gameObject.activeSelf) return bot.transform;
            return spotSelector.player.characterState.transform;
        }

        CharacterState ActorState(int i) => ActorTransform(i).GetComponent<CharacterState>();

        // ---- run control ----

        public void Retry() => StartCoroutine(IE_Retry());

        IEnumerator IE_Retry()
        {
            FightTimeline ft = FightTimeline.Instance;
            if (ft.playing || sim != null)
            {
                ft.ResetTimeline(0f);
                yield return null;
                yield return null;
            }
            ft.StartTimeline();
        }

        public void TogglePause()
        {
            if (sim == null || Ended) return;
            FightTimeline.Instance.TogglePause(PauseLabel);
        }

        void OnPlay()
        {
            int ri = CurrentRoleIndex();
            Drill d = Fight.drills.Find(x => x.id == DrillId) ?? Fight.drills[0];
            Rng.Reseed((int)(FightTimeline.Instance.RngSeed % int.MaxValue));
            sim = new Sim((Role)ri) { externalMovement = true, autopilot = Autopilot, moveSpeed = PartySpeed() };
            Fight.setup(sim);
            d.build(sim);
            sim.onPlayerFail = _ =>
            {
                if (StopOnFail) FightTimeline.Instance.TogglePause(true, PauseLabel);
            };
            Ended = false;
            seenLog = 0;
            regenAcc = 0;
            haveAutoPos = false;
            antiKbReadyAt = -999f;
            for (int i = 0; i < 8; i++) seenFails[i] = 0;
            hud.HideResult();

            // start formation
            for (int i = 0; i < 8; i++)
                Teleport(ActorTransform(i), sim.actors[i].pos, 0f);
            if (boss != null)
                Teleport(boss.transform, sim.boss.pos, 180f);
            ApplyArena();
            PushPlans();
            Chat($"<color=#ffc45c>練習開始: {d.name} ({(Role)ri})</color>");
            if (log) Debug.Log($"[Practice] start {Fight.id}/{d.id} as {(Role)ri}, seed {Rng.Seed}");
        }

        void OnReset()
        {
            sim = null;
            Ended = false;
            view.Clear();
            hud.Hide();
            FightTimeline ft = FightTimeline.Instance;
            ft.isCircle = origCircle;
            ft.arenaBounds = origBounds;
            appliedArena = null;
        }

        void Teleport(Transform tf, Vec p, float yaw)
        {
            Vector3 w = ToWorld(p);
            w.y = tf.position.y;
            tf.position = w;
            tf.rotation = Quaternion.Euler(0, yaw, 0);
            var rb = tf.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = w;
                if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
            }
        }

        // ---- frame ----

        void Update()
        {
            HandleKeys();
            if (sim == null || Ended) return;
            float dt = FightTimeline.deltaTime;
            if (dt <= 0f) return;

            for (int i = 0; i < 8; i++)
            {
                Actor a = sim.actors[i];
                Vec p = ToSim(ActorTransform(i).position);
                if (G.Dist(p, a.pos) > 1e-3f) a.lastMoved = sim.t;
                a.pos = p;
            }
            sim.autopilot = Autopilot;
            sim.Step(dt, G.Zero);

            for (int i = 0; i < 8; i++)
                if (sim.actors[i].forcedThisFrame)
                {
                    Transform tf = ActorTransform(i);
                    Teleport(tf, sim.actors[i].pos, tf.eulerAngles.y);
                }
            ApplyArena();
            PushPlans();
            ProcessLog();
            ApplyMisses(dt);

            if (sim.Finished)
            {
                Ended = true;
                hud.ShowResult(sim);
                Chat($"<color=#ffc45c>練習終了: あなたのミス {sim.Player.fails} 回</color>");
            }
        }

        void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            if (sim != null)
            {
                if (!Ended && Autopilot) AutopilotPlayer();
                view.Draw(sim, Hint, cam);
                hud.Update(sim);
            }
            else
                view.Draw(idle, false, cam);
            panel.Refresh();
        }

        void HandleKeys()
        {
            bool retry = Input.GetKeyDown(RetryKey), kb = Input.GetKeyDown(AntiKbKey);
            if (!retry && !kb) return;
            GameObject sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (sel != null && sel.GetComponentInParent<TMP_InputField>() != null) return;
            if (retry) Retry();
            else UseAntiKb();
        }

        void PushPlans()
        {
            for (int i = 0; i < 8; i++)
            {
                AIController bot = spotSelector.bots[i];
                if (bot == null || !bot.gameObject.activeSelf || bot.botTimeline == null) continue;
                Actor a = sim.actors[i];
                Vec dest = a.PlanPos() ?? a.pos;
                Vector3 w = ToWorld(dest);
                w.y = bot.transform.position.y;
                targets[i].position = w;
                bot.botTimeline.currentTarget = targets[i];
            }
        }

        void AutopilotPlayer()
        {
            float dt = FightTimeline.deltaTime;
            Transform tf = spotSelector.player.characterState.transform;
            Vector3 cur = tf.position;
            bool userMoved = haveAutoPos && new Vector2(cur.x - lastAutoPos.x, cur.z - lastAutoPos.z).sqrMagnitude > 1e-6f;
            Vec? plan = sim.Player.PlanPos();
            if (!userMoved && plan.HasValue && dt > 0)
            {
                Vec p = ToSim(cur);
                Vec d = plan.Value - p;
                float l = d.Len, step = sim.moveSpeed * dt;
                if (l > 0.05f)
                {
                    Vec np = l <= step ? plan.Value : p + d * (step / l);
                    Teleport(tf, np, G.AngleOf(d));
                }
            }
            lastAutoPos = tf.position;
            haveAutoPos = true;
        }

        void ApplyArena()
        {
            if (ReferenceEquals(appliedArena, sim.arena)) return;
            appliedArena = sim.arena;
            FightTimeline ft = FightTimeline.Instance;
            // raidsim clamps characters to these bounds (same 0.5 y margin as the sim's walls)
            if (sim.arena.circle)
            {
                ft.isCircle = true;
                ft.arenaBounds = new Vector3(sim.arena.r - 0.5f, 0, sim.arena.r - 0.5f);
            }
            else
            {
                ft.isCircle = false;
                ft.arenaBounds = new Vector3(sim.arena.hw - 0.5f, 0, sim.arena.hh - 0.5f);
            }
        }

        void ProcessLog()
        {
            for (; seenLog < sim.log.Count; seenLog++)
            {
                LogEntry e = sim.log[seenLog];
                string ts = $"{Mathf.FloorToInt(e.t / 60)}:{Mathf.FloorToInt(e.t % 60):00}";
                switch (e.kind)
                {
                    case LogKind.PlayerFail: Chat($"<color=#ff6a6a>{ts} {e.msg}</color>"); break;
                    case LogKind.Fail: Chat($"<color=#d88c8c>{ts} {e.msg}</color>"); break;
                    case LogKind.Cast: Chat($"<color=#ffb347>{ts} {e.msg}</color>"); break;
                    default: Chat($"<color=#cfc2e8>{ts} {e.msg}</color>"); break;
                }
                if (log) Debug.Log($"[Practice] {ts} {e.kind} {e.msg}");
            }
        }

        void ApplyMisses(float dt)
        {
            regenAcc += dt;
            bool regen = regenAcc >= 1f;
            if (regen) regenAcc -= 1f;
            for (int i = 0; i < 8; i++)
            {
                CharacterState cs = ActorState(i);
                if (cs == null) continue;
                Actor a = sim.actors[i];
                long max = cs.currentMaxHealth > 0 ? cs.currentMaxHealth : cs.health;
                while (seenFails[i] < a.fails)
                {
                    seenFails[i]++;
                    long dmg = System.Math.Min(cs.health - 1, (long)(max * missDamage));
                    if (dmg > 0 && !cs.dead) cs.ModifyHealth(new Damage(dmg, true, "ミス"));
                }
                if (regen && !cs.dead && cs.health < max)
                    cs.ModifyHealth(new Damage(System.Math.Min(max - cs.health, (long)(max * regenPerSecond)), false, "回復"), false, true);
            }
        }

        static void Chat(string text)
        {
            if (ChatHandler.Instance != null) ChatHandler.Instance.PostSystem(text);
        }
    }
}

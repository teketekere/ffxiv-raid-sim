// Builds a practice scene for a PracticeFight from the A8S Gavel scene (8 players with a
// role SpotSelector and the full UI). The fight itself is driven by Custom/Practice (a port of
// the browser practice tool), so the scene only needs the arena, the party, a stand-in boss
// and a PracticeRunner. Used by the per-fight builders (NecronEX/Editor, EnuoEX/Editor).
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;
using dev.susybaka.raidsim.Bots;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.UI;
using static dev.susybaka.raidsim.Core.FightTimeline;

namespace ffxivsim.Practice.EditorTools
{
    public sealed class PracticeSceneSpec
    {
        public PracticeFight fight;
        /// <summary>Boss name shown on the nameplate (English, the localizer translates it).</summary>
        public string bossName;
        public Vec bossPos;
        public float bossYaw = 180f;
        /// <summary>Scale of the stand-in boss (Brute Justice is big; a boss in the middle hides the floor).</summary>
        public float bossScale = 1f;
        public string timelineName, timelineAbbreviation;
        public bool isCircle;
        /// <summary>circle: x = radius; square: x / z half sizes.</summary>
        public Vector3 arenaBounds;
    }

    public static class PracticeSceneBuilder
    {
        const string SourceScene = "Assets/FFXIV/Fights/A8S/Scenes/gavel.unity";
        const string SourceBoss = "Boss_Brute_Justice";

        public static void Build(PracticeSceneSpec spec)
        {
            string target = spec.fight.scenePath;
            EnsureFolder(System.IO.Path.GetDirectoryName(target).Replace('\\', '/'));

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                // Overwrite the file in place so the scene keeps its .meta / GUID across rebuilds.
                System.IO.File.Copy(SourceScene, target, true);
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
            }
            else if (!AssetDatabase.CopyAsset(SourceScene, target))
                throw new System.Exception($"Could not copy {SourceScene}");
            var scene = EditorSceneManager.OpenScene(target, OpenSceneMode.Single);

            FightTimeline ft = Object.FindFirstObjectByType<FightTimeline>(FindObjectsInactive.Include);
            if (ft == null)
                throw new System.Exception("FightTimeline not found in copied scene");

            // 1) Strip the A8S fight logic: mechanic objects and all bot waypoints.
            Transform fightMechanics = ft.transform.Find("FightMechanics");
            if (fightMechanics != null)
                for (int i = fightMechanics.childCount - 1; i >= 0; i--)
                    Object.DestroyImmediate(fightMechanics.GetChild(i).gameObject);

            foreach (BotTimeline bt in Object.FindObjectsByType<BotTimeline>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bt.events = new List<BotTimeline.BotEvent>();
                EditorUtility.SetDirty(bt);
            }

            // 2) Enemies: keep only the stand-in boss, drop the adds and their pre-placed AoEs.
            GameObject mechanicsRoot = GameObject.Find("Mechanics");
            if (mechanicsRoot != null)
                foreach (Transform child in mechanicsRoot.transform)
                    child.gameObject.SetActive(false);
            CharacterState boss = null;
            foreach (CharacterState cs in Object.FindObjectsByType<CharacterState>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cs.transform.parent == null || cs.transform.parent.name != "Enemies")
                    continue;
                if (cs.gameObject.name == SourceBoss)
                    boss = cs;
                else
                    cs.gameObject.SetActive(false);
            }
            if (boss == null)
                throw new System.Exception("Boss not found");
            boss.characterName = spec.bossName;
            boss.characterLevel = 100;
            boss.transform.position = new Vector3(ft.arenaOffset.x + spec.bossPos.x, boss.transform.position.y, ft.arenaOffset.z - spec.bossPos.y);
            boss.transform.rotation = Quaternion.Euler(0f, spec.bossYaw, 0f);
            boss.transform.localScale *= spec.bossScale;
            EditorUtility.SetDirty(boss);

            if (ft.enemyList != null)
            {
                ft.enemyList.members.RemoveAll(m => m.characterState == null || !m.characterState.gameObject.activeSelf);
                EditorUtility.SetDirty(ft.enemyList);
            }

            // 3) Arena.
            ft.timelineName = spec.timelineName;
            ft.timelineAbbreviation = spec.timelineAbbreviation;
            ft.isCircle = spec.isCircle;
            ft.arenaBounds = spec.arenaBounds;
            ft.timelineLevel = 100;

            // 3b) Field markers: move raidsim's own markers to the fight's spots (minimap follows).
            var probe = new Sim(Role.D1);
            spec.fight.setup(probe);
            foreach (Waymark w in probe.waymarks)
                foreach (GameObject g in FindAllByName("Waymark_" + w.label))
                {
                    g.transform.position = new Vector3(ft.arenaOffset.x + w.pos.x, g.transform.position.y, ft.arenaOffset.z - w.pos.y);
                    EditorUtility.SetDirty(g.transform);
                }

            // 3c) UI: drop the A8S-only selectors, relabel the spot selector to roles, rename the boss plate.
            foreach (string n in new[] { "RegulatorLabel", "RegulatorSelection", "DebuffLabel", "DebuffSelection" })
                foreach (GameObject g in FindAllByName(n))
                    g.SetActive(false);
            foreach (GameObject g in FindAllByName("ClockSpotLabel"))
                foreach (TMP_Text t in g.GetComponentsInChildren<TMP_Text>(true))
                {
                    t.text = "Your role:";
                    EditorUtility.SetDirty(t);
                }
            foreach (GameObject g in FindAllByName("ClockSpotSelection"))
                foreach (TMP_Dropdown d in g.GetComponentsInChildren<TMP_Dropdown>(true))
                {
                    d.options = new List<TMP_Dropdown.OptionData>();
                    foreach (string r in new[] { "MT", "ST", "H1", "H2", "D1", "D2", "D3", "D4" })
                        d.options.Add(new TMP_Dropdown.OptionData(r));
                    d.RefreshShownValue();
                    EditorUtility.SetDirty(d);
                }
            foreach (TMP_Text t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.text != null && t.text.Contains("Brute Justice"))
                {
                    t.text = t.text.Replace("<b>Lv60</b>", "<b>Lv100</b>").Replace("Brute Justice", spec.bossName);
                    EditorUtility.SetDirty(t);
                }

            SpotSelector spots = Object.FindFirstObjectByType<SpotSelector>(FindObjectsInactive.Include);
            if (spots == null)
                throw new System.Exception("SpotSelector not found");
            spots.aoz = false;   // A8S names bots "BLU n"; use the normal bot-name setting instead
            EditorUtility.SetDirty(spots);

            // 4) The practice runner (all mechanics are code-driven).
            var go = new GameObject("[ffxivsim] Practice");
            var runner = go.AddComponent<PracticeRunner>();
            runner.fightId = spec.fight.id;
            runner.boss = boss;
            runner.spotSelector = spots;

            // 5) Timeline: one long event so raidsim keeps "playing" (UI locked) until リセット.
            ft.events = new List<TimelineEvent>
            {
                new TimelineEvent("Practice", 3600f, new List<RandomEventPool>(), new List<TimelineCharacterEvent>()),
            };
            EditorUtility.SetDirty(ft);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PracticeSceneBuilder] Built {target}");
        }

        static List<GameObject> FindAllByName(string name)
        {
            var found = new List<GameObject>();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == name)
                    found.Add(t.gameObject);
            return found;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}

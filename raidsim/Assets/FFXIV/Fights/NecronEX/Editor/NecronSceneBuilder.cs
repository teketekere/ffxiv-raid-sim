// Builds the 極永遠の闇 (Necron EX) practice scene from the A8S Gavel scene
// (square arena, 8 players with SpotSelector, full UI). The fight itself is driven by
// Custom/Practice (a port of the browser practice tool), so the scene only needs the
// arena, the party, the boss and a PracticeRunner.
// Menu: Tools > Necron EX > Build Practice Scene
// Batch: Unity.exe -batchmode -quit -projectPath <raidsim> -executeMethod ffxivsim.NecronEX.EditorTools.NecronSceneBuilder.Build
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;
using dev.susybaka.raidsim.Bots;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.UI;
using ffxivsim.Practice;
using static dev.susybaka.raidsim.Core.FightTimeline;

namespace ffxivsim.NecronEX.EditorTools
{
    public static class NecronSceneBuilder
    {
        const string Root = "Assets/FFXIV/Fights/NecronEX";
        const string SourceScene = "Assets/FFXIV/Fights/A8S/Scenes/gavel.unity";
        const string BossName = "Boss_Brute_Justice";

        static string TargetScene => Practice.Necron.NecronFight.Def.scenePath;

        [MenuItem("Tools/Necron EX/Build Practice Scene")]
        public static void Build()
        {
            EnsureFolder(Root + "/Scenes");

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TargetScene) != null)
            {
                // Overwrite the file in place so the scene keeps its .meta / GUID across rebuilds.
                System.IO.File.Copy(SourceScene, TargetScene, true);
                AssetDatabase.ImportAsset(TargetScene, ImportAssetOptions.ForceUpdate);
            }
            else if (!AssetDatabase.CopyAsset(SourceScene, TargetScene))
                throw new System.Exception($"Could not copy {SourceScene}");
            var scene = EditorSceneManager.OpenScene(TargetScene, OpenSceneMode.Single);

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

            // 2) Enemies: keep only the boss (Brute Justice stands in for Necron), drop the adds and their pre-placed AoEs.
            GameObject mechanicsRoot = GameObject.Find("Mechanics");
            if (mechanicsRoot != null)
                foreach (Transform child in mechanicsRoot.transform)
                    child.gameObject.SetActive(false);
            CharacterState boss = null;
            foreach (CharacterState cs in Object.FindObjectsByType<CharacterState>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cs.transform.parent == null || cs.transform.parent.name != "Enemies")
                    continue;
                if (cs.gameObject.name == BossName)
                    boss = cs;
                else
                    cs.gameObject.SetActive(false);
            }
            if (boss == null)
                throw new System.Exception("Boss not found");
            boss.characterName = "Necron";
            boss.characterLevel = 100;
            Vec bossPos = Practice.Necron.S.BOSS;
            boss.transform.position = new Vector3(ft.arenaOffset.x + bossPos.x, boss.transform.position.y, ft.arenaOffset.z - bossPos.y);
            boss.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            EditorUtility.SetDirty(boss);

            if (ft.enemyList != null)
            {
                ft.enemyList.members.RemoveAll(m => m.characterState == null || !m.characterState.gameObject.activeSelf);
                EditorUtility.SetDirty(ft.enemyList);
            }

            // 3) Arena: 30x30 square (the walls sit 0.5 y inside, like the browser version).
            ft.timelineName = "Necron EX";
            ft.timelineAbbreviation = "NECEX";
            ft.isCircle = false;
            ft.arenaBounds = new Vector3(14.5f, 0f, 14.5f);
            ft.timelineLevel = 100;

            // 3b) Field markers A-D: move raidsim's own markers to the Necron spots (minimap follows).
            var wm = new Dictionary<string, Vec>
            {
                ["A"] = Practice.Necron.S.WM_A, ["B"] = Practice.Necron.S.WM_B,
                ["C"] = Practice.Necron.S.WM_C, ["D"] = Practice.Necron.S.WM_D,
            };
            foreach (var kv in wm)
                foreach (GameObject g in FindAllByName("Waymark_" + kv.Key))
                {
                    g.transform.position = new Vector3(ft.arenaOffset.x + kv.Value.x, g.transform.position.y, ft.arenaOffset.z - kv.Value.y);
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
                    t.text = t.text.Replace("<b>Lv60</b>", "<b>Lv100</b>").Replace("Brute Justice", "Necron");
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
            runner.fightId = Practice.Necron.NecronFight.Def.id;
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
            Debug.Log($"[NecronSceneBuilder] Built {TargetScene}");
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

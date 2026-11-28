// Builds the Necron EX Memento Mori trial scene from the A8S Gavel scene (square arena, 8 players with SpotSelector, UI).
// Menu: Tools > Necron EX > Build Memento Mori Scene
// Batch: Unity.exe -batchmode -quit -projectPath <raidsim> -executeMethod ffxivsim.NecronEX.EditorTools.NecronSceneBuilder.BuildMementoMori
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using TMPro;
using dev.susybaka.raidsim.Actions;
using dev.susybaka.raidsim.Bots;
using dev.susybaka.raidsim.Characters;
using dev.susybaka.raidsim.Core;
using dev.susybaka.raidsim.Mechanics;
using dev.susybaka.raidsim.StatusEffects;
using dev.susybaka.raidsim.UI;
using static dev.susybaka.raidsim.Core.FightTimeline;

namespace ffxivsim.NecronEX.EditorTools
{
    public static class NecronSceneBuilder
    {
        const string Root = "Assets/FFXIV/Fights/NecronEX";
        const string SourceScene = "Assets/FFXIV/Fights/A8S/Scenes/gavel.unity";
        const string TargetScene = Root + "/Scenes/memento_mori.unity";
        const string SourceLine = "Assets/FFXIV/Fights/M8S/Mechanics/AOE_WealOfStoneLine.prefab";
        const string TargetLine = Root + "/Mechanics/AOE_NecronLine.prefab";
        const string BossName = "Boss_Brute_Justice";

        [MenuItem("Tools/Necron EX/Build Memento Mori Scene")]
        public static void BuildMementoMori()
        {
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/Mechanics");

            if (AssetDatabase.LoadAssetAtPath<GameObject>(TargetLine) == null && !AssetDatabase.CopyAsset(SourceLine, TargetLine))
                throw new System.Exception($"Could not copy {SourceLine}");
            GameObject linePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetLine);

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

            // 1) Strip the CODC fight logic: mechanic objects and all bot waypoints.
            Transform fightMechanics = ft.transform.Find("FightMechanics");
            if (fightMechanics != null)
                for (int i = fightMechanics.childCount - 1; i >= 0; i--)
                    Object.DestroyImmediate(fightMechanics.GetChild(i).gameObject);
            else
                fightMechanics = new GameObject("FightMechanics").transform;
            fightMechanics.SetParent(ft.transform, false);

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
            boss.transform.position = ft.arenaOffset + new Vector3(0f, boss.transform.position.y - ft.arenaOffset.y, 15f);
            boss.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            EditorUtility.SetDirty(boss);

            if (ft.enemyList != null)
            {
                ft.enemyList.members.RemoveAll(m => m.characterState == null || !m.characterState.gameObject.activeSelf);
                EditorUtility.SetDirty(ft.enemyList);
            }

            // 3) Arena: 30x30 square.
            ft.timelineName = "Necron EX: Memento Mori (trial)";
            ft.timelineAbbreviation = "NECEX";
            ft.isCircle = false;
            ft.arenaBounds = new Vector3(15f, 0f, 15f);
            ft.timelineLevel = 100;

            // 3b) UI: drop the A8S-only selectors, relabel the spot selector to roles, rename the boss plate.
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

            // 4) The code-driven mechanic.
            var go = new GameObject("NecronMementoMori");
            go.transform.SetParent(fightMechanics, false);
            var mech = go.AddComponent<NecronMementoMoriMechanic>();
            mech.mechanicName = "NecronEX_MementoMori";
            mech.boss = boss;
            mech.spotSelector = Object.FindFirstObjectByType<SpotSelector>(FindObjectsInactive.Include);
            mech.lineAoePrefab = linePrefab;
            if (mech.spotSelector != null)
            {
                mech.spotSelector.aoz = false;   // A8S names bots "BLU n"; use the normal bot-name setting instead
                EditorUtility.SetDirty(mech.spotSelector);
            }
            if (mech.spotSelector == null)
                Debug.LogWarning("[NecronSceneBuilder] SpotSelector not found; bots will not move.");

            // 5) Timeline: 2 s lead-in, then Memento Mori, then a long tail.
            ft.events = new List<TimelineEvent>
            {
                new TimelineEvent("Lead-in", 2f, new List<RandomEventPool>(), new List<TimelineCharacterEvent>()),
                new TimelineEvent("Memento Mori", 20f, new List<RandomEventPool>(), new List<TimelineCharacterEvent>
                {
                    new TimelineCharacterEvent
                    {
                        name = "Memento Mori",
                        giveBuffs = new StatusEffectData[0],
                        giveDebuffs = new StatusEffectData[0],
                        performCharacterActions = new CharacterAction[0],
                        triggerMechanics = new FightMechanic[] { mech },
                        onEvent = new UnityEvent(),
                        randomChecks = new RandomCheck[0],
                    }
                }),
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

// Builds the 極永遠の闇 (Necron EX) practice scene (A8S Gavel scene, square 30x30 arena,
// Brute Justice stands in for Necron). See Custom/Practice/Editor/PracticeSceneBuilder.cs.
// Menu: Tools > Necron EX > Build Practice Scene
// Batch: Unity.exe -batchmode -quit -projectPath <raidsim> -executeMethod ffxivsim.NecronEX.EditorTools.NecronSceneBuilder.Build
using UnityEditor;
using UnityEngine;
using ffxivsim.Practice.EditorTools;

namespace ffxivsim.NecronEX.EditorTools
{
    public static class NecronSceneBuilder
    {
        [MenuItem("Tools/Necron EX/Build Practice Scene")]
        public static void Build() => PracticeSceneBuilder.Build(new PracticeSceneSpec
        {
            fight = Practice.Necron.NecronFight.Def,
            bossName = "Necron",
            bossPos = Practice.Necron.S.BOSS,
            bossYaw = 180f,
            timelineName = "Necron EX",
            timelineAbbreviation = "NECEX",
            isCircle = false,
            // the walls sit 0.5 y inside, like the browser version
            arenaBounds = new Vector3(14.5f, 0f, 14.5f),
        });
    }
}

// Builds the 極エヌオー (Enuo EX) practice scene (A8S Gavel scene turned into a round
// arena of radius 20, Brute Justice stands in for Enuo in the middle, scaled down so the
// floor around it stays readable).
// See Custom/Practice/Editor/PracticeSceneBuilder.cs.
// Menu: Tools > Enuo EX > Build Practice Scene
// Batch: Unity.exe -batchmode -quit -projectPath <raidsim> -executeMethod ffxivsim.EnuoEX.EditorTools.EnuoSceneBuilder.Build
using UnityEditor;
using UnityEngine;
using ffxivsim.Practice;
using ffxivsim.Practice.EditorTools;

namespace ffxivsim.EnuoEX.EditorTools
{
    public static class EnuoSceneBuilder
    {
        [MenuItem("Tools/Enuo EX/Build Practice Scene")]
        public static void Build() => PracticeSceneBuilder.Build(new PracticeSceneSpec
        {
            fight = Practice.Enuo.EnuoFight.Def,
            bossName = "Enuo",
            bossPos = G.Zero,
            bossYaw = 180f,
            bossScale = 0.6f,
            timelineName = "Enuo EX",
            timelineAbbreviation = "ENUEX",
            isCircle = true,
            arenaBounds = new Vector3(Sim.ArenaR - 0.5f, 0f, 0f),
        });
    }
}

#nullable disable

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace EpochOfWar.Editor
{
    public static class EpochOfWarBuildUtility
    {
        public static readonly string[] CampaignBuildScenes =
        {
            "Assets/Scenes/WorldMap_Main.unity",
            "Assets/Scenes/Gate2_Thermopylae_Sandbox.unity",
            "Assets/Scenes/Era1_Alesia.unity",
            "Assets/Scenes/Era1_Boss_Cannae.unity",
            "Assets/Scenes/Era2_RainSiegeBridge.unity",
            "Assets/Scenes/Era2_BurningKeep.unity",
            "Assets/Scenes/Era2_Boss_Agincourt.unity",
            "Assets/Scenes/Era3_TheodosianWalls.unity",
            "Assets/Scenes/Era3_GoldenHorn.unity",
            "Assets/Scenes/Era3_Boss_StRomanus.unity",
            "Assets/Scenes/Era4_LaHayeSainte.unity",
            "Assets/Scenes/Era4_IronBridgeTrench.unity",
            "Assets/Scenes/Era4_Boss_Waterloo.unity",
            "Assets/Scenes/Tutorial_Ferry.unity"
        };

        [MenuItem("Tools/EpochOfWar/Build Windows x64 Standalone (Full Campaign)")]
        public static void BuildCampaignWindowsPlayer()
        {
            foreach (string scenePath in CampaignBuildScenes)
            {
                if (!File.Exists(scenePath))
                    throw new FileNotFoundException($"Required campaign scene missing before build: {scenePath}", scenePath);
            }

            PlayerSettings.companyName = "EpochOfWar";
            PlayerSettings.productName = "EpochOfWar";
            PlayerSettings.bundleVersion = "0.3.0-full-campaign";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string buildId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string outDir = Path.Combine(projectRoot, "Builds", $"EpochOfWar_FullCampaign_Win64_{buildId}");
            Directory.CreateDirectory(outDir);

            string exePath = Path.Combine(outDir, "EpochOfWar.exe");
            var options = new BuildPlayerOptions
            {
                scenes = CampaignBuildScenes.ToArray(),
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { "ARES_FULL_CAMPAIGN" },
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log($"[EpochOfWarBuildUtility] Full campaign result={summary.result} Size={summary.totalSize / (1024f * 1024f):F2} MB Errors={summary.totalErrors} Warnings={summary.totalWarnings} Output={exePath}");
            if (summary.result != BuildResult.Succeeded || !File.Exists(exePath))
                throw new InvalidOperationException($"Windows x64 build failed: result={summary.result}, errors={summary.totalErrors}");
        }
    }
}

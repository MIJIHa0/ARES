#nullable disable

using System;
using System.IO;
using EpochOfWar.Core;
using EpochOfWar.Rendering;
using EpochOfWar.WorldMap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Editor
{
    public static class OverhaulBatchRunner
    {
        private const string QaDir = @"C:\Users\Administrator\.gemini\antigravity\brain\17cb991d-b1ca-42be-b577-9acc0d77719c\qa_overhaul_v8";

        [MenuItem("Tools/EpochOfWar/Rebuild All Overhaul Scenes (Era2 Orleans + Era3 + Era4 + Ferry + WorldMap)")]
        public static void RebuildAllOverhaulScenes()
        {
            Debug.Log("[OverhaulBatchRunner] 1/5 Rebuilding Era 2 OrleansBridge (waterline arch seam fix)...");
            OrleansStageBuilderUtility.BuildAndWireOrleansStage();

            Debug.Log("[OverhaulBatchRunner] 2/5 Rebuilding Era 3 stages (Theodosian, GoldenHorn, StRomanus)...");
            Era3OverhaulBuilderUtility.BuildAllEra3();

            Debug.Log("[OverhaulBatchRunner] 3/5 Rebuilding Era 4 stages (LaHayeSainte, IronBridge, Waterloo)...");
            LateSceneBuilder.Build();

            Debug.Log("[OverhaulBatchRunner] 4/5 Rebuilding Tutorial_Ferry (V6 Open-Arch Harbor)...");
            FerryBuilder.Build();

            Debug.Log("[OverhaulBatchRunner] 5/5 Refreshing WorldMap_Main & BuildSettings...");
            var buildWm = typeof(WorldMapSceneBuilderUtility).GetMethod(
                "BuildWorldMapScene",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            buildWm?.Invoke(null, null);

            AssetDatabase.SaveAssets();
            Debug.Log("[OverhaulBatchRunner] ALL OVERHAUL SCENES REBUILT SUCCESSFULLY.");
        }

        [MenuItem("Tools/EpochOfWar/Build Standalone Windows Latest")]
        public static void BuildWindowsLatest()
        {
            var scenes = System.Linq.Enumerable.ToArray(
                System.Linq.Enumerable.Select(
                    System.Linq.Enumerable.Where(EditorBuildSettings.scenes, s => s.enabled),
                    s => s.path));
            var options = new BuildPlayerOptions
            {
                target = BuildTarget.StandaloneWindows64,
                scenes = scenes,
                locationPathName = "Builds/WindowsTrial_Latest/ARES.exe",
                extraScriptingDefines = new[] { "ARES_BALANCE_TRIAL" }
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"TRIAL BUILD LATEST {report.summary.result} errors={report.summary.totalErrors} warnings={report.summary.totalWarnings}");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Windows latest build failed");
        }

        [MenuItem("Tools/EpochOfWar/Capture All Overhaul 1080p GPU QA Screenshots")]
        public static void CaptureAllOverhaulQaScreenshots()
        {
            Directory.CreateDirectory(QaDir);

            CaptureStage("Assets/Scenes/Tutorial_Ferry.unity", new[]
            {
                ("01_Ferry_Start.png", 16f, 2.8f),
                ("02_Ferry_ArchBay.png", 66f, 2.6f),
                ("03_Ferry_MidCamp.png", 96f, 2.8f),
                ("04_Ferry_Beacon.png", 137f, 2.8f)
            });

            CaptureStage("Assets/Scenes/Era2_RainSiegeBridge.unity", new[]
            {
                ("05_Era2_Orleans_ArchWater.png", 44f, 3.0f)
            });

            CaptureStage("Assets/Scenes/Era3_TheodosianWalls.unity", new[]
            {
                ("06_Era3_Theodosian_V2.png", 252f, 3.6f)
            });

            CaptureStage("Assets/Scenes/Era3_GoldenHorn.unity", new[]
            {
                ("07_Era3_GoldenHorn_Fireship.png", 112f, 3.4f)
            });

            CaptureStage("Assets/Scenes/Era3_Boss_StRomanus.unity", new[]
            {
                ("08_Era3_Boss_StRomanus.png", 20f, 4.5f)
            });

            CaptureStage("Assets/Scenes/Era4_LaHayeSainte.unity", new[]
            {
                ("09_Era4_LaHayeSainte_Zone1.png", 26f, 3.9f),
                ("10_Era4_LaHayeSainte_Zone2.png", 122f, 3.9f),
                ("11_Era4_LaHayeSainte_Zone3.png", 210f, 3.9f)
            });

            CaptureStage("Assets/Scenes/Era4_IronBridgeTrench.unity", new[]
            {
                ("12_Era4_IronBridge_Zone1_Stairs.png", 64f, 2.2f),
                ("13_Era4_IronBridge_Zone2_Foundry.png", 148f, 3.2f),
                ("14_Era4_IronBridge_Zone3_Boss.png", 248f, 3.4f)
            });

            CaptureStage("Assets/Scenes/Era4_Boss_Waterloo.unity", new[]
            {
                ("15_Era4_Boss_Waterloo.png", 20f, 3.9f)
            });

            CaptureWorldMapEra4();
            Debug.Log($"[OverhaulBatchRunner] Captured all 1080p GPU QA screenshots to {QaDir}");
        }

        private static void CaptureStage(string scenePath, (string fileName, float camX, float camY)[] shots)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Camera cam = UnityEngine.Object.FindObjectOfType<Camera>();
            if (!cam)
                throw new InvalidOperationException($"No Camera found in {scenePath}");

            var director = UnityEngine.Object.FindObjectOfType<BattlefieldStageDirector>();
            if (director)
                director.SendMessage("OnEnable", SendMessageOptions.DontRequireReceiver);

            foreach (var (fileName, camX, camY) in shots)
            {
                cam.transform.position = new Vector3(camX, camY, -10f);
                if (director)
                    director.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
                RenderCameraToPng(cam, Path.Combine(QaDir, fileName), 1920, 1080);
            }
        }

        private static void CaptureWorldMapEra4()
        {
            string tempSave = Path.Combine(QaDir, "_qa_wm_e4.json");
            if (File.Exists(tempSave))
                File.Delete(tempSave);

            var run = new RunStateService(GameDataLoader.LoadAll(), tempSave);
            run.StartNewCampaign(seedOverride: 404);
            for (int i = 0; i < 3; i++)
                run.AdvanceToNextEra();
            run.SelectEraPreference(WorldMapNodeType.Blacksmith);
            run.State.gold = 950;
            run.TryBuyWeapon("wep_e4_cavalry_saber");
            run.TryBuyWeapon("wep_e4_blunderbuss");
            RunStateService.SetActiveForTests(run);
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);

            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/WorldMap_Main.unity", OpenSceneMode.Single);
                var controller = UnityEngine.Object.FindObjectOfType<WorldMapController>();
                var cam = UnityEngine.Object.FindObjectOfType<Camera>();
                controller.SendMessage("Awake");
                controller.SendMessage("Start");
                Canvas canvas = controller.GetComponentInChildren<Canvas>(true);
                controller.CloseActiveModal(checkSmokeTrigger: false);
                controller.SendMessage("RebuildTrackNodes");
                controller.RefreshAllVisuals();
                RenderCanvasToPng(cam, canvas, Path.Combine(QaDir, "16_WorldMap_Era4_Board.png"));

                controller.OpenBlacksmithModal(isPostBossVisit: false);
                RenderCanvasToPng(cam, canvas, Path.Combine(QaDir, "17_WorldMap_Era4_Blacksmith.png"));

                LocalizationService.SetLanguage(GameLanguage.En, persist: false);
                controller.OpenPostBossChoiceModal();
                RenderCanvasToPng(cam, canvas, Path.Combine(QaDir, "18_WorldMap_PostBossChoice_EN.png"));
                LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            }
            finally
            {
                RunStateService.SetActiveForTests(null);
                if (File.Exists(tempSave))
                    File.Delete(tempSave);
            }
        }

        private static void RenderCameraToPng(Camera cam, string outPath, int width, int height)
        {
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void RenderCanvasToPng(Camera cam, Canvas canvas, string outPath)
        {
            RenderMode prevMode = canvas.renderMode;
            Camera prevCam = canvas.worldCamera;
            float prevDist = canvas.planeDistance;
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 5f;
                Canvas.ForceUpdateCanvases();
                RenderCameraToPng(cam, outPath, 1920, 1080);
            }
            finally
            {
                canvas.renderMode = prevMode;
                canvas.worldCamera = prevCam;
                canvas.planeDistance = prevDist;
            }
        }
    }
}

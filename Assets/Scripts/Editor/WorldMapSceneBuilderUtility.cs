#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.WorldMap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EpochOfWar.Editor
{
    // Populate build copies only. No stage scene needs to be opened or saved.
    internal sealed class LateWeaponIconBuildProcessor : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var hud in root.GetComponentsInChildren<CombatHudController>(true)) Bind(hud);
                foreach (var map in root.GetComponentsInChildren<WorldMapController>(true)) Bind(map);
            }
        }

        private static void Bind(Component component)
        {
            using var so = new SerializedObject(component);
            WorldMapSceneBuilderUtility.WireLateWeaponIcons(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    public static class WorldMapSceneBuilderUtility
    {
        public const string WorldMapScenePath = "Assets/Scenes/WorldMap_Main.unity";
        private const string WorldMapArtDir = "Assets/Art/UI/WorldMap";
        private const string HudArtDir = "Assets/Art/UI";

        private static readonly string[] Era1CombatScenes =
        {
            "Assets/Scenes/Gate2_Thermopylae_Sandbox.unity",
            "Assets/Scenes/Era1_Alesia.unity",
            "Assets/Scenes/Era1_Boss_Cannae.unity",
            "Assets/Scenes/Era2_RainSiegeBridge.unity",
            "Assets/Scenes/Era2_BurningKeep.unity",
            "Assets/Scenes/Era2_Boss_Agincourt.unity",
            "Assets/Scenes/Era3_TheodosianWalls.unity",
            "Assets/Scenes/Era3_GoldenHorn.unity"
        };

        [MenuItem("Tools/EpochOfWar/Build WorldMap_Main Scene & Wire Era 1 Loop")]
        public static void BuildWorldMapSceneAndWireLoop()
        {
            EnsureWorldMapSheetsSliced();
            BuildWorldMapScene();
            WireActiveItemIconsIntoCombatScenes();
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldMapSceneBuilderUtility] Built WorldMap_Main.unity, wired Combat HUD active items, and configured EditorBuildSettings.");
        }

        private static void EnsureWorldMapSheetsSliced()
        {
            string[] sheets =
            {
                $"{WorldMapArtDir}/UI_Map_BoneDie_Sheet.png",
                $"{WorldMapArtDir}/UI_Map_NodeMedallions_Sheet.png",
                $"{WorldMapArtDir}/UI_Map_PrefSeals_Sheet.png",
                $"{WorldMapArtDir}/UI_ItemIcons_Sheet.png"
            };
            foreach (string path in sheets)
            {
                if (File.Exists(path))
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    PixelArtAssetPostprocessor.EnsureSheetSliced(path);
                }
            }
            string[] singles =
            {
                $"{WorldMapArtDir}/UI_WorldMap_ParchmentBase.png",
                $"{WorldMapArtDir}/UI_Map_HeroPawn.png",
                $"{WorldMapArtDir}/UI_Map_HeroPawn_Era2.png",
                $"{WorldMapArtDir}/UI_Map_RomanStandard.png",
                $"{WorldMapArtDir}/UI_Map_MedievalStandard.png",
                $"{WorldMapArtDir}/UI_Map_BossWaxSeal.png",
                $"{WorldMapArtDir}/UI_Map_BossWaxSeal_Era2.png",
                $"{WorldMapArtDir}/UI_Map_WarSmokeFrame.png",
                $"{WorldMapArtDir}/UI_Map_WarSmokeFill.png",
                $"{WorldMapArtDir}/UI_Map_BronzePanel_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_TitlePlaque_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_ParchmentCard_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_VerticalParchment_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_SlotCard_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_BtnCrimson_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_BtnBronze_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_TooltipFrame_9Slice.png",
                $"{WorldMapArtDir}/UI_Map_IronMedallionBase.png",
                $"{HudArtDir}/UI_HUD_Icon_Longsword.png",
                $"{HudArtDir}/UI_HUD_Icon_Halberd.png",
                $"{HudArtDir}/UI_HUD_Icon_Warhammer.png",
                $"{HudArtDir}/UI_HUD_Icon_Arbalest.png"
            };
            foreach (string path in singles)
            {
                if (File.Exists(path))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }

        private static void BuildWorldMapScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Clean orthographic Main Camera (obsidian backdrop)
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            var cam = camGo.GetComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(20, 14, 11, 255);
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            // Ensure WorldMapController.cs is properly registered as a MonoScript asset before creating the scene object
            const string controllerScriptPath = "Assets/Scripts/WorldMap/WorldMapController.cs";
            AssetDatabase.ImportAsset(controllerScriptPath, ImportAssetOptions.ForceUpdate);
            MonoScript controllerScript = AssetDatabase.LoadAssetAtPath<MonoScript>(controllerScriptPath);
            Debug.Log($"[WorldMapSceneBuilderUtility] controllerScript={controllerScript != null}, class={controllerScript?.GetClass()?.FullName ?? "NULL"}");

            // Root WorldMapController with all DEC-003 approved sprites wired
            var controllerGo = new GameObject("WorldMap_Director", typeof(WorldMapController));
            var controller = controllerGo.GetComponent<WorldMapController>();
            MonoScript attachedScript = MonoScript.FromMonoBehaviour(controller);
            Debug.Log($"[WorldMapSceneBuilderUtility] attachedScript path='{AssetDatabase.GetAssetPath(attachedScript)}', class={attachedScript?.GetClass()?.FullName ?? "NULL"}");
            var so = new SerializedObject(controller);
            if (controllerScript && controllerScript.GetClass() == typeof(WorldMapController))
            {
                SerializedProperty scriptProp = so.FindProperty("m_Script");
                if (scriptProp != null && scriptProp.objectReferenceValue != controllerScript)
                    scriptProp.objectReferenceValue = controllerScript;
            }

            so.FindProperty("parchmentBaseMap").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_WorldMap_ParchmentBase.png");
            AssignArray(so.FindProperty("boneDieFrames"), LoadSheet($"{WorldMapArtDir}/UI_Map_BoneDie_Sheet.png"));
            so.FindProperty("heroPawnSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_HeroPawn.png");
            so.FindProperty("heroPawnEra2Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_HeroPawn_Era2.png");
            so.FindProperty("heroPawnEra3Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_HeroPawn_Era3.png");
            so.FindProperty("heroPawnEra4Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_HeroPawn_Era4.png");
            so.FindProperty("romanStandardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_RomanStandard.png");
            so.FindProperty("medievalStandardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_MedievalStandard.png");
            so.FindProperty("byzantineStandardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_ByzantineStandard.png");
            so.FindProperty("napoleonStandardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_NapoleonStandard.png");
            AssignArray(so.FindProperty("nodeMedallions"), LoadSheet($"{WorldMapArtDir}/UI_Map_NodeMedallions_Sheet.png"));
            so.FindProperty("bossWaxSealSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BossWaxSeal.png");
            so.FindProperty("bossWaxSealEra2Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BossWaxSeal_Era2.png");
            so.FindProperty("bossWaxSealEra3Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BossWaxSeal_Era3.png");
            so.FindProperty("bossWaxSealEra4Sprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BossWaxSeal_Era4.png");
            AssignArray(so.FindProperty("prefWaxSeals"), LoadSheet($"{WorldMapArtDir}/UI_Map_PrefSeals_Sheet.png"));
            AssignArray(so.FindProperty("itemAndRelicIcons"), LoadSheet($"{WorldMapArtDir}/UI_ItemIcons_Sheet.png"));
            so.FindProperty("warSmokeFrameSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_WarSmokeFrame.png");
            so.FindProperty("warSmokeFillSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_WarSmokeFill.png");
            so.FindProperty("bronzePanelSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BronzePanel_9Slice.png");
            so.FindProperty("titlePlaqueSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_TitlePlaque_9Slice.png");
            so.FindProperty("parchmentCardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_ParchmentCard_9Slice.png");
            so.FindProperty("verticalParchmentSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_VerticalParchment_9Slice.png");
            so.FindProperty("slotCardSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_SlotCard_9Slice.png");
            so.FindProperty("btnCrimsonSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BtnCrimson_9Slice.png");
            so.FindProperty("btnBronzeSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_BtnBronze_9Slice.png");
            so.FindProperty("tooltipFrameSprite").objectReferenceValue = LoadSingle($"{WorldMapArtDir}/UI_Map_TooltipFrame_9Slice.png");

            // Weapon & Gold HUD icons (Era 1 + Era 2)
            so.FindProperty("iconPilum").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Pilum");
            so.FindProperty("iconGladius").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Gladius");
            so.FindProperty("iconLabrys").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Labrys");
            so.FindProperty("iconBow").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Bow");
            so.FindProperty("iconLongsword").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Longsword");
            so.FindProperty("iconHalberd").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Halberd");
            so.FindProperty("iconWarhammer").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Warhammer");
            so.FindProperty("iconArbalest").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Arbalest");
            so.FindProperty("iconKilij").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Kilij");
            so.FindProperty("iconPartisan").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Partisan");
            so.FindProperty("iconZweihander").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Zweihander");
            so.FindProperty("iconArquebus").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Arquebus");
            WireLateWeaponIcons(so);
            so.FindProperty("iconGoldCoin").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_GoldCoin");

            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(Path.GetDirectoryName(WorldMapScenePath));
            EditorSceneManager.SaveScene(scene, WorldMapScenePath);
        }

        public static void WireLateWeaponIcons(SerializedObject so)
        {
            so.FindProperty("iconHandcannon").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Handcannon");
            so.FindProperty("iconCavalrySaber").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_CavalrySaber");
            so.FindProperty("iconBayonetMusket").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_BayonetMusket");
            so.FindProperty("iconFlintlockPistol").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_FlintlockPistol");
            so.FindProperty("iconBlunderbuss").objectReferenceValue = LoadHudIcon("UI_HUD_Icon_Blunderbuss");
        }

        private static void WireActiveItemIconsIntoCombatScenes()
        {
            Sprite[] allIcons = LoadSheet($"{WorldMapArtDir}/UI_ItemIcons_Sheet.png");
            Sprite[] activeFour = allIcons.Take(4).ToArray();
            if (activeFour.Length < 4)
                return;

            foreach (string scenePath in Era1CombatScenes)
            {
                if (!File.Exists(scenePath))
                    continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool dirty = false;
                foreach (CombatHudController hud in UnityEngine.Object.FindObjectsByType<CombatHudController>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
                {
                    if (hud.gameObject.scene != scene)
                        continue;
                    var so = new SerializedObject(hud);
                    AssignArray(so.FindProperty("activeItemIcons"), activeFour);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(hud);
                    dirty = true;
                }
                if (dirty)
                    EditorSceneManager.SaveScene(scene, scenePath);
            }
        }

        private static void ConfigureBuildSettings()
        {
            var ordered = new List<string> { WorldMapScenePath };
            // Build inclusion must not cause the HUD maintenance pass to rewrite late scenes.
            foreach (string s in Era1CombatScenes.Concat(new[]
            {
                "Assets/Scenes/Era3_Boss_StRomanus.unity",
                "Assets/Scenes/Era4_LaHayeSainte.unity",
                "Assets/Scenes/Era4_IronBridgeTrench.unity",
                "Assets/Scenes/Era4_Boss_Waterloo.unity",
                "Assets/Scenes/Tutorial_Ferry.unity"
            }))
            {
                if (File.Exists(s) && !ordered.Contains(s))
                    ordered.Add(s);
            }
            EditorBuildSettings.scenes = ordered
                .Select(p => new EditorBuildSettingsScene(p, true))
                .ToArray();
        }

        [MenuItem("Tools/EpochOfWar/Capture WorldMap 1080p Visual QA")]
        public static void CaptureWorldMapVisualQa()
        {
            string outDir = @"C:\Users\Administrator\.gemini\antigravity\brain\17cb991d-b1ca-42be-b577-9acc0d77719c\qa_worldmap";
            Directory.CreateDirectory(outDir);

            // Use isolated temp run save so user's real save isn't dirtied
            string tempSave = Path.Combine(outDir, "_qa_run_temp.json");
            if (File.Exists(tempSave))
                File.Delete(tempSave);

            var run = new RunStateService(GameDataLoader.LoadAll(), tempSave);
            run.StartNewCampaign(seedOverride: 216);
            RunStateService.SetActiveForTests(run);
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);

            Scene scene = EditorSceneManager.OpenScene(WorldMapScenePath, OpenSceneMode.Single);
            WorldMapController controller = UnityEngine.Object.FindAnyObjectByType<WorldMapController>(FindObjectsInactive.Include);
            Camera cam = UnityEngine.Object.FindAnyObjectByType<Camera>(FindObjectsInactive.Include);
            if (!controller || !cam)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (!controller) controller = root.GetComponentInChildren<WorldMapController>(true);
                    if (!cam) cam = root.GetComponentInChildren<Camera>(true);
                }
            }
            if (!controller || !cam)
            {
                var diag = new System.Text.StringBuilder();
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    diag.Append(root.name).Append('[');
                    foreach (Component c in root.GetComponents<Component>())
                        diag.Append(c ? c.GetType().FullName : "NULL_MISSING_SCRIPT").Append(',');
                    diag.Append("] ");
                }
                MonoScript ms = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/Scripts/WorldMap/WorldMapController.cs");
                throw new InvalidOperationException($"WorldMap_Main scene missing WorldMapController ({controller != null}) or Camera ({cam != null}). msClass={ms?.GetClass()?.FullName ?? "NULL"} Scene={diag}");
            }

            // Trigger Awake/Start UI construction in EditMode safely via SendMessage
            controller.SendMessage("Awake");
            controller.SendMessage("Start");

            Canvas canvas = controller.GetComponentInChildren<Canvas>(true);
            if (!canvas)
                throw new InvalidOperationException("WorldMap_Canvas not created.");

            // 1. Era Entry Preference Modal (ZH)
            controller.OpenPreferenceModal();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "01_preference_modal.png"));

            // 2. Active World Map Board after choosing Blacksmith preference + advancing to Tile 4 (Thermopylae) + War Smoke 3/6
            run.SelectEraPreference(WorldMapNodeType.Blacksmith);
            run.State.currentTileIndex = 4;
            run.State.nodes[1].visited = true;
            run.State.nodes[4].visited = true;
            run.State.warSmoke = 3;
            run.State.gold = 245;
            run.State.lastRolledDie = 3;
            run.TryBuyActiveItem("item_war_salve", freeGrant: true);
            run.TryBuyActiveItem("item_greek_fire_flask", freeGrant: true);
            run.TryBuyRelic("relic_wolf_brooch", freeGrant: true);
            run.TryBuyRelic("relic_blood_whetstone", freeGrant: true);
            controller.CloseActiveModal(checkSmokeTrigger: false);
            controller.SendMessage("RebuildTrackNodes");
            controller.RefreshAllVisuals();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "02_worldmap_board_main.png"));

            // 3. Blacksmith Forge Modal (ZH)
            controller.OpenBlacksmithModal(isPostBossVisit: false);
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "03_blacksmith_modal.png"));

            // 4. Mediterranean Merchant Modal (ZH)
            controller.OpenMerchantModal(isPostBossVisit: false);
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "04_merchant_modal.png"));

            // 5. Historical Random Event Parchment Scroll (ZH)
            controller.OpenEventModal("evt_e1_arab_caravan");
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "05_event_scroll_modal.png"));

            // 6. Legionary Loadout Modal + Live Hover Tooltip Demo (ZH — positioned cleanly clear of cards & buttons)
            controller.OpenLoadoutModal();
            controller.ShowTooltipForQa(
                LocalizationService.Get("item.item_greek_fire_flask.name"),
                LocalizationService.Get("worldmap.tooltip.active_item"),
                LocalizationService.Get("item.item_greek_fire_flask.desc") + "\n" + LocalizationService.Format("worldmap.tooltip.item_charges", 2),
                new Vector2(1615f, 492f));
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "06_loadout_modal.png"));
            controller.HideTooltip();

            // 7. Post-Boss Blacksmith vs Merchant Reward Choice Modal (ZH)
            controller.OpenPostBossChoiceModal();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "07_postboss_choice_modal.png"));

            // 7b. Pre-Battle March Broadcast Overlay (ZH)
            controller.OpenBattleBroadcastModal("Era1_Thermopylae", 4, isBoss: false, bonusGold: 0);
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "12_battle_broadcast_modal.png"));

            // 8. Live Bilingual English Switch on Main World Map Board
            controller.CloseActiveModal(checkSmokeTrigger: false);
            LocalizationService.SetLanguage(GameLanguage.En, persist: false);
            controller.RefreshAllVisuals();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "08_worldmap_english_live.png"));

            // 9. Era 1 -> Era 2 Medieval World Map Transition + Cross-Era Upgrade Inheritance Showcase (ZH)
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            // Forge Era 1 Gladius (+1) & Pilum (+2) so Era 2 Blacksmith visibly proves Cross-Era Family Inheritance!
            run.State.gold = 900;
            run.TryUpgradeWeapon("wep_e1_gladius");
            run.TryUpgradeWeapon("wep_e1_pilum");
            run.TryUpgradeWeapon("wep_e1_pilum");
            run.State.gold = 245;
            controller.AdvanceIntoEra2();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "09_era2_medieval_preference.png"));

            run.SelectEraPreference(WorldMapNodeType.Blacksmith);
            run.State.currentTileIndex = 4;
            run.State.nodes[1].visited = true;
            run.State.nodes[4].visited = true;
            run.State.warSmoke = 2;
            run.State.gold = 380;
            controller.CloseActiveModal(checkSmokeTrigger: false);
            controller.SendMessage("RebuildTrackNodes");
            controller.RefreshAllVisuals();
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "10_era2_medieval_board.png"));

            controller.OpenBlacksmithModal(isPostBossVisit: false);
            CaptureCanvas(cam, canvas, Path.Combine(outDir, "11_era2_medieval_blacksmith.png"));

            // Restore ZH & clean up temp save
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            RunStateService.SetActiveForTests(null);
            if (File.Exists(tempSave))
                File.Delete(tempSave);

            Debug.Log($"[WorldMapSceneBuilderUtility] Captured 12 1080p World Map QA screenshots (Era 1 + Era 2 + Battle Broadcast) into {outDir}");
        }

        private static void CaptureCanvas(Camera cam, Canvas canvas, string outputPath)
        {
            const int width = 1920;
            const int height = 1080;

            RenderMode prevMode = canvas.renderMode;
            Camera prevCam = canvas.worldCamera;
            float prevDist = canvas.planeDistance;
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 5f;
                Canvas.ForceUpdateCanvases();

                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                canvas.renderMode = prevMode;
                canvas.worldCamera = prevCam;
                canvas.planeDistance = prevDist;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static Sprite LoadSingle(string assetPath) => AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);

        private static Sprite LoadHudIcon(string stem)
        {
            string[] searchDirs = { "Assets/Art/Era1/UI", HudArtDir };
            foreach (string dir in searchDirs)
            {
                string direct = $"{dir}/{stem}.png";
                Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(direct);
                if (s) return s;
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.EnumerateFiles(dir, "*.png", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase))
                        return AssetDatabase.LoadAssetAtPath<Sprite>(f.Replace('\\', '/'));
                }
            }
            return null;
        }

        private static Sprite[] LoadSheet(string assetPath)
        {
            return AssetDatabase.LoadAllAssetsAtPath(assetPath)
                .OfType<Sprite>()
                .OrderBy(s => s.name, StringComparer.Ordinal)
                .ToArray();
        }

        private static void AssignArray(SerializedProperty prop, Sprite[] sprites)
        {
            if (prop == null)
                return;
            prop.arraySize = sprites?.Length ?? 0;
            for (int i = 0; i < prop.arraySize; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }
    }
}

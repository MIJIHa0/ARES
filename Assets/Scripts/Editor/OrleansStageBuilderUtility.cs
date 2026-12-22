#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Combat.Modular;
using EpochOfWar.Combat.OrleansV2;
using EpochOfWar.Core;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace EpochOfWar.Editor
{
    /// <summary>
    /// Idempotent builder & 7-screen 1080p GPU audit tool for Era 2 Stage 1:
    /// "Orléans Rain Siege Bridge (1429)" — Assets/Scenes/Era2_RainSiegeBridge.unity.
    /// Clones the verified combat foundation, swaps in the Era 2 Medieval Siege Knight 4-weapon HiRes32 rig,
    /// builds a 280u 7-screen multi-tier rain-lashed Gothic bridge with 2 un-jumpable 7.5u chained drawbridges,
    /// Loire river siege barges, burning trebuchets, diagonal pixel rain, and the horned Siege Knight Captain Elite.
    /// </summary>
    public static class OrleansStageBuilderUtility
    {
        public const string StageId = "Era2_RainSiegeBridge";
        private const string Source = "Assets/Scenes/Gate2_Thermopylae_Sandbox.unity";
        public const string Destination = "Assets/Scenes/Era2_RainSiegeBridge.unity";
        private const string HeroEra2HiResDir = "Assets/Art/Era2/Hero/HiRes32";
        private const string StageArt = "Assets/Art/Era2/StageOrleans";
        private const string EnemyArt = "Assets/Art/Era2/Enemies/Orleans";
        private const string AlesiaArt = "Assets/Art/Era1/StageAlesia";
        private const string PropsAnim = "Assets/Art/Era1/PropsAnim/";
        private const string PixelArt = "Assets/Art/Era1/StageGate2/FX_Pixel_Particle.png";
        private const string GeneratedRoot = "Orleans Rain Siege";
        private const float BankY = -2.89f;
        private const float DrownedBellWaterY = -8.45f; // Native 1.0x 16-PPU bell rising cleanly in foreground Loire mirror (-8.45..-3.45u, strictly below -3.50u piers!)
        private const float TowerMidDeckY = 2.75f;
        private const float TowerRoofDeckY = 5.75f;
        private const int GroundLayer = 10;
        private const int DeckLayer = 11;

        [MenuItem("EpochOfWar/Build & Wire Era 2 Stage 1 Orléans Rain Siege Bridge")]
        public static void BuildAndWireOrleansStage()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                {
                    Debug.LogWarning("[Orleans] Save open scene changes before running the builder.");
                    return;
                }
            }

            ReimportEra2Art();

            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(Destination) && !AssetDatabase.CopyAsset(Source, Destination))
                throw new InvalidOperationException($"Could not copy {Source} to {Destination}.");

            Scene scene = EditorSceneManager.OpenScene(Destination, OpenSceneMode.Single);
            GameObject Root(params string[] names)
            {
                GameObject match = scene.GetRootGameObjects().FirstOrDefault(go => names.Contains(go.name));
                if (!match)
                    throw new InvalidOperationException($"Missing {names[0]} in {Destination}.");
                return match;
            }

            GameObject hero = Root("Hero_RomanSpear", "Hero_MedievalKnight");
            GameObject camera = Root("Main Camera");
            GameObject atmosphere = Root("Environment_Thermopylae", "Environment_Orleans");
            GameObject moatKillZone = Root("KillZone_AegeanAbyss", "KillZone_OrleansMoat");
            GameObject director = Root("BattlefieldStageDirector");
            GameObject canvas = Root("UI_HD_OverlayCanvas");
            Transform sky = atmosphere.transform.Find("Sky_SunsetOverscan") ?? atmosphere.transform.Find("BG_Sky_OrleansStorm");
            Transform clouds = atmosphere.transform.Find("Sky_DriftingClouds") ?? atmosphere.transform.Find("BG_Orleans_StormClouds");

            Material lit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_QuantizedLitSprite.mat");
            Material unlit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_PixelUnlit.mat");
            if (!sky || !clouds || !lit || !unlit || !hero.TryGetComponent(out CombatHudController hud) ||
                !hero.TryGetComponent<HeroWeaponMovesetLibrary>(out _) || !hero.TryGetComponent<FervorSkillVfxBridge>(out _))
                throw new InvalidOperationException(
                    $"[Orleans] Missing verified combat foundation in template scene: sky={sky != null}, clouds={clouds != null}, lit={lit != null}, unlit={unlit != null}, hud={hero.GetComponent<CombatHudController>() != null}, moveset={hero.GetComponent<HeroWeaponMovesetLibrary>() != null}, fervorVfx={hero.GetComponent<FervorSkillVfxBridge>() != null}.");

            // Clean old Thermopylae level geometry while preserving Hero combat/HUD/VFX/audio & URP 2D Camera
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name is "Play_LevelGrid" or "ArrowQuivers" or "Enemies_Era1_Thermopylae" or GeneratedRoot)
                    Object.DestroyImmediate(root);
            }
            for (int i = atmosphere.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = atmosphere.transform.GetChild(i);
                if (child != sky && child != clouds)
                    Object.DestroyImmediate(child.gameObject);
            }

            atmosphere.name = "Environment_Orleans";
            sky.name = "BG_Sky_OrleansStorm";
            clouds.name = "BG_Orleans_StormClouds";

            var layout = new StageLayout(new GameObject(GeneratedRoot).transform, hero.transform, lit, unlit);
            PrepareOrleansSkyAndClouds(sky, clouds, layout);
            layout.BuildRoutes();
            layout.BuildEnemies();

            // Swap Hero visual & 4-weapon moveset library to Era 2 Medieval Siege Knight (HiRes32)
            hero.name = "Hero_MedievalKnight";
            WireEra2HeroMovesets(hero);
            WireEra2HeroDefaults(hero, hud);
            hero.transform.position = new Vector3(6f, 0.04f, hero.transform.position.z);
            hero.transform.localScale = new Vector3(1.12f, 1.12f, 1f);

            ConfigureStormGlobalLight(scene);
            ConfigureCamera(camera);
            ConfigureTelemetry(canvas, hud);
            ConfigureDirector(director, camera.GetComponent<Camera>(), sky, clouds, layout);

            moatKillZone.name = "KillZone_OrleansMoat";
            moatKillZone.transform.position = new Vector3(140f, layout.Stage.killZoneWorldY);
            moatKillZone.transform.localScale = Vector3.one;
            BoxCollider2D trigger = moatKillZone.GetComponent<BoxCollider2D>();
            trigger.offset = Vector2.zero;
            trigger.size = new Vector2(360f, 2f);
            trigger.isTrigger = true;
            if (!moatKillZone.TryGetComponent<KillZoneRespawnHandler>(out _))
                moatKillZone.AddComponent<KillZoneRespawnHandler>();

            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Could not save {Destination}.");

            // Ensure Era2_RainSiegeBridge is registered & enabled in EditorBuildSettings
            var scenes = EditorBuildSettings.scenes.ToList();
            int existing = scenes.FindIndex(entry => entry.path == Destination);
            if (existing < 0)
                scenes.Add(new EditorBuildSettingsScene(Destination, true));
            else
                scenes[existing] = new EditorBuildSettingsScene(Destination, true);
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();

            Debug.Log($"[Orleans] Built {Destination} with 7 screens, Era 2 Medieval Knight 4-weapon rig, and {layout.EnemyCount} enemy spawns.");
        }

        [MenuItem("EpochOfWar/Capture Era 2 Orléans 7-Screen GPU Audit")]
        public static void CaptureOrleansAudit()
        {
            string outDir = Environment.GetEnvironmentVariable("ORLEANS_AUDIT_OUT_DIR");
            if (string.IsNullOrEmpty(outDir))
                outDir = @"C:\Users\Administrator\.gemini\antigravity\brain\17cb991d-b1ca-42be-b577-9acc0d77719c\qa_orleans";
            Directory.CreateDirectory(outDir);

            Scene scene = EditorSceneManager.OpenScene(Destination, OpenSceneMode.Single);
            Camera cam = Camera.main;
            if (!cam)
                throw new InvalidOperationException("[Orleans] Missing Main Camera for audit capture.");
            var director = Object.FindAnyObjectByType<BattlefieldStageDirector>();
            GameObject hero = GameObject.Find("Hero_MedievalKnight") ?? GameObject.Find("Hero_RomanSpear");

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;

            (string file, float hx, float hy, float camX, string heroPreviewSheet, int heroFrame)[] shots =
            {
                ("live_orleans_s1_ram_bridgehead.png", 13.0f, 0.04f, 20.0f, "CHAR_Hero_E2_OneHand_Idle_12f_Sheet.png", 0),
                ("live_orleans_s2_grappler_oilcart.png", 55.5f, 0.04f, 60.0f, "CHAR_Hero_E2_Polearm_Idle_12f_Sheet.png", 0),
                ("live_orleans_s3_collapsing_chase.png", 93.2f, 0.04f, 100.0f, "CHAR_Hero_E2_Bow_RangedShot_12f_Sheet.png", 5),
                ("live_orleans_s4_oil_gatehouse.png", 131.5f, 0.04f, 140.0f, "CHAR_Hero_E2_Heavy_Idle_12f_Sheet.png", 0),
                ("live_orleans_s5_crank_tower_climb.png", 178.0f, 2.79f, 180.0f, "CHAR_Hero_E2_Polearm_Idle_12f_Sheet.png", 2),
                ("live_orleans_s6_chapel_gauntlet.png", 214.0f, 0.04f, 220.0f, "CHAR_Hero_E2_Bow_RangedShot_12f_Sheet.png", 5),
                ("live_orleans_s7_oil_gate_master.png", 252.0f, 2.04f, 260.0f, "CHAR_Hero_E2_Heavy_Idle_12f_Sheet.png", 0)
            };

            SpriteRenderer heroSr = hero
                ? (hero.TryGetComponent(out HeroAnimatorDriver drv) && drv.targetRenderer
                    ? drv.targetRenderer
                    : hero.GetComponentInChildren<SpriteRenderer>())
                : null;
            Sprite originalHeroSprite = heroSr ? heroSr.sprite : null;
            var livingBackdrop = Object.FindAnyObjectByType<OrleansLivingBackdrop>();

            try
            {
                cam.rect = new Rect(0f, 0f, 1f, 1f);
                cam.targetTexture = rt;
                WaterShockwaveBus.Reset();
                if (director)
                    WaterShockwaveBus.PushToShaders(director.waterLineWorldY, true);

                Vector3 initialCamPos = new Vector3(20f, 3.35f, cam.transform.position.z);
                Vector3[] basePositions = director != null && director.parallaxLayers != null
                    ? director.parallaxLayers.Select(l => l != null && l.layerRoot != null ? l.layerRoot.position : Vector3.zero).ToArray()
                    : Array.Empty<Vector3>();

                cam.transform.position = initialCamPos;
                if (livingBackdrop)
                    livingBackdrop.SyncRainToCamera(initialCamPos, 0f);
                cam.Render();

                for (int shotIdx = 0; shotIdx < shots.Length; shotIdx++)
                {
                    var shot = shots[shotIdx];
                    if (hero)
                        hero.transform.position = new Vector3(shot.hx, shot.hy, hero.transform.position.z);
                    if (heroSr && !string.IsNullOrEmpty(shot.heroPreviewSheet))
                    {
                        Sprite[] previewFrames = LoadSheet($"{HeroEra2HiResDir}/{shot.heroPreviewSheet}");
                        if (previewFrames.Length > 0)
                            heroSr.sprite = previewFrames[Mathf.Clamp(shot.heroFrame, 0, previewFrames.Length - 1)];
                    }
                    cam.transform.position = new Vector3(shot.camX, 3.35f, cam.transform.position.z);
                    if (director != null && director.parallaxLayers != null)
                    {
                        Vector3 camDelta = cam.transform.position - initialCamPos;
                        for (int i = 0; i < director.parallaxLayers.Length; i++)
                        {
                            var layer = director.parallaxLayers[i];
                            if (layer == null || layer.layerRoot == null) continue;
                            float tx = Mathf.Round((basePositions[i].x + camDelta.x * (1f - layer.parallaxFactorX)) * 16f) / 16f;
                            float ty = Mathf.Round((basePositions[i].y + camDelta.y * (1f - layer.parallaxFactorY)) * 16f) / 16f;
                            layer.layerRoot.position = new Vector3(tx, ty, basePositions[i].z);
                        }
                    }
                    if (livingBackdrop)
                        livingBackdrop.SyncRainToCamera(cam.transform.position, shotIdx * 0.22f);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                    tex.Apply();
                    string path = Path.Combine(outDir, shot.file);
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Debug.Log($"[OrleansAudit] Saved {shot.file} ({new FileInfo(path).Length} bytes)");
                }
            }
            finally
            {
                if (heroSr && originalHeroSprite)
                    heroSr.sprite = originalHeroSprite;
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        private static void ReimportEra2Art()
        {
            string[] dirs = { HeroEra2HiResDir, EnemyArt, StageArt };
            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;

                // Import normal maps first so secondary texture binding attaches cleanly
                foreach (string file in Directory.GetFiles(dir, "*_NormalMap.png"))
                    AssetDatabase.ImportAsset(file.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);

                foreach (string file in Directory.GetFiles(dir, "*.png").Where(f => !f.EndsWith("_NormalMap.png", StringComparison.Ordinal)))
                {
                    string assetPath = file.Replace('\\', '/');
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                    PixelArtAssetPostprocessor.EnsureSheetSliced(assetPath);
                    string normalPath = assetPath.Substring(0, assetPath.Length - 4) + "_NormalMap.png";
                    if (File.Exists(normalPath))
                        PixelArtAssetPostprocessor.TryBindSecondaryNormalMap(assetPath, normalPath);
                }
            }
        }

        private static void WireEra2HeroMovesets(GameObject heroGo)
        {
            var library = heroGo.GetComponent<HeroWeaponMovesetLibrary>() ?? heroGo.AddComponent<HeroWeaponMovesetLibrary>();
            var driver = heroGo.GetComponent<HeroAnimatorDriver>();

            Sprite[] LoadHero(string file)
            {
                string path = $"{HeroEra2HiResDir}/{file}";
                PixelArtAssetPostprocessor.EnsureSheetSliced(path);
                return LoadSheet(path);
            }

            Sprite[] oneHandIdle = LoadHero("CHAR_Hero_E2_OneHand_Idle_12f_Sheet.png");
            Sprite[] oneHandRun = LoadHero("CHAR_Hero_E2_OneHand_Run_12f_Sheet.png");
            Sprite[] oneHandJump = LoadHero("CHAR_Hero_E2_OneHand_Jump_12f_Sheet.png");
            Sprite[] oneHandDash = LoadHero("CHAR_Hero_E2_OneHand_DashAttack_12f_Sheet.png");
            Sprite[] oneHandJumpAtk = LoadHero("CHAR_Hero_E2_OneHand_JumpAttack_12f_Sheet.png");
            Sprite[] oneHandCombo = LoadHero("CHAR_Hero_E2_OneHand_Combo24_Sheet.png");

            Sprite[] polearmIdle = LoadHero("CHAR_Hero_E2_Polearm_Idle_12f_Sheet.png");
            Sprite[] polearmRun = LoadHero("CHAR_Hero_E2_Polearm_Run_12f_Sheet.png");
            Sprite[] polearmJump = LoadHero("CHAR_Hero_E2_Polearm_Jump_12f_Sheet.png");
            Sprite[] polearmDash = LoadHero("CHAR_Hero_E2_Polearm_DashAttack_12f_Sheet.png");
            Sprite[] polearmJumpAtk = LoadHero("CHAR_Hero_E2_Polearm_JumpAttack_12f_Sheet.png");
            Sprite[] polearmCombo = LoadHero("CHAR_Hero_E2_Polearm_Combo30_Sheet.png");

            Sprite[] heavyIdle = LoadHero("CHAR_Hero_E2_Heavy_Idle_12f_Sheet.png");
            Sprite[] heavyRun = LoadHero("CHAR_Hero_E2_Heavy_Run_12f_Sheet.png");
            Sprite[] heavyJump = LoadHero("CHAR_Hero_E2_Heavy_Jump_12f_Sheet.png");
            Sprite[] heavyDash = LoadHero("CHAR_Hero_E2_Heavy_DashAttack_12f_Sheet.png");
            Sprite[] heavyJumpAtk = LoadHero("CHAR_Hero_E2_Heavy_JumpAttack_12f_Sheet.png");
            Sprite[] heavyCombo = LoadHero("CHAR_Hero_E2_Heavy_Combo24_Sheet.png");

            Sprite[] bowRanged = LoadHero("CHAR_Hero_E2_Bow_RangedShot_12f_Sheet.png");
            Sprite[] bowWalkAim = LoadHero("HERO_E2_Bow_WalkAim_12f_Sheet.png");

            Sprite[] hurt = LoadHero("CHAR_Hero_E2_Common_Hurt_12f_Sheet.png");
            Sprite[] death = LoadHero("CHAR_Hero_E2_Common_Death_12f_Sheet.png");
            Sprite[] ignite = LoadHero("CHAR_Hero_E2_Common_Ignite_12f_Sheet.png");
            Sprite[] callVolley = LoadHero("CHAR_Hero_E2_Common_CallVolley_12f_Sheet.png");

            if (driver != null)
            {
                driver.pixelSnapVisual = true;
                // Era 2 Knight starts with Bastard Sword (OneHand) as default visual!
                if (oneHandIdle.Length > 0) driver.idleFrames = oneHandIdle;
                if (oneHandRun.Length > 0) driver.runFrames = oneHandRun;
                if (oneHandJump.Length > 0) driver.jumpFrames = oneHandJump;
                if (oneHandDash.Length > 0) driver.dashAttackFrames = oneHandDash;
                if (oneHandJumpAtk.Length > 0) driver.jumpAttackFrames = oneHandJumpAtk;
                if (oneHandCombo.Length > 0) driver.combo30Frames = oneHandCombo;
                if (bowRanged.Length > 0) driver.rangedShotFrames = bowRanged;
                if (bowWalkAim.Length > 0) driver.bowWalkAimFrames = bowWalkAim;
                if (hurt.Length > 0) driver.hurtFrames = hurt;
                if (death.Length > 0) driver.deathFrames = death;
                if (ignite.Length > 0) driver.igniteFrames = ignite;
                if (callVolley.Length > 0) driver.callVolleyFrames = callVolley;
                driver.movesetFps = 16f;
                driver.comboFps = 20f;
                if (oneHandIdle.Length > 0 && driver.targetRenderer)
                    driver.targetRenderer.sprite = oneHandIdle[0];
                EditorUtility.SetDirty(driver);
            }

            var sets = new List<WeaponAnimationSet>();
            if (oneHandIdle.Length > 0)
            {
                sets.Add(new WeaponAnimationSet
                {
                    motionFamily = "OneHand",
                    idleFrames = oneHandIdle, runFrames = oneHandRun, jumpFrames = oneHandJump,
                    dashAttackFrames = oneHandDash, jumpAttackFrames = oneHandJumpAtk, comboFrames = oneHandCombo,
                    hurtFrames = hurt, deathFrames = death, igniteFrames = ignite,
                    movesetFps = 16f, comboFps = 20f
                });
            }
            if (polearmIdle.Length > 0)
            {
                sets.Add(new WeaponAnimationSet
                {
                    motionFamily = "Polearm",
                    idleFrames = polearmIdle, runFrames = polearmRun, jumpFrames = polearmJump,
                    dashAttackFrames = polearmDash, jumpAttackFrames = polearmJumpAtk, comboFrames = polearmCombo,
                    hurtFrames = hurt, deathFrames = death, igniteFrames = ignite,
                    movesetFps = 16f, comboFps = 20f
                });
            }
            if (heavyIdle.Length > 0)
            {
                sets.Add(new WeaponAnimationSet
                {
                    motionFamily = "Heavy",
                    idleFrames = heavyIdle, runFrames = heavyRun, jumpFrames = heavyJump,
                    dashAttackFrames = heavyDash, jumpAttackFrames = heavyJumpAtk, comboFrames = heavyCombo,
                    hurtFrames = hurt, deathFrames = death, igniteFrames = ignite,
                    movesetFps = 15f, comboFps = 18f
                });
            }
            if (bowRanged.Length > 0)
            {
                sets.Add(new WeaponAnimationSet
                {
                    motionFamily = "BowCrossbow",
                    rangedShotFrames = bowRanged,
                    bowWalkAimFrames = bowWalkAim,
                    movesetFps = 18f
                });
            }

            var libSo = new SerializedObject(library);
            SerializedProperty arr = libSo.FindProperty("animationSets");
            arr.arraySize = sets.Count;
            for (int i = 0; i < sets.Count; i++)
            {
                SerializedProperty el = arr.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("motionFamily").stringValue = sets[i].motionFamily;
                AssignSprites(el.FindPropertyRelative("idleFrames"), sets[i].idleFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("runFrames"), sets[i].runFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("jumpFrames"), sets[i].jumpFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("dashAttackFrames"), sets[i].dashAttackFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("jumpAttackFrames"), sets[i].jumpAttackFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("comboFrames"), sets[i].comboFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("rangedShotFrames"), sets[i].rangedShotFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("bowWalkAimFrames"), sets[i].bowWalkAimFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("hurtFrames"), sets[i].hurtFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("deathFrames"), sets[i].deathFrames ?? Array.Empty<Sprite>());
                AssignSprites(el.FindPropertyRelative("igniteFrames"), sets[i].igniteFrames ?? Array.Empty<Sprite>());
                el.FindPropertyRelative("movesetFps").floatValue = sets[i].movesetFps;
                el.FindPropertyRelative("comboFps").floatValue = sets[i].comboFps;
            }
            libSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(library);
        }

        private static void WireEra2HeroDefaults(GameObject heroGo, CombatHudController hud)
        {
            if (heroGo.TryGetComponent(out HeroVitalsAndFervor vitals))
            {
                var vSo = new SerializedObject(vitals);
                vSo.FindProperty("equippedMeleeWeaponId").stringValue = "wep_e2_longsword";
                vSo.FindProperty("equippedRangedWeaponId").stringValue = "wep_e2_arbalest";
                vSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(vitals);
            }

            // Wire active item icons & Era 2 HUD weapon icons into CombatHudController
            Sprite[] allItemIcons = LoadSheet("Assets/Art/UI/WorldMap/UI_ItemIcons_Sheet.png");
            if (hud)
            {
                var hudSo = new SerializedObject(hud);
                if (allItemIcons.Length >= 4)
                    AssignSprites(hudSo.FindProperty("activeItemIcons"), allItemIcons.Take(4).ToArray());
                hudSo.FindProperty("iconLongsword").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Longsword.png");
                hudSo.FindProperty("iconHalberd").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Halberd.png");
                hudSo.FindProperty("iconWarhammer").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Warhammer.png");
                hudSo.FindProperty("iconArbalest").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Arbalest.png");
                hudSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(hud);
            }
        }

        private static void PrepareOrleansSkyAndClouds(Transform sky, Transform clouds, StageLayout layout)
        {
            Sprite stormSky = layout.Art("BG_Sky_OrleansV5_RainDusk", "BG_Sky_OrleansStorm").FirstOrDefault();
            var allSkySrs = sky.GetComponentsInChildren<SpriteRenderer>(true);
            Material skyMat = allSkySrs.Select(s => s.sharedMaterial).FirstOrDefault(m => m != null) ?? layout.Unlit;
            int skySortLayer = allSkySrs.Length > 0 ? allSkySrs[0].sortingLayerID : SortingLayer.NameToID("Sky");
            int skySortOrder = allSkySrs.Length > 0 ? allSkySrs[0].sortingOrder : -20;

            for (int i = sky.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(sky.GetChild(i).gameObject);
            if (sky.TryGetComponent(out SpriteRenderer existingRoot))
                Object.DestroyImmediate(existingRoot);

            if (stormSky)
            {
                float spriteW = Mathf.Max(1f, stormSky.bounds.size.x);
                float spriteH = Mathf.Max(1f, stormSky.bounds.size.y);
                const float desiredBottom = -2.85f;
                const float desiredTop = 16.20f;
                float desiredH = desiredTop - desiredBottom;
                float scaleY = desiredH / spriteH;
                float pivotFracY = -stormSky.bounds.min.y / spriteH;
                float pivotOffsetX = -stormSky.bounds.center.x;
                sky.position = new Vector3(20f, desiredBottom + pivotFracY * desiredH, 0f);
                sky.localScale = Vector3.one;

                for (int i = -1; i <= 1; i++)
                {
                    var tileGo = new GameObject($"OrleansStormSkyTile_{i + 1}");
                    tileGo.transform.SetParent(sky, false);
                    tileGo.transform.localPosition = new Vector3(i * spriteW + pivotOffsetX, 0f, 0f);
                    tileGo.transform.localScale = new Vector3(1f, scaleY, 1f);
                    var tileSr = tileGo.AddComponent<SpriteRenderer>();
                    tileSr.sprite = stormSky;
                    tileSr.sharedMaterial = skyMat;
                    tileSr.sortingLayerID = skySortLayer;
                    tileSr.sortingOrder = skySortOrder;
                }
            }

            Sprite stormCloud = layout.Art("BG_Clouds_OrleansV5_StormCumulus", "BG_Orleans_StormClouds").FirstOrDefault();
            if (clouds && stormCloud)
            {
                SpriteRenderer source = clouds.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(sr => sr.sprite);
                Material cloudMat = source ? source.sharedMaterial : layout.Unlit;
                int sortLayer = source ? source.sortingLayerID : SortingLayer.NameToID("Sky");
                int sortOrder = source ? source.sortingOrder : -10;
                float cloudY = 10.6f;
                float tileW = stormCloud.bounds.size.x;
                if (!clouds.TryGetComponent(out DriftingCloudLayer drift))
                    drift = clouds.gameObject.AddComponent<DriftingCloudLayer>();
                drift.driftSpeedUnitsPerSec = 0.65f; // Sculpted volumetric storm cumulus drift!
                drift.tileWidthUnits = tileW;
                drift.pixelsPerUnit = 16;

                for (int i = clouds.childCount - 1; i >= 0; i--)
                    Object.DestroyImmediate(clouds.GetChild(i).gameObject);
                clouds.position = Vector3.zero;
                clouds.localScale = Vector3.one;
                int idx = 0;
                for (float cx = -80f; cx < 380f + tileW; cx += tileW)
                {
                    var tileGo = new GameObject("OrleansStormCloud_" + idx++);
                    tileGo.transform.SetParent(clouds, false);
                    tileGo.transform.position = new Vector3(cx - stormCloud.bounds.min.x, cloudY, 0f);
                    tileGo.transform.localScale = Vector3.one;
                    var sr = tileGo.AddComponent<SpriteRenderer>();
                    sr.sprite = stormCloud;
                    sr.sharedMaterial = cloudMat;
                    sr.sortingLayerID = sortLayer;
                    sr.sortingOrder = sortOrder;
                    sr.color = Color.white;
                }
            }
        }

        private static void ConfigureStormGlobalLight(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Light2D light in root.GetComponentsInChildren<Light2D>(true))
                {
                    if (light.lightType != Light2D.LightType.Global)
                        continue;

                    light.gameObject.name = "GlobalLight2D_OrleansStorm";
                    light.color = new Color(0.76f, 0.82f, 0.96f, 1f);
                    light.intensity = 0.72f;
                    EditorUtility.SetDirty(light);
                }
            }
        }

        private static void ConfigureCamera(GameObject camera)
        {
            var rig = new SerializedObject(camera.GetComponent<PixelSafeCameraRig>());
            SerializedProperty min = rig.FindProperty("minCameraPos");
            SerializedProperty max = rig.FindProperty("maxCameraPos");
            min.vector2Value = new Vector2(20f, min.vector2Value.y);
            max.vector2Value = new Vector2(260f, max.vector2Value.y);
            rig.ApplyModifiedPropertiesWithoutUndo();
            Camera cam = camera.GetComponent<Camera>();
            if (cam)
            {
                cam.rect = new Rect(0f, 0f, 1f, 1f);
                EditorUtility.SetDirty(cam);
            }
            Vector3 pos = camera.transform.position;
            camera.transform.position = new Vector3(20f, pos.y, pos.z);
        }

        private static void ConfigureTelemetry(GameObject canvas, CombatHudController hud)
        {
            Transform strip = canvas.transform.Find("Gate2Badge");
            if (!strip) return;
            Text copy = strip.GetComponentsInChildren<Text>(true).FirstOrDefault(t => t.name == "TelemetryText");
            if (copy)
            {
                copy.text = "ERA 2 ORLEANS  |  A/D Move  Space Jump  S Drop  J/LMB Combo  Shift Dash  Tab Weapon\n" +
                    "RMB/U Arbalest  |  E Barge Volley (3-Wave)  |  Q Heal  R Enchant  C Linebreaker  V Edict  |  F Shrine  |  H Hide";
            }
            var settings = new SerializedObject(hud);
            settings.FindProperty("keybindStrip").objectReferenceValue = strip.gameObject;
            settings.ApplyModifiedPropertiesWithoutUndo();
            strip.gameObject.SetActive(false);
        }

        private static void ConfigureDirector(GameObject go, Camera camera, Transform sky, Transform clouds, StageLayout layout)
        {
            BattlefieldStageDirector director = go.GetComponent<BattlefieldStageDirector>();
            director.trackedCamera = camera;
            director.waterLineWorldY = layout.Stage.waterLineWorldY;
            director.waterReflectionEnabled = true;
            director.autoFireSalvos = false;
            director.warShips = Array.Empty<BuoyantWarShip>();
            director.godRayShafts = Array.Empty<SpriteRenderer>();
            director.enableCatapultSalvos = false;
            director.catapultAnchors = Array.Empty<Transform>();
            director.catapultFireFrames = Array.Empty<Sprite>();
            director.catapultBoulderFrames = Array.Empty<Sprite>();
            director.flickeringBraziers = layout.Fires.ToArray();
            Transform bg2Layer = layout.Backdrop("BG2_OrleansLayer", "BG2_OrleansV5_FarBankRamparts", "BG2");
            director.parallaxLayers = new[]
            {
                Parallax("Sky", sky, 0f, 0f),
                Parallax("Clouds", clouds, 0.06f, 0.45f),
                Parallax("BG3", layout.LivingBackdrop(camera), 0.14f, 0.86f),
                Parallax("BG2", bg2Layer, 0.34f, 0.95f)
            };
            EditorUtility.SetDirty(director);

            // Wire TheaterDirector for reactive Orléans V2 world milestones (ram breach, sluice gate, gate breach)
            if (!go.TryGetComponent(out TheaterDirector theater))
                theater = go.AddComponent<TheaterDirector>();
            theater.SetMilestonesForSetup(new[]
            {
                new TheaterDirector.MilestoneBinding
                {
                    milestoneId = "orleans_ram_breach",
                    cameraShakeStrength = 0.35f
                },
                new TheaterDirector.MilestoneBinding
                {
                    milestoneId = "orleans_sluice_opened",
                    shiftTarget = bg2Layer,
                    shiftDelta = new Vector3(1.5f, 0f, 0f),
                    shiftDurationSec = 2.0f,
                    cameraShakeStrength = 0.30f
                },
                new TheaterDirector.MilestoneBinding
                {
                    milestoneId = "orleans_gate_breached",
                    cameraShakeStrength = 0.45f
                }
            });
            EditorUtility.SetDirty(theater);

            // 《河下安魂》 Drowned Bell × Rain Mirror Theater (replaces all 6 copy-pasted ships!)
            Transform[] bellTransforms = layout.BuildDrownedBellTheater(out Transform[] reliefVolleyAnchors);
            if (!go.TryGetComponent(out OrleansDrownedBellTheater bellTheater))
                bellTheater = go.AddComponent<OrleansDrownedBellTheater>();
            bellTheater.ConfigureBells(bellTransforms);
            EditorUtility.SetDirty(bellTheater);

            // Orléans V2 PowderBlast 12f VFX + Verified CC0 Explosion / Oil Valve SFX Director
            if (!go.TryGetComponent(out OrleansV2EffectDirector fxDirector))
                fxDirector = go.AddComponent<OrleansV2EffectDirector>();
            fxDirector.Configure(layout.Art("VFX_OrleansV2_PowderBlast_12f_Sheet"), layout.Unlit);
            EditorUtility.SetDirty(fxDirector);

            if (!go.TryGetComponent(out AlesiaRampartVolleyRelay relay))
                relay = go.AddComponent<AlesiaRampartVolleyRelay>();
            var settings = new SerializedObject(relay);
            AssignSprites(settings.FindProperty("fireArrowFrames"), LoadSheet(PropsAnim + "VFX_FireArrow_16f_Sheet.png"));
            AssignSprites(settings.FindProperty("trenchArcherFrames"), Array.Empty<Sprite>());
            AssignTransforms(settings.FindProperty("trenchArcherSquads"), reliefVolleyAnchors);
            settings.FindProperty("arrowMaterial").objectReferenceValue = layout.Unlit;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static BattlefieldStageDirector.ParallaxLayerBinding Parallax(string label, Transform root, float x, float y)
        {
            return new BattlefieldStageDirector.ParallaxLayerBinding
            {
                label = label, layerRoot = root, initialPos = root.position, captured = true,
                parallaxFactorX = x, parallaxFactorY = y
            };
        }

        private static Sprite[] LoadSheet(string path) => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .OrderBy(s => s.name, StringComparer.Ordinal).ToArray();

        private static void AssignSprites(SerializedProperty property, Sprite[] sprites)
        {
            if (property == null) return;
            property.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }

        private static void AssignTransforms(SerializedProperty property, IReadOnlyList<Transform> transforms)
        {
            if (property == null) return;
            property.arraySize = transforms.Count;
            for (int i = 0; i < transforms.Count; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = transforms[i];
        }

        private static Transform Place(Transform parent, string name, float x = 0f, float y = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, 0f);
            return go.transform;
        }

        private sealed class StageLayout
        {
            // Orléans V2 anti-homogenized bridge spans (10.6u Ram Breach > D_max=9.8u + Collapsing Planks!)
            private const float RamBreachLeft = 81.0f;
            private const float RamBreachRight = 91.6f;
            private const float CollapseStart = 96.4f;
            private const float CollapseEnd = 114.4f;

            private const string Road = "TILE_OrleansV2_RainStoneBridge";
            private const string Bastion = "TILE_Orleans_TimberDeck";

            private readonly Transform root;
            private readonly Transform hero;
            private readonly Material lit;
            private readonly GameDataLoader data = GameDataLoader.LoadAll();
            private readonly Dictionary<string, string> artPaths = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly Dictionary<string, Sprite[]> artCache = new Dictionary<string, Sprite[]>(StringComparer.Ordinal);
            private readonly Transform[] screens = new Transform[7];

            public List<Light2D> Fires { get; } = new List<Light2D>();
            public Material Unlit { get; }
            public StageData Stage { get; }
            public int EnemyCount { get; private set; }

            public StageLayout(Transform root, Transform hero, Material lit, Material unlit)
            {
                this.root = root;
                this.hero = hero;
                this.lit = lit;
                Unlit = unlit;
                Stage = data.GetStage(StageId);
                for (int i = 0; i < screens.Length; i++)
                    screens[i] = Place(root, $"Screen {i + 1}");

                foreach (string folder in new[] { StageArt, EnemyArt, AlesiaArt })
                {
                    if (!AssetDatabase.IsValidFolder(folder))
                        continue;

                    foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        if (path.EndsWith(".png", StringComparison.Ordinal))
                            artPaths.TryAdd(Path.GetFileNameWithoutExtension(path), path);
                    }
                }
            }

            public Sprite[] Art(params string[] names)
            {
                if (artCache.TryGetValue(names[0], out Sprite[] cached))
                    return cached;

                foreach (string name in names)
                {
                    if (!artPaths.TryGetValue(name, out string path))
                        continue;

                    Sprite[] sprites = LoadSheet(path);
                    if (PixelArtAssetPostprocessor.TryGetSheetSpec(path, out int cols, out int rows,
                        out _, out _, out _, out _) && sprites.Length != cols * rows)
                        continue;
                    if (sprites.Length == 0)
                        continue;

                    artCache[names[0]] = sprites;
                    return sprites;
                }

                Debug.LogWarning($"[Orleans] Missing or unsliced art: {names[0]}.png.");
                artCache[names[0]] = Array.Empty<Sprite>();
                return artCache[names[0]];
            }

            public void BuildRoutes()
            {
                Transform terrain = Place(root, "Terrain");
                // V5 Rain-Slicked Loire Stone Bridge spans (with Screen 3 Ram Breach & Collapsing Plank Chase!)
                Ground(terrain, Road, "West Bridgehead & Causeway", -10.0f, RamBreachLeft, 0f);
                Ground(terrain, Road, "Screen 3 Safe Pier", RamBreachRight, CollapseStart, 0f);
                Ground(terrain, Road, "Gatehouse & Tower Approach", CollapseEnd, 240.0f, 0f);
                Ground(terrain, Road, "East Barbican Approach", 240.0f, 292.5f, 0f);
                BastionGround(terrain, Bastion, "Barbican Step 1", 240.0f, 241.0f, 0.875f);
                BastionGround(terrain, Bastion, "Barbican Step 2", 241.0f, 242.0f, 1.4375f);
                BastionGround(terrain, Bastion, "Barbican Courtyard", 242.0f, 292.5f, 2.0f);
                Box(Place(terrain, "Right Boundary Wall", 279.5f, 5f), GroundLayer, new Vector2(0.5f, 13f));
                Box(Place(terrain, "Western Boundary", 0.5f, 5f), GroundLayer, new Vector2(0.5f, 13f));
                Place(root, Stage.bottomBandType, 0f, Stage.waterLineWorldY);

                Sprite px = AssetDatabase.LoadAssetAtPath<Sprite>(PixelArt);

                // === SCREEN 1 (0..40): West Bridgehead, Ares Shrine #1 & Pushable Battering Ram ===
                Transform s1 = screens[0];
                Transform westGate = Prop(s1, "PROP_OrleansV2_OilGatehouse", 7.5f);
                FireLightOnly(westGate, -1.6f, 2.5f, 2.8f, 6.8f);
                FireLightOnly(westGate, 1.6f, 2.5f, 2.8f, 6.8f);
                Prop(s1, "PROP_Orleans_Banners", 12.6f);
                Shrine(s1, "ShrineAres_Orleans_Start", 16.0f);
                Quiver(s1, 1, 20.2f, 0f);
                Prop(s1, "PROP_OrleansV2_StoneShrineArch", 34.0f, 0f);

                // Pushable Battering Ram (brisk ~21.8u push from S2 into the un-jumpable 10.6u S3 breach!)
                Transform ramBridge = Place(screens[2], "RamBreachRampCollider", (RamBreachLeft + RamBreachRight) * 0.5f, -0.15f);
                Box(ramBridge, GroundLayer, new Vector2(RamBreachRight - RamBreachLeft + 0.6f, 0.35f));
                ramBridge.gameObject.SetActive(false);
                Transform ram = Place(screens[1], "PROP_OrleansV2_BatteringRam", 64.0f, 0f);
                Renderer(ram, Art("PROP_OrleansV2_BatteringRam").FirstOrDefault(), lit, "Play", 3);
                Box(ram, LayerMask.NameToLayer("Default"), new Vector2(6.5f, 2.8f)).isTrigger = true;
                var ramComp = ram.gameObject.AddComponent<PushableBatteringRam>();
                ramComp.Configure(hero, 58.0f, (RamBreachLeft + RamBreachRight) * 0.5f - 0.5f, ramBridge.gameObject);
                FireLightOnly(ram, -3.4f, 1.6f, 2.0f, 5.2f);

                // === SCREEN 2 (40..80): Rain-Lashed Causeway + Overhead Chain Rail + Oil Cart Escort ===
                Transform s2 = screens[1];
                AnimatedBonfire(Prop(s2, "LM_Orleans_PitchCauldron", 47.0f), 0.88f, 1.0f, 3.0f, 6.8f, 0.3f);
                Quiver(s2, 2, 50.5f, 0f);
                Prop(s2, "PROP_Orleans_Banners", 53.5f);
                Prop(s2, "PROP_OrleansV2_SiegeMantlet", 58.0f, 0f);
                Prop(s2, "PROP_Orleans_Banners", 70.5f);
                AnimatedBonfire(Prop(s2, "LM_Orleans_PitchCauldron", 73.5f), 0.88f, 1.0f, 3.0f, 6.8f, 1.4f);
                OverheadIronRail(s2, "S2_GrapplerRail", 49.0f, 64.0f, 6.275f);

                // === SCREEN 3 (80..120): Ram Breach + Pier Caps + 4 Sequential Collapsing Bridge Planks Chase! ===
                Transform s3 = screens[2];
                Transform s3Barricade = Prop(s3, "LM_Orleans_SiegeBarricade", 77.2f);
                AnimatedBonfire(s3Barricade, 0.55f, 0.90f, 2.6f, 6.2f, 0.9f, -1);
                // Clean broken stone pier end-caps eliminate mid-arch scissor cuts!
                Sprite pierCap = Art("PROP_OrleansV2_StonePierCap").FirstOrDefault();
                foreach (float capX in new[] { RamBreachLeft - 0.55f, RamBreachRight + 0.55f, CollapseStart - 0.55f, CollapseEnd + 0.55f })
                {
                    Transform cap = Place(s3, $"BridgePierCap_{capX:0}", capX, 0f);
                    Renderer(cap, pierCap, lit, "Play", 2);
                }
                Sprite plankSprite = Art("PROP_OrleansV2_CollapsePlank").FirstOrDefault();
                for (int pIdx = 0; pIdx < 4; pIdx++)
                {
                    float pxCenter = CollapseStart + 2.0f + pIdx * 4.65f;
                    Transform plank = Place(s3, $"CollapsingPlank_{pIdx + 1}", pxCenter, 0f);
                    BoxCollider2D pcol = Box(plank, GroundLayer, new Vector2(3.6f, 0.45f));
                    pcol.offset = new Vector2(0f, -0.225f);
                    Transform plankVis = Place(plank, "PlankVisual", pxCenter, 0f);
                    plankVis.localPosition = Vector3.zero;
                    SpriteRenderer psr = Renderer(plankVis, plankSprite, lit, "Play", 2);
                    psr.drawMode = SpriteDrawMode.Tiled;
                    psr.size = new Vector2(3.6f, plankSprite ? plankSprite.bounds.size.y : 1.0f);
                    var plankComp = plank.gameObject.AddComponent<CollapsingBridgePlank>();
                    var pso = new SerializedObject(plankComp);
                    pso.FindProperty("solidCollider").objectReferenceValue = pcol;
                    pso.FindProperty("visualRenderer").objectReferenceValue = psr;
                    pso.ApplyModifiedPropertiesWithoutUndo();
                }
                OverheadIronRail(s3, "S3_GrapplerRail", 96.5f, 113.5f, 6.375f);
                Prop(s3, "PROP_Orleans_Banners", 115.2f);
                Prop(s3, "PROP_OrleansV2_StoneShrineArch", 118.2f, 0f);

                // === SCREEN 4 (120..160): Les Tourelles Boiling-Oil Gatehouse + Riveted Pipe Chute + Shootable Oil Valve ===
                Transform s4 = screens[3];
                Transform oilGate = Prop(s4, "PROP_OrleansV2_OilGatehouse", 136.0f, 0f);
                FireLightOnly(oilGate, 0f, 4.8f, 3.6f, 8.2f);
                // Riveted iron conduit pipe physically linking left turret valve (132.55, 3.85) -> center murder-hole cauldron chute (136.0, 5.15)!
                Transform pipeChute = Place(s4, "OrleansOilPipeChute", 134.30f, 3.55f);
                Renderer(pipeChute, Art("PROP_OrleansV2_OilPipeChute").FirstOrDefault(), lit, "PlayBack", 4);
                // Crisp native 16-PPU 8-frame viscous dark-pitch & molten-amber boiling oil stream pouring straight from chute mouth!
                Sprite[] oilPourFrames = Art("VFX_OrleansV2_BoilingOilPour_8f_Sheet");
                Transform oilColumn = Place(s4, "BoilingOilColumn", 136.0f, 0f);
                SpriteRenderer colSr = Renderer(oilColumn, oilPourFrames.FirstOrDefault(), Unlit, "PlayFront", 4);
                var oilLoop = oilColumn.gameObject.AddComponent<AnimatedSpriteLoop2D>();
                oilLoop.targetRenderer = colSr;
                oilLoop.frames = oilPourFrames;
                oilLoop.framesPerSecond = 14f;
                var spout = oilColumn.gameObject.AddComponent<BoilingOilSpoutHazard>();
                spout.Configure(colSr, 4.6f);

                // Shootable weathered bronze Oil Valve bolted cleanly onto the left flange bracket of OrleansOilPipeChute!
                Transform valve = Place(s4, "OrleansOilValve_Gatehouse", 132.55f, 3.85f);
                SpriteRenderer valveSr = Renderer(valve, Art("PROP_OrleansV2_OilValve").FirstOrDefault(), lit, "Play", 6);
                Box(valve, LayerMask.NameToLayer("Default"), new Vector2(1.8f, 1.8f)).isTrigger = true;
                var valveMech = valve.gameObject.AddComponent<OrleansOilValveMechanism>();
                valveMech.Configure(spout, valveSr);

                Shrine(s4, "ShrineAres_Orleans_Mid", 150.0f, 0f);
                Prop(s4, "PROP_OrleansV2_SiegeMantlet", 144.0f, 0f);
                Quiver(s4, 3, 155.5f, 0f);

                // === SCREEN 5 (160..200): Single-Screen 3-Tier Vertical Crank Tower Ascent + Visible Catwalks & Portcullis ===
                Transform s5 = screens[4];
                Transform towerMain = Prop(s5, "PROP_OrleansV2_CrankTower", 177.5f, 0f);
                Transform towerEast = Prop(s5, "PROP_OrleansV2_CrankTower", 186.5f, 0f);
                FireLightOnly(towerMain, 0f, 6.2f, 2.8f, 7.0f);
                FireLightOnly(towerEast, 0f, 6.2f, 2.8f, 7.0f);
                // 3 exact timber-aligned vertical combat tiers (y=0, y=2.75u mid deck, y=5.75u roof crank deck!)
                Platform(s5, "CrankTower_MidDeck", 173.5f, 190.5f, TowerMidDeckY);
                Platform(s5, "CrankTower_RoofDeck", 174.0f, 190.0f, TowerRoofDeckY);
                // Visible timber catwalk planks bridging the 3.0u gap between the twin towers!
                foreach (float cwY in new[] { TowerMidDeckY, TowerRoofDeckY })
                {
                    Transform cw = Place(s5, $"TowerCatwalk_{cwY:0.0}", 182.0f, cwY);
                    SpriteRenderer cwsr = Renderer(cw, plankSprite, lit, "Play", 1);
                    cwsr.drawMode = SpriteDrawMode.Tiled;
                    cwsr.size = new Vector2(3.6f, plankSprite ? plankSprite.bounds.size.y : 1.0f);
                }
                OverheadIronRail(s5, "S5_GrapplerRail", 175.0f, 188.0f, 10.975f);
                AnimatedBonfire(Prop(s5, "LM_Orleans_PitchCauldron", 168.0f), 0.88f, 1.0f, 3.0f, 6.8f, 0.8f);

                // Inner gate: iron portcullis seated flush down to bridge deck inside the stone gatehouse arch & clipped by SpriteMask.
                const float innerGateX = 196.5f;
                const float archHeight = 3.35f;
                Transform innerGatehouse = Prop(s5, "PROP_OrleansV2_OilGatehouse", innerGateX, 0f);
                innerGatehouse.name = "InnerGatehouse_Frame";
                if (innerGatehouse.TryGetComponent(out SpriteRenderer igSr)) igSr.sortingOrder = 3;
                FireLightOnly(innerGatehouse, 0f, 4.6f, 2.6f, 6.4f);
                Transform portcullis = Place(s5, "InnerPortcullisGate", innerGateX, -1.05f);
                SpriteRenderer portSr = Renderer(portcullis, Art("PROP_OrleansV2_PortcullisGate").FirstOrDefault(), lit, "PlayBack", 2);
                portSr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                // L17: Never place a permanent invisible blocking wall across an open-looking archway; portcullis auto-hoists smoothly as Hero approaches!
                BoxCollider2D portCol = Box(portcullis, GroundLayer, new Vector2(1.0f, 7.0f));
                portCol.offset = new Vector2(0f, 3.5f);
                portCol.enabled = false;
                if (px)
                {
                    Transform archMask = Place(s5, "InnerGate_ArchMask", innerGateX, archHeight * 0.5f);
                    var mask = archMask.gameObject.AddComponent<SpriteMask>();
                    mask.sprite = px;
                    int playBackLayer = SortingLayer.NameToID("PlayBack");
                    mask.isCustomRangeActive = true;
                    mask.backSortingLayerID = playBackLayer;
                    mask.backSortingOrder = 1;
                    mask.frontSortingLayerID = playBackLayer;
                    mask.frontSortingOrder = 2;
                    archMask.localScale = new Vector3(2.2f / px.bounds.size.x, archHeight / px.bounds.size.y, 1f);
                }

                // Visible spoked iron Roof Winch Crank seated squarely on the open left y=5.75u roof deck!
                Transform winch = Place(s5, "RoofWinchCrank", 176.8f, TowerRoofDeckY);
                Renderer(winch, Art("PROP_OrleansV2_RoofWinchVisual").FirstOrDefault(), lit, "Play", 6);
                BoxCollider2D winchCol = Box(winch, LayerMask.NameToLayer("Default"), new Vector2(2.4f, 2.2f));
                winchCol.offset = new Vector2(0f, 1.1f);
                winchCol.isTrigger = true;
                var crank = winch.gameObject.AddComponent<RoofWinchCrankMechanism>();
                // Lift 4.10u so hoisted iron spikes sit at y=3.05u, cleanly clearing Hero's 2.74u head!
                crank.Configure(hero, portcullis, 2.0f, 4.10f);
                Quiver(s5, 5, 179.2f, TowerRoofDeckY);

                // === SCREEN 6 (200..240): Inner Causeway + Burning Gothic Chapel + Ambush Gauntlet ===
                Transform s6 = screens[5];
                Prop(s6, "PROP_OrleansV2_StoneShrineArch", 205.5f, 0f);
                Quiver(s6, 4, 208.5f, 0f);
                Transform chapel = Prop(s6, "LM_Orleans_RuinedChapel", 212.5f);
                Light2D chapelLight = AnimatedBonfire(chapel, 1.75f, 0.92f, 3.6f, 8.4f, 0.5f, -1);
                Transform chapelFlame = chapel.Find("BonfireFlame_16f");
                if (chapelFlame) chapelFlame.localPosition = new Vector3(-0.55f, 1.75f, 0f);
                if (chapelLight) chapelLight.transform.localPosition = new Vector3(-0.55f, 2.35f, 0f);
                Transform chapelSmoke = Loop(chapel, "VFX_WatchtowerSmoke_16f_Sheet.png", "Chapel Smoke", 2.95f);
                chapelSmoke.localPosition = new Vector3(-0.55f, 2.95f, 0f);
                AnimatedBonfire(Prop(s6, "LM_Orleans_SiegeBarricade", 226.0f), 0.55f, 0.90f, 2.8f, 6.6f, 1.8f, -1);
                Prop(s6, "PROP_OrleansV2_SiegeMantlet", 220.5f, 0f);
                Prop(s6, "PROP_Orleans_Banners", 232.2f);
                Shrine(s6, "ShrineAres_Orleans_Barbican", 235.5f, 0f);

                // === SCREEN 7 (240..280): East Furnace Courtyard + OilGateMaster System Elite + 2 Stanchion Boiler Valves ===
                Transform s7 = screens[6];
                Transform eastGate = Prop(s7, "PROP_OrleansV2_OilGatehouse", 268.0f, 2.0f);
                FireLightOnly(eastGate, -1.6f, 2.5f, 3.2f, 7.6f);
                FireLightOnly(eastGate, 1.6f, 4.8f, 3.8f, 8.6f);
                // Native 1.0x pixel flames (zero Mixels!) with generous horizontal clearance from courtyard banners
                AnimatedBonfire(Prop(s7, "LM_Orleans_WarBonfire", 245.5f, 2.0f), 1.78f, 1.05f, 3.8f, 8.6f, 0.7f, -1);
                AnimatedBonfire(Prop(s7, "LM_Orleans_WarBonfire", 277.0f, 2.0f), 1.78f, 1.05f, 3.8f, 8.6f, 2.1f, -1);
                Prop(s7, "PROP_Orleans_Banners", 251.2f, 2.0f);
                Prop(s7, "PROP_Orleans_Banners", 273.5f, 2.0f);

                // Two shootable Boiler Pressure Valves mounted cleanly on riveted Iron Pipe Stanchions rising from courtyard y=2.0u!
                Sprite pipeArt = Art("PROP_OrleansV2_IronPipeStanchion").FirstOrDefault();
                foreach (float vx in new[] { 255.5f, 271.2f })
                {
                    Transform stanchion = Place(s7, $"ArenaBoilerPipe_{vx:0}", vx, 2.0f);
                    Renderer(stanchion, pipeArt, lit, "PlayBack", 2);
                    Transform arenaValve = Place(s7, $"ArenaBoilerValve_{vx:0}", vx, 4.85f);
                    SpriteRenderer avSr = Renderer(arenaValve, Art("PROP_OrleansV2_OilValve").FirstOrDefault(), lit, "Play", 6);
                    Box(arenaValve, LayerMask.NameToLayer("Default"), new Vector2(1.8f, 1.8f)).isTrigger = true;
                    arenaValve.gameObject.AddComponent<OrleansOilValveMechanism>().Configure(null, avSr);
                }
            }

            private void OverheadIronRail(Transform parent, string name, float leftX, float rightX, float y)
            {
                Sprite railArt = Art("PROP_OrleansV2_OverheadRail").FirstOrDefault();
                if (!railArt) return;
                Transform rail = Place(parent, name, (leftX + rightX) * 0.5f, y);
                SpriteRenderer sr = Renderer(rail, railArt, lit, "PlayBack", 1);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(Mathf.Max(2f, rightX - leftX), railArt.bounds.size.y);
            }

            public Transform Backdrop(string label, string art, string sortingLayer)
            {
                Transform layer = Place(root, label, 0f, BankY);
                Sprite sprite = Art(art).FirstOrDefault();
                if (!sprite) return layer;

                float width = sprite.rect.width / sprite.pixelsPerUnit;
                for (float left = -40f; left < 320f; left += width)
                {
                    Transform tile = Place(layer, label + " Tile", left + width * 0.5f, BankY);
                    Renderer(tile, sprite, Unlit, sortingLayer, 0);
                }
                return layer;
            }

            public Transform LivingBackdrop(Camera camera)
            {
                Transform layer = Backdrop("BG3_OrleansLayer", "BG3_OrleansV5_LoireCathedralVista", "BG3");
                Sprite[] smokeFrames = Art("VFX_BG_OppidumSmoke_12f_Sheet");
                Sprite pixel = AssetDatabase.LoadAssetAtPath<Sprite>(PixelArt);
                var smokeAnchors = new List<Transform>();
                var fireAnchors = new List<Transform>();
                var launchPairs = new List<Vector2>();

                foreach (Transform tile in layer)
                {
                    Sprite sprite = tile.GetComponent<SpriteRenderer>().sprite;
                    if (!sprite) continue;
                    Vector2 AtPixel(float x, float yFromBottom) => (Vector2)tile.position +
                        (new Vector2(x, yFromBottom) - sprite.pivot) / sprite.pixelsPerUnit;

                    // Align subtle animated smoke wisps directly onto V5 Sainte-Croix Cathedral & distant Les Tourelles fire sites
                    foreach (Vector2 firePos in new[] { AtPixel(238f, 148f), AtPixel(556f, 124f) })
                    {
                        Transform smoke = Place(tile, "Orleans Cathedral Smoke", firePos.x, firePos.y);
                        smoke.localScale = Vector3.one * 0.34f;
                        Renderer(smoke, smokeFrames.FirstOrDefault(), Unlit, "BG3", 2).color = new Color(0.58f, 0.62f, 0.72f, 0.48f);
                        smokeAnchors.Add(smoke);
                    }
                }

                var living = layer.gameObject.AddComponent<OrleansLivingBackdrop>();
                var settings = new SerializedObject(living);
                AssignSprites(settings.FindProperty("smokeFrames"), smokeFrames);
                AssignSprites(settings.FindProperty("fireBoulderFrames"), Array.Empty<Sprite>()); // ZERO Era 2 catapult fireballs!
                AssignSprites(settings.FindProperty("rainCurtainFrames"), Art("VFX_Orleans_RainCurtain_12f_Sheet"));
                settings.FindProperty("pixelSprite").objectReferenceValue = pixel;
                settings.FindProperty("unlitMaterial").objectReferenceValue = Unlit;
                settings.FindProperty("trackedCamera").objectReferenceValue = camera;
                AssignTransforms(settings.FindProperty("smokeAnchors"), smokeAnchors);
                AssignTransforms(settings.FindProperty("fireGlowAnchors"), fireAnchors);
                SerializedProperty pairs = settings.FindProperty("distantSiegeLaunchPairs");
                pairs.arraySize = 0;
                settings.ApplyModifiedPropertiesWithoutUndo();
                living.SyncRainToCamera(new Vector3(20f, 3.35f, 0f), 0f);
                return layer;
            }

            public Transform[] BuildDrownedBellTheater(out Transform[] reliefVolleyAnchors)
            {
                Transform theaterRoot = Place(root, "Orleans_DrownedBell_Theater");
                Sprite[] bellFrames = Art("PROP_OrleansV2_DrownedBell_12f_Sheet");
                // 3 monumental half-submerged Drowned Cathedral Bells along the glassy Loire mirror (ZERO ships!)
                float[] bellXs = { 58.0f, 146.0f, 224.0f };
                var bells = new List<Transform>(bellXs.Length);
                for (int i = 0; i < bellXs.Length; i++)
                {
                    Transform bell = Place(theaterRoot, $"DrownedCathedralBell_{i + 1}", bellXs[i], DrownedBellWaterY);
                    var loop = bell.gameObject.AddComponent<AnimatedSpriteLoop2D>();
                    loop.targetRenderer = Renderer(bell, bellFrames.FirstOrDefault(), lit, "PlayFront", 2);
                    loop.frames = bellFrames;
                    loop.framesPerSecond = 6f;
                    loop.initialPhaseOffset = i * 3.7f;
                    bells.Add(bell);
                }

                // 6 localized French relief volley launch points spanning all 7 screens (replaces ships!)
                Transform volleyRoot = Place(root, "FrenchReliefVolleyAnchors");
                float[] volleyXs = { 28.0f, 76.0f, 134.0f, 178.0f, 218.0f, 256.0f };
                var anchors = new List<Transform>(volleyXs.Length);
                for (int i = 0; i < volleyXs.Length; i++)
                    anchors.Add(Place(volleyRoot, $"FrenchReliefPoint_{i + 1}", volleyXs[i], 2.8f));
                reliefVolleyAnchors = anchors.ToArray();
                return bells.ToArray();
            }

            public void BuildEnemies()
            {
                // Screen 1: Bridgehead ambush behind Pushable Battering Ram
                SpawnModular(1, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, 0.04f, 32.5f);
                SpawnModular(1, "enm_e2_orl_powder_porter", OrleansV2EnemyArchetype.PowderPorter, 0.04f, 37.5f);

                // Screen 2: Overhead Chain Grappler (locked to S2_GrapplerRail at y=6.275u, sweeps Hero at deck y=0!) + Rolling Oil Cart
                SpawnModular(2, "enm_e2_orl_chain_grappler", OrleansV2EnemyArchetype.ChainGrappler, 1.15f, 56.5f, railSpan: 7.5f);
                SpawnModular(2, "enm_e2_orl_oil_cart", OrleansV2EnemyArchetype.OilCart, 0.04f, 69.8f);
                SpawnModular(2, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, 0.04f, 74.8f);

                // Screen 3: Collapsing Plank Chase — Sappers & Overhead Grappler!
                SpawnModular(3, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, 0.04f, 94.0f);
                SpawnModular(3, "enm_e2_orl_chain_grappler", OrleansV2EnemyArchetype.ChainGrappler, 1.25f, 105.0f, railSpan: 8.5f);
                SpawnModular(3, "enm_e2_orl_powder_porter", OrleansV2EnemyArchetype.PowderPorter, 0.04f, 117.5f);

                // Screen 4: Les Tourelles Boiling-Oil Gatehouse Defenders (positioned squarely in diverted oil splash!)
                SpawnModular(4, "enm_e2_orl_oil_cart", OrleansV2EnemyArchetype.OilCart, 0.04f, 139.0f);
                SpawnModular(4, "enm_e2_orl_powder_porter", OrleansV2EnemyArchetype.PowderPorter, 0.04f, 142.8f);

                // Screen 5: Single-Screen 3-Tier Vertical Crank Tower Defenders!
                SpawnModular(5, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, 0.04f, 173.0f);
                SpawnModular(5, "enm_e2_orl_chain_grappler", OrleansV2EnemyArchetype.ChainGrappler, 5.85f, 181.5f, railSpan: 6.5f);
                SpawnModular(5, "enm_e2_orl_powder_porter", OrleansV2EnemyArchetype.PowderPorter, TowerMidDeckY + 0.04f, 185.0f);
                SpawnModular(5, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, TowerRoofDeckY + 0.04f, 185.5f);

                // Screen 6: Inner Causeway Oil Cart + Porter Gauntlet
                SpawnModular(6, "enm_e2_orl_oil_cart", OrleansV2EnemyArchetype.OilCart, 0.04f, 217.0f);
                SpawnModular(6, "enm_e2_orl_powder_porter", OrleansV2EnemyArchetype.PowderPorter, 0.04f, 223.0f);
                SpawnModular(6, "enm_e2_orl_bridge_sapper", OrleansV2EnemyArchetype.BridgeSapper, 0.04f, 231.0f);

                // Screen 7: Stage-End System Elite — Boiling-Oil Gate Master (Boiler-Pressure Mechanics!)
                SpawnModular(7, "enm_e2_elite_oil_gate_master", OrleansV2EnemyArchetype.OilGateMaster, 2.04f, 263.0f);
            }

            private void SpawnModular(int screen, string enemyId, OrleansV2EnemyArchetype archetype, float y, float x, float railSpan = 6f)
            {
                EnemyData enemy = data.GetEnemy(enemyId);
                if (enemy == null)
                    throw new InvalidOperationException($"[Orleans] Missing enemy data '{enemyId}' in enemies.json.");

                string label = enemy.isElite ? "E2_Elite_OilGateMaster" : $"{enemy.spriteId}_{x:0}";
                Transform go = Place(screens[screen - 1], label, x, y);
                Sprite[] idle = Clip(enemy, "Idle", 12);
                SpriteRenderer renderer = Renderer(go, idle.FirstOrDefault(), lit, "Play", enemy.isElite ? 11 : 9);
                renderer.flipX = true;

                var body = go.gameObject.AddComponent<Rigidbody2D>();
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                body.constraints = RigidbodyConstraints2D.FreezeRotation;
                if (archetype == OrleansV2EnemyArchetype.ChainGrappler)
                    body.gravityScale = 0f;

                Vector2 size = archetype switch
                {
                    OrleansV2EnemyArchetype.OilGateMaster => new Vector2(1.45f, 3.25f),
                    OrleansV2EnemyArchetype.OilCart => new Vector2(2.40f, 2.10f),
                    OrleansV2EnemyArchetype.BridgeSapper => new Vector2(1.35f, 1.55f),
                    OrleansV2EnemyArchetype.ChainGrappler => new Vector2(1.15f, 2.85f),
                    _ => new Vector2(1.05f, 2.15f)
                };
                Box(go, LayerMask.NameToLayer("Enemy"), size).offset = new Vector2(0f, size.y * 0.5f);

                EnemyMotorKind motor = archetype switch
                {
                    OrleansV2EnemyArchetype.ChainGrappler => EnemyMotorKind.PendulumRail,
                    OrleansV2EnemyArchetype.OilCart => EnemyMotorKind.RollCart,
                    OrleansV2EnemyArchetype.BridgeSapper => EnemyMotorKind.Crawl,
                    _ => EnemyMotorKind.Walk
                };
                WeakPointTag wp = archetype switch
                {
                    OrleansV2EnemyArchetype.PowderPorter => WeakPointTag.PowderJar,
                    OrleansV2EnemyArchetype.ChainGrappler => WeakPointTag.ChainAnchor,
                    OrleansV2EnemyArchetype.OilCart => WeakPointTag.OilValve,
                    OrleansV2EnemyArchetype.OilGateMaster => WeakPointTag.FurnaceCore,
                    _ => WeakPointTag.None
                };

                var actor = go.gameObject.AddComponent<ModularEnemyActor>();
                actor.Configure(enemy.id, motor, enemy.maxHp, enemy.goldFirstClear, enemy.isElite, wp, false, hero);
                var actorSo = new SerializedObject(actor);
                actorSo.FindProperty("spriteRenderer").objectReferenceValue = renderer;
                actorSo.FindProperty("sinkWorldY").floatValue = -3.65f;
                actorSo.ApplyModifiedPropertiesWithoutUndo();

                var anim = go.gameObject.AddComponent<ModularEnemyAnimator>();
                var animSo = new SerializedObject(anim);
                animSo.FindProperty("targetRenderer").objectReferenceValue = renderer;
                AssignSprites(animSo.FindProperty("idleFrames"), idle);
                AssignSprites(animSo.FindProperty("walkFrames"), Clip(enemy, "Walk", 12));
                AssignSprites(animSo.FindProperty("attackFrames"), Clip(enemy, "Attack", enemy.isElite ? 16 : 12));
                if (enemy.isElite)
                    AssignSprites(animSo.FindProperty("ventFrames"), Clip(enemy, "Vent", 16));
                AssignSprites(animSo.FindProperty("hurtFrames"), Clip(enemy, "Hurt", 12));
                AssignSprites(animSo.FindProperty("deathFrames"), Clip(enemy, "Death", enemy.isElite ? 16 : 12));
                animSo.ApplyModifiedPropertiesWithoutUndo();

                var boot = go.gameObject.AddComponent<OrleansV2ArchetypeBootstrap>();
                boot.ConfigureArchetype(archetype, x - railSpan, x + railSpan, enemy.isElite ? 22f : 16f);
                EnemyCount++;
            }

            private Sprite[] Clip(EnemyData enemy, string clip, int count, params string[] aliases)
            {
                string[] names = new[] { clip }.Concat(aliases)
                    .Select(name => $"{enemy.spriteId}_{name}_{count}f_Sheet").ToArray();
                return Art(names);
            }

            private void Ground(Transform parent, string art, string name, float left, float right, float y)
            {
                float width = right - left;
                Transform strip = Place(parent, name, (left + right) * 0.5f, y);
                BoxCollider2D collider = Box(strip, GroundLayer, new Vector2(width, 2f));
                collider.offset = Vector2.down;
                Sprite sprite = Art(art).FirstOrDefault();
                if (!sprite) return;
                SpriteRenderer sr = Renderer(strip, sprite, lit, "Play", 0);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(width, sprite.bounds.size.y);
            }

            private void BastionGround(Transform parent, string art, string name, float left, float right, float y)
            {
                float width = right - left;
                float height = Mathf.Max(0.875f, y);
                Transform strip = Place(parent, name, (left + right) * 0.5f, y);
                BoxCollider2D collider = Box(strip, GroundLayer, new Vector2(width, height));
                collider.offset = new Vector2(0f, -height * 0.5f);
                Sprite sprite = Art(art).FirstOrDefault();
                if (!sprite) return;
                SpriteRenderer sr = Renderer(strip, sprite, lit, "Play", 1);
                sr.drawMode = SpriteDrawMode.Tiled;
                // Uses 14px top 9-slice border on TILE_Orleans_TimberDeck so crisp top paving terminates dead-flush at y=0.0u!
                sr.size = new Vector2(width, height);
            }

            private static BoxCollider2D Box(Transform tf, int layer, Vector2 size)
            {
                tf.gameObject.layer = layer;
                var box = tf.gameObject.AddComponent<BoxCollider2D>();
                box.size = size;
                return box;
            }

            private static void Platform(Transform parent, string name, float left, float right, float y)
            {
                Transform deck = Place(parent, name, (left + right) * 0.5f, y);
                BoxCollider2D box = Box(deck, DeckLayer, new Vector2(right - left, 0.16f));
                box.offset = new Vector2(0f, -0.08f);
                box.usedByEffector = true;
                var effector = deck.gameObject.AddComponent<PlatformEffector2D>();
                effector.useOneWay = true;
                effector.useOneWayGrouping = true;
                effector.surfaceArc = 120f;
                effector.useSideFriction = false;
                effector.useSideBounce = false;
            }

            private Transform Prop(Transform parent, string art, float x, float y = 0f)
            {
                Transform prop = Place(parent, art, x, y);
                Sprite sprite = Art(art).FirstOrDefault();
                if (sprite) Renderer(prop, sprite, lit, "PlayBack", 0);
                return prop;
            }

            private static SpriteRenderer Renderer(Transform tf, Sprite sprite, Material material, string layer, int order)
            {
                var sr = tf.gameObject.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = material;
                sr.sprite = sprite;
                sr.sortingLayerName = layer;
                sr.sortingOrder = order;
                return sr;
            }

            private Light2D AnimatedBonfire(Transform prop, float flameOffsetY, float flameScale, float intensity = 3.2f, float outerRadius = 7.6f, float phaseOffset = 0f, int sortingOrder = -1)
            {
                Transform flame = Loop(prop, "VFX_BrazierFire_16f_Sheet.png", "BonfireFlame_16f", flameOffsetY);
                flame.localScale = new Vector3(flameScale, flameScale, 1f);
                if (flame.TryGetComponent(out AnimatedSpriteLoop2D loop))
                {
                    loop.framesPerSecond = 14f;
                    loop.initialPhaseOffset = phaseOffset;
                    if (loop.targetRenderer)
                    {
                        loop.targetRenderer.sortingLayerName = "PlayBack";
                        loop.targetRenderer.sortingOrder = sortingOrder;
                    }
                }
                return FireLightOnly(prop, 0f, flameOffsetY + 0.45f, intensity, outerRadius);
            }

            private Light2D FireLightOnly(Transform prop, float offsetX, float offsetY, float intensity = 2.8f, float outerRadius = 6.8f)
            {
                var light = Place(prop, "Warm Fire Light", prop.position.x + offsetX, prop.position.y + offsetY)
                    .gameObject.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = new Color(1f, 0.54f, 0.18f);
                light.intensity = intensity;
                light.falloffIntensity = 0.58f;
                light.pointLightInnerRadius = 0.85f;
                light.pointLightOuterRadius = outerRadius;
                ConfigureLightLayers(light);
                Fires.Add(light);
                return light;
            }

            private (Transform flame, Light2D light) Fire(Transform prop, float offsetY)
            {
                Transform flame = Loop(prop, "VFX_BrazierFire_16f_Sheet.png", "BrazierFire_16f", offsetY);
                if (flame.TryGetComponent(out AnimatedSpriteLoop2D loop) && loop.targetRenderer)
                {
                    loop.targetRenderer.sortingLayerName = "PlayBack";
                    loop.targetRenderer.sortingOrder = -1;
                }
                var light = Place(prop, "Warm Fire Light", prop.position.x, prop.position.y + offsetY)
                    .gameObject.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = new Color(1f, 0.54f, 0.18f);
                light.intensity = 3.0f;
                light.falloffIntensity = 0.58f;
                light.pointLightInnerRadius = 0.7f;
                light.pointLightOuterRadius = 6.6f;
                ConfigureLightLayers(light);
                Fires.Add(light);
                return (flame, light);
            }

            private static void ConfigureLightLayers(Light2D light)
            {
                var settings = new SerializedObject(light);
                SerializedProperty layers = settings.FindProperty("m_ApplyToSortingLayers");
                if (layers != null)
                {
                    string[] names = { "PlayBack", "Play", "PlayFront" };
                    layers.arraySize = names.Length;
                    for (int i = 0; i < names.Length; i++)
                        layers.GetArrayElementAtIndex(i).intValue = SortingLayer.NameToID(names[i]);
                }
                SerializedProperty nmQuality = settings.FindProperty("m_NormalMapQuality");
                if (nmQuality != null) nmQuality.intValue = 2; // Accurate Sobel normal-map lighting!
                SerializedProperty nmDist = settings.FindProperty("m_NormalMapDistance");
                if (nmDist != null) nmDist.floatValue = 2.2f;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            private Transform Loop(Transform parent, string file, string name, float offsetY)
            {
                Transform go = Place(parent, name, parent.position.x, parent.position.y + offsetY);
                Sprite[] frames = LoadSheet(PropsAnim + file);
                if (frames.Length == 0) return go;
                var loop = go.gameObject.AddComponent<AnimatedSpriteLoop2D>();
                // L14: Environmental flames & smoke strictly stay on PlayBack behind Hero (Play:10) and Enemies (Play:9..11)!
                loop.targetRenderer = Renderer(go, frames[0], Unlit, "PlayBack", 3);
                loop.frames = frames;
                return go;
            }

            private void Shrine(Transform parent, string name, float x, float y = 0f)
            {
                Transform shrine = Prop(parent, "PROP_Alesia_AresShrine", x, y);
                shrine.name = name;
                shrine.localScale = Vector3.one * 1.32f;
                // Cool rain-wet slate tint integrates the stone Ares statue harmoniously with wet Gothic masonry
                if (shrine.TryGetComponent(out SpriteRenderer shrineSr))
                    shrineSr.color = new Color32(196, 206, 224, 255);
                Transform brazier = Prop(parent, "PROP_Orleans_Brazier", x + 2.55f, y);
                var (flame, light) = Fire(brazier, 0.85f);
                flame.gameObject.SetActive(false);
                light.enabled = false;

                var settings = new SerializedObject(shrine.gameObject.AddComponent<AresStatueSavepoint>());
                settings.FindProperty("checkpointId").stringValue = name;
                settings.FindProperty("stageId").stringValue = StageId;
                settings.FindProperty("brazierFireObject").objectReferenceValue = flame.gameObject;
                settings.FindProperty("brazierPointLight").objectReferenceValue = light;
                settings.FindProperty("brazierAnchor").objectReferenceValue = flame;
                settings.FindProperty("interactRadius").floatValue = 3.2f;
                settings.FindProperty("startLit").boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            private void Quiver(Transform parent, int index, float x, float y)
            {
                const string vfx = "Assets/Art/Era1/VFX/";
                Sprite full = LoadSheet(vfx + "PROP_ArrowQuiver_Full.png").FirstOrDefault();
                Sprite empty = LoadSheet(vfx + "PROP_ArrowQuiver_Empty.png").FirstOrDefault();
                Transform quiver = Place(parent, "ArrowQuiver_" + index, x, y);
                Renderer(quiver, full, lit, "Play", 6);
                var settings = new SerializedObject(quiver.gameObject.AddComponent<ArrowQuiverPickup>());
                settings.FindProperty("fullSprite").objectReferenceValue = full;
                settings.FindProperty("emptySprite").objectReferenceValue = empty;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}

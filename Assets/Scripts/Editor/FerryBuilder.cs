using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace EpochOfWar.Editor
{
    public static class FerryBuilder
    {
        const string Source = "Assets/Scenes/Gate2_Thermopylae_Sandbox.unity";
        const string PathName = "Assets/Scenes/Tutorial_Ferry.unity";
        const string StageFerry = "Assets/Art/Era1/StageFerry";
        const string EnemyArt = "Assets/Art/Era1/Enemies/Thermopylae";
        const string ThermopylaeArt = "Assets/Art/Era1/Thermopylae";
        const string VfxArt = "Assets/Art/Era1/VFX";
        const string PropsAnim = "Assets/Art/Era1/PropsAnim";
        const string LitMatPath = "Assets/Materials/MAT_QuantizedLitSprite.mat";
        const string UnlitMatPath = "Assets/Materials/MAT_PixelUnlit.mat";
        const string MirrorWaterMatPath = "Assets/Materials/MAT_KingdomMirrorWater.mat";
        const float WaterY = -2.9f;
        const int GroundLayer = 10;
        const int DeckLayer = 11;
        const int EnemyLayer = 9;

        static readonly Dictionary<string, string> artPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, Sprite[]> sheetCache = new Dictionary<string, Sprite[]>(StringComparer.Ordinal);

        [MenuItem("Epoch of War/Tutorial/Rebuild ferry from coast")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Material lit = AssetDatabase.LoadAssetAtPath<Material>(LitMatPath);
            Material unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMatPath);
            Material mirrorWater = AssetDatabase.LoadAssetAtPath<Material>(MirrorWaterMatPath);
            if (lit == null || unlit == null || mirrorWater == null)
                throw new InvalidOperationException("[Ferry] Missing required materials (Lit / Unlit / KingdomMirrorWater).");

            artPaths.Clear();
            sheetCache.Clear();
            IndexArt();

            var scene = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
            var hero = Object.FindObjectOfType<HeroVitalsAndFervor>();
            var camera = Object.FindObjectOfType<PixelSafeCameraRig>();
            if (hero == null || camera == null)
                throw new InvalidOperationException("[Ferry] Missing hero or camera rig in source scene.");

            GameObject heroGo = hero.gameObject;
            GameObject cameraGo = camera.gameObject;
            Camera cameraComp = camera.GetComponent<Camera>();
            GameObject directorGo = GameObject.Find("BattlefieldStageDirector");
            if (directorGo == null) directorGo = new GameObject("BattlefieldStageDirector");
            var stageDirector = directorGo.GetComponent<BattlefieldStageDirector>();
            if (stageDirector == null) stageDirector = directorGo.AddComponent<BattlefieldStageDirector>();
            Light2D globalLight = Object.FindObjectsOfType<Light2D>(true).FirstOrDefault(l => l.lightType == Light2D.LightType.Global);
            GameObject canvasGo = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "UI_HD_OverlayCanvas");

            // Keep CombatHudController alive: wire its keybind strip off and remove the legacy telemetry badge.
            var hud = heroGo.GetComponent<CombatHudController>();
            if (hud != null)
            {
                var hudSo = new SerializedObject(hud);
                var keybind = hudSo.FindProperty("keybindStrip");
                if (keybind != null) keybind.objectReferenceValue = null;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var badge in heroGo.scene.GetRootGameObjects()
                         .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                         .Where(t => t.name == "Gate2Badge")
                         .ToArray())
                Object.DestroyImmediate(badge.gameObject);

            var keepRoots = new HashSet<GameObject> { heroGo, cameraGo, directorGo };
            if (canvasGo != null) keepRoots.Add(canvasGo);
            if (globalLight != null) keepRoots.Add(globalLight.gameObject);
            foreach (GameObject rootGo in scene.GetRootGameObjects())
            {
                if (!keepRoots.Contains(rootGo))
                    Object.DestroyImmediate(rootGo);
            }

            foreach (var savepoint in Object.FindObjectsOfType<AresStatueSavepoint>(true))
                Object.DestroyImmediate(savepoint.gameObject);
            foreach (var collider in Object.FindObjectsOfType<Collider2D>(true))
            {
                if (collider != null && !collider.transform.IsChildOf(heroGo.transform))
                    Object.DestroyImmediate(collider);
            }

            if (!globalLight) globalLight = new GameObject().AddComponent<Light2D>();
            foreach (var other in Object.FindObjectsOfType<Light2D>(true))
                if (other != globalLight && other.lightType == Light2D.LightType.Global)
                    Object.DestroyImmediate(other);
            globalLight.gameObject.name = "GlobalLight2D_FerryDusk";
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.color = new Color(1f, 0.84f, 0.68f, 1f);
            globalLight.intensity = 0.95f;
            EditorUtility.SetDirty(globalLight);

            heroGo.transform.position = new Vector3(2f, 0.08f, 0f);

            camera.minCameraPos = new Vector2(16f, 3.6f);
            camera.maxCameraPos = new Vector2(137f, 3.6f);
            camera.baseGroundCameraY = 3.6f;
            camera.followTarget = heroGo.transform;
            camera.transform.position = new Vector3(16f, 3.6f, camera.transform.position.z);
            if (cameraComp != null)
            {
                cameraComp.rect = new Rect(0f, 0f, 1f, 1f);
                EditorUtility.SetDirty(cameraComp);
            }
            EditorUtility.SetDirty(camera);

            // ---------- Local art/placement helpers ----------
            Sprite[] Sheet(string name)
            {
                if (sheetCache.TryGetValue(name, out Sprite[] cached)) return cached;
                Sprite[] result = Array.Empty<Sprite>();
                if (artPaths.TryGetValue(name, out string path))
                {
                    result = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                        .OrderBy(s => s.name, StringComparer.Ordinal).ToArray();
                }
                else
                {
                    Debug.LogWarning("[Ferry] Missing art: " + name);
                }
                sheetCache[name] = result;
                return result;
            }

            Sprite First(string name) => Sheet(name).FirstOrDefault();

            Transform Place(Transform parent, string name, float x = 0f, float y = 0f)
            {
                var go = new GameObject(name);
                if (parent != null) go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(x, y, 0f);
                go.transform.localScale = Vector3.one;
                return go.transform;
            }

            SpriteRenderer AddRenderer(Transform target, Sprite sprite, Material material, string layer, int order, bool flipX = false)
            {
                var sr = target.gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.sharedMaterial = material;
                sr.sortingLayerName = layer;
                sr.sortingOrder = order;
                sr.flipX = flipX;
                return sr;
            }

            GameObject FlameLoop(Transform parent, string name, float x, float y, Sprite[] frames, Material material, string layer, int order)
            {
                Transform t = Place(parent, name, x, y);
                var sr = AddRenderer(t, frames.Length > 0 ? frames[0] : null, material, layer, order);
                var loop = t.gameObject.AddComponent<AnimatedSpriteLoop2D>();
                loop.targetRenderer = sr;
                loop.frames = frames.Length > 0 ? frames : Array.Empty<Sprite>();
                loop.framesPerSecond = 14f;
                return t.gameObject;
            }

            // ---------- Environment / V5 Parallax kit ----------
            Transform environment = Place(null, "Environment_FerryHarbor");
            Transform skyRoot = Place(environment, "Sky_FerryDusk");
            Transform bg3Root = Place(environment, "BG3_Ferry_AegeanCliffs");
            Transform bg2Root = Place(environment, "BG2_Ferry_HarborColonnade");
            Place(environment, "KingdomMirrorWaterSurface_Aegean", 0f, WaterY);
            Place(environment, "AegeanMirrorWater", 0f, WaterY);

            Sprite skySprite = First("BG_Sky_FerryDusk");
            Sprite bg3Sprite = First("BG3_Ferry_AegeanCliffs");
            Sprite bg2Sprite = First("BG2_Ferry_HarborColonnade");
            if (skySprite == null || bg3Sprite == null || bg2Sprite == null)
                throw new InvalidOperationException("[Ferry] Missing V5 Ferry background parallax sprites.");

            float skyWidth = skySprite.bounds.size.x;
            float skyCenterY = WaterY - skySprite.bounds.min.y;
            int skyIndex = 0;
            for (float cx = -40f; cx <= 200.5f; cx += skyWidth)
                AddRenderer(Place(skyRoot, "SkyTile_" + (skyIndex++), cx, skyCenterY), skySprite, unlit, "Sky", -20);

            float bg3Width = bg3Sprite.bounds.size.x;
            int bg3Index = 0;
            for (float cx = -40f; cx <= 200.5f; cx += bg3Width)
                AddRenderer(Place(bg3Root, "BG3Tile_" + (bg3Index++), cx, WaterY - bg3Sprite.bounds.min.y), bg3Sprite, lit, "BG3", 0);

            float bg2Width = bg2Sprite.bounds.size.x;
            int bg2Index = 0;
            for (float cx = -40f; cx <= 200.5f; cx += bg2Width)
                AddRenderer(Place(bg2Root, "BG2Tile_" + (bg2Index++), cx, WaterY - bg2Sprite.bounds.min.y), bg2Sprite, lit, "BG2", 0);

            var clouds = Place(skyRoot, "AegeanClouds");
            var cloud = First("BG_Clouds_Drifting_Seamless");
            var drift = clouds.gameObject.AddComponent<DriftingCloudLayer>();
            drift.tileWidthUnits = cloud.bounds.size.x;
            for (float x = -40; x <= 200 + drift.tileWidthUnits; x += drift.tileWidthUnits)
                AddRenderer(Place(clouds, "Clouds", x, 9f), cloud, unlit, "Sky", -10);

            // ---------- Ferry route root ----------
            var root = new GameObject("Ferry • training route").AddComponent<FerryDirector>();
            root.hero = hero;
            Transform world = Place(root.transform, "FerryWorld");

            // ---------- Terrain ----------
            Transform terrain = Place(world, "HarborTerrain");
            Sprite quaySprite = First("TILE_Ferry_StoneQuay");
            Sprite archSprite = First("TILE_Ferry_ArchQuay");
            Sprite pierSprite = First("TILE_Ferry_TimberPier");
            Sprite pilingSprite = First("PROP_Ferry_PierPiling");
            Sprite bridgeSprite = First("PROP_Ferry_Drawbridge_Leaf");
            if (archSprite == null || quaySprite == null || pierSprite == null || pilingSprite == null || bridgeSprite == null)
                throw new InvalidOperationException("[Ferry] Missing V5 Ferry terrain sprites.");

            void Quay(string name, float left, float right, Sprite tile, float topY = 0f)
            {
                float width = right - left;
                Transform strip = Place(terrain, name, (left + right) * 0.5f, topY);
                strip.gameObject.layer = GroundLayer;
                var col = strip.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(width, 3f);
                col.offset = new Vector2(0f, -1.5f);
                SpriteRenderer sr = AddRenderer(strip, tile, lit, "Play", 0);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(width, topY - WaterY + .1f);
                strip.localScale = Vector3.one;
            }

            void Piling(float x, float pierTopY)
            {
                float h = pierTopY - WaterY - 0.15f;
                Transform piling = Place(terrain, "PROP_Ferry_PierPiling", x, WaterY);
                var sr = AddRenderer(piling, pilingSprite, lit, "PlayBack", -2);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(pilingSprite.bounds.size.x, h);
                piling.localScale = Vector3.one;
            }

            void GallowsPost(float x, float topY)
            {
                float h = Mathf.Max(1.0f, topY);
                Transform post = Place(terrain, "PROP_Ferry_GallowsPost", x, 0f);
                var sr = AddRenderer(post, pilingSprite, lit, "PlayBack", -3);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(pilingSprite.bounds.size.x, h);
                post.localScale = Vector3.one;
            }

            void Pier(string name, float left, float right, float topY)
            {
                float width = right - left;
                Transform strip = Place(terrain, name, (left + right) * 0.5f, topY);
                strip.gameObject.layer = DeckLayer;
                var col = strip.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(width, 0.22f);
                col.offset = new Vector2(0f, -0.11f);
                col.usedByEffector = true;
                var effector = strip.gameObject.AddComponent<PlatformEffector2D>();
                effector.useOneWay = true;
                effector.useOneWayGrouping = true;
                effector.surfaceArc = 120f;
                effector.useSideFriction = false;
                effector.useSideBounce = false;
                SpriteRenderer sr = AddRenderer(strip, pierSprite, lit, "Play", 1);
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = new Vector2(width, pierSprite.bounds.size.y);
                strip.localScale = Vector3.one;

                int count = Mathf.Max(2, Mathf.RoundToInt(width / 2.2f) + 1);
                for (int i = 0; i < count; i++)
                {
                    float t = count <= 1 ? 0.5f : (float)i / (count - 1);
                    Piling(Mathf.Lerp(left + 0.6f, right - 0.6f, t), topY);
                }
            }

            Quay("Quay_WestApproach", -4f, 10f, quaySprite);
            Quay("Quay_InnerHarbor", 10f, 60f, archSprite);
            Quay("WestAbutment", 60f, 64f, quaySprite);
            Quay("WestLanding", 71f, 74f, quaySprite);
            Quay("Quay_EastApproach", 74f, 134f, archSprite);
            Quay("EastAbutment", 134f, 138f, quaySprite);
            Quay("Quay_BeaconReach", 145f, 160f, quaySprite);

            Pier("Pier_LowDeck", 5.5f, 8.5f, 1.25f);
            Pier("Pier_HighDeck", 10.5f, 20f, 2.7f);
            Pier("Pier_BeaconScaffold", 125f, 129f, 2f);

            GameObject Bridge(string name, float centerX, float centerY)
            {
                Transform t = Place(terrain, name, centerX, centerY);
                t.gameObject.layer = GroundLayer;
                var col = t.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(7f, 0.6f);
                col.offset = Vector2.zero;
                col.enabled = true;
                Transform art = Place(t, "PROP_Ferry_Drawbridge_Leaf", centerX, centerY);
                // The painted walking surface is seven pixels below the leaf's top.
                art.localPosition = Vector3.up * (.3f + 7f / 16f - bridgeSprite.bounds.max.y);
                foreach (float side in new[] { -1f, 1f })
                    Piling(centerX + side * 2.6f, -.65f);
                art.localScale = Vector3.one;
                AddRenderer(art, bridgeSprite, lit, "Play", 2);
                return t.gameObject;
            }

            root.west = Bridge("Drawbridge_West", 67.5f, -0.3f);
            root.east = Bridge("Drawbridge_East", 141.5f, -0.3f);
            root.west.SetActive(false);
            root.east.SetActive(false);

            // ---------- Harbor standards & quivers ----------
            Sprite pole = First("PROP_Ferry_FlagPole_Static");
            Sprite cloth = First("PROP_Ferry_FlagCloth_Sway");
            var banner = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_QuantizedBanner.mat");
            root.flagFrames = Sheet("PROP_Ferry_Flag_Raise_12f_Sheet");
            if (!pole || !cloth || !banner || root.flagFrames.Length != 12)
                throw new InvalidOperationException("[Ferry] Missing split standard or 12-frame hoist.");
            const float dispatchX = 21f;
            foreach (float sx in new[] { 0f, dispatchX, 46f, 74f, 92f, 112f, 153f })
            {
                var standard = Place(world, "HarborStandard", sx);
                var shaft = AddRenderer(Place(standard, "Pole", sx), pole, lit, "PlayBack", -6);
                var fabric = AddRenderer(Place(standard, "Cloth", sx), cloth, banner, "PlayBack", -5);
                if (sx != dispatchX) continue;
                root.flagPole = shaft;
                root.flagCloth = fabric;
                shaft.enabled = fabric.enabled = false;
                root.flagHoist = AddRenderer(Place(standard, "Hoist", sx), root.flagFrames[0], lit, "PlayBack", -6);
            }

            Sprite quiverSprite = First("PROP_ArrowQuiver_Full");
            if (quiverSprite != null)
            {
                int qi = 1;
                foreach (float qx in new[] { 48f, 58.2f, 130f })
                    AddRenderer(Place(world, "ArrowQuiver_" + (qi++), qx, 0f), quiverSprite, lit, "Play", 6);
            }
            else Debug.LogWarning("[Ferry] Missing PROP_ArrowQuiver_Full.");

            // ---------- Sanctuary (x = 60) ----------
            Sprite statueSprite = First("PROP_Statue_Ares");
            Sprite brazierSprite = First("PROP_Brazier_Bowl");
            Sprite[] brazierFireFrames = Sheet("VFX_BrazierFire_16f_Sheet");
            if (statueSprite != null)
                AddRenderer(Place(world, "ShrineAres_StartGate", 60f, 2.75f), statueSprite, lit, "PlayBack", -4);
            if (brazierSprite != null)
                AddRenderer(Place(world, "SanctuaryBrazier", 62.25f, 0.84f), brazierSprite, lit, "PlayBack", -3);
            GameObject sanctuaryFlame = FlameLoop(world, "SanctuaryFlame", 62.25f, 1.75f, brazierFireFrames, unlit, "Play", 4);
            sanctuaryFlame.SetActive(false);
            root.statueFire = sanctuaryFlame;

            // ---------- Supply camp (x = 96 / 102) ----------
            Sprite supplySprite = First("PROP_Ferry_SupplyRack");
            Sprite tableSprite = First("PROP_Ferry_CampaignTable");
            if (supplySprite != null)
                AddRenderer(Place(world, "SupplyRack", 96f, 0f), supplySprite, lit, "PlayBack", -3);
            if (tableSprite != null)
                AddRenderer(Place(world, "CampaignTable", 101f, 0f), tableSprite, lit, "PlayBack", -3);

            // ---------- Far beacon (x = 149) ----------
            Sprite beaconOff = First("PROP_Ferry_BeaconTower_Off");
            Sprite[] beaconLitFrames = Sheet("PROP_Ferry_BeaconTower_Lit_12f_Sheet");
            if (beaconOff == null)
                throw new InvalidOperationException("[Ferry] Missing PROP_Ferry_BeaconTower_Off sprite.");
            Transform beacon = Place(world, "BeaconTower", 149f, 0f);
            SpriteRenderer beaconSr = AddRenderer(beacon, beaconOff, lit, "PlayBack", -2);
            root.beaconRenderer = beaconSr;
            root.beaconOffSprite = beaconOff;
            root.beaconLitFrames = beaconLitFrames;
            GameObject beaconFlame = FlameLoop(world, "BeaconFlame", 149f, 3.95f, brazierFireFrames, unlit, "Play", 4);
            beaconFlame.SetActive(false);
            root.beaconFire = beaconFlame;
            root.igniteFrames = Sheet("VFX_BrazierIgniteBurst_12f_Sheet");
            root.ignition = AddRenderer(Place(world, "BeaconIgnition", 149f, 4f), root.igniteFrames[0], unlit, "PlayFront", 6);
            root.ignition.enabled = false;

            // ---------- Animated herald courier (x = 4, y = 0) ----------
            Sprite[] courierIdle = Sheet("PROP_Ferry_Courier_Idle_12f_Sheet");
            Sprite[] courierRun = Sheet(artPaths.ContainsKey("PROP_Ferry_Courier_Walk_12f_Sheet")
                ? "PROP_Ferry_Courier_Walk_12f_Sheet" : "PROP_Ferry_Courier_Run_12f_Sheet");
            if (courierIdle.Length == 0 || courierRun.Length == 0)
                throw new InvalidOperationException("[Ferry] Missing courier animation sheets.");
            Transform courier = Place(world, "Courier", 4f, 0f);
            Transform courierArt = Place(courier, "CourierArt", 4f, 0f);
            courierArt.localPosition = Vector3.up * (courierIdle[0].pivot.y / courierIdle[0].pixelsPerUnit);
            AddRenderer(courierArt, courierIdle[0], lit, "Play", 7);
            root.messenger = courier;
            root.courierIdleFrames = courierIdle;
            root.courierRunFrames = courierRun;

            // ---------- Training props, mechanisms & real animated Era 1 enemies ----------
            Transform targetsRoot = Place(world, "FerryTargets");
            Sprite dummyIdle = First("PROP_Ferry_TrainingDummy_Idle");
            Sprite[] dummyHit = Sheet("PROP_Ferry_TrainingDummy_Hit_8f_Sheet");
            Sprite hangingTarget = First("PROP_Ferry_HangingTarget");
            Sprite hangingCauldron = First("PROP_Ferry_HangingCauldron");
            Sprite ropeIntact = First("PROP_Ferry_RopePost_Intact");
            Sprite ropeCut = First("PROP_Ferry_RopePost_Cut");
            Sprite[] arrowFrames = Sheet("VFX_HostileFireArrow_8f_Sheet");
            if (dummyIdle == null || dummyHit.Length == 0 || hangingTarget == null || hangingCauldron == null ||
                ropeIntact == null || ropeCut == null)
                throw new InvalidOperationException("[Ferry] Missing V5 Ferry prop sprites.");

            FerryTarget Dummy(int id, float x, float y, Sprite idle, Sprite[] hit, float colW, float colH,
                float colOffsetY, float artLocalY, string label)
            {
                Transform node = Place(targetsRoot, "Target_" + id + "_" + label, x, y);
                node.gameObject.layer = EnemyLayer;
                var col = node.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(colW, colH);
                col.offset = new Vector2(0f, colOffsetY);
                var target = node.gameObject.AddComponent<FerryTarget>();
                target.id = id;
                target.owner = root;
                target.idleFrames = idle != null ? new[] { idle } : Array.Empty<Sprite>();
                target.hitFrames = hit ?? Array.Empty<Sprite>();
                target.barMaterial = unlit;
                Transform art = Place(node, "Art", x, y);
                art.localPosition = new Vector3(0f, artLocalY, 0f);
                AddRenderer(art, idle, lit, "Play", 5);
                return target;
            }

            FerryTarget RopePost(int id, float x)
            {
                Transform node = Place(targetsRoot, "Target_" + id + "_RopePost", x, 0f);
                node.gameObject.layer = EnemyLayer;
                var col = node.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(1.2f, 2.4f);
                col.offset = new Vector2(0f, 1.2f);
                var target = node.gameObject.AddComponent<FerryTarget>();
                target.id = id;
                target.owner = root;
                target.idleFrames = new[] { ropeIntact };
                target.cutSprite = ropeCut;
                target.barMaterial = unlit;
                Transform art = Place(node, "Art", x, 0f);
                art.localPosition = Vector3.zero;
                AddRenderer(art, ropeIntact, lit, "Play", 5);
                return target;
            }

            FerryTarget Enemy(int id, string prefix, float x, float groundY, float colW, float colH, string label, bool archer = false)
            {
                Sprite[] idle = Sheet(prefix + "_Idle_12f_Sheet");
                Sprite[] attack = Sheet(prefix + "_Attack_12f_Sheet");
                Sprite[] hurt = Sheet(prefix + "_Hurt_12f_Sheet");
                Sprite[] death = Sheet(prefix + "_Death_12f_Sheet");
                if (idle.Length == 0)
                    throw new InvalidOperationException("[Ferry] Missing enemy sheet for " + prefix);
                Transform node = Place(targetsRoot, "Target_" + id + "_" + label, x, groundY);
                node.gameObject.layer = EnemyLayer;
                var col = node.gameObject.AddComponent<BoxCollider2D>();
                col.size = new Vector2(colW, colH);
                col.offset = new Vector2(0f, colH * 0.5f);
                var target = node.gameObject.AddComponent<FerryTarget>();
                target.id = id;
                target.owner = root;
                target.idleFrames = idle;
                target.attackFrames = attack;
                target.hitFrames = hurt;
                target.deathFrames = death;
                if (archer)
                {
                    target.arrowFrames = arrowFrames;
                    target.arrowMaterial = unlit;
                }
                target.barMaterial = unlit;
                Transform art = Place(node, "Art", x, groundY);
                art.localPosition = Vector3.zero;
                AddRenderer(art, idle[0], lit, "Play", 8, flipX: true);
                return target;
            }

            // Straw training dummies and suspended target
            Dummy(5, 25f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(8, 39f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(11, 52f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(18, 77f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(30, 105f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(31, 109f, 0f, dummyIdle, dummyHit, 1.3f, 2.7f, 1.35f, 0f, "TrainingDummy");
            Dummy(6, 29f, 2.65f, hangingTarget, Sheet("PROP_Ferry_HangingTarget_Hit_8f_Sheet"), 1.8f, 2.4f, -0.35f, -1.35f, "HangingTarget");
            GallowsPost(29f, 2.65f - 1.35f + hangingTarget.bounds.max.y);
            // Hanging cauldrons (grounded on timber gallows posts so they never float in empty air)
            FerryTarget finalPot = null;
            foreach (int id in new[] { 13, 28 })
            {
                float x = id == 13 ? 56f : 122f;
                float y = id == 13 ? 4f : 5f;
                var pot = Dummy(id, x, y, hangingCauldron, Sheet("PROP_Ferry_HangingCauldron_Drop_12f_Sheet"),
                    1.7f, 3.2f, .4f, -1.75f, "HangingCauldron");
                if (id == 28) finalPot = pot;
                pot.snapFrames = Sheet("VFX_Ferry_RopeSnap_8f_Sheet");
                float hookY = y - 1.75f + hangingCauldron.bounds.max.y - 6f / hangingCauldron.pixelsPerUnit;
                pot.snap = AddRenderer(Place(pot.transform, "RopeSnap", x, hookY), pot.snapFrames[0], unlit, "PlayFront", 10);
                pot.snap.enabled = false;
                GallowsPost(x, hookY);
            }
            // Rope posts grounded solidly on stone dock edges (never floating over water gaps)
            RopePost(16, 71.5f);
            RopePost(27, 145.6f);
            // Real animated Era 1 soldiers
            Enemy(7, "ENM_E1_Sel_Spear", 34f, 0f, 1.4f, 2.7f, "PhalanxSpearman");
            Enemy(9, "ENM_E1_Sel_Shield", 43f, 0f, 1.4f, 3.0f, "TowerShield");
            Enemy(19, "ENM_E1_Sel_Spear", 89f, 0f, 1.4f, 2.7f, "PhalanxSpearman");
            var shield = Enemy(24, "ENM_E1_Sel_Shield", 122f, 0f, 1.4f, 3.0f, "TowerShield");
            finalPot.splashVictim = shield;
            finalPot.transform.Find("Art").GetComponent<SpriteRenderer>().sortingOrder = 10;
            Enemy(25, "ENM_E1_Sel_Archer", 127f, 2f, 1.2f, 2.6f, "FireArcher", true);
            Enemy(26, "ENM_E1_Sel_Spear", 135f, 0f, 1.5f, 2.9f, "ElitePhalanxSpearman");

            // ---------- Harbor warships with TriremeArcherCrew (Step 19 volley, Step 22 backdrop) ----------
            void HarborWarship(string name, float x)
            {
                Sprite hullSprite = First("PROP_Trireme_Galley");
                if (hullSprite == null)
                    throw new InvalidOperationException("[Ferry] Missing PROP_Trireme_Galley sprite.");
                Sprite[] crewIdle = Sheet("PROP_ShipArcherCrew_Idle_16f_Sheet");
                Sprite[] crewVolley = Sheet("PROP_ShipArcherCrew_Volley_16f_Sheet");
                Sprite[] crewFireArrows = Sheet("VFX_HostileFireArrow_8f_Sheet");
                if (crewIdle.Length == 0 || crewVolley.Length == 0 || crewFireArrows.Length == 0)
                    throw new InvalidOperationException("[Ferry] Missing Trireme archer crew / fire arrow sheets.");

                // Gate2 Alpha sits 39 source pixels below the horizon. Scale the whole
                // assembly, including the archer muzzles, to fit the ferry's water band.
                const float shipScale = .625f;
                float y = WaterY - 39f / hullSprite.pixelsPerUnit * shipScale;
                Transform ship = Place(world, name, x, y);
                ship.localScale = Vector3.one * shipScale;
                var buoyancy = ship.gameObject.AddComponent<BuoyantWarShip>();
                buoyancy.baseWaterY = y;
                buoyancy.sailSpeed = 0;
                buoyancy.phaseOffset = x;
                Transform hull = Place(ship, "Hull", x, y);
                hull.localPosition = Vector3.zero;
                AddRenderer(hull, hullSprite, lit, "PlayFront", 6);

                Transform crewNode = Place(ship, "TriremeArcherCrew", x, y);
                crewNode.localPosition = new Vector3(-.5f, -1.5625f);
                SpriteRenderer crewSr = AddRenderer(crewNode, crewIdle[0], lit, "PlayFront", 8);

                var muzzles = new List<Transform>();
                Vector2[] muzzleOffsets = { new Vector2(-1.6f, 1.65f), new Vector2(0f, 1.85f), new Vector2(1.6f, 1.65f) };
                for (int i = 0; i < muzzleOffsets.Length; i++)
                {
                    Transform muzzle = Place(crewNode, "ArcherMuzzle_" + i, x + muzzleOffsets[i].x, y + muzzleOffsets[i].y);
                    muzzle.localPosition = new Vector3(muzzleOffsets[i].x, muzzleOffsets[i].y, 0f);
                    muzzles.Add(muzzle);
                }

                var crew = crewNode.gameObject.AddComponent<TriremeArcherCrew>();
                var crewSo = new SerializedObject(crew);
                crewSo.FindProperty("crewRenderer").objectReferenceValue = crewSr;
                SetSpriteArray(crewSo.FindProperty("idleFrames"), crewIdle);
                SetSpriteArray(crewSo.FindProperty("volleyFrames"), crewVolley);
                SetSpriteArray(crewSo.FindProperty("fireArrowFrames"), crewFireArrows);
                crewSo.FindProperty("fps").floatValue = 16f;
                crewSo.FindProperty("releaseFrameIndex").intValue = 8;
                crewSo.FindProperty("maxSupportRangeX").floatValue = 40f;
                crewSo.FindProperty("arrowSortingLayer").stringValue = "PlayFront";
                crewSo.FindProperty("arrowSortingOrder").intValue = 14;
                crewSo.FindProperty("arrowMaterial").objectReferenceValue = unlit;
                var muzzleProp = crewSo.FindProperty("archerMuzzleOffsets");
                muzzleProp.arraySize = muzzles.Count;
                for (int i = 0; i < muzzles.Count; i++)
                    muzzleProp.GetArrayElementAtIndex(i).objectReferenceValue = muzzles[i];
                crewSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(crew);
            }
            HarborWarship("HarborTrireme_West", 86.5f);
            HarborWarship("HarborTrireme_East", 116.5f);

            // ---------- Warm Aegean sunset URP 2D Lights ----------
            var fires = new List<Light2D>();
            Light2D PointLight(string name, float x, float y, Color color, float intensity, float outer, float inner = 0.85f)
            {
                Transform t = Place(world, name, x, y);
                var light = t.gameObject.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point;
                light.color = color;
                light.intensity = intensity;
                light.falloffIntensity = 0.56f;
                light.pointLightInnerRadius = inner;
                light.pointLightOuterRadius = outer;
                ConfigureLightLayers(light);
                if (intensity > 0f) fires.Add(light);
                return light;
            }

            root.flagPulse = PointLight("DispatchCrestLight", dispatchX, 3.8f, new Color(1f, .72f, .26f), 0f, 3f);
            root.flagPulse.transform.SetParent(root.flagHoist.transform.parent, true);
            PointLight("SanctuaryPointLight", 60f, 2.2f, new Color(1f, 0.62f, 0.28f, 1f), 2.8f, 7.8f);
            PointLight("SupplyCampPointLight", 96f, 1.8f, new Color(1f, 0.60f, 0.26f, 1f), 2.4f, 6.8f);
            var beaconLight = PointLight("BeaconTowerPointLight", 149f, 4f, new Color(1f, 0.58f, 0.24f, 1f), 3.4f, 10f);
            beaconLight.transform.SetParent(beaconFlame.transform, true);
            var ember = First("FX_Pixel_Particle");
            root.embers = new SpriteRenderer[64];
            for (int i = 0; i < root.embers.Length; i++)
            {
                var bit = AddRenderer(Place(world, "HarborEmber", i * 2.5f, 0), ember, unlit, "PlayFront", 3);
                bit.transform.localScale = Vector3.one * (.0625f / ember.bounds.size.x);
                root.embers[i] = bit;
            }

            Transform sunRim = Place(environment, "SunRimLight2D_AegeanSunset", 40f, 4f);
            var sunRimLight = sunRim.gameObject.AddComponent<Light2D>();
            sunRimLight.lightType = Light2D.LightType.Freeform;
            sunRimLight.color = new Color(1f, 0.72f, 0.40f, 1f);
            sunRimLight.intensity = 0.58f;
            sunRimLight.falloffIntensity = 0.68f;
            sunRimLight.shapeLightFalloffSize = 2.5f;
            sunRimLight.SetShapePath(new[]
            {
                new Vector3(-90f, -14f, 0f), new Vector3(180f, -14f, 0f),
                new Vector3(180f, 16f, 0f), new Vector3(-90f, 16f, 0f)
            });
            ConfigureLightLayers(sunRimLight);

            // ---------- Stage director: parallax, Aegean mirror water line, flickering lights ----------
            stageDirector.trackedCamera = cameraComp;
            stageDirector.waterLineWorldY = WaterY;
            stageDirector.waterReflectionEnabled = true;
            stageDirector.pixelsPerUnit = 16;
            stageDirector.autoFireSalvos = false;
            stageDirector.warShips = world.GetComponentsInChildren<BuoyantWarShip>();
            stageDirector.godRayShafts = Array.Empty<SpriteRenderer>();
            stageDirector.enableCatapultSalvos = false;
            stageDirector.catapultAnchors = Array.Empty<Transform>();
            stageDirector.catapultBoulderFrames = Array.Empty<Sprite>();
            stageDirector.catapultFireFrames = Array.Empty<Sprite>();
            stageDirector.flickeringBraziers = fires.ToArray();
            stageDirector.parallaxLayers = new[]
            {
                Parallax("Sky", skyRoot, 0f, 1f),
                Parallax("BG3", bg3Root, 0.16f, 1f),
                Parallax("BG2", bg2Root, 0.36f, 1f)
            };
            EditorUtility.SetDirty(stageDirector);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, PathName))
                throw new IOException(PathName);

            var scenes = EditorBuildSettings.scenes.ToList();
            int existing = scenes.FindIndex(s => s.path == PathName);
            if (existing < 0) scenes.Add(new EditorBuildSettingsScene(PathName, true));
            else scenes[existing] = new EditorBuildSettingsScene(PathName, true);
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("FERRY SCENE READY");
        }

        static void IndexArt()
        {
            string[] folders =
            {
                StageFerry, EnemyArt, ThermopylaeArt, VfxArt, PropsAnim, "Assets/Art/Era1/StageGate2"
            };
            foreach (string folder in folders)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                    if (path.EndsWith("_NormalMap.png", StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileNameWithoutExtension(path);
                    artPaths[name] = path;
                }
            }
        }

        static void SetSpriteArray(SerializedProperty prop, Sprite[] sprites)
        {
            prop.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }

        static BattlefieldStageDirector.ParallaxLayerBinding Parallax(string label, Transform layerRoot, float x, float y)
        {
            return new BattlefieldStageDirector.ParallaxLayerBinding
            {
                label = label,
                layerRoot = layerRoot,
                initialPos = layerRoot.position,
                captured = true,
                parallaxFactorX = x,
                parallaxFactorY = y
            };
        }

        static void ConfigureLightLayers(Light2D light)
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
            SerializedProperty useNormalMap = settings.FindProperty("m_UseNormalMap");
            if (useNormalMap != null) useNormalMap.boolValue = true;
            SerializedProperty nmQuality = settings.FindProperty("m_NormalMapQuality");
            if (nmQuality != null) nmQuality.intValue = 1; // Accurate
            SerializedProperty nmDistance = settings.FindProperty("m_NormalMapDistance");
            if (nmDistance != null) nmDistance.floatValue = 2.2f;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

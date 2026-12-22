using System;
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
using static EpochOfWar.Editor.Era3OverhaulBuilderUtility;

namespace EpochOfWar.Editor
{
    public static class StRomanusStageBuilderUtility
    {
        public const string Destination = "Assets/Scenes/Era3_Boss_StRomanus.unity";
        const string Stage = "StageStRomanus/";
        const string Boss = "BossStRomanus/";
        static Sprite Prop(string key) => Single(Stage + "PROP_StRomanus_" + key);

        [MenuItem("Tools/EpochOfWar/Build Era 3 Boss St. Romanus (Overhaul)")]
        public static void BuildStRomanusStage()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new OperationCanceledException();
            Prepare(Stage, Boss, WallArt);
            var scene = EditorSceneManager.OpenScene(Walls, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            T Find<T>() where T : Component => roots.SelectMany(r => r.GetComponentsInChildren<T>(true)).First();
            var hero = Find<HeroVitalsAndFervor>();
            var rig = Find<PixelSafeCameraRig>();
            var director = Find<BattlefieldStageDirector>();
            var canvas = Find<Canvas>().transform.root;
            var env = new GameObject("Environment_StRomanus").transform;
            var shrine = roots.SelectMany(r => r.GetComponentsInChildren<AresStatueSavepoint>(true))
                .OrderBy(s => s.transform.position.x).First();
            var quiver = roots.SelectMany(r => r.GetComponentsInChildren<ArrowQuiverPickup>(true))
                .OrderBy(q => q.transform.position.x).First();
            var brazier = shrine.transform.parent.Find("PROP_Const_Brazier");
            shrine.transform.SetParent(env, true);
            shrine.transform.position = new Vector3(3.5f, 0);
            quiver.transform.SetParent(env, true);
            quiver.transform.position = new Vector3(8.5f, 0);
            brazier.SetParent(env, true);
            brazier.position = new Vector3(5.75f, 0);
            foreach (var r in brazier.GetComponentsInChildren<SpriteRenderer>(true))
                r.sortingOrder = Mathf.Min(4, r.sortingOrder);
            var save = new SerializedObject(shrine);
            save.FindProperty("stageId").stringValue = "Era3_Boss_StRomanus";
            save.FindProperty("checkpointId").stringValue = "StRomanus_Start";
            save.ApplyModifiedPropertiesWithoutUndo();

            foreach (var root in roots)
            {
                if (root == hero.transform.root.gameObject || root == rig.transform.root.gameObject ||
                    root == director.gameObject || root == canvas.gameObject || root.name.StartsWith("GlobalLight2D_"))
                    continue;
                Object.DestroyImmediate(root);
            }
            // Deduplicate inherited Global Light2Ds so URP 2D never logs "More than one global light"
            var globalLights = Object.FindObjectsOfType<Light2D>(true)
                .Where(l => l.lightType == Light2D.LightType.Global)
                .ToArray();
            for (int i = 1; i < globalLights.Length; i++)
                Object.DestroyImmediate(globalLights[i].gameObject);
            if (globalLights.Length == 0)
            {
                var sun = new GameObject("GlobalLight2D_Dusk").AddComponent<Light2D>();
                sun.lightType = Light2D.LightType.Global;
                globalLights = new[] { sun };
            }
            globalLights[0].color = new Color(0.72f, 0.58f, 0.54f);
            globalLights[0].intensity = 0.62f;
            LateSceneBuilder.LightLayers(globalLights[0]);
            if (director.TryGetComponent<AlesiaRampartVolleyRelay>(out var relay)) Object.DestroyImmediate(relay);
            hero.transform.position = new Vector3(7, .04f);
            rig.transform.position = new Vector3(20, 4.5f, -10);
            rig.baseGroundCameraY = 4.5f;
            rig.minCameraPos = rig.maxCameraPos = new Vector2(20, 4.5f);
            director.trackedCamera = rig.GetComponent<Camera>();
            director.autoFireSalvos = director.enableCatapultSalvos = director.waterReflectionEnabled = false;
            director.catapultAnchors = Array.Empty<Transform>();
            director.catapultFireFrames = director.catapultBoulderFrames = Array.Empty<Sprite>();
            director.parallaxLayers = new[]
            {
                Layer(env, "BG_Sky_StRomanusDusk", "Sky", .04f, 6.75f),
                Layer(env, "BG3_StRomanus_CityDomes", "BG3", .2f, 1.25f),
                Layer(env, "BG2_StRomanus_BreachedWalls", "BG2", .45f, -.15f)
            };
            LateSceneBuilder.Clouds(director.parallaxLayers[0].layerRoot, true);
            var walls = director.parallaxLayers[2].layerRoot;
            for (int i = -1; i <= 1; i++)
                Place(walls, Single(Stage + "BG2_StRomanus_TripleWallDepth"), 20 + i * 40, -.15f, -1, "BG2")
                    .color = new Color(.82f,.77f,.81f,.85f);

            Place(env, Prop("Bombard"), 3, 0, 3, "PlayBack");
            var banner = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_QuantizedBanner.mat");
            foreach (int x in new[] { 9, 16, 24, 36 })
                Place(env, Prop("ImperialBanner"), x, 1, 3, "PlayBack").sharedMaterial = banner;
            foreach (float x in new[] { -.5f, 40.5f })
                Place(env, Prop("ForeColumn"), x, 0, 20, "PlayFront").flipX = x > 20;

            var flames = LateSceneBuilder.SharedFrames("Era1/PropsAnim/VFX_BrazierFire_16f_Sheet", 16);
            foreach (int x in new[] { 12, 18, 22, 28 })
            {
                Place(env, Prop("WarBrazier"), x, 0, 4, "PlayBack");
                var fire = Place(env, flames[0], x, 2.45f - flames[0].bounds.min.y, 5, "PlayBack", true);
                var loop = fire.gameObject.AddComponent<AnimatedSpriteLoop2D>();
                loop.targetRenderer = fire;
                loop.frames = flames;
                loop.initialPhaseOffset = x;
            }
            int[] lights = { 3, 12, 18, 22, 28, 6, 10, 14, 26, 30, 34, 38 };
            director.flickeringBraziers = Enumerable.Range(0, lights.Length).Select(i =>
            {
                var light = new GameObject("Dusk firelight " + i).AddComponent<Light2D>();
                light.transform.SetParent(env, false);
                light.transform.localPosition = new Vector3(lights[i], i < 5 ? 2.8f : 5);
                light.lightType = Light2D.LightType.Point;
                light.color = new Color(1, .54f, .24f);
                light.intensity = .48f;
                light.pointLightInnerRadius = .65f;
                light.pointLightOuterRadius = 5.5f;
                LateSceneBuilder.LightLayers(light);
                return light;
            }).ToArray();
            Embers(env, false);
            Terrain(env);
            Place(env, Prop("GatehouseArch"), 7.5f, 0, 0, "PlayBack");
            Place(env, Prop("BrokenStairs"), 5.25f, 0, 1, "PlayBack");
            Place(env, Prop("Counterweight_Rig"), 31.5f, 0, 2, "PlayBack");
            var boss = Encounter(env, hero);
            boss.distantGuns = director.flickeringBraziers.Skip(10).ToArray();
            director.flickeringBraziers = director.flickeringBraziers.Take(10).ToArray();
            Intro(boss, director.trackedCamera);
            if (!EditorSceneManager.SaveScene(scene, Destination)) throw new IOException(Destination);
        }

        static BattlefieldStageDirector.ParallaxLayerBinding Layer(Transform env, string key, string layer,
            float factor, float y)
        {
            var root = new GameObject(layer).transform;
            root.SetParent(env, false);
            var tile = Single(Stage + key);
            for (int i = -1; i <= 1; i++)
                Place(root, tile, 20 + i * tile.rect.width / tile.pixelsPerUnit, y, 0, layer, layer == "Sky");
            return new BattlefieldStageDirector.ParallaxLayerBinding
            {
                label = layer, layerRoot = root, parallaxFactorX = factor, parallaxFactorY = layer == "BG2" ? 1 : 0
            };
        }

        static void Terrain(Transform env)
        {
            var floor = Single(Stage + "TILE_StRomanus_GateFloor");
            float width = floor.rect.width / floor.pixelsPerUnit;
            for (float x = -6; x < 46; x += width)
            {
                Place(env, floor, x + width / 2, 0f, 0);
                for (int row = 1; row < 3; row++)
                {
                    var sub = Place(env, floor, x + width / 2, -row * floor.rect.height / floor.pixelsPerUnit + 0.0625f, -2);
                    sub.color = row == 1 ? new Color(0.46f, 0.39f, 0.38f) : new Color(0.28f, 0.23f, 0.24f);
                }
            }
            void Solid(string name, float x, float y, float w, float h)
            {
                var go = new GameObject(name);
                go.transform.SetParent(env, false);
                go.transform.localPosition = new Vector3(x, y);
                go.layer = LayerMask.NameToLayer("Ground");
                go.AddComponent<BoxCollider2D>().size = new Vector2(w, h);
            }
            Solid("Gate floor", 20, -1, 52, 2);
            Solid("West boundary", -.5f, 6, 1, 16);
            Solid("East boundary", 40.5f, 6, 1, 16);
            var tile = Single(Stage + "TILE_StRomanus_UpperWalkway");
            foreach (float x in new[] { 5f, 12f, 22f })
            {
                var go = Place(env, tile, x, x == 5 ? 3.25f : 5.5f, 3, "PlayBack").gameObject;
                go.layer = LayerMask.NameToLayer("OneWayPlatform");
                var box = go.AddComponent<BoxCollider2D>();
                box.size = new Vector2(tile.bounds.size.x, .25f);
                box.offset = Vector2.down * .125f;
                box.usedByEffector = true;
                go.AddComponent<PlatformEffector2D>().useOneWay = true;
            }
        }

        static ParticleSystem Embers(Transform env, bool burst)
        {
            var ps = new GameObject(burst ? "Gate fracture" : "Constantinople dusk embers").AddComponent<ParticleSystem>();
            ps.transform.SetParent(env, false);
            ps.transform.position = new Vector3(20, burst ? 4 : 1);
            var main = ps.main;
            main.loop = main.playOnAwake = !burst;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1, .45f, .1f), new Color(1, .86f, .36f));
            main.startSize = new ParticleSystem.MinMaxCurve(.0625f, .125f);
            main.startLifetime = burst ? 1.1f : 6;
            main.startSpeed = burst ? 5 : 0;
            main.gravityModifier = burst ? .75f : 0;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = !burst;
            velocity.x = .48f;
            velocity.y = 1.35f;
            var shape = ps.shape;
            shape.shapeType = burst ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Box;
            shape.scale = burst ? new Vector3(2, 3, .1f) : new Vector3(40, 3, .1f);
            var emission = ps.emission;
            emission.rateOverTime = burst ? 0 : 14;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Unlit;
            r.sortingLayerName = burst ? "Play" : "PlayBack";
            r.sortingOrder = 7;
            return ps;
        }

        static StRomanusBossController Encounter(Transform env, HeroVitalsAndFervor hero)
        {
            Sprite[] Clip(string key) => Frames(Boss + "BOSS_E3_ConstantineXI_" + key);
            var idle = Clip("Idle_12f");
            var body = Place(null, idle[0], 27, 0, 9);
            body.name = "Constantine XI";
            body.flipX = true;
            body.gameObject.layer = LayerMask.NameToLayer("Enemy");
            var boss = body.gameObject.AddComponent<StRomanusBossController>();
            boss.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            var hitbox = boss.GetComponent<BoxCollider2D>();
            hitbox.size = new Vector2(2, 3.5f);
            hitbox.offset = Vector2.up * 1.75f;
            boss.hero = hero;
            boss.idleFrames = idle;
            boss.walkFrames = Clip("Walk_12f");
            boss.shieldThrustFrames = Clip("ShieldThrust_16f");
            // F01–04 brace the shield, F05–07 draw back and F08–16 lunge.
            boss.guardFrames = boss.shieldThrustFrames.Take(4).ToArray();
            Sprite[] Effect(string key) => Frames(Stage + "VFX_StRomanus_" + key + "_8f");
            boss.guardAuraFrames = Effect("GuardAura");
            boss.guardSparkFrames = Effect("GuardSpark");
            boss.commandBeamFrames = Effect("CommandBeam");
            boss.staggerStarsFrames = Effect("StaggerStars");
            boss.guardAura = Cue(body.transform, boss.guardAuraFrames[0]);
            boss.guardSpark = Cue(body.transform, boss.guardSparkFrames[0]);
            boss.guardAura.sortingLayerName = boss.guardSpark.sortingLayerName = "PlayFront";
            boss.guardSpark.sortingOrder = 14;
            boss.commandBeam = Cue(body.transform, boss.commandBeamFrames[0]);
            boss.commandBeam.sortingOrder = body.sortingOrder - 2;
            boss.staggerStars = Cue(body.transform, boss.staggerStarsFrames[0]);
            boss.thrustGlint = Cue(body.transform, boss.guardSparkFrames[0]);
            boss.thrustTrail = Cue(body.transform, boss.shieldThrustFrames[7]);
            boss.thrustTrail.sortingOrder = body.sortingOrder - 1;
            boss.rockfallCommandFrames = Clip("RockfallCommand_12f");
            boss.staggerFrames = Clip("Stagger_12f");
            boss.deathFrames = Clip("Death_16f");
            boss.cityGateRenderer = Place(env, Prop("CityGate_Intact"), 20, 0, 1, "PlayBack");
            boss.cityGateCrackedSprite = Prop("CityGate_Cracked");
            boss.gateEmbers = Embers(env, true);
            boss.rockShadowFrames = Frames(Stage + "VFX_StRomanus_RockShadow_12f");
            boss.fallingRockFrames = Frames(Stage + "VFX_StRomanus_FallingRock_12f");
            boss.dustFrames = Frames(WallArt + "VFX_ConstV2_TrenchDustBurst_8f");
            boss.shadow = Cue(env, boss.rockShadowFrames[0]);
            boss.shadow.sortingOrder = 3;
            boss.rock = Cue(env, boss.fallingRockFrames[0]);
            boss.dust = Cue(env, boss.dustFrames[0]);
            var groundLock = Place(env, Prop("GroundLock_Intact"), 34, 0, 4);
            var latch = groundLock.gameObject.AddComponent<SiegeLock>();
            latch.open = Prop("GroundLock_Cut");
            latch.boss = boss;
            var trigger = latch.gameObject.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = groundLock.sprite.bounds.size;
            trigger.offset = groundLock.sprite.bounds.center;
            return boss;
        }

        static void Intro(StRomanusBossController boss, Camera camera)
        {
            var intro = new SerializedObject(new GameObject("BossIntroDirector").AddComponent<BossIntroDirector>());
            intro.FindProperty("customBossBehaviour").objectReferenceValue = boss;
            intro.FindProperty("heroTransform").objectReferenceValue = boss.hero.transform;
            intro.FindProperty("mainCamera").objectReferenceValue = camera;
            intro.FindProperty("triggerX").floatValue = 10;
            intro.FindProperty("combatCameraX").floatValue = 20;
            intro.FindProperty("panTargetPos").vector2Value = new Vector2(25f, 4.5f);
            intro.FindProperty("introLocPrefix").stringValue = "boss.boss_e3_constantine_xi.intro.";
            intro.FindProperty("battleSubtitle").stringValue = "1453 年 5 月 29 日 · 圣罗曼努斯门终战";
            intro.FindProperty("bossTitlePrimary").stringValue = "君士坦丁十一世";
            intro.FindProperty("bossTitleSecondary").stringValue = "末代紫袍皇帝";
            intro.FindProperty("quoteText").stringValue = "紫袍末帝，守圣罗曼努斯门至最后一刻。";
            intro.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

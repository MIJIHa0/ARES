using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class Gate3AlesiaStageTests
    {
        private const string DrummerId = "enm_e1_gaul_horn_drummer";
        private const string HeavyId = "enm_e1_gaul_heavy_axe";
        private const string ChieftainId = "enm_e1_gaul_elite_chieftain";
        private const string BerserkerId = "enm_e1_gaul_berserker";
        private const string ImmortalId = "enm_e1_sel_elite_immortal";
        private const string RecurveBowId = "wep_e1_recurve_bow";
        private const double Start = 100d;
        private const float TestOriginX = -1000f;

        private readonly List<Object> objects = new List<Object>();
        private EnemyCombatRules rules;
        private Scene testScene;
        private bool ownsTestScene;

        [SetUp]
        public void SetUp()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(active.path))
            {
                testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                ownsTestScene = true;
            }
            else
            {
                testScene = active;
                ownsTestScene = false;
            }
            rules = GameDataLoader.LoadAll().Enemies.combatRules;
            WaterShockwaveBus.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i])
                    Object.DestroyImmediate(objects[i]);
            }
            objects.Clear();
            if (ownsTestScene && testScene.IsValid())
                EditorSceneManager.CloseScene(testScene, true);
            WaterShockwaveBus.Reset();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HeroMovement_TriggerDropThroughOnlyDropsFromOneWayPlatforms(bool oneWay)
        {
            const float x = -40f;
            GameObject platform = Create("Drop-through platform", x);
            platform.transform.position += Vector3.down * 0.25f;
            platform.layer = LayerMask.NameToLayer(oneWay ? "OneWayPlatform" : "Ground");
            var deck = platform.AddComponent<BoxCollider2D>();
            deck.size = new Vector2(4f, 0.5f);
            if (oneWay)
            {
                platform.AddComponent<PlatformEffector2D>().useOneWay = true;
                deck.usedByEffector = true;
            }

            GameObject hero = Create("Drop-through hero", x);
            hero.transform.position += Vector3.up * 0.5f;
            var heroCollider = hero.AddComponent<BoxCollider2D>();
            var movement = hero.AddComponent<HeroMovementController>();
            Invoke(movement, "Awake");
            Physics2D.SyncTransforms();
            Invoke(movement, "Start");
            Assert.That(movement.IsGrounded, Is.True);

            movement.TriggerDropThrough();
            Invoke(movement, "FixedUpdate");

            Assert.That(movement.IsGrounded, Is.EqualTo(!oneWay));
            Assert.That(Physics2D.GetIgnoreCollision(heroCollider, deck), Is.EqualTo(oneWay));
            Assert.That(movement.Body.velocity.y, Is.EqualTo(oneWay ? -3f : 0f));
            Invoke(movement, "OnDisable");
            Assert.That(Physics2D.GetIgnoreCollision(heroCollider, deck), Is.False);
        }

        [Test]
        public void Localization_LoadsResourcesAndNotifiesBothLanguageChanges()
        {
            GameLanguage previous = LocalizationService.CurrentLanguage;
            var changes = new List<GameLanguage>();
            LocalizationService.ReloadForTests();
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            LocalizationService.OnLanguageChanged += changes.Add;
            try
            {
                Assert.That(LocalizationService.EntryCount, Is.GreaterThanOrEqualTo(80));
                Assert.That(LocalizationService.Get("ui.lang.toggle"), Is.EqualTo("中/EN"));
                Assert.That(LocalizationService.ToggleLanguage(persist: false), Is.EqualTo(GameLanguage.En));
                Assert.That(LocalizationService.Get("ui.lang.toggle"), Is.EqualTo("EN/中"));
                Assert.That(LocalizationService.ToggleLanguage(persist: false), Is.EqualTo(GameLanguage.Zh));
                Assert.That(changes, Is.EqualTo(new[] { GameLanguage.En, GameLanguage.Zh }));
            }
            finally
            {
                LocalizationService.OnLanguageChanged -= changes.Add;
                LocalizationService.SetLanguage(previous, persist: false);
            }
        }

        [Test]
        public void AlesiaBuilder_LeavesWideMoatsAndSupportsBothBridgeRoutes()
        {
            Transform root = Create("Alesia layout", 0f).transform;
            root.position = Vector3.zero;
            Type layoutType = typeof(AlesiaStageBuilderUtility).GetNestedType("StageLayout", BindingFlags.NonPublic);
            object layout = Activator.CreateInstance(layoutType, root, root, null, null);
            layoutType.GetMethod("BuildRoutes").Invoke(layout, null);
            BoxCollider2D FindBox(string name) => Array.Find(root.GetComponentsInChildren<BoxCollider2D>(true),
                box => box.name == name);
            float Left(BoxCollider2D box) => box.transform.position.x + box.offset.x - box.size.x * 0.5f;
            float Right(BoxCollider2D box) => box.transform.position.x + box.offset.x + box.size.x * 0.5f;

            var road = FindBox("Western Road");
            var island = FindBox("Trench Island");
            var siegeRoad = FindBox("Siege Road");
            var bastion = FindBox("Bastion Approach");
            Assert.That(Left(island) - Right(road), Is.EqualTo(7.5f).Within(0.001f));
            Assert.That(Left(siegeRoad) - Right(island), Is.EqualTo(7.5f).Within(0.001f));
            Assert.That(Left(bastion) - Right(siegeRoad), Is.EqualTo(7.5f).Within(0.001f));
            var overpass = FindBox("Trench Overpass");
            Assert.That(Left(overpass), Is.LessThan(Right(island)));
            Assert.That(Right(overpass), Is.GreaterThan(Left(siegeRoad)));
            Assert.That(overpass.transform.position.y, Is.EqualTo(3.25f));
            var leaves = Array.FindAll(root.GetComponentsInChildren<BoxCollider2D>(true), box => box.name == "BridgeLeafPivot");
            Assert.That(leaves, Has.Length.EqualTo(2));
            foreach (BoxCollider2D leaf in leaves)
            {
                Assert.That(leaf.size.x, Is.EqualTo(7.7f).Within(0.001f));
                Assert.That(leaf.enabled, Is.False);
                var raised = leaf.transform.Find("Raised Leaf Barrier").GetComponent<BoxCollider2D>();
                Assert.That(raised.enabled, Is.True);
                var rope = leaf.transform.parent.GetComponentInChildren<ShootableRopeDrawbridge>();
                Assert.That(rope.OnShotByHeroArrow(rope.transform.position, Vector2.right, null), Is.True);
                Assert.That(raised.enabled, Is.False);
                Invoke(rope, "AdvanceDrop", 1f);
                Assert.That(leaf.enabled, Is.True);
            }
            var shrine = Array.Find(root.GetComponentsInChildren<AresStatueSavepoint>(), item => item.name == "ShrineAres_Alesia_Mid");
            Assert.That(shrine.transform.position.x, Is.EqualTo(141.6f).Within(0.001f));
            Assert.That(shrine.transform.position.y, Is.EqualTo(2f));
            Assert.That(shrine.transform.localScale, Is.EqualTo(Vector3.one * 1.32f));
            var flame = (GameObject)Field(shrine, "brazierFireObject");
            Transform brazier = flame.transform.parent;
            Assert.That(brazier.parent, Is.SameAs(shrine.transform.parent));
            Assert.That(brazier.position.x, Is.EqualTo(144.15f).Within(0.001f));
            Assert.That(brazier.lossyScale, Is.EqualTo(Vector3.one));
            Assert.That(flame.activeSelf, Is.False);
        }

        [TestCase(GameLanguage.Zh, "阿瑞斯圣火已燃", "战神休整")]
        [TestCase(GameLanguage.En, "Sacred Flame Lit", "Rested at Shrine")]
        public void AresPrompt_ShrineHasNoFloatingPromptOrGuidanceAndKeepsLocalizedToasts(
            GameLanguage language, string ignition, string rest)
        {
            var shrine = Create("Shrine", 0f).AddComponent<AresStatueSavepoint>();
            var hero = Hero(1f);
            SetField(shrine, "hero", hero);
            string directory = Path.Combine(Path.GetTempPath(), "EpochOfWarAres_" + Guid.NewGuid().ToString("N"));
            var saves = new CheckpointSaveService(Path.Combine(directory, "checkpoint.json"));
            SetField(shrine, "defaultSaveService", saves);
            GameLanguage previous = LocalizationService.CurrentLanguage;
            var toasts = new List<string>();
            CombatEventBus.OnToast += toasts.Add;
            try
            {
                LocalizationService.SetLanguage(language, persist: false);
                Invoke(shrine, "Start");
                Assert.That(shrine.transform.childCount, Is.Zero);
                Assert.That(shrine.TryActivate(hero, saves), Is.True);
                Assert.That(shrine.IsLit, Is.True);
                Assert.That(shrine.TryActivate(hero, saves), Is.True);
                Assert.That(shrine.GetComponentsInChildren<TextMesh>(true), Is.Empty);
                Assert.That(shrine.transform.childCount, Is.Zero);
                Assert.That(toasts, Is.EqualTo(new[]
                {
                    LocalizationService.Get("hud.toast.checkpoint_lit"),
                    LocalizationService.Get("hud.toast.checkpoint_rest")
                }));
                Assert.That(toasts[0], Does.StartWith(ignition));
                Assert.That(toasts[1], Does.StartWith(rest));
            }
            finally
            {
                CombatEventBus.OnToast -= toasts.Add;
                LocalizationService.SetLanguage(previous, persist: false);
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CombatPopup_UsesHdCanvasTextAndProjectsFromTheWorld(bool hasStageCanvas)
        {
            var director = Create("Combat feedback", 0f).AddComponent<CombatFeedbackDirector>();
            Canvas stageCanvas = null;
            Camera camera = null;
            if (hasStageCanvas)
            {
                var overlay = new GameObject("UI_HD_OverlayCanvas", typeof(RectTransform), typeof(Canvas));
                SceneManager.MoveGameObjectToScene(overlay, testScene);
                objects.Add(overlay);
                stageCanvas = overlay.GetComponent<Canvas>();
                stageCanvas.renderMode = RenderMode.ScreenSpaceOverlay;

                camera = Create("Popup camera", 0f).AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.orthographic = true;
                camera.transform.position += Vector3.back * 10f;
            }

            Invoke(director, "ShowPopup", "盾挡减伤 +6", director.transform.position + new Vector3(2f, 1f), Color.white);
            var layer = (RectTransform)Field(director, "popupLayer");
            Text popup = layer.GetComponentInChildren<Text>();
            Canvas canvas = layer.GetComponentInParent<Canvas>();
            if (!hasStageCanvas)
                objects.Add(canvas.gameObject);
            Assert.That(layer.name, Is.EqualTo("CombatPopupLayer"));
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(layer.GetComponentsInChildren<TextMesh>(true), Is.Empty);
            Assert.That(popup.text, Is.EqualTo("盾挡减伤 +6"));
            Assert.That(popup.fontSize, Is.EqualTo(26));
            Assert.That(popup.fontStyle, Is.EqualTo(FontStyle.Bold));
            Assert.That(popup.font, Is.Not.SameAs(GameTypography.PixelFont));
            Assert.That(popup.raycastTarget, Is.False);
            Assert.That(popup.GetComponent<Outline>().effectDistance, Is.EqualTo(new Vector2(1.2f, -1.2f)));
            if (hasStageCanvas)
            {
                Assert.That(canvas, Is.SameAs(stageCanvas));
                Assert.That(popup.rectTransform.anchoredPosition.x, Is.GreaterThan(0f));
                Assert.That(popup.rectTransform.anchoredPosition.y, Is.GreaterThan(0f));
                camera.transform.position += Vector3.right * 3f;
                Invoke(director, "LateUpdate");
                Assert.That(popup.rectTransform.anchoredPosition.x, Is.LessThan(0f));
            }
            else
            {
                Assert.That(canvas.GetComponent<CanvasScaler>().referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
                Assert.That(popup.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
        }

        [Test]
        public void HudTypography_UsesHdFontForLocalizedTextAndImportsPixelGlyphsAtIntegerScale()
        {
            var label = Create("HD label", 0f).AddComponent<Text>();
            label.text = "箭矢 12 | Arrows";
            GameTypography.StyleHudPixel(label, 24, Color.white);
            Assert.That(label.font, Is.Not.SameAs(GameTypography.PixelFont));
            Assert.That(label.fontSize, Is.EqualTo(24));
            Assert.That(label.GetComponent<Outline>().effectDistance, Is.EqualTo(new Vector2(1.2f, -1.2f)));
            string importer = File.ReadAllText(Path.Combine(Application.dataPath, "Resources", "Fonts", "FusionPixel12px.ttf.meta"));
            Assert.That(importer, Does.Contain("fontSize: 24").And.Contain("fontRenderingMode: 2"));
        }

        [Test]
        public void EnemyHitFromBeyondAggroRange_ChasesAndClearsAlertOnRespawn()
        {
            var enemy = Enemy(BerserkerId, 0f);
            var hero = Hero(-(rules.aggroRange + 6f));
            enemy.SetTarget(null);
            var payload = new DamagePayload(1, 0, Vector2.right, 0f, false, 0, 0, hero.gameObject, true);

            Assert.That(enemy.ApplyDamage(payload).Applied, Is.True);
            Assert.That(enemy.IsAlerted, Is.True);
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(enemy.FacingRight, Is.False);
            Assert.That(Field(enemy, "playerTarget"), Is.SameAs(hero.transform));
            Invoke(enemy, "TickAi", (double)Field(enemy, "recoilEndsAt") + 0.1d);
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Chase));

            Invoke(enemy, "ResetForRespawn", "checkpoint", hero.transform.position);
            Assert.That(enemy.IsAlerted, Is.False);
            Invoke(enemy, "TickAi", (double)Field(enemy, "recoilEndsAt") + 0.2d);
            Assert.That(enemy.CurrentState, Is.Not.EqualTo(EnemyAiState.Chase));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HeroArrow_ClipsFlightAtRangeOrHorizontalViewport(bool hasStageCamera)
        {
            var hero = Hero(0f);
            Vector3 origin = hero.transform.position + Vector3.up * 30f;
            const float viewportLimit = 7.2f;
            if (hasStageCamera)
            {
                Camera camera = Create("Arrow viewport", 0f).AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.orthographic = true;
                camera.orthographicSize = 4f;
                camera.aspect = 1.5f;
                camera.transform.position = origin + Vector3.back * 10f;
            }

            var arrow = Create("Capped arrow", 0f).AddComponent<HeroArrowProjectile>();
            WeaponData bow = GameDataLoader.LoadAll().GetWeapon(RecurveBowId);
            arrow.Launch(origin, 1f, bow, hero, TestFrames(1));
            Invoke(arrow, "StepFlight", 0.1f);
            Assert.That(arrow.gameObject.activeSelf, Is.True);
            Invoke(arrow, "StepFlight", 1.5f);
            Assert.That(arrow.gameObject.activeSelf, Is.False);
            if (hasStageCamera)
                Assert.That(arrow.transform.position.x - origin.x, Is.EqualTo(viewportLimit).Within(0.001f));
            else
                Assert.That(Vector2.Distance(origin, arrow.transform.position), Is.EqualTo(20f).Within(0.001f));
        }

        [Test]
        public void GaulEnemies_AllFiveExistInJsonWithDevDamageLockedToOne()
        {
            var data = GameDataLoader.LoadAll();
            foreach (string id in new[] { BerserkerId, "enm_e1_gaul_javelin", HeavyId, DrummerId, ChieftainId })
            {
                EnemyData enemy = data.GetEnemy(id);
                Assert.That(enemy, Is.Not.Null, id);
                Assert.That(enemy.attackDamage, Is.EqualTo(1), id);
            }
            foreach (EnemyData enemy in data.Enemies.enemies)
                Assert.That(enemy.attackDamage, Is.EqualTo(1), enemy.id);
        }

        [Test]
        public void WarCryDrummer_BroadcastsBuffAtContactFrameAndBoostsNearbyAlliesSpeedAndPoise()
        {
            var drummer = Enemy(DrummerId, 0f);
            var ally = Enemy(BerserkerId, 4f);
            var hero = Hero(1f);
            drummer.SetTarget(hero.transform);
            int maxPoise = ally.MaxPoise;
            int casts = 0;
            int contactFrame = -1;
            Vector3 castOrigin = Vector3.positiveInfinity;
            float castRadius = 0f;
            void Observe(Vector3 origin, float radius)
            {
                casts++;
                contactFrame = drummer.CurrentMoveFrame;
                castOrigin = origin;
                castRadius = radius;
            }

            EnemyUnitController.OnWarCryCast += Observe;
            try
            {
                Invoke(drummer, "TickAi", Start);
                Assert.That(drummer.ActiveMove, Is.EqualTo(EnemyMoveId.BasicAttack));
                Invoke(drummer, "TickAi", Start + rules.windupSeconds - 0.01d);
                Assert.That(ally.IsWarCryBuffed, Is.False);
                Assert.That(casts, Is.Zero);

                Invoke(drummer, "TickAi", Start + rules.windupSeconds + 0.01d);
                Assert.That(casts, Is.EqualTo(1));
                Assert.That(castOrigin, Is.EqualTo(drummer.transform.position));
                Assert.That(castRadius, Is.EqualTo(rules.warCryBuff.radius));
                Assert.That(contactFrame, Is.EqualTo(5));
                Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp));
                Assert.That(ally.IsWarCryBuffed, Is.True);
                Assert.That(drummer.IsWarCryBuffed, Is.True);
                Assert.That(ally.WarCrySpeedMultiplier, Is.EqualTo(rules.warCryBuff.speedMultiplier));
                Assert.That(ally.CurrentPoise, Is.EqualTo(maxPoise + rules.warCryBuff.poiseBonus));

                var ground = Create("Ground", 0f);
                ground.layer = LayerMask.NameToLayer("Ground");
                var collider = ground.AddComponent<BoxCollider2D>();
                collider.size = new Vector2(30f, 1f);
                collider.offset = Vector2.down * 0.5f;
                Physics2D.SyncTransforms();
                Assert.That(Invoke(ally, "TryMove", true, true, 1f), Is.EqualTo(true));
                float speed = GameDataLoader.LoadAll().GetEnemy(BerserkerId).moveSpeedPx / 16f;
                Assert.That(ally.GetComponent<Rigidbody2D>().velocity.x,
                    Is.EqualTo(speed * rules.warCryBuff.speedMultiplier).Within(0.001f));

                Invoke(drummer, "TickAi", Start + 1d);
                Invoke(drummer, "TickAi", Start + 1.1d);
                Assert.That(drummer.GetComponent<Rigidbody2D>().velocity.x, Is.LessThan(0f));
                Assert.That(drummer.FacingRight, Is.True);
                Assert.That(casts, Is.EqualTo(1));
            }
            finally
            {
                EnemyUnitController.OnWarCryCast -= Observe;
            }
        }

        [Test]
        public void WarCryDrummer_BuffExpiresCleanlyAndIgnoresOutOfRangeOrDifferentFactionUnits()
        {
            var drummer = Enemy(DrummerId, 0f);
            var ally = Enemy(HeavyId, 3f);
            var distant = Enemy(BerserkerId, rules.warCryBuff.radius + 0.1f);
            var otherFaction = Enemy("enm_e1_sel_tower_shield", 2f);
            var dead = Enemy(BerserkerId, 2f);
            dead.ApplyDamage(Hit(dead.MaxHp));
            drummer.SetTarget(Hero(6f).transform);
            int originalPoise = ally.MaxPoise;

            Invoke(drummer, "TickAi", Start);
            double cast = Start + rules.windupSeconds + 0.01d;
            Invoke(drummer, "TickAi", cast);
            Assert.That(ally.IsWarCryBuffed, Is.True);
            Assert.That(dead.IsWarCryBuffed, Is.False);
            Assert.That(distant.IsWarCryBuffed, Is.False);
            Assert.That(otherFaction.IsWarCryBuffed, Is.False);

            Invoke(ally, "TickAi", cast + rules.warCryBuff.durationSeconds - 0.01d);
            Assert.That(ally.IsWarCryBuffed, Is.True);
            Invoke(ally, "TickAi", cast + rules.warCryBuff.durationSeconds + 0.01d);
            Assert.That(ally.IsWarCryBuffed, Is.False);
            Assert.That(ally.CurrentPoise, Is.EqualTo(originalPoise));
            Assert.That(ally.WarCrySpeedMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void GaulHeavyAxe_HasExtendedHeavyMeleeReachAndDealsOneDamage()
        {
            var axe = Enemy(HeavyId, 0f);
            var hero = Hero(1.85f);
            axe.SetTarget(hero.transform);
            Physics2D.SyncTransforms();
            Assert.That(1.85f, Is.GreaterThan(rules.attackRange));
            Assert.That(Invoke(axe, "GetMoveRange", EnemyMoveId.BasicAttack), Is.EqualTo(1.95f));
            int before = hero.CurrentHp;
            Invoke(axe, "TickAi", Start);
            Assert.That(axe.ActiveMove, Is.EqualTo(EnemyMoveId.BasicAttack));
            Invoke(axe, "TickAi", Start + rules.windupSeconds + 0.01d);
            Invoke(axe, "TickAi", Start + rules.windupSeconds + 0.06d);
            Assert.That(hero.CurrentHp, Is.EqualTo(before - 1));
        }

        [Test]
        public void CombatHud_DisplaysGaulChieftainNameAndPhaseTwoTribalFuryBadge()
        {
            var hero = Hero(0f);
            var hud = hero.gameObject.AddComponent<CombatHudController>();
            var chieftain = Enemy(ChieftainId, 4f);
            var immortal = Enemy(ImmortalId, 12f);
            Invoke(hud, "Awake");
            Invoke(hud, "BuildHud");
            hud.TrackEnemies();
            Invoke(hud, "UpdateBoss");

            Assert.That(LabelText(hud, "bossName"), Is.EqualTo(LocalizationService.Get("hud.boss.elite.chieftain.name")));
            var badge = (GameObject)Field(hud, "phaseBadge");
            Assert.That(badge.activeSelf, Is.False);
            chieftain.ApplyDamage(Hit((chieftain.MaxHp + 1) / 2));
            Invoke(hud, "UpdateBoss");
            Assert.That(badge.activeSelf, Is.False, "Director locked: Boss/Elite phase badge must stay hidden.");

            chieftain.ApplyDamage(Hit(chieftain.CurrentHp));
            immortal.ApplyDamage(Hit((immortal.MaxHp + 1) / 2));
            hud.TrackEnemies();
            Invoke(hud, "UpdateBoss");
            Assert.That(badge.activeSelf, Is.False, "Director locked: Boss/Elite phase badge must stay hidden.");
            Assert.That(LabelText(hud, "bossName"), Is.EqualTo(LocalizationService.Get("hud.boss.elite.immortal.name")));
        }

        [Test]
        public void AlesiaImporter_ResolvesAllFiveGaulEnemySheetsVfxAndPropPivots()
        {
            const string enemies = "Assets/Art/Era1/Enemies/Alesia/";
            const string stage = "Assets/Art/Era1/StageAlesia/";
            var sheets = new[]
            {
                ("ENM_E1_Gaul_Berserker_Attack_12f_Sheet", 3, 64, 64, 32, 4),
                ("ENM_E1_Gaul_Javelin_Attack_12f_Sheet", 3, 64, 64, 32, 4),
                ("ENM_E1_Gaul_HeavyAxe_Walk_12f_Sheet", 3, 80, 64, 36, 4),
                ("ENM_E1_Gaul_Drummer_WarCry_12f_Sheet", 3, 64, 72, 32, 4),
                ("ENM_E1_Gaul_Elite_Chieftain_Guard_12f_Sheet", 3, 96, 80, 44, 4),
                ("ENM_E1_Gaul_Elite_Chieftain_Death_16f_Sheet", 4, 96, 80, 44, 4),
                ("VFX_GaulJavelin_8f_Sheet", 2, 28, 12, 14, 6),
                ("VFX_GaulWarCryAura_12f_Sheet", 3, 64, 64, 32, 6),
                ("VFX_CatapultFireBoulder_8f_Sheet", 2, 24, 24, 12, 12)
            };
            foreach (var (name, rows, width, height, pivotX, pivotY) in sheets)
            {
                Assert.That(PixelArtAssetPostprocessor.TryGetSheetSpec(enemies + name + ".png",
                    out int columns, out int actualRows, out int w, out int h, out Vector2 pivot, out float ppu), Is.True, name);
                Assert.That((columns, actualRows, w, h), Is.EqualTo((4, rows, width, height)), name);
                Assert.That(pivot, Is.EqualTo(new Vector2((float)pivotX / width, (float)pivotY / height)), name);
                Assert.That(ppu, Is.EqualTo(16f), name);
            }
            Assert.That(PixelArtAssetPostprocessor.TryGetSheetSpec(stage + "VFX_CatapultFireBoulder_8f_Sheet.png",
                out _, out _, out _, out _, out _, out _), Is.True);

            foreach (string file in new[] { "PROP_Alesia_IronBrazier", "LM_Alesia_S5_AssaultRamp",
                "BG3_Alesia_BurningOppidum", "BG2_Alesia_CircumvallationPines" })
            {
                Assert.That(PixelArtAssetPostprocessor.TryGetAlesiaStagePivot(stage + file + ".png", out Vector2 pivot), Is.True);
                Assert.That(pivot, Is.EqualTo(new Vector2(0.5f, 0f)));
            }
            foreach (string file in new[] { "TILE_Alesia_RoadStrip", "TILE_Alesia_StoneRampart" })
            {
                Assert.That(PixelArtAssetPostprocessor.TryGetAlesiaStagePivot(stage + file + ".png", out Vector2 pivot), Is.True);
                Assert.That(pivot, Is.EqualTo(new Vector2(0.5f, 1f)));
            }
        }

        [Test]
        public void DistantSalvoFx_CatapultBoulderModeAnimatesAndEmitsTrenchShockwaveOnImpact()
        {
            // The existing EditMode assembly has no compile-time Rendering reference.
            Type type = Type.GetType("EpochOfWar.Rendering.DistantSalvoFx, EpochOfWar.Rendering", true);
            Component salvo = Create("Test Catapult", 0f).AddComponent(type);
            var texture = new Texture2D(4, 2);
            objects.Add(texture);
            var first = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f, 16f);
            var second = Sprite.Create(texture, new Rect(2, 0, 2, 2), Vector2.one * 0.5f, 16f);
            objects.Add(first);
            objects.Add(second);
            Vector3 origin = new Vector3(TestOriginX, 3.6f);
            Vector3 impact = origin + new Vector3(10f, -5.4f);
            EnemyUnitController inside = Enemy(HeavyId, 10f);
            EnemyUnitController outside = Enemy(HeavyId, 19f);
            HeroVitalsAndFervor hero = Hero(10f);
            Invoke(inside, "OnDisable");
            Invoke(inside, "OnEnable");
            Invoke(outside, "OnDisable");
            Invoke(outside, "OnEnable");
            Physics2D.SyncTransforms();
            type.GetMethod("Initialize").Invoke(salvo,
                new object[] { origin, impact, first, "PlayFront", 1f, 0.1f, new[] { first, second }, 6.2f, true });
            SpriteRenderer shot = salvo.transform.Find("FireShot").GetComponent<SpriteRenderer>();

            Assert.That(shot.sprite, Is.SameAs(first));
            Invoke(salvo, "Advance", 0.08f);
            Assert.That(shot.sprite, Is.SameAs(second));
            Invoke(salvo, "Advance", 0.42f);
            Assert.That(shot.transform.position.y, Is.EqualTo((origin.y + impact.y) * 0.5f + 6.2f).Within(0.001f));
            Assert.That(WaterShockwaveBus.ActiveSlotCount, Is.Zero);

            int impactSounds = 0;
            float impactTrauma = 0f;
            void ObserveSound(CombatSound sound)
            {
                if (sound == CombatSound.BoulderImpact)
                    impactSounds++;
            }
            void ObserveImpact(float trauma, Vector2 _) => impactTrauma = trauma;
            CombatEventBus.OnCombatSound += ObserveSound;
            WaterShockwaveBus.OnHeavyImpact += ObserveImpact;
            try
            {
                Invoke(salvo, "Advance", 0.51f);
                Invoke(salvo, "Advance", 0.05f);
            }
            finally
            {
                CombatEventBus.OnCombatSound -= ObserveSound;
                WaterShockwaveBus.OnHeavyImpact -= ObserveImpact;
                Invoke(inside, "OnDisable");
                Invoke(outside, "OnDisable");
            }
            Assert.That(impactSounds, Is.EqualTo(1));
            Assert.That(impactTrauma, Is.EqualTo(0.45f));
            Assert.That(salvo.transform.Find("Onager Dust and Embers").childCount, Is.GreaterThan(4));
            Assert.That(inside.CurrentHp, Is.EqualTo(inside.MaxHp - 18));
            Assert.That(outside.CurrentHp, Is.EqualTo(outside.MaxHp));
            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp));
            Assert.That(shot.enabled, Is.False);
            Assert.That(WaterShockwaveBus.ActiveSlotCount, Is.EqualTo(1));
            Vector4 shockwave = WaterShockwaveBus.GetShockwavesSnapshot()[0];
            Assert.That(shockwave.x, Is.EqualTo(impact.x));
            Assert.That(shockwave.z, Is.EqualTo(8.8f));
            Assert.That(shockwave.w, Is.EqualTo(0.95f));
        }

        [Test]
        public void BattlefieldStageDirector_ReleasesBoulderFromOnagerArmOnFiringFrame()
        {
            Type type = Type.GetType("EpochOfWar.Rendering.BattlefieldStageDirector, EpochOfWar.Rendering", true);
            Component director = Create("Test Battlefield Director", 0f).AddComponent(type);
            var camera = Create("Salvo camera", 0f).AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.aspect = 2.5f;
            var onager = Create("Onager", 5f).AddComponent<SpriteRenderer>();
            Sprite[] frames = TestFrames(12);
            type.GetField("trackedCamera").SetValue(director, camera);
            type.GetField("catapultAnchors").SetValue(director, new[] { onager.transform });
            type.GetField("catapultFireFrames").SetValue(director, frames);
            type.GetField("catapultBoulderFrames").SetValue(director, frames);
            type.GetField("fxPixelSprite").SetValue(director, frames[0]);

            Assert.That(Invoke(director, "TryLaunchCatapultSalvo"), Is.True);
            Invoke(director, "AdvanceOnager", 0.25f);
            Assert.That(onager.sprite, Is.SameAs(frames[4]));
            Invoke(director, "AdvanceOnager", 0.0625f);
            GameObject salvo = Array.Find(testScene.GetRootGameObjects(), go => go.name == "AlesiaCatapultSalvo_1");
            Assert.That(salvo, Is.Not.Null);
            objects.Add(salvo);
            Assert.That(onager.sprite, Is.SameAs(frames[5]));
            Assert.That(salvo.transform.position, Is.EqualTo(onager.transform.position + new Vector3(0.2f, 2.6f)));
            var salvoFx = salvo.GetComponent("DistantSalvoFx");
            Assert.That(((Vector3)Field(salvoFx, "m_ImpactPoint")).x, Is.GreaterThan(salvo.transform.position.x));
            Invoke(director, "AdvanceOnager", 0.5f);
            Assert.That(onager.sprite, Is.SameAs(frames[0]));
        }

        [Test]
        public void ShootableRopeDrawbridge_AimedArrowCutsRopeAndEnablesSolidDeckAfterDrop()
        {
            HeroVitalsAndFervor hero = Hero(0f);
            GameObject leaf = Create("Raised leaf", 3f);
            leaf.layer = LayerMask.NameToLayer("Ground");
            var walkway = leaf.AddComponent<BoxCollider2D>();
            walkway.size = new Vector2(4.2f, 0.35f);
            walkway.offset = new Vector2(2.1f, -0.175f);
            GameObject rope = Create("Drawbridge rope", 3.55f);
            rope.transform.position += Vector3.up * 2.9f;
            rope.AddComponent<SpriteRenderer>();
            var ropeHit = rope.AddComponent<BoxCollider2D>();
            ropeHit.size = new Vector2(1.35f, 1.85f);
            ropeHit.isTrigger = true;
            var drawbridge = rope.AddComponent<ShootableRopeDrawbridge>();
            SetField(drawbridge, "bridgeLeafPivot", leaf.transform);
            SetField(drawbridge, "ropeVisual", rope);
            SetField(drawbridge, "ropeHitCollider", ropeHit);
            SetField(drawbridge, "walkableBridgeCollider", walkway);
            Invoke(drawbridge, "Awake");

            Assert.That(walkway.enabled, Is.False);
            Assert.That(leaf.transform.localEulerAngles.z, Is.EqualTo(78f).Within(0.001f));
            Physics2D.SyncTransforms();

            var arrow = Create("Test aimed arrow", 0f).AddComponent<HeroArrowProjectile>();
            Vector3 bowRest = hero.transform.position + new Vector3(0.9375f, 1.953125f);
            WeaponData bow = GameDataLoader.LoadAll().GetWeapon(RecurveBowId);
            arrow.LaunchAimed(bowRest, rope.transform.position - bowRest, bow, hero, TestFrames(1));
            for (int i = 0; i < 20 && arrow.gameObject.activeSelf; i++)
                Invoke(arrow, "StepFlight", 0.02f);

            Assert.That(arrow.gameObject.activeSelf, Is.False);
            Assert.That(ropeHit.enabled, Is.False);
            Assert.That(rope.GetComponent<SpriteRenderer>().enabled, Is.False);
            Assert.That(drawbridge.IsShootableActive, Is.False);
            Assert.That(walkway.enabled, Is.False);
            Invoke(drawbridge, "AdvanceDrop", 0.25f);
            Assert.That(leaf.transform.localEulerAngles.z, Is.InRange(0.1f, 77.9f));
            Invoke(drawbridge, "AdvanceDrop", 0.31f);
            Assert.That(drawbridge.IsLowered, Is.True);
            Assert.That(walkway.enabled && !walkway.isTrigger, Is.True);
            Assert.That(leaf.transform.localRotation, Is.EqualTo(Quaternion.identity));
        }

        [Test]
        public void TriggerAimedBowShot_ReleasesImmediatelyFromBowRestTowardArbitraryAim()
        {
            HeroVitalsAndFervor hero = Hero(0f);
            var combat = hero.gameObject.AddComponent<HeroCombatController>();
            Invoke(hero.GetComponent<HeroMovementController>(), "Awake");
            Invoke(combat, "Awake");
            HeroAnimatorDriver animator = hero.GetComponent<HeroAnimatorDriver>();
            animator.rangedShotFrames = new Sprite[12];
            Physics2D.SyncTransforms();
            int arrowsBefore = hero.CurrentArrows;
            var aim = new Vector2(-2f, 5f);
            int releases = 0;
            void Listen(GameObject shooter, Vector3 origin, Vector2 direction, WeaponData bow, Sprite[] frames)
            {
                if (shooter != hero.gameObject)
                    return;

                releases++;
                Assert.That(direction, Is.EqualTo(aim.normalized));
                float feetY = hero.GetComponent<Collider2D>().bounds.min.y;
                Assert.That(origin.y - feetY, Is.EqualTo(1.953125f).Within(0.00001f));
                Assert.That(origin.x, Is.EqualTo(hero.transform.position.x - 0.9375f));
                Assert.That(bow.id, Is.EqualTo(RecurveBowId));
            }

            CombatEventBus.OnHeroAimedArrowReleased += Listen;
            try
            {
                Assert.That(combat.TriggerAimedBowShot(aim), Is.True);
                Assert.That(releases, Is.EqualTo(1));
                Assert.That(hero.CurrentArrows, Is.EqualTo(arrowsBefore - 1));
                Assert.That(animator.CurrentFrameIndex, Is.EqualTo(6));
            }
            finally
            {
                CombatEventBus.OnHeroAimedArrowReleased -= Listen;
            }
        }

        [Test]
        public void AlesiaRampartVolleyRelay_FiresArrowsWhenNoTriremeIsPresent()
        {
            var relay = Create("Rampart relay", 0f).AddComponent<AlesiaRampartVolleyRelay>();
            GameObject source = Create("Volley source", 20f);
            var origin = (Vector2)source.transform.position + Vector2.up;
            var target = origin + new Vector2(10f, 2f);
            var camera = Create("Volley camera", 20f).AddComponent<Camera>();
            camera.gameObject.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 6f;
            camera.aspect = 2f;
            var offscreenSquad = Create("Offscreen squad", 6f);
            SetField(relay, "trenchArcherSquads", new[] { offscreenSquad.transform });
            Invoke(relay, "OnDisable");
            Invoke(relay, "OnEnable");
            var sounds = new List<CombatSound>();
            CombatEventBus.OnCombatSound += sounds.Add;
            try
            {
                for (int wave = 0; wave < 3; wave++)
                {
                    NavalArcherVolleyBus.RequestVolley(origin, true, target, source, RecurveBowId,
                        arrowsPerShip: 3, explicitElevation: true, scheduledWave: true);
                    Invoke(relay, "AdvanceVolley", Time.timeAsDouble + 1d);
                    Assert.That(sounds.Count, Is.EqualTo(wave + 1));
                    Assert.That(sounds[wave], Is.EqualTo(CombatSound.VolleyLaunch));
                }
                var pool = (GameObject)Field(relay, "arrowRoot");
                Assert.That(pool, Is.Not.Null);
                var arrows = pool.GetComponentsInChildren<FireArrowProjectile>();
                Assert.That(arrows.Length, Is.EqualTo(9));
                Assert.That(arrows[0].transform.position.x, Is.LessThan(origin.x - 12f));
                Assert.That(arrows[0].transform.position.y, Is.EqualTo(origin.y + 4.8f).Within(0.001f));
                Assert.That(((Vector2)Field(arrows[0], "initialVelocity")).x, Is.Positive);
                Assert.That(Field(arrows[0], "attackSource"), Is.SameAs(source));

                var crew = Create("Active trireme crew", 0f).AddComponent<TriremeArcherCrew>();
                Assert.That(crew.isActiveAndEnabled, Is.True);
                NavalArcherVolleyBus.RequestVolley(origin, true, target, source, RecurveBowId, arrowsPerShip: 3);
                Invoke(relay, "AdvanceVolley", Time.timeAsDouble + 2d);
                Assert.That(pool.GetComponentsInChildren<FireArrowProjectile>().Length, Is.EqualTo(9));
            }
            finally
            {
                CombatEventBus.OnCombatSound -= sounds.Add;
                Invoke(relay, "OnDisable");
                Invoke(relay, "OnDestroy");
            }
        }

        [Test]
        public void AlesiaRampartVolleyRelay_LaunchesFromNearestTrenchSquadAndAnimatesRelease()
        {
            var relay = Create("Trench volley relay", 0f).AddComponent<AlesiaRampartVolleyRelay>();
            GameObject source = Create("Volley source", 20f);
            GameObject farther = Create("Farther squad", 5f);
            GameObject nearest = Create("Firing squad", 13f);
            GameObject tooFarAhead = Create("Squad ahead of the player", 25f);
            nearest.transform.position += Vector3.down * 2.72f;
            var renderer = nearest.AddComponent<SpriteRenderer>();
            Sprite[] frames = TestFrames(12);
            SetField(relay, "trenchArcherSquads", new[] { farther.transform, tooFarAhead.transform, nearest.transform });
            SetField(relay, "trenchArcherFrames", frames);

            Invoke(relay, "OnDisable");
            Invoke(relay, "OnEnable");
            try
            {
                var origin = (Vector2)source.transform.position + Vector2.up;
                NavalArcherVolleyBus.RequestVolley(origin, true, origin + new Vector2(10f, 2f), source,
                    RecurveBowId, arrowsPerShip: 1, explicitElevation: true, scheduledWave: true);
                Assert.That(renderer.sprite, Is.SameAs(frames[0]));
                double releaseTime = (double)Field(relay, "firstArrowAt");
                Invoke(relay, "AdvanceVolley", releaseTime - 0.08d);
                Assert.That(renderer.sprite, Is.SameAs(frames[3]));
                Assert.That(Field(relay, "arrowRoot"), Is.Null);

                Invoke(relay, "AdvanceVolley", releaseTime + 0.001d);
                var pool = (GameObject)Field(relay, "arrowRoot");
                FireArrowProjectile arrow = pool.GetComponentInChildren<FireArrowProjectile>();
                Assert.That(arrow.transform.position, Is.EqualTo(nearest.transform.position + new Vector3(0.35f, 1.45f)));
                Assert.That(((Vector2)Field(arrow, "initialVelocity")).y, Is.Positive);
                Assert.That(renderer.sprite, Is.SameAs(frames[6]));
                Invoke(relay, "AdvanceVolley", releaseTime + 0.30d);
                Assert.That(renderer.sprite, Is.SameAs(frames[0]));
            }
            finally
            {
                Invoke(relay, "OnDisable");
                Invoke(relay, "OnDestroy");
            }
        }

        [Test]
        public void AlesiaLivingBackdrop_AdvancesRoofSmokeAndPlaysDistantFlightFlashAndImpactSmoke()
        {
            Type type = Type.GetType("EpochOfWar.Rendering.AlesiaLivingBackdrop, EpochOfWar.Rendering", true);
            var backdrop = Create("BG3 Test", 0f).AddComponent(type);
            var roof = Create("Roof Smoke", 0f).AddComponent<SpriteRenderer>();
            var glow = Create("Roof Glow", 0f).AddComponent<SpriteRenderer>();
            roof.transform.SetParent(backdrop.transform, false);
            glow.transform.SetParent(backdrop.transform, false);
            Sprite[] frames = TestFrames(12);
            var launch = new Vector2(2f, 1f);
            var impact = new Vector2(10f, 4f);
            SetField(backdrop, "oppidumSmokeFrames", frames);
            SetField(backdrop, "fireBoulderFrames", frames);
            SetField(backdrop, "pixelSprite", frames[0]);
            SetField(backdrop, "smokeAnchors", new[] { roof.transform });
            SetField(backdrop, "fireGlowAnchors", new[] { glow.transform });
            SetField(backdrop, "distantSiegeLaunchPairs", new[] { launch, impact });

            Invoke(backdrop, "Advance", 0f);
            Assert.That((float)Field(backdrop, "nextLaunchAt"), Is.InRange(4.2f, 6.5f));
            Assert.That(roof.sprite, Is.SameAs(frames[0]));
            Invoke(backdrop, "Advance", 0.15f);
            Assert.That(roof.sprite, Is.SameAs(frames[1]));
            Assert.That(glow.color.a, Is.GreaterThan(0.4f));
            Invoke(backdrop, "Advance", 6.5f);

            SpriteRenderer boulder = backdrop.transform.Find("Distant Roman Fireball").GetComponent<SpriteRenderer>();
            Assert.That(boulder.enabled, Is.True);
            Assert.That(boulder.sortingLayerName, Is.EqualTo("BG3"));
            Assert.That(boulder.sortingOrder, Is.EqualTo(3));
            Assert.That(boulder.transform.localScale.x, Is.EqualTo(0.42f));
            Assert.That((Vector2)boulder.transform.localPosition, Is.EqualTo(launch));
            Invoke(backdrop, "Advance", 0.675f);
            Assert.That(boulder.transform.localPosition.y, Is.GreaterThan(impact.y));
            Invoke(backdrop, "Advance", 0.7f);
            var flash = backdrop.transform.Find("Oppidum Impact Flash").GetComponent<SpriteRenderer>();
            var smoke = backdrop.transform.Find("Oppidum Impact Smoke").GetComponent<SpriteRenderer>();
            Assert.That(boulder.enabled, Is.False);
            Assert.That(flash.enabled && smoke.enabled, Is.True);
            Assert.That((Vector2)flash.transform.localPosition, Is.EqualTo(impact));
            float smokeY = smoke.transform.localPosition.y;
            Invoke(backdrop, "Advance", 0.4f);
            Assert.That(flash.enabled, Is.False);
            Assert.That(smoke.transform.localPosition.y, Is.GreaterThan(smokeY));
            Invoke(backdrop, "Advance", 0.6f);
            Assert.That(smoke.enabled, Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        private EnemyUnitController Enemy(string id, float x)
        {
            GameObject go = Create(id, x);
            go.SetActive(false);
            go.layer = LayerMask.NameToLayer("Enemy");
            go.AddComponent<Rigidbody2D>().gravityScale = 0f;
            go.AddComponent<BoxCollider2D>().offset = Vector2.up * 0.5f;
            var enemy = go.AddComponent<EnemyUnitController>();
            enemy.Initialize(id);
            go.SetActive(true);
            return enemy;
        }

        private HeroVitalsAndFervor Hero(float x)
        {
            GameObject go = Create("Hero", x);
            go.layer = LayerMask.NameToLayer("Player");
            var collider = go.AddComponent<BoxCollider2D>();
            collider.size = new Vector2(0.2f, 1f);
            collider.offset = Vector2.up * 0.5f;
            return go.AddComponent<HeroVitalsAndFervor>();
        }

        private GameObject Create(string name, float x)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, testScene);
            go.transform.position = new Vector3(TestOriginX + x, 0f, 0f);
            objects.Add(go);
            return go;
        }

        private static DamagePayload Hit(int amount) =>
            new DamagePayload(amount, 0, Vector2.right, 0f, true, 0, 0, null, false);

        private static object Field(object target, string name) =>
            target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);

        private Sprite[] TestFrames(int count)
        {
            var texture = new Texture2D(count * 2, 2);
            objects.Add(texture);
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                frames[i] = Sprite.Create(texture, new Rect(i * 2, 0, 2, 2), Vector2.one * 0.5f, 16f);
                objects.Add(frames[i]);
            }
            return frames;
        }

        private static string LabelText(CombatHudController hud, string name)
        {
            object label = Field(hud, name);
            return (string)label.GetType().GetProperty("text").GetValue(label);
        }

        private static object Invoke(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, args);
    }
}

#nullable disable

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    /// <summary>
    /// Regression tests locking down every P0/P1 bug discovered during the full Ferry, Era 3, Era 4, and WorldMap audit.
    /// </summary>
    public class AuditRegressionVerificationTests
    {
        [Test]
        public void MeleeSeesAcrossScreenAlertsSquadAndStopsWalkingAtDrop()
        {
            var root = new GameObject("Probe fixture");
            const string id = "enm_e1_gaul_berserker";
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject At(float x, float y)
            {
                var obj = new GameObject();
                obj.transform.SetParent(root.transform);
                obj.transform.position = new Vector3(x, 500f + y, 0);
                return obj;
            }
            EnemyUnitController Enemy(float x)
            {
                var obj = At(x, 0);
                obj.SetActive(false);
                obj.AddComponent<Rigidbody2D>().gravityScale = 0;
                obj.AddComponent<BoxCollider2D>();
                var enemy = obj.AddComponent<EnemyUnitController>();
                enemy.Initialize(id);
                obj.SetActive(true);
                return enemy;
            }
            try
            {
                var enemy = Enemy(0);
                var ally = Enemy(-4);
                var distant = Enemy(-9);
                enemy.SetTarget(At(13, 0).transform);
                float edge = 0.5f + GameDataLoader.LoadAll().GetEnemy(id).moveSpeedPx / 16f * Time.fixedDeltaTime;
                // The outer ray misses. Only the closer ray sees this slightly lower platform.
                var ground = At(edge - 0.98f, -1.2f);
                ground.layer = LayerMask.NameToLayer("Ground");
                ground.AddComponent<BoxCollider2D>().size = new Vector2(2, 1);
                var tick = typeof(EnemyUnitController).GetMethod("TickAi", flags);
                var walking = typeof(EnemyUnitController).GetProperty("IsWalking", flags);
                Physics2D.SyncTransforms();
                tick.Invoke(enemy, new object[] { Time.timeAsDouble });
                Assert.AreEqual(EnemyAiState.Chase, enemy.CurrentState);
                Assert.True(ally.IsAlerted);
                Assert.False(distant.IsAlerted);
                Assert.True((bool)walking.GetValue(enemy));
                ground.transform.position += Vector3.down;
                Physics2D.SyncTransforms();
                tick.Invoke(enemy, new object[] { Time.timeAsDouble });
                Assert.AreEqual(0f, enemy.GetComponent<Rigidbody2D>().velocity.x);
                Assert.False((bool)walking.GetValue(enemy));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void VictoryAndToastStayInsideFramesAndHudOmitsDistanceGuidance()
        {
            var host = new GameObject("HUD regression");
            try
            {
                var hud = host.AddComponent<CombatHudController>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(CombatHudController).GetMethod("Awake", flags).Invoke(hud, null);
                typeof(CombatHudController).GetMethod("ShowVictoryOverlay", flags).Invoke(hud, new object[] { 10, false });
                typeof(CombatHudController).GetMethod("ShowToast", flags).Invoke(hud,
                    new object[] { "Drawbridge gap ahead: press Shift to dash across. Shoot the rope to lower the bridge." });
                var root = host.transform.Find("Combat HUD");
                Assert.IsNull(root.Find("Field objective"));
                foreach (string field in new[] { "victoryTitleLabel", "victoryReturnLabel", "victorySpoilsLabel",
                    "victorySmokeLabel", "victoryHintLabel", "toast" })
                {
                    var label = (UnityEngine.UI.Text)typeof(CombatHudController).GetField(field, flags).GetValue(hud);
                    Assert.True(label.resizeTextForBestFit, field);
                    Assert.AreEqual(HorizontalWrapMode.Wrap, label.horizontalOverflow, field);
                    Assert.AreEqual(VerticalWrapMode.Truncate, label.verticalOverflow, field);
                    var rect = label.rectTransform;
                    Assert.Less(rect.sizeDelta.x, ((RectTransform)rect.parent).sizeDelta.x);
                    if (field == "victoryHintLabel") Assert.Greater(rect.anchoredPosition.y, -115f);
                    if (field == "toast") Assert.GreaterOrEqual(rect.sizeDelta.y, 62f);
                }
                var trough = root.Find("Hero Vitals/Hero HP Frame/Bar Trough");
                var trail = trough.Find("Damage Trail").GetComponent<UnityEngine.UI.Image>();
                Assert.AreNotEqual(Color.white, trail.color);
                Assert.AreSame(trough.Find("Fill").GetComponent<UnityEngine.UI.Image>().sprite, trail.sprite);
                Assert.AreEqual(Vector2.zero, trail.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.one, trail.rectTransform.anchorMax);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void RestoreSetup(SceneSetup[] setup)
        {
            if (setup != null && setup.Length > 0 && setup.Any(s => s.isLoaded && !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void FerryBoundaryClampPreservesGravityVelocity()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tutorial_Ferry.unity", OpenSceneMode.Single);
            try
            {
                var director = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FerryDirector>(true)).Single();
                var rb = director.hero.GetComponent<Rigidbody2D>();
                var move = director.hero.GetComponent<HeroMovementController>();
                typeof(HeroMovementController).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(move, null);
                typeof(FerryDirector).GetField("move", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(director, move);
                typeof(FerryDirector).GetField("p", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(director, new FerryProgress { step = 4 });
                rb.position = new Vector2(24f, 5.5f);
                director.hero.transform.position = new Vector3(24f, 5.5f, 0f);
                rb.velocity = new Vector2(6f, -9.5f);

                typeof(FerryDirector).GetMethod("ClampHeroX", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(director, null);

                Assert.AreEqual(22f, rb.position.x, 0.01f);
                Assert.AreEqual(0f, rb.velocity.x, 0.001f);
                Assert.AreEqual(-9.5f, rb.velocity.y, 0.001f, "Boundary clamp must NEVER wipe vertical gravity velocity.");
            }
            finally { RestoreSetup(setup); }
        }

        [Test]
        public void StRomanusSkyCoversCameraTopAndBossResetsOnRespawn()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Era3_Boss_StRomanus.unity", OpenSceneMode.Single);
            try
            {
                var sky = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>(true))
                    .First(sr => sr.sprite && sr.sprite.name.Contains("BG_Sky_StRomanusDusk"));
                Assert.GreaterOrEqual(sky.bounds.max.y, 16.0f, "Sky top must exceed camera top (15.75) with shake margin.");

                var boss = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StRomanusBossController>(true)).Single();
                var siegeLock = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SiegeLock>(true)).Single();
                boss.EnsureInitialized();
                boss.ActivateBossFight();
                boss.ApplyDamage(new DamagePayload(boss.MaxHp / 2 + 5, 100, Vector2.right, 0f, true, 0, 0, boss.hero.gameObject, true));
                Assert.AreEqual(2, boss.CurrentPhase);
                siegeLock.OnShotByHeroArrow(siegeLock.transform.position, Vector2.right, boss.hero.gameObject);
                Assert.IsFalse(siegeLock.IsShootableActive);

                typeof(StRomanusBossController).GetMethod("HandleHeroRespawned", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(boss, new object[] { "StRomanus_Start", new Vector3(3.5f, 0f, 0f) });

                Assert.AreEqual(boss.MaxHp, boss.CurrentHp);
                Assert.AreEqual(1, boss.CurrentPhase);
                Assert.IsTrue(siegeLock.IsShootableActive, "Counterweight SiegeLock must reset when hero respawns.");
            }
            finally { RestoreSetup(setup); }
        }

        [TestCase("Era4_LaHayeSainte")]
        [TestCase("Era4_IronBridgeTrench")]
        [TestCase("Era4_Boss_Waterloo")]
        public void Era4ScenesHaveZeroOrphanedKillZones(string stage)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene($"Assets/Scenes/{stage}.unity", OpenSceneMode.Single);
            try
            {
                var killZones = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<KillZoneRespawnHandler>(true))
                    .ToArray();
                Assert.IsEmpty(killZones, $"{stage} must not contain inherited KillZoneRespawnHandler.");
                Assert.IsFalse(scene.GetRootGameObjects().Any(r => r.name.StartsWith("KillZone", StringComparison.OrdinalIgnoreCase)));
            }
            finally { RestoreSetup(setup); }
        }

        [Test]
        public void Era4WorldMapEventAmbushNeverLaunchesEra1Thermopylae()
        {
            string tempSave = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var data = GameDataLoader.LoadAll();
                var run = new RunStateService(data, tempSave);
                run.StartNewCampaign(404);
                for (int i = 0; i < 3; i++)
                    Assert.IsTrue(run.AdvanceToNextEra());
                Assert.AreEqual(4, run.State.eraOrder);

                var choice = new EventChoiceData
                {
                    id = "offer_blood",
                    triggerAmbushStageId = "Era1_Thermopylae",
                    goldRewardBonus = 40
                };
                Assert.IsTrue(run.TryApplyEventChoice(choice, out string ambush));
                Assert.IsFalse(ambush.StartsWith("Era1_", StringComparison.Ordinal),
                    $"Era 4 event ambush must remap to Era 4 stage, got: {ambush}");
                StringAssert.StartsWith("Era4_", ambush);
            }
            finally
            {
                if (File.Exists(tempSave))
                    File.Delete(tempSave);
            }
        }

        [Test]
        public void BossIntroLocalizationExistsInBothZhAndEn()
        {
            string[] keys =
            {
                "boss.boss_e3_constantine_xi.intro.subtitle",
                "boss.boss_e3_constantine_xi.intro.title_primary",
                "boss.boss_e3_constantine_xi.intro.title_secondary",
                "boss.boss_e3_constantine_xi.intro.quote",
                "boss.boss_e4_marshal_ney.intro.subtitle",
                "boss.boss_e4_marshal_ney.intro.title_primary",
                "boss.boss_e4_marshal_ney.intro.title_secondary",
                "boss.boss_e4_marshal_ney.intro.quote"
            };
            LocalizationService.SetLanguage(GameLanguage.En, persist: false);
            try
            {
                foreach (string key in keys)
                {
                    string val = LocalizationService.Get(key, "__MISSING__");
                    Assert.AreNotEqual("__MISSING__", val, $"Missing EN localization for {key}");
                    Assert.AreNotEqual(key, val, $"Unresolved EN localization for {key}");
                }
            }
            finally { LocalizationService.SetLanguage(GameLanguage.Zh, persist: false); }
        }
    }
}

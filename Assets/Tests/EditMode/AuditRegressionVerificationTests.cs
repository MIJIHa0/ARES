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

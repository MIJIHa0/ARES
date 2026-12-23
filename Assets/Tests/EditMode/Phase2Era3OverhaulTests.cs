#nullable disable
using System.Linq;
using System.Reflection;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class Phase2Era3OverhaulTests
    {
        static void Step(StRomanusBossController boss, float seconds)
        {
            typeof(StRomanusBossController).GetMethod("Advance", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(boss, new object[] { seconds });
        }

        static DamagePayload Strike(int amount, Vector2 direction, bool breaker = false) =>
            new DamagePayload(amount, 0, direction, 0f, breaker, 0, 0, null, true);

        [Test]
        public void IntroProtectsBossAndGuardOnlyBlocksFrontalHits()
        {
            var root = new GameObject("Guard test");
            var hero = new GameObject("Attacker");
            try
            {
                var boss = root.AddComponent<StRomanusBossController>();
                boss.hero = hero.AddComponent<HeroVitalsAndFervor>();
                IBossEncounter encounter = boss;
                encounter.SetIntroPlaying(true);
                Assert.IsFalse(boss.ApplyDamage(Strike(1, Vector2.right)).Applied);
                encounter.SetIntroPlaying(false);
                encounter.ActivateBossFight();
                Step(boss, 1f);
                Assert.IsTrue(boss.IsGuarding);
                Assert.IsTrue(boss.ApplyDamage(Strike(1, Vector2.right)).BlockedByShield);
                Assert.AreEqual(boss.MaxHp, boss.CurrentHp);
                Assert.IsTrue(boss.ApplyDamage(Strike(1, Vector2.left)).Applied);
                var broken = boss.ApplyDamage(Strike(1, Vector2.right, true));
                Assert.IsTrue(broken.GuardBroken && broken.Staggered && boss.IsStaggered);
                Assert.AreEqual(boss.MaxHp - 2, boss.CurrentHp);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(hero);
            }
        }

        [Test]
        public void CounterweightIsSingleUseAndBossAwardsSpoilsOnce()
        {
            var root = new GameObject("Encounter");
            var latch = new GameObject("Lock").AddComponent<SiegeLock>();
            int kills = 0, reward = 0;
            void Killed(string id, bool elite, int gold)
            {
                if (id != "boss_e3_constantine_xi" || !elite) return;
                kills++;
                reward = gold;
            }
            CombatEventBus.OnEnemyKilled += Killed;
            try
            {
                var boss = root.AddComponent<StRomanusBossController>();
                latch.boss = boss;
                Assert.IsFalse(latch.IsShootableActive);
                boss.ActivateBossFight();
                boss.hero = null;
                var data = GameDataLoader.LoadAll().GetBoss(boss.BossId);
                int threshold = Mathf.FloorToInt(data.maxHp * data.phase2HpThresholdPct);
                boss.ApplyDamage(Strike(data.maxHp - threshold - 1, Vector2.right));
                Assert.AreEqual(1, boss.CurrentPhase);
                boss.ApplyDamage(Strike(1, Vector2.right));
                Assert.AreEqual(2, boss.CurrentPhase);
                Assert.IsTrue(latch.OnShotByHeroArrow(Vector2.zero, Vector2.right, null));
                Assert.IsTrue(boss.IsStaggered);
                Assert.Less(boss.CurrentHp, threshold);
                Assert.IsFalse(latch.IsShootableActive);
                Assert.IsTrue(boss.ApplyDamage(Strike(data.maxHp, Vector2.right)).Killed);
                Assert.IsFalse(root.GetComponent<BoxCollider2D>().enabled);
                Assert.IsFalse(boss.IsAlive || boss.IsActive);
                Assert.IsFalse(boss.ApplyDamage(Strike(1, Vector2.right)).Applied);
                for (int i = 0; i < 16; i++)
                {
                    Assert.AreEqual(i, boss.DeathFrame);
                    Step(boss, 1f / 12f);
                }
                Assert.AreEqual(15, boss.DeathFrame);
                Assert.AreEqual(1, kills);
                Assert.AreEqual(data.goldReward, reward);
            }
            finally
            {
                CombatEventBus.OnEnemyKilled -= Killed;
                Object.DestroyImmediate(latch.gameObject);
                Object.DestroyImmediate(root);
            }
        }

        static T[] Components<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        [Test]
        public void BuiltArenaHasDedicatedEncounterAndThreeParallaxLayers()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Era3_Boss_StRomanus.unity", OpenSceneMode.Single);
            try
            {
                var director = Components<BattlefieldStageDirector>(scene).Single();
                Assert.AreEqual(3, director.parallaxLayers.Length);
                Assert.IsTrue(director.parallaxLayers.All(layer => layer.layerRoot &&
                    layer.layerRoot.root.name.StartsWith("Environment_")));
                Assert.AreEqual(1, Components<BossIntroDirector>(scene).Length);
                Assert.AreEqual(1, Components<CombatHudController>(scene).Length);
                Assert.IsEmpty(Components<CampaignFighter>(scene));
                Assert.IsEmpty(Components<CampaignField>(scene));
                Assert.GreaterOrEqual(Components<MonoBehaviour>(scene).Count(c => c &&
                    c.GetType().FullName == "UnityEngine.Rendering.Universal.Light2D"), 12);
                var boss = Components<StRomanusBossController>(scene).Single();
                Assert.AreEqual("MAT_QuantizedLitSprite", boss.GetComponent<SpriteRenderer>().sharedMaterial.name);
                Assert.AreSame(boss, Components<SiegeLock>(scene).Single().boss);
                var serialized = new SerializedObject(boss);
                foreach (string clip in new[] { "idleFrames", "walkFrames", "rockfallCommandFrames",
                    "staggerFrames", "fallingRockFrames", "rockShadowFrames", "shieldThrustFrames", "deathFrames" })
                {
                    var frames = serialized.FindProperty(clip);
                    Assert.NotNull(frames, clip);
                    Assert.AreEqual(clip is "deathFrames" or "shieldThrustFrames" ? 16 : 12, frames.arraySize, clip);
                    for (int i = 0; i < frames.arraySize; i++)
                        Assert.IsNotNull(frames.GetArrayElementAtIndex(i).objectReferenceValue, clip);
                }
                var gate = (SpriteRenderer)serialized.FindProperty("cityGateRenderer").objectReferenceValue;
                var cracked = serialized.FindProperty("cityGateCrackedSprite").objectReferenceValue;
                Assert.AreNotSame(cracked, gate.sprite);
                Assert.IsNotNull(boss.hero);
                boss.ActivateBossFight();
                boss.ApplyDamage(Strike(boss.MaxHp - 1, Vector2.right));
                Assert.AreSame(cracked, gate.sprite);
                Assert.IsTrue(boss.dust.enabled);
                Step(boss, 1f);
                Assert.IsTrue(boss.shadow.enabled);
                Assert.IsFalse(boss.rock.enabled);
                float target = boss.shadow.transform.position.x;
                Assert.AreEqual(boss.hero.transform.position.x, target, .01f);
                boss.hero.transform.position += Vector3.right * 10;
                Physics2D.SyncTransforms();
                for (int i = 0; i < 120 && !boss.rock.enabled; i++) Step(boss, 1f / 60);
                Assert.IsTrue(boss.rock.enabled);
                float height = boss.rock.transform.position.y;
                Step(boss, .2f);
                Assert.Less(boss.rock.transform.position.y, height);
                Assert.AreEqual(target, boss.rock.transform.position.x, .01f);
                for (int i = 0; i < 120 && boss.shadow.enabled; i++) Step(boss, 1f / 60);
                Assert.IsFalse(boss.shadow.enabled);
                Assert.AreEqual(boss.groundY, boss.rock.transform.position.y, .01f);
                Assert.IsTrue(boss.dust.enabled);
                boss.hero = null;
                boss.ApplyDamage(Strike(1, Vector2.right));
                var death = serialized.FindProperty("deathFrames");
                var body = boss.GetComponent<SpriteRenderer>();
                for (int i = 0; i < 16; i++)
                {
                    Assert.AreSame(death.GetArrayElementAtIndex(i).objectReferenceValue, body.sprite, $"Death frame {i}");
                    Step(boss, 1f / 12f);
                }
                Assert.AreSame(death.GetArrayElementAtIndex(15).objectReferenceValue, body.sprite);
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        [Test]
        public void FireshipCanRetryUntilImpactAndBreachSurvivesRespawn()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Era3_GoldenHorn.unity", OpenSceneMode.Single);
            try
            {
                var siege = Components<SiegeProgress>(scene).Single();
                var gate = siege.barricade;
                var latch = siege.mooringLock;
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                void Tick(float dt) => typeof(SiegeProgress).GetMethod("AdvanceFireship", flags)
                    .Invoke(siege, new object[] { dt });
                void Restore() => typeof(SiegeProgress).GetMethod("RestoreFireship", flags).Invoke(siege, null);

                Assert.AreEqual("FireshipBarricade", gate.name);
                Assert.AreEqual(LayerMask.NameToLayer("Ground"), gate.gameObject.layer);
                Assert.IsTrue(gate.isActiveAndEnabled && !gate.isTrigger && siege.ship.enabled);
                Assert.IsTrue(latch.IsShootableActive);
                Assert.IsTrue(latch.TriggerMechanism(MechanismTriggerKind.HeavyMelee, Vector2.zero, Vector2.right, null));
                Tick(.8f);
                Assert.Greater(siege.ship.transform.position.x, siege.mooring.x);
                Assert.IsTrue(gate.gameObject.activeSelf);
                Assert.IsFalse(latch.IsShootableActive);
                Restore();
                Assert.AreEqual(siege.mooring, siege.ship.transform.position);
                Assert.IsTrue(latch.OnShotByHeroArrow(Vector2.zero, Vector2.right, null));
                Tick(2f);
                Assert.IsFalse(gate.gameObject.activeSelf || siege.ship.enabled);
                Assert.IsTrue(siege.blast.enabled);
                Tick(1f);
                Assert.IsFalse(siege.blast.enabled);
                Restore();
                Assert.IsFalse(gate.gameObject.activeSelf || latch.IsShootableActive);
                Assert.IsEmpty(Components<HarborShuttle>(scene));
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        [TestCase("Era3_TheodosianWalls", "StageTheodosian_V2")]
        [TestCase("Era3_GoldenHorn", "StageGoldenHorn_V2")]
        public void FieldMechanismsUseNativeScaleAndCompleteArtSet(string stage, string folder)
        {
            string path = "Assets/Scenes/" + stage + ".unity";
            var dependencies = AssetDatabase.GetDependencies(path);
            Assert.IsFalse(dependencies.Any(p => p.Contains("E4_GroundSightline")));
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art/Era3/" + folder }))
            {
                string asset = AssetDatabase.GUIDToAssetPath(guid);
                if (!asset.Contains("_NormalMap")) CollectionAssert.Contains(dependencies, asset);
            }
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            try
            {
                var siege = Components<SiegeProgress>(scene).Single();
                Assert.AreEqual(2, siege.spans.Length);
                Assert.AreEqual(12, siege.raising.Length);
                Assert.AreEqual(siege.port ? 3 : 1, siege.chargeEffects.Length);
                if (!siege.port)
                {
                    Assert.AreEqual(8, siege.exitBeaconLitFrames.Length);
                    Assert.AreEqual(8, siege.dropLineFrames.Length);
                    Assert.AreEqual(8, siege.trenchDustFrames.Length);
                    Assert.AreEqual(12, siege.muzzleChargeFrames.Length);
                }
                foreach (var sprite in siege.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    Assert.AreEqual(Vector3.one, sprite.transform.localScale, sprite.name);
                    Assert.IsTrue(sprite.sharedMaterial.name is "MAT_QuantizedLitSprite" or "MAT_PixelUnlit", sprite.name);
                }
                if (siege.port)
                {
                    Assert.IsEmpty(Components<HarborShuttle>(scene));
                    Assert.IsTrue(siege.ship.enabled && siege.mooringLock.IsShootableActive && siege.barricade.enabled);
                    Assert.IsNotNull(new SerializedObject(siege.mooringLock).FindProperty("lantern").objectReferenceValue);
                    Assert.AreEqual(102f, siege.ship.transform.position.x);
                    Assert.AreEqual(105f, siege.mooringLock.transform.position.x);
                    Assert.AreEqual(122f, siege.barricade.transform.position.x);
                    Assert.IsFalse(Components<Transform>(scene).Any(t => t.name == "Horn_Drawbridge_Chain" ||
                        (t.position.x >= 88 && t.position.x <= 136 &&
                         (t.name is "Middle Jetty Overpass" or "HornV2_CargoShip_Deck" or "PROP_Horn_CraneTower_2Tier"
                             or "PROP_HornV2_CargoShip_HullLower" or "Harbor Culverin" || t.name.StartsWith("Horn_WarGalley_")))));
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }
    }
}

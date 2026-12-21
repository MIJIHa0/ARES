using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EpochOfWar.Tests.EditMode
{
    /// <summary>
    /// Gate 3 EditMode coverage for fervor, weapon scaling, checkpoint persistence,
    /// JSON-driven enemies, hero fervor skills, and Ares statue savepoints.
    /// </summary>
    [TestFixture]
    public sealed class Gate3CombatAndSaveTests
    {
        private const string TowerShieldId = "enm_e1_sel_tower_shield";
        private const string EliteImmortalId = "enm_e1_sel_elite_immortal";
        private const string TestStageId = "Era1_Thermopylae";
        private const string AresCheckpointId = "cp_ares_gate";

        private readonly List<GameObject> createdObjects = new List<GameObject>();
        private string tempDirectory;
        private string savePath;
        private float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            tempDirectory = Path.Combine(Path.GetTempPath(), "EpochOfWarGate3_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            savePath = Path.Combine(tempDirectory, "checkpoint.json");
        }

        [TearDown]
        public void TearDown()
        {
            GameDataLoader.PreviewInTests = false;
            for (int i = 0; i < createdObjects.Count; i++)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }

            createdObjects.Clear();

            var combatTimeType = typeof(HeroVitalsAndFervor).Assembly.GetType("EpochOfWar.Player.HeroCombatTime");
            combatTimeType?.GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);

            try
            {
                if (Directory.Exists(tempDirectory))
                    Directory.Delete(tempDirectory, true);
            }
            catch (IOException)
            {
                // Cleanup must not mask the assertion that failed; closed files are released by the OS.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above: never turn a cleanup problem into a secondary test failure.
            }

            Physics2D.SyncTransforms();
            Time.timeScale = previousTimeScale;
            tempDirectory = null;
            savePath = null;
        }

        // ---------------------------------------------------------------- FervorGauge

        [Test]
        public void FervorGauge_InitialStateMatchesLockedConfiguration()
        {
            var gauge = new FervorGauge(CreateFervorSystem());

            Assert.That(gauge.Points, Is.EqualTo(0));
            Assert.That(gauge.AvailableSegments, Is.EqualTo(0));
            Assert.That(gauge.MaxPoints, Is.EqualTo(100));
            Assert.That(gauge.PointsPerSegment, Is.EqualTo(25));
            Assert.That(gauge.MaxSegments, Is.EqualTo(4));
            Assert.That(gauge.Normalized, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(gauge.IsEnchantActive, Is.False);
        }

        [Test]
        public void FervorGauge_GainSourcesApplyLockedValuesClampAtMaxAndRaiseChanged()
        {
            var gauge = new FervorGauge(CreateFervorSystem());
            int changeCount = 0;
            int lastPoints = -1;
            int lastMaxPoints = -1;
            Action<int, int> handler = (points, maxPoints) =>
            {
                changeCount++;
                lastPoints = points;
                lastMaxPoints = maxPoints;
            };
            gauge.OnFervorChanged += handler;

            try
            {
                gauge.AddHurtFervor();
                Assert.That(gauge.Points, Is.EqualTo(12), "Hurt fervor must grant +12.");

                gauge.AddPerfectDodgeFervor();
                Assert.That(gauge.Points, Is.EqualTo(27), "Perfect dodge fervor must grant +15.");

                gauge.AddPerfectParryFervor();
                Assert.That(gauge.Points, Is.EqualTo(49), "Perfect parry fervor must grant +22.");

                gauge.AddPoints(51);
                Assert.That(gauge.Points, Is.EqualTo(100), "AddPoints must clamp at maxPoints.");
                Assert.That(lastPoints, Is.EqualTo(100));
                Assert.That(lastMaxPoints, Is.EqualTo(100));
                Assert.That(changeCount, Is.EqualTo(4));

                gauge.SetPoints(95);
                int beforeHurt = changeCount;
                gauge.AddHurtFervor();
                Assert.That(gauge.Points, Is.EqualTo(100), "AddHurtFervor must clamp at maxPoints.");
                Assert.That(changeCount, Is.EqualTo(beforeHurt + 1), "A clamped gain that changes points must raise OnFervorChanged.");

                gauge.SetPoints(95);
                int beforeDodge = changeCount;
                gauge.AddPerfectDodgeFervor();
                Assert.That(gauge.Points, Is.EqualTo(100), "AddPerfectDodgeFervor must clamp at maxPoints.");
                Assert.That(changeCount, Is.EqualTo(beforeDodge + 1));

                gauge.SetPoints(95);
                int beforeParry = changeCount;
                gauge.AddPerfectParryFervor();
                Assert.That(gauge.Points, Is.EqualTo(100), "AddPerfectParryFervor must clamp at maxPoints.");
                Assert.That(changeCount, Is.EqualTo(beforeParry + 1));

                gauge.SetPoints(95);
                int beforeAdd = changeCount;
                gauge.AddPoints(50);
                Assert.That(gauge.Points, Is.EqualTo(100), "AddPoints must not exceed maxPoints.");
                Assert.That(changeCount, Is.EqualTo(beforeAdd + 1));
            }
            finally
            {
                gauge.OnFervorChanged -= handler;
            }
        }

        [Test]
        public void FervorGauge_TrySpendSegmentsFailsWhenShortAndDeductsExactCost()
        {
            var gauge = new FervorGauge(CreateFervorSystem());
            gauge.SetPoints(75);

            Assert.That(gauge.AvailableSegments, Is.EqualTo(3));
            Assert.That(gauge.CanSpendSegments(3), Is.True);

            Assert.That(gauge.TrySpendSegments(4), Is.False, "Spending four segments with three available must fail.");
            Assert.That(gauge.Points, Is.EqualTo(75), "A failed spend must not alter fervor.");

            Assert.That(gauge.TrySpendSegments(2), Is.True);
            Assert.That(gauge.Points, Is.EqualTo(25), "Spending two segments must deduct exactly 50 points.");
            Assert.That(gauge.AvailableSegments, Is.EqualTo(1));

            Assert.That(gauge.TrySpendSegments(2), Is.False, "A second two-segment spend must fail.");
            Assert.That(gauge.Points, Is.EqualTo(25));

            Assert.That(gauge.TrySpendSegments(1), Is.True);
            Assert.That(gauge.Points, Is.EqualTo(0), "Spending the final segment must leave zero points.");
        }

        [Test]
        public void FervorGauge_EnchantSuppressesGainUntilReenabled()
        {
            var gauge = new FervorGauge(CreateFervorSystem());
            gauge.SetPoints(5);
            gauge.SetEnchantActive(true);

            Assert.That(gauge.IsEnchantActive, Is.True);
            gauge.AddPoints(10);
            gauge.AddHurtFervor();
            Assert.That(gauge.Points, Is.EqualTo(5), "Normal and hurt gain must be blocked while enchant is active.");

            gauge.SetEnchantActive(false);
            gauge.AddHurtFervor();
            Assert.That(gauge.Points, Is.EqualTo(17), "Hurt gain must resume after enchant ends.");
            gauge.AddPoints(10);
            Assert.That(gauge.Points, Is.EqualTo(27), "Normal gain must resume after enchant ends.");
        }

        // ---------------------------------------------------- WeaponUpgradeCalculator

        [Test]
        public void WeaponUpgradeCalculator_ScalesClampsAndReturnsLockedCosts()
        {
            var loader = GameDataLoader.LoadAll();
            var weapon = loader.GetWeapon("wep_e1_pilum");
            var rules = loader.Weapons.blacksmithRules;

            Assert.That(weapon, Is.Not.Null);
            Assert.That(rules, Is.Not.Null);
            Assert.That(WeaponUpgradeCalculator.ComputeScaledDamage(weapon, 0, rules),
                Is.EqualTo(weapon.baseDamage), "Level 0 must equal baseDamage.");

            int expectedLevelFive = Mathf.RoundToInt(weapon.baseDamage * (1f + 5f * rules.damageBonusPerLevelPct));
            int levelFive = WeaponUpgradeCalculator.ComputeScaledDamage(weapon, 5, rules);
            Assert.That(levelFive, Is.EqualTo(expectedLevelFive), "Level 5 must apply the +90% upgrade bonus.");
            Assert.That(levelFive, Is.EqualTo(30), "The pilum's 16 base damage at +90% must round to 30.");

            Assert.That(WeaponUpgradeCalculator.ComputeScaledDamage(weapon, 9, rules), Is.EqualTo(levelFive),
                "Levels above maxUpgradeLevel must clamp to the max-level damage.");

            int[] expectedCosts = { 60, 110, 180, 270, 390 };
            for (int level = 0; level < expectedCosts.Length; level++)
            {
                Assert.That(WeaponUpgradeCalculator.GetNextUpgradeCost(level, rules), Is.EqualTo(expectedCosts[level]),
                    $"Upgrade cost from level {level} must match the locked table.");
            }

            Assert.That(WeaponUpgradeCalculator.GetNextUpgradeCost(rules.maxUpgradeLevel, rules), Is.EqualTo(-1),
                "A max-level weapon must report no next upgrade.");
            Assert.That(WeaponUpgradeCalculator.GetNextUpgradeCost(rules.maxUpgradeLevel + 4, rules), Is.EqualTo(-1));
        }

        // ------------------------------------------------------ CheckpointSaveService

        [Test]
        public void CheckpointSaveService_SaveAndLoadRoundTripsEveryField()
        {
            var service = new CheckpointSaveService(savePath);
            var data = new CheckpointSaveData
            {
                stageId = TestStageId,
                lastCheckpointId = AresCheckpointId,
                respawnX = 12.5f,
                respawnY = -3.25f,
                litCheckpointIds = new[] { "cp_ares_ridge", AresCheckpointId },
                heroHp = 7,
                heroMaxHp = 10,
                fervorPoints = 63,
                gold = 240,
                meleeWeaponId = "wep_e1_pilum",
                meleeUpgradeLevel = 3,
                rangedWeaponId = "wep_e1_recurve_bow"
            };

            service.Save(data);
            Assert.That(File.Exists(savePath), Is.True);

            CheckpointSaveData loaded;
            Assert.That(service.TryLoad(out loaded), Is.True);
            Assert.That(loaded, Is.Not.Null);

            Assert.That(loaded.schemaVersion, Is.EqualTo(1));
            Assert.That(loaded.stageId, Is.EqualTo(TestStageId));
            Assert.That(loaded.lastCheckpointId, Is.EqualTo(AresCheckpointId));
            Assert.That(loaded.respawnX, Is.EqualTo(12.5f).Within(0.0001f));
            Assert.That(loaded.respawnY, Is.EqualTo(-3.25f).Within(0.0001f));
            CollectionAssert.AreEqual(data.litCheckpointIds, loaded.litCheckpointIds);
            Assert.That(loaded.heroHp, Is.EqualTo(7));
            Assert.That(loaded.heroMaxHp, Is.EqualTo(10));
            Assert.That(loaded.fervorPoints, Is.EqualTo(63));
            Assert.That(loaded.gold, Is.EqualTo(240));
            Assert.That(loaded.meleeWeaponId, Is.EqualTo("wep_e1_pilum"));
            Assert.That(loaded.meleeUpgradeLevel, Is.EqualTo(3));
            Assert.That(loaded.rangedWeaponId, Is.EqualTo("wep_e1_recurve_bow"));
            Assert.That(service.IsCheckpointLit(loaded, AresCheckpointId), Is.True);
        }

        [Test]
        public void CheckpointSaveService_MarkCheckpointLitDeduplicatesAcrossRepeatedSaves()
        {
            var service = new CheckpointSaveService(savePath);
            var data = new CheckpointSaveData { stageId = TestStageId, heroMaxHp = 10 };

            service.MarkCheckpointLit(data, "cp_a", TestStageId, new Vector2(1f, 2f));
            service.Save(data);

            CheckpointSaveData firstSave;
            Assert.That(service.TryLoad(out firstSave), Is.True);
            service.MarkCheckpointLit(firstSave, "cp_a", TestStageId, new Vector2(1f, 2f));
            service.MarkCheckpointLit(firstSave, "cp_b", TestStageId, new Vector2(3f, 4f));
            service.Save(firstSave);

            CheckpointSaveData secondSave;
            Assert.That(service.TryLoad(out secondSave), Is.True);
            CollectionAssert.AreEqual(new[] { "cp_a", "cp_b" }, secondSave.litCheckpointIds,
                "Repeated checkpoint marks and repeated saves must not duplicate lit IDs.");
            Assert.That(secondSave.lastCheckpointId, Is.EqualTo("cp_b"));
            Assert.That(secondSave.respawnX, Is.EqualTo(3f).Within(0.0001f));
            Assert.That(secondSave.respawnY, Is.EqualTo(4f).Within(0.0001f));
        }

        [Test]
        public void CheckpointSaveService_TryLoadReturnsFalseForMissingAndCorruptFiles()
        {
            var service = new CheckpointSaveService(savePath);
            CheckpointSaveData missing;
            Assert.That(service.TryLoad(out missing), Is.False, "A missing save file must return false.");
            Assert.That(missing, Is.Null);

            File.WriteAllText(savePath, "{ \"schemaVersion\": 1, \"stageId\": \"Era1_Thermopylae\"");

            bool corruptResult = true;
            CheckpointSaveData corrupt = null;
            Assert.DoesNotThrow(() => { corruptResult = service.TryLoad(out corrupt); },
                "Corrupted JSON must be handled without throwing.");
            Assert.That(corruptResult, Is.False);
            Assert.That(corrupt, Is.Null);
        }

        // ------------------------------------------------------- EnemyUnitController

        [Test]
        public void EnemyUnitController_InitializeLoadsLockedTowerShieldData()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(50f, 0f));

            Assert.That(enemy.EnemyId, Is.EqualTo(TowerShieldId));
            Assert.That(enemy.MaxHp, Is.EqualTo(60));
            Assert.That(enemy.AttackDamage, Is.EqualTo(1), "Gate 3 dev-phase damage lock requires attackDamage == 1.");
            Assert.That(enemy.CurrentHp, Is.EqualTo(60));
            Assert.That(enemy.CurrentPoise, Is.EqualTo(40));
            Assert.That(enemy.FacingRight, Is.True);
            Assert.That(enemy.IsAlive, Is.True);
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Idle));

            var enemyData = GameDataLoader.LoadAll().GetEnemy(TowerShieldId);
            Assert.That(enemyData, Is.Not.Null);
            Assert.That(enemyData.frontShielded, Is.True, "The tower shield enemy must be JSON-authored as front-shielded.");
        }

        [Test]
        public void EnemyUnitController_FrontalShieldMitigatesDamageAndChipsPoise()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(60f, 0f));
            int startingPoise = enemy.CurrentPoise;

            DamageResult result = enemy.ApplyDamage(CreatePayload(10, Vector2.left, poiseDamage: 4));

            Assert.That(result.Applied, Is.True);
            Assert.That(result.BlockedByShield, Is.True);
            Assert.That(result.GuardBroken, Is.False);
            Assert.That(result.DamageDealt, Is.EqualTo(5));
            Assert.That(enemy.CurrentHp, Is.EqualTo(55));
            Assert.That(enemy.CurrentPoise, Is.EqualTo(startingPoise - 2));
            Assert.That(enemy.IsAlive, Is.True);
        }

        [Test]
        public void EnemyUnitController_FrontalShieldCanStaggerAndCannotPreventLethalChip()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(65f, 0f));
            DamageResult stagger = enemy.ApplyDamage(CreatePayload(1, Vector2.left, enemy.CurrentPoise * 2));

            Assert.That(stagger.BlockedByShield, Is.True);
            Assert.That(stagger.DamageDealt, Is.EqualTo(1));
            Assert.That(stagger.Staggered, Is.True);
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Staggered));

            var lethalTarget = CreateEnemy(TowerShieldId, new Vector2(66f, 0f));
            lethalTarget.ApplyDamage(CreatePayload(lethalTarget.MaxHp - 1, Vector2.right));
            DamageResult lethal = lethalTarget.ApplyDamage(CreatePayload(1, Vector2.left));
            Assert.That(lethal.BlockedByShield, Is.True);
            Assert.That(lethal.DamageDealt, Is.EqualTo(1));
            Assert.That(lethal.Killed, Is.True);
            Assert.That(lethalTarget.IsAlive, Is.False);
        }

        [Test]
        public void EnemyUnitController_FlankHitFromBehindBypassesFrontShield()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(70f, 0f));
            Assert.That(enemy.FacingRight, Is.True);

            DamageResult result = enemy.ApplyDamage(CreatePayload(10, Vector2.right));

            Assert.That(result.Applied, Is.True);
            Assert.That(result.BlockedByShield, Is.False);
            Assert.That(result.GuardBroken, Is.True, "A hit from behind a front-shielded enemy must count as a guard break.");
            Assert.That(result.DamageDealt, Is.EqualTo(10));
            Assert.That(enemy.CurrentHp, Is.EqualTo(50));
        }

        [Test]
        public void EnemyUnitController_GuardBreakFrontalHitDealsFullDamage()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(80f, 0f));

            DamageResult result = enemy.ApplyDamage(CreatePayload(10, Vector2.left, poiseDamage: 0, guardBreak: true));

            Assert.That(result.Applied, Is.True);
            Assert.That(result.BlockedByShield, Is.False);
            Assert.That(result.GuardBroken, Is.True);
            Assert.That(result.DamageDealt, Is.EqualTo(10));
            Assert.That(enemy.CurrentHp, Is.EqualTo(50));
        }

        [Test]
        public void EnemyUnitController_PoiseBreakStaggers()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(90f, 0f));
            Assert.That(enemy.CurrentPoise, Is.EqualTo(40));

            DamageResult result = enemy.ApplyDamage(CreatePayload(1, Vector2.right, poiseDamage: 40));

            Assert.That(result.Applied, Is.True);
            Assert.That(result.Killed, Is.False);
            Assert.That(result.Staggered, Is.True);
            Assert.That(enemy.CurrentPoise, Is.EqualTo(0));
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Staggered));
            Assert.That(enemy.CurrentHp, Is.EqualTo(59));
        }

        [Test]
        public void EnemyUnitController_LethalDamageKillsAndReportsTowerShieldReward()
        {
            var enemy = CreateEnemy(TowerShieldId, new Vector2(100f, 0f));
            int killCount = 0;
            string killedId = null;
            bool killedIsElite = true;
            int goldReward = -1;
            Action<string, bool, int> handler = (enemyId, isElite, gold) =>
            {
                killCount++;
                killedId = enemyId;
                killedIsElite = isElite;
                goldReward = gold;
            };
            CombatEventBus.OnEnemyKilled += handler;

            try
            {
                DamageResult result = enemy.ApplyDamage(CreatePayload(60, Vector2.right));

                Assert.That(result.Killed, Is.True);
                Assert.That(result.DamageDealt, Is.EqualTo(60));
                Assert.That(enemy.IsAlive, Is.False);
                Assert.That(enemy.CurrentHp, Is.EqualTo(0));
                Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Dead));

                Assert.That(killCount, Is.EqualTo(1));
                Assert.That(killedId, Is.EqualTo(TowerShieldId));
                Assert.That(killedIsElite, Is.False);
                Assert.That(goldReward, Is.EqualTo(14));
            }
            finally
            {
                CombatEventBus.OnEnemyKilled -= handler;
            }
        }

        [Test]
        public void EnemyUnitController_EliteKillReportsEliteReward()
        {
            var enemy = CreateEnemy(EliteImmortalId, new Vector2(110f, 0f));
            Assert.That(enemy.MaxHp, Is.EqualTo(180));

            int killCount = 0;
            string killedId = null;
            bool killedIsElite = false;
            int goldReward = -1;
            Action<string, bool, int> handler = (enemyId, isElite, gold) =>
            {
                killCount++;
                killedId = enemyId;
                killedIsElite = isElite;
                goldReward = gold;
            };
            CombatEventBus.OnEnemyKilled += handler;

            try
            {
                DamageResult result = enemy.ApplyDamage(CreatePayload(999, Vector2.right));

                Assert.That(result.Killed, Is.True);
                Assert.That(enemy.IsAlive, Is.False);
                Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Dead));
                Assert.That(killCount, Is.EqualTo(1));
                Assert.That(killedId, Is.EqualTo(EliteImmortalId));
                Assert.That(killedIsElite, Is.True);
                Assert.That(goldReward, Is.EqualTo(55));
            }
            finally
            {
                CombatEventBus.OnEnemyKilled -= handler;
            }
        }

        // ---------------------------------------------------- HeroVitalsAndFervor

        [Test]
        public void HeroVitals_TakeDamageCostsOneHpGrantsHurtFervorAndRaisesEvent()
        {
            var hero = CreateHero(new Vector3(120f, 0f, 0f));
            int eventCount = 0;
            int remainingHp = -1;
            int reportedMaxHp = -1;
            Action<int, int> handler = (currentHp, maxHp) =>
            {
                eventCount++;
                remainingHp = currentHp;
                reportedMaxHp = maxHp;
            };
            CombatEventBus.OnHeroDamaged += handler;

            try
            {
                DamageResult result = hero.ApplyDamage(CreatePayload(1, Vector2.left));

                Assert.That(result.Applied, Is.True);
                Assert.That(result.DamageDealt, Is.EqualTo(1));
                Assert.That(hero.MaxHp, Is.EqualTo(10));
                Assert.That(hero.CurrentHp, Is.EqualTo(9));
                Assert.That(hero.Fervor.Points, Is.EqualTo(12), "Taking one hit must grant the locked +12 hurt fervor.");
                Assert.That(eventCount, Is.EqualTo(1));
                Assert.That(remainingHp, Is.EqualTo(9));
                Assert.That(reportedMaxHp, Is.EqualTo(10));
            }
            finally
            {
                CombatEventBus.OnHeroDamaged -= handler;
            }
        }

        [Test]
        public void HeroVitals_TryCastHealSpendsOneSegmentAndHitInterruptsChannel()
        {
            var hero = CreateHero(new Vector3(130f, 0f, 0f));
            hero.Fervor.SetPoints(25);

            int castCount = 0;
            string castId = null;
            int castCost = -1;
            Action<string, int> castHandler = (skillId, segments) =>
            {
                castCount++;
                castId = skillId;
                castCost = segments;
            };
            CombatEventBus.OnFervorSkillCast += castHandler;

            try
            {
                Assert.That(hero.TryCastHeal(), Is.True);
                Assert.That(hero.IsHealChannelActive, Is.True);
                Assert.That(hero.Fervor.Points, Is.EqualTo(0), "Heal must spend exactly one 25-point segment.");
                Assert.That(castCount, Is.EqualTo(1));
                Assert.That(castId, Is.EqualTo("skill_zhishang"));
                Assert.That(castCost, Is.EqualTo(1));

                DamageResult hit = hero.ApplyDamage(CreatePayload(1, Vector2.left));
                Assert.That(hit.Applied, Is.True);
                Assert.That(hero.IsHealChannelActive, Is.False,
                    "The heal channel is authored as interruptibleByHit and must stop when hit.");
                Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp - 1));
            }
            finally
            {
                CombatEventBus.OnFervorSkillCast -= castHandler;
            }
        }

        [Test]
        public void HeroVitals_TryCastWeaponEnchantSpendsTwoSegmentsAndBlocksGain()
        {
            var hero = CreateHero(new Vector3(140f, 0f, 0f));
            hero.Fervor.SetPoints(50);

            Assert.That(hero.TryCastWeaponEnchant(), Is.True);
            Assert.That(hero.Fervor.Points, Is.EqualTo(0), "Weapon enchant must spend exactly two 25-point segments.");
            Assert.That(hero.Fervor.IsEnchantActive, Is.True);
            Assert.That(hero.ActiveMeleeDamageMultiplier, Is.EqualTo(1.35f).Within(0.0001f));
            Assert.That(hero.ActiveAttackSpeedMultiplier, Is.EqualTo(1.18f).Within(0.0001f));

            hero.Fervor.AddPoints(10);
            hero.Fervor.AddHurtFervor();
            Assert.That(hero.Fervor.Points, Is.EqualTo(0),
                "Fervor gain must stay blocked while the enchant's disableGainDuringEnchant rule is active.");
        }

        [Test]
        public void HeroVitals_TryCastLinebreakerSpendsThreeSegmentsAndRaisesGuardBreakPayload()
        {
            var hero = CreateHero(new Vector3(150f, 0f, 0f));
            hero.Fervor.SetPoints(75);

            int triggerCount = 0;
            DamagePayload capturedPayload = default;
            bool capturedFacingRight = false;
            float capturedTravel = -1f;
            float capturedStrength = -1f;
            Action<Vector3, bool, DamagePayload, float, float> handler = (origin, facingRight, payload, travel, strength) =>
            {
                triggerCount++;
                capturedPayload = payload;
                capturedFacingRight = facingRight;
                capturedTravel = travel;
                capturedStrength = strength;
            };
            hero.OnLinebreakerTriggered += handler;

            try
            {
                Assert.That(hero.TryCastLinebreaker(), Is.True);
                Assert.That(hero.Fervor.Points, Is.EqualTo(0), "Linebreaker must spend exactly three 25-point segments.");
                Assert.That(triggerCount, Is.EqualTo(1));
                Assert.That(capturedPayload.GuardBreak, Is.True, "Linebreaker must emit a guard-breaking payload.");
                Assert.That(capturedFacingRight, Is.True);
                Assert.That(capturedTravel, Is.EqualTo(8f).Within(0.0001f), "128 px of travel must convert to 8 world units.");
                Assert.That(capturedStrength, Is.EqualTo(0.85f).Within(0.0001f));
            }
            finally
            {
                hero.OnLinebreakerTriggered -= handler;
            }
        }

        [Test]
        public void HeroVitals_TryCastAresEdictSpendsAllSegmentsKillsShieldedEnemyAndResetsTimeScale()
        {
            var hero = CreateHero(new Vector3(160f, 0f, 0f));
            hero.Fervor.SetPoints(100);
            // Face the shield toward the hero so only the edict's guard break can land the kill.
            var enemy = CreateEnemy(TowerShieldId, new Vector2(162f, 0f), facingRight: false);
            Physics2D.SyncTransforms();

            Assert.That(enemy.FacingRight, Is.False);

            int killCount = 0;
            string killedId = null;
            bool killedIsElite = true;
            Action<string, bool, int> killHandler = (enemyId, isElite, gold) =>
            {
                killCount++;
                killedId = enemyId;
                killedIsElite = isElite;
            };
            CombatEventBus.OnEnemyKilled += killHandler;

            try
            {
                Assert.That(hero.TryCastAresEdict(), Is.True);
                Assert.That(hero.Fervor.Points, Is.EqualTo(0), "Ares Edict must spend all four segments.");
                Assert.That(enemy.IsAlive, Is.False,
                    "The edict must deal guard-breaking lethal damage to a shielded enemy in front of the hero.");
                Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Dead));
                Assert.That(killCount, Is.EqualTo(1));
                Assert.That(killedId, Is.EqualTo(TowerShieldId));
                Assert.That(killedIsElite, Is.False);
            }
            finally
            {
                CombatEventBus.OnEnemyKilled -= killHandler;
            }

            // Unity EditMode skips OnDisable on SetActive(false) for non-ExecuteAlways components;
            // invoke the exact production OnDisable cleanup path to verify HeroCombatTime releases both slow & hitstop.
            hero.gameObject.SetActive(false);
            typeof(HeroVitalsAndFervor)
                .GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(hero, null);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.0001f),
                "Ares Edict must not leak Time.timeScale != 1 after its slow/hitstop owners are released.");
        }

        [Test]
        public void HeroVitals_KillImmediateRespawnsAtAnchorWithFullHp()
        {
            var hero = CreateHero(new Vector3(170f, 5f, 0f));
            var anchor = new Vector3(172f, -2f, 0f);
            hero.SetRespawnAnchor(AresCheckpointId, anchor);
            hero.transform.position = new Vector3(200f, 40f, 0f);

            int diedCount = 0;
            int respawnCount = 0;
            string respawnId = null;
            Vector3 respawnPosition = default;
            Action diedHandler = () => diedCount++;
            Action<string, Vector3> respawnHandler = (checkpointId, position) =>
            {
                respawnCount++;
                respawnId = checkpointId;
                respawnPosition = position;
            };
            CombatEventBus.OnHeroDied += diedHandler;
            CombatEventBus.OnHeroRespawned += respawnHandler;

            try
            {
                hero.KillImmediate();

                Assert.That(diedCount, Is.EqualTo(1), "KillImmediate must report hero death.");
                Assert.That(respawnCount, Is.EqualTo(1), "KillImmediate must respawn the hero immediately.");
                Assert.That(hero.IsAlive, Is.True);
                Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp), "Respawn must restore full HP.");
                Assert.That(hero.LastCheckpointId, Is.EqualTo(AresCheckpointId));
                Assert.That(hero.RespawnPosition, Is.EqualTo(anchor));
                Assert.That(hero.transform.position, Is.EqualTo(anchor));
                Assert.That(respawnId, Is.EqualTo(AresCheckpointId));
                Assert.That(respawnPosition, Is.EqualTo(anchor));
            }
            finally
            {
                CombatEventBus.OnHeroDied -= diedHandler;
                CombatEventBus.OnHeroRespawned -= respawnHandler;
            }
        }

        // ------------------------------------------------------- AresStatueSavepoint

        [Test]
        public void AresStatue_StartsUnlit()
        {
            var statue = CreateStatue(new Vector3(700f, 0f, 0f), AresCheckpointId,
                out GameObject fire, out Behaviour light);

            Assert.That(statue.IsLit, Is.False);
            Assert.That(fire.activeSelf, Is.False, "The brazier fire object must start inactive.");
            Assert.That(light.enabled, Is.False, "The brazier Light2D must start disabled.");
        }

        [Test]
        public void AresStatue_OutOfRangeActivationDoesNothing()
        {
            var hero = CreateHero(new Vector3(710f, 0f, 0f));
            var statue = CreateStatue(new Vector3(700f, 0f, 0f), AresCheckpointId,
                out GameObject fire, out Behaviour light);
            var service = new CheckpointSaveService(savePath);

            int litCount = 0;
            Action<string, Vector3> handler = (checkpointId, position) => litCount++;
            CombatEventBus.OnCheckpointLit += handler;

            try
            {
                Assert.That(statue.TryActivate(hero, service), Is.False);
                Assert.That(statue.IsLit, Is.False);
                Assert.That(fire.activeSelf, Is.False);
                Assert.That(light.enabled, Is.False);
                Assert.That(File.Exists(savePath), Is.False, "An out-of-range activation must not write a save.");
                Assert.That(litCount, Is.EqualTo(0));
            }
            finally
            {
                CombatEventBus.OnCheckpointLit -= handler;
            }
        }

        [Test]
        public void AresStatue_InRangeActivationLightsHealsAnchorsSavesAndRaisesEvent()
        {
            var hero = CreateHero(new Vector3(720f, 0f, 0f));
            var statue = CreateStatue(new Vector3(721.5f, 0f, 0f), AresCheckpointId,
                out GameObject fire, out Behaviour light);
            var service = new CheckpointSaveService(savePath);

            DamageResult wound = hero.ApplyDamage(CreatePayload(3, Vector2.left));
            Assert.That(wound.Applied, Is.True);
            Assert.That(hero.CurrentHp, Is.EqualTo(7));

            int litCount = 0;
            string litId = null;
            Vector3 litPosition = default;
            Action<string, Vector3> handler = (checkpointId, position) =>
            {
                litCount++;
                litId = checkpointId;
                litPosition = position;
            };
            CombatEventBus.OnCheckpointLit += handler;

            try
            {
                Assert.That(statue.TryActivate(hero, service), Is.True);

                Assert.That(statue.IsLit, Is.True);
                Assert.That(fire.activeSelf, Is.True, "Activation must switch on the brazier fire object.");
                Assert.That(light.enabled, Is.True, "Activation must switch on the brazier Light2D.");
                Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp), "Activation must heal the injured hero to full.");
                Assert.That(hero.LastCheckpointId, Is.EqualTo(statue.CheckpointId));
                Assert.That(hero.RespawnPosition, Is.EqualTo(statue.transform.position));

                Assert.That(litCount, Is.EqualTo(1));
                Assert.That(litId, Is.EqualTo(statue.CheckpointId));
                Assert.That(litPosition, Is.EqualTo(statue.transform.position));

                Assert.That(File.Exists(savePath), Is.True);
                CheckpointSaveData saved;
                Assert.That(service.TryLoad(out saved), Is.True);
                Assert.That(saved, Is.Not.Null);
                Assert.That(saved.stageId, Is.EqualTo(TestStageId));
                Assert.That(saved.lastCheckpointId, Is.EqualTo(statue.CheckpointId));
                CollectionAssert.Contains(saved.litCheckpointIds, statue.CheckpointId);
                Assert.That(saved.heroHp, Is.EqualTo(hero.MaxHp));
                Assert.That(saved.heroMaxHp, Is.EqualTo(hero.MaxHp));
                Assert.That(saved.respawnX, Is.EqualTo(statue.transform.position.x).Within(0.0001f));
                Assert.That(saved.respawnY, Is.EqualTo(statue.transform.position.y).Within(0.0001f));
            }
            finally
            {
                CombatEventBus.OnCheckpointLit -= handler;
            }
        }

        [TestCase(EliteImmortalId, 1)]
        [TestCase(EliteImmortalId, 2)]
        [TestCase("enm_e1_gaul_elite_chieftain", 1)]
        [TestCase("enm_e1_gaul_elite_chieftain", 2)]
        public void Elite_RotatesThroughGuardAndEveryPhaseMove(string enemyId, int phase)
        {
            EnemyCombatRules rules = GameDataLoader.LoadAll().Enemies.combatRules;
            var enemy = CreateEnemy(enemyId, new Vector2(410f, 0f));
            var hero = CreateHero(new Vector3(411f, 0f, 0f));
            hero.gameObject.layer = LayerMask.NameToLayer("Player");
            hero.gameObject.AddComponent<BoxCollider2D>();
            enemy.SetTarget(hero.transform);
            Physics2D.SyncTransforms();

            if (phase == 2)
                enemy.ApplyDamage(CreatePayload((enemy.MaxHp + 1) / 2, Vector2.right));
            Assert.That(enemy.ElitePhase, Is.EqualTo(phase));

            EnemyMoveId[] pattern = phase == 1
                ? new[] { EnemyMoveId.None, EnemyMoveId.ShieldBash, EnemyMoveId.SpearTripleThrust,
                    EnemyMoveId.None, EnemyMoveId.OverheadCleave }
                : new[] { EnemyMoveId.None, EnemyMoveId.ImperialSweep, EnemyMoveId.SpearTripleThrust,
                    EnemyMoveId.ShieldBash, EnemyMoveId.OverheadCleave };

            double now = Time.timeAsDouble + 1d;
            WaterShockwaveBus.Reset();
            try
            {
                foreach (EnemyMoveId move in pattern)
                {
                    InvokePrivate(enemy, "TickAi", now);
                    Assert.That(enemy.ActiveMove, Is.EqualTo(move));
                    Assert.That(enemy.IsGuarding, Is.EqualTo(move == EnemyMoveId.None));
                    Assert.That(enemy.AttackDamage, Is.EqualTo(1));

                    if (move != EnemyMoveId.None)
                    {
                        EnemyMoveRules timed = move switch
                        {
                            EnemyMoveId.ShieldBash => rules.shieldBash,
                            EnemyMoveId.SpearTripleThrust => rules.spearTripleThrust,
                            EnemyMoveId.OverheadCleave => rules.overheadCleave,
                            EnemyMoveId.ImperialSweep => rules.imperialSweep,
                            _ => throw new ArgumentOutOfRangeException(nameof(move))
                        };
                        int previousHp = hero.CurrentHp;
                        SetPrivateField(hero, "invulnerableUntil", double.NegativeInfinity);
                        InvokePrivate(enemy, "TickAi", now + timed.contactSeconds[0] - 0.001d);
                        Assert.That(hero.CurrentHp, Is.EqualTo(previousHp), move.ToString());

                        for (int i = 0; i < timed.contactSeconds.Length; i++)
                        {
                            // The move's own hit budget must hold even if invulnerability has expired.
                            SetPrivateField(hero, "invulnerableUntil", double.NegativeInfinity);
                            InvokePrivate(enemy, "TickAi", now + timed.contactSeconds[i] + 0.001d);
                            Assert.That(enemy.CurrentMoveFrame, Is.EqualTo(timed.contactFrames[i] - 1));
                            Assert.That(hero.CurrentHp, Is.EqualTo(previousHp - 1), move.ToString());
                        }

                        if (move == EnemyMoveId.OverheadCleave)
                        {
                            Assert.That(enemy.IsGuardOpen, Is.True);
                            Assert.That(WaterShockwaveBus.ActiveSlotCount, Is.EqualTo(1));
                        }
                    }

                    now += enemy.MoveDurationSeconds + 0.001d;
                    InvokePrivate(enemy, "TickAi", now);
                    now += 0.02d;
                }

                InvokePrivate(enemy, "TickAi", now);
                Assert.That(enemy.IsGuarding, Is.True, "The phase pattern must loop through guard again.");
            }
            finally
            {
                WaterShockwaveBus.Reset();
            }
        }

        [Test]
        public void Immortal_GuardBlockKeepsStanceAndStaggerCancelsPendingCleave()
        {
            EnemyCombatRules rules = GameDataLoader.LoadAll().Enemies.combatRules;
            var enemy = CreateEnemy(EliteImmortalId, new Vector2(450f, 0f));
            var hero = CreateHero(new Vector3(451f, 0f, 0f));
            hero.gameObject.layer = LayerMask.NameToLayer("Player");
            hero.gameObject.AddComponent<BoxCollider2D>();
            enemy.SetTarget(hero.transform);
            Physics2D.SyncTransforms();

            EnemyReactionId reaction = EnemyReactionId.None;
            enemy.OnReactionTriggered += value => reaction = value;
            double now = Time.timeAsDouble + 1d;
            InvokePrivate(enemy, "TickAi", now);
            Assert.That(enemy.IsGuardOpen, Is.False);
            Assert.That(enemy.ApplyDamage(CreatePayload(1, Vector2.left)).BlockedByShield, Is.True);
            Assert.That(reaction, Is.EqualTo(EnemyReactionId.ShieldBlock));
            Assert.That(enemy.IsGuarding, Is.True);

            now += rules.eliteGuardSeconds + 0.001d;
            InvokePrivate(enemy, "TickAi", now);
            now += 0.02d;
            InvokePrivate(enemy, "TickAi", now);
            Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.ShieldBash));
            Assert.That(enemy.IsGuardOpen, Is.False, "Shield bash protects its opening.");
            InvokePrivate(enemy, "TickAi", now + rules.shieldBash.contactSeconds[0] + 0.001d);
            Assert.That(enemy.IsGuardOpen, Is.True);

            foreach (float duration in new[] { rules.shieldBash.durationSeconds,
                rules.spearTripleThrust.durationSeconds, rules.eliteGuardSeconds })
            {
                now += duration + 0.001d;
                InvokePrivate(enemy, "TickAi", now);
                now += 0.02d;
                InvokePrivate(enemy, "TickAi", now);
            }

            Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.OverheadCleave));
            Assert.That(enemy.IsGuardOpen, Is.True);
            int hp = hero.CurrentHp;
            Assert.That(enemy.ApplyDamage(CreatePayload(1, Vector2.left, enemy.CurrentPoise)).Staggered, Is.True);
            Assert.That(enemy.CurrentState, Is.EqualTo(EnemyAiState.Staggered));
            Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.None));
            Assert.That(enemy.IsGuardOpen, Is.True);
            Assert.That(reaction, Is.EqualTo(EnemyReactionId.Stagger));
            Assert.That(enemy.ApplyDamage(CreatePayload(1, Vector2.left)).Applied, Is.True);

            SetPrivateField(hero, "invulnerableUntil", double.NegativeInfinity);
            InvokePrivate(enemy, "TickAi", now + rules.overheadCleave.contactSeconds[0] + 0.001d);
            Assert.That(hero.CurrentHp, Is.EqualTo(hp));
        }

        [Test]
        public void ImperialSweep_HitsAnEntrantOnceDuringItsActiveWindow()
        {
            EnemyCombatRules rules = GameDataLoader.LoadAll().Enemies.combatRules;
            var enemy = CreateEnemy(EliteImmortalId, new Vector2(470f, 0f));
            var hero = CreateHero(new Vector3(471f, 0f, 0f));
            hero.gameObject.layer = LayerMask.NameToLayer("Player");
            hero.gameObject.AddComponent<BoxCollider2D>();
            enemy.SetTarget(hero.transform);
            enemy.ApplyDamage(CreatePayload(enemy.MaxHp / 2, Vector2.right));
            Physics2D.SyncTransforms();

            double now = Time.timeAsDouble + 1d;
            InvokePrivate(enemy, "TickAi", now);
            now += rules.eliteGuardSeconds + 0.001d;
            InvokePrivate(enemy, "TickAi", now);
            now += 0.02d;
            InvokePrivate(enemy, "TickAi", now);
            Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.ImperialSweep));

            Vector3 inRange = hero.transform.position;
            hero.transform.position = inRange + Vector3.right * rules.imperialSweep.range;
            Physics2D.SyncTransforms();
            InvokePrivate(enemy, "TickAi", now + 0.57d);
            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp));

            hero.transform.position = inRange;
            Physics2D.SyncTransforms();
            InvokePrivate(enemy, "TickAi", now + 0.70d);
            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp - 1));

            SetPrivateField(hero, "invulnerableUntil", double.NegativeInfinity);
            InvokePrivate(enemy, "TickAi", now + 0.79d);
            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp - 1));
        }

        [TestCase("enm_e1_sel_fire_archer")]
        [TestCase("enm_e1_gaul_javelin")]
        public void RangedEnemy_ReleasesOnceAtTheAuthoritativeContactTick(string enemyId)
        {
            var enemy = CreateEnemy(enemyId, new Vector2(550f, 0f));
            GameObject target = CreateObject("Distant archer target");
            target.transform.position = new Vector3(559f, 0f, 0f);
            enemy.SetTarget(target.transform);
            var arrow = CreateObject("Pooled hostile arrow").AddComponent<HostileArrowProjectile>();
            SetPrivateField(enemy, "arrowPool", new[] { arrow });

            int releases = 0;
            enemy.OnHostileProjectileReleased += (origin, facingRight, damage) =>
            {
                Assert.That(origin.x, Is.GreaterThan(enemy.transform.position.x));
                Assert.That(facingRight, Is.True);
                Assert.That(damage, Is.EqualTo(1));
                releases++;
            };

            try
            {
                double now = Time.timeAsDouble + 1d;
                InvokePrivate(enemy, "TickAi", now);
                Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.RangedShot));

                InvokePrivate(enemy, "TickAi", now + 0.359d);
                Assert.That(releases, Is.EqualTo(0));
                Assert.That(enemy.CurrentMoveFrame, Is.EqualTo(4));

                InvokePrivate(enemy, "TickAi", now + 0.361d);
                Assert.That(releases, Is.EqualTo(1));
                Assert.That(enemy.CurrentMoveFrame, Is.EqualTo(5));
                Assert.That(arrow.IsActive, Is.True);

                InvokePrivate(enemy, "TickAi", now + 0.5d);
                Assert.That(releases, Is.EqualTo(1));
            }
            finally
            {
                // The test fixture owns this manually supplied pool object.
                SetPrivateField(enemy, "arrowPool", null);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HostileArrow_SweepsPastEnemiesAndStopsAtTheFirstPlayerOrWall(bool wallInPath)
        {
            var enemy = CreateEnemy("enm_e1_sel_phalanx", new Vector2(502f, 0f));
            var hero = CreateHero(new Vector3(505f, 0f, 0f));
            hero.gameObject.layer = LayerMask.NameToLayer("Player");
            hero.gameObject.AddComponent<BoxCollider2D>().isTrigger = true;
            if (wallInPath)
            {
                GameObject wall = CreateObject("Arrow test wall");
                wall.layer = LayerMask.NameToLayer("Ground");
                wall.transform.position = new Vector3(504f, 0f, 0f);
                wall.AddComponent<BoxCollider2D>();
            }

            var arrow = CreateObject("Test hostile arrow").AddComponent<HostileArrowProjectile>();
            HostileProjectileRules settings = GameDataLoader.LoadAll().Enemies.combatRules.hostileProjectile;
            const float step = 0.5f;
            arrow.Launch(new Vector3(500f, 0f, 0f),
                new Vector2(settings.speed, 0.5f * settings.gravity * step), null, settings);
            Physics2D.SyncTransforms();

            InvokePrivate(arrow, "StepFlight", step);
            InvokePrivate(arrow, "StepFlight", step);
            Assert.That(enemy.CurrentHp, Is.EqualTo(enemy.MaxHp));
            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp - (wallInPath ? 0 : 1)));
            Assert.That(arrow.transform.position.x, Is.LessThan(wallInPath ? 504f : 505f));
        }

        [Test]
        public void Hero_EquippingWeaponFamiliesChangesClipsAndDataAuthoredComboLength()
        {
            HeroVitalsAndFervor hero = CreateHero(new Vector3(600f, 0f, 0f));
            var library = hero.gameObject.AddComponent<HeroWeaponMovesetLibrary>();
            var driver = hero.gameObject.AddComponent<HeroAnimatorDriver>();
            var polearm = new WeaponAnimationSet { motionFamily = "Polearm", idleFrames = new Sprite[12],
                comboFrames = new Sprite[30] };
            var oneHand = new WeaponAnimationSet { motionFamily = "OneHand", idleFrames = new Sprite[12],
                comboFrames = new Sprite[24] };
            var heavy = new WeaponAnimationSet { motionFamily = "Heavy", idleFrames = new Sprite[12],
                comboFrames = new Sprite[24] };
            var bow = new WeaponAnimationSet { motionFamily = "BowCrossbow", rangedShotFrames = new Sprite[12] };
            var legacyJump = new Sprite[4];
            driver.jumpFrames = legacyJump;
            SetPrivateField(library, "animationSets", new[] { polearm, oneHand, heavy, bow });
            var combat = hero.gameObject.AddComponent<HeroCombatController>();
            InvokePrivate(hero.GetComponent<HeroMovementController>(), "Awake");
            InvokePrivate(combat, "Awake");

            Assert.That(driver.idleFrames, Is.SameAs(polearm.idleFrames));
            Assert.That(driver.combo30Frames, Is.SameAs(polearm.comboFrames));
            Assert.That(combat.ComboStepCount, Is.EqualTo(3));

            hero.EquippedMeleeWeaponId = "wep_e1_gladius";
            InvokePrivate(combat, "RefreshWeapon");
            Assert.That(driver.idleFrames, Is.SameAs(oneHand.idleFrames));
            Assert.That(driver.combo30Frames, Is.SameAs(oneHand.comboFrames));
            Assert.That(combat.ComboStepCount, Is.EqualTo(3));

            hero.EquippedMeleeWeaponId = "wep_e1_bronze_axe";
            InvokePrivate(combat, "RefreshWeapon");
            Assert.That(driver.idleFrames, Is.SameAs(heavy.idleFrames));
            Assert.That(driver.combo30Frames, Is.SameAs(heavy.comboFrames));
            Assert.That(combat.ComboStepCount, Is.EqualTo(2));
            Assert.That(driver.jumpFrames, Is.SameAs(legacyJump));
            Assert.That(driver.rangedShotFrames, Is.SameAs(bow.rangedShotFrames));

            SetPrivateField(combat, "requireFervorForVolley", false);
            combat.TriggerNavalVolley();
            Assert.That(driver.CurrentClip, Is.EqualTo(HeroAnimClip.RangedShot));
        }

        [TestCase("ENM_E1_Sel_Shield_ShieldBlock_12f_Sheet.png", 4, 3, 64, 64, 32, 4, 16)]
        [TestCase("ENM_E1_Sel_Spear_Attack_12f_Sheet.png", 4, 3, 96, 64, 40, 4, 16)]
        [TestCase("ENM_E1_Sel_Archer_Attack_12f_Sheet.png", 4, 3, 64, 64, 32, 4, 16)]
        [TestCase("ENM_E1_Sel_Skirmisher_Walk_12f_Sheet.png", 4, 3, 64, 64, 32, 4, 16)]
        [TestCase("ENM_E1_Sel_Elite_Immortal_Guard_12f_Sheet.png", 4, 3, 96, 80, 44, 4, 16)]
        [TestCase("ENM_E1_Sel_Elite_Immortal_OverheadCleave_16f_Sheet.png", 4, 4, 96, 80, 44, 4, 16)]
        [TestCase("CHAR_Hero_E1_OneHand_Run_12f_Sheet.png", 4, 3, 232, 144, 86, 8, 40)]
        [TestCase("CHAR_Hero_E1_Heavy_Run_12f_Sheet.png", 4, 3, 232, 144, 86, 8, 40)]
        [TestCase("CHAR_Hero_E1_Bow_RangedShot_12f_Sheet.png", 4, 3, 232, 144, 86, 8, 40)]
        [TestCase("CHAR_Hero_E1_OneHand_Combo24_Sheet.png", 6, 4, 208, 136, 76, 6, 40)]
        [TestCase("CHAR_Hero_E1_Heavy_Combo24_Sheet.png", 6, 4, 208, 136, 76, 6, 40)]
        public void Importer_ResolvesTheLockedSheetSpec(string name, int columns, int rows, int width, int height,
            int pivotX, int pivotY, int ppu)
        {
            Assert.That(PixelArtAssetPostprocessor.TryGetSheetSpec(name, out int actualColumns, out int actualRows,
                out int actualWidth, out int actualHeight, out Vector2 pivot, out float actualPpu), Is.True);
            Assert.That(actualColumns, Is.EqualTo(columns));
            Assert.That(actualRows, Is.EqualTo(rows));
            Assert.That(actualWidth, Is.EqualTo(width));
            Assert.That(actualHeight, Is.EqualTo(height));
            Assert.That(pivot.x, Is.EqualTo((float)pivotX / width).Within(0.00001f));
            Assert.That(pivot.y, Is.EqualTo((float)pivotY / height).Within(0.00001f));
            Assert.That(actualPpu, Is.EqualTo(ppu));
        }

        [Test]
        public void CombatDeath_UsesUnscaledDeadlineAndRestoresMovementAndHealth()
        {
            HeroVitalsAndFervor hero = CreateCombatHero(new Vector3(620f, 3f), out var combat, out var driver);
            var movement = hero.GetComponent<HeroMovementController>();
            Vector3 anchor = new Vector3(624f, 2f);
            hero.SetRespawnAnchor(AresCheckpointId, anchor);
            Time.timeScale = 0f;
            Assert.That(hero.ApplyDamage(CreatePayload(hero.MaxHp, Vector2.right)).Killed, Is.True);
            Assert.That(driver.CurrentClip, Is.EqualTo(HeroAnimClip.Death));
            Assert.That(movement.MovementLocked, Is.True);

            double deadline = GetPrivateField<double>(hero, "deathRespawnAt");
            Assert.That(deadline - Time.unscaledTimeAsDouble, Is.EqualTo(1.15d).Within(0.01d));
            InvokePrivate(hero, "TickUnscaled", deadline - 0.01d);
            Assert.That(hero.IsAlive, Is.False);
            InvokePrivate(hero, "TickUnscaled", deadline);

            Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp));
            Assert.That(movement.MovementLocked, Is.False);
            Assert.That(combat.CurrentState, Is.EqualTo(HeroCombatState.Idle));
            Assert.That(hero.transform.position, Is.EqualTo(anchor));
            Assert.That(hero.ApplyDamage(CreatePayload(1, Vector2.left)).Applied, Is.False);
        }

        [Test]
        public void SaveData_PreservesDeadHeroAndDistinguishesMissingArrowsFromZero()
        {
            var hero = CreateCombatHero(new Vector3(622f, 3f), out _, out var driver);
            var service = new CheckpointSaveService(savePath);
            File.WriteAllText(savePath, "{\"schemaVersion\":1,\"heroMaxHp\":10,\"heroHp\":0}");
            Assert.That(service.TryLoad(out CheckpointSaveData legacy), Is.True);
            hero.ApplySaveData(legacy);

            Assert.That(hero.CurrentArrows, Is.EqualTo(hero.MaxArrows));
            Assert.That(hero.IsAlive, Is.False);
            Assert.That(driver.CurrentClip, Is.EqualTo(HeroAnimClip.Death));
            InvokePrivate(hero, "TickUnscaled", Time.unscaledTimeAsDouble + 60d);
            Assert.That(hero.CurrentHp, Is.Zero);

            legacy.heroArrows = 0;
            legacy.heroHp = 8;
            hero.ApplySaveData(legacy);
            Assert.That(hero.CurrentArrows, Is.Zero);
            Assert.That(hero.CurrentHp, Is.EqualTo(8));
            Assert.That(hero.GetComponent<HeroMovementController>().MovementLocked, Is.False);
            Assert.That(hero.ExportSaveData(TestStageId, null).heroArrows, Is.Zero);
        }

        [Test]
        public void Bow_ReleasesAtAnimationFrameConsumesOnlyAmmoAndQuiverRefills()
        {
            var hero = CreateCombatHero(new Vector3(630f, 0f), out var combat, out var driver);
            driver.rangedShotFrames = new Sprite[12];
            hero.Fervor.SetPoints(25);
            int dryFire = 0;
            int releases = 0;
            hero.OnOutOfArrows += () => dryFire++;
            Action<GameObject, Vector3, float, WeaponData, Sprite[]> release = (source, position, sign, weapon, frames) =>
            {
                Assert.That(source, Is.SameAs(hero.gameObject));
                Assert.That(position.y, Is.EqualTo(1.55f).Within(0.001f));
                Assert.That(weapon.id, Is.EqualTo("wep_e1_recurve_bow"));
                releases++;
            };
            CombatEventBus.OnHeroArrowReleased += release;
            try
            {
                Assert.That(combat.TriggerBowShot(), Is.True);
                Assert.That(hero.CurrentArrows, Is.EqualTo(hero.MaxArrows - 1));
                Assert.That(hero.Fervor.Points, Is.EqualTo(25));
                Assert.That(driver.CurrentClip, Is.EqualTo(HeroAnimClip.RangedShot));
                Assert.That(releases, Is.Zero);
                driver.PlayClip(HeroAnimClip.RangedShot, false, 7);
                InvokePrivate(combat, "Update");
                Assert.That(releases, Is.EqualTo(1));
                InvokePrivate(combat, "ResetCombatState");
                while (hero.CurrentArrows > 0)
                    Assert.That(hero.TryConsumeArrow(), Is.True);
                Assert.That(combat.TriggerBowShot(), Is.False);
                Assert.That(dryFire, Is.EqualTo(1));
                Assert.That(releases, Is.EqualTo(1));

                var quiverObject = CreateObject("Quiver");
                quiverObject.transform.position = hero.transform.position + Vector3.right;
                var quiver = quiverObject.AddComponent<ArrowQuiverPickup>();
                Assert.That(quiver.TryRefill(hero), Is.True);
                Assert.That(hero.CurrentArrows, Is.EqualTo(hero.MaxArrows));
                Assert.That(quiver.IsAvailable, Is.False);
                quiver.Refresh();
                Assert.That(quiver.IsAvailable, Is.True);
            }
            finally
            {
                CombatEventBus.OnHeroArrowReleased -= release;
            }
        }

        [Test]
        public void NavalVolley_SpendsOneSegmentAndRetargetsEachDispatchedWave()
        {
            var hero = CreateCombatHero(new Vector3(660f, 0f), out var combat, out var driver);
            driver.callVolleyFrames = new Sprite[12];
            var stacked = CreateEnemy(TowerShieldId, new Vector2(663f, 6f));
            var farther = CreateEnemy(TowerShieldId, new Vector2(668f, 1f));
            CreateEnemy(TowerShieldId, new Vector2(658f, 0f));
            var requests = new List<NavalVolleyRequest>();
            NavalArcherVolleyBus.OnVolleyRequested += requests.Add;
            try
            {
                combat.TriggerNavalVolley();
                Assert.That(requests, Is.Empty);
                hero.Fervor.SetPoints(50);
                combat.TriggerNavalVolley();
                Assert.That(driver.CurrentClip, Is.EqualTo(HeroAnimClip.CallVolley));
                Assert.That(hero.Fervor.Points, Is.EqualTo(25));
                Assert.That(hero.CurrentArrows, Is.EqualTo(hero.MaxArrows));
                Assert.That(requests.Count, Is.EqualTo(1));
                Assert.That(combat.PendingVolleyWaves, Is.EqualTo(2));
                Assert.That(requests[0].HasExplicitTargetElevation, Is.True);
                Assert.That(requests[0].TargetGroundPos.y, Is.EqualTo(stacked.BodyBounds.min.y));

                stacked.ApplyDamage(CreatePayload(stacked.MaxHp, Vector2.right, guardBreak: true));
                double secondWave = GetPrivateField<double>(combat, "nextWaveAt");
                InvokePrivate(combat, "TickVolley", secondWave - 0.001d);
                Assert.That(requests.Count, Is.EqualTo(1));
                InvokePrivate(combat, "TickVolley", secondWave);
                Assert.That(requests.Count, Is.EqualTo(2));
                Assert.That(requests[1].TargetGroundPos.x, Is.EqualTo(farther.BodyBounds.center.x));
                Assert.That(requests[1].TargetGroundPos.y, Is.EqualTo(farther.BodyBounds.min.y));

                farther.ApplyDamage(CreatePayload(farther.MaxHp, Vector2.right, guardBreak: true));
                double thirdWave = GetPrivateField<double>(combat, "nextWaveAt");
                Assert.That(thirdWave - secondWave, Is.EqualTo(0.42d).Within(0.001d));
                InvokePrivate(combat, "TickVolley", thirdWave);
                Assert.That(requests.Count, Is.EqualTo(3));
                Assert.That(requests[2].HasExplicitTargetElevation, Is.False);
                Assert.That(combat.PendingVolleyWaves, Is.Zero);
            }
            finally
            {
                NavalArcherVolleyBus.OnVolleyRequested -= requests.Add;
            }
        }

        [Test]
        public void Trireme_QueuesOverlappingWavesAndFiresEveryArrow()
        {
            GameObject ship = CreateObject("Trireme wave test");
            ship.transform.position = new Vector3(675f, -3f);
            var crew = ship.AddComponent<TriremeArcherCrew>();
            InvokePrivate(crew, "Awake");
            var wave = new NavalVolleyRequest(new Vector2(675f, 0f), true, new Vector2(680f, 3f),
                5, null, "wep_e1_recurve_bow", true, true);
            var sounds = new List<CombatSound>();
            CombatEventBus.OnCombatSound += sounds.Add;
            try
            {
                for (int i = 0; i < 3; i++)
                    InvokePrivate(crew, "OnVolleyRequested", wave);

                Assert.That(sounds, Is.Empty);
                for (int i = 0; i < 3; i++)
                {
                    double start = GetPrivateField<double>(crew, "volleyStartedAt");
                    InvokePrivate(crew, "AdvanceVolley", start + 0.43d);
                    Assert.That(crew.ArrowsFiredCount, Is.EqualTo((i + 1) * 5));
                    Assert.That(sounds.Count, Is.EqualTo(i + 1));
                    Assert.That(sounds[i], Is.EqualTo(CombatSound.VolleyLaunch));
                }
                Assert.That(crew.IsFiringVolley, Is.False);
            }
            finally
            {
                CombatEventBus.OnCombatSound -= sounds.Add;
                InvokePrivate(crew, "OnDestroy");
            }
        }

        [Test]
        public void JumpSlashAndPlungeLandingRaiseSeparateCues()
        {
            CreateCombatHero(new Vector3(920f, 3f), out var combat, out var animator);
            animator.jumpAttackFrames = new Sprite[12];
            var sounds = new List<CombatSound>();
            CombatEventBus.OnCombatSound += sounds.Add;
            try
            {
                combat.TriggerJumpAttack();
                Assert.That(combat.CurrentState, Is.EqualTo(HeroCombatState.JumpAttack));
                Assert.That(sounds, Is.EqualTo(new[] { CombatSound.JumpSlash }));

                InvokePrivate(combat, "LandPlunge");
                Assert.That(combat.CurrentState, Is.EqualTo(HeroCombatState.PlungeRecover));
                Assert.That(sounds, Is.EqualTo(new[] { CombatSound.JumpSlash, CombatSound.PlungeLand }));
            }
            finally
            {
                CombatEventBus.OnCombatSound -= sounds.Add;
            }
        }

        [Test]
        public void Trireme_ExplicitTierOneTargetDoesNotProbeTierTwo()
        {
            const float x = 684f;
            for (int i = 0; i < 2; i++)
            {
                var deck = CreateObject("Volley deck " + i);
                deck.layer = LayerMask.NameToLayer("OneWayPlatform");
                deck.transform.position = new Vector3(x, 2.9f + i * 3f);
                deck.AddComponent<BoxCollider2D>().size = new Vector2(5f, 0.2f);
            }
            Physics2D.SyncTransforms();

            var crew = CreateObject("Volley elevation test").AddComponent<TriremeArcherCrew>();
            SetPrivateField(crew, "volley", new NavalVolleyRequest(new Vector2(x - 4f, 0f),
                true, new Vector2(x, 3.04f), 5, null, null, true, true));
            MethodInfo resolver = typeof(TriremeArcherCrew).GetMethod("ResolveTargetY", BindingFlags.Instance | BindingFlags.NonPublic);
            float targetY = (float)resolver.Invoke(crew, new object[] { x, 3.04f });
            Assert.That(targetY, Is.EqualTo(3f).Within(0.01f));
        }

        [Test]
        public void EnemyCorpse_KeepsSolidBodyUntilItSettlesOnGround()
        {
            GameObject ground = CreateObject("Corpse ground");
            ground.layer = LayerMask.NameToLayer("Ground");
            ground.transform.position = new Vector3(690f, -0.5f);
            ground.AddComponent<BoxCollider2D>().size = new Vector2(16f, 1f);

            GameObject go = CreateObject("Airborne enemy");
            go.layer = LayerMask.NameToLayer("Enemy");
            go.transform.position = new Vector3(690f, 4f);
            var body = go.AddComponent<Rigidbody2D>();
            var main = go.AddComponent<BoxCollider2D>();
            var hurtbox = go.AddComponent<CircleCollider2D>();
            hurtbox.isTrigger = true;
            var enemy = go.AddComponent<EnemyUnitController>();
            enemy.Initialize(TowerShieldId);
            Physics2D.SyncTransforms();

            Assert.That(enemy.ApplyDamage(CreatePayload(enemy.MaxHp, Vector2.right, guardBreak: true)).Killed, Is.True);
            Assert.That(body.simulated && main.enabled, Is.True);
            Assert.That(hurtbox.enabled, Is.False);
            Assert.That(body.velocity.x, Is.EqualTo(2.2f).Within(0.001f));
            double now = Time.timeAsDouble;
            InvokePrivate(enemy, "TickAi", now + 0.1d);
            Assert.That(body.simulated, Is.True);

            body.position = new Vector2(691f, 0.53f);
            go.transform.position = new Vector3(691f, 0.53f);
            body.velocity = Vector2.zero;
            Physics2D.SyncTransforms();
            InvokePrivate(enemy, "TickAi", now + 0.2d);
            Assert.That(body.simulated, Is.False);
            Assert.That(main.enabled, Is.False);
        }

        [Test]
        public void Archer_RangedRecoveryStartsTwoSecondCooldownAndLaunchesAtBowHeight()
        {
            var enemy = CreateEnemy("enm_e1_sel_fire_archer", new Vector2(710f, 5f));
            GameObject target = CreateObject("Archer target");
            target.transform.position = new Vector3(719f, 5f);
            enemy.SetTarget(target.transform);
            var arrow = CreateObject("Archer projectile").AddComponent<HostileArrowProjectile>();
            SetPrivateField(enemy, "arrowPool", new[] { arrow });
            Vector3 launch = Vector3.zero;
            enemy.OnHostileProjectileReleased += (position, _, _) => launch = position;
            var rules = GameDataLoader.LoadAll().Enemies.combatRules;
            try
            {
                double start = Time.timeAsDouble + 0.05d;
                InvokePrivate(enemy, "TickAi", start);
                InvokePrivate(enemy, "TickAi", start + rules.rangedShot.contactSeconds[0] + 0.001d);
                Assert.That(launch.y, Is.EqualTo(enemy.BodyBounds.min.y + 1.65f).Within(0.001f));
                Assert.That(launch.y, Is.GreaterThan(enemy.BodyBounds.center.y));
                Assert.That(launch.x, Is.EqualTo(enemy.BodyBounds.center.x + 0.65f).Within(0.001f));

                double finish = start + rules.rangedShot.durationSeconds + 0.001d;
                InvokePrivate(enemy, "TickAi", finish);
                InvokePrivate(enemy, "TickAi", finish + 1.99d);
                Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.None));
                InvokePrivate(enemy, "TickAi", finish + 2.01d);
                Assert.That(enemy.ActiveMove, Is.EqualTo(EnemyMoveId.RangedShot));
            }
            finally
            {
                SetPrivateField(enemy, "arrowPool", null);
            }
        }

        [TestCase("skill_zhishang")]
        [TestCase("skill_cuihuo")]
        [TestCase("skill_duanzhen")]
        [TestCase("skill_zhanyu")]
        public void FervorSkillVfxBridge_ReceivesEverySkillCast(string skillId)
        {
            var hero = CreateHero(new Vector3(740f, 0f));
            var feedback = hero.gameObject.AddComponent<CombatFeedbackDirector>();
            InvokePrivate(feedback, "Awake");
            var bridge = hero.gameObject.AddComponent<FervorSkillVfxBridge>();
            InvokePrivate(bridge, "Awake");
            InvokePrivate(bridge, "OnEnable");
            hero.Fervor.SetPoints(100);
            try
            {
                bool cast = skillId switch
                {
                    "skill_zhishang" => hero.TryCastHeal(),
                    "skill_cuihuo" => hero.TryCastWeaponEnchant(),
                    "skill_duanzhen" => hero.TryCastLinebreaker(),
                    _ => hero.TryCastAresEdict()
                };
                Assert.That(cast, Is.True);
                Assert.That(bridge.LastSkillId, Is.EqualTo(skillId));
                if (skillId == "skill_duanzhen")
                {
                    var wave = Object.FindAnyObjectByType<LinebreakerShockwave>();
                    Assert.That(wave, Is.Not.Null);
                    createdObjects.Add(wave.gameObject);
                }
                else
                {
                    Assert.That(hero.GetComponentsInChildren<SpriteRenderer>().Length, Is.GreaterThan(0));
                }
            }
            finally
            {
                InvokePrivate(bridge, "OnDisable");
            }
        }

        [Test]
        public void CombatHud_TracksEliteHealthAndShowsPhaseTwoAtHalfHealth()
        {
            var hero = CreateHero(new Vector3(760f, 0f));
            var hud = hero.gameObject.AddComponent<CombatHudController>();
            var elite = CreateEnemy(EliteImmortalId, new Vector2(779f, 2f));
            CreateEnemy(TowerShieldId, new Vector2(764f, 0f));
            hud.TrackEnemies();

            Assert.That(hud.TrackedElite, Is.SameAs(elite));
            Assert.That(hud.BossHealthRatio, Is.EqualTo(1f));
            Assert.That(hud.BossPhaseTwo, Is.False);
            elite.ApplyDamage(CreatePayload((elite.MaxHp + 1) / 2, Vector2.right, guardBreak: true));
            Assert.That(hud.BossHealthRatio, Is.AtMost(0.5f));
            Assert.That(hud.BossPhaseTwo, Is.True);
            elite.ApplyDamage(CreatePayload(elite.MaxHp, Vector2.right, guardBreak: true));
            Assert.That(hud.BossHealthRatio, Is.Zero);
            Assert.That(hud.BossPhaseTwo, Is.False);
        }

        [TestCase("Assets/Art/Era1/Hero/Native16/CHAR_Hero_E1_Common_Death_12f_Sheet.png", 4, 3, 96, 64, 36, 4)]
        [TestCase("Assets/Art/Era1/Hero/Native16/CHAR_Hero_E1_Polearm_Combo30_Sheet.png", 6, 5, 112, 72, 40, 4)]
        [TestCase("Assets/Art/Era1/Hero/Native16/CHAR_Hero_E1_Heavy_Combo24_Sheet.png", 6, 4, 112, 72, 40, 4)]
        [TestCase("VFX_HostileFireArrow_8f_Sheet.png", 4, 2, 28, 12, 14, 6)]
        [TestCase("VFX_Skill_AresEdict_16f_Sheet.png", 4, 4, 160, 128, 80, 12)]
        public void Importer_ResolvesNative16AndCombatVfx(string path, int cols, int rows, int width, int height,
            int pivotX, int pivotY) => Importer_ResolvesTheLockedSheetSpec(path, cols, rows, width, height, pivotX, pivotY, 16);

        [TestCase(1f)]
        [TestCase(-1f)]
        public void LongSpear_ThrustHitsAtChestAndAtThreePointSixUnits(float facing)
        {
            var hero = CreateCombatHero(new Vector3(800f, 0f), out var combat, out _);
            var chestCollider = hero.gameObject.AddComponent<BoxCollider2D>();
            chestCollider.offset = Vector2.up;
            InvokePrivate(combat, "Awake");
            var movement = hero.GetComponent<HeroMovementController>();
            InvokePrivate(movement, "Face", facing > 0f);
            Physics2D.SyncTransforms();
            Vector2 chest = chestCollider.bounds.center;
            var distantEnemy = CreateEnemy("enm_e1_sel_fire_archer", chest + Vector2.right * (3.6f * facing));
            distantEnemy.GetComponent<BoxCollider2D>().size = new Vector2(0.2f, 1f);
            Physics2D.SyncTransforms();

            var data = GameDataLoader.LoadAll();
            var pilum = data.GetWeapon("wep_e1_pilum");
            Assert.That(pilum.rangePx, Is.EqualTo(64));
            Assert.That(data.GetWeapon("wep_e2_halberd").rangePx, Is.GreaterThanOrEqualTo(pilum.rangePx));

            hero.EquippedMeleeWeaponId = "wep_e1_gladius";
            InvokePrivate(combat, "RefreshWeapon");
            InvokePrivate(combat, "StartCombo", 0);
            InvokePrivate(combat, "SweepMelee");
            Assert.That(distantEnemy.CurrentHp, Is.EqualTo(distantEnemy.MaxHp));
            combat.InterruptAttack();

            var closeEnemy = CreateEnemy("enm_e1_sel_fire_archer", chest + Vector2.right * (0.15f * facing));
            hero.EquippedMeleeWeaponId = pilum.id;
            InvokePrivate(combat, "RefreshWeapon");
            InvokePrivate(combat, "StartCombo", 0);
            Assert.That(movement.Body.velocity.x, Is.EqualTo(pilum.forwardImpulse * facing).Within(0.001f));
            Assert.That(pilum.forwardImpulse, Is.Positive);
            InvokePrivate(combat, "SweepMelee");

            Assert.That(closeEnemy.CurrentHp, Is.LessThan(closeEnemy.MaxHp));
            Assert.That(distantEnemy.CurrentHp, Is.LessThan(distantEnemy.MaxHp));
        }

        [TestCase("CHAR_Hero_E1_Polearm_Idle_12f_Sheet.png", 4, 3, 200, 120)]
        [TestCase("CHAR_Hero_E1_Common_Death_12f_Sheet.png", 4, 3, 200, 120)]
        [TestCase("CHAR_Hero_E1_Polearm_Combo30_Sheet.png", 6, 5, 248, 136)]
        [TestCase("CHAR_Hero_E1_OneHand_Combo24_Sheet.png", 6, 4, 248, 136)]
        [TestCase("CHAR_Hero_E1_Heavy_Combo24_Sheet.png", 6, 4, 248, 136)]
        public void Importer_ResolvesHiRes32Sheets(string file, int cols, int rows, int width, int height)
        {
            Importer_ResolvesTheLockedSheetSpec("Assets/Art/Era1/Hero/HiRes32/" + file, cols, rows, width, height, 72, 8, 32);
        }

        [Test]
        public void KingdomWater_ShaderHasNoRandomSparklesOrRain()
        {
            string shader = File.ReadAllText(Path.Combine(Application.dataPath, "Shaders", "KingdomMirrorWater2D.shader"));
            Assert.That(shader, Does.Not.Contain("sparkleLine"));
            Assert.That(shader, Does.Not.Contain("_RainIntensity"));
            Assert.That(shader, Does.Contain("_WaterShockwaves[8]"));
        }

        [Test]
        public void CombatAudio_ResolvesAndCachesEverySound()
        {
            foreach (CombatSound sound in Enum.GetValues(typeof(CombatSound)))
            {
                string stem = System.Text.RegularExpressions.Regex.Replace(sound.ToString(), "(?<!^)[A-Z]", "_$0")
                    .ToLowerInvariant();
                AudioClip recording = Resources.Load<AudioClip>("Audio/SFX/sfx_" + stem);
                AudioClip clip = ProceduralCombatAudio.GetClip(sound);
                Assert.That(clip, Is.Not.Null, sound.ToString());
                Assert.That(clip.samples, Is.Positive, sound.ToString());
                if (recording)
                    Assert.That(clip, Is.SameAs(recording), sound.ToString());
                Assert.That(ProceduralCombatAudio.GetClip(sound), Is.SameAs(clip), sound.ToString());
            }
        }

        private HeroVitalsAndFervor CreateCombatHero(Vector3 position, out HeroCombatController combat,
            out HeroAnimatorDriver driver)
        {
            var hero = CreateHero(position);
            combat = hero.gameObject.AddComponent<HeroCombatController>();
            driver = hero.GetComponent<HeroAnimatorDriver>();
            InvokePrivate(hero.GetComponent<HeroMovementController>(), "Awake");
            InvokePrivate(combat, "Awake");
            return hero;
        }

        private static T GetPrivateField<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);

        // ------------------------------------------------------------------ helpers

        private static FervorSystem CreateFervorSystem()
        {
            return new FervorSystem
            {
                segments = 4,
                pointsPerSegment = 25,
                maxPoints = 100,
                gainOnHurt = 12,
                gainOnPerfectDodge = 15,
                gainOnPerfectParry = 22,
                disableGainDuringEnchant = true
            };
        }

        private static DamagePayload CreatePayload(int amount, Vector2 direction, int poiseDamage = 0,
            bool guardBreak = false, bool isPlayerAttack = false, GameObject source = null)
        {
            return new DamagePayload(amount, poiseDamage, direction, 0f, guardBreak, 0, 0, source, isPlayerAttack);
        }

        private HeroVitalsAndFervor CreatePreviewHero()
        {
            GameDataLoader.PreviewInTests = true;
            var hero = CreateHero(Vector3.zero);
            Assert.AreEqual(100, hero.CurrentHp);
            Assert.AreEqual(8, hero.MaxArrows);
            return hero;
        }

        private static void AdvanceHitClock(HeroVitalsAndFervor hero, double elapsed)
        {
            double end = GetPrivateField<double>(hero, "invulnerableUntil");
            SetPrivateField(hero, "invulnerableUntil", end - elapsed);
        }

        private static DamageResult PreviewHit(HeroVitalsAndFervor hero, int amount, long id = 0) =>
            DamageRules.ApplyHostileDamage(hero, Vector2.left, 0, null, damage: amount, attackId: id);

        [Test]
        public void BalancePreview_DataProfilesStaySeparate()
        {
            var dev = GameDataLoader.LoadAll();
            Assert.AreEqual(10, dev.Stages.heroCombatRules.maxHp);
            Assert.AreEqual(1, DamageRules.CreateHostilePayload(Vector2.left, 3, null, damage: 22).Amount);
            GameDataLoader.PreviewInTests = true;
            var data = GameDataLoader.LoadAll();
            Assert.IsEmpty(data.ValidateInvariants());
            Assert.AreEqual(47, data.Enemies.enemies.Length);
            Assert.AreEqual(4, data.Bosses.bosses.Length);
            Assert.AreEqual(9, data.GetEnemy(TowerShieldId).attackDamage);
            Assert.AreEqual(1, dev.GetEnemy(TowerShieldId).attackDamage);
            Assert.AreEqual(18, data.GetBoss("boss_e1_hannibal").HeavyDamage);
            Assert.AreEqual(10, data.GetBoss("boss_e2_agincourt").hazardDamage);
            Assert.AreEqual(22, data.GetBoss("boss_e4_marshal_ney").SecondaryDamage);
            var p = DamageRules.CreateHostilePayload(Vector2.left, 3, null, 7, 4, true, 14);
            Assert.AreEqual(14, p.Amount);
            Assert.AreEqual(7, p.PoiseDamage);
            Assert.AreEqual(4, p.HitstopFrames);
            Assert.AreEqual(3f, p.KnockbackImpulse);
            Assert.IsTrue(p.GuardBreak);
        }

        [Test]
        public void BalancePreview_TenthHitIsLethal()
        {
            var hero = CreatePreviewHero();
            for (int hit = 1; hit <= 10; ++hit)
            {
                Assert.AreEqual(hit == 10, PreviewHit(hero, 10).Killed);
                Assert.AreEqual(100 - 10 * hit, hero.CurrentHp);
                AdvanceHitClock(hero, 1);
            }
        }

        [Test]
        public void BalancePreview_HitWindowAndDuplicateId()
        {
            var hero = CreatePreviewHero();
            long id = DamageRules.NewAttackId();
            Assert.IsTrue(PreviewHit(hero, 8, id).Applied);
            AdvanceHitClock(hero, 0.30);
            Assert.IsFalse(PreviewHit(hero, 14).Applied);
            AdvanceHitClock(hero, 0.45);
            Assert.IsFalse(PreviewHit(hero, 8, id).Applied);
            Assert.IsTrue(PreviewHit(hero, 14).Applied);
            AdvanceHitClock(hero, 1);
            Assert.IsTrue(PreviewHit(hero, 22).Applied);
            Assert.AreEqual(56, hero.CurrentHp);
        }

        [Test]
        public void BalancePreview_RespawnWindow()
        {
            var hero = CreatePreviewHero();
            hero.KillImmediate();
            AdvanceHitClock(hero, 1.4);
            Assert.IsFalse(PreviewHit(hero, 12).Applied);
            AdvanceHitClock(hero, 0.2);
            Assert.IsTrue(PreviewHit(hero, 12).Applied);
            Assert.AreEqual(88, hero.CurrentHp);
        }

        [Test]
        public void BalancePreview_MigratesSaveAndCapsHealing()
        {
            var hero = CreatePreviewHero();
            var save = new CheckpointSaveData { heroMaxHp = 10, heroHp = 6 };
            hero.ApplySaveData(save);
            Assert.AreEqual(100, hero.MaxHp);
            Assert.AreEqual(60, hero.CurrentHp);
            Assert.AreEqual(6, save.heroHp);
            hero.HealToFull();
            Assert.AreEqual(100, hero.CurrentHp);
        }

        [Test]
        public void BalancePreview_VowRoundsHalfUpAndProtectsForDuration()
        {
            var hero = CreatePreviewHero();
            SetPrivateField(hero, "phoenixVowEndsAt", Time.timeAsDouble + 4);
            Assert.AreEqual(7, PreviewHit(hero, 10).DamageDealt);
            AdvanceHitClock(hero, 1);
            Assert.AreEqual(13, PreviewHit(hero, 20).DamageDealt);
            Assert.AreEqual(1, DamageRules.ResolveDamage(1, 95));
        }

        private HeroVitalsAndFervor CreateHero(Vector3 position)
        {
            GameObject go = CreateObject("Test Hero");
            go.transform.position = position;
            HeroVitalsAndFervor hero = go.AddComponent<HeroVitalsAndFervor>();
            Assert.That(hero, Is.Not.Null);

            // Do not depend on AddComponent serialization defaults for the loadout.
            hero.EquippedMeleeWeaponId = "wep_e1_pilum";
            hero.EquippedRangedWeaponId = "wep_e1_recurve_bow";
            hero.MeleeUpgradeLevel = 0;
            return hero;
        }

        private EnemyUnitController CreateEnemy(string enemyId, Vector2 position, bool facingRight = true)
        {
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            Assert.That(enemyLayer, Is.GreaterThanOrEqualTo(0), "The Enemy layer must be configured.");

            GameObject go = CreateObject("Test Enemy " + enemyId);
            go.layer = enemyLayer;
            go.transform.position = position;

            var collider = go.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            collider.size = Vector2.one;

            // Initialize while inactive so Awake cannot re-apply the default enemy id first.
            go.SetActive(false);
            EnemyUnitController enemy = go.AddComponent<EnemyUnitController>();
            SetPrivateField(enemy, "facingRight", facingRight);
            enemy.Initialize(enemyId);
            go.SetActive(true);
            Physics2D.SyncTransforms();
            return enemy;
        }

        private AresStatueSavepoint CreateStatue(Vector3 position, string checkpointId,
            out GameObject fire, out Behaviour light)
        {
            GameObject statueGo = CreateObject("Test Ares Statue");
            statueGo.transform.position = position;
            AresStatueSavepoint statue = statueGo.AddComponent<AresStatueSavepoint>();

            fire = new GameObject("Brazier Fire");
            fire.transform.SetParent(statueGo.transform, false);
            fire.SetActive(true);

            GameObject lightGo = new GameObject("Brazier Light");
            lightGo.transform.SetParent(statueGo.transform, false);
            Type lightType = ResolveLight2DType();
            Assert.That(lightType, Is.Not.Null, "URP Light2D is required to exercise the Ares statue light.");
            Component lightComponent = lightGo.AddComponent(lightType);
            ConfigurePointLight(lightComponent);
            light = (Behaviour)lightComponent;
            light.enabled = true;

            SetPrivateField(statue, "brazierFireObject", fire);
            SetPrivateField(statue, "brazierPointLight", lightComponent);
            SetPrivateField(statue, "checkpointId", checkpointId);
            SetPrivateField(statue, "stageId", TestStageId);
            SetPrivateField(statue, "interactRadius", 2.6f);
            SetPrivateField(statue, "startLit", false);

            // Re-run Awake after wiring the serialized references so the unlit start state is deterministic.
            InvokePrivate(statue, "Awake");
            return statue;
        }

        private static Type ResolveLight2DType()
        {
            Type type = Type.GetType(
                "UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.2D.Runtime", false);
            if (type == null)
            {
                type = Type.GetType(
                    "UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime", false);
            }

            if (type != null)
                return type;

            foreach (Type candidate in UnityEditor.TypeCache.GetTypesDerivedFrom<Behaviour>())
            {
                if (candidate.FullName == "UnityEngine.Rendering.Universal.Light2D")
                    return candidate;
            }

            return null;
        }

        private static void ConfigurePointLight(Component light)
        {
            Type lightType = light.GetType();
            PropertyInfo lightTypeProperty = lightType.GetProperty("lightType",
                BindingFlags.Instance | BindingFlags.Public);
            if (lightTypeProperty != null && lightTypeProperty.CanWrite &&
                lightTypeProperty.PropertyType.IsEnum &&
                Array.IndexOf(Enum.GetNames(lightTypeProperty.PropertyType), "Point") >= 0)
            {
                lightTypeProperty.SetValue(light, Enum.Parse(lightTypeProperty.PropertyType, "Point"));
            }

            PropertyInfo intensityProperty = lightType.GetProperty("intensity",
                BindingFlags.Instance | BindingFlags.Public);
            if (intensityProperty != null && intensityProperty.CanWrite &&
                intensityProperty.PropertyType == typeof(float))
            {
                intensityProperty.SetValue(light, 1f);
            }
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private static void InvokePrivate(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"Missing private method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, args);
        }

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            createdObjects.Add(go);
            return go;
        }
    }
}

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

namespace EpochOfWar.Tests.EditMode
{
    public class CampaignTrialTests
    {
        private string path;
        private RunStateService run;
        private GameDataLoader data;
        [SetUp]
        public void Setup()
        {
            GameDataLoader.PreviewInTests = true;
            path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            data = GameDataLoader.LoadAll();
            run = new RunStateService(data, path);
            run.StartNewCampaign(300);
        }
        [TearDown]
        public void Cleanup()
        {
            GameDataLoader.PreviewInTests = false;
            if (File.Exists(path)) File.Delete(path);
        }

        [Test]
        public void TrialScalesLaterEncountersAndLimitsAmmo()
        {
            Assert.AreEqual(8, data.Stages.heroCombatRules.maxArrows);
            CollectionAssert.AreEqual(new[] {420, 800, 1100, 1450},
                data.Bosses.bosses.OrderBy(b => b.eraOrder).Select(b => b.maxHp));
            foreach (var e in data.Enemies.enemies.Concat(data.Trial.era4Enemies))
                Assert.GreaterOrEqual(e.maxHp, new[] {0, 85, 110, 135}[e.eraOrder - 1], e.id);
        }

        [TestCase(0,69)]
        [TestCase(5,82)]
        public void EdictUsesUnroundedDamage(int level, int expected)
        {
            var d = data.GetWeapon("wep_e3_zweihander").baseDamage *
                (1 + level * data.Weapons.blacksmithRules.damageBonusPerLevelPct) *
                data.GetFervorSkill("skill_zhanyu").damageMultiplierOfMelee;
            var hit = new DamagePayload(1,0,Vector2.zero,0,false,0,0,null,true,
                rawSkill:d,bossFraction:data.Trial.edict);
            Assert.AreEqual(expected,hit.AgainstBoss(680));
        }

        [TestCase(3)]
        [TestCase(4)]
        public void OldMapSavesUseCurrentLocationsWithoutRerolling(int era)
        {
            while (run.State.eraOrder < era) Assert.True(run.AdvanceToNextEra());
            run.SelectEraPreference(WorldMapNodeType.Merchant);
            run.State.currentTileIndex = 5;
            run.State.nodes[5].visited = true;
            run.State.gold = 147;
            run.PrepareBattleEntry(run.NextTrialStage(), 5, false);
            run.State.fieldBatch = 2;
            run.SetPendingBattleSuspended(true);
            var expected = JsonUtility.FromJson<RunStateData>(JsonUtility.ToJson(run.State));
            foreach (var node in run.State.nodes)
            {
                node.locationId = "old_repeated_location";
                node.mapX = .5f;
                node.mapY = .35f;
            }
            run.Save();
            expected.savedAtUtc = run.State.savedAtUtc;
            string before = File.ReadAllText(path);
            var loaded = new RunStateService(data, path);
            Assert.True(loaded.TryLoad());
            expected.savedAtUtc = loaded.State.savedAtUtc;
            Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(loaded.State));
            Assert.AreNotEqual(before, File.ReadAllText(path));
            loaded.Save();
            expected.savedAtUtc = loaded.State.savedAtUtc;
            Assert.True(loaded.TryLoad());
            expected.savedAtUtc = loaded.State.savedAtUtc;
            Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(loaded.State));
        }

        [TestCase("wep_e3_kilij")]
        [TestCase("wep_e3_zweihander")]
        [TestCase("wep_e4_cavalry_saber")]
        [TestCase("wep_e1_pilum")]
        public void BladeReachStartsAtBodyEdgeWithoutExtendingPolearms(string id)
        {
            var weapon=data.GetWeapon(id);
            float reach=weapon.rangePx/16f;
            float expected=reach+(id=="wep_e1_pilum"?0f:.4f);
            Assert.AreEqual(expected,HeroCombatController.EnemyReach(weapon.motionFamily,reach,.4f));
        }

        [TestCase(3,475)]
        [TestCase(4,552)]
        public void LateCampaignTwoStagesAndReload(int era,int expected)
        {
            while(run.State.eraOrder<era) Assert.True(run.AdvanceToNextEra());
            run.SelectEraPreference(WorldMapNodeType.Merchant);
            run.AdjustWarSmoke(20);
            Assert.AreEqual(8,run.State.warSmoke);
            Assert.True(run.State.finalPending);
            var first = run.NextTrialStage();
            int balance=run.State.gold;
            for (int i=0;i<2;i++)
            {
                string id=run.NextTrialStage();
                Assert.AreEqual(i==0, first==id);
                run.PrepareBattleEntry(id,0,false);
                run.RecordBattleVictory(run.TrialStageReward(id,false),false);
                Assert.AreEqual(0,run.RecordBattleVictory(400,false));
                run=new RunStateService(data,path);
                Assert.True(run.TryLoad());
            }
            Assert.IsNull(run.NextTrialStage());
            Assert.AreEqual(expected,run.State.gold-balance);
            Assert.AreEqual(0,run.State.currentTileIndex);
            Assert.AreEqual(8,run.State.warSmoke);
        }

        [Test]
        public void EraTwoBossShopCompletesBeforeEraThreeAndSurvivesReload()
        {
            Assert.True(run.AdvanceToNextEra());
            Assert.AreEqual(2, run.State.eraOrder);

            run.PrepareBattleEntry("Era2_Boss_Agincourt", run.State.nodes.Length - 1, isBoss: true);
            run.RecordBattleVictory(240, isBoss: true);
            Assert.True(run.State.awaitingPostBossChoice);
            Assert.False(run.State.era1Completed);

            run.CompletePostBossShopVisit();
            Assert.False(run.State.awaitingPostBossChoice);
            Assert.True(run.State.era1Completed);

            run = new RunStateService(data, path);
            Assert.True(run.TryLoad());
            Assert.AreEqual(2, run.State.eraOrder);
            Assert.True(run.State.era1Completed);

            Assert.True(run.AdvanceToNextEra());
            Assert.AreEqual(3, run.State.eraOrder);
            Assert.True(run.HasPlayableCombatScene("Era3_TheodosianWalls"));
            Assert.True(run.HasPlayableCombatScene("Era3_GoldenHorn"));
            Assert.AreEqual("Era3_Boss_StRomanus", run.ResolveSceneNameForStageId("Era3_Boss_StRomanus"));
            Assert.True(File.Exists("Assets/Scenes/Era3_Boss_StRomanus.unity"));
        }

        [Test]
        public void LegacyPendingBattleIsRestoredWithoutLosingCampaignProgress()
        {
            run.AdvanceToNextEra();
            run.AdvanceToNextEra();
            const string stage = "Era3_TheodosianWalls";
            run.PrepareBattleEntry(stage, 4, isBoss: false, bonusGold: 25);
            run.State.fieldInstance = string.Empty;
            int gold = run.State.gold;
            run.Save();

            var reloaded = new RunStateService(data, path);
            Assert.IsTrue(reloaded.TryLoad());
            Assert.AreEqual(3, reloaded.State.eraOrder);
            Assert.AreEqual(gold, reloaded.State.gold);
            Assert.AreEqual(stage, reloaded.State.pendingBattleStageId);
            Assert.AreEqual(25, reloaded.State.pendingBattleBonusGold);
            Assert.IsTrue(reloaded.FieldActive);
        }

        [Test]
        public void LegacySaveRestoresMissingFormsWithoutChargingOrDowngrading()
        {
            Assert.True(run.TryUpgradeWeapon("wep_e1_pilum", freeUpgrade: true));
            Assert.True(run.AdvanceToNextEra());
            Assert.True(run.AdvanceToNextEra());
            run.State.ownedWeaponIds = new[] { "wep_e1_pilum", "wep_e1_recurve_bow", "wep_e3_kilij" };
            run.State.equippedMeleeWeaponId = "wep_e1_pilum";
            run.State.equippedRangedWeaponId = "wep_e1_recurve_bow";
            Assert.True(run.TryUpgradeWeapon("wep_e1_pilum", freeUpgrade: true));
            int gold = run.State.gold;
            run.Save();

            var restored = new RunStateService(data, path);
            Assert.True(restored.TryLoad());
            Assert.AreEqual("wep_e3_partisan", restored.State.equippedMeleeWeaponId);
            Assert.AreEqual("wep_e3_arquebus", restored.State.equippedRangedWeaponId);
            Assert.AreEqual(2, restored.GetWeaponUpgradeLevel("wep_e3_partisan"));
            Assert.False(restored.TryBuyWeapon("wep_e3_partisan"));
            Assert.AreEqual(gold, restored.State.gold);
        }

        [Test]
        public void FourthEraBossVictoryCompletesCampaignAndSurvivesReload()
        {
            while (run.State.eraOrder < 4)
                Assert.IsTrue(run.AdvanceToNextEra());

            run.PrepareBattleEntry("Era4_Boss_Waterloo", run.State.nodes.Length - 1, isBoss: true);
            run.RecordBattleVictory(0, isBoss: true);

            var reloaded = new RunStateService(data, path);
            Assert.IsTrue(reloaded.TryLoad());
            Assert.IsTrue(reloaded.State.campaignFinished);
            Assert.IsFalse(reloaded.State.awaitingPostBossChoice);
            Assert.IsEmpty(reloaded.State.pendingBattleStageId);
            Assert.IsFalse(reloaded.AdvanceToNextEra());
        }

        [Test]
        public void LeavingABattlePreservesProgressAndRequiresExplicitResume()
        {
            run.AdvanceToNextEra();
            run.AdvanceToNextEra();
            run.PrepareBattleEntry("Era3_TheodosianWalls", 4, isBoss: false, bonusGold: 25);
            run.State.fieldBatch = 3;
            run.State.fieldFlags = 1;
            string instance = run.State.fieldInstance;
            run.SetPendingBattleSuspended(true);

            var reloaded = new RunStateService(data, path);
            Assert.IsTrue(reloaded.TryLoad());
            Assert.IsTrue(reloaded.State.pendingBattleSuspended);
            Assert.AreEqual(4, reloaded.State.pendingBattleNodeIndex);
            Assert.AreEqual(25, reloaded.State.pendingBattleBonusGold);
            Assert.AreEqual(3, reloaded.State.fieldBatch);
            Assert.IsTrue(reloaded.FieldHas(1));
            Assert.AreEqual(instance, reloaded.State.fieldInstance);

            reloaded.SetPendingBattleSuspended(false);
            Assert.IsFalse(reloaded.State.pendingBattleSuspended);
            Assert.AreEqual(instance, reloaded.State.fieldInstance);
        }

        [TestCase("Era3_TheodosianWalls")]
        [TestCase("Era3_GoldenHorn")]
        public void CommanderAppearsAtTheExitWithAnUnclearedWave(string stage)
        {
            run.AdvanceToNextEra();
            run.AdvanceToNextEra();
            run.PrepareBattleEntry(stage, 4, isBoss: false);
            RunStateService.SetActiveForTests(run);
            var scene = EditorSceneManager.OpenScene($"Assets/Scenes/{stage}.unity", OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var siege = roots.SelectMany(root => root.GetComponentsInChildren<SiegeProgress>(true)).Single();
                var hero = roots.SelectMany(root => root.GetComponentsInChildren<HeroVitalsAndFervor>(true)).Single();
                var commander = roots.SelectMany(root => root.GetComponentsInChildren<EnemyUnitController>(true))
                    .Single(enemy => enemy.IsElite);
                var position = commander.transform.position;

                const BindingFlags privateMethod = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(SiegeProgress).GetMethod("Start", privateMethod).Invoke(siege, null);
                Assert.IsFalse(commander.gameObject.activeSelf);
                Assert.AreEqual(0, run.State.fieldBatch);

                hero.transform.position = position - Vector3.right * 12f;
                typeof(SiegeProgress).GetMethod("Update", privateMethod).Invoke(siege, null);
                Assert.IsTrue(commander.gameObject.activeSelf);
                Assert.AreEqual(0, run.State.fieldBatch);

                foreach (var span in siege.spans)
                    span.RestoreLowered();
                commander.ApplyDamage(new DamagePayload(commander.MaxHp, 100, Vector2.right, 0f, true, 0, 0, hero.gameObject, true));
                Assert.IsTrue(run.State.fieldEliteDown);
                typeof(SiegeProgress).GetMethod("Update", privateMethod).Invoke(siege, null);
                Assert.GreaterOrEqual((float)typeof(SiegeProgress).GetField("victory", privateMethod).GetValue(siege), 0f);
                var firstWave = roots.SelectMany(root => root.GetComponentsInChildren<EnemyUnitController>(true))
                    .Where(enemy => !enemy.IsElite && enemy.gameObject.activeSelf && enemy.IsAlive).ToArray();
                Assert.AreEqual(data.Trial.waveSize, firstWave.Length);
                foreach (var enemy in firstWave)
                    enemy.ApplyDamage(new DamagePayload(enemy.MaxHp, 100, Vector2.right, 0f, true, 0, 0,
                        hero.gameObject, true));
                typeof(SiegeProgress).GetMethod("Update", privateMethod).Invoke(siege, null);
                Assert.AreEqual(data.Trial.waveSize, run.State.fieldBatch);
                Assert.IsTrue(roots.SelectMany(root => root.GetComponentsInChildren<EnemyUnitController>(true))
                    .Any(enemy => !enemy.IsElite && enemy.gameObject.activeSelf && enemy.IsAlive));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                RunStateService.SetActiveForTests(null);
            }
        }

        [Test]
        public void AttackWarningShowsTheSameWorldRangeThatCanDealDamage()
        {
            var attacker = new GameObject("Attacker");
            var texture = new Texture2D(16, 8);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 16, 8), new Vector2(0f, 0.5f), 16f);
            try
            {
                attacker.transform.localScale = new Vector3(2f, 1f, 1f);
                var warning = new AttackCue();
                warning.Show(attacker.transform, new[] { sprite }, 12f, 1f, 8f, 2f, left: true);
                attacker.transform.position += Vector3.right * 5f;
                warning.Tick();

                Bounds visual = attacker.GetComponentInChildren<SpriteRenderer>().bounds;
                Assert.AreEqual(8f, visual.min.x, 0.001f);
                Assert.AreEqual(16f, visual.max.x, 0.001f);
                Assert.IsTrue(warning.ContainsX(8f));
                Assert.IsTrue(warning.ContainsX(16f));
                Assert.IsFalse(warning.ContainsX(7.99f));
                Assert.IsFalse(warning.ContainsX(16.01f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(attacker);
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void RespawnCannotFarmTheSameSpawn()
        {
            Assert.True(run.ClaimSpawn("stage/pos1"));
            Assert.False(run.ClaimSpawn("stage/pos1"));
            Assert.AreEqual(3,run.ClaimMedallionHeal(10));
            run.Save();
            run=new RunStateService(data,path);
            Assert.True(run.TryLoad());
            Assert.False(run.ClaimSpawn("stage/pos1"));
            Assert.AreEqual(1,run.ClaimMedallionHeal(1));
        }

        [TestCase(1,90)]
        [TestCase(2,110)]
        public void ForgeCapsAtThree(int era,int compensation)
        {
            if(era==2) run.AdvanceToNextEra();
            var choice = new EventChoiceData { id="pray_forge", freeUpgradeMelee=true };
            int gold=run.State.gold;
            for(int i=0;i<4;i++) Assert.True(run.TryApplyEventChoice(choice,out _));
            Assert.AreEqual(3,run.GetWeaponUpgradeLevel(run.State.equippedMeleeWeaponId));
            Assert.AreEqual(gold+compensation,run.State.gold);
        }

        [Test]
        public void TrialConfiguration()
        {
            Assert.AreEqual(29,data.GetWeapon("wep_e2_warhammer").baseDamage);
            Assert.AreEqual(48,data.GetWeapon("wep_e3_partisan").rangePx);
            Assert.AreEqual(46,data.GetWeapon("wep_e4_bayonet_musket").rangePx);
            Assert.AreEqual(16,data.GetWeapon("wep_e3_zweihander").fervorGainPerHit);
            Assert.AreEqual(6,data.FervorSkills.fervorSystem.gainOnHurt);
            Assert.AreEqual(.25f,data.GetFervorSkill("skill_zhishang").healPercentMaxHp);
            Assert.AreEqual(9,data.GetFervorSkill("skill_cuihuo").durationSec);
            Assert.AreEqual(1.25f,data.GetFervorSkill("skill_cuihuo").meleeDamageMultiplier);
            Assert.IsTrue(data.Enemies.enemies.Where(e=>e.eraOrder==3).All(e=>e.goldFirstClear==(e.isElite?80:15)));
        }
    }
}

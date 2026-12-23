#nullable disable

using System;
using System.IO;
using System.Linq;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using EpochOfWar.WorldMap;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class Gate5WorldMapTests
    {
        private string tempSavePath;

        [TestCase(true, false, null, false, true)]
        [TestCase(false, false, null, false, false)]
        [TestCase(true, true, null, false, false)]
        [TestCase(true, false, "Era4_Boss_Waterloo", false, false)]
        [TestCase(true, false, null, true, false)]
        public void FirstLaunchRedirectIsLimitedToUnseenTitleLaunches(bool playing, bool started,
            string review, bool seen, bool redirect)
        {
            Assert.AreEqual("EpochOfWar.FirstLaunchTutorialSeen", WorldMapController.FirstLaunchTutorialKey);
            var method = typeof(WorldMapController).GetMethod("ShouldStartTutorial",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.AreEqual(redirect, method.Invoke(null, new object[] { playing, started, review, seen }));
        }

        [TestCase(1, "Era1_Boss_Cannae")]
        [TestCase(3, "Era3_Boss_StRomanus")]
        public void CheckpointSurvivesSuspensionButNotFreshEntryVictoryOrNewCampaign(int era, string stage)
        {
            bool preview = GameDataLoader.PreviewInTests;
            RunStateService run;
            try
            {
                GameDataLoader.PreviewInTests = era >= 3;
                run = new RunStateService(null, tempSavePath);
            }
            finally { GameDataLoader.PreviewInTests = preview; }
            RunStateService.SetActiveForTests(run);
            run.StartNewCampaign(23);
            for (int i = 1; i < era; i++)
                Assert.True(run.AdvanceToNextEra());
            run.PrepareBattleEntry(stage, 12, true);
            Assert.AreEqual(era >= 3, run.FieldActive);
            var checkpoint = new CheckpointSaveService();
            void SaveStatue() => checkpoint.Save(new CheckpointSaveData
            {
                stageId = stage, fieldInstance = run.State.fieldInstance, lastCheckpointId = "gate"
            });
            try
            {
                SaveStatue();
                run.SetPendingBattleSuspended(true);
                run.PrepareBattleEntry(stage, 12, true);
                Assert.True(checkpoint.TryLoad(out var saved));
                Assert.AreEqual(saved.fieldInstance, run.State.fieldInstance);
                run.PrepareBattleEntry(stage, 12, true);
                Assert.AreNotEqual(saved.fieldInstance, run.State.fieldInstance);
                Assert.False(checkpoint.TryLoad(out _));
                checkpoint = new CheckpointSaveService();
                SaveStatue();
                run.RecordBattleVictory(10, true);
                Assert.False(checkpoint.TryLoad(out _));
                run.PrepareBattleEntry(stage, 12, true);
                checkpoint = new CheckpointSaveService();
                SaveStatue();
                run.StartNewCampaign(24);
                Assert.False(checkpoint.TryLoad(out _));
            }
            finally { checkpoint.DeleteSave(); }
        }

        [SetUp]
        public void SetUp()
        {
            tempSavePath = Path.Combine(Path.GetTempPath(), $"eow_worldmap_test_{Guid.NewGuid():N}.json");
            LocalizationService.ReloadForTests();
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
        }

        [TearDown]
        public void TearDown()
        {
            RunStateService.SetActiveForTests(null);
            if (File.Exists(tempSavePath))
                File.Delete(tempSavePath);
        }

        [Test]
        public void TrackGenerator_EnforcesThresholdsAndThreeSegmentPreferencePity_AcrossAllPreferencesAndSeeds()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            EraData era1 = data.GetEra("era1_classical");
            CampaignRules rules = data.Eras.campaignRules;

            var prefs = new[] { WorldMapNodeType.Blacksmith, WorldMapNodeType.Merchant, WorldMapNodeType.Event };
            foreach (WorldMapNodeType pref in prefs)
            {
                for (int seed = 1; seed <= 100; seed++)
                {
                    WorldMapNodeState[] nodes = WorldMapTrackGenerator.GenerateEraTrack(era1, rules, pref, seed);
                    Assert.AreEqual(13, nodes.Length);
                    Assert.AreEqual(WorldMapNodeType.Start, nodes[0].nodeType);
                    Assert.AreEqual(WorldMapNodeType.Boss, nodes[12].nodeType);

                    int battles = nodes.Skip(1).Take(11).Count(n => n.nodeType == WorldMapNodeType.Battle);
                    int smiths = nodes.Skip(1).Take(11).Count(n => n.nodeType == WorldMapNodeType.Blacksmith);
                    int merchs = nodes.Skip(1).Take(11).Count(n => n.nodeType == WorldMapNodeType.Merchant);
                    int events = nodes.Skip(1).Take(11).Count(n => n.nodeType == WorldMapNodeType.Event);

                    Assert.That(battles, Is.InRange(rules.nodeThresholdsPerEra.Battle.min, rules.nodeThresholdsPerEra.Battle.max), $"seed={seed}, pref={pref}");
                    Assert.That(smiths, Is.InRange(rules.nodeThresholdsPerEra.Blacksmith.min, rules.nodeThresholdsPerEra.Blacksmith.max), $"seed={seed}, pref={pref}");
                    Assert.That(merchs, Is.InRange(rules.nodeThresholdsPerEra.Merchant.min, rules.nodeThresholdsPerEra.Merchant.max), $"seed={seed}, pref={pref}");
                    Assert.That(events, Is.InRange(rules.nodeThresholdsPerEra.Event.min, rules.nodeThresholdsPerEra.Event.max), $"seed={seed}, pref={pref}");

                    foreach (PreferencePitySegment seg in rules.preferencePitySegments)
                    {
                        int segCount = 0;
                        for (int i = seg.startTile; i <= seg.endTile; i++)
                            if (nodes[i].nodeType == pref) segCount++;
                        Assert.GreaterOrEqual(segCount, seg.guaranteedCount,
                            $"Preference {pref} missing in segment {seg.startTile}..{seg.endTile} for seed {seed}");
                    }
                }
            }
        }

        [Test]
        public void TrackGenerator_PlacesAuthenticClassicalGeography_AlesiaThermopylaeCannae()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            EraData era1 = data.GetEra("era1_classical");
            WorldMapNodeState[] nodes = WorldMapTrackGenerator.GenerateEraTrack(era1, data.Eras.campaignRules, WorldMapNodeType.Merchant, 216);

            Assert.AreEqual("loc_alesia", nodes[1].locationId);
            Assert.AreEqual(WorldMapNodeType.Battle, nodes[1].nodeType);
            Assert.AreEqual("Era1_Alesia", nodes[1].stageId);

            Assert.AreEqual("loc_thermopylae", nodes[4].locationId);
            Assert.AreEqual(WorldMapNodeType.Battle, nodes[4].nodeType);
            Assert.AreEqual("Era1_Thermopylae", nodes[4].stageId);

            Assert.AreEqual(WorldMapNodeType.Blacksmith, nodes[5].nodeType);

            Assert.AreEqual("loc_cannae", nodes[12].locationId);
            Assert.AreEqual(WorldMapNodeType.Boss, nodes[12].nodeType);
            Assert.AreEqual("Era1_Boss_Cannae", nodes[12].stageId);
            // Cannae must sit in Apulia, Italy (not Central Asia!)
            Assert.That(nodes[12].mapX, Is.InRange(0.50f, 0.53f));
            Assert.That(nodes[12].mapY, Is.InRange(0.40f, 0.45f));
        }

        [Test]
        public void TrackGenerator_Era3AndEra4KeepAllMapNodesSeparated()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            foreach (EraData era in new[] { data.GetEra("era3_renaissance"), data.GetEra("era4_industrial") })
            {
                WorldMapNodeState[] nodes = WorldMapTrackGenerator.GenerateEraTrack(
                    era, data.Eras.campaignRules, WorldMapNodeType.Blacksmith, 2026);

                Assert.AreEqual(13, nodes.Length, $"{era.id} must expose the full 13-node route.");
                Assert.AreEqual(era.bossStageId, nodes[12].stageId);
                Assert.AreEqual(era.mapLocations[12].id, nodes[12].locationId);

                for (int i = 0; i < nodes.Length; i++)
                for (int j = i + 1; j < nodes.Length; j++)
                {
                    float dx = (nodes[i].mapX - nodes[j].mapX) * 1920f * 1.48f;
                    float dy = (nodes[i].mapY - nodes[j].mapY) * 1080f * 1.48f;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    Assert.Greater(distance, 52f, $"{era.id} nodes {i} and {j} overlap on the map.");
                }
            }
        }

        [Test]
        public void SaveLoad_RefreshesEra3AndEra4MapLocationsWithoutResettingRunProgress()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            foreach (EraData era in new[] { data.GetEra("era3_renaissance"), data.GetEra("era4_industrial") })
            {
                var savedRun = new RunStateService(data, tempSavePath);
                savedRun.StartNewCampaign(seedOverride: 2026);
                savedRun.State.eraOrder = era.order;
                savedRun.State.nodes = WorldMapTrackGenerator.GenerateEraTrack(
                    era, data.Eras.campaignRules, WorldMapNodeType.Merchant, 2026);
                savedRun.State.currentTileIndex = 4;
                savedRun.State.gold = 417;
                savedRun.State.nodes[4].visited = true;

                for (int i = 0; i < savedRun.State.nodes.Length; i++)
                {
                    savedRun.State.nodes[i].locationId = era.order == 3 ? "legacy_era3_location" : "loc_lahaye";
                    savedRun.State.nodes[i].mapX = 0.48f;
                    savedRun.State.nodes[i].mapY = 0.30f;
                }
                savedRun.Save();

                var loadedRun = new RunStateService(data, tempSavePath);
                Assert.IsTrue(loadedRun.TryLoad(), $"Failed to load Era {era.order} save.");
                Assert.AreEqual(4, loadedRun.State.currentTileIndex);
                Assert.AreEqual(417, loadedRun.State.gold);
                Assert.IsTrue(loadedRun.State.nodes[4].visited);
                for (int i = 0; i < loadedRun.State.nodes.Length; i++)
                {
                    Assert.AreEqual(era.mapLocations[i].id, loadedRun.State.nodes[i].locationId);
                    Assert.AreEqual(era.mapLocations[i].mapX, loadedRun.State.nodes[i].mapX, 0.000001f);
                    Assert.AreEqual(era.mapLocations[i].mapY, loadedRun.State.nodes[i].mapY, 0.000001f);
                }
            }
        }

        [Test]
        public void DiceRoller_GuaranteesAtLeastOneBattleAndOneBlacksmith_Across1000SimulatedRuns()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var prefs = new[] { WorldMapNodeType.Blacksmith, WorldMapNodeType.Merchant, WorldMapNodeType.Event };
            int[] legalFaces = data.Eras.campaignRules.weightedDieFaces;

            for (int sim = 0; sim < 1000; sim++)
            {
                var run = new RunStateService(data, tempSavePath);
                run.StartNewCampaign(seedOverride: 1000 + sim);
                run.SelectEraPreference(prefs[sim % prefs.Length]);
                var rng = new System.Random(50000 + sim);

                int safety = 0;
                while (run.State.currentTileIndex < 12 && !run.IsWarSmokeFull && safety++ < 20)
                {
                    DiceRollOutcome outcome = run.ExecuteDiceRoll(rng);
                    Assert.Contains(outcome.FaceValue, legalFaces, $"Illegal die face {outcome.FaceValue}");
                    WorldMapNodeState landed = run.State.nodes[outcome.ToTile];
                    if (landed.nodeType == WorldMapNodeType.Battle)
                        run.RecordBattleVictory(50, isBoss: false);
                    else if (landed.nodeType == WorldMapNodeType.Blacksmith || landed.nodeType == WorldMapNodeType.Merchant)
                        run.ApplyNodeWarSmoke(landed.nodeType);
                    else if (landed.nodeType == WorldMapNodeType.Boss)
                        break;
                }

                Assert.GreaterOrEqual(run.State.visitedBattleCount, 1, $"Run {sim} skipped all Battle nodes!");
                Assert.GreaterOrEqual(run.State.visitedBlacksmithCount, 1, $"Run {sim} skipped all Blacksmith nodes!");
            }
        }

        [Test]
        public void Blacksmith_BuyUpgradeEquipAndDamageScalingMath()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var run = new RunStateService(data, tempSavePath);
            run.StartNewCampaign(seedOverride: 42);
            run.State.gold = 500;

            Assert.IsFalse(run.OwnsWeapon("wep_e1_bronze_axe"));
            Assert.IsTrue(run.TryBuyWeapon("wep_e1_bronze_axe"));
            Assert.IsTrue(run.OwnsWeapon("wep_e1_bronze_axe"));
            Assert.AreEqual("wep_e1_bronze_axe", run.State.equippedMeleeWeaponId);

            Assert.AreEqual(0, run.GetWeaponUpgradeLevel("wep_e1_bronze_axe"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_bronze_axe"));
            Assert.AreEqual(1, run.GetWeaponUpgradeLevel("wep_e1_bronze_axe"));

            WeaponData axe = data.GetWeapon("wep_e1_bronze_axe");
            int dmg0 = WeaponUpgradeCalculator.ComputeScaledDamage(axe, 0, data.Weapons.blacksmithRules);
            int dmg1 = WeaponUpgradeCalculator.ComputeScaledDamage(axe, 1, data.Weapons.blacksmithRules);
            Assert.Greater(dmg1, dmg0);
        }

        [Test]
        public void Merchant_ActiveItemsAndRelics_WorkInCombatAndRestoreSnapshotOnRespawn()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var run = new RunStateService(data, tempSavePath);
            run.StartNewCampaign(seedOverride: 77);
            run.State.gold = 800;
            RunStateService.SetActiveForTests(run);

            Assert.IsTrue(run.TryBuyActiveItem("item_war_salve"));
            Assert.IsTrue(run.TryBuyActiveItem("item_ares_draught"));
            // Both HUD active slots full -> 3rd distinct paid item refused cleanly
            Assert.IsFalse(run.TryBuyActiveItem("item_greek_fire_flask"));

            Assert.IsTrue(run.TryBuyRelic("relic_blood_whetstone"));
            Assert.IsTrue(run.TryBuyRelic("relic_wolf_brooch"));
            Assert.Greater(run.ComputeRelicMeleeDamageMultiplier(), 1.1f);
            Assert.Greater(run.ComputeRelicFervorGainMultiplier(), 1.15f);

            var heroGo = new GameObject("TestHero_Items", typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(HeroVitalsAndFervor));
            try
            {
                var vitals = heroGo.GetComponent<HeroVitalsAndFervor>();
                vitals.SyncFromActiveRun();
                run.SnapshotActiveItemCharges();

                // Damage hero then use Slot 0 (Legion Salve -> instant heal)
                vitals.ApplyDamage(new DamagePayload(4, 0, Vector2.left, 0f, false, 0, 0, null, false));
                int hpAfterHit = vitals.CurrentHp;
                Assert.IsTrue(vitals.TryUseActiveItemSlot(0));
                Assert.Greater(vitals.CurrentHp, hpAfterHit);
                Assert.AreEqual(1, run.State.activeItems[0].charges);

                // Use Slot 1 (Draught of Mars -> +2 Fervor segments)
                vitals.Fervor.Reset();
                Assert.IsTrue(vitals.TryUseActiveItemSlot(1));
                Assert.GreaterOrEqual(vitals.Fervor.AvailableSegments, 2);
                Assert.AreEqual(0, run.State.activeItems[1].charges);

                // Respawn at Ares Shrine restores snapshot charges!
                vitals.RespawnAtLastCheckpoint();
                Assert.AreEqual(2, run.State.activeItems[0].charges);
                Assert.AreEqual(1, run.State.activeItems[1].charges);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(heroGo);
            }
        }

        [Test]
        public void PostBossVictory_TriggersBlacksmithOrMerchantChoice_ThenCompletesEra1()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var run = new RunStateService(data, tempSavePath);
            run.StartNewCampaign(seedOverride: 99);
            run.SelectEraPreference(WorldMapNodeType.Blacksmith);
            run.PrepareBattleEntry("Era1_Boss_Cannae", 12, isBoss: true);

            int goldBefore = run.State.gold;
            int spoils = run.RecordBattleVictory(250, isBoss: true);
            Assert.AreEqual(250, spoils);
            Assert.AreEqual(goldBefore + 250, run.State.gold);
            Assert.IsTrue(run.State.awaitingPostBossChoice);
            Assert.IsFalse(run.State.era1Completed);

            run.CompletePostBossShopVisit();
            Assert.IsFalse(run.State.awaitingPostBossChoice);
            Assert.IsTrue(run.State.postBossChoiceCompleted);
            Assert.IsTrue(run.State.era1Completed);
        }

        [Test]
        public void Localization_CoversAllWorldMapKeysAndUsesClassicalEraName()
        {
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            string era1Zh = LocalizationService.Get("worldmap.era.1.title");
            Assert.AreEqual("第一时代 · 古典时代", era1Zh);
            Assert.IsFalse(era1Zh.Contains("古典罗马"), "Era 1 title must be 古典时代, not 古典罗马.");

            LocalizationService.SetLanguage(GameLanguage.En, persist: false);
            string era1En = LocalizationService.Get("worldmap.era.1.title");
            Assert.AreEqual("ERA I · CLASSICAL ERA", era1En);

            string[] requiredKeys =
            {
                "worldmap.war_smoke.label", "worldmap.pref.title", "worldmap.blacksmith.title",
                "worldmap.merchant.title", "worldmap.loadout.title", "boss.victory.choose_blacksmith",
                "boss.victory.choose_merchant", "era1.complete.title",
                "loc.loc_alesia.name", "loc.loc_thermopylae.name", "loc.loc_cannae.name",
                "item.item_war_salve.name", "item.item_greek_fire_flask.name",
                "item.item_ares_draught.name", "item.item_iron_smoke_pot.name",
                "relic.relic_wolf_brooch.name", "relic.relic_phoenix_vow.name",
                "event.evt_e1_arab_caravan.title", "event.evt_e1_ruined_shrine.title", "event.evt_e1_gaul_deserter.title"
            };
            foreach (string key in requiredKeys)
            {
                Assert.IsTrue(LocalizationService.HasKey(key), $"Missing localization key: {key}");
                LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
                Assert.AreNotEqual(key, LocalizationService.Get(key));
                LocalizationService.SetLanguage(GameLanguage.En, persist: false);
                Assert.AreNotEqual(key, LocalizationService.Get(key));
            }
        }

        [Test]
        public void WorldMapScene_AndBuildSettings_AreWiredCleanly()
        {
            Assert.IsTrue(File.Exists(WorldMapSceneBuilderUtility.WorldMapScenePath), "WorldMap_Main.unity must exist.");
            Assert.Greater(EditorBuildSettings.scenes.Length, 0);
            Assert.AreEqual(WorldMapSceneBuilderUtility.WorldMapScenePath, EditorBuildSettings.scenes[0].path);

            var scene = EditorSceneManager.OpenScene(WorldMapSceneBuilderUtility.WorldMapScenePath, OpenSceneMode.Single);
            var controller = UnityEngine.Object.FindAnyObjectByType<WorldMapController>();
            Assert.IsNotNull(controller, "WorldMap_Main must contain WorldMapController.");

            var so = new SerializedObject(controller);
            Assert.IsNotNull(so.FindProperty("parchmentBaseMap").objectReferenceValue, "parchmentBaseMap missing.");
            Assert.AreEqual(14, so.FindProperty("boneDieFrames").arraySize, "boneDieFrames must have 14 frames (6 rest + 8 tumble).");
            Assert.IsNotNull(so.FindProperty("heroPawnSprite").objectReferenceValue, "heroPawnSprite missing.");
            Assert.IsNotNull(so.FindProperty("romanStandardSprite").objectReferenceValue, "romanStandardSprite missing.");
            Assert.AreEqual(6, so.FindProperty("nodeMedallions").arraySize, "nodeMedallions must have 6 sprites.");
            Assert.IsNotNull(so.FindProperty("bossWaxSealSprite").objectReferenceValue, "bossWaxSealSprite missing.");
            Assert.AreEqual(4, so.FindProperty("prefWaxSeals").arraySize, "prefWaxSeals must have 4 sprites.");
            Assert.AreEqual(10, so.FindProperty("itemAndRelicIcons").arraySize, "itemAndRelicIcons must have 10 sprites.");
            Assert.IsNotNull(so.FindProperty("warSmokeFrameSprite").objectReferenceValue, "warSmokeFrameSprite missing.");
            Assert.IsNotNull(so.FindProperty("warSmokeFillSprite").objectReferenceValue, "warSmokeFillSprite missing.");
            Assert.IsNotNull(so.FindProperty("heroPawnEra2Sprite").objectReferenceValue, "heroPawnEra2Sprite missing.");
            Assert.IsNotNull(so.FindProperty("medievalStandardSprite").objectReferenceValue, "medievalStandardSprite missing.");
            Assert.IsNotNull(so.FindProperty("bossWaxSealEra2Sprite").objectReferenceValue, "bossWaxSealEra2Sprite missing.");
            Assert.IsNotNull(so.FindProperty("iconGoldCoin").objectReferenceValue, "iconGoldCoin missing.");
            Assert.IsNotNull(so.FindProperty("iconPilum").objectReferenceValue, "iconPilum missing.");
            Assert.IsNotNull(so.FindProperty("iconGladius").objectReferenceValue, "iconGladius missing.");
            Assert.IsNotNull(so.FindProperty("iconLabrys").objectReferenceValue, "iconLabrys missing.");
            Assert.IsNotNull(so.FindProperty("iconBow").objectReferenceValue, "iconBow missing.");
            Assert.IsNotNull(so.FindProperty("iconLongsword").objectReferenceValue, "iconLongsword missing.");
            Assert.IsNotNull(so.FindProperty("iconHalberd").objectReferenceValue, "iconHalberd missing.");
            Assert.IsNotNull(so.FindProperty("iconWarhammer").objectReferenceValue, "iconWarhammer missing.");
            Assert.IsNotNull(so.FindProperty("iconArbalest").objectReferenceValue, "iconArbalest missing.");
            Assert.IsNotNull(so.FindProperty("titlePlaqueSprite").objectReferenceValue, "titlePlaqueSprite missing.");
            Assert.IsNotNull(so.FindProperty("verticalParchmentSprite").objectReferenceValue, "verticalParchmentSprite missing.");
            Assert.IsNotNull(so.FindProperty("slotCardSprite").objectReferenceValue, "slotCardSprite missing.");
            Assert.IsNotNull(so.FindProperty("btnCrimsonSprite").objectReferenceValue, "btnCrimsonSprite missing.");
            Assert.IsNotNull(so.FindProperty("btnBronzeSprite").objectReferenceValue, "btnBronzeSprite missing.");
            Assert.IsNotNull(so.FindProperty("tooltipFrameSprite").objectReferenceValue, "tooltipFrameSprite missing.");
        }

        [Test]
        public void CrossEraWeapons_InheritPreviousEraSameFamilyUpgrades_AndLaurelRelicHasNoParryCopy()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var run = new RunStateService(data, tempSavePath);
            run.StartNewCampaign(seedOverride: 512);
            run.State.gold = 3000;

            // Upgrade all 4 Era 1 families: OneHand (+2), Polearm (+3), Heavy (+1), Ranged (+2)
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_gladius"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_gladius"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_pilum"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_pilum"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_pilum"));
            Assert.IsTrue(run.TryBuyWeapon("wep_e1_bronze_axe"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_bronze_axe"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_recurve_bow"));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e1_recurve_bow"));

            int goldBefore = run.State.gold;
            Assert.IsTrue(run.AdvanceToNextEra());
            Assert.AreEqual(2, run.GetWeaponUpgradeLevel("wep_e2_longsword"));

            Assert.AreEqual(goldBefore, run.State.gold);
            Assert.AreEqual("wep_e2_warhammer", run.State.equippedMeleeWeaponId);
            Assert.AreEqual("wep_e2_arbalest", run.State.equippedRangedWeaponId);
            Assert.AreEqual(3, run.GetInheritedFamilyUpgradeLevel("wep_e2_halberd"));
            Assert.IsTrue(run.OwnsWeapon("wep_e2_halberd"));
            Assert.AreEqual(3, run.GetWeaponUpgradeLevel("wep_e2_halberd"));

            Assert.IsTrue(run.OwnsWeapon("wep_e2_warhammer"));
            Assert.AreEqual(1, run.GetWeaponUpgradeLevel("wep_e2_warhammer"));

            Assert.IsTrue(run.OwnsWeapon("wep_e2_arbalest"));
            Assert.AreEqual(2, run.GetWeaponUpgradeLevel("wep_e2_arbalest"));

            // Verify Scorched Iron Laurel no longer references non-existent Parry
            PassiveRelicData laurel = run.GetRelicData("relic_iron_laurel");
            Assert.IsNotNull(laurel);
            Assert.AreEqual("OnDashOrPlunge", laurel.hook);
            Assert.IsFalse(laurel.descriptionZh.Contains("弹反"));
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            Assert.IsFalse(LocalizationService.Get("relic.relic_iron_laurel.desc").Contains("弹反"));
            LocalizationService.SetLanguage(GameLanguage.En, persist: false);
            Assert.IsFalse(LocalizationService.Get("relic.relic_iron_laurel.desc").ToLowerInvariant().Contains("parry"));
        }

        [Test]
        public void EraTransition_AdvancesIntoEra2MedievalMap_PreservingGoldRelicsItems_AndGuaranteesBattleAndSmith()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            var run = new RunStateService(data, tempSavePath);
            run.StartNewCampaign(seedOverride: 300);
            run.SelectEraPreference(WorldMapNodeType.Blacksmith);
            run.State.gold = 350;
            Assert.IsTrue(run.TryBuyActiveItem("item_war_salve"));
            Assert.IsTrue(run.TryBuyRelic("relic_blood_whetstone"));
            run.RecordBattleVictory(250, isBoss: true);
            run.CompletePostBossShopVisit();

            Assert.IsTrue(run.AdvanceToNextEra());
            Assert.AreEqual(2, run.State.eraOrder);
            Assert.AreEqual(0, run.State.warSmoke);
            Assert.AreEqual(0, run.State.currentTileIndex);
            Assert.IsFalse(run.State.preferenceChosen);
            Assert.AreEqual(600 - 55 - 130, run.State.gold);
            Assert.IsTrue(run.HasRelic("relic_blood_whetstone"));
            Assert.AreEqual("item_war_salve", run.State.activeItems[0].itemId);
            Assert.IsTrue(run.OwnsWeapon("wep_e2_longsword"));

            run.SelectEraPreference(WorldMapNodeType.Merchant);
            Assert.AreEqual(13, run.State.nodes.Length);
            Assert.AreEqual("loc_e2_orleans", run.State.nodes[1].locationId);
            Assert.AreEqual(WorldMapNodeType.Battle, run.State.nodes[1].nodeType);
            Assert.AreEqual("loc_e2_acre", run.State.nodes[4].locationId);
            Assert.AreEqual(WorldMapNodeType.Battle, run.State.nodes[4].nodeType);
            Assert.AreEqual(WorldMapNodeType.Blacksmith, run.State.nodes[5].nodeType);
            Assert.AreEqual("loc_e2_agincourt", run.State.nodes[12].locationId);
            Assert.AreEqual(WorldMapNodeType.Boss, run.State.nodes[12].nodeType);

            // Simulate Era 2 rolls and confirm Battle + Blacksmith pity holds in Era 2 too
            var rng = new System.Random(1415);
            int safety = 0;
            while (run.State.currentTileIndex < 12 && !run.IsWarSmokeFull && safety++ < 20)
            {
                DiceRollOutcome outcome = run.ExecuteDiceRoll(rng);
                WorldMapNodeState landed = run.State.nodes[outcome.ToTile];
                if (landed.nodeType == WorldMapNodeType.Battle)
                    run.RecordBattleVictory(85, isBoss: false);
                else if (landed.nodeType == WorldMapNodeType.Blacksmith || landed.nodeType == WorldMapNodeType.Merchant)
                    run.ApplyNodeWarSmoke(landed.nodeType);
                else if (landed.nodeType == WorldMapNodeType.Boss)
                    break;
            }
            Assert.GreaterOrEqual(run.State.visitedBattleCount, 1);
            Assert.GreaterOrEqual(run.State.visitedBlacksmithCount, 1);

            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
            Assert.AreEqual("第二时代 · 中世纪", LocalizationService.Get("worldmap.era.2.title"));
            LocalizationService.SetLanguage(GameLanguage.En, persist: false);
            Assert.AreEqual("ERA II · MEDIEVAL ERA", LocalizationService.Get("worldmap.era.2.title"));
        }
    }
}

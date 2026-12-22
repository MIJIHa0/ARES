using System.IO;
using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.WorldMap;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class OverhaulPhase1FoundationTests
    {
        private static void WithCampaign(System.Action<RunStateService> check)
        {
            string path = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                var run = new RunStateService(GameDataLoader.LoadAll(), path);
                run.StartNewCampaign(512);
                check(run);
            }
            finally { File.Delete(path); }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void OwnedFamiliesEvolveForFreeAndFollowBothEquippedSlots(int melee)
        {
            WithCampaign(run =>
            {
                string[][] forms =
                {
                    new[] { "wep_e1_gladius", "wep_e1_pilum", "wep_e1_bronze_axe", "wep_e1_recurve_bow" },
                    new[] { "wep_e2_longsword", "wep_e2_halberd", "wep_e2_warhammer", "wep_e2_arbalest" },
                    new[] { "wep_e3_kilij", "wep_e3_partisan", "wep_e3_zweihander", "wep_e3_arquebus" },
                    new[] { "wep_e4_cavalry_saber", "wep_e4_bayonet_musket", "wep_e3_zweihander", "wep_e4_flintlock_pistol" }
                };
                int[] levels = { 2, 3, 2, 3 };
                run.State.gold = run.Data.GetWeapon(forms[0][2]).priceGold;
                Assert.True(run.TryBuyWeapon(forms[0][2]));
                for (int i = 0; i < levels.Length; i++)
                    for (int j = 0; j < levels[i]; j++)
                        Assert.True(run.TryUpgradeWeapon(forms[0][i], freeUpgrade: true));
                Assert.True(run.EquipWeapon(forms[0][melee]));

                foreach (string[] era in forms)
                {
                    if (era != forms[0]) Assert.True(run.AdvanceToNextEra());
                    Assert.AreEqual(0, run.State.gold);
                    Assert.AreEqual(era[melee], run.State.equippedMeleeWeaponId);
                    Assert.AreEqual(era[3], run.State.equippedRangedWeaponId);
                    for (int i = 0; i < era.Length; i++)
                    {
                        Assert.AreEqual(1, run.State.ownedWeaponIds.Count(id => id == era[i]), era[i]);
                        Assert.AreEqual(levels[i], run.GetWeaponUpgradeLevel(era[i]), era[i]);
                    }
                }
                Assert.True(run.TryUpgradeWeapon(forms[3][melee], freeUpgrade: true));
                Assert.True(run.TryLoad());
                Assert.AreEqual(levels[melee] + 1, run.GetWeaponUpgradeLevel(forms[3][melee]));
            });
        }

        [Test]
        public void LockedFamiliesAndBonusGunsStillCostGold()
        {
            WithCampaign(run =>
            {
                void Buy(string id)
                {
                    Assert.False(run.OwnsWeapon(id), id);
                    run.State.gold = run.Data.GetWeapon(id).priceGold;
                    Assert.Positive(run.State.gold);
                    Assert.True(run.TryBuyWeapon(id));
                    Assert.AreEqual(0, run.State.gold);
                }

                run.State.ownedWeaponIds = new[] { "wep_e1_gladius", "wep_e1_recurve_bow" };
                Assert.True(run.EquipWeapon("wep_e1_gladius"));
                Assert.True(run.AdvanceToNextEra());
                Buy("wep_e2_halberd");
                Assert.False(run.OwnsWeapon("wep_e2_warhammer"));
                Assert.True(run.AdvanceToNextEra());
                Assert.True(run.OwnsWeapon("wep_e3_partisan"));
                Buy("wep_e3_zweihander");
                Buy("wep_e3_handcannon");
                Assert.True(run.TryUpgradeWeapon("wep_e3_handcannon", freeUpgrade: true));
                Assert.True(run.AdvanceToNextEra());
                Assert.AreEqual("wep_e3_handcannon", run.State.equippedRangedWeaponId);
                Assert.True(run.OwnsWeapon("wep_e4_flintlock_pistol"));
                Assert.AreEqual(0, run.GetWeaponUpgradeLevel("wep_e4_flintlock_pistol"));
                Buy("wep_e4_blunderbuss");
            });
        }

        [TestCase("VFX_StRomanus_FallingRock_12f_Sheet.png", 3, 64, 96, .5f, .1f)]
        [TestCase("PROP_IronBridge_Drawbridge_Falling_12f_Sheet.png", 3, 112, 112, .12f, .25f)]
        [TestCase("PROP_IronBridge_ExitBeacon_Lit_8f_Sheet.png", 2, 48, 64, .5f, 0f)]
        [TestCase("PROP_IronBridge_Winch_Turn_12f_Sheet.png", 3, 48, 48, .5f, 0f)]
        [TestCase("PROP_Farm_CourtyardFlag_Lower_12f_Sheet.png", 3, 48, 96, .5f, 0f)]
        [TestCase("VFX_E4_DebrisStone_8f_Sheet.png", 2, 64, 64, .5f, .5f)]
        [TestCase("VFX_E4_DebrisWood_8f_Sheet.png", 2, 64, 64, .5f, .5f)]
        [TestCase("VFX_E4_FlagTelegraph_Double_12f_Sheet.png", 3, 64, 64, .5f, .5f)]
        [TestCase("VFX_E4_FlagTelegraph_Single_12f_Sheet.png", 3, 64, 64, .5f, .5f)]
        [TestCase("VFX_E4_MuzzleFlash_8f_Sheet.png", 2, 48, 48, .15f, .5f)]
        [TestCase("PROP_Ferry_TrainingDummy_Hit_8f_Sheet.png", 2, 48, 56, .5f, 0f)]
        [TestCase("PROP_Ferry_BeaconTower_Lit_12f_Sheet.png", 3, 64, 96, .5f, 0f)]
        [TestCase("PROP_Ferry_Courier_Walk_12f_Sheet.png", 3, 64, 64, .5f, 6f/64f)]
        public void LateSheetsUseExactCellsAndPivots(string name, int rows, int width, int height, float x, float y)
        {
            Assert.True(PixelArtAssetPostprocessor.TryGetSheetSpec("Assets/Art/" + name,
                out int c, out int r, out int w, out int h, out Vector2 pivot, out float ppu));
            Assert.AreEqual((4, rows, width, height), (c, r, w, h));
            Assert.AreEqual(new Vector2(x, y), pivot);
            Assert.AreEqual(16f, ppu);
        }

        [TestCase("CHAR_Hero_E4_Saber_Idle_12f_Sheet.png", 4, 3, 200, 120)]
        [TestCase("CHAR_Hero_E4_Musket_Run_12f_Sheet.png", 4, 3, 200, 120)]
        [TestCase("CHAR_Hero_E4_Saber_Combo24_Sheet.png", 6, 4, 248, 136)]
        public void HeroFeetStayAtPixel72By8(string name, int cols, int rows, int width, int height)
        {
            Assert.True(PixelArtAssetPostprocessor.TryGetSheetSpec("Assets/Art/Era4/Hero/HiRes32/" + name,
                out int c, out int r, out int w, out int h, out Vector2 pivot, out float ppu));
            Assert.AreEqual((cols, rows, width, height), (c, r, w, h));
            Assert.AreEqual(new Vector2(72f / width, 8f / height), pivot);
            Assert.AreEqual(32f, ppu);
        }

        [TestCase("StageStRomanus", "TILE_", 1f)]
        [TestCase("StageTheodosian_V2", "PROP_", 0f)]
        [TestCase("StageGoldenHorn_V2", "BG2_", 0f)]
        [TestCase("StageIronBridge", "BG3_", 0f)]
        [TestCase("StageLaHayeSainte", "BG_Sky_", .5f)]
        [TestCase("StageWaterloo", "VFX_", .5f)]
        [TestCase("StageFerry", "PROP_", 0f)]
        public void LateStagePivot(string folder, string prefix, float y)
        {
            string path = $"Assets/Art/{folder}/{prefix}Sample";
            Assert.True(PixelArtAssetPostprocessor.TryGetLateStagePivot(path + ".png", out var pivot));
            Assert.AreEqual(new Vector2(.5f, y), pivot);
            Assert.False(PixelArtAssetPostprocessor.TryGetLateStagePivot(path + "_NormalMap.png", out _));
        }

        [TestCase("wep_e3_handcannon", "Handcannon")]
        [TestCase("wep_e4_cavalry_saber", "CavalrySaber")]
        [TestCase("wep_e4_bayonet_musket", "BayonetMusket")]
        [TestCase("wep_e4_flintlock_pistol", "FlintlockPistol")]
        [TestCase("wep_e4_blunderbuss", "Blunderbuss")]
        public void LateIconsMatchImportedSprites(string id, string stem)
        {
            var expected = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Art/UI/UI_HUD_Icon_{stem}.png");
            Assert.IsNotNull(expected);
            var go = new GameObject("Phase 1 icon bindings");
            go.SetActive(false);
            try
            {
                var hud = go.AddComponent<CombatHudController>();
                var map = go.AddComponent<WorldMapController>();
                foreach (var component in new Component[] { hud, map })
                {
                    using var so = new SerializedObject(component);
                    WorldMapSceneBuilderUtility.WireLateWeaponIcons(so);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                Assert.AreEqual(expected, hud.ResolveLateWeaponSprite(id));
                Assert.AreEqual(expected, map.ResolveLateWeaponSprite(id));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EraFourRosterHasOneRecordPerFighter(bool preview)
        {
            bool previous = GameDataLoader.PreviewInTests;
            try
            {
                GameDataLoader.PreviewInTests = preview;
                var data = GameDataLoader.LoadAll();
                var trial = JsonUtility.FromJson<BalanceTrial>(Resources.Load<TextAsset>("Data/balance_trial").text);
                Assert.AreEqual(8, trial.era4Enemies.Length);
                var roster = data.Enemies.enemies.Concat(data.Trial?.era4Enemies ?? System.Array.Empty<EnemyData>());
                foreach (var source in trial.era4Enemies)
                {
                    var enemy = data.GetEnemy(source.id);
                    Assert.IsNotNull(enemy, source.id);
                    Assert.AreEqual(1, roster.Count(e => e.id == source.id));
                    Assert.AreEqual(preview ? source.previewDamage : 1, enemy.attackDamage);
                    Assert.AreEqual(source.previewDamage, enemy.previewDamage);
                    Assert.AreEqual(source.trialGold, enemy.trialGold);
                    float scale = source.isElite ? trial.eliteScale : trial.troopScale;
                    int hp = Mathf.Max(trial.minTroopHp[3], Mathf.RoundToInt(source.maxHp * scale));
                    Assert.AreEqual(preview ? hp : source.maxHp, enemy.maxHp);
                }
                Assert.IsEmpty(data.ValidateInvariants());
                var run = new RunStateService(data);
                foreach (string scene in new[] { "Era3_Boss_StRomanus", "Era4_LaHayeSainte",
                             "Era4_IronBridgeTrench", "Era4_Boss_Waterloo" })
                    Assert.True(run.HasPlayableCombatScene(scene), scene);
            }
            finally { GameDataLoader.PreviewInTests = previous; }
        }

        [TestCase("Era3_Boss_StRomanus", "st_romanus")]
        [TestCase("Era4_LaHayeSainte", "la_haye_sainte")]
        [TestCase("Era4_IronBridgeTrench", "iron_bridge")]
        [TestCase("Era4_Boss_Waterloo", "waterloo")]
        public void LateScenesHaveStageAndTelemetryKeys(string scene, string expected)
        {
            string key = CombatHudController.StageKeyForScene(scene);
            Assert.AreEqual(expected, key);
            Assert.AreNotEqual("stage." + key, LocalizationService.Get("stage." + key));
            Assert.AreNotEqual("hud.telemetry." + key, LocalizationService.Get("hud.telemetry." + key));
        }
    }
}

#nullable disable

using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class Gate6Era3TheodosianTests
    {
        [Test]
        public void Data_TheodosianStageAndFourOttomanEnemiesExist_AndEnforceDec005DamageLock()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            StageData stage = data.GetStage("Era3_TheodosianWalls");
            Assert.IsNotNull(stage, "Missing Era3_TheodosianWalls in stages_era1.json");
            Assert.AreEqual(3, stage.eraOrder);
            Assert.AreEqual(7, stage.lengthScreens);
            Assert.AreEqual("enm_e3_elite_janissary_gunner", stage.stageEndEliteId);

            string[] ids =
            {
                "enm_e3_ott_azab_spear",
                "enm_e3_ott_kalkan_shield",
                "enm_e3_ott_arquebusier",
                "enm_e3_elite_janissary_gunner"
            };
            foreach (string id in ids)
            {
                EnemyData enemy = data.GetEnemy(id);
                Assert.IsNotNull(enemy, $"Missing enemy '{id}' in enemies.json");
                Assert.AreEqual(1, enemy.attackDamage, $"DEC-005 violation: {id} must have attackDamage == 1");
                Assert.AreEqual(3, enemy.eraOrder);
            }
            Assert.IsTrue(data.GetEnemy("enm_e3_ott_kalkan_shield").frontShielded);
            Assert.IsTrue(data.GetEnemy("enm_e3_elite_janissary_gunner").isElite);
        }

        [Test]
        public void RunState_AdvancesFromEra2IntoEra3Constantinople_InheritingWeaponUpgrades()
        {
            string tempSave = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "eow_gate6_era3_test.json");
            if (System.IO.File.Exists(tempSave))
                System.IO.File.Delete(tempSave);

            var run = new RunStateService(GameDataLoader.LoadAll(), tempSave);
            run.StartNewCampaign(seedOverride: 1453);
            Assert.IsTrue(run.AdvanceToNextEra());
            Assert.AreEqual(2, run.State.eraOrder);
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e2_longsword", freeUpgrade: true));
            Assert.IsTrue(run.TryUpgradeWeapon("wep_e2_longsword", freeUpgrade: true));

            Assert.IsTrue(run.AdvanceToNextEra());
            Assert.AreEqual(3, run.State.eraOrder);
            Assert.AreEqual("wep_e3_partisan", run.State.equippedMeleeWeaponId, "Equipped Era 2 Halberd (Polearm) must auto-evolve for free into Era 3 Partisan!");
            Assert.IsTrue(run.OwnsWeapon("wep_e3_kilij"), "Era 2 Longsword must auto-evolve into Era 3 Kilij.");
            Assert.AreEqual(2, run.GetWeaponUpgradeLevel("wep_e3_kilij"), "Era 3 Kilij must inherit Era 2 OneHand +2 upgrade!");
            Assert.IsTrue(run.HasPlayableCombatScene("Era3_TheodosianWalls"));
            Assert.AreEqual("Era3_TheodosianWalls", run.ResolveSceneNameForStageId("Era3_TheodosianWalls"));

            if (System.IO.File.Exists(tempSave))
                System.IO.File.Delete(tempSave);
        }

        [Test]
        public void Importer_ResolvesEra3HeroAndTheodosianEnemySpecs()
        {
            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era3/Hero/HiRes32/CHAR_Hero_E3_OneHand_Idle_12f_Sheet.png",
                out int cols, out int rows, out int w, out int h, out _, out float ppu));
            Assert.AreEqual((4, 3, 200, 120, 32f), (cols, rows, w, h, ppu));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era3/Hero/HiRes32/HERO_E3_Firearm_WalkAim_12f_Sheet.png",
                out cols, out rows, out w, out h, out _, out ppu));
            Assert.AreEqual((4, 3, 144, 104, 32f), (cols, rows, w, h, ppu));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era3/Enemies/Constantinople/ENM_E3_Elite_Janissary_OverheadCleave_16f_Sheet.png",
                out cols, out rows, out w, out h, out _, out ppu));
            Assert.AreEqual((4, 4, 96, 80, 16f), (cols, rows, w, h, ppu));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetTheodosianStagePivot(
                "Assets/Art/Era3/StageTheodosian/TILE_Const_TheodosianWall.png", out Vector2 wallPivot));
            Assert.AreEqual(new Vector2(0.5f, 1f), wallPivot);
        }

        [Test]
        public void TheodosianScene_HasEra3HeroRig_Drawbridges_Shrines_GunpowderSmoke_AndJanissaryElite()
        {
            Scene scene = EditorSceneManager.OpenScene(TheodosianWallsStageBuilderUtility.Destination, OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            GameObject hero = GameObject.Find("Hero_RenaissanceCondottiere");
            Assert.IsNotNull(hero, "Hero_RenaissanceCondottiere missing from Era3_TheodosianWalls.unity");

            HeroAnimatorDriver driver = hero.GetComponent<HeroAnimatorDriver>();
            Assert.IsNotNull(driver);
            Assert.GreaterOrEqual(driver.idleFrames.Length, 12);
            Assert.GreaterOrEqual(driver.runFrames.Length, 12);
            Assert.GreaterOrEqual(driver.bowWalkAimFrames.Length, 12);
            Assert.IsTrue(driver.idleFrames[0].name.StartsWith("CHAR_Hero_E3_"),
                $"Expected Era 3 hero sprite, got {driver.idleFrames[0].name}");

            HeroVitalsAndFervor vitals = hero.GetComponent<HeroVitalsAndFervor>();
            Assert.AreEqual("wep_e3_kilij", vitals.EquippedMeleeWeaponId);
            Assert.AreEqual("wep_e3_arquebus", vitals.EquippedRangedWeaponId);

            HeroCombatController combat = hero.GetComponent<HeroCombatController>();
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e3_partisan", vitals.EquippedMeleeWeaponId);
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e3_zweihander", vitals.EquippedMeleeWeaponId);
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e3_kilij", vitals.EquippedMeleeWeaponId);

            AresStatueSavepoint[] shrines = Object.FindObjectsByType<AresStatueSavepoint>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(shrines.Length, 2);
            ShootableRopeDrawbridge[] drawbridges = Object.FindObjectsByType<ShootableRopeDrawbridge>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.AreEqual(2, drawbridges.Length, "Expected 2 un-jumpable 7.5u chained drawbridges in Theodosian Walls.");
            ArrowQuiverPickup[] quivers = Object.FindObjectsByType<ArrowQuiverPickup>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(quivers.Length, 4);

            EnemyUnitController[] enemies = Object.FindObjectsByType<EnemyUnitController>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(enemies.Length, 18);
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e3_ott_azab_spear"));
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e3_ott_kalkan_shield"));
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e3_ott_arquebusier"));
            EnemyUnitController elite = enemies.FirstOrDefault(e => e.EnemyId == "enm_e3_elite_janissary_gunner");
            Assert.IsNotNull(elite, "Missing Stage-End Elite Janissary Bombardier Captain.");
            Assert.IsTrue(elite.IsElite);

            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == TheodosianWallsStageBuilderUtility.Destination),
                "Era3_TheodosianWalls.unity must be enabled in EditorBuildSettings.");
        }
    }
}

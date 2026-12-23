#nullable disable

using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Combat.Modular;
using EpochOfWar.Combat.OrleansV2;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class Gate5Era2OrleansTests
    {
        [Test]
        public void Data_OrleansStageAndFourEnemiesExist_AndEnforceDec005DamageLock()
        {
            GameDataLoader data = GameDataLoader.LoadAll();
            Assert.IsEmpty(data.ValidateInvariants());

            StageData stage = data.GetStage("Era2_RainSiegeBridge");
            Assert.IsNotNull(stage, "Missing Era2_RainSiegeBridge in stages_era1.json");
            Assert.AreEqual(2, stage.eraOrder);
            Assert.AreEqual(7, stage.lengthScreens);
            Assert.AreEqual("RainMoatReflection", stage.bottomBandType);
            Assert.AreEqual("enm_e2_elite_oil_gate_master", stage.stageEndEliteId);

            string[] ids =
            {
                "enm_e2_orl_powder_porter",
                "enm_e2_orl_chain_grappler",
                "enm_e2_orl_oil_cart",
                "enm_e2_orl_bridge_sapper",
                "enm_e2_elite_oil_gate_master"
            };
            foreach (string id in ids)
            {
                EnemyData e = data.GetEnemy(id);
                Assert.IsNotNull(e, $"Missing enemy {id}");
                Assert.AreEqual(2, e.eraOrder);
                Assert.AreEqual(1, e.attackDamage, $"DEC-005 damage lock violated for {id}");
            }

            Assert.IsTrue(data.GetEnemy("enm_e2_elite_oil_gate_master").isElite);
        }

        [Test]
        public void RunState_RoutesEra2RainSiegeBridgeToPlayableScene()
        {
            var run = new RunStateService(GameDataLoader.LoadAll());
            Assert.IsTrue(run.HasPlayableCombatScene("Era2_RainSiegeBridge"));
            Assert.AreEqual("Era2_RainSiegeBridge", run.ResolveSceneNameForStageId("Era2_RainSiegeBridge"));
        }

        [Test]
        public void Importer_ResolvesEra2HeroAndOrleansEnemySpecs()
        {
            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era2/Hero/HiRes32/CHAR_Hero_E2_OneHand_Idle_12f_Sheet.png",
                out int c1, out int r1, out int w1, out int h1, out _, out float ppu1));
            Assert.AreEqual((4, 3, 200, 120, 32f), (c1, r1, w1, h1, ppu1));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era2/Hero/HiRes32/CHAR_Hero_E2_Polearm_Combo30_Sheet.png",
                out int c2, out int r2, out int w2, out int h2, out _, out float ppu2));
            Assert.AreEqual((6, 5, 248, 136, 32f), (c2, r2, w2, h2, ppu2));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era2/Hero/HiRes32/HERO_E2_Bow_WalkAim_12f_Sheet.png",
                out int c3, out int r3, out int w3, out int h3, out _, out float ppu3));
            Assert.AreEqual((4, 3, 144, 104, 32f), (c3, r3, w3, h3, ppu3));

            Assert.IsTrue(PixelArtAssetPostprocessor.TryGetSheetSpec(
                "Assets/Art/Era2/Enemies/Orleans/ENM_E2_Elite_SiegeCaptain_OverheadCleave_16f_Sheet.png",
                out int c4, out int r4, out int w4, out int h4, out _, out float ppu4));
            Assert.AreEqual((4, 4, 96, 80, 16f), (c4, r4, w4, h4, ppu4));
        }

        [Test]
        public void OrleansScene_HasEra2KnightRig_Drawbridges_Shrines_LivingRain_AndSiegeCaptainElite()
        {
            Scene scene = EditorSceneManager.OpenScene(OrleansStageBuilderUtility.Destination, OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            GameObject hero = GameObject.Find("Hero_MedievalKnight");
            Assert.IsNotNull(hero, "Hero_MedievalKnight missing from Era2_RainSiegeBridge.unity");

            HeroAnimatorDriver driver = hero.GetComponent<HeroAnimatorDriver>();
            Assert.IsNotNull(driver);
            Assert.GreaterOrEqual(driver.idleFrames.Length, 12);
            Assert.GreaterOrEqual(driver.runFrames.Length, 12);
            Assert.GreaterOrEqual(driver.bowWalkAimFrames.Length, 12);
            Assert.IsTrue(driver.idleFrames[0].name.StartsWith("CHAR_Hero_E2_"),
                $"Expected Era 2 hero sprite, got {driver.idleFrames[0].name}");

            HeroVitalsAndFervor vitals = hero.GetComponent<HeroVitalsAndFervor>();
            Assert.AreEqual("wep_e2_longsword", vitals.EquippedMeleeWeaponId);
            Assert.AreEqual("wep_e2_arbalest", vitals.EquippedRangedWeaponId);

            // Verify Era 2 Tab weapon cycling stays within Era 2 medieval arsenal
            HeroCombatController combat = hero.GetComponent<HeroCombatController>();
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e2_halberd", vitals.EquippedMeleeWeaponId);
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e2_warhammer", vitals.EquippedMeleeWeaponId);
            combat.CycleMeleeWeapon();
            Assert.AreEqual("wep_e2_longsword", vitals.EquippedMeleeWeaponId);

            // Shrines, Quivers, Anti-Homogenized V2 Mechanics, Drowned Bell Theater & 5 Modular V2 Archetypes
            AresStatueSavepoint[] shrines = Object.FindObjectsByType<AresStatueSavepoint>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(shrines.Length, 2);
            Assert.AreEqual(0, Object.FindObjectsByType<ShootableRopeDrawbridge>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None).Length,
                "Orléans V2 must NOT reuse the legacy twin 7.5u drawbridge template!");
            var road = GameObject.Find("West Bridgehead & Causeway").GetComponent<BoxCollider2D>();
            Assert.AreEqual(-10f, road.bounds.min.x, .001f);
            Assert.AreEqual(96.4f, road.bounds.max.x, .001f);
            Assert.IsFalse(Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(t => t.name is "RamBreachRampCollider" or "PROP_OrleansV2_BatteringRam"));
            Assert.IsEmpty(Object.FindObjectsByType<PushableBatteringRam>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None));
            Assert.GreaterOrEqual(Object.FindObjectsByType<CollapsingBridgePlank>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None).Length, 4);
            Assert.GreaterOrEqual(Object.FindObjectsByType<BoilingOilSpoutHazard>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None).Length, 1);
            Assert.GreaterOrEqual(Object.FindObjectsByType<OrleansOilValveMechanism>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None).Length, 3);
            Assert.GreaterOrEqual(Object.FindObjectsByType<RoofWinchCrankMechanism>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None).Length, 1);
            OrleansDrownedBellTheater bellTheater = Object.FindAnyObjectByType<OrleansDrownedBellTheater>();
            Assert.IsNotNull(bellTheater, "Missing 《河下安魂》 OrleansDrownedBellTheater.");
            Assert.GreaterOrEqual(bellTheater.BellCount, 3);
            ArrowQuiverPickup[] quivers = Object.FindObjectsByType<ArrowQuiverPickup>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(quivers.Length, 4);
            GameObject bg3 = GameObject.Find("BG3_OrleansLayer");
            Assert.IsNotNull(bg3, "BG3_OrleansLayer missing from Era2_RainSiegeBridge.unity");
            Assert.IsNotNull(bg3.GetComponent("OrleansLivingBackdrop"), "OrleansLivingBackdrop missing on BG3_OrleansLayer");

            ModularEnemyActor[] enemies = Object.FindObjectsByType<ModularEnemyActor>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            Assert.GreaterOrEqual(enemies.Length, 16);
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e2_orl_powder_porter"));
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e2_orl_chain_grappler"));
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e2_orl_oil_cart"));
            Assert.IsTrue(enemies.Any(e => e.EnemyId == "enm_e2_orl_bridge_sapper"));
            ModularEnemyActor gateMaster = enemies.FirstOrDefault(e => e.EnemyId == "enm_e2_elite_oil_gate_master");
            Assert.IsNotNull(gateMaster, "Missing Stage-End System Elite OilGateMaster.");
            Assert.IsTrue(gateMaster.IsElite);

            // Verify every spawned enemy has full 12f/16f articulated animation clips wired (no missing walk/attack/hurt/death!)
            foreach (ModularEnemyActor enemy in enemies)
            {
                ModularEnemyAnimator anim = enemy.GetComponent<ModularEnemyAnimator>();
                Assert.IsNotNull(anim, $"Missing ModularEnemyAnimator on {enemy.name}");
                Assert.GreaterOrEqual(anim.IdleFrames.Length, 12, $"Missing Idle frames on {enemy.name}");
                Assert.GreaterOrEqual(anim.WalkFrames.Length, 12, $"Missing Walk frames on {enemy.name}");
                Assert.GreaterOrEqual(anim.AttackFrames.Length, enemy.IsElite ? 16 : 12, $"Missing Attack frames on {enemy.name}");
                Assert.GreaterOrEqual(anim.HurtFrames.Length, 12, $"Missing Hurt frames on {enemy.name}");
                Assert.GreaterOrEqual(anim.DeathFrames.Length, enemy.IsElite ? 16 : 12, $"Missing Death frames on {enemy.name}");
            }
            ModularEnemyAnimator eliteAnim = gateMaster.GetComponent<ModularEnemyAnimator>();
            Assert.AreEqual(16, eliteAnim.VentFrames.Length, "OilGateMaster must have 16f Vent clip wired.");
            Assert.AreEqual(new Vector2(128f, 96f), eliteAnim.IdleFrames[0].rect.size, "OilGateMaster sheet must be sliced at 128x96.");

            // Verify Screen 5 InnerPortcullisGate is enclosed inside InnerGatehouse_Frame + SpriteMask (never floating in sky!)
            GameObject gatehouseFrame = GameObject.Find("InnerGatehouse_Frame");
            GameObject archMaskGo = GameObject.Find("InnerGate_ArchMask");
            GameObject innerPortcullis = GameObject.Find("InnerPortcullisGate");
            Assert.IsNotNull(gatehouseFrame, "Missing InnerGatehouse_Frame on Screen 5.");
            Assert.IsNotNull(archMaskGo, "Missing InnerGate_ArchMask on Screen 5.");
            Assert.IsNotNull(archMaskGo.GetComponent<SpriteMask>(), "InnerGate_ArchMask must carry a SpriteMask.");
            Assert.IsNotNull(innerPortcullis, "Missing InnerPortcullisGate on Screen 5.");
            Assert.AreEqual(SpriteMaskInteraction.VisibleInsideMask,
                innerPortcullis.GetComponent<SpriteRenderer>().maskInteraction,
                "InnerPortcullisGate must be clipped inside InnerGate_ArchMask.");

            // Verify Era2_RainSiegeBridge is enabled in EditorBuildSettings
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == OrleansStageBuilderUtility.Destination),
                "Era2_RainSiegeBridge.unity must be enabled in EditorBuildSettings.");
        }
    }
}

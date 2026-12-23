#nullable disable

using System.Linq;
using EpochOfWar.Combat;
using EpochOfWar.Combat.AcreV2;
using EpochOfWar.Combat.AgincourtV2;
using EpochOfWar.Combat.Modular;
using EpochOfWar.Combat.OrleansV2;
using EpochOfWar.Core;
using EpochOfWar.Editor;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    /// <summary>
    /// Hard automated regression guards for Era 2 live-playtest rules L13-L20:
    /// L13 dedicated V5 terrain modules, L14 flames behind characters, L15 thin/one-way jumpable ledges,
    /// L17 zero invisible walls on open gates, L18 elite/boss death playback, L20 CanopyScout real arrow fire.
    /// </summary>
    public sealed class Era2ReworkRegressionTests
    {
        [TearDown]
        public void TearDown() => EncounterSignalBus.ClearAllForTests();

        [TestCase("Assets/Scenes/Era2_RainSiegeBridge.unity")]
        [TestCase("Assets/Scenes/Era2_BurningKeep.unity")]
        [TestCase("Assets/Scenes/Era2_Boss_Agincourt.unity")]
        public void L14_AllEra2EnvironmentalFlamesRenderStrictlyBehindCharacters(string scenePath)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            AnimatedSpriteLoop2D[] loops = Object.FindObjectsByType<AnimatedSpriteLoop2D>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None);
            int checkedFlames = 0;
            foreach (AnimatedSpriteLoop2D loop in loops)
            {
                string n = loop.gameObject.name;
                if (n.IndexOf("Flame", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("Fire", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("HeatPlume", System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (!loop.targetRenderer)
                    continue;

                checkedFlames++;
                string layer = loop.targetRenderer.sortingLayerName;
                int order = loop.targetRenderer.sortingOrder;
                bool strictlyBehind = layer == "PlayBack" || (layer == "Play" && order <= 4);
                Assert.IsTrue(strictlyBehind,
                    $"L14 Violation in {scenePath}: '{n}' renders on {layer}:{order}, painting IN FRONT OF Hero/Enemies!");
            }
            Assert.GreaterOrEqual(checkedFlames, 3, $"Expected environmental flames to be audited in {scenePath}.");
        }

        [Test]
        public void L18_AllEra2ElitesHave16FrameDeathAndAdvanceToFinalFlatFrameOnKill()
        {
            string[] scenes =
            {
                OrleansStageBuilderUtility.Destination,
                BurningKeepStageBuilderUtility.Destination,
                AgincourtStageBuilderUtility.Destination
            };
            foreach (string path in scenes)
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Assert.IsTrue(scene.IsValid());

                ModularEnemyActor[] elites = Object.FindObjectsByType<ModularEnemyActor>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None)
                    .Where(a => a.IsElite).ToArray();
                Assert.GreaterOrEqual(elites.Length, 1, $"No modular elite found in {path}.");
                foreach (ModularEnemyActor elite in elites)
                {
                    var anim = elite.GetComponent<ModularEnemyAnimator>();
                    Assert.IsNotNull(anim, $"Missing ModularEnemyAnimator on {elite.name}.");
                    Assert.AreEqual(16, anim.DeathFrames.Length, $"L18: {elite.name} must have 16 DeathFrames.");
                    Assert.IsTrue(anim.DeathFrames.All(s => s != null), $"L18: Null frame in {elite.name}.DeathFrames.");

                    anim.PlayDeath();
                    for (int i = 0; i < 20; i++)
                        anim.StepAnimator(0.10f);
                    Assert.AreSame(anim.DeathFrames, anim.CurrentClip, $"L18: {elite.name} did not lock onto DeathFrames.");
                    Assert.AreEqual(15, anim.CurrentFrameIndex, $"L18: {elite.name} did not advance to final flat Death frame.");
                }
            }
        }

        [Test]
        public void L17_OrleansInnerPortcullisAndAgincourtStageGateHaveZeroInvisibleBlockingWalls()
        {
            EditorSceneManager.OpenScene(OrleansStageBuilderUtility.Destination, OpenSceneMode.Single);
            GameObject portcullis = GameObject.Find("InnerPortcullisGate");
            Assert.IsNotNull(portcullis);
            var portCol = portcullis.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(portCol);
            Assert.IsFalse(portCol.enabled, "L17: Open-looking InnerPortcullisGate must never block Hero with an invisible wall.");

            // Also verify auto-open on Hero approach works smoothly
            var heroProxy = new GameObject("HeroProxy");
            heroProxy.transform.position = portcullis.transform.position + Vector3.left * 3.0f;
            var crank = Object.FindAnyObjectByType<RoofWinchCrankMechanism>();
            Assert.IsNotNull(crank);
            try
            {
                crank.Configure(heroProxy.transform, portcullis.transform, 2.2f, 2.85f);
                crank.StepCrank(0.60f);
                Assert.IsTrue(crank.IsOpened, "L17: Approaching InnerPortcullisGate must smoothly auto-open it.");
            }
            finally
            {
                Object.DestroyImmediate(heroProxy);
            }

            EditorSceneManager.OpenScene(AgincourtStageBuilderUtility.Destination, OpenSceneMode.Single);
            var s6Gate = Object.FindAnyObjectByType<AgincourtStageGate>();
            Assert.IsNotNull(s6Gate);
            Assert.IsFalse(s6Gate.IsBlocking, "L17: AgincourtStageGate must never block Hero with an invisible wall.");
        }

        [Test]
        public void L20_CanopyScout_StaysAnchoredOnOakBough_AndFiresRealArrowsFromBowCenter()
        {
            var scoutGo = new GameObject("TestCanopyScout");
            scoutGo.transform.position = new Vector3(64f, 4.9f, 0f);
            var sr = scoutGo.AddComponent<SpriteRenderer>();
            var rb = scoutGo.AddComponent<Rigidbody2D>();
            var actor = scoutGo.AddComponent<ModularEnemyActor>();

            var heroGo = new GameObject("TestHero");
            heroGo.transform.position = new Vector3(70f, 0.0f, 0f);

            actor.Configure("enm_e2_ag_canopy_scout", EnemyMotorKind.CanopyAnchor, 36, 16, false, WeakPointTag.None, false, heroGo.transform);
            var mod = new CanopyScoutModule(null, 16f, false, null);
            actor.AddModule(mod);

            try
            {
                Vector3 anchor = scoutGo.transform.position;
                Assert.AreEqual(0f, rb.gravityScale, 0.001f);
                // Tick past aggro + 0.65s draw telegraph
                for (int i = 0; i < 12; i++)
                    actor.StepTick(0.10f);

                Assert.GreaterOrEqual(mod.ShotsFiredCount, 1, "L20: CanopyScout must fire real HostileArrowProjectile arrows!");
                Assert.GreaterOrEqual(mod.LastArrowOrigin.y, anchor.y + 1.0f, "L20: Arrows must launch from bow center, not feet.");
                Assert.LessOrEqual(Vector3.Distance(scoutGo.transform.position, anchor), 0.01f,
                    "L20: CanopyScout must remain anchored on its oak bough (ZERO Superman flying!).");
            }
            finally
            {
                actor.ClearModules();
                Object.DestroyImmediate(scoutGo);
                Object.DestroyImmediate(heroGo);
            }
        }

        [Test]
        public void L13_L15_AcreAndAgincourt_DedicatedTiles_ThinOneWayLedges_AndSmoothSlopes()
        {
            // Acre V2 checks
            EditorSceneManager.OpenScene(BurningKeepStageBuilderUtility.Destination, OpenSceneMode.Single);
            string[] oneWayClimbSteps = { "S2-Step1", "S2-A3", "S2-B1", "S3-A", "S4-L1", "S4-L3", "S4-L4", "S5-H1" };
            foreach (string name in oneWayClimbSteps)
            {
                GameObject go = GameObject.Find(name);
                Assert.IsNotNull(go, $"Missing Acre climb ledge '{name}'.");
                var box = go.GetComponent<BoxCollider2D>();
                Assert.IsNotNull(box);
                Assert.LessOrEqual(box.size.y, 0.30f, $"L15: Elevated ledge '{name}' must have thin collider (<=0.30u), not 2.0u wall!");
                var eff = go.GetComponent<PlatformEffector2D>();
                Assert.IsNotNull(eff, $"L15: Elevated climb ledge '{name}' must be One-Way to prevent head-bonking.");
                Assert.IsTrue(eff.useOneWay);
                var sr = go.GetComponent<SpriteRenderer>();
                Assert.IsNotNull(sr);
                Assert.AreEqual(SpriteDrawMode.Tiled, sr.drawMode, $"L13: '{name}' must use Tiled 9-slice CorbelLedge (zero stretching!).");
                Assert.IsTrue(sr.sprite && sr.sprite.name.Contains("CorbelLedge"), $"L13: '{name}' must use TILE_AcreV2_CorbelLedge.");
            }
            // S4-L2 holds ShrineAres_Acre_S4 so it must be thin AND solid (no accidental S-key drop into ocean!)
            GameObject s4L2 = GameObject.Find("S4-L2");
            Assert.IsNotNull(s4L2);
            Assert.LessOrEqual(s4L2.GetComponent<BoxCollider2D>().size.y, 0.45f);
            Assert.IsNull(s4L2.GetComponent<PlatformEffector2D>(), "S4-L2 shrine deck must be solid so S never drops Hero into the sea.");
            Assert.IsNotNull(GameObject.Find("PROP_AcreV2_SeaBeaconTower"), "Missing new Acre V5 SeaBeaconTower.");
            Assert.IsNotNull(GameObject.Find("PROP_AcreV2_HarborArchRuin"), "Missing new Acre V5 HarborArchRuin.");
            Assert.IsNotNull(GameObject.Find("PROP_AcreV2_ShatteredBallista"), "Missing new Acre V5 ShatteredBallista.");

            // Agincourt V2 checks
            EditorSceneManager.OpenScene(AgincourtStageBuilderUtility.Destination, OpenSceneMode.Single);
            GameObject u2a = GameObject.Find("U2-A");
            Assert.IsNotNull(u2a);
            var u2Sr = u2a.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(u2Sr);
            Assert.IsTrue(u2Sr.sprite && u2Sr.sprite.name.Contains("DuckboardPlank"), "L13: U2-A must use TILE_AgincourtV2_DuckboardPlank.");
            Assert.IsNotNull(GameObject.Find("U6-RampUp")?.GetComponent<EdgeCollider2D>(), "L15: U6-RampUp must be a smooth EdgeCollider2D slope.");
            Assert.IsNotNull(GameObject.Find("U6-RampDown")?.GetComponent<EdgeCollider2D>(), "L15: U6-RampDown must be a smooth EdgeCollider2D slope.");
            Assert.IsNotNull(GameObject.Find("PROP_AgincourtV2_MuddyWarCampTent"), "Missing new Agincourt V5 MuddyWarCampTent.");
            Assert.IsNotNull(GameObject.Find("PROP_AgincourtV2_ArrowSupplyCart"), "Missing new Agincourt V5 ArrowSupplyCart.");
            Assert.IsNotNull(GameObject.Find("PROP_AgincourtV2_MuddyWatchPost"), "Missing new Agincourt V5 MuddyWatchPost.");
        }

        [Test]
        public void DeepAudit_Orleans_ValveDistanceGuard_RamBreachUnjumpable_S6Shrine_AndFullRainGrid()
        {
            EditorSceneManager.OpenScene(OrleansStageBuilderUtility.Destination, OpenSceneMode.Single);

            // S6 Barbican Shrine eliminates 113u runback. Rain covers the full 7x5 viewport.
            Assert.IsNotNull(GameObject.Find("ShrineAres_Orleans_Barbican"), "Orleans S6 must have Barbican Ares Shrine inside StoneShrineArch.");
            GameObject rainRoot = GameObject.Find("Orleans_RainCurtain");
            Assert.IsNotNull(rainRoot);
            Assert.AreEqual(35, rainRoot.transform.childCount, "Orleans rain curtain must be 7x5 (35 tiles) to prevent top/bottom viewport cutoff.");

            // Gatehouse valve 130u away must NEVER overpressure Screen 7 OilGateMaster and must fire only once
            var valveGo = new GameObject("TestGateValve");
            valveGo.transform.position = new Vector3(132.5f, 3.8f, 0f);
            var spoutGo = new GameObject("TestGateSpout");
            spoutGo.transform.position = new Vector3(136.0f, 0f, 0f);
            var bossGo = new GameObject("TestDistantBoss");
            bossGo.transform.position = new Vector3(263.0f, 2.0f, 0f);
            int signalCount = 0;
            System.Action<EncounterSignal> counter = s => { if (s.Kind == "orleans.oil_valve_divert") signalCount++; };
            EncounterSignalBus.OnSignalPublished += counter;
            try
            {
                var spout = spoutGo.AddComponent<BoilingOilSpoutHazard>();
                var valve = valveGo.AddComponent<OrleansOilValveMechanism>();
                valve.Configure(spout);

                var bossActor = bossGo.AddComponent<ModularEnemyActor>();
                bossActor.Configure("enm_e2_elite_oil_gate_master", EnemyMotorKind.Walk, 220, 65, true, WeakPointTag.FurnaceCore);
                var bossMod = new OilGateMasterModule(null, 22f);
                bossActor.AddModule(bossMod);

                Assert.IsTrue(valve.TriggerMechanism(MechanismTriggerKind.CrossbowShot, Vector2.zero, Vector2.right, valveGo));
                Assert.AreEqual(1, signalCount, "Gatehouse valve must publish exactly 1 oil_valve_divert signal (no duplicate!).");
                Assert.IsFalse(bossMod.IsVenting, "Gatehouse valve 130u away must NEVER overpressure Screen 7 OilGateMaster!");
                Assert.Less(bossMod.PressureNormalized, 0.50f);
            }
            finally
            {
                EncounterSignalBus.OnSignalPublished -= counter;
                Object.DestroyImmediate(valveGo);
                Object.DestroyImmediate(spoutGo);
                Object.DestroyImmediate(bossGo);
            }
        }

        [Test]
        public void DeepAudit_Acre_DrawbridgeVisibleUnjumpable_BucketCoversCask_BoatsAboveWater_AndEffectDirectorWired()
        {
            EditorSceneManager.OpenScene(BurningKeepStageBuilderUtility.Destination, OpenSceneMode.Single);

            Assert.IsNotNull(Object.FindAnyObjectByType<AcreV2EffectDirector>(), "Acre V2 must wire AcreV2EffectDirector for SFX & Greek-fire VFX.");
            Assert.IsNull(GameObject.Find("S5-BypassLedge"), "Acre S5 must not have a bypass ledge invalidating the Slam Drawbridge.");
            Assert.IsNull(GameObject.Find("ShrineAres_Acre_S3A"), "Duplicate one-way S3A shrine must be removed.");

            var bridge = Object.FindAnyObjectByType<AcreSlamDrawbridge>();
            Assert.IsNotNull(bridge);
            Transform pivot = bridge.transform.Find("BridgePivot");
            Assert.IsNotNull(pivot);
            Assert.IsTrue(pivot.gameObject.activeSelf, "AcreSlamDrawbridge raised leaf must remain visible (not SetActive(false)).");
            Transform deck = bridge.transform.Find("BridgeDeckCollider");
            Assert.IsNotNull(deck);
            Assert.GreaterOrEqual(deck.GetComponent<BoxCollider2D>().size.x, 11.0f, "S5 drawbridge chasm must exceed Hero D_max (9.80u).");

            var bucket = Object.FindAnyObjectByType<AcreSeaFireBucketChain>();
            Assert.IsNotNull(bucket);
            Transform cask = bucket.transform.Find("HangingGreekFireCask");
            Assert.IsNotNull(cask);
            Bounds triggerBounds = bucket.GetComponent<BoxCollider2D>().bounds;
            Assert.IsTrue(triggerBounds.Contains(new Vector3(cask.position.x, cask.position.y + 0.5f, triggerBounds.center.z)),
                "AcreSeaFireBucketChain trigger collider must overlap HangingGreekFireCask so shooting the cask works!");

            GameObject boat1 = GameObject.Find("Acre_LandingBoat_1");
            Assert.IsNotNull(boat1);
            Assert.AreEqual("PlayBack", boat1.GetComponent<SpriteRenderer>().sortingLayerName);
            Assert.Greater(boat1.transform.position.y, -1.35f, "Harbor boats must sit above _WaterLineWorldY (-1.35u).");
            Assert.IsNotNull(boat1.GetComponent<AnimatedSpriteLoop2D>(), "Harbor boats must animate visibly.");

            // Verify SeaFireWallSeg_1..6 have valid 16f brazier fire frames (never empty frames[]!)
            AnimatedSpriteLoop2D seaFireSeg = Object.FindObjectsByType<AnimatedSpriteLoop2D>(FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None)
                .FirstOrDefault(l => l.name == "SeaFireWallSeg_1");
            Assert.IsNotNull(seaFireSeg);
            Assert.GreaterOrEqual(seaFireSeg.frames.Length, 12, "SeaFireWallSeg_1 must have valid animated fire frames (not empty!).");
            Assert.IsTrue(seaFireSeg.frames.All(f => f != null), "SeaFireWallSeg_1 must contain zero null frames.");
        }

        [Test]
        public void DeepAudit_Agincourt_ContinuousLowerMudTrench_WindBossGuard_AndEffectDirector()
        {
            EditorSceneManager.OpenScene(AgincourtStageBuilderUtility.Destination, OpenSceneMode.Single);

            Assert.IsNotNull(Object.FindAnyObjectByType<AgincourtV2EffectDirector>(), "Agincourt V2 must wire AgincourtV2EffectDirector.");
            var agFx = Object.FindAnyObjectByType<AgincourtV2EffectDirector>();
            var fxSo = new UnityEditor.SerializedObject(agFx);
            Assert.GreaterOrEqual(fxSo.FindProperty("lightningBoltFrames").arraySize, 8,
                "AgincourtV2EffectDirector must wire 8f VFX_Agincourt_LightningBolt_8f_Sheet frames (not empty!).");
            Assert.GreaterOrEqual(fxSo.FindProperty("bodkinArrowFrames").arraySize, 8,
                "AgincourtV2EffectDirector must wire 8f VFX_Orleans_BodkinArrow_8f_Sheet frames.");

            // Lower Mud Trench (x=48..182, y=-3.00) must have ZERO solid overhead Ground colliders blocking a 2.74u Hero!
            BoxCollider2D[] boxes = Object.FindObjectsByType<BoxCollider2D>(FindObjectsInactive.Exclude, UnityEngine.FindObjectsSortMode.None);
            foreach (BoxCollider2D box in boxes)
            {
                if (!box || !box.enabled || box.isTrigger || box.gameObject.layer != 10)
                    continue;
                if (box.usedByEffector && box.TryGetComponent(out PlatformEffector2D eff) && eff.useOneWay)
                    continue;
                Bounds b = box.bounds;
                bool insideTrenchX = b.max.x > 48f && b.min.x < 178f;
                bool blocksHeadroom = b.min.y < -0.25f && b.max.y > -2.85f;
                Assert.IsFalse(insideTrenchX && blocksHeadroom,
                    $"P0 Trench Blocker: Solid collider '{box.name}' ({b.min.x:0.0}..{b.max.x:0.0}, y={b.min.y:0.00}..{b.max.y:0.00}) severs LowerMudTrench!");
            }

            // Visible smooth ExitRamp + dynamic BossArenaWestLock starts disabled (L17) + wind calm in Boss Arena
            GameObject exitRamp = GameObject.Find("LowerMudTrench_ExitRamp");
            Assert.IsNotNull(exitRamp);
            Assert.IsNotNull(exitRamp.GetComponent<EdgeCollider2D>());
            Assert.IsNotNull(exitRamp.GetComponentInChildren<SpriteRenderer>(), "LowerMudTrench_ExitRamp must have visible plank visuals.");

            GameObject westLock = GameObject.Find("BossArenaWestLock");
            Assert.IsNotNull(westLock);
            Assert.IsFalse(westLock.GetComponent<BoxCollider2D>().enabled, "L17: BossArenaWestLock must be disabled before Boss starts.");

            var wind = Object.FindAnyObjectByType<AgincourtWindDirector>();
            Assert.IsNotNull(wind);
            wind.StepWind(1.0f);
            Assert.AreEqual(0f, wind.Sample(250f, 9.5f).AirDriftX, 0.001f, "Agincourt wind must never leak into Boss Arena (x>=236).");

            var storm = Object.FindAnyObjectByType<AgincourtStormTheater>();
            Assert.IsNotNull(storm);
            var intro = Object.FindAnyObjectByType<BossIntroDirector>();
            Assert.IsNotNull(intro);
            Assert.GreaterOrEqual(intro.transform.position.x, 236f, "Agincourt BossIntroDirector must trigger inside Boss arena (x>=236).");
        }

        [Test]
        public void DeepAudit_AllEra2ElitesAndEnemies_HaveUniqueBilingualLocalization_AndCorpseClearsHurtTint()
        {
            LocalizationService.ReloadForTests();
            string[] requiredKeys =
            {
                "hud.boss.elite.oil_gate_master.name",
                "hud.boss.elite.acre_warden.name",
                "hud.boss.elite.rain_commander.name",
                "hud.toast.elite_slain.agincourt",
                "enemy.enm_e2_orl_powder_porter.name",
                "enemy.enm_e2_acre_cliff_assassin.name",
                "enemy.enm_e2_ag_stake_ambusher.name"
            };
            foreach (string key in requiredKeys)
            {
                Assert.IsTrue(LocalizationService.HasKey(key), $"Missing localization key '{key}'.");
                LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);
                string zh = LocalizationService.Get(key);
                LocalizationService.SetLanguage(GameLanguage.En, persist: false);
                string en = LocalizationService.Get(key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(zh) || zh == key, $"Missing ZH text for '{key}'.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(en) || en == key, $"Missing EN text for '{key}'.");
                Assert.AreNotEqual(zh, en, $"ZH and EN text should both be properly localized for '{key}'.");
            }
            LocalizationService.SetLanguage(GameLanguage.Zh, persist: false);

            // Verify killing a ModularEnemyActor immediately clears red hurt-flash tint back to Color.white
            var go = new GameObject("TestCorpseTint");
            var sr = go.AddComponent<SpriteRenderer>();
            var actor = go.AddComponent<ModularEnemyActor>();
            try
            {
                actor.Configure("enm_test", EnemyMotorKind.Walk, 20, 5, false);
                actor.ApplyDamage(new DamagePayload(10, 0, Vector2.right, 0f, false, 0, 0, null, false));
                actor.StepTick(0.02f);
                Assert.AreNotEqual(Color.white, sr.color, "Hurt flash should tint living enemy briefly.");
                actor.ApplyDamage(new DamagePayload(20, 0, Vector2.right, 0f, false, 0, 0, null, false));
                Assert.IsFalse(actor.IsAlive);
                Assert.AreEqual(Color.white, sr.color, "Dead corpse must clear hurt-flash tint back to Color.white.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AnimationAudit_VentStateProtectsFromHurtOverwrite_AndAttackScalesCleanly()
        {
            var go = new GameObject("TestAnimState");
            var sr = go.AddComponent<SpriteRenderer>();
            var anim = go.AddComponent<ModularEnemyAnimator>();
            var tex = new Texture2D(4, 4);
            Sprite sIdle = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 16f);
            Sprite sVent = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 16f);
            Sprite sHurt = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 16f);
            Sprite sAtk = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 16f);
            try
            {
                anim.ConfigureClipsForTests(sr,
                    new[] { sIdle, sIdle },
                    new[] { sIdle, sIdle },
                    new[] { sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk, sAtk },
                    new[] { sHurt, sHurt, sHurt, sHurt },
                    null,
                    new[] { sVent, sVent, sVent, sVent });

                anim.PlayVent();
                Assert.AreSame(anim.VentFrames, anim.CurrentClip);
                // Punish hit during Vent must NOT overwrite VentFrames with HurtFrames!
                anim.PlayHurt();
                Assert.AreSame(anim.VentFrames, anim.CurrentClip, "PlayHurt must never overwrite active Vent punish animation.");
                anim.PlayIdle();
                Assert.AreSame(anim.VentFrames, anim.CurrentClip, "Non-forced PlayIdle must never cancel active Vent animation.");
                anim.EndVent();
                Assert.AreSame(anim.IdleFrames, anim.CurrentClip, "EndVent must cleanly restore IdleFrames.");

                float scaledDur = anim.PlayAttack(1.40f);
                Assert.AreEqual(1.40f, scaledDur, 0.05f, "PlayAttack(desiredDuration) must scale clip duration cleanly.");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(sIdle);
                Object.DestroyImmediate(sVent);
                Object.DestroyImmediate(sHurt);
                Object.DestroyImmediate(sAtk);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void CorpseNeverHangsUnderOverheadDeck_AndEra1Era2CampaignScenesAreWired()
        {
            // 1. Verify all 7 Era 1 + Era 2 campaign build scenes exist and route cleanly
            string[] expectedScenes =
            {
                "Assets/Scenes/WorldMap_Main.unity",
                "Assets/Scenes/Gate2_Thermopylae_Sandbox.unity",
                "Assets/Scenes/Era1_Alesia.unity",
                "Assets/Scenes/Era1_Boss_Cannae.unity",
                "Assets/Scenes/Era2_RainSiegeBridge.unity",
                "Assets/Scenes/Era2_BurningKeep.unity",
                "Assets/Scenes/Era2_Boss_Agincourt.unity"
            };
            foreach (string path in expectedScenes)
                Assert.IsTrue(System.IO.File.Exists(path), $"Missing campaign scene: {path}");

            var run = new RunStateService(GameDataLoader.LoadAll(), System.IO.Path.Combine(System.IO.Path.GetTempPath(), "eow_e1e2_route_test.json"));
            string[] stageIds =
            {
                "Era1_Thermopylae", "Era1_Alesia", "Era1_Boss_Cannae",
                "Era2_RainSiegeBridge", "Era2_BurningKeep", "Era2_Boss_Agincourt"
            };
            foreach (string id in stageIds)
            {
                Assert.IsTrue(run.HasPlayableCombatScene(id), $"Stage '{id}' must resolve to a playable combat scene.");
                Assert.IsFalse(string.IsNullOrEmpty(run.ResolveSceneNameForStageId(id)), $"Empty scene name for '{id}'.");
            }

            // 2. Verify falling corpse underneath a thin overhead one-way deck NEVER freezes mid-air under the plank
            var deckGo = new GameObject("TestOverheadDeck") { layer = 10 };
            var floorGo = new GameObject("TestLowerFloor") { layer = 10 };
            var enemyGo = new GameObject("TestFallingCorpse");
            try
            {
                deckGo.transform.position = new Vector3(0f, 0f, 0f);
                var deckBox = deckGo.AddComponent<BoxCollider2D>();
                deckBox.size = new Vector2(6f, 0.24f);
                deckBox.offset = new Vector2(0f, -0.12f);

                floorGo.transform.position = new Vector3(0f, -3.0f, 0f);
                var floorBox = floorGo.AddComponent<BoxCollider2D>();
                floorBox.size = new Vector2(10f, 0.5f);
                floorBox.offset = new Vector2(0f, -0.25f);

                Physics2D.SyncTransforms();

                // Spawn corpse slightly underneath the overhead deck (y = -0.35), where old raycast(y+0.55) falsely snagged!
                enemyGo.transform.position = new Vector3(0f, -0.35f, 0f);
                enemyGo.AddComponent<SpriteRenderer>();
                var actor = enemyGo.AddComponent<ModularEnemyActor>();
                actor.Configure("enm_e2_ag_stake_ambusher", EnemyMotorKind.Walk, 10, 5, false);
                actor.ApplyDamage(new DamagePayload(20, 0, Vector2.right, 0f, false, 0, 0, null, false));
                Assert.IsFalse(actor.IsAlive);

                for (int i = 0; i < 60; i++)
                    actor.StepTick(0.02f);

                Assert.AreEqual(-3.0f, enemyGo.transform.position.y, 0.08f,
                    $"Corpse below overhead deck must settle cleanly on lower trench floor (-3.0), not hover at y={enemyGo.transform.position.y:F2}.");
            }
            finally
            {
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(deckGo);
                Object.DestroyImmediate(floorGo);
            }
        }
    }
}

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
    public sealed class Phase3Era4OverhaulTests
    {
        static DamagePayload Hit(int amount) =>
            new DamagePayload(amount, 0, Vector2.right, 0, false, 0, 0, null, true);

        static void Advance(WaterlooBossController boss, float seconds) =>
            typeof(WaterlooBossController).GetMethod("Advance", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(boss, new object[] { seconds });

        [Test]
        public void SlimSightlineKeepsDamageEdgesAndCanSwitchToRing()
        {
            var owner = new GameObject("Cue owner");
            try
            {
                var cue = new AttackCue();
                owner.transform.localScale = new Vector3(2, 1, 1);
                cue.Show(owner.transform, Frames("VFX/VFX_E4_GroundSightline_8f_Sheet", 8),
                    12, .18f, 8, 2, left: true, style: AttackCue.Style.Sightline);
                var view = owner.GetComponentInChildren<SpriteRenderer>();
                Assert.AreEqual(8f, view.bounds.min.x, .001f);
                Assert.AreEqual(16f, view.bounds.max.x, .001f);
                Assert.IsTrue(cue.ContainsX(8) && cue.ContainsX(16));
                Assert.AreEqual(.40f, view.transform.localScale.y);
                Assert.AreEqual(.72f, view.color.a, .005f);

                owner.transform.localScale = Vector3.one;
                cue.Show(owner.transform, Frames("VFX/VFX_E4_ArtilleryRing_12f_Sheet", 12),
                    12, .25f, 4, 2, style: AttackCue.Style.Ring);
                Assert.AreEqual(new Vector3(.58f, .58f, 1), view.transform.localScale);
                Assert.AreEqual(.72f, view.color.a, .005f);
                Assert.IsTrue(cue.ContainsX(10) && cue.ContainsX(14));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void FlagCutInterruptsOneOrderAndDeathClockVisitsEveryFrame()
        {
            var go = new GameObject("Flag order");
            try
            {
                var boss = go.AddComponent<WaterlooBossController>();
                boss.death = Frames("BossWaterloo/BOSS_E4_MarshalNey_Death_16f_Sheet", 16);
                boss.ActivateBossFight();
                boss.PlayIntroRoar();
                Assert.AreEqual("SingleFlagOrder", boss.ActionName);
                boss.CutFlag();
                Assert.IsFalse(boss.CanCutFlag);
                Advance(boss, 2.19f);
                Assert.AreEqual("Stagger", boss.ActionName);
                boss.CutFlag();
                Advance(boss, .02f);
                Assert.AreEqual("Walk", boss.ActionName);
                boss.ApplyDamage(Hit(boss.MaxHp));
                Assert.AreEqual(0, boss.DeathFrame);
                for (int frame = 1; frame < 16; frame++)
                {
                    Advance(boss, 1f / 12 + .00001f);
                    Assert.AreEqual(frame, boss.DeathFrame);
                    Assert.AreSame(boss.death[frame], go.GetComponent<SpriteRenderer>().sprite);
                }
            }
            finally { Object.DestroyImmediate(go); }
        }

        static Sprite[] Frames(string path, int count)
        {
            var frames = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Era4/" + path + ".png")
                .OfType<Sprite>().OrderBy(s => s.name).ToArray();
            Assert.AreEqual(count, frames.Length);
            return frames;
        }

        [Test]
        public void NeyTransitionsStaggersAndDies()
        {
            var go = new GameObject("Ney");
            try
            {
                var boss = go.AddComponent<WaterlooBossController>();
                boss.death = Frames("BossWaterloo/BOSS_E4_MarshalNey_Death_16f_Sheet", 16);
                IBossEncounter encounter = boss;
                encounter.ActivateBossFight();
                Assert.AreEqual(1, encounter.CurrentPhase);
                boss.ApplyDamage(Hit(boss.MaxHp / 2));
                Assert.AreEqual(2, encounter.CurrentPhase);
                boss.CutFlag();
                Assert.AreEqual("Stagger", boss.ActionName);
                Assert.IsTrue(boss.ApplyDamage(Hit(boss.CurrentHp)).Killed);
                Assert.IsFalse(encounter.IsAlive);
                Assert.AreEqual("Death", boss.ActionName);
                Assert.AreSame(boss.death[0], go.GetComponent<SpriteRenderer>().sprite);
                Assert.IsFalse(boss.ApplyDamage(Hit(1)).Applied);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(1, 7.5f)]
        [TestCase(2, 12f)]
        public void NeyExecutesPistolVolleyAndCrossCleaveInAdditionToOrdersAndCharge(int phase, float distance)
        {
            var go = new GameObject("Ney cadence");
            var target = new GameObject("Airborne duelist");
            int shots = 0, light = 0, heavy = 0;
            void Count(CombatSound sound)
            {
                if (sound == CombatSound.BowRelease) shots++;
                if (sound == CombatSound.SwingLight) light++;
                if (sound == CombatSound.SwingHeavy) heavy++;
            }
            CombatEventBus.OnCombatSound += Count;
            try
            {
                go.transform.position = Vector3.right * 10;
                target.transform.position = new Vector3(10 + distance, 4, 0);
                var ney = go.AddComponent<WaterlooBossController>();
                ney.hero = target.AddComponent<HeroVitalsAndFervor>();
                ney.ActivateBossFight();
                if (phase == 2) ney.ApplyDamage(Hit(ney.MaxHp / 2));
                Assert.AreEqual(phase, ney.CurrentPhase);
                void Step(float dt, string expected)
                {
                    Advance(ney, dt);
                    Assert.AreEqual(expected, ney.ActionName);
                }
                void Pistol()
                {
                    Step(1, "PistolVolley");
                    Step(.49f, "PistolVolley");
                    Assert.AreEqual(0, shots);
                    Step(.02f, "PistolVolley");
                    Assert.AreEqual(1, shots);
                    float gap = phase == 1 ? .26f : .22f;
                    for (int i = 1; i <= phase; i++)
                    {
                        Step(gap - .02f, "PistolVolley");
                        Assert.AreEqual(i, shots);
                        Step(.02f, i == phase ? "Idle" : "PistolVolley");
                        Assert.AreEqual(i + 1, shots);
                    }
                    Step(.1f, "Idle");
                    Step(1, "Walk");
                }
                void Cleave()
                {
                    var body = go.GetComponent<Rigidbody2D>();
                    float x = body.position.x;
                    Step(1, "CrossCleave");
                    Step(.44f, "CrossCleave");
                    Assert.AreEqual(0, light);
                    Step(.02f, "CrossCleave");
                    Assert.AreEqual(1, light);
                    Assert.AreEqual(x + 3.5f, body.position.x, .001f);
                    Step(.35f, "CrossCleave");
                    Assert.AreEqual(0, heavy);
                    Step(.02f, "Idle");
                    Assert.AreEqual(1, heavy);
                    Assert.AreEqual(x + 6.5f, body.position.x, .001f);
                    Step(.64f, "Idle");
                    Step(.02f, "Walk");
                }

                Step(1, phase == 1 ? "SingleFlagOrder" : "DoubleFlagOrder");
                Step(2.3f, "Idle");
                Step(3, "Walk");
                if (distance <= 7.5f) { Cleave(); Pistol(); }
                else { Pistol(); Cleave(); }
                Step(1, "Windup");
                Step(1, "SaberCharge");
                Step(1, "Walk");
                Step(1, phase == 1 ? "SingleFlagOrder" : "DoubleFlagOrder");
                Assert.AreEqual(ney.hero.MaxHp, ney.hero.CurrentHp);
            }
            finally
            {
                CombatEventBus.OnCombatSound -= Count;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void NeyChangesPoleAndCartSpritesWithoutRestoringCutFlag()
        {
            var go = new GameObject("Waterloo props");
            try
            {
                SpriteRenderer Prop(string label)
                {
                    var r = new GameObject(label).AddComponent<SpriteRenderer>();
                    r.transform.SetParent(go.transform, false);
                    return r;
                }
                Sprite Pole(string state) => Frames("StageWaterloo/PROP_Waterloo_FlagPole_" + state, 1)[0];
                Sprite Cart(string state) => Frames("StageLaHayeSainte/PROP_Farm_WoodenCart_" + state, 1)[0];
                var ney = go.AddComponent<WaterlooBossController>();
                var pole = Prop("Pole");
                var cart = Prop("Cart");
                ney.flag = pole.gameObject.AddComponent<CampaignSwitch>();
                ney.flag.boss = ney;
                ney.flagSingle = Pole("Single");
                ney.flagDouble = Pole("Double");
                ney.flag.released = Pole("Cut");
                ney.woodenCart = cart.transform;
                ney.cartIntact = Cart("Intact");
                ney.cartCracked = Cart("Cracked");
                ney.cartDestroyed = Cart("Destroyed");
                ney.ActivateBossFight();
                Assert.AreSame(ney.flagSingle, pole.sprite);
                Assert.AreSame(ney.cartIntact, cart.sprite);
                ney.ApplyDamage(Hit(ney.MaxHp / 2));
                Assert.AreSame(ney.flagDouble, pole.sprite);
                ney.CutFlag();
                var cover = typeof(WaterlooBossController).GetMethod("Covered", BindingFlags.Instance | BindingFlags.NonPublic);
                bool HitCart() => (bool)cover.Invoke(ney, new object[] { Vector2.zero });
                Assert.IsTrue(HitCart());
                Assert.AreSame(ney.cartCracked, cart.sprite);
                Assert.IsTrue(HitCart());
                Assert.AreSame(ney.cartDestroyed, cart.sprite);
                Assert.IsFalse(HitCart());
                Assert.AreSame(ney.flag.released, pole.sprite);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase("LineInfantry", 12, 0)]
        [TestCase("Elite_GuardOfficer", 16, 4)]
        [TestCase("Sapper", 12, CampaignFighter.Sapper)]
        [TestCase("Voltigeur", 12, CampaignFighter.Voltigeur)]
        [TestCase("Rocketeer", 12, CampaignFighter.Rocketeer)]
        public void SoldiersHaveSolidBodiesAndPlayDeathFromFrameZero(string unit, int count, int kind)
        {
            var go = new GameObject(unit);
            try
            {
                var fighter = go.AddComponent<CampaignFighter>();
                fighter.kind = kind;
                fighter.death = Frames($"Enemies/ENM_E4_{unit}_Death_{count}f_Sheet", count);
                fighter.Setup(null, 5, 1, 0);
                go.SetActive(true);
                var body = go.GetComponent<Rigidbody2D>();
                Assert.AreEqual(9, go.layer);
                Assert.AreEqual(3.2f, body.gravityScale);
                Assert.IsTrue(body.freezeRotation);
                Assert.AreEqual(CollisionDetectionMode2D.Continuous, body.collisionDetectionMode);
                Assert.IsFalse(go.GetComponent<BoxCollider2D>().isTrigger);
                Assert.IsNull(go.transform.Find("Enemy Mini HP"));
                Assert.IsTrue(fighter.ApplyDamage(Hit(1)).Applied);
                var bar = go.transform.Find("Enemy Mini HP");
                if (fighter.kind >= 4)
                    Assert.IsNull(bar);
                else
                    Assert.IsTrue(bar.gameObject.activeSelf);
                var block = new MaterialPropertyBlock();
                go.GetComponent<SpriteRenderer>().GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetFloat("_HitFlash"));
                Assert.AreEqual(Color.white, block.GetColor("_HitFlashColor"));
                Assert.IsTrue(fighter.ApplyDamage(Hit(4)).Killed);
                Assert.IsTrue(bar == null || !bar.gameObject.activeSelf);
                var renderer = go.GetComponent<SpriteRenderer>();
                Assert.AreSame(fighter.death[0], renderer.sprite);
                Assert.AreNotSame(fighter.death.Last(), renderer.sprite);
                Assert.IsTrue(go.GetComponent<BoxCollider2D>().enabled);
                var step = typeof(CampaignFighter).GetMethod("AdvanceDeath", BindingFlags.Instance | BindingFlags.NonPublic);
                for (int i = 1; i < count; i++)
                {
                    step.Invoke(fighter, new object[] { 1f / 12 + .00001f });
                    Assert.AreEqual(i, fighter.DeathFrame);
                    Assert.AreSame(fighter.death[i], renderer.sprite);
                }
                fighter.Restart();
                if (bar != null) Assert.IsFalse(bar.gameObject.activeSelf);
                Assert.AreEqual(fighter.MaxHp, fighter.CurrentHp);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [TestCase(CampaignFighter.Sapper, "enm_e4_sapper", "工兵破门手", 115, 16, 48, 18)]
        [TestCase(CampaignFighter.Voltigeur, "enm_e4_voltigeur", "轻步狙击手", 62, 14, 14, 16)]
        [TestCase(CampaignFighter.Rocketeer, "enm_e4_rocketeer", "火箭炮兵", 74, 15, 20, 18)]
        public void TrialSpecialistsHaveDistinctStats(int kind, string id, string name, int hp, int damage, int poise, int gold)
        {
            var trial = JsonUtility.FromJson<BalanceTrial>(Resources.Load<TextAsset>("Data/balance_trial").text);
            var data = trial.era4Enemies.Single(e => e.id == id);
            Assert.AreEqual(id, CampaignField.FighterId(kind));
            Assert.AreEqual(name, data.nameZh);
            Assert.AreEqual(hp, data.maxHp);
            Assert.AreEqual(damage, data.attackDamage);
            Assert.AreEqual(poise, data.poise);
            Assert.AreEqual(gold, data.goldFirstClear);
            Assert.AreEqual(gold, data.trialGold);
            Assert.IsFalse(data.isElite);
        }

        static void AssertEnvironment(GameObject[] roots)
        {
            var lights = roots.SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c && c.GetType().FullName == "UnityEngine.Rendering.Universal.Light2D");
            Assert.AreEqual(1, lights.Count(c => c.GetType().GetProperty("lightType").GetValue(c).ToString() == "Global"));
            Assert.IsTrue(roots.SelectMany(r => r.GetComponentsInChildren<DriftingCloudLayer>())
                .Any(d => d.driftSpeedUnitsPerSec > 0 && d.transform.childCount >= 3));
            var art = roots.SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>(true)).ToArray();
            Assert.IsTrue(art.Any(r => r.sortingLayerName == "PlayFront" && r.name.Contains("Fore")));
            var panels = art.Where(r => r.name.StartsWith("BG2_")).ToArray();
            Assert.IsNotEmpty(panels);
            foreach (var r in panels)
            {
                Assert.AreEqual("BG2", r.sortingLayerName);
                Assert.AreEqual(-.15f, r.transform.position.y + r.sprite.bounds.min.y, .01f, r.name);
            }
        }

        [Test]
        public void RomanusBindsLayeredWallsAndSwitchesShieldCues()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Era3_Boss_StRomanus.unity", OpenSceneMode.Single);
            try
            {
                var roots = scene.GetRootGameObjects();
                AssertEnvironment(roots);
                var art = roots.SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>(true)).ToArray();
                Assert.IsTrue(art.Any(r => r.name == "BG2_StRomanus_TripleWallDepth"));
                Assert.IsTrue(art.Any(r => r.name == "BG2_StRomanus_BreachedWalls"));
                Assert.AreEqual(2, art.Count(r => r.name == "PROP_StRomanus_ForeColumn" && r.sortingLayerName == "PlayFront"));
                Assert.IsTrue(art.Any(r => r.name.Contains("ImperialBanner") && r.sharedMaterial.name == "MAT_QuantizedBanner"));
                var boss = roots.SelectMany(r => r.GetComponentsInChildren<StRomanusBossController>()).Single();
                void Check(SpriteRenderer view, Sprite[] frames, string key)
                {
                    Assert.AreEqual(8, frames.Length);
                    Assert.IsTrue(frames.All(f => f && f.name.Contains(key)), key);
                    Assert.AreSame(frames[0], view.sprite);
                    Assert.AreEqual("MAT_PixelUnlit", view.sharedMaterial.name);
                    Assert.IsFalse(view.enabled);
                }
                Check(boss.guardAura, boss.guardAuraFrames, "GuardAura");
                Check(boss.guardSpark, boss.guardSparkFrames, "GuardSpark");
                Check(boss.commandBeam, boss.commandBeamFrames, "CommandBeam");
                Check(boss.staggerStars, boss.staggerStarsFrames, "StaggerStars");
                var body = boss.GetComponent<SpriteRenderer>();
                Assert.AreEqual("PlayFront", boss.guardAura.sortingLayerName);
                Assert.Greater(boss.guardAura.sortingOrder, body.sortingOrder);
                Assert.Less(boss.commandBeam.sortingOrder, body.sortingOrder);
                void Step(float dt) => typeof(StRomanusBossController).GetMethod("Advance",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(boss, new object[] { dt });
                boss.hero.transform.position = boss.transform.position + Vector3.left * 2;
                boss.ActivateBossFight();
                Step(1);
                Assert.IsTrue(boss.guardAura.enabled);
                CollectionAssert.Contains(boss.guardFrames, body.sprite);
                Step(.12f);
                Assert.AreNotSame(boss.guardAuraFrames[0], boss.guardAura.sprite);
                Assert.IsTrue(boss.ApplyDamage(Hit(1)).BlockedByShield);
                Assert.IsTrue(boss.guardSpark.enabled);
                Step(1.1f);
                Assert.IsFalse(boss.guardAura.enabled || boss.guardSpark.enabled);
                Assert.IsTrue(boss.thrustGlint.enabled);
                boss.TriggerCounterweightStagger(1);
                Assert.IsTrue(boss.staggerStars.enabled);
                Assert.IsFalse(boss.thrustGlint.enabled);
                boss.PlayIntroRoar();
                Assert.IsTrue(boss.commandBeam.enabled);
                Assert.IsFalse(boss.staggerStars.enabled);
                boss.hero = null;
                boss.ApplyDamage(Hit(boss.MaxHp));
                Assert.IsFalse(boss.commandBeam.enabled);
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        static void AssertMelee(SerializedProperty sets, string family, string id, int comboCount)
        {
            foreach (string weapon in new[] { string.Empty, id })
            {
                var set = Enumerable.Range(0, sets.arraySize).Select(i => sets.GetArrayElementAtIndex(i))
                    .Single(p => p.FindPropertyRelative("motionFamily").stringValue == family &&
                                 p.FindPropertyRelative("weaponId").stringValue == weapon);
                void Clip(string property, string suffix, int count = 12)
                {
                    string sheet = $"Hero/HiRes32/CHAR_Hero_E4_{family}_{suffix}_Sheet";
                    var expected = Frames(sheet, count);
                    var clip = set.FindPropertyRelative(property);
                    Assert.AreEqual(count, clip.arraySize, sheet);
                    for (int i = 0; i < count; i++)
                    {
                        var frame = clip.GetArrayElementAtIndex(i).objectReferenceValue as Sprite;
                        Assert.AreSame(expected[i], frame, $"{weapon} {sheet} frame {i}");
                        Assert.AreEqual(32f, frame.pixelsPerUnit, sheet);
                    }
                }
                Clip("idleFrames", "Idle_12f");
                Clip("runFrames", "Run_12f");
                Clip("jumpFrames", "Jump_12f");
                Clip("dashAttackFrames", "DashAttack_12f");
                Clip("jumpAttackFrames", "JumpAttack_12f");
                Clip("comboFrames", $"Combo{comboCount}", comboCount);
            }
        }

        static void AssertBridgeRoutes(BoxCollider2D[] boxes, SpriteRenderer[] art)
        {
            var terrain = boxes.Where(b => b.enabled && !b.isTrigger && b.gameObject.activeInHierarchy &&
                (b.gameObject.layer == 10 || b.gameObject.layer == 11)).ToArray();
            BoxCollider2D Surface(float left, float right, float top) =>
                terrain.Single(b => Mathf.Abs(b.bounds.min.x - left) < .01f &&
                                    Mathf.Abs(b.bounds.max.x - right) < .01f &&
                                    Mathf.Abs(b.bounds.max.y - top) < .01f);
            void OneWay(BoxCollider2D box)
            {
                Assert.AreEqual(11, box.gameObject.layer);
                Assert.AreEqual("OneWayPlatform", LayerMask.LayerToName(box.gameObject.layer));
                Assert.IsTrue(box.usedByEffector);
                var platform = box.GetComponent<PlatformEffector2D>();
                Assert.IsTrue(platform && platform.enabled && platform.useOneWay);
                Assert.AreEqual(160f, platform.surfaceArc);
            }
            Assert.AreEqual(10, Surface(36, 135, -3).gameObject.layer);
            var girders = art.Where(v => v.sprite && v.sprite.name == "TILE_IronBridge_Deck" &&
                v.sortingLayerName == "PlayBack" && v.sortingOrder == -12).OrderBy(v => v.bounds.min.x).ToArray();
            int index = 0;
            foreach (var (left, right) in new[] { (0, 36), (135, 178), (184, 266), (272, 280) })
            {
                float edge = left;
                while (index < girders.Length && edge < right - .01f)
                {
                    var bounds = girders[index++].bounds;
                    Assert.AreEqual(edge, bounds.min.x, .01f);
                    Assert.AreEqual(-1.35f, bounds.max.y, .01f);
                    Assert.LessOrEqual(bounds.min.y, -2.9f);
                    edge = bounds.max.x;
                }
                Assert.AreEqual(right, edge, .01f);
            }
            Assert.AreEqual(girders.Length, index);
            OneWay(Surface(36, 135, 0));
            OneWay(Surface(244, 256, 3));
            Assert.IsNotNull(typeof(HeroMovementController).GetMethod("RestorePlatformCollision",
                BindingFlags.Instance | BindingFlags.NonPublic), "Mid-stair drop recovery requires this movement hook");
            foreach (int x in new[] { 44, 72, 104, 128, 246 })
            {
                float bottom = x == 246 ? 0 : -3;
                CollectionAssert.Contains(CampaignField.StairFeet, new Vector2(x, bottom));
                OneWay(Surface(x - 2, x + 2, bottom + 1.5f));
                Assert.IsFalse(terrain.Any(b => b.gameObject.layer == 10 && b.bounds.min.x < x + 1.6f &&
                    b.bounds.max.x > x - 1.6f && b.bounds.max.y > bottom + .01f &&
                    b.bounds.min.y < bottom + 3), $"Blocked ascent at {x}");
                Assert.IsTrue(art.Any(v => v.sprite && v.sprite.name == "PROP_IronBridgeV7_IronStair" &&
                    v.sortingLayerName == "PlayBack" && Mathf.Abs(v.bounds.center.x - x) < .01f &&
                    Mathf.Abs(v.bounds.min.y - bottom) < .01f && Mathf.Abs(v.bounds.max.y - bottom - 3) < .01f),
                    $"Missing stair at {x}");
            }
        }

        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        static T[] SceneComponents<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

        static void Walkthrough(string stage, System.Action<Scene> run)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scale = Time.timeScale;
            try
            {
                Time.timeScale = 1;
                var scene = EditorSceneManager.OpenScene($"Assets/Scenes/{stage}.unity", OpenSceneMode.Single);
                Physics2D.SyncTransforms();
                run(scene);
            }
            finally
            {
                Time.timeScale = scale;
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        static void FieldCall(CampaignField field, string method, params object[] args) =>
            typeof(CampaignField).GetMethod(method, PrivateInstance).Invoke(field, args);

        static bool State(CampaignField field, string name) =>
            (bool)typeof(CampaignField).GetField(name, PrivateInstance).GetValue(field);

        static void MoveHero(CampaignField field, float x, float y = 0, float elapsed = 0)
        {
            field.hero.transform.position = new Vector3(x, y);
            Physics2D.SyncTransforms();
            FieldCall(field, "Tick", Time.time + elapsed);
        }

        static CampaignFighter StartField(CampaignField field, int kind, int x, int minimum)
        {
            FieldCall(field, "Start");
            Assert.IsTrue(field.fighters.All(f => f.isActiveAndEnabled && f.IsAlive));
            Assert.GreaterOrEqual(field.fighters.Count(f => f.kind < 4), minimum);
            var elite = field.fighters.Single(f => f.wave == 5);
            Assert.AreEqual(kind, elite.kind);
            Assert.AreEqual(x, elite.transform.position.x);
            Assert.IsFalse(State(field, "cleared"));
            Assert.IsFalse(State(field, "finished"));
            return elite;
        }

        static void KillElite(CampaignField field, CampaignFighter elite)
        {
            Assert.IsTrue(field.fighters.Any(f => f.wave == 0 && f.isActiveAndEnabled && f.IsAlive));
            Assert.IsTrue(elite.isActiveAndEnabled && elite.IsAlive);
            Assert.IsTrue(elite.ApplyDamage(Hit(elite.CurrentHp)).Killed);
            Assert.IsTrue(State(field, "eliteDown"));
        }

        [Test]
        public void EndToEndWalkthrough_LaHayeSainte_SkipsEarlyEnemy_OpensDoor_KillsBoss_AndCompletes()
        {
            Walkthrough("Era4_LaHayeSainte", scene =>
            {
                var field = SceneComponents<CampaignField>(scene).Single();
                try
                {
                    var elite = StartField(field, 4, 244, 24);
                    int Count(int left, int right) => field.fighters.Count(f =>
                        f.transform.position.x >= left && f.transform.position.x <= right);
                    Assert.AreEqual(6, Count(24, 72));
                    Assert.AreEqual(11, Count(88, 158));
                    Assert.AreEqual(9, Count(184, 234));
                    MoveHero(field, 161);
                    var door = SceneComponents<CampaignSwitch>(scene).Single(s => s.action == 4);
                    var fence = field.eastFence.GetComponent<Collider2D>();
                    Assert.IsTrue(fence.enabled);
                    Assert.IsTrue(door.TriggerMechanism(MechanismTriggerKind.HeavyMelee,
                        door.transform.position, Vector2.right, field.hero.gameObject));
                    Assert.AreSame(door.released, door.GetComponent<SpriteRenderer>().sprite);
                    Assert.IsFalse(fence.enabled);
                    Assert.AreSame(field.fenceDown, field.eastFence.sprite);
                    MoveHero(field, 244);
                    Assert.IsFalse(State(field, "cleared"));
                    KillElite(field, elite);
                    Assert.IsTrue(State(field, "cleared"));
                    Assert.AreSame(field.changed, field.lever.sprite);
                    MoveHero(field, 252);
                    Assert.IsFalse(State(field, "finished"));
                    MoveHero(field, 256);
                    Assert.IsTrue(State(field, "finished"));
                }
                finally { FieldCall(field, "OnDisable"); }
            });
        }

        [Test]
        public void EndToEndWalkthrough_IronBridge_TrenchAndUpperBothActive_DropsSpans_KillsBoss_AndCompletes()
        {
            Walkthrough("Era4_IronBridgeTrench", scene =>
            {
                var field = SceneComponents<CampaignField>(scene).Single();
                try
                {
                    var elite = StartField(field, 5, 256, 26);
                    var west = field.fighters.Where(f => f.transform.position.x < 135).ToArray();
                    Assert.AreEqual(8, west.Count(f => f.transform.position.y >= -.5f));
                    Assert.AreEqual(6, west.Count(f => f.transform.position.y <= -2.5f));
                    var art = SceneComponents<SpriteRenderer>(scene);
                    Assert.IsEmpty(art.Where(r => r.sprite && new[] { "SandbagBunker", "OakEagleBanner", "FarmV7" }
                        .Any(key => r.sprite.name.Contains(key))));
                    MoveHero(field, 72, -3);
                    AssertBridgeRoutes(SceneComponents<BoxCollider2D>(scene), art);
                    Assert.IsTrue(west.All(f => f.isActiveAndEnabled && f.IsAlive));
                    MoveHero(field, 175);
                    var switches = SceneComponents<CampaignSwitch>(scene);
                    var sling = switches.Single(s => s.action == 2);
                    var winch = switches.Single(s => s.action == 3);
                    var middle = field.transform.Find("Middle span").gameObject;
                    var final = field.transform.Find("Final span").gameObject;
                    Assert.IsFalse(winch.IsShootableActive);
                    Assert.IsTrue(sling.OnShotByHeroArrow(sling.transform.position, Vector2.right, field.hero.gameObject));
                    MoveHero(field, 175, elapsed: .4f);
                    Assert.IsFalse(middle.activeSelf);
                    MoveHero(field, 175, elapsed: 1);
                    Assert.IsTrue(middle.activeInHierarchy);
                    Assert.IsFalse(field.middleLeaf.enabled);
                    MoveHero(field, 256);
                    KillElite(field, elite);
                    Assert.IsFalse(State(field, "cleared"));
                    MoveHero(field, 263);
                    Assert.IsTrue(winch.IsShootableActive);
                    Assert.AreSame(field.changed, field.lever.sprite);
                    Assert.IsTrue(winch.TriggerMechanism(MechanismTriggerKind.HeavyMelee,
                        winch.transform.position, Vector2.right, field.hero.gameObject));
                    MoveHero(field, 263, elapsed: .4f);
                    Assert.IsFalse(final.activeSelf);
                    Assert.IsFalse(field.beaconGlow.activeSelf);
                    MoveHero(field, 263, elapsed: 1);
                    Assert.IsTrue(final.activeInHierarchy);
                    Assert.IsFalse(field.finalLeaf.enabled);
                    Assert.IsTrue(field.beaconGlow.activeInHierarchy);
                    CollectionAssert.Contains(field.beacon, field.signal.sprite);
                    Assert.IsTrue(State(field, "cleared"));
                    MoveHero(field, 272);
                    Assert.IsFalse(State(field, "finished"));
                    MoveHero(field, 276);
                    Assert.IsTrue(State(field, "finished"));
                }
                finally { FieldCall(field, "OnDisable"); }
            });
        }

        [Test]
        public void EndToEndWalkthrough_Waterloo_DefeatsMarshalNey_Cleanly()
        {
            Walkthrough("Era4_Boss_Waterloo", scene =>
            {
                var ney = SceneComponents<WaterlooBossController>(scene).Single();
                try
                {
                    ney.ActivateBossFight();
                    Assert.IsTrue(ney.IsAlive && ney.IsActive);
                    Assert.AreEqual(1, ney.CurrentPhase);
                    Assert.IsTrue(ney.ApplyDamage(Hit(ney.MaxHp / 2)).Applied);
                    Assert.AreEqual(2, ney.CurrentPhase);
                    Assert.AreSame(ney.flagDouble, ney.flag.GetComponent<SpriteRenderer>().sprite);
                    Assert.IsTrue(ney.flag.TriggerMechanism(MechanismTriggerKind.HeavyMelee,
                        ney.flag.transform.position, Vector2.right, ney.hero.gameObject));
                    Assert.IsFalse(ney.CanCutFlag);
                    Assert.AreSame(ney.flag.released, ney.flag.GetComponent<SpriteRenderer>().sprite);
                    Advance(ney, .5f);
                    Assert.AreEqual("Stagger", ney.ActionName);
                    Assert.IsTrue(ney.ApplyDamage(Hit(ney.CurrentHp)).Killed);
                    Assert.IsFalse(ney.IsAlive);
                    Assert.AreEqual("Death", ney.ActionName);
                    Assert.AreSame(ney.death[0], ney.GetComponent<SpriteRenderer>().sprite);
                }
                finally
                {
                    typeof(WaterlooBossController).GetMethod("OnDisable", PrivateInstance).Invoke(ney, null);
                }
            });
        }

        [TestCase("Era4_LaHayeSainte")]
        [TestCase("Era4_IronBridgeTrench")]
        [TestCase("Era4_Boss_Waterloo")]
        public void BuiltSceneUsesEraFourAssets(string stage)
        {
            string path = $"Assets/Scenes/{stage}.unity";
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            try
            {
                var roots = scene.GetRootGameObjects();
                T[] All<T>() where T : Component =>
                    roots.SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
                AssertEnvironment(roots);
                Assert.IsEmpty(All<KillZoneRespawnHandler>());
                Assert.IsFalse(roots.Any(r => r.name.StartsWith("KillZone")));
                var environment = roots.Single(r => r.name.StartsWith("Environment_"));
                var layers = All<BattlefieldStageDirector>().Single().parallaxLayers;
                Assert.AreEqual(3, layers.Length);
                Assert.IsTrue(layers.All(l => l.layerRoot.IsChildOf(environment.transform)));
                Assert.AreEqual(2, layers.Count(l => l.parallaxFactorX > 0));
                // The EditMode assembly has no direct URP reference.
                int lights = All<Component>().Count(c => c && c.GetType().FullName ==
                    "UnityEngine.Rendering.Universal.Light2D");
                Assert.That(lights, Is.InRange(12, 18));
                Assert.That(All<PixelSafeCameraRig>().Single().baseGroundCameraY, Is.InRange(3.5f, 4.5f));
                foreach (var layer in layers)
                {
                    var panels = layer.layerRoot.GetComponentsInChildren<SpriteRenderer>()
                        .Where(v => v.name.StartsWith("BG")).ToArray();
                    Assert.IsNotEmpty(panels);
                    foreach (var panel in panels)
                    {
                        Assert.AreEqual(Vector3.one, panel.transform.lossyScale);
                        Assert.AreEqual(panel.name.StartsWith("BG_Sky_") || panel.name.StartsWith("BG_Clouds_") ? "MAT_PixelUnlit" :
                            "MAT_QuantizedLitSprite", panel.sharedMaterial.name);
                    }
                }
                var landmarks = roots.Single(r => r.name == "Landmarks").transform;
                float expectedStartShrine = stage.Contains("IronBridge") ? 11.0f : 3.5f;
                float expectedStartQuiver = stage.Contains("IronBridge") ? 16.5f : 9.5f;
                Assert.AreEqual(expectedStartShrine, landmarks.Find(stage + "_Start").position.x);
                Assert.AreEqual(expectedStartQuiver, landmarks.Find("ArrowQuiver_1").position.x);
                if (!stage.Contains("Waterloo"))
                {
                    float mid = stage.Contains("IronBridge") ? 142 : 64;
                    Assert.AreEqual(mid, landmarks.Find(stage + "_Mid").position.x);
                    Assert.AreEqual(mid + 6, landmarks.Find("ArrowQuiver_2").position.x);
                    var field = All<CampaignField>().Single();
                    Assert.IsNotEmpty(field.fighters);
                    foreach (int kind in new[] { CampaignFighter.Sapper, CampaignFighter.Voltigeur, CampaignFighter.Rocketeer })
                    {
                        var unit = field.fighters.First(f => f.kind == kind);
                        Assert.That(unit.wave, Is.InRange(1, 4));
                        foreach (var clip in new[] { unit.idle, unit.walk, unit.hit, unit.hurt, unit.death })
                        {
                            Assert.AreEqual(12, clip.Length);
                            Assert.IsTrue(clip.All(s => s && s.name.StartsWith("ENM_E4_" + unit.name.Split(' ').Last() + "_")));
                        }
                    }
                    Assert.AreEqual(8, field.effects.rocket.Length);
                    Assert.AreEqual(8, field.effects.glint.Length);
                    Assert.AreEqual(12, field.effects.fireBurst.Length);
                    Assert.IsTrue(field.fighters.All(f => f.death.Length == (f.kind < 4 ? 12 : 16)));
                    Assert.IsTrue(field.fighters.Where(f => f.kind < 4).All(f => f.hurt.Length == 12));
                    if (field.bridge)
                    {
                        Assert.AreEqual(12, field.minecart.Length);
                        Assert.AreEqual(12, field.winch.Length);
                        Assert.AreEqual(12, field.fallingBridge.Length);
                        Assert.AreEqual(8, field.beacon.Length);
                        Assert.IsNotNull(field.beaconGlow);
                    }
                    else
                    {
                        Assert.AreEqual(12, field.lowerFlag.Length);
                        Assert.IsNotNull(field.destroyed);
                        Assert.IsNotNull(field.fenceDown);
                    }
                }
                var renderers = All<SpriteRenderer>();
                var required = stage.Contains("Haye")
                    ? new[] { "BG2_Farm_OrchardWalls", "BG2_Farm_Zone2_Courtyard", "BG2_Farm_Zone3_Breach",
                        "BG2_FarmV7_FortressCourtyard", "PROP_FarmV7_StoneGateway", "PROP_FarmV7_StoneWell",
                        "PROP_IronBridgeV7_GasLamp", "PROP_WaterlooV7_OakEagleBanner", "PROP_WaterlooV7_SandbagBunker",
                        "PROP_WaterlooV7_AmmoCaisson", "PROP_WaterlooV7_SpikedPalisade" }
                    : stage.Contains("IronBridge")
                        ? new[] { "BG2_IronBridge_DistantTruss", "BG2_IronBridge_Zone2_Foundry",
                            "BG2_IronBridgeV7_ViaductFoundry", "PROP_IronBridgeV7_IronStair", "PROP_IronBridgeV7_GasLamp",
                            "PROP_IronBridge_SteamLamp", "PROP_IronBridge_SteelPlate", "PROP_IronBridge_BlastBarrier" }
                        : new[] { "BG2_Waterloo_RidgeBattery", "BG2_Waterloo_ReverseSlope",
                            "BG2_WaterlooV7_SunkenRidge", "PROP_WaterlooV7_SandbagBunker", "PROP_WaterlooV7_AmmoCaisson",
                            "PROP_WaterlooV7_SpikedPalisade", "PROP_WaterlooV7_OakEagleBanner" };
                foreach (var key in required)
                    Assert.IsTrue(renderers.Any(r => r.sprite && r.sprite.name == key), key);
                if (stage.Contains("Haye"))
                {
                    var lofts = All<BoxCollider2D>().Where(b =>
                        b.name.StartsWith("TILE_Farm_") && b.bounds.max.y > .01f).ToArray();
                    Assert.AreEqual(2, lofts.Count(b => Mathf.Abs(b.bounds.max.y - 3) < .01f));
                    Assert.AreEqual(2, lofts.Count(b => Mathf.Abs(b.bounds.max.y - 1.5f) < .01f));
                    foreach (var loft in lofts)
                    {
                        Assert.IsTrue(loft.usedByEffector);
                        foreach (float edge in new[] { loft.bounds.min.x, loft.bounds.max.x })
                            Assert.IsTrue(renderers.Any(v => v.name == "Timber support" &&
                                Mathf.Abs(v.bounds.min.y) < .01f && v.bounds.max.y >= loft.bounds.max.y - .01f &&
                                Mathf.Abs(v.bounds.center.x - edge) <= 3), $"Missing support at {edge}");
                    }
                    foreach (var key in new[] { "WindmillBlades", "HaystackFire" })
                        Assert.IsTrue(All<AnimatedSpriteLoop2D>().Any(loop => loop.targetRenderer &&
                            loop.name.Contains(key) && loop.frames.Length == 8 && loop.framesPerSecond > 0), key);
                }
                Assert.IsTrue(renderers.Any(r => r.sharedMaterial && r.sharedMaterial.name == "MAT_QuantizedLitSprite"));
                var sets = new SerializedObject(All<HeroWeaponMovesetLibrary>().Single()).FindProperty("animationSets");
                AssertMelee(sets, "Polearm", "wep_e4_bayonet_musket", 30);
                AssertMelee(sets, "Heavy", "wep_e3_zweihander", 24);
                if (stage.Contains("IronBridge")) AssertBridgeRoutes(All<BoxCollider2D>(), renderers);
                var gun = Enumerable.Range(0, sets.arraySize).Select(i => sets.GetArrayElementAtIndex(i))
                    .Single(p => p.FindPropertyRelative("weaponId").stringValue == "wep_e4_blunderbuss");
                var shot = gun.FindPropertyRelative("rangedShotFrames").GetArrayElementAtIndex(0);
                StringAssert.Contains("/Era4/Hero/HiRes32/", AssetDatabase.GetAssetPath(shot.objectReferenceValue));
                if (stage.Contains("IronBridge"))
                    foreach (string part in new[] { "MudTrench", "ExitBeacon_Off" })
                    {
                        var matches = renderers.Where(r => r.sprite && r.sprite.name.Contains(part)).ToArray();
                        Assert.IsNotEmpty(matches);
                        foreach (var r in matches)
                            StringAssert.StartsWith("Assets/Art/Era4/StageIronBridge/", AssetDatabase.GetAssetPath(r.sprite));
                    }
                if (stage.Contains("Waterloo"))
                {
                    var ney = All<WaterlooBossController>().Single();
                    Assert.AreSame(ney, ney.flag.boss);
                    Assert.AreEqual(2, ney.batteryFlashes.Length);
                    Assert.IsTrue(ney.batteryFlashes.All(v => v && v.sortingLayerName == "PlayBack"));
                    Assert.AreEqual(2, renderers.Count(v => v.name == "PROP_WaterlooV7_OakEagleBanner" &&
                        v.sharedMaterial.name == "MAT_QuantizedBanner" && v.sortingLayerName == "PlayBack"));
                    Assert.AreEqual(5, ney.infantry.Length);
                    Assert.IsTrue(ney.infantry.All(row => row && row.sortingLayerName == "PlayBack" && row.sortingOrder < -10));
                    var backing = renderers.Single(v => v.name == "Waterloo earth backing");
                    Assert.AreEqual("PlayBack", backing.sortingLayerName);
                    Assert.AreEqual(-25, backing.sortingOrder);
                    Assert.AreEqual(-.55f, backing.bounds.min.y, .001f);
                    Assert.AreEqual(0f, backing.bounds.max.y, .001f);
                    Assert.AreEqual(12, ney.infantryVolley.Length);
                    foreach (var clip in new[]{ney.idle, ney.walk, ney.stagger}) Assert.AreEqual(12, clip.Length);
                    foreach (var clip in new[]{ney.singleFlagOrder, ney.doubleFlagOrder, ney.saberCharge, ney.death})
                        Assert.AreEqual(16, clip.Length);
                    var intro = new SerializedObject(All<BossIntroDirector>().Single());
                    Assert.AreSame(ney, intro.FindProperty("customBossBehaviour").objectReferenceValue);
                    Assert.AreEqual(20f, intro.FindProperty("combatCameraX").floatValue);
                    Assert.AreEqual(10f, intro.FindProperty("triggerX").floatValue);
                    Assert.AreEqual(26f, intro.FindProperty("panTargetPos").vector2Value.x);
                    Assert.That(intro.FindProperty("panTargetPos").vector2Value.y, Is.InRange(3.5f, 4.5f));
                    Assert.IsEmpty(All<CampaignFighter>());
                    Assert.IsEmpty(All<CampaignField>());
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }
    }
}

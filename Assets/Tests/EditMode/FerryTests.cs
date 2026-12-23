using System.Linq;
using System.Reflection;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using EpochOfWar.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Tests.EditMode
{
    public class FerryTests
    {
        [TestCase(0,true)]
        [TestCase(1,true)]
        [TestCase(2,true)]
        [TestCase(0,false)]
        [TestCase(1,false)]
        [TestCase(2,false)]
        public void TrainingTableSurvivesReload(int first,bool requisition)
        {
            var p=new FerryProgress{step=22,preference=first};
            Assert.False(p.Roll());
            Assert.False(p.Ignite(false,true,true,true));
            Assert.False(p.Ignite(true,false,true,true));
            Assert.False(p.Ignite(true,true,false,true));
            Assert.False(p.Ignite(true,true,true,false));
            Assert.True(p.Ignite(true,true,true,true));
            Assert.False(p.Ignite(true,true,true,true));
            for(int i=1;i<=4;i++)
            {
                Assert.True(p.Roll());
                Assert.False(p.Roll());
                if(i==2) Assert.AreEqual(first,p.Node);
                p=JsonUtility.FromJson<FerryProgress>(JsonUtility.ToJson(p));
                Assert.True(p.Resolve(requisition));
                Assert.False(p.Resolve());
                if(i==1) Assert.AreEqual(210,p.gold);
            }
            Assert.False(p.Roll());
            Assert.True(p.salve && p.upgraded==1);
            Assert.AreEqual(requisition?165:95,p.gold);
            Assert.AreEqual(requisition?5:3,p.smoke);
        }

        [TestCase(4f, 0f)]
        [TestCase(6f, 1.25f)]
        [TestCase(7f, 1.25f)]
        [TestCase(8.25f, 1.25f)]
        [TestCase(10.5f, 2.7f)]
        [TestCase(12f, 2.7f)]
        [TestCase(17f, 2.7f)]
        [TestCase(20f, 2.7f)]
        [TestCase(22f, 0f)]
        public void CourierStopsOnDecks(float x, float y)
        {
            Assert.AreEqual(y, FerryDirector.CourierPosition(x).y, .001f);
            Assert.Greater(FerryDirector.CourierPosition(9.5f).y, 2f);
        }

        [Test]
        public void FerryHasIsolatedTrainingComponents()
        {
            if (!Application.isBatchMode) Assert.Ignore("Single scene validation runs in batch mode.");
            var previous=EditorSceneManager.GetSceneManagerSetup();
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Tutorial_Ferry.unity",OpenSceneMode.Single);
            try
            {
                var go=System.Array.Find(scene.GetRootGameObjects(),r=>r.GetComponent<FerryDirector>());
                Assert.IsNotNull(go);
                var d=go.GetComponent<FerryDirector>();
                Assert.IsTrue(d.hero && d.west && d.east && d.messenger);
                Assert.IsFalse(d.west.activeSelf || d.east.activeSelf);
                Assert.AreEqual(17,d.GetComponentsInChildren<FerryTarget>(true).Length);
                Assert.AreEqual(4f,d.messenger.position.x,0.01f);
                Assert.AreEqual(0f,d.messenger.position.y,0.01f);

                // CombatHudController must stay alive on the hero; no legacy Ares statue savepoint may remain.
                Assert.IsNotNull(d.hero.GetComponent<CombatHudController>());
                foreach(var root in scene.GetRootGameObjects())
                    Assert.IsNull(root.GetComponentInChildren<AresStatueSavepoint>(true));

                // Zero legacy IMGUI: no OnGUI method on FerryDirector (including its FerryOverlay partial).
                Assert.IsNull(typeof(FerryDirector).GetMethod("OnGUI",
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic));

                // V5 Ferry art kit, forged materials and uniform scale.
                var renderers=scene.GetRootGameObjects()
                    .SelectMany(r=>r.GetComponentsInChildren<SpriteRenderer>(true)).ToArray();
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("BG_Sky_FerryDusk") &&
                    r.sharedMaterial && r.sharedMaterial.name=="MAT_PixelUnlit"));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("BG3_Ferry_AegeanCliffs") &&
                    r.sharedMaterial && r.sharedMaterial.name=="MAT_QuantizedLitSprite"));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("BG2_Ferry_HarborColonnade") &&
                    r.sharedMaterial && r.sharedMaterial.name=="MAT_QuantizedLitSprite"));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("TILE_Ferry_StoneQuay") &&
                    r.sharedMaterial && r.sharedMaterial.name=="MAT_QuantizedLitSprite"));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("TILE_Ferry_TimberPier")));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("PROP_Ferry_Drawbridge_Leaf")));
                VerifyStandards(d, renderers);
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("PROP_Ferry_SupplyRack")));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("PROP_Ferry_CampaignTable")));
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("PROP_Ferry_BeaconTower_Off")));
                Assert.IsFalse(renderers.Any(r=>r.sprite && (r.sprite.name.StartsWith("TILE_Horn_WharfDeck") ||
                    r.sprite.name.StartsWith("LM_Horn_"))));
                foreach(var sr in renderers)
                {
                    if (!sr.sprite) continue;
                    if (!(sr.sprite.name.StartsWith("TILE_Ferry_") || sr.sprite.name.StartsWith("PROP_Ferry_") ||
                          sr.sprite.name.StartsWith("BG_Sky_Ferry") || sr.sprite.name.StartsWith("BG2_Ferry_") ||
                          sr.sprite.name.StartsWith("BG3_Ferry_"))) continue;
                    Assert.That(Vector3.Distance(Vector3.one,sr.transform.localScale),Is.LessThan(0.001f),
                        $"V5 Ferry sprite {sr.name} must keep uniform scale Vector3.one");
                }

                // Animated V5 targets & world props
                var targets=d.GetComponentsInChildren<FerryTarget>(true);
                var dummy=targets.Single(t=>t.id==5);
                Assert.GreaterOrEqual(dummy.idleFrames.Length,1);
                Assert.AreEqual(8,dummy.hitFrames.Length);
                Assert.IsNotNull(targets.Single(t=>t.id==16).cutSprite);
                Assert.IsNotNull(targets.Single(t=>t.id==27).cutSprite);
                foreach(int soldierId in new[]{7,9,19,24,25,26})
                {
                    var soldier=targets.Single(t=>t.id==soldierId);
                    Assert.AreEqual(12,soldier.idleFrames.Length,$"id {soldierId} idle");
                    Assert.AreEqual(12,soldier.attackFrames.Length,$"id {soldierId} attack");
                    Assert.AreEqual(12,soldier.hitFrames.Length,$"id {soldierId} hurt");
                    Assert.AreEqual(12,soldier.deathFrames.Length,$"id {soldierId} death");
                    var art=soldier.GetComponentInChildren<SpriteRenderer>(true);
                    Assert.IsNotNull(art,$"id {soldierId} art renderer");
                    Assert.IsTrue(art.flipX,$"id {soldierId} must face left toward the hero (flipX == true)");
                }
                Assert.Greater(soldierArrowFrameCount(targets.Single(t=>t.id==25)),0);

                // Hanging target (Step 6) sits low enough for mid-air/landing JumpAttack and must not use the grounded dummy hit sheet.
                var hanging=targets.Single(t=>t.id==6);
                Assert.AreEqual(2.65f,hanging.transform.position.y,0.01f);
                Assert.AreEqual(8,hanging.hitFrames.Length);
                Assert.IsTrue(hanging.hitFrames.All(s => s && s.name.Contains("HangingTarget_Hit")));
                foreach (var pot in targets.Where(t => t.id == 13 || t.id == 28))
                {
                    Assert.AreEqual(12, pot.hitFrames.Length);
                    Assert.IsTrue(pot.hitFrames.All(s => s && s.name.Contains("HangingCauldron_Drop")));
                    Assert.AreEqual(8, pot.snapFrames.Length);
                    Assert.IsTrue(pot.snapFrames.All(s => s && s.name.Contains("RopeSnap")));
                    Assert.IsNotNull(pot.snap);
                }
                Assert.AreSame(targets.Single(t=>t.id==24), targets.Single(t=>t.id==28).splashVictim);
                Assert.AreEqual(12, d.igniteFrames.Length);
                VerifyHitPlayback(d, targets);

                // Step 19 / Step 22 harbor warships must exist with fire-arrow volley wiring.
                var crews=scene.GetRootGameObjects()
                    .SelectMany(r=>r.GetComponentsInChildren<TriremeArcherCrew>(true)).ToArray();
                Assert.AreEqual(2,crews.Length,"Tutorial_Ferry must contain two TriremeArcherCrew harbor warships");
                Assert.IsTrue(crews.All(c => c.GetComponentInParent<BuoyantWarShip>()));
                foreach(var crew in crews)
                {
                    var crewSo=new SerializedObject(crew);
                    var fire=crewSo.FindProperty("fireArrowFrames");
                    Assert.IsNotNull(fire);
                    Assert.AreEqual(16, fire.arraySize);
                    for (int i = 0; i < fire.arraySize; i++)
                        Assert.AreEqual("Assets/Art/Era1/PropsAnim/VFX_FireArrow_16f_Sheet.png",
                            AssetDatabase.GetAssetPath(fire.GetArrayElementAtIndex(i).objectReferenceValue));
                    Assert.IsNotNull(crewSo.FindProperty("arrowMaterial").objectReferenceValue,"Trireme arrowMaterial must be assigned");
                    Assert.IsNotNull(crewSo.FindProperty("crewRenderer").objectReferenceValue,"Trireme crewRenderer must be assigned");
                }
                Assert.IsNotNull(d.beaconRenderer);
                Assert.IsNotNull(d.beaconOffSprite);
                Assert.AreEqual(12,d.beaconLitFrames.Length);
                Assert.AreEqual(12,d.courierIdleFrames.Length);
                Assert.AreEqual(12,d.courierRunFrames.Length);
                Assert.IsNotNull(d.statueFire);
                Assert.IsNotNull(d.beaconFire);

                // Aegean mirror water & warm URP 2D lighting
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_KingdomMirrorWater.mat"));
                var stageDirector=Object.FindAnyObjectByType<BattlefieldStageDirector>();
                Assert.IsNotNull(stageDirector);
                Assert.AreEqual(2, stageDirector.warShips.Length);
                Assert.AreEqual(-2.9f, stageDirector.waterLineWorldY, .001f);
                // Include both inactive bridge colliders to check the completed walking surface.
                var ground = d.transform.Find("FerryWorld/HarborTerrain")
                    .GetComponentsInChildren<BoxCollider2D>(true).Where(c => !c.usedByEffector)
                    .OrderBy(c => c.transform.position.x).ToArray();
                float edge = -4f;
                foreach (var section in ground)
                {
                    Vector2 center = (Vector2)section.transform.position + section.offset;
                    Assert.AreEqual(edge, center.x - section.size.x / 2f, .001f, section.name);
                    Assert.AreEqual(0f, center.y + section.size.y / 2f, .001f, section.name);
                    edge = center.x + section.size.x / 2f;
                }
                Assert.GreaterOrEqual(edge, 160f);
                foreach (var prefix in new[] { "SkyTile_", "BG3Tile_", "BG2Tile_", "PROP_Ferry_PierPiling" })
                {
                    var tiles = renderers.Where(r => r.name.StartsWith(prefix)).ToArray();
                    Assert.IsNotEmpty(tiles, prefix);
                    foreach (var tile in tiles)
                        Assert.AreEqual(stageDirector.waterLineWorldY, tile.bounds.min.y, .001f, tile.name);
                }
                Assert.IsTrue(renderers.Any(r => r.sprite && r.sprite.name.StartsWith("TILE_Ferry_ArchQuay")));
                foreach (var tile in renderers.Where(r => r.sprite && r.sprite.name.Contains("Quay")))
                {
                    Assert.IsFalse(tile.flipY);
                    Assert.That(stageDirector.waterLineWorldY - tile.bounds.min.y, Is.InRange(.06f, .12f));
                }
                CollectionAssert.AreEquivalent(new[] { "HarborTrireme_West", "HarborTrireme_East" },
                    stageDirector.warShips.Select(s => s.name));
                foreach (var ship in stageDirector.warShips)
                {
                    var hull = ship.transform.Find("Hull").GetComponent<SpriteRenderer>();
                    var crew = ship.GetComponentInChildren<TriremeArcherCrew>().GetComponent<SpriteRenderer>();
                    Assert.AreEqual(ship.baseWaterY, ship.transform.position.y, .001f);
                    Assert.AreEqual(6, hull.sortingOrder);
                    Assert.AreEqual(8, crew.sortingOrder);
                    float travel = ship.bobAmplitude + .5f / ship.pixelsPerUnit;
                    foreach (var part in new[] { hull, crew })
                    {
                        Assert.AreEqual("PlayFront", part.sortingLayerName);
                        Assert.LessOrEqual(part.bounds.max.y + travel, -.35f, ship.name);
                    }
                    Assert.Less(hull.bounds.min.y + travel, stageDirector.waterLineWorldY);
                    Assert.Greater(hull.bounds.max.y - travel, stageDirector.waterLineWorldY);
                }
                Assert.IsNotNull(Object.FindAnyObjectByType<DriftingCloudLayer>());
                Assert.IsTrue(renderers.Any(r => r.sharedMaterial && r.sharedMaterial.name == "MAT_QuantizedBanner"));
                Assert.AreEqual(1, scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MonoBehaviour>(true))
                    .Count(c => c && c.GetType().FullName == "UnityEngine.Rendering.Universal.Light2D" &&
                        c.GetType().GetProperty("lightType").GetValue(c).ToString() == "Global"));
                Assert.IsTrue(stageDirector.waterReflectionEnabled);
                Assert.IsNotNull(stageDirector.parallaxLayers.SingleOrDefault(l=>l.label=="Sky"));
                Assert.IsNotNull(stageDirector.parallaxLayers.SingleOrDefault(l=>l.label=="BG3"));
                Assert.IsNotNull(stageDirector.parallaxLayers.SingleOrDefault(l=>l.label=="BG2"));
                var namedObjects=scene.GetRootGameObjects()
                    .SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Select(t=>t.name).ToArray();
                Assert.Contains("GlobalLight2D_FerryDusk",namedObjects);
                Assert.Contains("SunRimLight2D_AegeanSunset",namedObjects);
                Assert.Contains("SanctuaryPointLight",namedObjects);
                Assert.Contains("SupplyCampPointLight",namedObjects);
                Assert.Contains("BeaconTowerPointLight",namedObjects);

                Assert.IsTrue(EditorBuildSettings.scenes.Any(s=>s.path=="Assets/Scenes/Tutorial_Ferry.unity"));
            }
            finally {EditorSceneManager.RestoreSceneManagerSetup(previous);}
        }

        static void VerifyStandards(FerryDirector d, SpriteRenderer[] renderers)
        {
            var standards = d.GetComponentsInChildren<Transform>(true).Where(t => t.name == "HarborStandard").ToArray();
            Assert.AreEqual(7, standards.Length);
            Assert.IsFalse(renderers.Any(r => r.sprite && r.sprite.name.StartsWith("PROP_Ferry_HarborStandard")));
            foreach (var standard in standards)
            {
                var pole = standard.Find("Pole").GetComponent<SpriteRenderer>();
                var cloth = standard.Find("Cloth").GetComponent<SpriteRenderer>();
                Assert.AreEqual("PROP_Ferry_FlagPole_Static", pole.sprite.name);
                Assert.AreEqual("PROP_Ferry_FlagCloth_Sway", cloth.sprite.name);
                Assert.AreEqual("MAT_QuantizedLitSprite", pole.sharedMaterial.name);
                Assert.AreEqual("MAT_QuantizedBanner", cloth.sharedMaterial.name);
                Assert.AreEqual(pole.sortingLayerID, cloth.sortingLayerID);
                Assert.AreEqual(pole.sortingOrder + 1, cloth.sortingOrder);
                Assert.AreEqual(pole.transform.position, cloth.transform.position);
                Assert.AreEqual(pole != d.flagPole, pole.enabled);
                Assert.AreEqual(cloth != d.flagCloth, cloth.enabled);
            }
            Assert.AreEqual("MAT_QuantizedLitSprite", d.flagHoist.sharedMaterial.name);
            Assert.AreEqual(d.flagPole.transform.position, d.flagHoist.transform.position);
            Assert.AreEqual(12, d.flagFrames.Length);
            Assert.AreSame(d.flagFrames[0], d.flagHoist.sprite);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(FerryDirector).GetField("p", flags).SetValue(d, new FerryProgress { step = 4 });
            bool Use(bool pressed, float x) => (bool)typeof(FerryDirector).GetMethod("TryTakeDispatch", flags)
                .Invoke(d, new object[] { pressed, x });
            void Tick() => typeof(FerryDirector).GetMethod("AnimateFlag", flags).Invoke(d, new object[] { 1f / 12f });
            Assert.IsFalse(Use(false, 21f));
            Assert.IsFalse(Use(true, 17f));
            Assert.IsTrue(Use(true, 21f));
            for (int i = 0; i < 12; i++)
            {
                Assert.AreEqual($"PROP_Ferry_Flag_Raise_12f_Sheet_F{i + 1:00}", d.flagFrames[i].name);
                Assert.IsTrue(d.flagHoist.enabled);
                Assert.AreSame(d.flagFrames[i], d.flagHoist.sprite);
                Assert.IsFalse(d.flagPole.enabled || d.flagCloth.enabled);
                Tick();
            }
            Assert.IsFalse(d.flagHoist.enabled);
            Assert.IsTrue(d.flagPole.enabled && d.flagCloth.enabled);
            var pulse = new SerializedObject(new SerializedObject(d).FindProperty("flagPulse").objectReferenceValue);
            Assert.Greater(pulse.FindProperty("m_Intensity").floatValue, 0f);
            for (int i = 0; i < 6; i++) Tick();
            pulse.Update();
            Assert.AreEqual(0f, pulse.FindProperty("m_Intensity").floatValue);
            Assert.IsTrue(d.flagPole.enabled && d.flagCloth.enabled);
        }

        static void VerifyHitPlayback(FerryDirector director, FerryTarget[] targets)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Tick(FerryTarget target, float dt) => typeof(FerryTarget).GetMethod("UpdateAnimation", flags)
                .Invoke(target, new object[] { dt });
            SpriteRenderer Prepare(int id)
            {
                var target = targets.Single(t => t.id == id);
                var art = target.transform.Find("Art").GetComponent<SpriteRenderer>();
                typeof(FerryTarget).GetField("art", flags).SetValue(target, art);
                typeof(FerryTarget).GetField("bodyCollider", flags).SetValue(target, target.GetComponent<Collider2D>());
                typeof(FerryTarget).GetMethod("OnEnable", flags).Invoke(target, null);
                return art;
            }
            var dummy = targets.Single(t => t.id == 5);
            var face = Prepare(5);
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(dummy.ApplyDamage(new DamagePayload(1, 0, Vector2.right, 0, false, 0, 0,
                    director.hero.gameObject, true)).Applied);
                Assert.AreSame(dummy.hitFrames[0], face.sprite);
                Tick(dummy, .22f);
                Assert.AreSame(dummy.hitFrames[3], face.sprite);
            }
            dummy.Retire();
            Assert.IsTrue(dummy.gameObject.activeSelf);
            Assert.IsFalse(dummy.GetComponent<Collider2D>().enabled);
            Tick(dummy, .5f);
            Assert.IsFalse(dummy.gameObject.activeSelf);

            typeof(FerryDirector).GetField("p", flags).SetValue(director, new FerryProgress { step = 22 });
            Prepare(24);
            var potArt = Prepare(28);
            var pot = targets.Single(t => t.id == 28);
            Assert.IsTrue(pot.OnShotByHeroArrow(Vector2.zero, Vector2.up, director.hero.gameObject));
            Assert.IsTrue(pot.snap.enabled);
            Tick(pot, .6f);
            Assert.IsTrue(pot.splashVictim.IsAlive);
            Tick(pot, .1f);
            Assert.AreSame(pot.hitFrames[8], potArt.sprite);
            Assert.AreEqual(pot.splashVictim.transform.position.y, potArt.transform.position.y, .01f);
            Assert.IsFalse(pot.splashVictim.IsAlive);
            Tick(pot, .4f);
            Assert.IsFalse(pot.gameObject.activeSelf);
        }

        static int soldierArrowFrameCount(FerryTarget target) => target.arrowFrames != null ? target.arrowFrames.Length : 0;
    }
}

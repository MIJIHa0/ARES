using System.Linq;
using System.Reflection;
using EpochOfWar.Combat;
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
                Assert.IsTrue(renderers.Any(r=>r.sprite && r.sprite.name.StartsWith("PROP_Ferry_HarborStandard")));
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
                Assert.AreEqual(0,hanging.hitFrames.Length);

                // Step 19 / Step 22 harbor warships must exist with fire-arrow volley wiring.
                var crews=scene.GetRootGameObjects()
                    .SelectMany(r=>r.GetComponentsInChildren<TriremeArcherCrew>(true)).ToArray();
                Assert.AreEqual(2,crews.Length,"Tutorial_Ferry must contain two TriremeArcherCrew harbor warships");
                Assert.IsTrue(crews.Any(c=>Mathf.Abs(c.transform.position.x-84f)<0.01f &&
                    Mathf.Abs(c.transform.position.y+1.6f)<0.01f),"West harbor trireme must be anchored at (84, -1.6)");
                Assert.IsTrue(crews.Any(c=>Mathf.Abs(c.transform.position.x-128f)<0.01f &&
                    Mathf.Abs(c.transform.position.y+1.6f)<0.01f),"East harbor trireme must be anchored at (128, -1.6)");
                foreach(var crew in crews)
                {
                    var crewSo=new SerializedObject(crew);
                    var fire=crewSo.FindProperty("fireArrowFrames");
                    Assert.IsNotNull(fire);
                    Assert.Greater(fire.arraySize,0,"Trireme fireArrowFrames must be assigned");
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
                Assert.AreEqual(-1.8f,stageDirector.waterLineWorldY,0.001f);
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

        static int soldierArrowFrameCount(FerryTarget target) => target.arrowFrames != null ? target.arrowFrames.Length : 0;
    }
}

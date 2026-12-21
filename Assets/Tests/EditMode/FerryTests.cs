using EpochOfWar.Combat;
using NUnit.Framework;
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
                foreach(var root in scene.GetRootGameObjects())
                {
                    Assert.IsNull(root.GetComponentInChildren<CombatHudController>(true));
                    Assert.IsNull(root.GetComponentInChildren<AresStatueSavepoint>(true));
                }
            }
            finally {EditorSceneManager.RestoreSceneManagerSetup(previous);}
        }
    }
}

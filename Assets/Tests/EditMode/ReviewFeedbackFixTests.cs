using System;
using System.IO;
using EpochOfWar.Core;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEngine;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class ReviewFeedbackFixTests
    {
        private string savePath;
        private RunStateService run;

        [SetUp]
        public void SetUp()
        {
            GameDataLoader.PreviewInTests = true;
            savePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            run = new RunStateService(GameDataLoader.LoadAll(), savePath);
            run.StartNewCampaign(917);
            RunStateService.SetActiveForTests(run);
        }

        [TearDown]
        public void TearDown()
        {
            GameDataLoader.PreviewInTests = false;
            RunStateService.SetActiveForTests(null);
            if (File.Exists(savePath)) File.Delete(savePath);
        }

        [Test]
        public void PendingFinalRollKeepsALegalDieFace()
        {
            while (run.State.eraOrder < 3)
                Assert.IsTrue(run.AdvanceToNextEra());

            run.State.finalPending = true;
            run.State.lastRolledDie = 1;
            int tile = run.State.currentTileIndex;
            DiceRollOutcome outcome = run.ExecuteDiceRoll(new System.Random(1));

            Assert.GreaterOrEqual(outcome.FaceValue, 1);
            Assert.AreEqual(tile, outcome.FromTile);
            Assert.AreEqual(tile, outcome.ToTile);
        }

        [Test]
        public void SupportVolleyUsesConfiguredFractionOfRangedDamage()
        {
            GameObject heroObject = new GameObject("Review feedback hero");
            try
            {
                HeroVitalsAndFervor hero = heroObject.AddComponent<HeroVitalsAndFervor>();
                WeaponData weapon = run.Data.GetWeapon("wep_e1_recurve_bow");
                int damage = hero.RangedDamage(weapon, true);

                Assert.GreaterOrEqual(damage, 1);
                Assert.Less(damage, weapon.baseDamage);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(heroObject);
            }
        }

        [Test]
        public void ProductionSupportVolleyAlsoUsesConfiguredFraction()
        {
            GameDataLoader.PreviewInTests = false;
            string normalPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            RunStateService normalRun = new RunStateService(GameDataLoader.LoadAll(), normalPath);
            normalRun.StartNewCampaign(918);
            RunStateService.SetActiveForTests(normalRun);
            GameObject heroObject = new GameObject("Production review feedback hero");
            try
            {
                HeroVitalsAndFervor hero = heroObject.AddComponent<HeroVitalsAndFervor>();
                WeaponData weapon = normalRun.Data.GetWeapon("wep_e1_recurve_bow");
                int damage = hero.RangedDamage(weapon, true);

                Assert.GreaterOrEqual(damage, 1);
                Assert.Less(damage, weapon.baseDamage);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(heroObject);
                if (File.Exists(normalPath)) File.Delete(normalPath);
                RunStateService.SetActiveForTests(run);
                GameDataLoader.PreviewInTests = true;
            }
        }
    }
}

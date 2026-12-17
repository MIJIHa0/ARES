using System.Collections.Generic;
using System.IO;
using EpochOfWar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class CampaignMusicTests
    {
        [Test]
        public void EnabledCampaignScenesEachHaveAUniqueImportableStereoCue()
        {
            var resources = new HashSet<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (!scene.enabled)
                    continue;

                string sceneName = Path.GetFileNameWithoutExtension(scene.path);
                string resource = CampaignMusicPlayer.GetCueResourcePath(sceneName);
                Assert.That(resource, Is.Not.Null, $"Missing music assignment for {sceneName}");
                Assert.That(resources.Add(resource), Is.True, $"Music cue is shared by {sceneName} and another scene");
                AssertStereoCue(resource);
            }

            Assert.That(resources, Does.Contain(CampaignMusicPlayer.GetCueResourcePath("WorldMap_Main")));
        }

        [TestCase("Era1_Boss_Cannae", "bgm_era1_boss_cannae")]
        [TestCase("Era2_Boss_Agincourt", "bgm_era2_boss_agincourt")]
        [TestCase("Era3_Boss_StRomanus", "bgm_era3_boss_constantine")]
        [TestCase("Era4_Boss_Waterloo", "bgm_era4_boss_waterloo")]
        public void EraFinaleResolvesToItsDedicatedCue(string sceneName, string cue)
        {
            string resource = CampaignMusicPlayer.GetCueResourcePath(sceneName);
            Assert.That(resource, Is.EqualTo("Audio/BGM/" + cue));
            AssertStereoCue(resource);
        }

        private static void AssertStereoCue(string resource)
        {
            AudioClip clip = Resources.Load<AudioClip>(resource);
            Assert.That(clip, Is.Not.Null, $"Unity could not import {resource}");
            Assert.That(clip.channels, Is.EqualTo(2), $"{resource} must be stereo");
            Assert.That(clip.length, Is.GreaterThan(0f), $"{resource} is empty");
        }
    }
}

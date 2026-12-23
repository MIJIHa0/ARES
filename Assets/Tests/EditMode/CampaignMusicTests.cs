using System.Collections.Generic;
using System.IO;
using System.Linq;
using EpochOfWar.Core;
using EpochOfWar.Editor;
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

        [Test]
        public void FullCampaignBuildIncludesEveryEnabledScene()
        {
            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();

            CollectionAssert.AreEquivalent(enabledScenes, EpochOfWarBuildUtility.CampaignBuildScenes);
            foreach (string scenePath in EpochOfWarBuildUtility.CampaignBuildScenes)
                Assert.That(File.Exists(scenePath), Is.True, $"Missing campaign scene {scenePath}");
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

        [Test]
        public void FerryReplacesMapMusicAndRepairsWrongClipEvenOnRepeatedSceneNotification()
        {
            var host = new GameObject("Music test");
            bool wasPaused = AudioListener.pause;
            try
            {
                var player = host.AddComponent<CampaignMusicPlayer>();
                var source = host.AddComponent<AudioSource>();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                typeof(CampaignMusicPlayer).GetField("musicSource", flags).SetValue(player, source);
                var change = typeof(CampaignMusicPlayer).GetMethod("PlaySceneCue", flags);
                change.Invoke(player, new object[] { "WorldMap_Main" });
                var map = source.clip;
                Assert.AreEqual("bgm_worldmap_campaign", map.name);
                AudioListener.pause = true;
                change.Invoke(player, new object[] { "Tutorial_Ferry" });
                Assert.IsFalse(AudioListener.pause);
                Assert.AreEqual("bgm_beacon_ferry", source.clip.name);
                source.clip = map;
                change.Invoke(player, new object[] { "Tutorial_Ferry" });
                Assert.AreEqual("bgm_beacon_ferry", source.clip.name);
                var duplicate = host.AddComponent<AudioSource>();
                typeof(CampaignMusicPlayer).GetMethod("SilenceSources", flags).Invoke(player, null);
                Assert.IsFalse(source.enabled || duplicate.enabled || duplicate.playOnAwake);
            }
            finally
            {
                Object.DestroyImmediate(host);
                AudioListener.pause = wasPaused;
            }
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

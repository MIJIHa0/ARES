using System.Collections;
using EpochOfWar.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace EpochOfWar.Tests.PlayMode
{
    public sealed class CampaignMusicPlaybackTests
    {
        [UnityTest]
        public IEnumerator EraFourSceneChangesKeepOneMusicPlayerAndSource()
        {
            yield return SceneManager.LoadSceneAsync("WorldMap_Main", LoadSceneMode.Single);
            yield return null;

            CampaignMusicPlayer player = Object.FindObjectOfType<CampaignMusicPlayer>();
            Assert.That(player, Is.Not.Null);
            AudioSource source = player.GetComponent<AudioSource>();
            AssertMusic(player, source, "bgm_worldmap_campaign");

            yield return SceneManager.LoadSceneAsync("Era4_LaHayeSainte", LoadSceneMode.Single);
            yield return new WaitForSecondsRealtime(0.7f);
            AssertMusic(player, source, "bgm_era4_lahaye_sainte");

            yield return SceneManager.LoadSceneAsync("Era4_IronBridgeTrench", LoadSceneMode.Single);
            yield return new WaitForSecondsRealtime(0.7f);
            AssertMusic(player, source, "bgm_era4_iron_bridge");

            GameObject duplicate = new GameObject("Duplicate Campaign Music");
            duplicate.AddComponent<CampaignMusicPlayer>();
            yield return null;

            Assert.That(duplicate == null, Is.True);
            AssertMusic(player, source, "bgm_era4_iron_bridge");
        }

        private static void AssertMusic(CampaignMusicPlayer player, AudioSource source, string cue)
        {
            var players = Object.FindObjectsOfType<CampaignMusicPlayer>();
            Assert.That(players, Has.Length.EqualTo(1));
            Assert.That(players[0], Is.SameAs(player));
            var sources = player.GetComponents<AudioSource>();
            Assert.That(sources, Has.Length.EqualTo(1));
            Assert.That(sources[0], Is.SameAs(source));
            Assert.That(source.isActiveAndEnabled, Is.True);
            Assert.That(source.playOnAwake, Is.False);
            Assert.That(source.loop, Is.True);
            Assert.That(source.clip, Is.Not.Null);
            Assert.That(source.clip.name, Is.EqualTo(cue));
        }
    }
}

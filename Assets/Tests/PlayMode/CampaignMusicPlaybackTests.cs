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

            yield return SceneManager.LoadSceneAsync("Era4_LaHayeSainte", LoadSceneMode.Single);
            yield return new WaitForSecondsRealtime(0.7f);

            CampaignMusicPlayer player = Object.FindObjectOfType<CampaignMusicPlayer>();
            Assert.That(player, Is.Not.Null);
            Assert.That(player.GetComponents<AudioSource>(), Has.Length.EqualTo(1));

            yield return SceneManager.LoadSceneAsync("Era4_IronBridgeTrench", LoadSceneMode.Single);
            yield return new WaitForSecondsRealtime(0.7f);

            GameObject duplicate = new GameObject("Duplicate Campaign Music");
            duplicate.AddComponent<CampaignMusicPlayer>();
            yield return null;

            Assert.That(duplicate == null, Is.True);
            Assert.That(Object.FindObjectsOfType<CampaignMusicPlayer>(), Has.Length.EqualTo(1));
            player = Object.FindObjectOfType<CampaignMusicPlayer>();
            Assert.That(player.GetComponents<AudioSource>(), Has.Length.EqualTo(1));
        }
    }
}

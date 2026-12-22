using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Core
{
    public sealed class CampaignMusicPlayer : MonoBehaviour
    {
        private const string WorldMapScene = "WorldMap_Main";
        private const float FadeSeconds = 0.65f;
        private const float MapVolume = 0.43f;
        private const float BattleVolume = 0.35f;
        private const float BossVolume = 0.40f;

        private static CampaignMusicPlayer instance;

        private AudioSource musicSource;
        private Coroutine transition;
        private string currentCue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartMusic()
        {
            var host = new GameObject("Campaign Music");
            DontDestroyOnLoad(host);
            host.AddComponent<CampaignMusicPlayer>();
        }

        public static string GetCueResourcePath(string sceneName)
        {
            string cue = sceneName switch
            {
                WorldMapScene => "bgm_worldmap_campaign",
                "Tutorial_Ferry" => "bgm_beacon_ferry",
                "Gate2_Thermopylae_Sandbox" => "bgm_era1_classical_battle",
                "Era1_Alesia" => "bgm_era1_alesia",
                "Era1_Boss_Cannae" => "bgm_era1_boss_cannae",
                "Era2_RainSiegeBridge" => "bgm_era2_medieval_battle",
                "Era2_BurningKeep" => "bgm_era2_acre",
                "Era2_Boss_Agincourt" => "bgm_era2_boss_agincourt",
                "Era3_TheodosianWalls" => "bgm_era3_constantinople",
                "Era3_GoldenHorn" => "bgm_era3_golden_horn",
                "Era3_Boss_StRomanus" => "bgm_era3_boss_constantine",
                "Era4_LaHayeSainte" => "bgm_era4_lahaye_sainte",
                "Era4_IronBridgeTrench" => "bgm_era4_iron_bridge",
                "Era4_Boss_Waterloo" => "bgm_era4_boss_waterloo",
                _ => null
            };

            return cue == null ? null : "Audio/BGM/" + cue;
        }

        private void Awake()
        {
            if (instance && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            musicSource = CreateMusicSource();
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            PlaySceneCue(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;

            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            instance = null;
        }

        private AudioSource CreateMusicSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.priority = 160;
            source.volume = 0f;
            return source;
        }

        private void OnActiveSceneChanged(Scene previous, Scene next) => PlaySceneCue(next.name);

        private void PlaySceneCue(string sceneName)
        {
            string cue = GetCueResourcePath(sceneName);
            if (cue == currentCue)
                return;

            var clip = cue == null ? null : Resources.Load<AudioClip>(cue);
            if (cue != null && !clip)
                Debug.LogWarning($"Music cue for {sceneName} is missing at Resources/{cue}.");

            if (transition != null)
                StopCoroutine(transition);

            currentCue = cue;
            float volume = sceneName switch
            {
                WorldMapScene => MapVolume,
                "Era1_Boss_Cannae" or "Era2_Boss_Agincourt" or "Era3_Boss_StRomanus" or "Era4_Boss_Waterloo" => BossVolume,
                _ => BattleVolume
            };
            transition = StartCoroutine(TransitionTo(clip, volume));
        }

        private IEnumerator TransitionTo(AudioClip clip, float targetVolume)
        {
            float halfFade = FadeSeconds * 0.5f;
            if (musicSource.isPlaying && musicSource.volume > 0f)
            {
                float startingVolume = musicSource.volume;
                for (float elapsed = 0f; elapsed < halfFade; elapsed += Time.unscaledDeltaTime)
                {
                    musicSource.volume = Mathf.Lerp(startingVolume, 0f, elapsed / halfFade);
                    yield return null;
                }
            }

            musicSource.Stop();
            musicSource.clip = clip;
            musicSource.volume = 0f;
            if (clip)
            {
                musicSource.Play();
                for (float elapsed = 0f; elapsed < halfFade; elapsed += Time.unscaledDeltaTime)
                {
                    musicSource.volume = Mathf.Lerp(0f, targetVolume, elapsed / halfFade);
                    yield return null;
                }

                musicSource.volume = targetVolume;
            }

            transition = null;
        }
    }
}

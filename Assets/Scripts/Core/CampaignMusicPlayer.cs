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
        private Scene lastScene;
        private string lastSceneName;
        private AudioClip expectedClip;
        private float targetVolume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartMusic()
        {
            if (instance)
                return;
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
                if (instance.gameObject != gameObject)
                {
                    SilenceSources();
                    Destroy(gameObject);
                }
                else
                    Destroy(this);
                enabled = false;
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            SilenceSources();
            if (!TryGetComponent(out musicSource))
                musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.playOnAwake = false;
            musicSource.enabled = true;
            musicSource.loop = true;
            musicSource.spatialBlend = 0f;
            musicSource.priority = 160;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SyncScene(SceneManager.GetActiveScene());
        }

        private void SilenceSources()
        {
            foreach (var source in GetComponentsInChildren<AudioSource>(true))
            {
                source.playOnAwake = false;
                source.Stop();
                source.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (musicSource)
                musicSource.Stop();
            instance = null;
        }

        private void OnActiveSceneChanged(Scene previous, Scene next) => SyncScene(next);

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => SyncScene(SceneManager.GetActiveScene());

        private void SyncScene(Scene scene)
        {
            lastScene = scene;
            PlaySceneCue(scene.name);
        }

        private void Update()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active != lastScene)
                SyncScene(active);
            else if (musicSource.clip != expectedClip)
                SwitchClip();

            musicSource.volume = Mathf.MoveTowards(musicSource.volume, targetVolume,
                targetVolume * Time.unscaledDeltaTime / (FadeSeconds * 0.5f));
        }

        private void PlaySceneCue(string sceneName)
        {
            AudioListener.pause = false;
            if (lastSceneName != sceneName)
            {
                lastSceneName = sceneName;
                string cue = GetCueResourcePath(sceneName);
                expectedClip = cue == null ? null : Resources.Load<AudioClip>(cue);
                if (cue != null && !expectedClip)
                    Debug.LogWarning($"Music cue for {sceneName} is missing at Resources/{cue}.");

                targetVolume = sceneName switch
                {
                    WorldMapScene => MapVolume,
                    "Era1_Boss_Cannae" or "Era2_Boss_Agincourt" or "Era3_Boss_StRomanus" or "Era4_Boss_Waterloo" => BossVolume,
                    _ => BattleVolume
                };
            }

            if (musicSource.clip != expectedClip || (expectedClip && !musicSource.isPlaying))
                SwitchClip();
        }

        private void SwitchClip()
        {
            musicSource.Stop();
            musicSource.clip = expectedClip;
            musicSource.volume = 0f;
            if (expectedClip && Application.isPlaying)
                musicSource.Play();
        }
    }
}

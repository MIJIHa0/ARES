using System.Collections.Generic;
using System.Linq;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)]
    public sealed class CombatFeedbackDirector : MonoBehaviour
    {
        private sealed class Burst
        {
            public SpriteRenderer Renderer;
            public Sprite[] Frames;
            public Transform Follow;
            public Vector3 Offset;
            public float Started;
            public Color Tint;
            public float Seconds;
            public bool Loop;
            public float EndScale;
            public bool Fade;
        }

        private sealed class Popup
        {
            public Text Text;
            public Vector3 Origin;
            public Color Color;
            public float Age;
        }

        private readonly List<Burst> bursts = new List<Burst>();
        private readonly List<Popup> popups = new List<Popup>();
        private readonly List<HeroArrowProjectile> arrows = new List<HeroArrowProjectile>();
        private static readonly Vector2 OverlayResolution = new Vector2(1920f, 1080f);
        private RectTransform popupLayer;
        private Canvas fallbackPopupCanvas;
        private AudioSource audioSource;
        private readonly Dictionary<CombatSound, double> recentProjectileCues = new Dictionary<CombatSound, double>();
        private HeroVitalsAndFervor hero;
        private FervorSkillVfxBridge vfx;
        private static Sprite pixel;
        private static Sprite[] radialAuraFallback;
        private static Sprite[] pitchBurstFallback;
        private Sprite[] loadedWarCryAura;
        private Sprite[] loadedPitchBurst;

        public Sprite[] warCryAuraFrames;
        [SerializeField] private Sprite[] pitchFireFrames;

        internal static Sprite Pixel
        {
            get
            {
                if (!pixel)
                {
                    pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
                        new Vector2(0.5f, 0.5f), 16f, 0, SpriteMeshType.FullRect);
                    pixel.hideFlags = HideFlags.HideAndDontSave;
                }
                return pixel;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => CombatEventBus.OnHeroReady += EnsureOnHero;

        private static void EnsureOnHero(GameObject target)
        {
            if (!target.TryGetComponent<CombatFeedbackDirector>(out _))
                target.AddComponent<CombatFeedbackDirector>();
        }

        private void Awake()
        {
            hero = GetComponent<HeroVitalsAndFervor>();
            audioSource = GetComponent<AudioSource>();
            if (!audioSource)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        private void Start()
        {
            if (!FindAnyObjectByType<AudioListener>() && Camera.main)
                Camera.main.gameObject.AddComponent<AudioListener>();
        }

        private void OnEnable()
        {
            CombatEventBus.OnPlayerImpact += ShowImpact;
            CombatEventBus.OnHeroHurt += HeroHurt;
            CombatEventBus.OnHeroDied += HeroDied;
            CombatEventBus.OnCombatSound += Play;
            CombatEventBus.OnAttackSound += Play;
            CombatEventBus.OnFervorSkillCast += SkillCast;
            CombatEventBus.OnBrazierIgnited += BrazierIgnited;
            CombatEventBus.OnQuiverPickedUp += QuiverPickedUp;
            CombatEventBus.OnHealAmount += ShowHeal;
            CombatEventBus.OnHeroArrowReleased += LaunchArrow;
            CombatEventBus.OnHeroAimedArrowReleased += LaunchAimedArrow;
            EnemyUnitController.OnWarCryCast += ShowWarCry;
            if (hero)
                hero.OnOutOfArrows += OutOfArrows;
        }

        private void OnDisable()
        {
            CombatEventBus.OnPlayerImpact -= ShowImpact;
            CombatEventBus.OnHeroHurt -= HeroHurt;
            CombatEventBus.OnHeroDied -= HeroDied;
            CombatEventBus.OnCombatSound -= Play;
            CombatEventBus.OnAttackSound -= Play;
            CombatEventBus.OnFervorSkillCast -= SkillCast;
            CombatEventBus.OnBrazierIgnited -= BrazierIgnited;
            CombatEventBus.OnQuiverPickedUp -= QuiverPickedUp;
            CombatEventBus.OnHealAmount -= ShowHeal;
            CombatEventBus.OnHeroArrowReleased -= LaunchArrow;
            CombatEventBus.OnHeroAimedArrowReleased -= LaunchAimedArrow;
            EnemyUnitController.OnWarCryCast -= ShowWarCry;
            if (hero)
                hero.OnOutOfArrows -= OutOfArrows;
            foreach (Burst burst in bursts)
                burst.Renderer.gameObject.SetActive(false);
            foreach (Popup popup in popups)
            {
                if (popup.Text)
                    popup.Text.gameObject.SetActive(false);
            }
            foreach (HeroArrowProjectile arrow in arrows)
                if(arrow)arrow.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            GameObject popupRoot = fallbackPopupCanvas ? fallbackPopupCanvas.gameObject :
                popupLayer ? popupLayer.gameObject : null;
            if (popupRoot)
            {
                if (Application.isPlaying)
                    Destroy(popupRoot);
                else
                    DestroyImmediate(popupRoot);
            }

            foreach (HeroArrowProjectile arrow in arrows)
            {
                if (!arrow)
                    continue;
                if (Application.isPlaying)
                    Destroy(arrow.gameObject);
                else
                    DestroyImmediate(arrow.gameObject);
            }
        }

        private void LaunchArrow(GameObject source, Vector3 position, float sign, WeaponData weapon, Sprite[] frames)
        {
            if (hero && source == hero.gameObject && weapon != null)
                GetArrow().Launch(position, sign, weapon, hero, frames);
        }

        private void LaunchAimedArrow(GameObject source, Vector3 position, Vector2 direction, WeaponData weapon,
            Sprite[] frames)
        {
            if (hero && source == hero.gameObject && weapon != null)
                GetArrow().LaunchAimed(position, direction, weapon, hero, frames);
        }

        private HeroArrowProjectile GetArrow()
        {
            HeroArrowProjectile arrow = arrows.Find(item => !item.gameObject.activeSelf);
            if (!arrow)
            {
                SpriteRenderer renderer = GetComponent<HeroAnimatorDriver>()?.targetRenderer;
                arrow = HeroArrowProjectile.Create(gameObject.scene, renderer);
                arrows.Add(arrow);
            }
            return arrow;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            foreach (Burst burst in bursts)
            {
                if (!burst.Renderer.gameObject.activeSelf)
                    continue;

                float progress = (now - burst.Started) / burst.Seconds;
                if (progress >= 1f && !burst.Loop)
                {
                    burst.Renderer.gameObject.SetActive(false);
                    continue;
                }

                burst.Renderer.transform.position = Snap(burst.Follow ? burst.Follow.position + burst.Offset : burst.Offset);
                SetBurstFrame(burst, Mathf.Repeat(progress, 1f));
            }
        }

        private void LateUpdate()
        {
            if (!popupLayer)
                return;

            Camera camera = PopupCamera();
            foreach (Popup popup in popups)
            {
                if (!popup.Text.gameObject.activeSelf)
                    continue;
                popup.Age += Time.unscaledDeltaTime;
                if (popup.Age >= 0.85f)
                {
                    popup.Text.gameObject.SetActive(false);
                    continue;
                }

                PositionPopup(popup, camera);
                Color tint = popup.Color;
                tint.a *= 1f - Mathf.InverseLerp(0.45f, 0.85f, popup.Age);
                popup.Text.color = tint;
            }
        }

        private static Vector3 Snap(Vector3 p) => new Vector3(Mathf.Round(p.x * 16f) / 16f,
            Mathf.Round(p.y * 16f) / 16f, p.z);

        private void ShowImpact(Vector3 position, Vector2 direction, DamageResult result, bool heavy)
        {
            if (!vfx)
                TryGetComponent(out vfx);
            bool block = result.BlockedByShield;
            Color tint = block ? new Color(0.81f, 0.93f, 1f) :
                heavy ? new Color(1f, 0.72f, 0.26f) : new Color(1f, 0.91f, 0.76f);
            SpawnBurst(block ? vfx?.ShieldClangFrames : vfx?.HitSparkFrames, position, 0.25f,
                heavy ? 1.25f : 0.9f, tint, direction.x < 0f);
            string message = "-" + result.DamageDealt;
            if (block)
                message = result.Applied
                    ? LocalizationService.Get("combat.popup.shield_mitigation") + " " + message
                    : LocalizationService.Get("combat.popup.block");
            else if (result.GuardBroken)
                message = LocalizationService.Get("combat.popup.guard_break") + " " + message;
            ShowPopup(message, position + Vector3.up * 0.5f, tint);
        }

        private void HeroHurt(Vector2 direction, int amount)
        {
            if (!hero || hero.IsAlive)
                Play(CombatSound.HeroHurt);
            ShowPopup("-" + amount, transform.position + Vector3.up * 2.4f, new Color(1f, 0.33f, 0.31f));
        }

        internal void ShowTargetSpark(Vector3 point, Vector2 direction)
        {
            if (!isActiveAndEnabled)
                return;
            if (!vfx)
                TryGetComponent(out vfx);
            SpawnBurst(vfx?.HitSparkFrames, point, 0.2f, 0.8f, new Color(1f, 0.85f, 0.5f), direction.x < 0f);
        }

        private void ShowWarCry(Vector3 origin, float radius)
        {
            Sprite[] frames = warCryAuraFrames is { Length: > 0 } && warCryAuraFrames[0]
                ? warCryAuraFrames
                : loadedWarCryAura ??= LoadFrames("Enemies/Alesia", "VFX_GaulWarCryAura_12f_Sheet");
            if (frames.Length == 0)
                frames = radialAuraFallback ??= CreateGroundRing(
                    new Color32(247, 207, 126, 230), new Color32(97, 201, 147, 178), false);
            SpawnGroundBurst(frames, origin, 0.75f, Mathf.Min(radius, 1.6f), fade: true,
                tint: new Color(1f, 0.96f, 0.82f, 0.62f), sortingLayer: "PlayBack");
            ShowPopup(LocalizationService.Get("combat.popup.war_cry"), origin + Vector3.up * 3.7f,
                new Color32(255, 205, 98, 255));
        }

        internal void ShowPitchFire(Vector3 position, float radius)
        {
            if (!isActiveAndEnabled)
                return;
            Sprite[] frames = pitchFireFrames is { Length: > 0 } && pitchFireFrames[0]
                ? pitchFireFrames
                : loadedPitchBurst ??= LoadFrames("VFX", "VFX_Skill_TemperFlame_12f_Sheet");
            if (frames.Length == 0)
                frames = pitchBurstFallback ??= CreateGroundRing(
                    new Color32(255, 221, 125, 240), new Color32(241, 79, 30, 195), true);
            SpawnGroundBurst(frames, position, 0.65f, radius, fade: frames == pitchBurstFallback);
        }

        private void SpawnGroundBurst(Sprite[] frames, Vector3 position, float duration, float radius, bool fade,
            Color? tint = null, string sortingLayer = "PlayFront")
        {
            float scale = 2f * radius / frames[0].bounds.size.x;
            SpawnBurst(frames, position, duration, scale, tint ?? Color.white, expand: true, fade: fade,
                sortingLayer: sortingLayer);
        }

        private static Sprite[] LoadFrames(string folder, string sheet)
        {
            Sprite[] frames = Resources.LoadAll<Sprite>(sheet);
            if (frames.Length == 0)
                frames = Resources.LoadAll<Sprite>(folder + "/" + sheet);
#if UNITY_EDITOR
            if (frames.Length == 0)
                frames = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
                    "Assets/Art/Era1/" + folder + "/" + sheet + ".png").OfType<Sprite>().ToArray();
#endif
            System.Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            return frames;
        }

        private static Sprite[] CreateGroundRing(Color32 edge, Color32 glow, bool flames)
        {
            const int width = 64;
            const int height = 24;
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    float u = (x - 31.5f) / 31f;
                    float v = (y - 10.5f) / 8f;
                    float radius = u * u + v * v;
                    if (radius > 0.76f && radius < 1f)
                        pixels[y * width + x] = edge;
                    else if (radius > 0.53f && radius <= 0.76f)
                        pixels[y * width + x] = glow;
                    else if (flames && y > 12 && radius is > 1f and < 2f && (x + y / 2) % 8 < 2)
                        pixels[y * width + x] = glow;
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.17f), 16f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return new[] { sprite };
        }

        private void HeroDied() => Play(CombatSound.HeroDeath);
        private void ShowHeal(int amount, Vector3 position) => ShowPopup("+" + amount, position,
            new Color(0.72f, 1f, 0.49f));
        private void OutOfArrows() => CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.out_of_arrows"));
        private void BrazierIgnited(Vector3 position) => Play(CombatSound.BrazierIgnite);

        private void QuiverPickedUp(Vector3 position, int amount)
        {
            Play(CombatSound.QuiverPickup);
            ShowPopup(LocalizationService.Format("combat.popup.arrows_gain", amount), position,
                new Color(1f, 0.76f, 0.33f));
        }

        private void SkillCast(string id, int spent)
        {
            switch (id)
            {
                case "skill_zhishang": Play(CombatSound.SkillHeal); break;
                case "skill_cuihuo": Play(CombatSound.SkillEnchant); break;
                case "skill_duanzhen": Play(CombatSound.SkillLinebreaker); break;
                case "skill_zhanyu": Play(CombatSound.SkillAresEdict); break;
            }
        }

        private void Play(CombatSound sound) => Play(sound, null);

        private void Play(CombatSound sound, WeaponData weapon)
        {
            if (!audioSource || !Application.isPlaying)
                return;

            AudioClip clip = ProceduralCombatAudio.GetWeaponClip(sound, weapon);
            if (!clip)
                return;

            if (sound is CombatSound.ProjectileHit or CombatSound.ProjectileShield or CombatSound.ProjectileTerrain
                or CombatSound.VolleyLaunch)
            {
                // Arrows in the same wave can land together, including waves launched by more than one crew.
                double now = Time.unscaledTimeAsDouble;
                if (recentProjectileCues.TryGetValue(sound, out double lastPlayed) && now - lastPlayed < 0.10d)
                    return;

                recentProjectileCues[sound] = now;
            }

            // Leave headroom for swing, contact and skill cues playing together.
            float volume = sound switch
            {
                CombatSound.SwingLight => 0.25f,
                CombatSound.SwingHeavy => 0.34f,
                CombatSound.HitFlesh => 0.38f,
                CombatSound.HitHeavy => 0.47f,
                CombatSound.ShieldClang => 0.42f,
                CombatSound.BowRelease => 0.36f,
                CombatSound.ProjectileHit => 0.46f,
                CombatSound.ProjectileShield => 0.41f,
                CombatSound.ProjectileTerrain => 0.26f,
                CombatSound.VolleyLaunch => 0.43f,
                CombatSound.JumpSlash => 0.34f,
                CombatSound.PlungeLand => 0.31f,
                CombatSound.WoodBridgeDrop => 0.50f,
                CombatSound.IronBridgeWinch => 0.38f,
                CombatSound.IronBridgeDrop => 0.55f,
                CombatSound.NavalHorn => 0.43f,
                CombatSound.HeroHurt => 0.45f,
                CombatSound.HeroDeath => 0.48f,
                CombatSound.BrazierIgnite => 0.36f,
                CombatSound.QuiverPickup => 0.30f,
                CombatSound.SkillHeal => 0.34f,
                CombatSound.SkillEnchant => 0.37f,
                CombatSound.SkillLinebreaker => 0.44f,
                CombatSound.SkillAresEdict => 0.49f,
                _ => 0.35f
            };
            audioSource.pitch = sound switch
            {
                CombatSound.IronBridgeWinch => Random.Range(1.08f, 1.16f),
                CombatSound.IronBridgeDrop => Random.Range(0.72f, 0.82f),
                CombatSound.WoodBridgeDrop => Random.Range(0.88f, 0.96f),
                _ => Random.Range(0.94f, 1.06f)
            };
            audioSource.PlayOneShot(clip, volume);
        }

        private void ShowPopup(string message, Vector3 position, Color color)
        {
            if (!popupLayer)
                BuildPopupLayer();

            Popup popup = popups.Find(item => !item.Text.gameObject.activeSelf);
            if (popup == null)
            {
                var go = new GameObject("Combat Popup", typeof(RectTransform));
                go.transform.SetParent(popupLayer, false);
                var label = go.AddComponent<Text>();
                label.rectTransform.sizeDelta = new Vector2(640f, 52f);
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                popup = new Popup { Text = label };
                popups.Add(popup);
            }

            popup.Age = 0f;
            popup.Origin = position;
            popup.Color = color;
            popup.Text.text = message;
            GameTypography.StylePopup(popup.Text, 26, color);
            PositionPopup(popup, PopupCamera());
            popup.Text.gameObject.SetActive(true);
        }

        private Camera PopupCamera()
        {
            float focusX = transform.position.x;
            static bool Matches(Camera candidate, Scene scene, float targetX)
            {
                if (!candidate || !candidate.isActiveAndEnabled || candidate.gameObject.scene != scene || !candidate.orthographic)
                    return false;
                float halfW = candidate.orthographicSize * Mathf.Max(1f, candidate.aspect);
                return Mathf.Abs(candidate.transform.position.x - targetX) <= halfW + 6f;
            }

            Camera mainCam = Camera.main;
            if (Matches(mainCam, gameObject.scene, focusX))
                return mainCam;
            foreach (Camera candidate in Camera.allCameras)
            {
                if (candidate.CompareTag("MainCamera") && Matches(candidate, gameObject.scene, focusX))
                    return candidate;
            }
            return null;
        }

        private void PositionPopup(Popup popup, Camera camera)
        {
            Vector3 viewport = camera
                ? camera.WorldToViewportPoint(popup.Origin + Vector3.up * (popup.Age * 1.55f))
                : new Vector3(0.5f, 0.5f, 1f);
            popup.Text.enabled = viewport.z >= 0f;
            Vector2 size = popupLayer.rect.size;
            if (size.x <= 0f || size.y <= 0f)
                size = OverlayResolution;
            popup.Text.rectTransform.anchoredPosition = Vector2.Scale((Vector2)viewport - Vector2.one * 0.5f, size);
        }

        private void BuildPopupLayer()
        {
            popups.Clear();
            Canvas canvas = null;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name == "UI_HD_OverlayCanvas" && root.activeInHierarchy &&
                    root.TryGetComponent(out Canvas candidate) && candidate.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    canvas = candidate;
                    break;
                }
            }
            if (!canvas)
            {
                var root = new GameObject("Combat Popup Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                if (root.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                fallbackPopupCanvas = canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 29;
                canvas.pixelPerfect = true;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = OverlayResolution;
                scaler.matchWidthOrHeight = 0.5f;
            }

            popupLayer = new GameObject("CombatPopupLayer", typeof(RectTransform)).GetComponent<RectTransform>();
            popupLayer.SetParent(canvas.transform, false);
            popupLayer.anchorMin = Vector2.zero;
            popupLayer.anchorMax = Vector2.one;
            popupLayer.sizeDelta = Vector2.zero;
            popupLayer.anchoredPosition = Vector2.zero;
        }

        internal SpriteRenderer SpawnBurst(Sprite[] frames, Vector3 position, float duration, float scale, Color tint,
            bool flip = false, Transform follow = null, bool loop = false, bool expand = false, bool fade = false,
            string sortingLayer = "PlayFront")
        {
            Burst burst = bursts.Find(item => !item.Renderer.gameObject.activeSelf);
            if (burst == null)
            {
                var go = new GameObject("Combat Burst");
                go.transform.SetParent(transform, false);
                SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
                renderer.sortingOrder = 25;
                burst = new Burst { Renderer = renderer };
                bursts.Add(burst);
            }

            burst.Frames = frames;
            burst.Follow = follow;
            burst.Offset = follow ? position - follow.position : position;
            burst.Started = Time.unscaledTime;
            burst.Seconds = Mathf.Max(0.02f, duration);
            burst.Loop = loop;
            burst.EndScale = expand ? scale : 0f;
            burst.Fade = fade;
            burst.Tint = tint;
            burst.Renderer.sortingLayerName = sortingLayer;
            burst.Renderer.color = tint;
            burst.Renderer.flipX = flip;
            burst.Renderer.transform.position = Snap(position);
            bool authored = frames is { Length: > 0 };
            burst.Renderer.transform.localScale = authored ? Vector3.one * scale : new Vector3(10f, 3f, 1f) * scale;
            burst.Renderer.transform.localRotation = authored ? Quaternion.identity : Quaternion.Euler(0f, 0f, flip ? -36f : 36f);
            SetBurstFrame(burst, 0f);
            burst.Renderer.gameObject.SetActive(true);
            return burst.Renderer;
        }

        private static void SetBurstFrame(Burst burst, float progress)
        {
            if (burst.Frames is { Length: > 0 })
            {
                if (burst.EndScale > 0f)
                {
                    float remaining = 1f - progress;
                    float scale = burst.EndScale * (1f - 0.8f * remaining * remaining);
                    burst.Renderer.transform.localScale = new Vector3(scale, scale, 1f);
                }
                if (burst.Fade)
                {
                    Color tint = burst.Tint;
                    tint.a *= 1f - progress;
                    burst.Renderer.color = tint;
                }
                burst.Renderer.sprite = burst.Frames[Mathf.Min(burst.Frames.Length - 1, (int)(progress * burst.Frames.Length))];
            }
            else
            {
                burst.Renderer.sprite = Pixel;
                Color tint = burst.Tint;
                tint.a *= 1f - progress;
                burst.Tint = tint;
                burst.Renderer.color = tint;
            }
        }
    }
}

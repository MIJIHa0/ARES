using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EpochOfWar.Combat
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class BossIntroDirector : MonoBehaviour
    {
        [SerializeField] private float triggerX = 228f;
        [SerializeField] private Transform heroTransform;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CannaeBossController boss;
        [SerializeField] private AgincourtBossController agincourtBoss;
        [SerializeField] private MonoBehaviour customBossBehaviour;
        [SerializeField] private string introLocPrefix = "boss.boss_e1_hannibal.intro.";
        [SerializeField] private Vector2 panTargetPos = new Vector2(252f, 4.8f);
        [SerializeField] private float combatCameraX = 244f;
        [SerializeField, Min(0.01f)] private float introDurationSec = 3.5f;
        [SerializeField] private bool extendedMultiBeatIntro;
        [SerializeField] private string battleSubtitle = "前 216 年 · 阿普利亚 · 坎尼平原";
        [SerializeField] private string bossTitlePrimary = "汉尼拔·巴卡 · 迦太基战略之鹰";
        [SerializeField] private string bossTitleSecondary = "重甲战象·苏鲁斯 · 坎尼之怒";
        [SerializeField] private string quoteText = "“罗马军团，今日将葬身于自己的骄傲。”";

        private const float PreBeat = 0.55f;
        private const float RoarBeat = 1.5f;
        private const float HoldBeat = 2.15f;
        private const float ReturnBeat = 2.5f;
        private const float EndBeat = 3.5f;
        private const float HandoffSeconds = 0.55f;
        private static readonly Color Gold = new Color32(247, 207, 136, 255);
        private static readonly Color Ivory = new Color32(250, 236, 209, 255);

        private IBossEncounter customBoss;
        private HeroMovementController movement;
        private bool previousMovementLock;
        private bool followsHero;
        private bool preBeatPlayed;
        private bool roared;
        private bool holdBeatPlayed;
        private float elapsed;
        private float handoffRemaining;
        private Vector3 startCameraPosition;
        private Vector3 cameraPositionBeforeOverride;
        private Vector3 combatCameraPosition;
        private GameObject overlay;
        private RectTransform topBar;
        private RectTransform bottomBar;
        private Text subtitle;
        private Text primary;
        private Text secondary;
        private Text quote;

        public bool IsPlaying { get; private set; }
        public bool HasPlayed { get; private set; }

        private void Start() => ResolveReferences();

        private void OnEnable() => LocalizationService.OnLanguageChanged += OnLanguageChanged;

        private void ResolveReferences()
        {
            if (!heroTransform)
            {
                foreach (var hero in FindObjectsByType<HeroMovementController>(UnityEngine.FindObjectsSortMode.None))
                {
                    if (hero.gameObject.scene != gameObject.scene)
                        continue;
                    heroTransform = hero.transform;
                    break;
                }
            }
            if (!mainCamera)
                mainCamera = Camera.main;
            if (!boss)
            {
                foreach (var candidate in FindObjectsByType<CannaeBossController>(UnityEngine.FindObjectsSortMode.None))
                {
                    if (candidate.gameObject.scene != gameObject.scene)
                        continue;
                    boss = candidate;
                    break;
                }
            }
            if (!boss && !agincourtBoss)
            {
                foreach (var candidate in FindObjectsByType<AgincourtBossController>(UnityEngine.FindObjectsSortMode.None))
                {
                    if (candidate.gameObject.scene != gameObject.scene)
                        continue;
                    agincourtBoss = candidate;
                    break;
                }
            }
            if (!boss && !agincourtBoss)
            {
                customBoss = customBossBehaviour as IBossEncounter;
                if (customBoss == null)
                {
                    foreach (var mb in FindObjectsByType<MonoBehaviour>(UnityEngine.FindObjectsSortMode.None))
                    {
                        if (mb && mb.gameObject.scene == gameObject.scene && mb is IBossEncounter encounter)
                        {
                            customBossBehaviour = mb;
                            customBoss = encounter;
                            break;
                        }
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (CampaignShell.Paused)
                return;
            bool bossReady = (!boss && !agincourtBoss && customBoss == null) ||
                (boss && boss.IsAlive && !boss.IsActive) ||
                (agincourtBoss && agincourtBoss.IsAlive && !agincourtBoss.IsActive) ||
                (customBoss != null && customBoss.IsAlive && !customBoss.IsActive);
            if (!HasPlayed && !IsPlaying && heroTransform && heroTransform.position.x >= triggerX && bossReady)
            {
                BeginIntro();
                return;
            }

            // Override the rig's rendered pose after its LateUpdate. Its follow and trauma state
            // continue to update, so the handoff can blend to the live rig without a camera jump.
            if (IsPlaying)
            {
                if (mainCamera && followsHero)
                    cameraPositionBeforeOverride = mainCamera.transform.position;
                StepIntro(Time.unscaledDeltaTime);
            }
            else if (handoffRemaining > 0f && mainCamera)
            {
                cameraPositionBeforeOverride = mainCamera.transform.position;
                handoffRemaining = Mathf.Max(0f, handoffRemaining - Time.unscaledDeltaTime);
                mainCamera.transform.position = Vector3.Lerp(cameraPositionBeforeOverride, combatCameraPosition,
                    Ease(handoffRemaining / HandoffSeconds));
            }
        }

        public void BeginIntro()
        {
            if (IsPlaying || HasPlayed || !isActiveAndEnabled)
                return;

            ResolveReferences();
            elapsed = 0f;
            preBeatPlayed = false;
            roared = false;
            holdBeatPlayed = false;
            IsPlaying = true;
            if (heroTransform)
            {
                movement = heroTransform.GetComponent<HeroMovementController>();
                if (movement)
                {
                    previousMovementLock = movement.MovementLocked;
                    movement.MovementLocked = true;
                    if (movement.TryGetComponent(out Rigidbody2D body))
                        body.velocity = new Vector2(0f, body.velocity.y);
                }
                if (heroTransform.TryGetComponent(out HeroVitalsAndFervor vitals))
                    vitals.GrantInvulnerability(Mathf.Max(1.5f, introDurationSec + 0.6f));
            }

            if (mainCamera)
            {
                // The Rendering assembly owns the optional camera rig and is outside Combat's dependencies.
                followsHero = mainCamera.GetComponent("PixelSafeCameraRig") is Behaviour rig && rig.isActiveAndEnabled;
                startCameraPosition = cameraPositionBeforeOverride = mainCamera.transform.position;
                combatCameraPosition = new Vector3(combatCameraX, followsHero ? startCameraPosition.y : panTargetPos.y, startCameraPosition.z);
            }
            if (boss)
                boss.SetIntroPlaying(true);
            if (agincourtBoss)
                agincourtBoss.SetIntroPlaying(true);
            customBoss?.SetIntroPlaying(true);
            BuildOverlay();
            RenderBeat(0f);
        }

        public void StepIntro(float dt)
        {
            if (!IsPlaying || dt <= 0f || float.IsNaN(dt))
                return;

            float duration = Mathf.Max(0.01f, introDurationSec);
            elapsed = Mathf.Min(duration, elapsed + dt);
            bool extended = extendedMultiBeatIntro || agincourtBoss != null;
            float beat = elapsed * (EndBeat / duration);

            if (extended && !preBeatPlayed && beat >= PreBeat)
            {
                preBeatPlayed = true;
                if (agincourtBoss)
                    agincourtBoss.PlayIntroPreBeat();
                customBoss?.PlayIntroPreBeat();
                CombatEventBus.RaiseCombatSound(CombatSound.BowRelease);
            }

            float roarAt = extended ? 1.15f : RoarBeat;
            if (!roared && beat >= roarAt)
            {
                roared = true;
                if (boss)
                {
                    boss.PlayIntroRoar();
                    CombatEventBus.RaiseCombatSound(CombatSound.ElephantRoar);
                }
                if (agincourtBoss)
                {
                    agincourtBoss.PlayIntroRoar();
                    CombatEventBus.RaiseCombatSound(CombatSound.NavalHorn);
                }
                if (customBoss != null)
                {
                    customBoss.PlayIntroRoar();
                    CombatEventBus.RaiseCombatSound(CombatSound.NavalHorn);
                }
                CombatEventBus.RaiseCombatSound(CombatSound.GaulWarCry);
                WaterShockwaveBus.RaiseHeavyImpact(0.75f, Vector2.down);
            }

            if (extended && !holdBeatPlayed && beat >= HoldBeat)
            {
                holdBeatPlayed = true;
                if (agincourtBoss)
                    agincourtBoss.PlayIntroHoldBeat();
                customBoss?.PlayIntroHoldBeat();
                CombatEventBus.RaiseCombatSound(CombatSound.BowRelease);
            }

            if (!IsPlaying)
                return;
            RenderBeat(beat);
            if (elapsed >= duration)
                FinishIntro(completed: true);
        }

        private void RenderBeat(float beat)
        {
            bool extended = extendedMultiBeatIntro || agincourtBoss != null;
            float roarAt = extended ? 1.15f : RoarBeat;
            float returnAt = extended ? 2.75f : ReturnBeat;

            if (mainCamera)
            {
                var pan = new Vector3(panTargetPos.x, panTargetPos.y, startCameraPosition.z);
                Vector3 pose = beat < returnAt
                    ? Vector3.Lerp(startCameraPosition, pan, Ease(beat / roarAt))
                    : Vector3.Lerp(pan, combatCameraPosition, Ease((beat - returnAt) / (EndBeat - returnAt)));
                if (beat >= roarAt && beat < roarAt + 0.85f)
                {
                    float age = (beat - roarAt) / 0.85f;
                    float shakePixels = 4.5f * (1f - age);
                    pose.x += Mathf.Round(Mathf.Sin(age * 73f) * shakePixels) / 16f;
                    pose.y += Mathf.Round(Mathf.Cos(age * 91f) * shakePixels) / 16f;
                }
                pose.x = Mathf.Round(pose.x * 16f) / 16f;
                pose.y = Mathf.Round(pose.y * 16f) / 16f;
                mainCamera.transform.position = pose;
            }

            float barHeight = extended ? 92f : 84f;
            float open = Ease(beat / 0.55f) * (1f - Ease((beat - 2.95f) / 0.55f));
            topBar.sizeDelta = bottomBar.sizeDelta = new Vector2(0f, barHeight * open);
            if (extended)
            {
                // Deliberate, highly readable multi-beat pacing for Era 2+ cinematic Boss intros (~5.8s)
                SetAlpha(subtitle, Gold, Ease((beat - 0.18f) / 0.35f) * (1f - Ease((beat - 2.65f) / 0.35f)));
                float titleIn = Ease((beat - roarAt) / 0.32f);
                float titleAlpha = titleIn * (1f - Ease((beat - 2.68f) / 0.34f));
                primary.rectTransform.anchoredPosition = new Vector2(-64f * (1f - titleIn), 34f);
                secondary.rectTransform.anchoredPosition = new Vector2(64f * (1f - titleIn), -24f);
                SetAlpha(primary, Gold, titleAlpha);
                SetAlpha(secondary, Ivory, titleAlpha);
                SetAlpha(quote, Ivory, Ease((beat - 1.72f) / 0.30f) * (1f - Ease((beat - 2.92f) / 0.38f)));
            }
            else
            {
                SetAlpha(subtitle, Gold, Ease((beat - 0.25f) / 0.6f) * (1f - Ease((beat - 1.65f) / 0.45f)));
                float titleIn = Ease((beat - RoarBeat) / 0.42f);
                float titleAlpha = titleIn * (1f - Ease((beat - ReturnBeat) / 0.45f));
                primary.rectTransform.anchoredPosition = new Vector2(-72f * (1f - titleIn), 30f);
                secondary.rectTransform.anchoredPosition = new Vector2(72f * (1f - titleIn), -26f);
                SetAlpha(primary, Gold, titleAlpha);
                SetAlpha(secondary, Ivory, titleAlpha);
                SetAlpha(quote, Ivory, Ease((beat - 2.4f) / 0.32f) * (1f - Ease((beat - 2.95f) / 0.55f)));
            }
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= OnLanguageChanged;
            FinishIntro(completed: false);
        }

        private void OnDestroy() => FinishIntro(completed: false);

        private void FinishIntro(bool completed)
        {
            if (!IsPlaying)
            {
                if (handoffRemaining > 0f && mainCamera)
                    mainCamera.transform.position = cameraPositionBeforeOverride;
                handoffRemaining = 0f;
                return;
            }

            IsPlaying = false;
            HasPlayed = completed;
            handoffRemaining = completed && followsHero ? HandoffSeconds : 0f;
            if (!completed && mainCamera)
                mainCamera.transform.position = cameraPositionBeforeOverride;
            if (movement)
                movement.MovementLocked = previousMovementLock;
            if (overlay)
            {
                overlay.SetActive(false);
                CannaeBossController.DestroyTemporary(overlay);
                overlay = null;
            }
            if (boss)
            {
                boss.SetIntroPlaying(false);
                if (completed)
                    boss.ActivateBossFight();
            }
            if (agincourtBoss)
            {
                agincourtBoss.SetIntroPlaying(false);
                if (completed)
                    agincourtBoss.ActivateBossFight();
            }
            if (customBoss != null)
            {
                customBoss.SetIntroPlaying(false);
                if (completed)
                    customBoss.ActivateBossFight();
            }
        }

        private void BuildOverlay()
        {
            overlay = new GameObject("Cannae Cinematic", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            if (overlay.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(overlay, gameObject.scene);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = 500;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            topBar = CreateBar("Top Letterbox", 1f);
            bottomBar = CreateBar("Bottom Letterbox", 0f);
            subtitle = CreateTitle("Battle Subtitle", new Vector2(0f, 1f),
                new Vector2(96f, -40f), 29, TextAnchor.MiddleLeft);
            primary = CreateTitle("Hannibal Title", new Vector2(0f, 0.5f),
                new Vector2(0f, 30f), 55, TextAnchor.MiddleCenter);
            secondary = CreateTitle("Surus Title", new Vector2(0f, 0.5f),
                new Vector2(0f, -26f), 37, TextAnchor.MiddleCenter);
            quote = CreateTitle("Hannibal Quote", new Vector2(0f, 0f),
                new Vector2(0f, 54f), 32, TextAnchor.MiddleCenter);
            OnLanguageChanged(LocalizationService.CurrentLanguage);
        }

        private void OnLanguageChanged(GameLanguage language)
        {
            if (!overlay || !quote)
                return;

            string prefix = string.IsNullOrEmpty(introLocPrefix) ? "boss.boss_e1_hannibal.intro." : introLocPrefix;
            subtitle.text = LocalizationService.Get(prefix + "subtitle", battleSubtitle);
            primary.text = LocalizationService.Get(prefix + "title_primary", bossTitlePrimary);
            secondary.text = LocalizationService.Get(prefix + "title_secondary", bossTitleSecondary);
            quote.text = LocalizationService.Get(prefix + "quote", quoteText);
            GameTypography.StyleEpicTitle(subtitle, subtitle.fontSize, subtitle.color);
            GameTypography.StyleEpicTitle(primary, primary.fontSize, primary.color);
            GameTypography.StyleEpicTitle(secondary, secondary.fontSize, secondary.color);
            GameTypography.StyleEpicTitle(quote, quote.fontSize, quote.color);
        }

        private RectTransform CreateBar(string name, float edge)
        {
            var bar = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)bar.transform;
            rect.SetParent(overlay.transform, false);
            rect.anchorMin = new Vector2(0f, edge);
            rect.anchorMax = new Vector2(1f, edge);
            rect.pivot = new Vector2(0.5f, edge);
            rect.anchoredPosition = Vector2.zero;
            var image = bar.GetComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            return rect;
        }

        private Text CreateTitle(string name, Vector2 anchor, Vector2 offset, int size, TextAnchor alignment)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)item.transform;
            rect.SetParent(overlay.transform, false);
            rect.anchorMin = anchor;
            rect.anchorMax = new Vector2(1f, anchor.y);
            rect.sizeDelta = new Vector2(-offset.x, 80f);
            rect.anchoredPosition = offset;
            var label = item.GetComponent<Text>();
            label.fontSize = size;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

        private static void SetAlpha(Graphic graphic, Color color, float alpha)
        {
            color.a = alpha;
            graphic.color = color;
        }
    }
}

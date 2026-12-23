#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EpochOfWar.WorldMap
{
    public enum WorldMapModalKind
    {
        None = 0,
        Preference = 1,
        Blacksmith = 2,
        Merchant = 3,
        Event = 4,
        Loadout = 5,
        PostBossChoice = 6,
        EraComplete = 7,
        StagePreview = 8,
        BattleBroadcast = 9, Title, Options
    }

    /// <summary>
    /// Full 1920x1080 Ancient Parchment German Tabletop World Map controller for Epoch of War.
    /// Drives Era Entry Preference, 13-node geographically accurate Mediterranean campaign track,
    /// direct-click 3-tone flat pixel Bone Die (no ROLL button) with 8-frame tumble animation,
    /// Cast-Iron Ares Pawn hop animation, Continuous Bar War Smoke meter, Blacksmith, Merchant,
    /// Random Historical Events, Loadout, Post-Boss Blacksmith/Merchant choice, and live ZH/EN switching.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldMapController : MonoBehaviour
    {
        [Header("Baked World Map Art (DEC-003 Approved)")]
        [SerializeField] private Sprite parchmentBaseMap;
        [SerializeField] private Sprite[] boneDieFrames;      // 0..5 resting 1..6, 6..13 parabolic tumble
        [SerializeField] private Sprite heroPawnSprite;
        [SerializeField] private Sprite heroPawnEra2Sprite;
        [SerializeField] private Sprite heroPawnEra3Sprite;
        [SerializeField] private Sprite heroPawnEra4Sprite;
        [SerializeField] private Sprite romanStandardSprite;
        [SerializeField] private Sprite medievalStandardSprite;
        [SerializeField] private Sprite byzantineStandardSprite;
        [SerializeField] private Sprite napoleonStandardSprite;
        [SerializeField] private Sprite[] nodeMedallions;     // 0:Start, 1:Battle, 2:Smith, 3:Merch, 4:Event, 5:Cleared
        [SerializeField] private Sprite bossWaxSealSprite;
        [SerializeField] private Sprite bossWaxSealEra2Sprite;
        [SerializeField] private Sprite bossWaxSealEra3Sprite;
        [SerializeField] private Sprite bossWaxSealEra4Sprite;
        [SerializeField] private Sprite[] prefWaxSeals;       // 0:Anvil, 1:Scales, 2:Scroll, 3:AresHelmet
        [SerializeField] private Sprite[] itemAndRelicIcons;  // 0..3 Active Items, 4..9 Passive Relics
        [SerializeField] private Sprite warSmokeFrameSprite;
        [SerializeField] private Sprite warSmokeFillSprite;
        [SerializeField] private Sprite bronzePanelSprite;
        [SerializeField] private Sprite titlePlaqueSprite;
        [SerializeField] private Sprite parchmentCardSprite;
        [SerializeField] private Sprite verticalParchmentSprite;
        [SerializeField] private Sprite slotCardSprite;
        [SerializeField] private Sprite btnCrimsonSprite;
        [SerializeField] private Sprite btnBronzeSprite;
        [SerializeField] private Sprite tooltipFrameSprite;

        [Header("Weapon & HUD Icons")]
        [SerializeField] private Sprite iconPilum;
        [SerializeField] private Sprite iconGladius;
        [SerializeField] private Sprite iconLabrys;
        [SerializeField] private Sprite iconBow;
        [SerializeField] private Sprite iconLongsword;
        [SerializeField] private Sprite iconHalberd;
        [SerializeField] private Sprite iconWarhammer;
        [SerializeField] private Sprite iconArbalest;
        [SerializeField] private Sprite iconKilij;
        [SerializeField] private Sprite iconPartisan;
        [SerializeField] private Sprite iconZweihander;
        [SerializeField] private Sprite iconArquebus;
        [SerializeField] private Sprite iconHandcannon;
        [SerializeField] private Sprite iconCavalrySaber;
        [SerializeField] private Sprite iconBayonetMusket;
        [SerializeField] private Sprite iconFlintlockPistol;
        [SerializeField] private Sprite iconBlunderbuss;
        [SerializeField] private Sprite iconGoldCoin;

        private static readonly Color32 Obsidian = new Color32(22, 16, 14, 245);
        private static readonly Color32 ObsidianDim = new Color32(14, 10, 9, 200);
        private static readonly Color32 PanelSlate = new Color32(36, 26, 21, 248);
        private static readonly Color32 BronzeBorder = new Color32(146, 102, 58, 255);
        private static readonly Color32 BronzeBtn = new Color32(96, 64, 38, 255);
        private static readonly Color32 BronzeBtnActive = new Color32(138, 92, 48, 255);
        private static readonly Color32 CrimsonBtn = new Color32(146, 30, 38, 255);
        private static readonly Color32 GoldText = new Color32(248, 218, 148, 255);
        private static readonly Color32 CreamText = new Color32(254, 245, 224, 255);
        private static readonly Color32 MutedText = new Color32(214, 196, 166, 255);
        private static readonly Color32 ParchmentBg = new Color32(216, 188, 142, 255);
        private static readonly Color32 ParchmentInk = new Color32(20, 11, 5, 255);
        private static readonly Color32 ParchmentSubInk = new Color32(34, 20, 10, 255);
        private static readonly Color32 IconSocketBg = new Color32(34, 27, 23, 255);
        private const float MapTheaterZoom = 1.48f;
        private const float MapFocusX = 0.49f;
        private const float MapFocusY = 0.44f;
#if UNITY_EDITOR
        public Sprite PreviewMap => parchmentBaseMap;
        public static Vector2 PreviewOffset => new Vector2(0.5f - MapFocusX, MapFocusY - 0.5f);
        public static float PreviewZoom => MapTheaterZoom;
#endif
        private static readonly Color32 InkPath = new Color32(46, 28, 16, 215);
        private static readonly Color32 InkPathVisited = new Color32(158, 34, 42, 230);

        private RunStateService runService;
        private Canvas rootCanvas;
        private RectTransform canvasRect;
        private Image baseMapImage;
        private RectTransform trackLayer;
        private RectTransform modalLayer;
        private RectTransform tooltipPanel;
        private Text tooltipTitle;
        private Text tooltipTag;
        private Text tooltipBody;
        private bool tooltipVisible;
        private bool tooltipPinnedForQa;

        // Top HUD elements
        private Text eraTitleLabel;
        private Text eraSubLabel;
        private Image prefSealImage;
        private Text goldLabel;
        private Text loadoutBtnLabel;
        private Text warSmokeLabel;
        private Image warSmokeFill;
        private Text langBtnLabel;
        private Text resetRunBtnLabel;
        private Text quitBtnLabel, campLabel;

        // Bottom location banner & toast
        private Text locationBannerLabel;
        private Text diceHintLabel;
        private GameObject toastPanel;
        private Text toastLabel;
        private float toastUntil;

        // Track & Pawn & Bone Die
        private readonly List<RectTransform> nodeRects = new List<RectTransform>();
        private readonly List<Image> nodeImages = new List<Image>();
        private readonly List<GameObject> nodeFlags = new List<GameObject>();
        private readonly List<Image> pathSegments = new List<Image>();
        private RectTransform pawnRect;
        private RectTransform dieRect;
        private Image dieImage;
        private Button dieButton;

        // Runtime animation state
        private bool isRollingOrMoving;
        private bool postBossShopActive;
        private float displayedSmokeRatio;
        private int hoveredTileIndex = -1;
        private WorldMapModalKind activeModal = WorldMapModalKind.None;
        private string activeEventId = string.Empty;
        private string previewStageId = string.Empty;
        private bool previewStageIsBoss;
        private int previewStageBonusGold;
        private int broadcastTileIndex = -1;
        private Coroutine broadcastCountdownRoutine;
        private GameObject activeModalObject;
        private AudioSource sfxSource;
        private AudioClip diceClackClip;
        private AudioClip pawnHopClip;
        private AudioClip purchaseCoinClip,forgeClangClip;
        private AudioClip coinChimeClip;

        public WorldMapModalKind ActiveModal => activeModal;
        public RunStateService RunService => runService;
        public bool IsRollingOrMoving => isRollingOrMoving;

        public Sprite ResolveLateWeaponSprite(string weaponId) => weaponId switch
        {
            "wep_e3_handcannon" => iconHandcannon,
            "wep_e4_cavalry_saber" => iconCavalrySaber,
            "wep_e4_bayonet_musket" => iconBayonetMusket,
            "wep_e4_flintlock_pistol" => iconFlintlockPistol,
            "wep_e4_blunderbuss" => iconBlunderbuss,
            _ => null
        };

        private void Awake()
        {
#if UNITY_EDITOR
            // Existing scenes predate these serialized slots. The build processor fills player copies.
            if (!iconHandcannon) iconHandcannon = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Handcannon.png");
            if (!iconCavalrySaber) iconCavalrySaber = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_CavalrySaber.png");
            if (!iconBayonetMusket) iconBayonetMusket = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_BayonetMusket.png");
            if (!iconFlintlockPistol) iconFlintlockPistol = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_FlintlockPistol.png");
            if (!iconBlunderbuss) iconBlunderbuss = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/UI_HUD_Icon_Blunderbuss.png");
#endif
            runService = RunStateService.EnsureActive();
            BuildAudioClips();
            BuildWorldMapUi();
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += OnLanguageChanged;
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= OnLanguageChanged;
        }

        public const string FirstLaunchTutorialKey = "EpochOfWar.FirstLaunchTutorialSeen";

        // WorldMap cannot reference Combat. Read only the legacy Ferry completion flag.
        [Serializable]
        private sealed class FerryCompletion { public bool finished; }

        private static bool CompletedFerry()
        {
            string path = System.IO.Path.Combine(Application.isBatchMode ? Application.temporaryCachePath :
                Application.persistentDataPath, "ferry_steps_v2.json");
            try
            {
                return System.IO.File.Exists(path) &&
                    JsonUtility.FromJson<FerryCompletion>(System.IO.File.ReadAllText(path))?.finished == true;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                return false;
            }
        }

        private static bool ShouldStartTutorial(bool playing, bool started, string review, bool seen) =>
            playing && !started && review == null && !seen;

        private void Start()
        {
            if (ShouldStartTutorial(Application.isPlaying, CampaignShell.Started, StageReview.Stage,
                PlayerPrefs.HasKey(FirstLaunchTutorialKey)))
            {
                bool completed = CompletedFerry();
                PlayerPrefs.SetInt(FirstLaunchTutorialKey, 1);
                PlayerPrefs.Save();
                if (!completed)
                {
                    SceneManager.LoadScene("Tutorial_Ferry");
                    return;
                }
            }
            RefreshAllVisuals();
            if(Application.isPlaying && !CampaignShell.Started && StageReview.Stage==null && runService.Data.Trial!=null)
                TitleMenu();
            else OpenInitialModalIfNeeded();
        }

        private void Update()
        {
            // Smooth continuous War Smoke bar fill
            if (warSmokeFill && runService?.State != null)
            {
                float target = Mathf.Clamp01((float)runService.State.warSmoke / Mathf.Max(1, runService.WarSmokeMax));
                displayedSmokeRatio = Mathf.MoveTowards(displayedSmokeRatio, target, Time.unscaledDeltaTime * 1.4f);
                warSmokeFill.fillAmount = displayedSmokeRatio;
            }

            // Gentle breathing lift on clickable Bone Die itself (ZERO opaque yellow square behind die!)
            if (dieImage && dieRect && !isRollingOrMoving)
            {
                bool ready = CanRollDie() || CanResumeBattle();
                float s = ready ? 1.0f + 0.03f * Mathf.Sin(Time.unscaledTime * 3.0f) : 0.96f;
                dieRect.localScale = new Vector3(s, s, 1f);
                dieImage.color = ready ? Color.white : new Color(0.72f, 0.68f, 0.62f, 0.9f);
            }

            if (toastPanel && toastPanel.activeSelf && Time.unscaledTime >= toastUntil)
                toastPanel.SetActive(false);

            UpdateFloatingTooltipPosition();

            var kb = Keyboard.current;
            if(kb!=null && kb.escapeKey.wasPressedThisFrame && activeModal==WorldMapModalKind.Options){TitleMenu();return;}
            if(kb!=null && kb.escapeKey.wasPressedThisFrame && !isRollingOrMoving && activeModal==WorldMapModalKind.None){TitleMenu();return;}
            if (kb != null)
            {
                if (kb.f8Key.wasPressedThisFrame)
                    LocalizationService.ToggleLanguage();
                else if (kb.spaceKey.wasPressedThisFrame && (CanRollDie() || CanResumeBattle()))
                    TriggerDiceRoll();
                else if (kb.escapeKey.wasPressedThisFrame && activeModal == WorldMapModalKind.Loadout)
                    CloseActiveModal();
            }
        }

        public bool CanRollDie()
        {
            if (isRollingOrMoving || activeModal != WorldMapModalKind.None || runService?.State == null)
                return false;
            RunStateData state = runService.State;
            return !state.campaignFinished && !state.finalPending && state.preferenceChosen &&
                !state.awaitingPostBossChoice && !state.era1Completed && string.IsNullOrEmpty(state.pendingBattleStageId);
        }

        public void TriggerDiceRoll()
        {
            if (CanResumeBattle())
            {
                RunStateData state = runService.State;
                OpenBattleBroadcastModal(state.pendingBattleStageId, state.pendingBattleNodeIndex,
                    state.pendingBattleIsBoss, state.pendingBattleBonusGold);
                return;
            }

            if (!CanRollDie())
                return;

            if (Application.isPlaying)
                StartCoroutine(RollAndAdvanceRoutine());
            else
                ExecuteRollInstantForTests();
        }

        private bool CanResumeBattle() => !isRollingOrMoving && activeModal == WorldMapModalKind.None &&
            runService?.State?.pendingBattleSuspended == true &&
            runService.HasPlayableCombatScene(runService.State.pendingBattleStageId);

        public DiceRollOutcome ExecuteRollInstantForTests(System.Random rng = null)
        {
            DiceRollOutcome outcome = runService.ExecuteDiceRoll(rng);
            RefreshAllVisuals();
            return outcome;
        }

        private IEnumerator RollAndAdvanceRoutine()
        {
            isRollingOrMoving = true;
            if (diceHintLabel)
                diceHintLabel.text = LocalizationService.Get("worldmap.dice.rolling");

            DiceRollOutcome outcome = runService.ExecuteDiceRoll();

            // 1. Crisp 8-frame parabolic tumble & bounce on the Antique Bone Die (NO ROLL button!)
            Vector2 dieBasePos = new Vector2(-134f, 122f);
            float frameSec = 0.065f;
            PlayClip(diceClackClip, 0.7f);
            for (int f = 0; f < 8; f++)
            {
                int sheetIdx = 6 + f;
                if (boneDieFrames != null && sheetIdx < boneDieFrames.Length && boneDieFrames[sheetIdx])
                    dieImage.sprite = boneDieFrames[sheetIdx];

                float t = f / 7f;
                float hop = f < 5 ? Mathf.Sin((f / 4f) * Mathf.PI) * 58f : Mathf.Sin(((f - 4) / 3f) * Mathf.PI) * 18f;
                float driftX = -Mathf.Sin(t * Mathf.PI) * 42f;
                dieRect.anchoredPosition = dieBasePos + new Vector2(driftX, hop);
                if (f == 5)
                    PlayClip(diceClackClip, 0.5f);
                yield return new WaitForSecondsRealtime(frameSec);
            }

            dieRect.anchoredPosition = dieBasePos;
            SetRestingDieFace(outcome.FaceValue);

            string rollMsg = LocalizationService.Format("worldmap.dice.result", outcome.FaceValue);
            if (outcome.PityTag == "battle")
                rollMsg += "  ·  " + LocalizationService.Get("worldmap.pity.battle");
            else if (outcome.PityTag == "blacksmith")
                rollMsg += "  ·  " + LocalizationService.Get("worldmap.pity.blacksmith");
            ShowToast(rollMsg, 2.6f);

            // 2. Hop Cast-Iron Ares Hero Pawn tile-by-tile along the Mediterranean route
            for (int step = outcome.FromTile + 1; step <= outcome.ToTile; step++)
            {
                Vector2 startPos = GetTileCanvasPosition(step - 1) + new Vector2(0f, 26f);
                Vector2 endPos = GetTileCanvasPosition(step) + new Vector2(0f, 26f);
                PlayClip(pawnHopClip, 0.65f);
                float elapsed = 0f;
                const float hopDuration = 0.24f;
                while (elapsed < hopDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(elapsed / hopDuration);
                    Vector2 p = Vector2.Lerp(startPos, endPos, u);
                    p.y += Mathf.Sin(u * Mathf.PI) * 32f;
                    pawnRect.anchoredPosition = p;
                    yield return null;
                }
                pawnRect.anchoredPosition = endPos;
            }

            RefreshAllVisuals();
            yield return new WaitForSecondsRealtime(0.28f);
            isRollingOrMoving = false;
            ResolveLandedTile(outcome.ToTile);
        }

        private void ResolveLandedTile(int tileIndex)
        {
            if (runService?.State?.nodes == null || tileIndex < 0 || tileIndex >= runService.State.nodes.Length)
                return;

            WorldMapNodeState node = runService.State.nodes[tileIndex];
            UpdateLocationBanner(tileIndex);

            switch (node.nodeType)
            {
                case WorldMapNodeType.Boss:
                    if (runService.LateTrial) { ContinueFinal(); break; }
                    LaunchBattleStage(node.stageId, tileIndex, isBoss: true);
                    break;
                case WorldMapNodeType.Battle:
                    string stage = runService.LateTrial ? runService.NextTrialStage() : node.stageId;
                    if (!string.IsNullOrEmpty(stage))
                        LaunchBattleStage(stage, tileIndex, isBoss: false);
                    else if (runService.LateTrial)
                        ContinueFinal();
                    break;
                case WorldMapNodeType.Blacksmith:
                    runService.ApplyNodeWarSmoke(WorldMapNodeType.Blacksmith);
                    RefreshTopHud();
                    OpenBlacksmithModal(isPostBossVisit: false);
                    break;
                case WorldMapNodeType.Merchant:
                    runService.ApplyNodeWarSmoke(WorldMapNodeType.Merchant);
                    RefreshTopHud();
                    OpenMerchantModal(isPostBossVisit: false);
                    break;
                case WorldMapNodeType.Event:
                    OpenEventModal(node.eventId);
                    break;
            }
        }

        private void CheckWarSmokeBossTriggerAfterModal()
        {
            if (runService == null || runService.State == null)
                return;
            if (runService.State.campaignFinished || runService.State.awaitingPostBossChoice ||
                runService.State.era1Completed || runService.State.pendingBattleSuspended)
                return;

            if (runService.IsWarSmokeFull || runService.State.finalPending)
            {
                ShowToast(LocalizationService.Get("worldmap.war_smoke.max_warn"), 2.4f);
                if (Application.isPlaying)
                    StartCoroutine(DelayedBossLaunchRoutine());
            }
        }

        private IEnumerator DelayedBossLaunchRoutine()
        {
            isRollingOrMoving = true;
            yield return new WaitForSecondsRealtime(1.1f);
            isRollingOrMoving = false;
            if (runService.LateTrial) { ContinueFinal(); yield break; }
            EraData era = runService.GetCurrentEra();
            string bossStage = era != null && !string.IsNullOrEmpty(era.bossStageId) ? era.bossStageId : "Era1_Boss_Cannae";
            LaunchBattleStage(bossStage, runService.State.nodes.Length - 1, isBoss: true);
        }

        private bool supplyShop;
        private void ContinueFinal()
        {
            var state = runService.State;
            string stage = runService.NextTrialStage();
            if (stage != null) { LaunchBattleStage(stage, state.currentTileIndex, false); return; }
            if (!state.supplyUsed)
            {
                state.supplyOpen = true;
                runService.Save();
                supplyShop = true;
                if (state.preferredNodeType == WorldMapNodeType.Merchant) OpenMerchantModal();
                else OpenBlacksmithModal();
                return;
            }
            LaunchBattleStage(runService.GetCurrentEra().bossStageId, state.currentTileIndex, true);
        }

        private void LaunchBattleStage(string stageId, int nodeIndex, bool isBoss, int bonusGold = 0)
        {
            runService.PrepareBattleEntry(stageId, nodeIndex, isBoss, bonusGold);
            if (!runService.HasPlayableCombatScene(stageId))
            {
                OpenEra2StagePreviewModal(stageId, isBoss, bonusGold);
                return;
            }
            OpenBattleBroadcastModal(stageId, nodeIndex, isBoss, bonusGold);
        }

        public void OpenBattleBroadcastModal(string stageId, int tileIndex, bool isBoss, int bonusGold = 0)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.BattleBroadcast;
            previewStageId = stageId;
            broadcastTileIndex = tileIndex;
            previewStageIsBoss = isBoss;
            previewStageBonusGold = bonusGold;

            RectTransform frame = CreateModalFrame("Battle Broadcast Modal", new Vector2(980f, 510f));
            string bannerKey = isBoss ? "worldmap.broadcast.boss_title" : "worldmap.broadcast.title";
            AddHeaderRibbon(frame, LocalizationService.Get(bannerKey), 186f, 30, width: 700f);

            WorldMapNodeState node = runService?.State?.nodes != null && tileIndex >= 0 && tileIndex < runService.State.nodes.Length
                ? runService.State.nodes[tileIndex] : null;
            string locName = node != null ? LocalizationService.Get($"loc.{node.locationId}.name", node.locationId) : LocalizationService.Get($"stage.{stageId}.name", stageId);
            string region = node != null ? LocalizationService.Get($"loc.{node.locationId}.region", string.Empty) : string.Empty;
            string stageTitle = LocalizationService.Get($"stage.{stageId}.name", locName);
            string stageDesc = LocalizationService.Get($"stage.{stageId}.desc", string.Empty);

            Text placeLbl = CreateLabel(frame, "BattleLocation",
                string.IsNullOrEmpty(region) ? stageTitle : $"{stageTitle}  ·  {region}",
                new Vector2(0f, 98f), new Vector2(840f, 44f), 28, GoldText);
            GameTypography.StyleEpicTitle(placeLbl, 28, GoldText, bold: true);

            RectTransform descCard = CreateDarkSubRow(frame, "BroadcastCard", new Vector2(0f, 4f), new Vector2(820f, 118f));
            Text descLbl = CreateLabel(descCard, "Desc", stageDesc, Vector2.zero, new Vector2(750f, 92f), 21, CreamText);
            descLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            descLbl.lineSpacing = 1.15f;
            GameTypography.StyleHudPixel(descLbl, 21, CreamText);

            CreateButton(frame, "EnterBattleNowBtn", LocalizationService.Get("worldmap.btn.enter_battle"),
                new Vector2(0f, -112f), new Vector2(310f, 56f), CrimsonBtn, () => EnterBroadcastBattleScene(stageId));

            Text hint = CreateLabel(frame, "AutoHint", LocalizationService.Get("worldmap.broadcast.auto_hint"),
                new Vector2(0f, -168f), new Vector2(780f, 30f), 19, new Color32(226, 208, 180, 255));
            GameTypography.StyleHudPixel(hint, 19, new Color32(226, 208, 180, 255));

            PlayClip(forgeClangClip, 0.75f);
            if (Application.isPlaying && !runService.State.pendingBattleSuspended)
                broadcastCountdownRoutine = StartCoroutine(AutoEnterBattleRoutine(stageId));
            hint.gameObject.SetActive(!runService.State.pendingBattleSuspended);
        }

        private IEnumerator AutoEnterBattleRoutine(string stageId)
        {
            yield return new WaitForSecondsRealtime(2.4f);
            if (activeModal == WorldMapModalKind.BattleBroadcast && string.Equals(previewStageId, stageId, StringComparison.Ordinal))
                EnterBroadcastBattleScene(stageId);
        }

        private void EnterBroadcastBattleScene(string stageId)
        {
            if(runService.State.pendingBattleStageId!=stageId)
                runService.PrepareBattleEntry(stageId,broadcastTileIndex,previewStageIsBoss,previewStageBonusGold);
            if (broadcastCountdownRoutine != null)
            {
                StopCoroutine(broadcastCountdownRoutine);
                broadcastCountdownRoutine = null;
            }
            string sceneName = runService.ResolveSceneNameForStageId(stageId);
            if (Application.isPlaying)
            {
                try
                {
                    runService.SetPendingBattleSuspended(false);
                }
                catch (System.IO.IOException)
                {
                    ShowToast(LocalizationService.Get("hud.toast.save_retry"), 2.8f);
                    return;
                }
                SceneManager.LoadScene(sceneName);
            }
        }

        public void OpenEra2StagePreviewModal(string stageId, bool isBoss, int bonusGold = 0)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.StagePreview;
            previewStageId = stageId;
            previewStageIsBoss = isBoss;
            previewStageBonusGold = bonusGold;

            RectTransform frame = CreateModalFrame("Era2 Stage Preview", new Vector2(920f, 460f));
            AddHeaderRibbon(frame, LocalizationService.Get(runService.LateTrial ? "trial.stage.title" : "worldmap.era2.stage_preview.title"), 166f, 32);

            WorldMapNodeState cur = runService.State.nodes[Mathf.Clamp(runService.State.currentTileIndex, 0, runService.State.nodes.Length - 1)];
            string locName = LocalizationService.Get($"loc.{cur.locationId}.name", cur.locationId);
            string body = runService.LateTrial ? LocalizationService.Format("trial.stage.body",stageId)
                : LocalizationService.Format("worldmap.era2.stage_preview.body", locName);
            Text bodyTxt = CreateLabel(frame, "Body", body, new Vector2(0f, 36f), new Vector2(820f, 128f), 22, CreamText);
            bodyTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            GameTypography.StyleEpicTitle(bodyTxt, 22, CreamText, bold: false);

            int reward = runService.LateTrial ? runService.TrialStageReward(stageId, isBoss) : (isBoss ? 240 : 85);
            CreateButton(frame, "ResolveSkirmishBtn",
                LocalizationService.Format("worldmap.era2.stage_preview.btn", reward),
                new Vector2(0f, -130f), new Vector2(460f, 56f), CrimsonBtn, () =>
                {
                    PlayClip(coinChimeClip, 0.75f);
                    if (activeModal != WorldMapModalKind.StagePreview) return;
                    runService.RecordBattleVictory(reward, isBoss);
                    CloseActiveModal(checkSmokeTrigger: false);
                    if (isBoss)
                        OpenPostBossChoiceModal();
                    else
                        CheckWarSmokeBossTriggerAfterModal();
                });
        }

        void OptionsMenu(){
            CloseActiveModal(false);activeModal=WorldMapModalKind.Options;
            var panel=CreateModalFrame("Options",new Vector2(1340,820));
            AddHeaderRibbon(panel,LocalizationService.IsEnglish?"Settings & controls":"设置与按键",318,34);
            GameOptions.Draw((x,y,t,key)=>{
                var label=CreateLabel(panel,"Binding",t,new Vector2(x,y),new Vector2(key?170:350,46),25,key?new Color32(245,192,92,255):CreamText);
                label.alignment=TextAnchor.MiddleCenter;
            },(x,y,width,t,click)=>CreateButton(panel,t,t,new Vector2(x,y),new Vector2(width,60),BronzeBtn,click),OptionsMenu,TitleMenu);
        }
        void TitleMenu(){
            CloseActiveModal(false);
            activeModal=WorldMapModalKind.Title;
            var panel=CreateModalFrame("Campaign title",new Vector2(900,610));
            AddHeaderRibbon(panel,LocalizationService.IsEnglish?"EPOCH OF WAR":"战神征途",230,36);
            void Option(string id,string zh,string en,int y,UnityEngine.Events.UnityAction action){
                CreateButton(panel,id,LocalizationService.IsEnglish?en:zh,new Vector2(0,y),new Vector2(430,64),BronzeBtn,()=>action());
            }
            Option("ContinueCampaign","继续战役","Continue",130,()=>{
                CampaignShell.Started=true;CloseActiveModal(false);
                if(runService.State.pendingBattleSuspended){OpenInitialModalIfNeeded();return;}
                var pending=runService.State.pendingBattleStageId;
                if(!string.IsNullOrEmpty(pending)&&runService.HasPlayableCombatScene(pending)){
                    if (PreparePendingEntry(runService.State))
                        SceneManager.LoadScene(runService.ResolveSceneNameForStageId(pending));
                    return;
                }
                OpenInitialModalIfNeeded();
            });
            Option("FreshCampaign","新战役","New campaign",35,()=>{
                CloseActiveModal(false); activeModal=WorldMapModalKind.Preference;
                var confirm=CreateModalFrame("Confirm new campaign",new Vector2(940,430));
                AddHeaderRibbon(confirm,LocalizationService.IsEnglish?"Replace current save?":"覆盖当前战役存档？",140,30);
                CreateButton(confirm,"Confirm",LocalizationService.IsEnglish?"Start":"开始",new Vector2(-175,0),new Vector2(300,60),CrimsonBtn,()=>{
                    CampaignShell.Started=true;runService.StartNewCampaign();CloseActiveModal(false);RefreshAllVisuals();OpenInitialModalIfNeeded();
                });
                CreateButton(confirm,"Back",LocalizationService.IsEnglish?"Cancel":"取消",new Vector2(175,0),new Vector2(300,60),BronzeBtn,TitleMenu);
            });
            Option("Settings","设置与按键","Settings & controls",-60,OptionsMenu);
            Option("Ferry", "\u65b0\u624b\u5f15\u5bfc", "Tutorial", -155, ()=>{
                CampaignShell.Started=false;
                SceneManager.LoadScene("Tutorial_Ferry");
            });
            Option("QuitGame","退出游戏","Quit",-240,()=>Application.Quit());
        }
        // A saved broadcast can bypass LaunchBattleStage after a restart.
        private bool PreparePendingEntry(RunStateData state)
        {
            try
            {
                runService.PrepareBattleEntry(state.pendingBattleStageId, state.pendingBattleNodeIndex,
                    state.pendingBattleIsBoss, state.pendingBattleBonusGold);
                return true;
            }
            catch (System.IO.IOException)
            {
                ShowToast(LocalizationService.Get("hud.toast.save_retry"), 2.8f);
                return false;
            }
        }

        private void OpenInitialModalIfNeeded()
        {
            if (runService?.State == null)
                return;

            RunStateData state = runService.State;
            if (state.campaignFinished)
            {
                OpenEraCompleteModal();
            }
            else if (!string.IsNullOrEmpty(state.pendingBattleStageId))
            {
                if (state.pendingBattleSuspended && runService.HasPlayableCombatScene(state.pendingBattleStageId))
                    return;
                string stageId = state.pendingBattleStageId;
                if (runService.HasPlayableCombatScene(stageId))
                {
                    if (Application.isPlaying && !PreparePendingEntry(state))
                        return;
                    OpenBattleBroadcastModal(stageId, state.pendingBattleNodeIndex, state.pendingBattleIsBoss, state.pendingBattleBonusGold);
                }
                else
                    OpenEra2StagePreviewModal(stageId, state.pendingBattleIsBoss, state.pendingBattleBonusGold);
            }
            else if (runService.LateTrial && state.supplyOpen && !state.supplyUsed)
            {
                ContinueFinal();
            }
            else if (state.awaitingPostBossChoice)
            {
                OpenPostBossChoiceModal();
            }
            else if (state.era1Completed)
            {
                OpenEraCompleteModal();
            }
            else if (!state.preferenceChosen)
            {
                OpenPreferenceModal();
            }
            else if (runService.IsWarSmokeFull || runService.State.finalPending)
            {
                ShowToast(LocalizationService.Get("worldmap.war_smoke.max_warn"), 2.6f);
                if (Application.isPlaying)
                    StartCoroutine(DelayedBossLaunchRoutine());
            }
        }

        // ---------------- PUBLIC MODAL API (GAMEPLAY + QA) ----------------
        public void CloseActiveModal(bool checkSmokeTrigger = true)
        {
            if (broadcastCountdownRoutine != null)
            {
                StopCoroutine(broadcastCountdownRoutine);
                broadcastCountdownRoutine = null;
            }
            HideTooltip();
            bool wasPostBossShop = postBossShopActive;
            WorldMapModalKind previous = activeModal;
            activeModal = WorldMapModalKind.None;
            postBossShopActive = false;

            if (activeModalObject)
            {
                activeModalObject.SetActive(false);
                if (Application.isPlaying)
                    Destroy(activeModalObject);
                else
                    DestroyImmediate(activeModalObject);
                activeModalObject = null;
            }

            RefreshAllVisuals();

            if (supplyShop && checkSmokeTrigger)
            {
                supplyShop = false;
                runService.State.supplyOpen = false;
                runService.State.supplyUsed = true;
                runService.Save();
                ContinueFinal();
                return;
            }
            if (wasPostBossShop && checkSmokeTrigger)
            {
                runService.CompletePostBossShopVisit();
                OpenEraCompleteModal();
                return;
            }

            if (checkSmokeTrigger && (previous == WorldMapModalKind.Blacksmith ||
                previous == WorldMapModalKind.Merchant || previous == WorldMapModalKind.Event))
            {
                CheckWarSmokeBossTriggerAfterModal();
            }
        }

        public void OpenPreferenceModal()
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.Preference;
            RectTransform frame = CreateModalFrame("Preference Modal", new Vector2(1140f, 620f));
            string prefTitleKey = runService?.State?.eraOrder switch
            {
                4 => "worldmap.pref.era4.title",
                3 => "worldmap.pref.era3.title",
                2 => "worldmap.pref.era2.title",
                _ => "worldmap.pref.title"
            };
            AddHeaderRibbon(frame, LocalizationService.Get(prefTitleKey), 248f, 34);
            Text sub = CreateLabel(frame, "Sub", LocalizationService.Get("worldmap.pref.subtitle"),
                new Vector2(0f, 184f), new Vector2(980f, 36f), 22, MutedText);
            GameTypography.StyleEpicTitle(sub, 22, MutedText, bold: false);

            var options = new[]
            {
                (WorldMapNodeType.Blacksmith, 0, "worldmap.pref.blacksmith.title", "worldmap.pref.blacksmith.desc"),
                (WorldMapNodeType.Merchant,   1, "worldmap.pref.merchant.title",   "worldmap.pref.merchant.desc"),
                (WorldMapNodeType.Event,      2, "worldmap.pref.event.title",      "worldmap.pref.event.desc")
            };

            for (int i = 0; i < options.Length; i++)
            {
                var (nodeType, sealIdx, titleKey, descKey) = options[i];
                float x = (i - 1) * 340f;
                RectTransform card = CreateVerticalParchmentSurface(frame, $"PrefCard_{nodeType}", new Vector2(x, -42f), new Vector2(304f, 384f));
                Button btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card.GetComponent<Image>();
                WorldMapNodeType captured = nodeType;
                btn.onClick.AddListener(() =>
                {
                    PlayClip(coinChimeClip, 0.65f);
                    runService.SelectEraPreference(captured);
                    CloseActiveModal(checkSmokeTrigger: false);
                    RebuildTrackNodes();
                    RefreshAllVisuals();
                });

                // Crimson wax seal crest atop card
                Sprite seal = GetIndexedSprite(prefWaxSeals, sealIdx);
                RectTransform sealRect = CreateRect(card, "Seal", Vector2.one * 0.5f, new Vector2(0f, 132f), new Vector2(96f, 96f));
                Image sealImg = AddGraphic(sealRect, Color.white);
                sealImg.sprite = seal;
                sealImg.preserveAspect = true;

                CreateChoiceText(card, "Title", titleKey, 44f, 42f, true);
                CreateChoiceText(card, "Desc", descKey, -46f, 134f, false);

                RectTransform cta = CreateButton(card, "ChooseBtn", LocalizationService.Get("worldmap.btn.confirm"),
                    new Vector2(0f, -148f), new Vector2(204f, 46f), CrimsonBtn, () =>
                    {
                        PlayClip(coinChimeClip, 0.65f);
                        runService.SelectEraPreference(captured);
                        CloseActiveModal(checkSmokeTrigger: false);
                        RebuildTrackNodes();
                        RefreshAllVisuals();
                    });
                cta.SetAsLastSibling();
            }
        }

        public void OpenBlacksmithModal(bool isPostBossVisit = false) => ShowSmithPage(isPostBossVisit, 0);

        private void ShowSmithPage(bool isPostBossVisit, int page)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.Blacksmith;
            postBossShopActive = isPostBossVisit;

            RectTransform frame = CreateModalFrame("Blacksmith Modal", new Vector2(1180f, 740f));
            string smithTitleKey = IsEra3 ? "worldmap.blacksmith.era3.title" : (IsEra2 ? "worldmap.blacksmith.era2.title" : "worldmap.blacksmith.title");
            if (runService.State.eraOrder == 4) smithTitleKey = "trial.smith";
            string smithSubKey = IsEra3 ? "worldmap.blacksmith.era3.subtitle" : (IsEra2 ? "worldmap.blacksmith.era2.subtitle" : "worldmap.blacksmith.subtitle");
            if (runService.State.eraOrder == 4) smithSubKey = "worldmap.blacksmith.subtitle";
            AddHeaderRibbon(frame, LocalizationService.Get(smithTitleKey), 300f, 30, width: 620f);
            Text sub = CreateLabel(frame, "Sub", LocalizationService.Get(smithSubKey),
                new Vector2(0f, 236f), new Vector2(1020f, 30f), 19, MutedText);
            GameTypography.StyleEpicTitle(sub, 19, MutedText, bold: false);

            // Show current gold badge in modal top-right
            CreateGoldPill(frame, new Vector2(464f, 300f));

            var eraWeapons = GetEraWeapons(runService.State.eraOrder);
            BlacksmithRules rules = runService.Data?.Weapons?.blacksmithRules;
            AddWeaponPager(frame, eraWeapons.Count, page, new Vector2(360f, -304f),
                next => ShowSmithPage(isPostBossVisit, next));
            for (int i = 0; page * 4 + i < eraWeapons.Count && i < 4; i++)
            {
                WeaponData weapon = eraWeapons[page * 4 + i];
                float y = 150f - i * 110f;
                RectTransform row = CreateDarkSubRow(frame, $"WeaponRow_{weapon.id}", new Vector2(0f, y), new Vector2(1056f, 98f));

                // Weapon Icon socket with recessed bronze bezel
                RectTransform iconRim = CreateRect(row, "IconBox", new Vector2(0f, 0.5f), new Vector2(58f, 0f), new Vector2(72f, 72f));
                AddGraphic(iconRim, BronzeBorder);
                RectTransform iconInner = CreateRect(iconRim, "Inner", Vector2.one * 0.5f, Vector2.zero, new Vector2(68f, 68f));
                AddGraphic(iconInner, IconSocketBg);
                Image iconImg = AddGraphic(CreateRect(iconInner, "Icon", Vector2.one * 0.5f, Vector2.zero, new Vector2(58f, 58f)), Color.white);
                iconImg.sprite = ResolveWeaponSprite(weapon.id);
                iconImg.preserveAspect = true;

                bool owned = runService.OwnsWeapon(weapon.id);
                int lvl = runService.GetWeaponUpgradeLevel(weapon.id);
                bool equipped = string.Equals(weapon.id, runService.State.equippedMeleeWeaponId, StringComparison.Ordinal) ||
                    string.Equals(weapon.id, runService.State.equippedRangedWeaponId, StringComparison.Ordinal);

                string wName = LocalizationService.Get($"weapon.{weapon.id}.name", weapon.nameZh);
                string titleStr = owned
                    ? $"{wName}  +{lvl}  ·  {LocalizationService.Get("worldmap.merchant.owned")}" : wName;
                Text nameTxt = CreateLabel(row, "Name", titleStr, new Vector2(-178f, 22f), new Vector2(476f, 32f), 23, GoldText);
                nameTxt.alignment = TextAnchor.MiddleLeft;
                GameTypography.StyleEpicTitle(nameTxt, 23, GoldText, bold: true);

                int curDmg = rules != null ? WeaponUpgradeCalculator.ComputeScaledDamage(weapon, lvl, rules) : weapon.baseDamage;
                int nextCost = rules != null ? WeaponUpgradeCalculator.GetNextUpgradeCost(lvl, rules) : -1;
                int nextDmg = rules != null && nextCost >= 0 ? WeaponUpgradeCalculator.ComputeScaledDamage(weapon, lvl + 1, rules) : curDmg;
                string wDesc = LocalizationService.Get($"weapon.{weapon.id}.desc");
                string statStr;
                if (!owned)
                {
                    statStr = LocalizationService.Format("worldmap.blacksmith.base_dmg", curDmg) + "  ·  " + wDesc;
                }
                else
                {
                    statStr = nextCost >= 0
                        ? LocalizationService.Format("worldmap.blacksmith.dmg", curDmg, nextDmg) + "  ·  " + wDesc
                        : $"{LocalizationService.Get("worldmap.blacksmith.max")} ({curDmg} DMG)";
                }
                Text statTxt = CreateLabel(row, "Stats", statStr, new Vector2(-160f, -18f), new Vector2(494f, 40f), 17, CreamText);
                statTxt.alignment = TextAnchor.MiddleLeft;
                statTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                statTxt.verticalOverflow = VerticalWrapMode.Truncate;
                GameTypography.StyleHudPixel(statTxt, 17, CreamText);

                // Hover tooltip on every weapon row
                string slotTag = LocalizationService.Get(string.Equals(weapon.slot, "Ranged", StringComparison.OrdinalIgnoreCase)
                    ? "worldmap.tooltip.ranged" : "worldmap.tooltip.melee");
                string tipBody = LocalizationService.Format("worldmap.tooltip.weapon_stats", curDmg, weapon.poiseBreak, weapon.fervorGainPerHit)
                    + "\n" + wDesc;
                BindTooltip(row.gameObject, titleStr, slotTag, tipBody);

                string capturedId = weapon.id;
                if (!owned)
                {
                    bool canAfford = runService.State.gold >= weapon.priceGold;
                    string label = LocalizationService.Format("worldmap.blacksmith.btn.buy", weapon.priceGold);
                    CreateButton(row, "BuyWeaponBtn", label, new Vector2(368f, 0f), new Vector2(246f, 52f),
                        canAfford ? CrimsonBtn : ObsidianDim, () =>
                        {
                            if (runService.TryBuyWeapon(capturedId))
                            {
                                PlayClip(purchaseCoinClip, 0.65f);
                                ShowSmithPage(postBossShopActive, page);
                            }
                            else ShowToast(LocalizationService.Get("worldmap.blacksmith.no_gold"));
                        });
                }
                else
                {
                    if (nextCost >= 0)
                    {
                        bool canAfford = runService.State.gold >= nextCost;
                        string upgLabel = LocalizationService.Format("worldmap.blacksmith.btn.upgrade", nextCost, lvl, lvl + 1);
                        CreateButton(row, "UpgradeBtn", upgLabel, new Vector2(250f, 0f), new Vector2(230f, 52f),
                            canAfford ? CrimsonBtn : ObsidianDim, () =>
                            {
                                if (runService.TryUpgradeWeapon(capturedId))
                                {
                                    PlayClip(purchaseCoinClip, 0.65f);
                                    ShowSmithPage(postBossShopActive, page);
                                }
                                else ShowToast(LocalizationService.Get("worldmap.blacksmith.no_gold"));
                            });
                    }
                    else
                    {
                        CreateButton(row, "MaxBtn", LocalizationService.Get("worldmap.blacksmith.max"),
                            new Vector2(250f, 0f), new Vector2(230f, 52f), ObsidianDim, () => { });
                    }

                    string eqLabel = LocalizationService.Get(equipped ? "worldmap.blacksmith.btn.equipped" : "worldmap.blacksmith.btn.equip");
                    CreateButton(row, "EquipBtn", eqLabel, new Vector2(440f, 0f), new Vector2(126f, 52f),
                        equipped ? BronzeBtnActive : BronzeBtn, () =>
                        {
                            if (!equipped && runService.EquipWeapon(capturedId))
                            {
                                PlayClip(coinChimeClip, 0.6f);
                                ShowSmithPage(postBossShopActive, page);
                            }
                        });
                }
            }

            CreateButton(frame, "LeaveBtn", LocalizationService.Get("worldmap.btn.leave"),
                new Vector2(0f, -304f), new Vector2(300f, 50f), BronzeBtn, () => CloseActiveModal());
        }

        public void OpenMerchantModal(bool isPostBossVisit = false)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.Merchant;
            postBossShopActive = isPostBossVisit;

            RectTransform frame = CreateModalFrame("Merchant Modal", new Vector2(1296f, 844f));
            AddHeaderRibbon(frame, LocalizationService.Get("worldmap.merchant.title"), 356f, 32);
            Text sub = CreateLabel(frame, "Sub", LocalizationService.Get("worldmap.merchant.subtitle"),
                new Vector2(0f, 298f), new Vector2(1080f, 30f), 19, MutedText);
            GameTypography.StyleEpicTitle(sub, 19, MutedText, bold: false);
            CreateGoldPill(frame, new Vector2(516f, 356f));

            // Show the equipped weapons separately from merchandise.
            void EquippedIcon(string id, float x)
            {
                var sprite = ResolveWeaponSprite(id);
                if (!sprite) return;
                var icon = AddGraphic(CreateRect(frame, id, Vector2.one * .5f,
                    new Vector2(x, 356f), new Vector2(48f, 48f)), Color.white);
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
            EquippedIcon(runService.State.equippedMeleeWeaponId, -535f);
            EquippedIcon(runService.State.equippedRangedWeaponId, -469f);

            // Section 1: Active Items (4 cards across top row — crisp 2-line copy, generous margins!)
            Text sec1 = CreateLabel(frame, "SecActive", LocalizationService.Get("worldmap.merchant.sec.active"),
                new Vector2(-388f, 258f), new Vector2(400f, 28f), 21, GoldText);
            sec1.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(sec1, 21, GoldText, bold: true);

            ActiveItemData[] items = runService.Data?.ItemsAndRelics?.activeItems ?? Array.Empty<ActiveItemData>();
            for (int i = 0; i < items.Length && i < 4; i++)
            {
                ActiveItemData item = items[i];
                float x = (i - 1.5f) * 300f;
                RectTransform card = CreateDarkSubRow(frame, $"ItemCard_{item.id}", new Vector2(x, 130f), new Vector2(286f, 214f));

                Image ico = AddGraphic(CreateRect(card, "Icon", Vector2.one * 0.5f, new Vector2(0f, 68f), new Vector2(50f, 50f)), Color.white);
                ico.sprite = GetIndexedSprite(itemAndRelicIcons, i);
                ico.preserveAspect = true;

                string itemName = LocalizationService.Get($"item.{item.id}.name", item.nameZh);
                string itemDesc = LocalizationService.Get($"item.{item.id}.desc", item.descriptionZh);
                Text nm = CreateLabel(card, "Name", itemName,
                    new Vector2(0f, 24f), new Vector2(254f, 28f), 20, GoldText);
                nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 15; nm.resizeTextMaxSize = 20;
                GameTypography.StyleEpicTitle(nm, 20, GoldText, bold: true);

                Text ds = CreateLabel(card, "Desc", itemDesc,
                    new Vector2(0f, -18f), new Vector2(256f, 56f), 16, CreamText);
                ds.horizontalOverflow = HorizontalWrapMode.Wrap;
                ds.verticalOverflow = VerticalWrapMode.Truncate;
                ds.lineSpacing = 1.04f;
                GameTypography.StyleHudPixel(ds, 16, CreamText);

                BindTooltip(card.gameObject, itemName, LocalizationService.Get("worldmap.tooltip.active_item"),
                    itemDesc + "\n" + LocalizationService.Format("worldmap.tooltip.item_charges", item.maxCharges));

                string capturedId = item.id;
                bool canAfford = runService.State.gold >= item.priceGold;
                CreateButton(card, "BuyItemBtn", LocalizationService.Format("worldmap.merchant.btn.buy", item.priceGold),
                    new Vector2(0f, -72f), new Vector2(204f, 40f), canAfford ? CrimsonBtn : ObsidianDim, () =>
                    {
                        if (runService.TryBuyActiveItem(capturedId))
                        {
                            PlayClip(coinChimeClip, 0.75f);
                            OpenMerchantModal(postBossShopActive);
                        }
                        else
                        {
                            ShowToast(LocalizationService.Get(canAfford ? "worldmap.merchant.slots_full" : "worldmap.blacksmith.no_gold"));
                        }
                    });
            }

            // Section 2: Passive Relics (6 cards in 3x2 grid — recessed dark-slate bronze bezels + generous inset buy buttons!)
            int ownedRelicCount = runService.State.ownedRelicIds?.Length ?? 0;
            Text sec2 = CreateLabel(frame, "SecRelics", LocalizationService.Format("worldmap.merchant.sec.relics", ownedRelicCount),
                new Vector2(-388f, -4f), new Vector2(400f, 28f), 21, GoldText);
            sec2.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(sec2, 21, GoldText, bold: true);

            PassiveRelicData[] relics = runService.Data?.ItemsAndRelics?.passiveRelics ?? Array.Empty<PassiveRelicData>();
            for (int i = 0; i < relics.Length && i < 6; i++)
            {
                PassiveRelicData relic = relics[i];
                int col = i % 3;
                int rowIdx = i / 3;
                float x = (col - 1) * 404f;
                float y = -98f - rowIdx * 150f;
                RectTransform card = CreateDarkSubRow(frame, $"RelicCard_{relic.id}", new Vector2(x, y), new Vector2(390f, 138f));

                RectTransform iconRim = CreateRect(card, "IconRim", new Vector2(0f, 0.5f), new Vector2(48f, 4f), new Vector2(66f, 66f));
                AddGraphic(iconRim, BronzeBorder);
                RectTransform iconBg = CreateRect(iconRim, "IconBacking", Vector2.one * 0.5f, Vector2.zero, new Vector2(62f, 62f));
                AddGraphic(iconBg, IconSocketBg);
                Image ico = AddGraphic(CreateRect(iconBg, "Icon", Vector2.one * 0.5f, Vector2.zero, new Vector2(54f, 54f)), Color.white);
                ico.sprite = GetIndexedSprite(itemAndRelicIcons, 4 + i);
                ico.preserveAspect = true;

                string relicName = LocalizationService.Get($"relic.{relic.id}.name", relic.nameZh);
                string relicDesc = LocalizationService.Get($"relic.{relic.id}.desc", relic.descriptionZh);
                Text nm = CreateLabel(card, "Name", relicName,
                    new Vector2(38f, 44f), new Vector2(276f, 26f), 19, GoldText);
                nm.alignment = TextAnchor.MiddleLeft;
                GameTypography.StyleEpicTitle(nm, 19, GoldText, bold: true);

                Text ds = CreateLabel(card, "Desc", relicDesc,
                    new Vector2(38f, 8f), new Vector2(276f, 44f), 16, CreamText);
                ds.alignment = TextAnchor.MiddleLeft;
                ds.horizontalOverflow = HorizontalWrapMode.Wrap;
                ds.verticalOverflow = VerticalWrapMode.Truncate;
                GameTypography.StyleHudPixel(ds, 16, CreamText);

                BindTooltip(card.gameObject, relicName, LocalizationService.Get("worldmap.tooltip.relic"), relicDesc);

                bool owned = runService.HasRelic(relic.id);
                bool canAfford = !owned && runService.State.gold >= relic.priceGold;
                string capturedId = relic.id;
                string btnLabel = owned
                    ? LocalizationService.Get("worldmap.merchant.owned")
                    : LocalizationService.Format("worldmap.merchant.btn.buy", relic.priceGold);
                CreateButton(card, "BuyRelicBtn", btnLabel, new Vector2(88f, -39f), new Vector2(178f, 38f),
                    owned ? BronzeBtnActive : (canAfford ? CrimsonBtn : ObsidianDim), () =>
                    {
                        if (owned)
                            return;
                        if (runService.TryBuyRelic(capturedId))
                        {
                            PlayClip(coinChimeClip, 0.75f);
                            OpenMerchantModal(postBossShopActive);
                        }
                        else ShowToast(LocalizationService.Get("worldmap.blacksmith.no_gold"));
                    });
            }

            CreateButton(frame, "LeaveBtn", LocalizationService.Get("worldmap.btn.leave"),
                new Vector2(0f, -360f), new Vector2(300f, 48f), BronzeBtn, () => CloseActiveModal());
        }

        public void OpenEventModal(string eventId)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.Event;
            EventData evt = runService.GetEventData(eventId);
            activeEventId = evt != null ? evt.id : "evt_e1_arab_caravan";

            RectTransform frame = CreateModalFrame("Event Modal", new Vector2(1060f, 640f));
            RectTransform scroll = CreateParchmentSurface(frame, "EventParchment", Vector2.zero, new Vector2(960f, 540f));

            string loc = LocalizationService.Get($"event.{activeEventId}.location", evt?.locationZh ?? string.Empty);
            string title = LocalizationService.Get($"event.{activeEventId}.title", evt?.titleZh ?? string.Empty);
            string body = LocalizationService.Get($"event.{activeEventId}.body", evt?.bodyZh ?? string.Empty);

            Text header = CreateLabel(scroll, "Header", $"{loc}  ·  {title}",
                new Vector2(0f, 188f), new Vector2(680f, 44f), 28, ParchmentInk);
            GameTypography.StyleParchmentInk(header, 28, ParchmentInk, bold: true);

            Text narrative = CreateLabel(scroll, "Body", body,
                new Vector2(0f, 96f), new Vector2(680f, 118f), 21, ParchmentSubInk);
            narrative.horizontalOverflow = HorizontalWrapMode.Wrap;
            narrative.lineSpacing = 1.18f;
            GameTypography.StyleParchmentInk(narrative, 21, ParchmentSubInk, bold: true);

            EventChoiceData[] choices = evt?.choices ?? Array.Empty<EventChoiceData>();
            for (int i = 0; i < choices.Length; i++)
            {
                EventChoiceData choice = choices[i];
                float y = -26f - i * 76f;
                string label = LocalizationService.Get($"event.{activeEventId}.choice.{choice.id}", choice.labelZh);
                EventChoiceData captured = choice;
                RectTransform btnRect = CreateButton(scroll, $"EventChoice_{choice.id}", label,
                    new Vector2(0f, y), new Vector2(680f, 62f), BronzeBtn, () =>
                    {
                        if (!runService.TryApplyEventChoice(captured, out string ambushStage))
                        {
                            ShowToast(LocalizationService.Get("worldmap.event.not_enough_gold"));
                            return;
                        }
                        PlayClip(coinChimeClip, 0.7f);
                        if (!string.IsNullOrEmpty(ambushStage))
                        {
                            CloseActiveModal(checkSmokeTrigger: false);
                            LaunchBattleStage(ambushStage, runService.State.currentTileIndex, isBoss: false, bonusGold: captured.goldRewardBonus);
                        }
                        else
                        {
                            ShowToast(LocalizationService.Get("worldmap.event.result.done"));
                            CloseActiveModal(checkSmokeTrigger: true);
                        }
                    });
                Text txt = btnRect.GetComponentInChildren<Text>();
                if (txt)
                {
                    txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    GameTypography.StyleHudPixel(txt, 21, CreamText);
                }
            }
        }

        private void AddWeaponPager(RectTransform frame, int count, int page, Vector2 position, Action<int> select)
        {
            int pages = (count + 3) / 4;
            if (pages < 2) return;
            CreateButton(frame, "WeaponPage", $"{page + 1} / {pages}  >", position,
                new Vector2(150f, 44f), BronzeBtn, () => select((page + 1) % pages));
        }

        public void OpenLoadoutModal() => ShowLoadoutPage(0);

        private void ShowLoadoutPage(int page)
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.Loadout;
            RectTransform frame = CreateModalFrame("Loadout Modal", new Vector2(1136f, 756f));
            AddHeaderRibbon(frame, LocalizationService.Get("worldmap.loadout.title"), 312f, 32);
            CreateGoldPill(frame, new Vector2(436f, 312f));

            // Weapons row
            Text wSec = CreateLabel(frame, "SecWep", LocalizationService.Get("worldmap.loadout.weapons"),
                new Vector2(-316f, 236f), new Vector2(360f, 28f), 22, GoldText);
            wSec.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(wSec, 22, GoldText, bold: true);

            string[] owned = GetEraWeapons(runService.State.eraOrder)
                .FindAll(w => runService.OwnsWeapon(w.id)).ConvertAll(w => w.id).ToArray();
            AddWeaponPager(frame, owned.Length, page, new Vector2(420f, 242f), ShowLoadoutPage);
            for (int i = 0; page * 4 + i < owned.Length && i < 4; i++)
            {
                string wid = owned[page * 4 + i];
                WeaponData wd = runService.Data?.GetWeapon(wid);
                if (wd == null) continue;
                int lvl = runService.GetWeaponUpgradeLevel(wid);
                bool eq = string.Equals(wid, runService.State.equippedMeleeWeaponId, StringComparison.Ordinal) ||
                    string.Equals(wid, runService.State.equippedRangedWeaponId, StringComparison.Ordinal);

                float x = (i - 1.5f) * 256f;
                RectTransform card = CreateDarkSubRow(frame, $"LoadoutWep_{wid}", new Vector2(x, 134f), new Vector2(240f, 158f));
                RectTransform icoRim = CreateRect(card, "IcoRim", Vector2.one * 0.5f, new Vector2(0f, 40f), new Vector2(56f, 56f));
                AddGraphic(icoRim, BronzeBorder);
                RectTransform icoBg = CreateRect(icoRim, "IcoBg", Vector2.one * 0.5f, Vector2.zero, new Vector2(52f, 52f));
                AddGraphic(icoBg, IconSocketBg);
                Image ico = AddGraphic(CreateRect(icoBg, "Ico", Vector2.one * 0.5f, Vector2.zero, new Vector2(44f, 44f)), Color.white);
                ico.sprite = ResolveWeaponSprite(wid);
                ico.preserveAspect = true;
                string wName = LocalizationService.Get($"weapon.{wid}.name", wd.nameZh);
                Text nm = CreateLabel(card, "Name", $"{wName} +{lvl}",
                    new Vector2(0f, -6f), new Vector2(216f, 26f), 18, GoldText);
                nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 14; nm.resizeTextMaxSize = 18;
                GameTypography.StyleHudPixel(nm, 18, GoldText);

                BlacksmithRules bRules = runService.Data?.Weapons?.blacksmithRules;
                int wDmg = bRules != null ? WeaponUpgradeCalculator.ComputeScaledDamage(wd, lvl, bRules) : wd.baseDamage;
                string wSlotTag = LocalizationService.Get(string.Equals(wd.slot, "Ranged", StringComparison.OrdinalIgnoreCase)
                    ? "worldmap.tooltip.ranged" : "worldmap.tooltip.melee");
                BindTooltip(card.gameObject, $"{wName} +{lvl}", wSlotTag,
                    LocalizationService.Format("worldmap.tooltip.weapon_stats", wDmg, wd.poiseBreak, wd.fervorGainPerHit)
                    + "\n" + LocalizationService.Get($"weapon.{wid}.desc"));

                string captured = wid;
                CreateButton(card, "EqBtn", LocalizationService.Get(eq ? "worldmap.blacksmith.btn.equipped" : "worldmap.blacksmith.btn.equip"),
                    new Vector2(0f, -44f), new Vector2(158f, 36f), eq ? BronzeBtnActive : BronzeBtn, () =>
                    {
                        if (!eq && runService.EquipWeapon(captured))
                            ShowLoadoutPage(page);
                    });
            }

            // Active Items row
            Text iSec = CreateLabel(frame, "SecItems", LocalizationService.Get("worldmap.loadout.items"),
                new Vector2(-316f, 20f), new Vector2(400f, 28f), 22, GoldText);
            iSec.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(iSec, 22, GoldText, bold: true);

            for (int s = 0; s < 2; s++)
            {
                ActiveItemSlotState slot = runService.State.activeItems != null && s < runService.State.activeItems.Length
                    ? runService.State.activeItems[s] : null;
                float x = (s == 0 ? -258f : 258f);
                RectTransform box = CreateDarkSubRow(frame, $"LoadoutItem_{s}", new Vector2(x, -48f), new Vector2(492f, 84f));
                bool has = slot != null && !string.IsNullOrEmpty(slot.itemId);
                if (has)
                {
                    int iconIdx = ResolveActiveItemIconIndex(slot.itemId);
                    Image ico = AddGraphic(CreateRect(box, "Ico", new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(52f, 52f)), Color.white);
                    ico.sprite = GetIndexedSprite(itemAndRelicIcons, iconIdx);
                    ico.preserveAspect = true;
                    string itemNm = LocalizationService.Get($"item.{slot.itemId}.name");
                    string label = $"[{s + 1}]  {itemNm}  ({slot.charges}/{slot.maxCharges})";
                    Text t = CreateLabel(box, "Text", label, new Vector2(36f, 0f), new Vector2(378f, 34f), 20, CreamText);
                    t.alignment = TextAnchor.MiddleLeft;
                    GameTypography.StyleEpicTitle(t, 20, CreamText, bold: false);
                    BindTooltip(box.gameObject, itemNm, LocalizationService.Get("worldmap.tooltip.active_item"),
                        LocalizationService.Get($"item.{slot.itemId}.desc") + "\n" +
                        LocalizationService.Format("worldmap.tooltip.item_charges", slot.maxCharges));
                }
                else
                {
                    Text t = CreateLabel(box, "Empty", $"[{s + 1}]  {LocalizationService.Get("worldmap.loadout.empty")}",
                        Vector2.zero, new Vector2(380f, 34f), 20, MutedText);
                    GameTypography.StyleHudPixel(t, 20, MutedText);
                }
            }

            // Passive Relics row (recessed dark-slate bronze bezels + legible padded names)
            Text rSec = CreateLabel(frame, "SecRelics", LocalizationService.Get("worldmap.loadout.relics"),
                new Vector2(-316f, -120f), new Vector2(360f, 28f), 22, GoldText);
            rSec.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(rSec, 22, GoldText, bold: true);

            string[] relics = runService.State.ownedRelicIds ?? Array.Empty<string>();
            for (int r = 0; r < 6; r++)
            {
                float x = (r - 2.5f) * 170f;
                RectTransform cell = CreateDarkSubRow(frame, $"RelicSlot_{r}", new Vector2(x, -198f), new Vector2(160f, 108f));
                if (r < relics.Length && !string.IsNullOrEmpty(relics[r]))
                {
                    string rName = LocalizationService.Get($"relic.{relics[r]}.name");
                    RectTransform rRim = CreateRect(cell, "IcoRim", Vector2.one * 0.5f, new Vector2(0f, 18f), new Vector2(48f, 48f));
                    AddGraphic(rRim, BronzeBorder);
                    RectTransform rBack = CreateRect(rRim, "IcoBg", Vector2.one * 0.5f, Vector2.zero, new Vector2(44f, 44f));
                    AddGraphic(rBack, IconSocketBg);
                    Image ico = AddGraphic(CreateRect(rBack, "Ico", Vector2.one * 0.5f, Vector2.zero, new Vector2(38f, 38f)), Color.white);
                    ico.sprite = GetIndexedSprite(itemAndRelicIcons, ResolveRelicIconIndex(relics[r]));
                    ico.preserveAspect = true;
                    Text nm = CreateLabel(cell, "Name", rName,
                        new Vector2(0f, -24f), new Vector2(140f, 28f), 15, CreamText);
                    nm.horizontalOverflow = HorizontalWrapMode.Wrap;
                    nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 13; nm.resizeTextMaxSize = 15;
                    GameTypography.StyleHudPixel(nm, 15, CreamText);
                    BindTooltip(cell.gameObject, rName, LocalizationService.Get("worldmap.tooltip.relic"),
                        LocalizationService.Get($"relic.{relics[r]}.desc"));
                }
                else
                {
                    Text emp = CreateLabel(cell, "Empty", LocalizationService.Get("worldmap.loadout.empty"),
                        Vector2.zero, new Vector2(120f, 24f), 16, MutedText);
                    GameTypography.StyleHudPixel(emp, 16, MutedText);
                }
            }

            CreateButton(frame, "CloseBtn", LocalizationService.Get("worldmap.btn.close"),
                new Vector2(0f, -314f), new Vector2(260f, 48f), BronzeBtn, () => CloseActiveModal(checkSmokeTrigger: false));
        }

        private static void CreateChoiceText(RectTransform card, string name, string key,
            float y, float height, bool title)
        {
            int size = title ? 24 : 19;
            Color ink = title ? ParchmentInk : ParchmentSubInk;
            Text text = CreateLabel(card, name, LocalizationService.Get(key), new Vector2(0f, y),
                new Vector2(card.sizeDelta.x - 48f, height), size, ink);
            GameTypography.StyleParchmentInk(text, size, ink, bold: true);
            text.resizeTextMinSize = title ? 16 : 14;
            if (!title) text.lineSpacing = 1.15f;
        }

        public void OpenPostBossChoiceModal()
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.PostBossChoice;
            RectTransform frame = CreateModalFrame("PostBoss Choice Modal", new Vector2(1020f, 540f));
            string bossTitleKey = IsEra2 ? "boss.victory.era2.title" : "boss.victory.title";
            string bossSubKey = IsEra2 ? "boss.victory.era2.subtitle" : "boss.victory.subtitle";
            if (runService.LateTrial) { bossTitleKey = "trial.boss.title"; bossSubKey = "trial.boss.subtitle"; }
            AddHeaderRibbon(frame, LocalizationService.Get(bossTitleKey), 208f, 32, width: 620f);
            CreateGoldPill(frame, new Vector2(398f, 208f));

            Text sub = CreateLabel(frame, "Sub", LocalizationService.Get(bossSubKey),
                new Vector2(0f, 134f), new Vector2(900f, 56f), 23, CreamText);
            sub.horizontalOverflow = HorizontalWrapMode.Wrap;
            GameTypography.StyleEpicTitle(sub, 23, CreamText, bold: false);

            // Choice 1: Blacksmith Forge
            RectTransform smithCard = CreateVerticalParchmentSurface(frame, "PostBoss_Blacksmith", new Vector2(-228f, -66f), new Vector2(416f, 304f));
            Image sSeal = AddGraphic(CreateRect(smithCard, "Seal", Vector2.one * 0.5f, new Vector2(0f, 94f), new Vector2(80f, 80f)), Color.white);
            sSeal.sprite = GetIndexedSprite(prefWaxSeals, 0);
            sSeal.preserveAspect = true;
            CreateChoiceText(smithCard, "CardTitle", "worldmap.blacksmith.title", 29f, 42f, true);
            CreateChoiceText(smithCard, "Desc", "boss.victory.choose_blacksmith", -34f, 80f, false);
            CreateButton(smithCard, "GoSmithBtn", LocalizationService.Get("worldmap.blacksmith.title"),
                new Vector2(0f, -104f), new Vector2(352f, 48f), CrimsonBtn, () =>
                {
                    PlayClip(forgeClangClip, 0.7f);
                    OpenBlacksmithModal(isPostBossVisit: true);
                });

            // Choice 2: Traveling Merchant
            RectTransform merchCard = CreateVerticalParchmentSurface(frame, "PostBoss_Merchant", new Vector2(228f, -66f), new Vector2(416f, 304f));
            Image mSeal = AddGraphic(CreateRect(merchCard, "Seal", Vector2.one * 0.5f, new Vector2(0f, 94f), new Vector2(80f, 80f)), Color.white);
            mSeal.sprite = GetIndexedSprite(prefWaxSeals, 1);
            mSeal.preserveAspect = true;
            CreateChoiceText(merchCard, "CardTitle", "worldmap.merchant.title", 29f, 42f, true);
            CreateChoiceText(merchCard, "Desc", "boss.victory.choose_merchant", -34f, 80f, false);
            CreateButton(merchCard, "GoMerchBtn", LocalizationService.Get("worldmap.merchant.title"),
                new Vector2(0f, -104f), new Vector2(352f, 48f), CrimsonBtn, () =>
                {
                    PlayClip(coinChimeClip, 0.7f);
                    OpenMerchantModal(isPostBossVisit: true);
                });
        }

        public void OpenEraCompleteModal()
        {
            CloseActiveModal(checkSmokeTrigger: false);
            activeModal = WorldMapModalKind.EraComplete;
            int eraOrd = runService?.State?.eraOrder ?? 1;
            int totalEras = runService?.Data?.Eras?.campaignRules?.totalEras ?? 4;
            bool canAdvanceNext = runService?.State?.campaignFinished != true && eraOrd < totalEras;
            RectTransform frame = CreateModalFrame("Era Complete Modal", new Vector2(920f, 470f));
            string titleKey = eraOrd == 1 ? "era1.complete.title" : (eraOrd == 2 ? "era2.complete.title" : "era3.complete.title");
            string bodyKey = eraOrd == 1 ? "era1.complete.body" : (eraOrd == 2 ? "era2.complete.body" : "era3.complete.body");
            if (eraOrd == 4) { titleKey = "era4.complete.title"; bodyKey = "era4.complete.body"; }
            if (eraOrd == 2 && canAdvanceNext) bodyKey = "trial.era2.complete";
            AddHeaderRibbon(frame, LocalizationService.Get(titleKey), 168f, 34);

            Text body = CreateLabel(frame, "Body", LocalizationService.Get(bodyKey),
                new Vector2(0f, 40f), new Vector2(800f, 128f), 23, CreamText);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            GameTypography.StyleEpicTitle(body, 23, CreamText, bold: false);

            if (canAdvanceNext)
            {
                string advBtnKey = eraOrd == 1 ? "worldmap.btn.advance_era2" :
                    (eraOrd == 2 ? "worldmap.btn.advance_era3" : "worldmap.btn.advance_era4");
                CreateButton(frame, "AdvanceEra2Btn", eraOrd == 3
                    ? (LocalizationService.IsEnglish ? "Era IV" : "进入第四时代") : LocalizationService.Get(advBtnKey),
                    new Vector2(-180f, -138f), new Vector2(360f, 56f), CrimsonBtn, () =>
                    {
                        PlayClip(forgeClangClip, 0.75f);
                        AdvanceIntoEra2();
                    });
                CreateButton(frame, "NewRunBtn", LocalizationService.Get("worldmap.btn.new_run"),
                    new Vector2(210f, -138f), new Vector2(280f, 56f), BronzeBtn, () =>
                    {
                        runService.StartNewCampaign();
                        RebuildTrackNodes();
                        RefreshAllVisuals();
                        OpenPreferenceModal();
                    });
            }
            else
            {
                if(eraOrd==4)
                    CreateButton(frame,"ReturnMap",LocalizationService.IsEnglish?"World map":"返回地图",
                        new Vector2(-190,-138),new Vector2(300,56),BronzeBtn,()=>CloseActiveModal(false));
                CreateButton(frame, "NewRunBtn", LocalizationService.Get("worldmap.btn.new_run"),
                    new Vector2(eraOrd==4?190f:0f, -138f), new Vector2(320f, 56f), CrimsonBtn, () =>
                    {
                        runService.StartNewCampaign();
                        RebuildTrackNodes();
                        RefreshAllVisuals();
                        OpenPreferenceModal();
                    });
            }
        }

        public void AdvanceIntoEra2()
        {
            int totalEras = runService?.Data?.Eras?.campaignRules?.totalEras ?? 4;
            if (activeModal != WorldMapModalKind.EraComplete || runService?.State == null ||
                runService.State.campaignFinished || runService.State.eraOrder >= totalEras || !runService.State.era1Completed ||
                runService.State.awaitingPostBossChoice || !runService.AdvanceToNextEra())
                return;
            CloseActiveModal(checkSmokeTrigger: false);
            RebuildTrackNodes();
            RefreshAllVisuals();
            OpenPreferenceModal();
        }

        // ---------------- UI CONSTRUCTION ----------------
        private void BuildWorldMapUi()
        {
            var canvasGo = new GameObject("WorldMap_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            rootCanvas = canvasGo.GetComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            rootCanvas.sortingOrder = 10;
            rootCanvas.pixelPerfect = false;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = (RectTransform)canvasGo.transform;

            // 1. Antique Parchment World Map Base (framed cleanly at 1.48x strategic theater scale)
            RectTransform mapViewport = CreateStretchRect(canvasRect, "MapViewport");
            mapViewport.gameObject.AddComponent<RectMask2D>();
            RectTransform bgRect = CreateRect(mapViewport, "ParchmentBaseMap", Vector2.one * 0.5f,
                new Vector2((0.5f - MapFocusX) * 1920f * MapTheaterZoom, (MapFocusY - 0.5f) * 1080f * MapTheaterZoom),
                new Vector2(1920f * MapTheaterZoom, 1080f * MapTheaterZoom));
            baseMapImage = AddGraphic(bgRect, Color.white);
            baseMapImage.sprite = parchmentBaseMap;
            baseMapImage.preserveAspect = false;

            // 2. Dynamic Mediterranean / European Track Layer
            trackLayer = CreateStretchRect(canvasRect, "CampaignTrackLayer");

            // 3. Top-Left Era Banner (Classical Era + Preference Seal + Gold + Loadout)
            BuildTopLeftBanner(canvasRect);

            // 4. Top-Right Continuous War Smoke Meter + Bilingual Toggle
            BuildTopRightWarSmokeBar(canvasRect);

            // 5. Bottom-Center Location Ribbon & Toast
            BuildBottomLocationRibbon(canvasRect);

            // 6. Bottom-Right Direct-Click 3-Tone Flat Pixel Bone Die (ZERO ROLL BUTTON!)
            BuildClickableBoneDie(canvasRect);

            // 7. Modal Overlay Layer & Top-most Hover Tooltip Layer
            modalLayer = CreateStretchRect(canvasRect, "ModalOverlayLayer");
            BuildHoverTooltipPanel(canvasRect);

            RebuildTrackNodes();
            EnsureEventSystem();
        }

        private void BuildHoverTooltipPanel(RectTransform parent)
        {
            tooltipPanel = CreateRect(parent, "FloatingItemTooltip", Vector2.zero, new Vector2(960f, 540f), new Vector2(408f, 148f));
            Image bg = AddGraphic(tooltipPanel, tooltipFrameSprite ? Color.white : Obsidian);
            bg.sprite = tooltipFrameSprite;
            bg.type = tooltipFrameSprite && tooltipFrameSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            bg.pixelsPerUnitMultiplier = 1.55f;
            bg.raycastTarget = false;

            tooltipTitle = CreateLabel(tooltipPanel, "TipTitle", "", new Vector2(0f, 0f), new Vector2(354f, 30f), 21, GoldText);
            tooltipTitle.rectTransform.anchorMin = tooltipTitle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            tooltipTitle.rectTransform.anchoredPosition = new Vector2(0f, -30f);
            tooltipTitle.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleEpicTitle(tooltipTitle, 21, GoldText, bold: true);

            tooltipTag = CreateLabel(tooltipPanel, "TipTag", "", new Vector2(0f, 0f), new Vector2(354f, 22f), 16, new Color32(224, 204, 170, 255));
            tooltipTag.rectTransform.anchorMin = tooltipTag.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            tooltipTag.rectTransform.anchoredPosition = new Vector2(0f, -56f);
            tooltipTag.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleHudPixel(tooltipTag, 16, new Color32(224, 204, 170, 255));

            tooltipBody = CreateLabel(tooltipPanel, "TipBody", "", new Vector2(0f, 0f), new Vector2(354f, 76f), 17, CreamText);
            tooltipBody.rectTransform.anchorMin = tooltipBody.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            tooltipBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            tooltipBody.rectTransform.anchoredPosition = new Vector2(0f, -72f);
            tooltipBody.alignment = TextAnchor.UpperLeft;
            tooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            tooltipBody.verticalOverflow = VerticalWrapMode.Truncate;
            tooltipBody.lineSpacing = 1.15f;
            GameTypography.StyleHudPixel(tooltipBody, 17, CreamText);

            tooltipPanel.gameObject.SetActive(false);
        }

        private void BindTooltip(GameObject target, string title, string tag, string body)
        {
            if (!target)
                return;
            Image ray = target.GetComponent<Image>();
            if (ray)
                ray.raycastTarget = true;
            var trigger = target.GetComponent<EventTrigger>() ?? target.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => ShowTooltip(title, tag, body));
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideTooltip());
            trigger.triggers.Add(enter);
            trigger.triggers.Add(exit);
        }

        public void ShowTooltip(string title, string tag, string body)
        {
            if (!tooltipPanel)
                return;
            tooltipPinnedForQa = false;
            tooltipVisible = true;
            tooltipTitle.text = title;
            GameTypography.StyleEpicTitle(tooltipTitle, 21, GoldText, bold: true);
            tooltipTag.text = tag;
            GameTypography.StyleHudPixel(tooltipTag, 16, new Color32(224, 204, 170, 255));
            tooltipBody.text = body;
            GameTypography.StyleHudPixel(tooltipBody, 17, CreamText);

            // Dynamically fit tooltip panel height to content (eliminates empty bottom void)
            TextGenerationSettings settings = tooltipBody.GetGenerationSettings(new Vector2(354f, 0f));
            float bodyH = Mathf.Clamp(tooltipBody.cachedTextGeneratorForLayout.GetPreferredHeight(body ?? string.Empty, settings), 28f, 148f);
            tooltipBody.rectTransform.sizeDelta = new Vector2(354f, bodyH + 6f);
            tooltipPanel.sizeDelta = new Vector2(408f, Mathf.Clamp(72f + bodyH + 26f, 122f, 240f));

            tooltipPanel.SetAsLastSibling();
            tooltipPanel.gameObject.SetActive(true);
            UpdateFloatingTooltipPosition();
        }

        public void ShowTooltipForQa(string title, string tag, string body, Vector2 canvasPos)
        {
            ShowTooltip(title, tag, body);
            tooltipPinnedForQa = true;
            if (tooltipPanel)
                tooltipPanel.anchoredPosition = canvasPos;
        }

        public void HideTooltip()
        {
            tooltipVisible = false;
            tooltipPinnedForQa = false;
            if (tooltipPanel)
                tooltipPanel.gameObject.SetActive(false);
        }

        private void UpdateFloatingTooltipPosition()
        {
            if (!tooltipVisible || tooltipPinnedForQa || !tooltipPanel || Pointer.current == null)
                return;

            Vector2 screen = Pointer.current.position.ReadValue();
            float sx = Screen.width > 0 ? screen.x / Screen.width * 1920f : 960f;
            float sy = Screen.height > 0 ? screen.y / Screen.height * 1080f : 540f;
            Vector2 size = tooltipPanel.sizeDelta;
            float x = sx + size.x * 0.5f + 22f;
            float y = sy - size.y * 0.5f - 18f;
            if (x + size.x * 0.5f > 1896f)
                x = sx - size.x * 0.5f - 22f;
            if (y - size.y * 0.5f < 24f)
                y = sy + size.y * 0.5f + 18f;
            tooltipPanel.anchoredPosition = new Vector2(
                Mathf.Clamp(x, size.x * 0.5f + 24f, 1896f - size.x * 0.5f),
                Mathf.Clamp(y, size.y * 0.5f + 24f, 1056f - size.y * 0.5f));
        }

        private void BuildTopLeftBanner(RectTransform parent)
        {
            RectTransform panel = CreateSlotHudSurface(parent, "TopLeft_EraBanner", new Vector2(0f, 1f), new Vector2(256f, -72f), new Vector2(476f, 108f));

            eraTitleLabel = CreateLabel(panel, "EraTitle", "", new Vector2(4f, 22f), new Vector2(424f, 36f), 26, GoldText);
            eraTitleLabel.alignment = TextAnchor.MiddleLeft;
            eraTitleLabel.resizeTextForBestFit = true; eraTitleLabel.resizeTextMinSize = 18; eraTitleLabel.resizeTextMaxSize = 26;
            GameTypography.StyleEpicTitle(eraTitleLabel, 26, GoldText, bold: true);

            eraSubLabel = CreateLabel(panel, "EraSub", "", new Vector2(-148f, -21f), new Vector2(120f, 28f), 19, MutedText);
            eraSubLabel.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleHudPixel(eraSubLabel, 19, MutedText);

            // Crimson Preference Wax Seal
            RectTransform sealR = CreateRect(panel, "PrefWaxSeal", Vector2.one * 0.5f, new Vector2(-62f, -21f), new Vector2(40f, 40f));
            prefSealImage = AddGraphic(sealR, Color.white);
            prefSealImage.preserveAspect = true;

            // Gold Coin + Count
            RectTransform coinR = CreateRect(panel, "GoldCoin", Vector2.one * 0.5f, new Vector2(0f, -21f), new Vector2(28f, 28f));
            Image coinImg = AddGraphic(coinR, Color.white);
            coinImg.sprite = iconGoldCoin;
            coinImg.preserveAspect = true;
            goldLabel = CreateLabel(panel, "GoldCount", "90", new Vector2(56f, -21f), new Vector2(80f, 30f), 22, GoldText);
            goldLabel.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleHudPixel(goldLabel, 22, GoldText);

            // Loadout Button
            RectTransform loadBtn = CreateButton(panel, "LoadoutBtn", "", new Vector2(154f, -21f), new Vector2(124f, 34f), BronzeBtn, () =>
            {
                if (!isRollingOrMoving)
                    OpenLoadoutModal();
            });
            loadoutBtnLabel = loadBtn.GetComponentInChildren<Text>();
            GameTypography.StyleHudPixel(loadoutBtnLabel, 18, CreamText);
        }

        private void BuildTopRightWarSmokeBar(RectTransform parent)
        {
            RectTransform panel = CreateSlotHudSurface(parent, "TopRight_WarSmokeBar", Vector2.one, new Vector2(-304f, -54f), new Vector2(572f, 70f));

            warSmokeLabel = CreateLabel(panel, "WarSmokeTitle", "", new Vector2(-150f, 0f), new Vector2(224f, 34f), 22, GoldText);
            warSmokeLabel.alignment = TextAnchor.MiddleLeft;
            warSmokeLabel.resizeTextForBestFit = true; warSmokeLabel.resizeTextMinSize = 16; warSmokeLabel.resizeTextMaxSize = 22;
            GameTypography.StyleEpicTitle(warSmokeLabel, 22, GoldText, bold: true);

            // Continuous horizontal forged-bronze War Smoke progress bar (NO segmented square boxes!)
            RectTransform barFrameRect = CreateRect(panel, "WarSmokeFrame", Vector2.one * 0.5f, new Vector2(88f, 0f), new Vector2(246f, 30f));
            Image frameImg = AddGraphic(barFrameRect, Color.white);
            frameImg.sprite = warSmokeFrameSprite;
            frameImg.type = warSmokeFrameSprite && warSmokeFrameSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;

            RectTransform fillRect = CreateRect(barFrameRect, "WarSmokeContinuousFill", Vector2.one * 0.5f, Vector2.zero, new Vector2(230f, 16f));
            warSmokeFill = AddGraphic(fillRect, Color.white);
            warSmokeFill.sprite = warSmokeFillSprite;
            warSmokeFill.type = Image.Type.Filled;
            warSmokeFill.fillMethod = Image.FillMethod.Horizontal;
            warSmokeFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            warSmokeFill.fillAmount = 0f;

            // Crimson Ares Helmet Wax Seal cap on right end of War Smoke bar
            RectTransform aresCap = CreateRect(panel, "AresSealCap", Vector2.one * 0.5f, new Vector2(244f, 0f), new Vector2(52f, 52f));
            Image capImg = AddGraphic(aresCap, Color.white);
            capImg.sprite = GetIndexedSprite(prefWaxSeals, 3);
            capImg.preserveAspect = true;

            // Bilingual 中/EN toggle + New Campaign + Quit utility buttons cleanly aligned beneath top-right bar
            RectTransform langBtn = CreateButton(parent, "LanguageToggleBtn", "", new Vector2(0f, 0f), new Vector2(114f, 38f), BronzeBtn,
                () => LocalizationService.ToggleLanguage());
            langBtn.anchorMin = langBtn.anchorMax = Vector2.one;
            langBtn.anchoredPosition = new Vector2(-78f, -118f);
            langBtnLabel = langBtn.GetComponentInChildren<Text>();
            GameTypography.StyleHudPixel(langBtnLabel, 19, CreamText);

            RectTransform resetBtn = CreateButton(parent, "ResetRunBtn", "", new Vector2(0f, 0f), new Vector2(114f, 38f), BronzeBtn, () =>
            {
                if (isRollingOrMoving) return;
                runService.StartNewCampaign();
                RebuildTrackNodes();
                RefreshAllVisuals();
                OpenPreferenceModal();
            });
            resetBtn.anchorMin = resetBtn.anchorMax = Vector2.one;
            resetBtn.anchoredPosition = new Vector2(-202f, -118f);
            resetRunBtnLabel = resetBtn.GetComponentInChildren<Text>();
            GameTypography.StyleHudPixel(resetRunBtnLabel, 18, CreamText);

            RectTransform quitBtn = CreateButton(parent, "QuitGameBtn", "", new Vector2(0f, 0f), new Vector2(98f, 38f), CrimsonBtn, () =>
            {
                Application.Quit();
            });
            quitBtn.anchorMin = quitBtn.anchorMax = Vector2.one;
            quitBtn.anchoredPosition = new Vector2(-318f, -118f);
            quitBtnLabel = quitBtn.GetComponentInChildren<Text>();
            if (GameDataLoader.BalancePreview)
            {
                var camp=CreateButton(parent,"CampPractice","",Vector2.zero,new Vector2(162,38),BronzeBtn,()=>{
                    if (activeModal!=WorldMapModalKind.None || isRollingOrMoving) return;
                    CampaignShell.Started=true;
                    SceneManager.LoadScene("Tutorial_Ferry");
                });
                camp.anchorMin=camp.anchorMax=Vector2.one;
                camp.anchoredPosition=new Vector2(-462,-118);
                campLabel=camp.GetComponentInChildren<Text>();
            }
            GameTypography.StyleHudPixel(quitBtnLabel, 18, CreamText);
        }

        private void BuildBottomLocationRibbon(RectTransform parent)
        {
            RectTransform ribbon = CreateTitlePlaqueSurface(parent, "Bottom_LocationRibbon", new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(1140f, 58f));
            locationBannerLabel = CreateLabel(ribbon, "LocationText", "", Vector2.zero, new Vector2(960f, 40f), 22, CreamText);
            locationBannerLabel.resizeTextForBestFit = true; locationBannerLabel.resizeTextMinSize = 15; locationBannerLabel.resizeTextMaxSize = 22;
            GameTypography.StyleEpicTitle(locationBannerLabel, 22, CreamText, bold: true);

            // Toast notification near top center
            RectTransform toastR = CreateTitlePlaqueSurface(parent, "ToastBanner", new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(840f, 56f));
            toastPanel = toastR.gameObject;
            toastLabel = CreateLabel(toastR, "ToastText", "", Vector2.zero, new Vector2(680f, 40f), 21, GoldText);
            toastLabel.resizeTextForBestFit = true; toastLabel.resizeTextMinSize = 15; toastLabel.resizeTextMaxSize = 21;
            GameTypography.StyleEpicTitle(toastLabel, 21, GoldText, bold: true);
            toastPanel.SetActive(false);
        }

        private void BuildClickableBoneDie(RectTransform parent)
        {
            // Direct-click Antique Bone Die in bottom-right corner — ZERO "ROLL" button & ZERO flat square box!
            dieRect = CreateRect(parent, "ClickableBoneDie", new Vector2(1f, 0f), new Vector2(-134f, 122f), new Vector2(124f, 124f));

            RectTransform faceRect = CreateRect(dieRect, "DieFace", Vector2.one * 0.5f, Vector2.zero, new Vector2(120f, 120f));
            dieImage = AddGraphic(faceRect, Color.white);
            dieImage.preserveAspect = true;
            dieImage.raycastTarget = true;

            dieButton = dieRect.gameObject.AddComponent<Button>();
            dieButton.targetGraphic = dieImage;
            dieButton.navigation = new Navigation { mode = Navigation.Mode.None };
            dieButton.onClick.AddListener(TriggerDiceRoll);

            // Forged bronze-rimmed dark-slate mini-plaque cleanly inset from screen edges (ZERO flat dark box!)
            RectTransform hintPill = CreateSlotHudSurface(parent, "DieHintPill", new Vector2(1f, 0f), new Vector2(-156f, 38f), new Vector2(272f, 40f));
            RectTransform hintR = CreateRect(hintPill, "DieHint", Vector2.one * 0.5f, Vector2.zero, new Vector2(246f, 28f));
            diceHintLabel = hintR.gameObject.AddComponent<Text>();
            diceHintLabel.alignment = TextAnchor.MiddleCenter;
            diceHintLabel.resizeTextForBestFit = true; diceHintLabel.resizeTextMinSize = 13; diceHintLabel.resizeTextMaxSize = 17;
            diceHintLabel.raycastTarget = false;
            GameTypography.StyleHudPixel(diceHintLabel, 17, CreamText);

            SetRestingDieFace(runService?.State?.lastRolledDie ?? 1);
        }

        private void RebuildTrackNodes()
        {
            for (int i = trackLayer.childCount - 1; i >= 0; i--)
            {
                GameObject child = trackLayer.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
            nodeRects.Clear();
            nodeImages.Clear();
            nodeFlags.Clear();
            pathSegments.Clear();

            WorldMapNodeState[] nodes = runService?.State?.nodes;
            if (nodes == null || nodes.Length == 0)
                return;

            // 1. Dashed antique ink connector segments between consecutive tiles
            for (int i = 0; i < nodes.Length - 1; i++)
            {
                Vector2 a = GetTileCanvasPosition(i);
                Vector2 b = GetTileCanvasPosition(i + 1);
                Vector2 diff = b - a;
                float dist = diff.magnitude;
                float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                int dashes = Mathf.Max(2, Mathf.RoundToInt(dist / 14f));
                for (int d = 0; d < dashes; d++)
                {
                    float t0 = (d + 0.18f) / dashes;
                    float t1 = (d + 0.72f) / dashes;
                    Vector2 mid = Vector2.Lerp(a, b, (t0 + t1) * 0.5f);
                    float len = dist * (t1 - t0);
                    RectTransform dash = CreateRect(trackLayer, $"Dash_{i}_{d}", Vector2.zero, mid, new Vector2(len, 4f));
                    dash.localRotation = Quaternion.Euler(0f, 0f, angle);
                    Image img = AddGraphic(dash, InkPath);
                    pathSegments.Add(img);
                }
            }

            // 2. Node Medallions + Standard Roman Aquila Banners + Crimson Cannae Boss Wax Seal
            for (int i = 0; i < nodes.Length; i++)
            {
                WorldMapNodeState node = nodes[i];
                bool isBoss = node.nodeType == WorldMapNodeType.Boss;
                float size = isBoss ? 68f : 44f;
                Vector2 pos = GetTileCanvasPosition(i);

                RectTransform rect = CreateRect(trackLayer, $"Tile_{i:D2}_{node.locationId}", Vector2.zero, pos, new Vector2(size, size));
                Image img = AddGraphic(rect, Color.white);
                img.preserveAspect = true;
                img.raycastTarget = true;

                // Pointer hover listener to inspect real historical place name on bottom ribbon
                int capturedIdx = i;
                var trigger = rect.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ =>
                {
                    hoveredTileIndex = capturedIdx;
                    UpdateLocationBanner(capturedIdx);
                });
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ =>
                {
                    hoveredTileIndex = -1;
                    UpdateLocationBanner(runService.State.currentTileIndex);
                });
                trigger.triggers.Add(enter);
                trigger.triggers.Add(exit);

                nodeRects.Add(rect);
                nodeImages.Add(img);

                // Standard Era Banner Flag planted beside Start & cleared Battle nodes
                Vector2 flagOffset = IsEra2 ? new Vector2(22f, 20f) : new Vector2(20f, 16f);
                Vector2 flagSize = IsEra2 ? new Vector2(36f, 54f) : new Vector2(26f, 39f);
                RectTransform flagRect = CreateRect(rect, "RomanStandardFlag", Vector2.one * 0.5f, flagOffset, flagSize);
                Image flagImg = AddGraphic(flagRect, Color.white);
                flagImg.sprite = runService.State.eraOrder == 4 && napoleonStandardSprite ? napoleonStandardSprite : IsEra3 ? (byzantineStandardSprite ? byzantineStandardSprite : medievalStandardSprite) :
                    (IsEra2 ? (medievalStandardSprite ? medievalStandardSprite : romanStandardSprite) : romanStandardSprite);
                flagImg.preserveAspect = true;
                flagRect.gameObject.SetActive(false);
                nodeFlags.Add(flagRect.gameObject);
            }

            // 3. Era-Matched Cast-Iron Hero Pawn standing on current tile
            pawnRect = CreateRect(trackLayer, "HeroPawn", Vector2.zero,
                GetTileCanvasPosition(runService.State.currentTileIndex) + new Vector2(0f, 26f), new Vector2(54f, 72f));
            Image pawnImg = AddGraphic(pawnRect, Color.white);
            pawnImg.sprite = runService.State.eraOrder == 4 && heroPawnEra4Sprite ? heroPawnEra4Sprite : IsEra3 ? (heroPawnEra3Sprite ? heroPawnEra3Sprite : heroPawnEra2Sprite) :
                (IsEra2 ? (heroPawnEra2Sprite ? heroPawnEra2Sprite : heroPawnSprite) : heroPawnSprite);
            pawnImg.preserveAspect = true;
        }

        private bool IsEra2 => runService?.State != null && runService.State.eraOrder >= 2;
        private bool IsEra3 => runService?.State != null && runService.State.eraOrder >= 3;

        private Vector2 GetTileCanvasPosition(int tileIndex)
        {
            WorldMapNodeState[] nodes = runService?.State?.nodes;
            if (nodes == null || nodes.Length == 0)
                return new Vector2(960f, 540f);
            int idx = Mathf.Clamp(tileIndex, 0, nodes.Length - 1);
            float sx = ((nodes[idx].mapX - MapFocusX) * MapTheaterZoom + 0.5f) * 1920f;
            float sy = (1f - ((nodes[idx].mapY - MapFocusY) * MapTheaterZoom + 0.5f)) * 1080f;
            return new Vector2(sx, sy);
        }

        public void RefreshAllVisuals()
        {
            if (runService?.State == null)
                return;

            RefreshTopHud();
            RefreshTrackVisuals();
            UpdateLocationBanner(hoveredTileIndex >= 0 ? hoveredTileIndex : runService.State.currentTileIndex);
            SetRestingDieFace(runService.State.lastRolledDie);
            if (diceHintLabel)
            {
                diceHintLabel.gameObject.SetActive(!runService.State.campaignFinished);
                diceHintLabel.text = LocalizationService.Get(runService.State.pendingBattleSuspended
                    ? "worldmap.battle.resume_hint" : "worldmap.dice.hint");
            }
            if (langBtnLabel)
                langBtnLabel.text = LocalizationService.Get("ui.lang.toggle");
        }

        private void RefreshTopHud()
        {
            RunStateData st = runService.State;
            if (eraTitleLabel)
            {
                eraTitleLabel.text = LocalizationService.Get($"worldmap.era.{st.eraOrder}.title");
                GameTypography.StyleEpicTitle(eraTitleLabel, 28, GoldText, bold: true);
            }
            if (eraSubLabel)
                eraSubLabel.text = LocalizationService.Format("worldmap.status.tile", st.currentTileIndex, Mathf.Max(12, st.nodes.Length - 1));
            if (goldLabel)
                goldLabel.text = st.gold.ToString();
            if (loadoutBtnLabel)
                loadoutBtnLabel.text = LocalizationService.Get("worldmap.btn.loadout");
            if (resetRunBtnLabel)
                resetRunBtnLabel.text = LocalizationService.Get("worldmap.btn.reset");
            if (campLabel) campLabel.text=LocalizationService.IsEnglish?"Camp practice":"\u8425\u5730\u7ec3\u4e60";
            if (quitBtnLabel)
                quitBtnLabel.text = LocalizationService.Get("worldmap.btn.quit");

            if (prefSealImage)
            {
                int sealIdx = st.preferredNodeType switch
                {
                    WorldMapNodeType.Merchant => 1,
                    WorldMapNodeType.Event => 2,
                    _ => 0
                };
                prefSealImage.sprite = GetIndexedSprite(prefWaxSeals, sealIdx);
                prefSealImage.enabled = st.preferenceChosen;
            }

            if (warSmokeLabel)
            {
                warSmokeLabel.text = LocalizationService.Format("worldmap.war_smoke.label", st.warSmoke, runService.WarSmokeMax);
                GameTypography.StyleEpicTitle(warSmokeLabel, 23, st.warSmoke >= runService.WarSmokeMax ? new Color32(255, 130, 96, 255) : GoldText, bold: true);
            }

            if (!Application.isPlaying && warSmokeFill)
            {
                displayedSmokeRatio = Mathf.Clamp01((float)st.warSmoke / Mathf.Max(1, runService.WarSmokeMax));
                warSmokeFill.fillAmount = displayedSmokeRatio;
            }
        }

        private void RefreshTrackVisuals()
        {
            if (baseMapImage)
                baseMapImage.color = runService.State.eraOrder == 4 ? new Color32(130, 164, 236, 255) :
                    IsEra3 ? new Color32(232, 212, 210, 255) : (IsEra2 ? new Color32(218, 224, 236, 255) : Color.white);

            WorldMapNodeState[] nodes = runService.State.nodes;
            if (nodes == null || nodeImages.Count != nodes.Length)
                return;

            for (int i = 0; i < nodes.Length; i++)
            {
                WorldMapNodeState node = nodes[i];
                if (node.nodeType == WorldMapNodeType.Boss)
                {
                    nodeImages[i].sprite = runService.State.eraOrder == 4 && bossWaxSealEra4Sprite ? bossWaxSealEra4Sprite : IsEra3 && bossWaxSealEra3Sprite ? bossWaxSealEra3Sprite :
                        (IsEra2 && bossWaxSealEra2Sprite ? bossWaxSealEra2Sprite : bossWaxSealSprite);
                    nodeImages[i].color = Color.white;
                }
                else
                {
                    bool showCleared = node.visited && i > 0 && i != runService.State.currentTileIndex;
                    int medIdx = showCleared ? 5 : node.nodeType switch
                    {
                        WorldMapNodeType.Start => 0,
                        WorldMapNodeType.Battle => 1,
                        WorldMapNodeType.Blacksmith => 2,
                        WorldMapNodeType.Merchant => 3,
                        WorldMapNodeType.Event => 4,
                        _ => 0
                    };
                    nodeImages[i].sprite = GetIndexedSprite(nodeMedallions, medIdx);
                    nodeImages[i].color = i == runService.State.currentTileIndex
                        ? new Color32(255, 248, 224, 255)
                        : (showCleared ? new Color32(190, 174, 152, 240) : Color.white);
                }

                // Show authentic Roman Aquila banner on Start and cleared Battle victories
                if (i < nodeFlags.Count && nodeFlags[i])
                    nodeFlags[i].SetActive(i == 0 || (node.visited && node.nodeType == WorldMapNodeType.Battle));
            }

            if (pawnRect && !isRollingOrMoving)
                pawnRect.anchoredPosition = GetTileCanvasPosition(runService.State.currentTileIndex) + new Vector2(0f, 26f);
        }

        private void UpdateLocationBanner(int tileIndex)
        {
            if (!locationBannerLabel || runService?.State?.nodes == null || runService.State.nodes.Length == 0)
                return;
            int idx = Mathf.Clamp(tileIndex, 0, runService.State.nodes.Length - 1);
            WorldMapNodeState node = runService.State.nodes[idx];

            string locName = LocalizationService.Get($"loc.{node.locationId}.name", node.locationId);
            string region = LocalizationService.Get($"loc.{node.locationId}.region", string.Empty);
            string roleKey = node.nodeType switch
            {
                WorldMapNodeType.Start => "worldmap.node.start",
                WorldMapNodeType.Battle => "worldmap.node.battle",
                WorldMapNodeType.Blacksmith => "worldmap.node.blacksmith",
                WorldMapNodeType.Merchant => "worldmap.node.merchant",
                WorldMapNodeType.Event => "worldmap.node.event",
                WorldMapNodeType.Boss => runService.State.eraOrder == 1
                    ? "worldmap.node.boss" : $"worldmap.node.boss.era{runService.State.eraOrder}",
                _ => "worldmap.node.start"
            };
            string roleStr = LocalizationService.Get(roleKey);
            locationBannerLabel.text = $"{locName} · {region}   [{roleStr}]";
            GameTypography.StyleEpicTitle(locationBannerLabel, 24, CreamText, bold: true);
        }

        private void SetRestingDieFace(int face)
        {
            if (!dieImage || boneDieFrames == null || boneDieFrames.Length == 0)
                return;
            int idx = Mathf.Clamp(face - 1, 0, Math.Min(5, boneDieFrames.Length - 1));
            dieImage.sprite = boneDieFrames[idx];
        }

        private void ShowToast(string msg, float duration = 2.2f)
        {
            if (!toastPanel || !toastLabel)
                return;
            toastLabel.text = msg;
            toastPanel.SetActive(true);
            toastUntil = Time.unscaledTime + duration;
        }

        private void OnLanguageChanged(GameLanguage _)
        {
            RefreshAllVisuals();
            // Re-render open modal cleanly in the new language
            switch (activeModal)
            {
                case WorldMapModalKind.Title: TitleMenu(); break;
                case WorldMapModalKind.Options: OptionsMenu(); break;
                case WorldMapModalKind.Preference: OpenPreferenceModal(); break;
                case WorldMapModalKind.Blacksmith: OpenBlacksmithModal(postBossShopActive); break;
                case WorldMapModalKind.Merchant: OpenMerchantModal(postBossShopActive); break;
                case WorldMapModalKind.Event: OpenEventModal(activeEventId); break;
                case WorldMapModalKind.Loadout: OpenLoadoutModal(); break;
                case WorldMapModalKind.PostBossChoice: OpenPostBossChoiceModal(); break;
                case WorldMapModalKind.EraComplete: OpenEraCompleteModal(); break;
                case WorldMapModalKind.StagePreview: OpenEra2StagePreviewModal(previewStageId, previewStageIsBoss, previewStageBonusGold); break;
                case WorldMapModalKind.BattleBroadcast: OpenBattleBroadcastModal(previewStageId, broadcastTileIndex, previewStageIsBoss, previewStageBonusGold); break;
            }
        }

        // ---------------- UI HELPERS ----------------
        private RectTransform CreateModalFrame(string name, Vector2 size)
        {
            RectTransform scrim = CreateStretchRect(modalLayer, name + "_Scrim");
            Image dim = AddGraphic(scrim, ObsidianDim);
            dim.raycastTarget = true;
            activeModalObject = scrim.gameObject;
            return CreateBronzeSurface(scrim, name, Vector2.one * 0.5f, Vector2.zero, size);
        }

        private void AddHeaderRibbon(RectTransform parent, string title, float y, int sizePx, float width = 680f)
        {
            RectTransform ribbon = CreateTitlePlaqueSurface(parent, "HeaderRibbon", Vector2.one * 0.5f, new Vector2(0f, y), new Vector2(width, 60f));
            Text lbl = CreateLabel(ribbon, "HeaderText", title, Vector2.zero, new Vector2(width - 150f, 40f), sizePx, GoldText);
            lbl.resizeTextForBestFit = true; lbl.resizeTextMinSize = 18; lbl.resizeTextMaxSize = sizePx;
            GameTypography.StyleEpicTitle(lbl, sizePx, GoldText, bold: true);
        }

        private void CreateGoldPill(RectTransform parent, Vector2 pos)
        {
            RectTransform pill = CreateSlotHudSurface(parent, "GoldPill", Vector2.one * 0.5f, pos, new Vector2(146f, 44f));
            Image ico = AddGraphic(CreateRect(pill, "Coin", new Vector2(0f, 0.5f), new Vector2(28f, 0f), new Vector2(28f, 28f)), Color.white);
            ico.sprite = iconGoldCoin;
            ico.preserveAspect = true;
            Text lbl = CreateLabel(pill, "GoldVal", runService.State.gold.ToString(), new Vector2(18f, 0f), new Vector2(86f, 34f), 22, GoldText);
            lbl.alignment = TextAnchor.MiddleLeft;
            GameTypography.StyleHudPixel(lbl, 22, GoldText);
        }

        private RectTransform CreateBronzeSurface(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, anchor, pos, size);
            Image img = AddGraphic(rect, bronzePanelSprite ? Color.white : PanelSlate);
            img.sprite = bronzePanelSprite;
            img.type = bronzePanelSprite && bronzePanelSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1.65f;
            img.raycastTarget = true;
            return rect;
        }

        private RectTransform CreateSlotHudSurface(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, anchor, pos, size);
            Sprite sp = slotCardSprite ? slotCardSprite : bronzePanelSprite;
            Image img = AddGraphic(rect, sp ? Color.white : PanelSlate);
            img.sprite = sp;
            img.type = sp && sp.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 2.0f;
            img.raycastTarget = true;
            return rect;
        }

        private RectTransform CreateTitlePlaqueSurface(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, anchor, pos, size);
            Sprite sp = titlePlaqueSprite ? titlePlaqueSprite : bronzePanelSprite;
            Image img = AddGraphic(rect, sp ? Color.white : PanelSlate);
            img.sprite = sp;
            img.type = sp && sp.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1.25f;
            img.raycastTarget = true;
            return rect;
        }

        private RectTransform CreateParchmentSurface(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, Vector2.one * 0.5f, pos, size);
            Image img = AddGraphic(rect, parchmentCardSprite ? Color.white : ParchmentBg);
            img.sprite = parchmentCardSprite;
            img.type = parchmentCardSprite && parchmentCardSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1.0f;
            img.raycastTarget = true;
            return rect;
        }

        private RectTransform CreateVerticalParchmentSurface(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, Vector2.one * 0.5f, pos, size);
            Sprite sp = verticalParchmentSprite ? verticalParchmentSprite : parchmentCardSprite;
            Image img = AddGraphic(rect, sp ? Color.white : ParchmentBg);
            img.sprite = sp;
            img.type = sp && sp.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1.2f;
            img.raycastTarget = true;
            return rect;
        }

        private RectTransform CreateDarkSubRow(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            RectTransform rect = CreateRect(parent, name, Vector2.one * 0.5f, pos, size);
            if (slotCardSprite)
            {
                Image img = AddGraphic(rect, Color.white);
                img.sprite = slotCardSprite;
                img.type = slotCardSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = 1.85f;
                img.raycastTarget = true;
            }
            else
            {
                AddGraphic(rect, BronzeBorder);
                RectTransform inner = CreateRect(rect, "Inner", Vector2.one * 0.5f, Vector2.zero, size - new Vector2(4f, 4f));
                AddGraphic(inner, PanelSlate);
            }
            return rect;
        }

        private RectTransform CreateButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color tint, Action onClick)
        {
            RectTransform rect = CreateRect(parent, name, Vector2.one * 0.5f, pos, size);
            bool isCrimson = tint.r > tint.g * 1.6f && tint.r > 0.45f;
            bool isDisabled = tint.r < 0.15f && tint.g < 0.15f;
            Sprite btnSprite = isCrimson ? btnCrimsonSprite : btnBronzeSprite;

            Image bg;
            if (btnSprite)
            {
                Color spriteTint = isDisabled ? new Color(0.45f, 0.42f, 0.40f, 0.92f)
                    : (tint == BronzeBtnActive ? new Color(1.12f, 1.05f, 0.92f, 1f) : Color.white);
                bg = AddGraphic(rect, spriteTint);
                bg.sprite = btnSprite;
                bg.type = btnSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                bg.pixelsPerUnitMultiplier = 1.75f;
                bg.raycastTarget = true;
            }
            else
            {
                AddGraphic(rect, BronzeBorder);
                RectTransform fill = CreateRect(rect, "Fill", Vector2.one * 0.5f, Vector2.zero, size - new Vector2(4f, 4f));
                bg = AddGraphic(fill, tint);
                bg.raycastTarget = true;
            }

            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null)
                btn.onClick.AddListener(() => onClick());

            bool singleLine = name is "ChooseBtn" or "GoSmithBtn" or "GoMerchBtn" or "UpgradeBtn";
            // Keep wrap enabled but leave room for only one line so best-fit shrinks first.
            Vector2 labelSize = singleLine ? new Vector2(size.x - 28f, 26f)
                : size - new Vector2(Mathf.Min(44f, size.x * 0.18f), 8f);
            Text txt = CreateLabel(rect, "Label", label, Vector2.zero, labelSize, 20, CreamText);
            txt.resizeTextMinSize = 13;
            GameTypography.StyleEpicTitle(txt, 20, CreamText, bold: true);
            return rect;
        }

        private static RectTransform CreateRect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        private static RectTransform CreateStretchRect(Transform parent, string name)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            return r;
        }

        private static Image AddGraphic(RectTransform rect, Color tint)
        {
            Image img = rect.gameObject.AddComponent<Image>();
            img.color = tint;
            img.raycastTarget = false;
            return img;
        }

        private static Text CreateLabel(Transform parent, string name, string value, Vector2 pos, Vector2 size, int fontSize, Color color)
        {
            RectTransform r = CreateRect(parent, name, Vector2.one * 0.5f, pos, size);
            Text txt = r.gameObject.AddComponent<Text>();
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = Mathf.Min(12, fontSize);
            txt.resizeTextMaxSize = fontSize;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.raycastTarget = false;
            txt.text = value;
            GameTypography.StyleHudPixel(txt, fontSize, color);
            return txt;
        }

        private List<WeaponData> GetEraWeapons(int eraOrder)
        {
            var list = new List<WeaponData>();
            if (runService?.Data?.Weapons?.weapons == null)
                return list;
            foreach (WeaponData w in runService.Data.Weapons.weapons)
            {
                if (w == null || w.eraOrder > eraOrder) continue;
                if (w.eraOrder == eraOrder) list.Add(w);
                else if (runService.OwnsWeapon(w.id) && !Array.Exists(runService.Data.Weapons.weapons,
                    other => other != null && other.eraOrder > w.eraOrder && other.eraOrder <= eraOrder &&
                        RunStateService.GetUpgradeFamilyKey(other) == RunStateService.GetUpgradeFamilyKey(w)))
                    list.Add(w); // Carry forward unique guns and the last Heavy form.
            }
            return list;
        }

        private Sprite ResolveWeaponSprite(string weaponId)
        {
            return weaponId switch
            {
                "wep_e1_gladius" => iconGladius,
                "wep_e1_bronze_axe" => iconLabrys,
                "wep_e1_recurve_bow" => iconBow,
                "wep_e2_longsword" => iconLongsword ? iconLongsword : iconGladius,
                "wep_e2_halberd" => iconHalberd ? iconHalberd : iconPilum,
                "wep_e2_warhammer" => iconWarhammer ? iconWarhammer : iconLabrys,
                "wep_e2_arbalest" => iconArbalest ? iconArbalest : iconBow,
                "wep_e3_kilij" => iconKilij ? iconKilij : (iconLongsword ? iconLongsword : iconGladius),
                "wep_e3_partisan" => iconPartisan ? iconPartisan : (iconHalberd ? iconHalberd : iconPilum),
                "wep_e3_zweihander" => iconZweihander ? iconZweihander : (iconWarhammer ? iconWarhammer : iconLabrys),
                "wep_e3_handcannon" or "wep_e4_cavalry_saber" or "wep_e4_bayonet_musket" or
                    "wep_e4_flintlock_pistol" or "wep_e4_blunderbuss" => ResolveLateWeaponSprite(weaponId),
                "wep_e3_arquebus" => iconArquebus ? iconArquebus : (iconArbalest ? iconArbalest : iconBow),
                _ => iconPilum
            };
        }

        public static int ResolveActiveItemIconIndex(string itemId) => itemId switch
        {
            "item_war_salve" => 0,
            "item_greek_fire_flask" => 1,
            "item_ares_draught" => 2,
            "item_iron_smoke_pot" => 3,
            _ => 0
        };

        public static int ResolveRelicIconIndex(string relicId) => relicId switch
        {
            "relic_wolf_brooch" => 4,
            "relic_iron_laurel" => 5,
            "relic_ash_medallion" => 6,
            "relic_blood_whetstone" => 7,
            "relic_powder_horn" => 8,
            "relic_phoenix_vow" => 9,
            _ => 4
        };

        private static Sprite GetIndexedSprite(Sprite[] sprites, int index)
        {
            return sprites != null && index >= 0 && index < sprites.Length ? sprites[index] : null;
        }

        private void EnsureEventSystem()
        {
            EventSystem events = EventSystem.current ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (!events)
            {
                var go = new GameObject("WorldMap_EventSystem", typeof(EventSystem));
                if (go.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(go, gameObject.scene);
                events = go.GetComponent<EventSystem>();
            }
            if (!events.TryGetComponent(out InputSystemUIInputModule module))
                module = events.gameObject.AddComponent<InputSystemUIInputModule>();
            if (events.TryGetComponent(out StandaloneInputModule legacy))
                legacy.enabled = false;
            if (!module.actionsAsset)
                module.AssignDefaultActions();
            module.enabled = true;
        }

        // ---------------- PROCEDURAL TABLETOP SFX ----------------
        private void BuildAudioClips()
        {
            if (!Application.isPlaying)
                return;
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            diceClackClip = CreateToneBurst("DiceClack", 0.08f, 640f, 220f, noiseMix: 0.55f);
            pawnHopClip = CreateToneBurst("PawnHop", 0.07f, 210f, 120f, noiseMix: 0.25f);
            purchaseCoinClip=Resources.Load<AudioClip>("Audio/SFX/sfx_map_coin_rattle");
            forgeClangClip = CreateToneBurst("ForgeClang", 0.24f, 1180f, 820f, noiseMix: 0.15f);
            coinChimeClip = CreateToneBurst("CoinChime", 0.16f, 1620f, 2140f, noiseMix: 0.05f);
        }

        private void PlayClip(AudioClip clip, float volume)
        {
            if (Application.isPlaying && sfxSource && clip)
                sfxSource.PlayOneShot(clip, volume);
        }

        private static AudioClip CreateToneBurst(string name, float duration, float fStart, float fEnd, float noiseMix)
        {
            const int sr = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            var data = new float[samples];
            uint rng = (uint)(name.GetHashCode() ^ 0x51A7);
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Pow(1f - t, 2.2f);
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += 2f * Mathf.PI * freq / sr;
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng & 0xFFFF) / 32768f) - 1f;
                data[i] = (Mathf.Sin(phase) * (1f - noiseMix) + noise * noiseMix) * env * 0.45f;
            }
            var clip = AudioClip.Create(name, samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

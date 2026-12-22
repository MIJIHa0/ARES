using System.Collections.Generic;
using EpochOfWar.Combat.Modular;
using EpochOfWar.Combat.OrleansV2;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HeroVitalsAndFervor))]
    public sealed class CombatHudController : MonoBehaviour
    {
        private const float ToastDuration = 5f;

        private sealed class Bar
        {
            public Image Fill;
            public Image Trail;
            public float Ratio = 1f;
            public float TrailRatio = 1f;
            public float HoldUntil;

            public void UpdateFill(float ratio)
            {
                if (ratio < Ratio)
                    HoldUntil = Time.unscaledTime + 0.22f;
                if (ratio >= TrailRatio)
                    TrailRatio = ratio;
                else if (Time.unscaledTime >= HoldUntil)
                    TrailRatio = Mathf.MoveTowards(TrailRatio, ratio, Time.unscaledDeltaTime * 0.75f);
                Ratio = ratio;
                Fill.fillAmount = ratio;
                if (Trail)
                    Trail.fillAmount = TrailRatio;
            }

            public void ResetFill(float ratio)
            {
                Ratio = TrailRatio = ratio;
                HoldUntil = 0f;
                UpdateFill(ratio);
            }
        }

        private sealed class MiniBar
        {
            public Transform Root;
            public SpriteRenderer Fill;
        }

        [Header("Forged Bronze HUD")]
        [SerializeField] private Sprite portraitMedallion;
        [SerializeField] private Sprite hpBarFrame;
        [SerializeField] private Sprite hpBarFill;
        [SerializeField] private Sprite fervorBarFrame;
        [SerializeField] private Sprite fervorSegmentFill;
        [SerializeField] private Sprite roundSlotFrame;
        [SerializeField] private Sprite squareItemSlot;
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
        [SerializeField] private Sprite bossBarFrame;
        [SerializeField] private Sprite bossPoiseFrame;
        [SerializeField] private Sprite sanctuaryTablet;
        [SerializeField] private Sprite toastRibbon;
        [SerializeField] private Sprite[] activeItemIcons;
        [SerializeField] private GameObject keybindStrip;

        private static readonly Color Obsidian = new Color32(22, 16, 19, 240);
        private static readonly Color Bronze = new Color32(124, 82, 51, 255);
        private static readonly Color Cream = new Color32(250, 226, 181, 255);
        private static readonly Color Ember = new Color32(189, 81, 46, 255);
        private static readonly Color Gold = new Color32(238, 173, 67, 255);
        private static readonly Color Crimson = new Color32(173, 38, 52, 255);
        private readonly Dictionary<EnemyUnitController, MiniBar> miniBars = new Dictionary<EnemyUnitController, MiniBar>();
        private readonly Dictionary<ModularEnemyActor, MiniBar> modularMiniBars = new Dictionary<ModularEnemyActor, MiniBar>();
        private readonly Image[] fervorPips = new Image[4];
        private static Sprite vignetteSprite;

        private HeroVitalsAndFervor hero;
        private HeroCombatController combat;
        private HeroMovementController movement;
        private EnemyUnitController[] enemies = System.Array.Empty<EnemyUnitController>();
        private ModularEnemyActor[] modularEnemies = System.Array.Empty<ModularEnemyActor>();
        private EnemyUnitController elite;
        private ModularEnemyActor modularElite;
        private ModularEnemyActor shownModularElite;
        private CannaeBossController cannaeBoss;
        private AgincourtBossController agincourtBoss;
        private IBossEncounter customBoss;
        private CampaignFighter campaignElite;
        private CampaignFighter shownCampaignElite;
        private float nextScan;
        private AresStatueSavepoint sanctuary;
        private GameObject uiRoot;
        private Bar hpBar;
        private Bar bossHpBar;
        private Bar poiseBar;
        private Text hpLabel;
        private Text ammoLabel;
        private Image meleeIcon;
        private Image rangedIcon;
        private Text meleeFallback;
        private Text rangedFallback;
        private Text goldLabel;
        private Text goldFallback;
        private Text bossName;
        private Text phaseBadgeLabel;
        private GameObject phaseBadge;
        private Text toast;
        private GameObject bossPanel;
        private EnemyUnitController shownElite;
        private CannaeBossController shownCannaeBoss;
        private AgincourtBossController shownAgincourtBoss;
        private IBossEncounter shownCustomBoss;
        private GameObject poisePanel;
        private Image hurtOverlay;
        private Image deathOverlay;
        private Image skyOverlay;
        private Image warmOverlay;
        private GameObject sanctuaryPanel;
        private Text sanctuaryTitle;
        private Text telemetryLabel;
        private Button languageToggle;
        private Text languageLabel;
        private readonly Image[] hudItemIcons = new Image[2];
        private readonly Text[] hudItemCharges = new Text[2];
        private GameObject hudTooltipPanel;
        private Text hudTooltipTitle;
        private Text hudTooltipBody;
        private int hoveredHudItemSlot = -1;
        private GameObject victoryPanel;
        private Text victoryTitleLabel;
        private Text victorySpoilsLabel;
        private Text victorySmokeLabel;
        private Text victoryHintLabel;
        private Text victoryReturnLabel;
        private int stageSpoilsGold;
        private bool victoryRecorded;
        private bool victoryPendingShow;
        private float victoryShowAt;
        private int victoryEarnedGold;
        private bool victoryWasBoss;
        private static readonly string[] SanctuaryOptionKeys =
        {
            "shrine.ares.option.rest", "shrine.ares.option.weapon", "shrine.ares.option.fervor", "shrine.ares.option.leave",
            "shrine.ares.option.lang"
        };
        private readonly Text[] sanctuaryOptions = new Text[SanctuaryOptionKeys.Length];
        private float hurtPulse;
        private float deathFade;
        private float skyUntil;
        private float warmPulse;
        private float toastUntil;

        public EnemyUnitController TrackedElite => elite;
        GameObject pauseSheet, optionsSheet;
        private readonly Dictionary<string, Text> pauseLabels = new Dictionary<string, Text>();
        Text goal;
        SiegeProgress siege;
        CampaignField field;
        private bool managedByFerry;
        private RectTransform toastNotificationRect;
        public float BossHealthRatio => cannaeBoss && cannaeBoss.IsAlive ? (float)cannaeBoss.CurrentHp / cannaeBoss.MaxHp :
            agincourtBoss && agincourtBoss.IsAlive ? (float)agincourtBoss.CurrentHp / agincourtBoss.MaxHp :
            customBoss != null && customBoss.IsAlive ? (float)customBoss.CurrentHp / Mathf.Max(1, customBoss.MaxHp) :
            modularElite && modularElite.IsAlive ? (float)modularElite.CurrentHp / modularElite.MaxHp :
            campaignElite && campaignElite.IsAlive ? (float)campaignElite.CurrentHp / campaignElite.MaxHp :
            elite ? (float)elite.CurrentHp / elite.MaxHp : 0f;
        public bool BossPhaseTwo => cannaeBoss && cannaeBoss.IsAlive ? cannaeBoss.CurrentPhase == 2 :
            agincourtBoss && agincourtBoss.IsAlive ? agincourtBoss.CurrentPhase == 2 :
            customBoss != null && customBoss.IsAlive ? customBoss.CurrentPhase >= 2 :
            campaignElite && campaignElite.IsAlive ? campaignElite.SecondPhase :
            elite && elite.IsAlive && elite.ElitePhase == 2;
        public bool IsSanctuaryOpenFor(AresStatueSavepoint statue) => sanctuary && sanctuary == statue;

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
            hero = GetComponent<HeroVitalsAndFervor>();
            movement = GetComponent<HeroMovementController>();
            combat = GetComponent<HeroCombatController>();
        }

        private void OnEnable()
        {
            CombatEventBus.OnHeroHurt += OnHurt;
            CombatEventBus.OnHeroDied += CloseSanctuary;
            CombatEventBus.OnHeroRespawned += OnRespawn;
            CombatEventBus.OnEnemyKilled += OnEnemyKilled;
            CombatEventBus.OnBrazierIgnited += OnBrazier;
            CombatEventBus.OnHealAmount += OnHeal;
            CombatEventBus.OnFervorSkillCast += OnSkill;
            CombatEventBus.OnToast += ShowToast;
            LocalizationService.OnLanguageChanged += OnLanguageChanged;
            if (combat)
                combat.IsPrimaryClickOverHud = IsPointerOverLanguageToggle;
            if (languageToggle)
            {
                languageToggle.gameObject.SetActive(true);
                RefreshStaticLabels();
            }
        }

        private void OnDisable()
        {
            if(CampaignShell.Paused && pauseSheet)Pause(false);
            CombatEventBus.OnHeroHurt -= OnHurt;
            CombatEventBus.OnHeroDied -= CloseSanctuary;
            CombatEventBus.OnHeroRespawned -= OnRespawn;
            CombatEventBus.OnEnemyKilled -= OnEnemyKilled;
            CombatEventBus.OnBrazierIgnited -= OnBrazier;
            CombatEventBus.OnHealAmount -= OnHeal;
            CombatEventBus.OnFervorSkillCast -= OnSkill;
            CombatEventBus.OnToast -= ShowToast;
            LocalizationService.OnLanguageChanged -= OnLanguageChanged;
            if (combat)
                combat.IsPrimaryClickOverHud = null;
            CloseSanctuary();
            if (uiRoot)
                uiRoot.SetActive(false);
            if (languageToggle)
                languageToggle.gameObject.SetActive(false);
            foreach (MiniBar bar in miniBars.Values)
                if(bar.Root)bar.Root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (!languageToggle || languageToggle.transform.IsChildOf(transform))
                return;
            if (Application.isPlaying)
                Destroy(languageToggle.gameObject);
            else
                DestroyImmediate(languageToggle.gameObject);
        }

        private System.Collections.IEnumerator StageWaves(RunStateService run, int index)
        {
            var all = new List<EnemyUnitController>();
            foreach (var enemy in FindObjectsByType<EnemyUnitController>(FindObjectsSortMode.None))
                if (enemy.gameObject.scene == gameObject.scene && !enemy.IsElite)
                    all.Add(enemy);
            all.Sort((a,b) => a.transform.position.x.CompareTo(b.transform.position.x));
            int count = Mathf.Min(all.Count, run.Data.Trial.rosterSizes[index]);
            var selected = new List<EnemyUnitController>();
            for (int i=0; i<count; i++)
                selected.Add(all[Mathf.RoundToInt(i * (all.Count - 1f) / Mathf.Max(1, count - 1))]);
            int batch = run.State.clearedMask == 0 ? Mathf.Max(1, run.Data.Trial.waveSize) : Mathf.Max(1, count);
            foreach (var e in all)
                if (!selected.Contains(e) || selected.IndexOf(e) >= batch) e.gameObject.SetActive(false);
            for (int i=batch; i<count; i+=batch)
            {
                var previous = selected.GetRange(i-batch, batch);
                while (previous.Exists(e => e && e.IsAlive)) yield return null;
                for (int j=i; j<Mathf.Min(count,i+batch); j++)
                    if (selected[j]) selected[j].gameObject.SetActive(true);
            }
        }

        private void Start()
        {
            field=FindObjectOfType<CampaignField>();
            siege=FindObjectOfType<SiegeProgress>();
            managedByFerry = FindObjectOfType<FerryDirector>() != null;
            if (managedByFerry && toastNotificationRect)
                toastNotificationRect.anchoredPosition = new Vector2(60f, -196f);
            var campaign = RunStateService.Active;
            if (campaign != null && campaign.LateTrial && campaign.State.eraOrder==3)
            {
                int index = System.Array.IndexOf(campaign.GetCurrentEra().commonStageIds, gameObject.scene.name);
                if (index >= 0 && !FindObjectOfType<SiegeProgress>()) StartCoroutine(StageWaves(campaign, 2 * (campaign.State.eraOrder - 3) + index));
            }
            if (!keybindStrip)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (child.name != "Gate2Badge")
                            continue;
                        keybindStrip = child.gameObject;
                        break;
                    }
                    if (keybindStrip)
                        break;
                }
            }
            if (keybindStrip)
            {
                foreach (Text label in keybindStrip.GetComponentsInChildren<Text>(true))
                {
                    if (label.name != "TelemetryText")
                        continue;
                    telemetryLabel = label;
                    GameTypography.StyleHudPixel(telemetryLabel, 22, Cream);
                    break;
                }
                keybindStrip.SetActive(false);
            }
            BuildHud();
            RefreshStaticLabels();
        }

        private void Update()
        {
            if (!uiRoot)
                BuildHud();
            else if (!uiRoot.activeSelf)
                uiRoot.SetActive(true);

            var keyboard = Keyboard.current;
            if (!managedByFerry && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !sanctuary)
            {
                bool introPlaying = false;
                foreach (var intro in FindObjectsByType<BossIntroDirector>(UnityEngine.FindObjectsSortMode.None))
                {
                    if (intro && intro.gameObject.scene == gameObject.scene && intro.IsPlaying)
                    {
                        introPlaying = true;
                        break;
                    }
                }
                if (optionsSheet) CloseOptions();
                else if (CampaignShell.Paused) Pause(false);
                else if (victoryPanel.activeSelf) ReturnToWorldMapFromVictory();
                else if (!introPlaying && !victoryRecorded && hero && hero.IsAlive && pauseSheet) Pause(true);
                return;
            }
            if (CampaignShell.Paused)
            {
                Time.timeScale = 0;
                if (hero) UpdateHero();
                return;
            }
            if (goal)
            {
                if (field)
                    goal.text = (field.ProtectedNow ? (LocalizationService.IsEnglish ? "[Guard] " : "【掩护】 ") : "") + field.Objective();
                else if (customBoss is WaterlooBossController waterlooBoss && waterlooBoss.IsAlive)
                    goal.text = (waterlooBoss.IsHeroCovered ? (LocalizationService.IsEnglish ? "[Guard] " : "【掩护】 ") : "") + waterlooBoss.Objective();
                else if (siege && siege.Active)
                    goal.text = siege.Objective();
                else
                    goal.text = "";
            }
            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + 0.4f;
                TrackEnemies();
            }

            UpdateHero();
            UpdateBoss();
            UpdateOverlays(now);
            UpdateHudItemTooltip();
            if (victoryPendingShow && now >= victoryShowAt)
            {
                victoryPendingShow = false;
                ShowVictoryOverlay(victoryEarnedGold, victoryWasBoss);
            }
            if (victoryPanel && victoryPanel.activeSelf && keyboard != null &&
                (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                 keyboard.spaceKey.wasPressedThisFrame))
            {
                ReturnToWorldMapFromVictory();
                return;
            }
            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame)
                LocalizationService.ToggleLanguage();
            if (keybindStrip && keyboard != null && keyboard.hKey.wasPressedThisFrame)
                keybindStrip.SetActive(!keybindStrip.activeSelf);
            if (!managedByFerry && !sanctuary && keyboard != null)
            {
                if (keyboard.digit1Key.wasPressedThisFrame)
                    hero.TryUseActiveItemSlot(0);
                else if (keyboard.digit2Key.wasPressedThisFrame)
                    hero.TryUseActiveItemSlot(1);
            }
            ReadSanctuaryInput();
        }

        private void LateUpdate()
        {
            foreach (EnemyUnitController enemy in enemies)
            {
                if (!enemy || enemy.gameObject.scene != gameObject.scene || enemy.IsElite)
                    continue;

                bool visible = enemy.IsAlive && enemy.CurrentHp < enemy.MaxHp;
                if (!miniBars.TryGetValue(enemy, out MiniBar bar))
                {
                    if (!visible)
                        continue;
                    bar = CreateMiniBar(enemy);
                    miniBars.Add(enemy, bar);
                }
                else if (!bar.Root)
                {
                    continue;
                }

                bar.Root.gameObject.SetActive(visible);
                if (!visible)
                    continue;

                Bounds bounds = enemy.BodyBounds;
                Vector3 anchor = new Vector3(Mathf.Round(bounds.center.x * 16f) / 16f,
                    Mathf.Round((bounds.max.y + 0.32f) * 16f) / 16f, enemy.transform.position.z);
                bar.Root.position = anchor;
                int width = Mathf.Max(1, Mathf.RoundToInt(18f * enemy.CurrentHp / enemy.MaxHp));
                bar.Fill.transform.localPosition = new Vector3((width - 18f) / 32f, 0f, 0f);
                bar.Fill.transform.localScale = new Vector3(width, 2f, 1f);
            }

            foreach (ModularEnemyActor enemy in modularEnemies)
            {
                if (!enemy || enemy.gameObject.scene != gameObject.scene || enemy.IsElite)
                    continue;

                bool visible = enemy.IsAlive && enemy.CurrentHp < enemy.MaxHp;
                if (!modularMiniBars.TryGetValue(enemy, out MiniBar bar))
                {
                    if (!visible)
                        continue;
                    bar = CreateMiniBar(enemy.transform);
                    modularMiniBars.Add(enemy, bar);
                }
                else if (!bar.Root)
                {
                    continue;
                }

                bar.Root.gameObject.SetActive(visible);
                if (!visible)
                    continue;

                Bounds bounds = enemy.BodyBounds;
                Vector3 anchor = new Vector3(Mathf.Round(bounds.center.x * 16f) / 16f,
                    Mathf.Round((bounds.max.y + 0.32f) * 16f) / 16f, enemy.transform.position.z);
                bar.Root.position = anchor;
                int width = Mathf.Max(1, Mathf.RoundToInt(18f * enemy.CurrentHp / enemy.MaxHp));
                bar.Fill.transform.localPosition = new Vector3((width - 18f) / 32f, 0f, 0f);
                bar.Fill.transform.localScale = new Vector3(width, 2f, 1f);
            }
        }

        public void TrackEnemies()
        {
            enemies = FindObjectsByType<EnemyUnitController>(UnityEngine.FindObjectsSortMode.None);
            if (!hero)
                TryGetComponent(out hero);

            campaignElite = null;
            foreach (CampaignFighter candidate in FindObjectsByType<CampaignFighter>(FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != gameObject.scene || candidate.kind < 4 || !candidate.IsAlive)
                    continue;

                if (candidate.kind < 6 && (candidate.transform.position - hero.transform.position).sqrMagnitude > 24f * 24f)
                    continue;

                campaignElite = candidate;
                break;
            }
            elite = null;
            float nearest = float.PositiveInfinity;
            foreach (EnemyUnitController candidate in enemies)
            {
                if (!candidate || !candidate.IsElite || !candidate.IsAlive || candidate.gameObject.scene != gameObject.scene)
                    continue;
                float distance = ((Vector2)(candidate.transform.position - hero.transform.position)).sqrMagnitude;
                if (distance < nearest)
                {
                    elite = candidate;
                    nearest = distance;
                }
            }

            modularElite = null;
            nearest = float.PositiveInfinity;
            modularEnemies = FindObjectsByType<ModularEnemyActor>(UnityEngine.FindObjectsSortMode.None);
            foreach (ModularEnemyActor candidate in modularEnemies)
            {
                if (!candidate || !candidate.IsElite || !candidate.IsAlive || candidate.gameObject.scene != gameObject.scene)
                    continue;
                float distance = ((Vector2)(candidate.transform.position - hero.transform.position)).sqrMagnitude;
                if (distance < nearest)
                {
                    modularElite = candidate;
                    nearest = distance;
                }
            }

            cannaeBoss = null;
            nearest = float.PositiveInfinity;
            foreach (CannaeBossController candidate in FindObjectsByType<CannaeBossController>(UnityEngine.FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != gameObject.scene || !candidate.isActiveAndEnabled || !candidate.IsAlive ||
                    (!candidate.IsActive && candidate.CurrentHp == candidate.MaxHp))
                    continue;
                float distance = ((Vector2)(candidate.transform.position - hero.transform.position)).sqrMagnitude;
                if (distance < nearest)
                {
                    cannaeBoss = candidate;
                    nearest = distance;
                }
            }

            agincourtBoss = null;
            nearest = float.PositiveInfinity;
            foreach (AgincourtBossController candidate in FindObjectsByType<AgincourtBossController>(UnityEngine.FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != gameObject.scene || !candidate.isActiveAndEnabled || !candidate.IsAlive ||
                    (!candidate.IsActive && candidate.CurrentHp == candidate.MaxHp))
                    continue;
                float distance = ((Vector2)(candidate.transform.position - hero.transform.position)).sqrMagnitude;
                if (distance < nearest)
                {
                    agincourtBoss = candidate;
                    nearest = distance;
                }
            }

            customBoss = null;
            nearest = float.PositiveInfinity;
            foreach (MonoBehaviour candidateMb in FindObjectsByType<MonoBehaviour>(UnityEngine.FindObjectsSortMode.None))
            {
                if (!candidateMb || candidateMb.gameObject.scene != gameObject.scene || !candidateMb.isActiveAndEnabled)
                    continue;
                if (candidateMb is not IBossEncounter candidate || !candidate.IsAlive ||
                    (!candidate.IsActive && candidate.CurrentHp == candidate.MaxHp))
                    continue;
                float distance = ((Vector2)(candidateMb.transform.position - hero.transform.position)).sqrMagnitude;
                if (distance < nearest)
                {
                    customBoss = candidate;
                    nearest = distance;
                }
            }
        }

        private void UpdateHero()
        {
            hpBar.UpdateFill((float)hero.CurrentHp / hero.MaxHp);
            hpLabel.text = $"{hero.CurrentHp}/{hero.MaxHp}";
            ammoLabel.text = hero.CurrentArrows.ToString();
            ammoLabel.color = hero.CurrentArrows > 0 ? Cream :
                Color.Lerp(new Color32(255, 70, 54, 255), Crimson, (Mathf.Sin(Time.unscaledTime * 10f) + 1f) * 0.5f);
            goldLabel.text = hero.Gold.ToString();

            string weaponId = hero.EquippedMeleeWeaponId;
            Sprite equippedIcon = weaponId switch
            {
                "wep_e4_cavalry_saber" or "wep_e4_bayonet_musket" => ResolveLateWeaponSprite(weaponId),
                "wep_e1_gladius" => iconGladius,
                "wep_e1_bronze_axe" => iconLabrys,
                "wep_e2_longsword" => iconLongsword ? iconLongsword : iconGladius,
                "wep_e2_halberd" => iconHalberd ? iconHalberd : iconPilum,
                "wep_e2_warhammer" => iconWarhammer ? iconWarhammer : iconLabrys,
                "wep_e3_kilij" => iconKilij ? iconKilij : (iconLongsword ? iconLongsword : iconGladius),
                "wep_e3_partisan" => iconPartisan ? iconPartisan : (iconHalberd ? iconHalberd : iconPilum),
                "wep_e3_zweihander" => iconZweihander ? iconZweihander : (iconWarhammer ? iconWarhammer : iconLabrys),
                _ => iconPilum
            };
            meleeIcon.sprite = equippedIcon;
            meleeIcon.enabled = equippedIcon;
            meleeFallback.enabled = !equippedIcon;
            if (!equippedIcon)
            {
                meleeFallback.text = LocalizationService.Get(weaponId switch
                {
                    "wep_e1_gladius" or "wep_e2_longsword" or "wep_e3_kilij" or "wep_e4_cavalry_saber" => "hud.fallback.melee.sword",
                    "wep_e1_bronze_axe" or "wep_e2_warhammer" or "wep_e3_zweihander" => "hud.fallback.melee.axe",
                    _ => "hud.fallback.melee.spear"
                });
            }

            if (rangedIcon)
            {
                string rId = hero.EquippedRangedWeaponId;
                Sprite rIcon = rId switch
                {
                    "wep_e3_handcannon" or "wep_e4_flintlock_pistol" or "wep_e4_blunderbuss" => ResolveLateWeaponSprite(rId) ?? (iconArquebus ? iconArquebus : iconBow),
                    "wep_e3_arquebus" => iconArquebus ? iconArquebus : iconBow,
                    "wep_e2_arbalest" when iconArbalest => iconArbalest,
                    _ => iconBow
                };
                if (rangedFallback) rangedFallback.enabled = !rIcon;
                rangedIcon.sprite = rIcon;
                rangedIcon.enabled = rIcon;
            }

            for (int i = 0; i < fervorPips.Length; i++)
            {
                float charge = Mathf.Clamp01((float)hero.Fervor.Points / hero.Fervor.PointsPerSegment - i);
                fervorPips[i].fillAmount = charge;
                fervorPips[i].color = charge >= 1f ? (fervorSegmentFill ? Color.white : Gold) : Ember;
            }

            UpdateActiveItemSlots();
        }

        private void UpdateActiveItemSlots()
        {
            RunStateService run = RunStateService.Active;
            ActiveItemSlotState[] slots = run?.State?.activeItems;
            for (int i = 0; i < 2; i++)
            {
                if (!hudItemIcons[i] || !hudItemCharges[i])
                    continue;
                ActiveItemSlotState slot = slots != null && i < slots.Length ? slots[i] : null;
                bool has = slot != null && !string.IsNullOrEmpty(slot.itemId);
                hudItemIcons[i].enabled = has;
                if (has)
                {
                    int iconIdx = slot.itemId switch
                    {
                        "item_war_salve" => 0,
                        "item_greek_fire_flask" => 1,
                        "item_ares_draught" => 2,
                        "item_iron_smoke_pot" => 3,
                        _ => 0
                    };
                    hudItemIcons[i].sprite = activeItemIcons != null && iconIdx < activeItemIcons.Length
                        ? activeItemIcons[iconIdx] : null;
                    hudItemIcons[i].color = slot.charges > 0 ? Color.white : new Color(0.45f, 0.42f, 0.4f, 0.75f);
                    hudItemCharges[i].text = slot.charges.ToString();
                    hudItemCharges[i].enabled = true;
                }
                else
                {
                    hudItemCharges[i].enabled = false;
                }
            }
        }

        private void UpdateHudItemTooltip()
        {
            if (!hudTooltipPanel)
                return;
            RunStateService run = RunStateService.Active;
            ActiveItemSlotState[] slots = run?.State?.activeItems;
            if (hoveredHudItemSlot < 0 || slots == null || hoveredHudItemSlot >= slots.Length ||
                string.IsNullOrEmpty(slots[hoveredHudItemSlot]?.itemId))
            {
                hudTooltipPanel.SetActive(false);
                return;
            }
            ActiveItemSlotState slot = slots[hoveredHudItemSlot];
            string nm = LocalizationService.Get($"item.{slot.itemId}.name", slot.itemId);
            string ds = LocalizationService.Get($"item.{slot.itemId}.desc");
            hudTooltipTitle.text = $"[{hoveredHudItemSlot + 1}] {nm} ({slot.charges}/{slot.maxCharges})";
            GameTypography.StyleEpicTitle(hudTooltipTitle, 19, Gold, bold: true);
            hudTooltipBody.text = ds;
            GameTypography.StyleHudPixel(hudTooltipBody, 16, Cream);
            hudTooltipPanel.SetActive(true);
        }

        private void UpdatePhaseBadge()
        {
            phaseBadge.SetActive(BossPhaseTwo);
            if (BossPhaseTwo)
                phaseBadgeLabel.text = LocalizationService.Get("hud.boss.phase_two");
        }

        private void UpdateBoss()
        {
            if (cannaeBoss && cannaeBoss.IsAlive)
            {
                bossPanel.SetActive(true);
                poisePanel.SetActive(false);
                if (shownCannaeBoss != cannaeBoss)
                {
                    shownCannaeBoss = cannaeBoss;
                    shownElite = null;
                    bossHpBar.ResetFill(BossHealthRatio);
                }

                bossName.text = LocalizationService.Get("hud.boss.cannae.name");
                UpdatePhaseBadge();
                bossHpBar.UpdateFill(BossHealthRatio);
                return;
            }

            if (agincourtBoss && agincourtBoss.IsAlive)
            {
                bossPanel.SetActive(true);
                poisePanel.SetActive(false);
                if (shownAgincourtBoss != agincourtBoss)
                {
                    shownAgincourtBoss = agincourtBoss;
                    shownCannaeBoss = null;
                    shownElite = null;
                    bossHpBar.ResetFill(BossHealthRatio);
                }

                bossName.text = LocalizationService.Get("hud.boss.agincourt.name");
                UpdatePhaseBadge();
                bossHpBar.UpdateFill(BossHealthRatio);
                return;
            }

            shownCannaeBoss = null;
            shownAgincourtBoss = null;
            if (customBoss != null && customBoss.IsAlive)
            {
                bossPanel.SetActive(true);
                poisePanel.SetActive(false);
                if (shownCustomBoss != customBoss)
                {
                    shownCustomBoss = customBoss;
                    shownElite = null;
                    bossHpBar.ResetFill(BossHealthRatio);
                }

                string key = string.IsNullOrEmpty(customBoss.BossNameLocalizationKey)
                    ? "hud.boss." + customBoss.BossId
                    : customBoss.BossNameLocalizationKey;
                bossName.text = LocalizationService.Get(key);
                UpdatePhaseBadge();
                bossHpBar.UpdateFill(BossHealthRatio);
                return;
            }

            shownCustomBoss = null;
            if (campaignElite && campaignElite.IsAlive)
            {
                bossPanel.SetActive(true);
                poisePanel.SetActive(false);
                if (shownCampaignElite != campaignElite)
                {
                    shownCampaignElite = campaignElite;
                    bossHpBar.ResetFill(BossHealthRatio);
                }

                string id = CampaignField.FighterId(campaignElite.kind);
                bossName.text = LocalizationService.Get(id switch
                {
                    "boss_e3_constantine_xi" => "boss.constantine_xi",
                    "boss_e4_marshal_ney" => "boss.marshal_ney",
                    "enm_e4_bridge_cmd" => "boss.bridge_commander",
                    "enm_e4_elite_grenadier_officer" => "boss.guard_officer",
                    _ => "hud.boss." + id
                });
                UpdatePhaseBadge();
                bossHpBar.UpdateFill(BossHealthRatio);
                return;
            }

            shownCampaignElite = null;
            const float displayDistance = 24f;
            if (modularElite && modularElite.IsAlive &&
                ((Vector2)(hero.transform.position - modularElite.transform.position)).sqrMagnitude <= displayDistance * displayDistance)
            {
                bossPanel.SetActive(true);
                poisePanel.SetActive(true);
                if (shownModularElite != modularElite)
                {
                    shownModularElite = modularElite;
                    shownElite = null;
                    bossHpBar.ResetFill(BossHealthRatio);
                }
                string modNameKey = modularElite.EnemyId switch
                {
                    "enm_e2_elite_oil_gate_master" => "hud.boss.elite.oil_gate_master.name",
                    "enm_e2_elite_acre_warden" => "hud.boss.elite.acre_warden.name",
                    "enm_e2_ag_elite_rain_commander" => "hud.boss.elite.rain_commander.name",
                    _ => "hud.boss.elite.siege_captain.name"
                };
                bossName.text = LocalizationService.Get(modNameKey);
                phaseBadge.SetActive(false);
                bossHpBar.UpdateFill(BossHealthRatio);
                bool hasBoilerGauge = modularElite.TryGetComponent(out OrleansV2ArchetypeBootstrap boot);
                poisePanel.SetActive(hasBoilerGauge);
                if (hasBoilerGauge)
                    poiseBar.UpdateFill(boot.BoilerPressureNormalized);
                return;
            }
            shownModularElite = null;
            bool visible = elite && elite.IsAlive &&
                ((Vector2)(hero.transform.position - elite.transform.position)).sqrMagnitude <= displayDistance * displayDistance;
            bossPanel.SetActive(visible);
            if (!visible)
            {
                shownElite = null;
                return;
            }

            poisePanel.SetActive(true);
            if (shownElite != elite)
            {
                shownElite = elite;
                bossHpBar.ResetFill(BossHealthRatio);
            }
            string eliteNameKey = elite.EnemyId switch
            {
                "enm_e1_gaul_elite_chieftain" => "hud.boss.elite.chieftain.name",
                "enm_e2_elite_siege_captain" => "hud.boss.elite.siege_captain.name",
                "enm_e2_elite_keep_warden" => "hud.boss.elite.keep_warden.name",
                "enm_e3_elite_janissary_gunner" => "hud.boss.elite.janissary.name",
                "enm_e3_elite_admiral_corsair" => "hud.boss.elite.admiral_corsair.name",
                _ => "hud.boss.elite.immortal.name"
            };
            bossName.text = LocalizationService.Get(eliteNameKey);
            if (elite.EnemyId.StartsWith("enm_e1_")) phaseBadge.SetActive(false);
            else UpdatePhaseBadge();
            bossHpBar.UpdateFill(BossHealthRatio);
            poiseBar.UpdateFill((float)elite.CurrentPoise / Mathf.Max(1, elite.MaxPoise));
        }

        private void UpdateOverlays(float now)
        {
            deathFade = Mathf.MoveTowards(deathFade, hero.IsAlive ? 0f : 0.96f,
                Time.unscaledDeltaTime * (hero.IsAlive ? 3f : 1.65f));
            hurtPulse = Mathf.MoveTowards(hurtPulse, 0f, Time.unscaledDeltaTime * 2.4f);
            warmPulse = Mathf.MoveTowards(warmPulse, 0f, Time.unscaledDeltaTime * 0.9f);
            deathOverlay.color = new Color(0.035f, 0.02f, 0.027f, deathFade);
            hurtOverlay.color = new Color(0.85f, 0.025f, 0.1f, hurtPulse);
            warmOverlay.color = new Color(1f, 0.6f, 0.2f, warmPulse);
            skyOverlay.color = new Color(0.2f, 0.025f, 0.075f, Mathf.Clamp01((skyUntil - now) * 5f) * 0.46f);
            toast.transform.parent.gameObject.SetActive(now < toastUntil);
        }

        private void OnHurt(Vector2 direction, int amount) => hurtPulse = 0.82f;
        private void OnRespawn(string id, Vector3 position)
        {
            hurtPulse = 0f;
            CloseSanctuary();
        }
        private void OnBrazier(Vector3 position) => warmPulse = 0.46f;
        private void OnHeal(int amount, Vector3 position) => warmPulse = Mathf.Max(warmPulse, 0.25f);

        private void OnSkill(string id, int spent)
        {
            if (id == "skill_zhanyu")
                skyUntil = Time.unscaledTime + 0.85f;
        }

        private void OnEnemyKilled(string id, bool isElite, int reward)
        {
            if(RunStateService.Active?.FieldActive==true && FindObjectOfType<SiegeProgress>())return;
            stageSpoilsGold += Mathf.Max(0, reward);
            if (GameDataLoader.BalancePreview && hero) hero.Gold += Mathf.Max(0, reward);
            bool isBoss = id is "boss_e1_hannibal" or "boss_e2_agincourt" or
                "boss_e3_constantine_xi" or "boss_e4_marshal_ney";
            if (!isElite && !isBoss)
                return;

            string stageKey = StageKey();
            bool isBossStage = stageKey is "agincourt" or "cannae" or "st_romanus" or "waterloo";
            string key = id == "boss_e3_constantine_xi" ? "hud.toast.boss_slain.st_romanus" :
                id == "boss_e4_marshal_ney" ? "hud.toast.boss_slain.waterloo" :
                id == "boss_e2_agincourt" ? "hud.toast.boss_slain.agincourt" :
                isBoss ? "hud.toast.boss_slain.cannae" : stageKey switch
            {
                "la_haye_sainte" => "hud.toast.elite_slain.la_haye_sainte",
                "iron_bridge" => "hud.toast.elite_slain.iron_bridge",
                "alesia" => "hud.toast.elite_slain.alesia",
                "thermopylae" => "hud.toast.elite_slain.thermopylae",
                "orleans" => "hud.toast.elite_slain.orleans",
                "burning_keep" => "hud.toast.elite_slain.burning_keep",
                "agincourt" => "hud.toast.elite_slain.agincourt",
                "theodosian" => "hud.toast.elite_slain.theodosian",
                "golden_horn" => "hud.toast.elite_slain.golden_horn",
                _ => "hud.toast.elite_slain"
            };
            ShowToast(LocalizationService.Get(key));

            // On Boss stages (Agincourt / Cannae), defeating a mid-stage elite (e.g. RainCommander)
            // must NEVER lock hero movement or end the stage before the actual Boss fight!
            // CampaignField owns exit objectives and victory persistence.
            if (field || (isBossStage && !isBoss))
                return;

            if (Application.isPlaying && !victoryRecorded)
            {
                victoryRecorded = true;
                hero.SetVictorySafeState();
                RunStateService run = RunStateService.HasActiveRun ? RunStateService.Active : RunStateService.EnsureActive();
                int earned = Mathf.Max(reward, stageSpoilsGold);
                try { earned = run.RecordBattleVictory(earned, isBoss); }
                catch (System.IO.IOException) { ShowToast(LocalizationService.Get("hud.toast.save_retry")); }
                victoryEarnedGold = earned;
                victoryWasBoss = isBoss;
                victoryPendingShow = true;
                victoryShowAt = Time.unscaledTime + 1.85f;
            }
        }

        private void ReturnToWorldMapFromVictory()
        {
            if (Application.isPlaying)
                SceneManager.LoadScene("WorldMap_Main");
        }

        private void RetryCheckpoint()
        {
            Pause(false);
            // AresStatueSavepoint sets the hero anchor after a successful save.
            if (hero && hero.isActiveAndEnabled && !string.IsNullOrEmpty(hero.LastCheckpointId))
                hero.RespawnAtLastCheckpoint();
            else
                SceneManager.LoadScene(gameObject.scene.name);
        }

        private void LeaveBattle(bool mainMenu)
        {
            try
            {
                RunStateService.Active?.SetPendingBattleSuspended(true);
            }
            catch (System.IO.IOException)
            {
                ShowToast(LocalizationService.Get("hud.toast.save_retry"));
                return;
            }

            Pause(false);
            CampaignShell.Started = !mainMenu;
            SceneManager.LoadScene("WorldMap_Main");
        }

        private void ShowVictoryOverlay(int spoilsGold, bool isBoss)
        {
            if (!victoryPanel)
                BuildHud();
            if (!victoryPanel)
                return;

            string stage = StageKey();
            string stageTitle = stage switch
            {
                "st_romanus" or "la_haye_sainte" or "iron_bridge" or "waterloo" => LocalizationService.Get("stage." + stage),
                "alesia" => LocalizationService.Get("stage.Era1_Alesia.name"),
                "cannae" => LocalizationService.Get("stage.Era1_Boss_Cannae.name"),
                "thermopylae" => LocalizationService.Get("stage.Era1_Thermopylae.name"),
                "orleans" => LocalizationService.Get("stage.Era2_RainSiegeBridge.name"),
                "burning_keep" => LocalizationService.Get("stage.Era2_BurningKeep.name"),
                "agincourt" => LocalizationService.Get("stage.Era2_Boss_Agincourt.name"),
                "theodosian" => LocalizationService.Get("stage.Era3_TheodosianWalls.name"),
                "golden_horn" => LocalizationService.Get("stage.Era3_GoldenHorn.name"),
                _ => string.Empty
            };
            bool lateBossStage = stage is "st_romanus" or "waterloo";
            string bossTitleKey = stage == "agincourt" ? "boss.victory.era2.title" : "boss.victory.title";
            string bossSubKey = stage == "agincourt" ? "boss.victory.era2.subtitle" : "boss.victory.subtitle";
            string headline = LocalizationService.Get(isBoss && !lateBossStage ? bossTitleKey : "battle.victory.title");
            victoryTitleLabel.text = string.IsNullOrEmpty(stageTitle) || (isBoss && !lateBossStage) ? headline : $"{stageTitle} · {headline}";
            GameTypography.StyleEpicTitle(victoryTitleLabel, 32, Gold);

            victorySpoilsLabel.text = LocalizationService.Format("battle.victory.spoils", spoilsGold);
            GameTypography.StyleEpicTitle(victorySpoilsLabel, 25, Cream, bold: false);

            RunStateService run = RunStateService.Active;
            if (victorySmokeLabel && run?.State != null)
            {
                if (isBoss)
                    victorySmokeLabel.text = LocalizationService.Get(lateBossStage ? "hud.toast.boss_slain." + stage : bossSubKey);
                else if (run.IsWarSmokeFull)
                    victorySmokeLabel.text = LocalizationService.Get("battle.victory.smoke_full");
                else
                    victorySmokeLabel.text = LocalizationService.Format("battle.victory.smoke_status", run.State.warSmoke, run.WarSmokeMax);
                GameTypography.StyleEpicTitle(victorySmokeLabel, 21, run.IsWarSmokeFull || isBoss ? Gold : Cream, bold: false);
            }

            victoryReturnLabel.text = LocalizationService.Get("battle.victory.return");
            GameTypography.StyleEpicTitle(victoryReturnLabel, 24, Cream);
            if (victoryHintLabel)
            {
                victoryHintLabel.text = LocalizationService.Get("battle.victory.continue_hint");
                GameTypography.StyleHudPixel(victoryHintLabel, 18, new Color32(205, 185, 152, 255));
            }
            victoryPanel.SetActive(true);
        }

        private string StageKey()
        {
            return StageKeyForScene(gameObject.scene.name);
        }

        public static string StageKeyForScene(string scene)
        {
            switch (scene)
            {
                case "Era3_Boss_StRomanus": return "st_romanus";
                case "Era4_LaHayeSainte": return "la_haye_sainte";
                case "Era4_IronBridgeTrench": return "iron_bridge";
                case "Era4_Boss_Waterloo": return "waterloo";
                case null: return string.Empty;
            }
            if (scene.IndexOf("GoldenHorn", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "golden_horn";
            if (scene.IndexOf("Theodosian", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "theodosian";
            if (scene.IndexOf("Agincourt", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "agincourt";
            if (scene.IndexOf("BurningKeep", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "burning_keep";
            if (scene.IndexOf("RainSiegeBridge", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                scene.IndexOf("Orleans", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "orleans";
            if (scene.IndexOf("Alesia", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "alesia";
            if (scene.IndexOf("Cannae", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "cannae";
            return scene.IndexOf("Thermopylae", System.StringComparison.OrdinalIgnoreCase) >= 0 ? "thermopylae" : string.Empty;
        }

        private void OnLanguageChanged(GameLanguage language)
        {
            BuildHud();
            RefreshStaticLabels();
            UpdateHero();
            UpdateBoss();
            if (victoryPanel && victoryPanel.activeSelf)
                ShowVictoryOverlay(victoryEarnedGold, victoryWasBoss);
            if(optionsSheet)OpenOptions();
            else ShowToast(LocalizationService.Get("hud.toast.lang_switched"));
        }

        private void RefreshStaticLabels()
        {
            foreach (var entry in pauseLabels)
                entry.Value.text = LocalizationService.Get(entry.Key);
            sanctuaryTitle.text = LocalizationService.Get("shrine.ares.title");
            GameTypography.StyleEpicTitle(sanctuaryTitle, 32, Gold);
            for (int i = 0; i < sanctuaryOptions.Length; i++)
            {
                sanctuaryOptions[i].text = LocalizationService.Get(SanctuaryOptionKeys[i]);
                GameTypography.StyleEpicTitle(sanctuaryOptions[i], 24, Cream);
            }
            GameTypography.StyleEpicTitle(bossName, 27, Gold);
            GameTypography.StyleEpicTitle(phaseBadgeLabel, 22, new Color32(255, 175, 103, 255));
            languageLabel.text = LocalizationService.Get("ui.lang.toggle");
            if (rangedFallback)
                rangedFallback.text = LocalizationService.Get("hud.fallback.ranged.bow");
            if (goldFallback)
                goldFallback.text = LocalizationService.Get("hud.label.gold");
            if (telemetryLabel)
            {
                string stage = StageKey();
                if (!string.IsNullOrEmpty(stage))
                    telemetryLabel.text = LocalizationService.Get("hud.telemetry." + stage);
                if (stage.Length > 0 || gameObject.scene.name.StartsWith("Era3_") || gameObject.scene.name.StartsWith("Era4_"))
                    telemetryLabel.text += "   |   " + LocalizationService.Get("hud.exit_battle_key");
            }
        }

        private void ShowToast(string message)
        {
            if (!toast)
                BuildHud();
            toast.text = message;
            toastUntil = Time.unscaledTime + ToastDuration;
            toast.transform.parent.gameObject.SetActive(true);
        }

        public void ToggleSanctuary(AresStatueSavepoint statue)
        {
            if (sanctuary)
            {
                CloseSanctuary();
                return;
            }

            if (!statue || !hero.IsAlive || (movement && movement.MovementLocked))
                return;

            if (!uiRoot)
                BuildHud();
            if (combat)
                combat.InterruptAttack();
            if (movement)
            {
                movement.ApplyImpulseVelocity(new Vector2(0f, movement.Body.velocity.y));
                movement.MovementLocked = true;
            }
            sanctuary = statue;
            sanctuaryPanel.SetActive(true);
        }

        private void CloseSanctuary()
        {
            if (!sanctuary)
                return;
            sanctuary = null;
            if (movement && hero.IsAlive)
                movement.MovementLocked = false;
            if (sanctuaryPanel)
                sanctuaryPanel.SetActive(false);
        }

        private void ReadSanctuaryInput()
        {
            var keyboard = Keyboard.current;
            if (!sanctuary || keyboard == null)
                return;
            if (keyboard.escapeKey.wasPressedThisFrame || keyboard.digit4Key.wasPressedThisFrame)
                CloseSanctuary();
            else if (keyboard.digit1Key.wasPressedThisFrame)
                SelectSanctuaryOption(1);
            else if (keyboard.digit2Key.wasPressedThisFrame)
                SelectSanctuaryOption(2);
            else if (keyboard.digit3Key.wasPressedThisFrame)
                SelectSanctuaryOption(3);
            else if (keyboard.digit5Key.wasPressedThisFrame && !keyboard.f8Key.wasPressedThisFrame)
                SelectSanctuaryOption(5);
        }

        private void SelectSanctuaryOption(int option)
        {
            if (!sanctuary || !hero.IsAlive)
                return;
            switch (option)
            {
                case 1:
                    sanctuary.TryActivate(hero);
                    break;
                case 2:
                    if (combat)
                        combat.CycleMeleeWeapon();
                    break;
                case 3:
                    hero.Fervor.SetPoints(hero.Fervor.MaxPoints);
                    ShowToast(LocalizationService.Get("hud.toast.fervor_trial"));
                    break;
                case 4:
                    CloseSanctuary();
                    break;
                case 5:
                    LocalizationService.ToggleLanguage();
                    break;
            }
        }

        private void BuildHud()
        {
            if (uiRoot)
                return;

            uiRoot = new GameObject("Combat HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            uiRoot.transform.SetParent(transform, false);
            var canvas = uiRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            canvas.pixelPerfect = true;
            var scaler = uiRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)uiRoot.transform;

            skyOverlay = Overlay(root, "Blood Twilight");
            warmOverlay = Overlay(root, "Sanctuary Pulse");
            hurtOverlay = Overlay(root, "Hurt Vignette");
            hurtOverlay.sprite = CreateVignette();
            deathOverlay = Overlay(root, "Death Fade");

            BuildHeroCluster(root);
            BuildBossCluster(root);
            BuildLanguageToggle(root);

            RectTransform notification = Mount(root, "Toast", new Vector2(0.5f, 1f),
                new Vector2(managedByFerry ? 60f : 96f, managedByFerry ? -196f : -86f), new Vector2(840f, 54f), toastRibbon);
            toastNotificationRect = notification;
            toast = Label(notification, "Message", "", Vector2.zero, new Vector2(720f, 44f), 20);
            toast.resizeTextForBestFit = true;
            toast.resizeTextMinSize = 13;
            toast.resizeTextMaxSize = 20;
            toast.horizontalOverflow = HorizontalWrapMode.Wrap;
            notification.gameObject.SetActive(false);

            RectTransform sanctuaryRect = Mount(root, "Ares Sanctuary", Vector2.one * 0.5f,
                Vector2.zero, new Vector2(680f, 410f), sanctuaryTablet);
            sanctuaryPanel = sanctuaryRect.gameObject;
            if (!sanctuaryTablet)
                Graphic(sanctuaryRect, Obsidian);
            sanctuaryTitle = Label(sanctuaryRect, "Title", "", new Vector2(0f, 108f), new Vector2(620f, 42f), 32);
            sanctuaryTitle.color = Gold;
            for (int i = 0; i < sanctuaryOptions.Length; i++)
            {
                int option = i + 1;
                RectTransform row = Rect(sanctuaryRect, "Sanctuary Option", Vector2.one * 0.5f,
                    new Vector2(0f, 58f - i * 52f), new Vector2(516f, 46f));
                Image image = Graphic(row, toastRibbon ? Color.white : Bronze);
                image.sprite = toastRibbon;
                image.raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => SelectSanctuaryOption(option));
                sanctuaryOptions[i] = Label(row, "Option Label", "", Vector2.zero, new Vector2(470f, 39f), 24);
            }
            sanctuaryPanel.SetActive(false);

            // Battle Victory Spoils Overlay (shown cleanly after clearing stage Elite or Boss)
            RectTransform vRect = Mount(root, "Battle Victory Overlay", Vector2.one * 0.5f,
                Vector2.zero, new Vector2(760f, 380f), sanctuaryTablet);
            victoryPanel = vRect.gameObject;
            if (!sanctuaryTablet)
                Graphic(vRect, Obsidian);
            victoryTitleLabel = Label(vRect, "Victory Title", "", new Vector2(0f, 118f), new Vector2(700f, 48f), 32);
            victoryTitleLabel.color = Gold;
            victorySpoilsLabel = Label(vRect, "Victory Spoils", "", new Vector2(0f, 52f), new Vector2(660f, 38f), 25);
            victorySmokeLabel = Label(vRect, "Victory Smoke", "", new Vector2(0f, 4f), new Vector2(660f, 46f), 21);
            victorySmokeLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            RectTransform retRow = Rect(vRect, "Return To Map Btn", Vector2.one * 0.5f, new Vector2(0f, -72f), new Vector2(380f, 56f));
            Image retImg = Graphic(retRow, toastRibbon ? Color.white : Bronze);
            retImg.sprite = toastRibbon;
            retImg.raycastTarget = true;
            var retBtn = retRow.gameObject.AddComponent<Button>();
            retBtn.targetGraphic = retImg;
            retBtn.onClick.AddListener(ReturnToWorldMapFromVictory);
            victoryReturnLabel = Label(retRow, "Return Label", "", Vector2.zero, new Vector2(360f, 44f), 24);
            victoryHintLabel = Label(vRect, "Continue Hint", "", new Vector2(0f, -124f), new Vector2(640f, 28f), 18);
            victoryPanel.SetActive(false);
            goal=Label(root,"Field objective","",new Vector2(0,325),new Vector2(1120,44),22);
            goal.color=Gold;goal.raycastTarget=false;
            var sheet=Mount(root,"Pause menu",Vector2.one*.5f,Vector2.zero,new Vector2(820,580),sanctuaryTablet);
            if (!sanctuaryTablet) Graphic(sheet, Obsidian);
            pauseSheet=sheet.gameObject;
            pauseLabels.Clear();
            var title = Label(sheet, "Paused", "", new Vector2(0, 221), new Vector2(600, 56), 34);
            title.color = Gold;
            pauseLabels.Add("pause.title", title);
            void Entry(int y, string key, UnityEngine.Events.UnityAction action)
            {
                var row = Rect(sheet, key, Vector2.one * .5f, new Vector2(0, y), new Vector2(420, 56));
                var image = Graphic(row, toastRibbon ? Color.white : Bronze);
                image.sprite = toastRibbon;
                image.raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(action);
                var caption = Label(row, "Action", "", Vector2.zero, new Vector2(400, 48), 24);
                caption.raycastTarget = false;
                pauseLabels.Add(key, caption);
            }
            Entry(150, "pause.resume", () => Pause(false));
            Entry(88, "pause.controls", OpenOptions);
            Entry(26, "pause.retry_checkpoint", RetryCheckpoint);
            Entry(-36, "pause.return_map", () => LeaveBattle(false));
            Entry(-98, "pause.main_menu", () => LeaveBattle(true));
            Entry(-160, "pause.quit", () => { Pause(false); Application.Quit(); });
            pauseSheet.SetActive(false);
            RefreshStaticLabels();

            if (Application.isPlaying)
                EnsureEventSystem();
        }

        void CloseOptions(){
            if(optionsSheet){optionsSheet.SetActive(false);Destroy(optionsSheet);optionsSheet=null;}
            pauseSheet.SetActive(true);
        }
        void OpenOptions(){
            CloseOptions();pauseSheet.SetActive(false);
            var root=(RectTransform)uiRoot.transform;
            var pane=Mount(root,"Options",Vector2.one*.5f,Vector2.zero,new Vector2(1360,840),sanctuaryTablet);
            if (!sanctuaryTablet) Graphic(pane, Obsidian);
            optionsSheet=pane.gameObject;
            Label(pane,"Title",LocalizationService.Get("pause.controls"),new Vector2(0,318),new Vector2(800,60),34).color=Gold;
            GameOptions.Draw((x,y,t,key)=>{
                var text=Label(pane,"Binding",t,new Vector2(x,y),new Vector2(key?170:350,46),25);
                text.color=key?Gold:Cream;
            },(x,y,width,t,click)=>{
                var row=Rect(pane,t,Vector2.one*.5f,new Vector2(x,y),new Vector2(width,60));
                var image=Graphic(row,toastRibbon?Color.white:Bronze);image.sprite=toastRibbon;image.raycastTarget=true;
                var b=row.gameObject.AddComponent<Button>();b.targetGraphic=image;b.onClick.AddListener(()=>click());
                Label(row,"Caption",t,Vector2.zero,new Vector2(width,48),24).raycastTarget=false;
            },OpenOptions,CloseOptions);
        }
        void Pause(bool value){
            CampaignShell.Paused=value;Time.timeScale=value?0:1;
            AudioListener.pause=value;pauseSheet.SetActive(value);
            if(value)pauseSheet.transform.SetAsLastSibling();
        }
        private void BuildLanguageToggle(RectTransform fallback)
        {
            RectTransform parent = fallback;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "UI_HD_OverlayCanvas" || !root.TryGetComponent(out Canvas canvas))
                    continue;
                parent = (RectTransform)canvas.transform;
                if (!root.TryGetComponent<GraphicRaycaster>(out _))
                    root.AddComponent<GraphicRaycaster>();
                RectTransform telemetry = parent.Find("Gate2Badge") as RectTransform;
                if (telemetry && telemetry.anchorMin == Vector2.one)
                    telemetry.anchoredPosition = new Vector2(telemetry.anchoredPosition.x, -62f);
                break;
            }

            RectTransform rect = Rect(parent, "Language Toggle", Vector2.one, Vector2.zero, new Vector2(120f, 40f));
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-24f, -18f);
            Image frame = Graphic(rect, toastRibbon ? Cream : Bronze);
            frame.sprite = toastRibbon;
            frame.raycastTarget = true;
            if (!toastRibbon)
                Graphic(Rect(rect, "Bronze Inset", Vector2.one * 0.5f, Vector2.zero, new Vector2(114f, 34f)), Obsidian);
            languageLabel = Label(rect, "Language", "", Vector2.zero, new Vector2(110f, 36f), 20);
            languageToggle = rect.gameObject.AddComponent<Button>();
            languageToggle.targetGraphic = frame;
            languageToggle.navigation = new Navigation { mode = Navigation.Mode.None };
            languageToggle.onClick.AddListener(() => LocalizationService.ToggleLanguage());
        }

        private bool IsPointerOverLanguageToggle(Vector2 screenPosition)
        {
            if (!languageToggle || !languageToggle.isActiveAndEnabled)
                return false;
            Canvas canvas = languageToggle.GetComponentInParent<Canvas>();
            Camera eventCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)languageToggle.transform,
                screenPosition, eventCamera);
        }

        private void EnsureEventSystem()
        {
            EventSystem events = EventSystem.current ? EventSystem.current : FindAnyObjectByType<EventSystem>();
            if (!events)
            {
                var root = new GameObject("Combat UI Events", typeof(EventSystem));
                if (root.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                events = root.GetComponent<EventSystem>();
            }

            if (!events.TryGetComponent(out InputSystemUIInputModule module))
                module = events.gameObject.AddComponent<InputSystemUIInputModule>();
            if (events.TryGetComponent(out StandaloneInputModule legacy))
                legacy.enabled = false;
            if (!module.actionsAsset)
                module.AssignDefaultActions();
            module.enabled = true;
        }

        private void BuildHeroCluster(RectTransform root)
        {
            RectTransform vitals = Rect(root, "Hero Vitals", Vector2.up, Vector2.zero, Vector2.zero);
            RectTransform health = Mount(vitals, "Hero HP Frame", Vector2.one * 0.5f,
                new Vector2(390f, -119f), new Vector2(440f, 46f), null);
            hpBar = HealthBar(health, hpBarFrame, new Vector2(320,34), new RectInt(12,10,257,15));
            hpLabel = Label(health, "HP", "", new Vector2(-26f, 0f), new Vector2(100f, 32f), 20);

            RectTransform fervor = Mount(vitals, "Fervor Frame", Vector2.one * 0.5f,
                new Vector2(350f, -162f), new Vector2(340f, 36f), fervorBarFrame);
            for (int i = 0; i < fervorPips.Length; i++)
            {
                RectTransform slot = Rect(fervor, $"Fervor Segment {i + 1}", Vector2.one * 0.5f,
                    new Vector2(-128f + i * 76f, 0f), new Vector2(67f, 17f));
                Image bed = Graphic(slot, new Color32(154, 69, 33, 110));
                bed.sprite = fervorSegmentFill;
                fervorPips[i] = FilledImage(slot, "Charge", fervorSegmentFill, Ember);
            }

            Mount(vitals, "Roman Helmet Medallion", Vector2.one * 0.5f, new Vector2(132f, -130f),
                new Vector2(112f, 112f), portraitMedallion);
            RectTransform melee = Mount(vitals, "Melee Weapon Slot", Vector2.one * 0.5f,
                new Vector2(130f, -225f), new Vector2(64f, 64f), roundSlotFrame);
            meleeIcon = Graphic(Rect(melee, "Weapon Icon", Vector2.one * 0.5f, Vector2.zero, new Vector2(46f, 46f)), Color.white);
            meleeIcon.preserveAspect = true;
            meleeFallback = Label(melee, "Weapon", "", Vector2.zero, new Vector2(46f, 46f), 23);
            RectTransform bow = Mount(vitals, "Bow Slot", Vector2.one * 0.5f, new Vector2(204f, -225f),
                new Vector2(64f, 64f), roundSlotFrame);
            rangedIcon = Mount(bow, "Bow Icon", Vector2.one * 0.5f, Vector2.zero, new Vector2(46f, 46f), iconBow).GetComponent<Image>();
            if (rangedIcon) rangedIcon.preserveAspect = true;
            rangedFallback = Label(bow, "Bow", "", Vector2.zero, new Vector2(44f, 44f), 22);
            rangedFallback.enabled = !iconBow;
            RectTransform ammoBadge = Rect(bow, "Arrow Badge", Vector2.one * 0.5f, new Vector2(20f, -20f), new Vector2(36f, 24f));
            Graphic(ammoBadge, Bronze);
            Graphic(Rect(ammoBadge, "Inset", Vector2.one * 0.5f, Vector2.zero, new Vector2(32f, 20f)), Obsidian);
            ammoLabel = Label(ammoBadge, "Arrow Count", "", Vector2.zero, new Vector2(32f, 22f), 18);

            for (int i = 0; i < 2; i++)
            {
                int capturedSlot = i;
                RectTransform slotRect = Mount(vitals, $"Item Slot {i + 1}", Vector2.one * 0.5f,
                    new Vector2(270f + i * 56f, -225f), new Vector2(48f, 48f), squareItemSlot);
                Image slotBg = slotRect.GetComponent<Image>();
                if (slotBg) slotBg.raycastTarget = true;
                var trig = slotRect.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => hoveredHudItemSlot = capturedSlot);
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => { if (hoveredHudItemSlot == capturedSlot) hoveredHudItemSlot = -1; });
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);

                hudItemIcons[i] = Graphic(Rect(slotRect, "Item Icon", Vector2.one * 0.5f, Vector2.zero, new Vector2(34f, 34f)), Color.white);
                hudItemIcons[i].preserveAspect = true;
                hudItemIcons[i].enabled = false;
                Text keyLbl = Label(slotRect, "Key Hint", (i + 1).ToString(), new Vector2(-14f, 15f), new Vector2(18f, 18f), 14);
                keyLbl.color = Gold;
                hudItemCharges[i] = Label(slotRect, "Charge Count", "", new Vector2(14f, -14f), new Vector2(22f, 20f), 16);
                hudItemCharges[i].enabled = false;
            }

            RectTransform tipBox = Rect(vitals, "HUD Item Tooltip", Vector2.one * 0.5f, new Vector2(340f, -310f), new Vector2(360f, 110f));
            Graphic(tipBox, Bronze);
            Graphic(Rect(tipBox, "Inner", Vector2.one * 0.5f, Vector2.zero, new Vector2(354f, 104f)), Obsidian);
            hudTooltipTitle = Label(tipBox, "TipTitle", "", new Vector2(0f, 28f), new Vector2(332f, 28f), 20);
            hudTooltipTitle.alignment = TextAnchor.MiddleLeft;
            hudTooltipTitle.color = Gold;
            hudTooltipBody = Label(tipBox, "TipBody", "", new Vector2(0f, -16f), new Vector2(332f, 56f), 16);
            hudTooltipBody.alignment = TextAnchor.UpperLeft;
            hudTooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            hudTooltipPanel = tipBox.gameObject;
            hudTooltipPanel.SetActive(false);
            RectTransform coin = Mount(vitals, "Gold Coin", Vector2.one * 0.5f, new Vector2(383f, -225f),
                new Vector2(32f, 32f), iconGoldCoin);
            if (!iconGoldCoin)
                goldFallback = Label(coin, "Gold", "", Vector2.zero, new Vector2(30f, 30f), 18);
            goldLabel = Label(coin, "Gold Count", "", new Vector2(72f, 0f), new Vector2(100f, 32f), 24);
            goldLabel.alignment = TextAnchor.MiddleLeft;
        }

        private void BuildBossCluster(RectTransform root)
        {
            RectTransform boss = Rect(root, "Elite Status", new Vector2(0.5f, 0f),
                new Vector2(0f, 81f), new Vector2(760f, 140f));
            bossPanel = boss.gameObject;
            RectTransform namePlate = Rect(boss, "Elite Name Backing", Vector2.one * 0.5f,
                new Vector2(0f, 40f), new Vector2(540f, 34f));
            Graphic(namePlate, new Color32(12, 8, 12, 178));
            bossName = Label(boss, "Elite Name", "", new Vector2(0f, 40f), new Vector2(760f, 34f), 27);
            RectTransform health = Mount(boss, "Elite HP Frame", Vector2.one * 0.5f,
                Vector2.zero, new Vector2(760f, 52f), null);
            bossHpBar = HealthBar(health, bossBarFrame, new Vector2(560,38), new RectInt(48,12,465,15));
            RectTransform poise = Mount(boss, "Elite Poise Frame", Vector2.one * 0.5f,
                new Vector2(0f, -40f), new Vector2(490f, 24f), bossPoiseFrame);
            poisePanel = poise.gameObject;
            poiseBar = CreateBar(poise, Vector2.zero, new Vector2(426f, 8f), Gold, fervorSegmentFill, false);

            RectTransform phase = Mount(boss, "Phase Two Badge", Vector2.one * 0.5f,
                new Vector2(0f, 72f), new Vector2(450f, 35f), toastRibbon);
            phaseBadge = phase.gameObject;
            phaseBadgeLabel = Label(phase, "Phase", "", Vector2.zero, new Vector2(420f, 32f), 21);
            phaseBadge.SetActive(false);
            bossPanel.SetActive(false);
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            return rect;
        }

        private static RectTransform Mount(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Sprite sprite)
        {
            RectTransform rect = Rect(parent, name, anchor, pos, size);
            if (sprite)
                Graphic(rect, Color.white).sprite = sprite;
            return rect;
        }

        private static Image Graphic(RectTransform rect, Color color)
        {
            var graphic = rect.gameObject.AddComponent<Image>();
            graphic.color = color;
            graphic.raycastTarget = false;
            return graphic;
        }

        private static Text Label(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            RectTransform rect = Rect(parent, name, Vector2.one * 0.5f, position, size);
            var label = rect.gameObject.AddComponent<Text>();
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = value;
            GameTypography.StyleHudPixel(label, fontSize, Cream);
            return label;
        }

        private static Image Overlay(Transform root, string name)
        {
            RectTransform rect = Rect(root, name, Vector2.zero, Vector2.zero, Vector2.zero);
            rect.anchorMax = Vector2.one;
            return Graphic(rect, Color.clear);
        }

        private Bar HealthBar(RectTransform host, Sprite frame, Vector2 pixels, RectInt opening)
        {
            // The transparent window is offset in both textures. Draw the rim last
            // with one pixel of overlap to hide canvas rounding at fractional scales.
            Vector2 scale=host.sizeDelta / pixels;
            var center=opening.center-pixels*.5f;
            center.y=-center.y;
            var size=new Vector2(opening.width,opening.height);
            var result=CreateBar(host,center*scale,size*scale,Crimson,hpBarFill);
            if(frame){
                var trough=(RectTransform)result.Fill.transform.parent;
                trough.sizeDelta+=2f*scale;
                var rim=Overlay(host,"HP rim");
                rim.sprite=frame;
                rim.color=Color.white;
            }
            return result;
        }

        private static Bar CreateBar(Transform parent, Vector2 pos, Vector2 size, Color tint, Sprite sprite, bool trail = true)
        {
            RectTransform trough = Rect(parent, "Bar Trough", Vector2.one * 0.5f, pos, size);
            Graphic(trough, new Color32(58, 27, 32, 200));
            return new Bar
            {
                Trail = trail ? FilledImage(trough, "Damage Trail", null, Color.white) : null,
                Fill = FilledImage(trough, "Fill", sprite, sprite ? Color.white : tint)
            };
        }

        private static Image FilledImage(RectTransform parent, string name, Sprite sprite, Color tint)
        {
            Image image = Overlay(parent, name);
            image.sprite = sprite ? sprite : CombatFeedbackDirector.Pixel;
            image.color = tint;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            return image;
        }

        private static MiniBar CreateMiniBar(EnemyUnitController enemy) => CreateMiniBar(enemy.transform);

        private static MiniBar CreateMiniBar(Transform parent)
        {
            SpriteRenderer Make(string name, Transform host, Color tint, int order)
            {
                var go = new GameObject(name);
                go.transform.SetParent(host, false);
                var sprite = go.AddComponent<SpriteRenderer>();
                sprite.sprite = CombatFeedbackDirector.Pixel;
                sprite.color = tint;
                sprite.sortingLayerName = "PlayFront";
                sprite.sortingOrder = order;
                return sprite;
            }

            var anchor = new GameObject("Enemy Mini HP");
            anchor.transform.SetParent(parent, false);
            var background = Make("Frame", anchor.transform, Obsidian, 28);
            background.transform.localScale = new Vector3(20f, 4f, 1f);
            var fill = Make("Fill", anchor.transform, Crimson, 29);
            return new MiniBar { Root = anchor.transform, Fill = fill };
        }

        private static Sprite CreateVignette()
        {
            if (vignetteSprite)
                return vignetteSprite;

            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(2f * x / (size - 1) - 1f);
                    float dy = Mathf.Abs(2f * y / (size - 1) - 1f);
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, Mathf.Max(dx, dy)));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            vignetteSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 16f);
            vignetteSprite.hideFlags = HideFlags.HideAndDontSave;
            return vignetteSprite;
        }
    }
}


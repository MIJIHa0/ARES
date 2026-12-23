#nullable disable

using System;
using System.IO;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Combat
{
    [DisallowMultipleComponent]
    public sealed class AresStatueSavepoint : MonoBehaviour
    {
        [SerializeField] private string checkpointId;
        [SerializeField] private string stageId = "Era1_Thermopylae";
        [SerializeField] private GameObject brazierFireObject;
        [SerializeField] private Light2D brazierPointLight;
        [SerializeField] private Transform brazierAnchor;
        [SerializeField, Min(0f)] private float interactRadius = 2.6f;
        [SerializeField] private bool startLit = false;

        private HeroVitalsAndFervor hero;
        private CheckpointSaveService defaultSaveService;

        public string CheckpointId => string.IsNullOrWhiteSpace(checkpointId) ? gameObject.name : checkpointId;
        public string StageId => stageId;
        public bool IsLit { get; private set; }

        private void Awake() => SetLit(startLit);

        private void OnEnable() => CombatEventBus.OnHeroReady += OnHeroReady;

        private void OnDisable() => CombatEventBus.OnHeroReady -= OnHeroReady;

        private bool MatchesBattle(CheckpointSaveData save)
        {
            if (save == null || save.stageId != stageId)
                return false;
            var run = RunStateService.Active;
            if (run == null)
                return true;
            var state = run.State;
            return state != null && state.pendingBattleStageId == stageId && state.fieldScene == stageId &&
                !string.IsNullOrEmpty(state.fieldInstance) && state.fieldInstance != state.settledInstance &&
                (save.fieldInstance == state.fieldInstance ||
                 (run.FieldActive && string.IsNullOrEmpty(save.fieldInstance))); // Legacy per-instance file.
        }

        private void Start()
        {
            FindStageHero();
            var service = GetDefaultService();
            if (service.TryLoad(out CheckpointSaveData save) && MatchesBattle(save))
            {
                SetLit(startLit || service.IsCheckpointLit(save, CheckpointId));
                if (hero && save.lastCheckpointId == CheckpointId)
                    hero.ApplySaveData(save);
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.fKey.wasPressedThisFrame)
                return;

            if (!hero)
                FindStageHero();
            CombatHudController hud = hero ? hero.GetComponent<CombatHudController>() : null;
            if (hud && hud.IsSanctuaryOpenFor(this))
            {
                hud.ToggleSanctuary(this);
                return;
            }
            if (!CanInteract(hero))
                return;
            if (IsLit)
            {
                if (hud)
                    hud.ToggleSanctuary(this);
            }
            else
            {
                TryActivate(hero);
            }
        }

        private void OnHeroReady(GameObject target)
        {
            if (target.scene == gameObject.scene)
                target.TryGetComponent(out hero);
        }

        private void FindStageHero()
        {
            if (hero)
                return;
            foreach (HeroVitalsAndFervor candidate in FindObjectsByType<HeroVitalsAndFervor>(UnityEngine.FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != gameObject.scene)
                    continue;
                hero = candidate;
                break;
            }
        }

        private bool CanInteract(HeroVitalsAndFervor target) => target && target.IsAlive && !target.IsIgniting &&
            ((Vector2)(target.transform.position - transform.position)).sqrMagnitude <= interactRadius * interactRadius;

        public bool TryActivate(HeroVitalsAndFervor hero, CheckpointSaveService saveService = null)
        {
            if (!CanInteract(hero))
                return false;

            bool firstIgnition = !IsLit;

            var service = saveService ?? GetDefaultService();
            service.TryLoad(out CheckpointSaveData previousSave);
            var save = hero.ExportSaveData(stageId, MatchesBattle(previousSave) ? previousSave.litCheckpointIds : null);
            save.fieldInstance = RunStateService.Active?.State?.fieldInstance;
            Vector3 position = transform.position;
            service.MarkCheckpointLit(save, CheckpointId, stageId, position);
            save.heroHp = save.heroMaxHp;
            save.heroArrows = hero.MaxArrows;

            try
            {
                service.Save(save);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is NotSupportedException || exception is System.Security.SecurityException)
            {
                Debug.LogError($"Could not save checkpoint '{CheckpointId}': {exception.Message}", this);
                return false;
            }

            SetLit(true);
            hero.SetRespawnAnchor(CheckpointId, position);
            hero.HealToFull();
            hero.RefillArrows();
            hero.RememberFieldResources();
            RunStateService.Active?.SnapshotActiveItemCharges();
            CombatEventBus.RaiseCheckpointRested();
            if (firstIgnition)
            {
                Vector3 brazierPosition = brazierAnchor ? brazierAnchor.position : position;
                if (Application.isPlaying)
                    hero.BeginIgnite(brazierPosition);
                CombatEventBus.RaiseBrazierIgnited(brazierPosition);
                CombatEventBus.RaiseCheckpointLit(CheckpointId, position);
                CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.checkpoint_lit"));
            }
            else
            {
                CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.checkpoint_rest"));
            }
            return true;
        }

        private CheckpointSaveService GetDefaultService() => defaultSaveService ??= new CheckpointSaveService();

        private void SetLit(bool lit)
        {
            IsLit = lit;
            if (brazierFireObject)
                brazierFireObject.SetActive(lit);
            if (brazierPointLight)
                brazierPointLight.enabled = lit;
        }
    }
}

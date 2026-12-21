#nullable disable

using System;
using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Player
{
    [DisallowMultipleComponent]
    public sealed class HeroVitalsAndFervor : MonoBehaviour, IDamageable
    {
        internal const string DefaultMeleeWeaponId = "wep_e1_pilum";
        internal const string DefaultRangedWeaponId = "wep_e1_recurve_bow";
        private const float PixelsPerUnit = 16f;

        [SerializeField, Min(0)] private int maxHp;
        [SerializeField] private string equippedMeleeWeaponId = DefaultMeleeWeaponId;
        [SerializeField, Min(0)] private int meleeUpgradeLevel;
        [SerializeField] private string equippedRangedWeaponId = DefaultRangedWeaponId;
        [SerializeField] private Light2D weaponEnchantLight;

        private readonly Collider2D[] sweepHits = new Collider2D[256];
        private readonly HashSet<int> sweptTargets = new HashSet<int>(256);

        private GameDataLoader data;
        private HeroCombatRules rules;
        private FervorGauge fervor;
        private FervorSkillData heal;
        private FervorSkillData rangedShot;
        private FervorSkillData enchant;
        private FervorSkillData linebreaker;
        private FervorSkillData edict;
        private HeroAnimatorDriver animator;
        private HeroMovementController movement;
        private HeroCombatController combat;
        private Rigidbody2D body;
        private ContactFilter2D enemyFilter;
        private bool enemyFilterInitialized;
        private int currentHp;
        private int currentArrows;
        private double deathRespawnAt = double.PositiveInfinity;
        private double igniteEndsAt = double.NegativeInfinity;
        private bool igniteMovementLock;
        private double invulnerableUntil;
        private double smokeUntil;
        private int anchorArrows=-1, anchorFervor;
        public void RememberFieldResources()
        {
            anchorArrows=CurrentArrows;anchorFervor=Fervor.Points;
        }
        public bool IsHiddenBySmoke => IsAlive && Time.timeAsDouble < smokeUntil;
        private readonly HashSet<long> appliedAttacks = new HashSet<long>();
        private bool healChannelActive;
        private double healCompletesAt;
        private double enchantEndsAt;
        private double phoenixVowEndsAt;
        private bool deathMovementLock;
        private string lastCheckpointId;
        private Vector3 respawnPosition;

        public int MaxHp
        {
            get { EnsureInitialized(); return maxHp; }
            set
            {
                EnsureInitialized();
                bool wasFull = currentHp == maxHp;
                maxHp = Mathf.Max(1, value);
                currentHp = wasFull ? maxHp : Mathf.Min(currentHp, maxHp);
            }
        }

        public int CurrentHp { get { EnsureInitialized(); return currentHp; } }
        public int CurrentArrows { get { EnsureInitialized(); return currentArrows; } }
        public int MaxArrows { get { EnsureInitialized(); return rules.maxArrows > 0 ? rules.maxArrows : 12; } }
        public bool IsIgniting => igniteMovementLock;
        public bool IsAlive => CurrentHp > 0;
        public int Gold { get; set; }
        public string EquippedMeleeWeaponId { get => equippedMeleeWeaponId; set => equippedMeleeWeaponId = value; }
        public int MeleeUpgradeLevel { get => meleeUpgradeLevel; set => meleeUpgradeLevel = value; }
        public string EquippedRangedWeaponId { get => equippedRangedWeaponId; set => equippedRangedWeaponId = value; }
        public FervorGauge Fervor { get { EnsureInitialized(); return fervor; } }
        public float RelicMeleeDamageMultiplier => RunStateService.Active != null ? RunStateService.Active.ComputeRelicMeleeDamageMultiplier() : 1f;
        public float RelicFervorGainMultiplier => RunStateService.Active != null ? RunStateService.Active.ComputeRelicFervorGainMultiplier() : 1f;
        public float ActiveMeleeDamageMultiplier => (Fervor.IsEnchantActive ? enchant.meleeDamageMultiplier : 1f) * RelicMeleeDamageMultiplier;
        public float ActiveAttackSpeedMultiplier => Fervor.IsEnchantActive ? enchant.attackSpeedMultiplier : 1f;
        public bool IsHealChannelActive => healChannelActive;
        public string LastCheckpointId => lastCheckpointId;
        public Vector3 RespawnPosition { get { EnsureInitialized(); return respawnPosition; } }

        public event Action<int, int> OnArrowsChanged;
        public event Action OnOutOfArrows;
        public event Action<Vector3, bool, DamagePayload, float, float> OnLinebreakerTriggered;

        private void Awake()
        {
            EnsureInitialized();
            if (Application.isPlaying)
                CombatEventBus.RaiseHeroReady(gameObject);
        }

        private void OnEnable()
        {
            CombatEventBus.OnEnemyKilled += OnEnemyKilledForRelics;
        }

        private void Start()
        {
            SyncFromActiveRun();
        }

        public void SyncFromActiveRun()
        {
            RunStateService run = RunStateService.Active;
            if (run?.State == null)
                return;
            EnsureInitialized();
            Gold = Mathf.Max(0, run.State.gold);
            if (!string.IsNullOrEmpty(run.State.equippedMeleeWeaponId))
                EquippedMeleeWeaponId = run.State.equippedMeleeWeaponId;
            if (!string.IsNullOrEmpty(run.State.equippedRangedWeaponId))
                EquippedRangedWeaponId = run.State.equippedRangedWeaponId;
            MeleeUpgradeLevel = run.GetWeaponUpgradeLevel(EquippedMeleeWeaponId);
        }

        public bool TryUseActiveItemSlot(int slotIndex)
        {
            EnsureInitialized();
            if (!IsAlive)
                return false;
            RunStateService run = RunStateService.Active;
            if (run?.State?.activeItems == null || slotIndex < 0 || slotIndex >= run.State.activeItems.Length)
                return false;

            ActiveItemSlotState slot = run.State.activeItems[slotIndex];
            if (slot == null || string.IsNullOrEmpty(slot.itemId))
                return false;
            if (slot.charges <= 0)
            {
                CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.item_empty"));
                return false;
            }

            ActiveItemData item = run.GetActiveItemData(slot.itemId);
            if (item == null)
                return false;

            if (data.Trial != null && item.effectType == "GrantFervorSegments" && Fervor.IsEnchantActive)
                return false;
            slot.charges--;
            switch (item.effectType)
            {
                case "InstantHealPct":
                    int healAmt = Mathf.Max(1, Mathf.RoundToInt(MaxHp * Mathf.Clamp01(item.effectValue)));
                    RestoreHealth(healAmt);
                    break;
                case "GrantFervorSegments":
                    Fervor.AddPoints(Mathf.RoundToInt(item.effectValue) * Fervor.PointsPerSegment, bypassEnchantBlock: true);
                    WaterShockwaveBus.RaiseHeavyImpact(0.22f, FacingDirection);
                    break;
                case "BriefInvulnAndSmoke":
                    if (data.Trial != null)
                        smokeUntil = Time.timeAsDouble + item.effectValue;
                    invulnerableUntil = Math.Max(invulnerableUntil, Time.timeAsDouble + Math.Max(0.5f, item.effectValue));
                    WaterShockwaveBus.RaiseHeavyImpact(0.28f, FacingDirection);
                    break;
                case "ThrowFireBomb":
                    Vector3 origin = transform.position + new Vector3(FacingDirection.x * 2.8f, 0.8f, 0f);
                    var bombPayload = new DamagePayload(data.Trial != null ? data.Trial.bomb[Mathf.Clamp(run.State.eraOrder - 1, 0, 3)] :
                        Mathf.Max(10, Mathf.RoundToInt(item.effectValue)), 60,
                        FacingDirection, 5.5f, true, 0, 5, gameObject, true);
                    SweepFireBombEnemies(origin, 3.6f, bombPayload);
                    WaterShockwaveBus.EmitShockwave(origin.x, 4.2f, 0.9f);
                    WaterShockwaveBus.RaiseHeavyImpact(0.45f, FacingDirection);
                    break;
            }

            string itemName = LocalizationService.Get($"item.{item.id}.name", item.nameZh);
            CombatEventBus.RaiseToast(LocalizationService.Format("hud.toast.item_used", itemName));
            return true;
        }

        private void SweepFireBombEnemies(Vector2 center, float radius, in DamagePayload payload)
        {
            if (!enemyFilterInitialized)
            {
                enemyFilter = new ContactFilter2D { useTriggers = true };
                enemyFilter.SetLayerMask(LayerMask.GetMask("Enemy"));
                enemyFilterInitialized = true;
            }
            sweptTargets.Clear();
            int count = Physics2D.OverlapCircle(center, radius, enemyFilter, sweepHits);
            for (int i = 0; i < count; i++)
            {
                if (!sweepHits[i]) continue;
                IDamageable target = sweepHits[i].GetComponentInParent<IDamageable>();
                if (target is not Component comp || !comp || !target.IsAlive || !sweptTargets.Add(comp.GetInstanceID()))
                    continue;
                DamageResult res = target.ApplyDamage(payload);
                CombatEventBus.RaisePlayerImpact(comp.transform.position, payload.Direction, res, true);
            }
        }

        private void OnEnemyKilledForRelics(string enemyId, bool isElite, int goldReward)
        {
            if (!IsAlive)
                return;
            RunStateService run = RunStateService.Active;
            if (!GameDataLoader.BalancePreview && run != null && run.HasRelic("relic_ash_medallion"))
                RestoreHealth(1);
        }

        private void EnsureInitialized()
        {
            if (fervor != null)
                return;

            data = GameDataLoader.LoadAll();
            rules = data.Stages.heroCombatRules;
            heal = data.GetFervorSkill("skill_zhishang");
            rangedShot = data.GetFervorSkill("skill_ranged_shot");
            enchant = data.GetFervorSkill("skill_cuihuo");
            linebreaker = data.GetFervorSkill("skill_duanzhen");
            edict = data.GetFervorSkill("skill_zhanyu");
            animator = GetComponent<HeroAnimatorDriver>();
            movement = GetComponent<HeroMovementController>();
            combat = GetComponent<HeroCombatController>();
            body = GetComponent<Rigidbody2D>();
            respawnPosition = transform.position;
            if (maxHp <= 0 || GameDataLoader.BalancePreview)
                maxHp = rules.maxHp;
            currentHp = maxHp;
            currentArrows = rules.maxArrows > 0 ? rules.maxArrows : 12;
            fervor = new FervorGauge(data.FervorSkills.fervorSystem);
            SetEnchantActive(false);
        }

        private void Update()
        {
            if(EpochOfWar.Core.CampaignShell.Paused)return;
            HeroCombatTime.Tick();
            TickUnscaled(Time.unscaledTimeAsDouble);

            double now = Time.timeAsDouble;
            if (Fervor.IsEnchantActive && now >= enchantEndsAt)
                SetEnchantActive(false);

            if (healChannelActive && now >= healCompletesAt)
                CompleteHeal();
        }

        private void TickUnscaled(double now)
        {
            if (igniteMovementLock && now >= igniteEndsAt)
                EndIgnite();
            if (!IsAlive && now >= deathRespawnAt)
                RespawnAtLastCheckpoint();
        }

        public bool TryConsumeArrow()
        {
            if (!IsAlive)
                return false;
            if (currentArrows == 0)
            {
                OnOutOfArrows?.Invoke();
                return false;
            }
            SetArrows(currentArrows - 1);
            return true;
        }

        public void RefillArrows(int amount = int.MaxValue) =>
            SetArrows(CurrentArrows + Mathf.Clamp(amount, 0, MaxArrows - CurrentArrows));

        private void SetArrows(int amount)
        {
            if (amount == currentArrows)
                return;
            currentArrows = amount;
            OnArrowsChanged?.Invoke(currentArrows, MaxArrows);
        }

        public void BeginIgnite(Vector3 position)
        {
            EnsureInitialized();
            if (combat || TryGetComponent(out combat))
                combat.InterruptAttack();
            if (movement || TryGetComponent(out movement))
            {
                movement.Face(position.x >= transform.position.x);
                movement.MovementLocked = true;
                var velocity = movement.Body.velocity;
                movement.Body.velocity = new Vector2(0f, velocity.y);
            }
            igniteMovementLock = true;
            igniteEndsAt = Time.unscaledTimeAsDouble + 0.75d;
            if (animator || TryGetComponent(out animator))
            {
                animator.SetFacingRight(position.x >= transform.position.x);
                animator.PlayClip(HeroAnimClip.Ignite, false);
            }
        }

        private void EndIgnite()
        {
            if (!igniteMovementLock)
                return;
            igniteMovementLock = false;
            if (movement)
                movement.MovementLocked = false;
            if (animator && animator.CurrentClip == HeroAnimClip.Ignite)
                animator.PlayClip(HeroAnimClip.Idle, true);
        }

        private void OnDisable()
        {
            CombatEventBus.OnEnemyKilled -= OnEnemyKilledForRelics;
            EndIgnite();
            healChannelActive = false;
            if (fervor != null)
                SetEnchantActive(false);
            HeroCombatTime.Release(this);
        }

        public DamageResult ApplyDamage(in DamagePayload payload)
        {
            if (!IsAlive || payload.Amount <= 0)
                return default;

            bool preview = GameDataLoader.BalancePreview;
            if (preview && payload.AttackId != 0 && !appliedAttacks.Add(payload.AttackId))
                return default;
            if (Time.timeAsDouble < invulnerableUntil)
                return default;

            // Numbered strikes are consumed above, including during enchantment.
            // Unnumbered terrain ticks and falls cannot be farmed for fervor.
            if (preview && payload.AttackId != 0 && !payload.IsPlayerAttack &&
                (combat || TryGetComponent(out combat)) && combat.InDodgeWindow)
            {
                Fervor.AddPerfectDodgeFervor();
                return default;
            }

            bool protectedByVow = Time.timeAsDouble < phoenixVowEndsAt;
            if (!preview && protectedByVow)
            {
                phoenixVowEndsAt = 0d;
                invulnerableUntil = Time.timeAsDouble + rules.invulnerabilitySeconds;
                if (animator || TryGetComponent(out animator))
                    animator.TriggerHitFlash(rules.hitFlashSeconds);
                return default;
            }

            int reduction = preview && protectedByVow ? rules.previewVowReductionPercent : 0;
            int damage = Mathf.Min(currentHp, DamageRules.ResolveDamage(payload.Amount, reduction));
            currentHp -= damage;
            invulnerableUntil = Time.timeAsDouble + rules.invulnerabilitySeconds;
            if (healChannelActive && heal.interruptibleByHit)
                healChannelActive = false;

            bool grounded = (movement || TryGetComponent(out movement)) && movement.IsGrounded;
            if ((body || TryGetComponent(out body)) && currentHp > 0)
            {
                float impulse = grounded ? payload.KnockbackImpulse : Mathf.Max(payload.KnockbackImpulse, 1.8f);
                if (impulse > 0f)
                    body.AddForce(payload.Direction.normalized * impulse, ForceMode2D.Impulse);
            }
            if (animator || TryGetComponent(out animator))
                animator.TriggerHitFlash(rules.hitFlashSeconds);

            bool killed = currentHp == 0;
            if (killed)
                EnterDeathState(scheduleRespawn: true);
            else if (grounded && animator &&
                (animator.CurrentClip == HeroAnimClip.Idle || animator.CurrentClip == HeroAnimClip.Run))
            {
                animator.PlayClip(HeroAnimClip.Hurt, false);
            }
            if (Application.isPlaying)
            {
                HeroCombatTime.HitstopFrames(this, 3);
                WaterShockwaveBus.RaiseHeavyImpact(0.36f, payload.Direction);
            }
            CombatEventBus.RaiseHeroHurt(payload.Direction, damage);

            Fervor.AddHurtFervor();
            CombatEventBus.RaiseHeroDamaged(currentHp, maxHp);
            if (killed)
                CombatEventBus.RaiseHeroDied();
            return new DamageResult(true, false, false, false, killed, damage);
        }

        public void ResolveBowImpact(Vector3 point, Vector2 direction, DamageResult result, WeaponData weapon)
        {
            CombatEventBus.RaiseProjectileImpact(point, direction, result);
            if (result.BlockedByShield)
            {
                HeroCombatTime.HitstopFrames(this, 2);
                return;
            }
            if (!result.Applied)
                return;

            Fervor.AddPoints(weapon.fervorGainPerHit);
            int weaponHitstop = weapon.hitstopFrames is { Length: > 0 } ? weapon.hitstopFrames[0] : 0;
            HeroCombatTime.HitstopFrames(this, Mathf.Max(4, weaponHitstop));
            WaterShockwaveBus.RaiseHeavyImpact(rules.meleeHitCameraShake, direction);
        }

        public bool TryCastHeal()
        {
            if (!IsAlive || healChannelActive || !Fervor.TrySpendSegments(heal.segmentCost))
                return false;

            healChannelActive = true;
            healCompletesAt = Time.timeAsDouble + heal.castTimeSec;
            CombatEventBus.RaiseFervorSkillCast(heal.id, heal.segmentCost);
            if (heal.castTimeSec <= 0f && healChannelActive)
                CompleteHeal();
            return true;
        }

        private void CompleteHeal()
        {
            healChannelActive = false;
            int healing = Mathf.Max(1, Mathf.RoundToInt(maxHp * heal.healPercentMaxHp));
            RestoreHealth(healing);
            RunStateService run = RunStateService.Active;
            if (run != null && run.HasRelic("relic_phoenix_vow"))
                phoenixVowEndsAt = Time.timeAsDouble + (run.GetRelicData("relic_phoenix_vow")?.statValue ?? 4f);
        }

        public int RangedDamage(WeaponData weapon, bool volley)
        {
            EnsureInitialized();
            var run = RunStateService.Active;
            int level = run?.GetWeaponUpgradeLevel(weapon.id) ?? 0;
            float scaled = weapon.baseDamage * (1 + level * data.Weapons.blacksmithRules.damageBonusPerLevelPct)
                * (run?.ComputeRelicRangedDamageMultiplier() ?? 1f);
            float configuredVolleyMultiplier = data.Eras?.campaignRules?.volleyDamageMultiplier ?? 0f;
            float volleyMultiplier = data.Trial != null
                ? data.Trial.volley
                : Mathf.Clamp(configuredVolleyMultiplier > 0f ? configuredVolleyMultiplier : 0.35f, 0.01f, 1f);
            return Mathf.Max(1, Mathf.FloorToInt(scaled * (volley ? volleyMultiplier : 1f) + 0.5f));
        }

        public bool TrySpendForRangedVolley(bool requireFervor)
        {
            if (!IsAlive)
                return false;

            int spent = (requireFervor || data.Trial != null) ? rangedShot.segmentCost : 0;
            if (!Fervor.TrySpendSegments(spent))
                return false;

            CombatEventBus.RaiseFervorSkillCast(rangedShot.id, spent);
            return true;
        }

        public bool TryCastWeaponEnchant()
        {
            if (!IsAlive || Fervor.IsEnchantActive || !Fervor.TrySpendSegments(enchant.segmentCost))
                return false;

            enchantEndsAt = Time.timeAsDouble + enchant.durationSec;
            SetEnchantActive(true);
            EmitSkillImpact(enchant, transform.position, FacingDirection);
            CombatEventBus.RaiseFervorSkillCast(enchant.id, enchant.segmentCost);
            return true;
        }

        private void SetEnchantActive(bool active)
        {
            fervor.SetEnchantActive(active);
            if (!weaponEnchantLight)
                return;

            weaponEnchantLight.enabled = active && enchant.addsWeaponPointLight;
            if (weaponEnchantLight.enabled && ColorUtility.TryParseHtmlString(enchant.pointLightColorHex, out Color tint))
                weaponEnchantLight.color = tint;
        }

        public bool TryCastLinebreaker()
        {
            if (!IsAlive || !TryCreateSkillPayload(linebreaker, out DamagePayload payload) ||
                !Fervor.TrySpendSegments(linebreaker.segmentCost))
                return false;

            Vector3 origin = transform.position;
            float travelUnits = linebreaker.shockwaveTravelPx / PixelsPerUnit;
            OnLinebreakerTriggered?.Invoke(origin, payload.Direction.x > 0f, payload, travelUnits,
                linebreaker.waterShockwaveStrength);
            EmitSkillImpact(linebreaker, origin, payload.Direction, travelUnits);
            CombatEventBus.RaiseFervorSkillCast(linebreaker.id, linebreaker.segmentCost);
            return true;
        }

        public bool TryCastAresEdict()
        {
            if (!IsAlive || !TryCreateSkillPayload(edict, out DamagePayload payload) ||
                !Fervor.TrySpendSegments(edict.segmentCost))
                return false;

            Vector3 origin = transform.position;
            SweepEnemies(origin, payload);
            HeroCombatTime.Slow(this, edict.timeSlowScale, edict.timeSlowDurationSec);
            EmitSkillImpact(edict, origin, payload.Direction, edict.sweepRangeUnits);
            CombatEventBus.RaiseFervorSkillCast(edict.id, edict.segmentCost);
            return true;
        }

        private Vector2 FacingDirection => !movement || movement.FacingRight ? Vector2.right : Vector2.left;

        private bool TryCreateSkillPayload(FervorSkillData skill, out DamagePayload payload)
        {
            var weapon = data.GetWeapon(EquippedMeleeWeaponId);
            if (weapon == null)
            {
                payload = default;
                return false;
            }

            int damage = WeaponUpgradeCalculator.ComputeScaledDamage(weapon, MeleeUpgradeLevel,
                data.Weapons.blacksmithRules);
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * skill.damageMultiplierOfMelee * ActiveMeleeDamageMultiplier));
            float raw = weapon.baseDamage * (1f + MeleeUpgradeLevel * data.Weapons.blacksmithRules.damageBonusPerLevelPct)
                * skill.damageMultiplierOfMelee * ActiveMeleeDamageMultiplier;
            if (data.Trial != null) damage = Mathf.Max(1, Mathf.FloorToInt(raw + 0.5f));
            payload = new DamagePayload(damage, weapon.poiseBreak, FacingDirection, rules.meleeKnockbackImpulse,
                skill.forceGuardBreak, 0, skill.hitstopFrames, gameObject, true, rawSkill: raw,
                bossFraction: data.Trial == null ? 0 : skill == edict ? data.Trial.edict : data.Trial.breaker);
            return true;
        }

        private void SweepEnemies(Vector2 origin, in DamagePayload payload)
        {
            if (!enemyFilterInitialized)
            {
                enemyFilter = new ContactFilter2D { useTriggers = true };
                enemyFilter.SetLayerMask(LayerMask.GetMask("Enemy"));
                enemyFilterInitialized = true;
            }

            sweptTargets.Clear();
            float range = edict.sweepRangeUnits;
            Vector2 size = new Vector2(range * 2f, edict.sweepHeightPx / PixelsPerUnit);
            int count = Physics2D.OverlapBox(origin, size, 0f, enemyFilter, sweepHits);
            for (int i = 0; i < count; i++)
            {
                if (!sweepHits[i])
                    continue;
                IDamageable damageable = sweepHits[i].GetComponentInParent<IDamageable>();
                if (damageable is not Component target || !target || !damageable.IsAlive)
                    continue;

                float offsetX = target.transform.position.x - origin.x;
                if (Mathf.Abs(offsetX) > range || !sweptTargets.Add(target.GetInstanceID()))
                    continue;

                Vector2 direction = offsetX < 0f ? Vector2.left : Vector2.right;
                var directedPayload = new DamagePayload(payload.Amount, payload.PoiseDamage, direction,
                    payload.KnockbackImpulse, payload.GuardBreak, payload.FervorGainOnHit, payload.HitstopFrames,
                    payload.Source, payload.IsPlayerAttack, payload.AttackId, payload.RawSkill, payload.BossFraction);
                damageable.ApplyDamage(directedPayload);
            }
        }

        private void EmitSkillImpact(FervorSkillData skill, Vector3 origin, Vector2 direction, float radius = 0f)
        {
            HeroCombatTime.HitstopFrames(this, skill.hitstopFrames);
            if (radius > 0f)
                WaterShockwaveBus.EmitShockwave(origin.x, radius, skill.waterShockwaveStrength);
            else
                WaterShockwaveBus.EmitShockwave(origin.x, strength: skill.waterShockwaveStrength);
            WaterShockwaveBus.RaiseHeavyImpact(skill.cameraShake, direction);
        }

        public static int AwardTrialKill(Component enemy, string id, bool elite, in DamagePayload hit, int reward)
        {
            var run = RunStateService.Active;
            if (run?.State == null || run.Data.Trial == null) return reward;
            string spawn = enemy.gameObject.scene.name + "/" + id + "/";
            for (var tr = enemy.transform; tr != null; tr = tr.parent)
                spawn += tr.GetSiblingIndex() + ".";
            if (!run.ClaimSpawn(spawn)) return 0;
            int gold = run.Data.GetEnemy(id)?.goldFirstClear ?? reward;
            if(run.FieldActive && enemy.gameObject.scene.name==run.State.fieldScene)
            {
                run.State.fieldEscrow+=gold;
                if(elite)run.State.fieldEliteDown=true;
                run.Save();
            }
            var hero = hit.IsPlayerAttack && hit.Source ? hit.Source.GetComponentInParent<HeroVitalsAndFervor>() : null;
            if (hero && hero.IsAlive && !elite && run.HasRelic("relic_ash_medallion"))
            {
                int actual = run.ClaimMedallionHeal(hero.MaxHp - hero.CurrentHp);
                if (actual > 0) hero.RestoreHealth(actual);
            }
            return gold;
        }

        public void HealToFull() => RestoreHealth(MaxHp);

        public void GrantInvulnerability(float seconds)
        {
            if (seconds <= 0f)
                return;
            EnsureInitialized();
            invulnerableUntil = Math.Max(invulnerableUntil, Time.timeAsDouble + seconds);
        }

        public void SetVictorySafeState()
        {
            EnsureInitialized();
            invulnerableUntil = double.PositiveInfinity;
            if (combat || TryGetComponent(out combat))
                combat.InterruptAttack();
            if (movement || TryGetComponent(out movement))
            {
                movement.MovementLocked = true;
                if (movement.Body)
                    movement.Body.velocity = new Vector2(0f, movement.Body.velocity.y);
            }
        }

        public void RestoreHealth(int amount)
        {
            if (!IsAlive)
                return;

            int previousHp = currentHp;
            currentHp += Mathf.Min(maxHp - currentHp, amount);
            if (currentHp != previousHp)
            {
                CombatEventBus.RaiseHeroHealed(currentHp, maxHp);
                CombatEventBus.RaiseHealAmount(currentHp - previousHp, transform.position + Vector3.up * 2.7f);
            }
        }

        public void SetRespawnAnchor(string checkpointId, Vector3 position)
        {
            EnsureInitialized();
            lastCheckpointId = checkpointId;
            respawnPosition = position;
        }

        public void RespawnAtLastCheckpoint()
        {
            EnsureInitialized();
            currentHp = maxHp;
            ResetAtAnchor();
            if (movement || TryGetComponent(out movement))
                movement.MovementLocked = false;
            invulnerableUntil = Time.timeAsDouble +
                (rules.respawnInvulnerabilitySeconds > 0f ? rules.respawnInvulnerabilitySeconds : 1f);
            if (currentArrows < Mathf.Min(3, MaxArrows))
                RefillArrows(3 - currentArrows);
            if(RunStateService.Active?.FieldActive==true)
            {
                currentArrows=anchorArrows<0?MaxArrows:anchorArrows;
                Fervor.SetPoints(anchorFervor);
                OnArrowsChanged?.Invoke(currentArrows,MaxArrows);
            }
            RunStateService.Active?.RestoreActiveItemChargesFromSnapshot();
            CombatEventBus.RaiseHeroRespawned(lastCheckpointId, respawnPosition);
        }

        public void RecoverFromFall(int amount) => RecoverFromFall(amount, respawnPosition);

        public void RecoverFromFall(int amount, Vector3 safePoint)
        {
            if (!IsAlive || amount <= 0 || Time.timeScale <= 0f) return;
            currentHp = Mathf.Max(0, currentHp - amount);
            CombatEventBus.RaiseHeroDamaged(currentHp, maxHp);
            if (!IsAlive)
            {
                EnterDeathState(true);
                CombatEventBus.RaiseHeroDied();
                return;
            }
            if (body || TryGetComponent(out body))
            {
                body.position = safePoint;
                body.velocity = Vector2.zero;
            }
            transform.position = safePoint;
            if (movement) movement.ResetAfterTeleport();
        }

        public void KillImmediate()
        {
            if (IsAlive)
            {
                currentHp = 0;
                EnterDeathState();
                CombatEventBus.RaiseHeroDied();
            }

            RespawnAtLastCheckpoint();
        }

        private void EnterDeathState(bool scheduleRespawn = false)
        {
            EndIgnite();
            healChannelActive = false;
            SetEnchantActive(false);
            deathRespawnAt = scheduleRespawn
                ? Time.unscaledTimeAsDouble + (rules.deathRespawnDelaySeconds > 0f ? rules.deathRespawnDelaySeconds : 1.15f)
                : double.PositiveInfinity;
            if ((movement || TryGetComponent(out movement)) && !deathMovementLock)
            {
                movement.MovementLocked = true;
                deathMovementLock = true;
            }

            if (combat || TryGetComponent(out combat))
                combat.ResetCombatState();
            if (animator || TryGetComponent(out animator))
                animator.PlayClip(HeroAnimClip.Death, false);
            if (body || TryGetComponent(out body))
                body.velocity = Vector2.zero;
        }

        private void ResetAtAnchor()
        {
            EndIgnite();
            deathRespawnAt = double.PositiveInfinity;
            healChannelActive = false;
            SetEnchantActive(false);
            HeroCombatTime.Release(this);
            appliedAttacks.Clear();
            smokeUntil = 0d;
            if (GameDataLoader.BalancePreview) phoenixVowEndsAt = 0d;
            invulnerableUntil = 0d;
            if (combat || TryGetComponent(out combat))
                combat.ResetCombatState();
            else if (animator)
                animator.PlayClip(HeroAnimClip.Idle, true);

            if (body || TryGetComponent(out body))
            {
                body.position = respawnPosition;
                body.velocity = Vector2.zero;
                body.angularVelocity = 0f;
            }

            transform.position = respawnPosition;
            if (movement)
            {
                movement.ResetAfterTeleport();
                if (deathMovementLock)
                    movement.MovementLocked = false;
            }
            deathMovementLock = false;
        }

        public CheckpointSaveData ExportSaveData(string stageId, string[] litIds)
        {
            EnsureInitialized();
            return new CheckpointSaveData
            {
                stageId = stageId,
                lastCheckpointId = lastCheckpointId,
                respawnX = respawnPosition.x,
                respawnY = respawnPosition.y,
                litCheckpointIds = litIds == null ? Array.Empty<string>() : (string[])litIds.Clone(),
                heroHp = currentHp,
                heroMaxHp = maxHp,
                heroArrows = currentArrows,
                fervorPoints = fervor.Points,
                gold = Gold,
                meleeWeaponId = EquippedMeleeWeaponId,
                meleeUpgradeLevel = MeleeUpgradeLevel,
                rangedWeaponId = EquippedRangedWeaponId,
                savedAtUtc = DateTime.UtcNow.ToString("O")
            };
        }

        public void ApplySaveData(CheckpointSaveData save)
        {
            if (save == null)
                return;

            EnsureInitialized();
            if (save.heroMaxHp > 0)
            {
                maxHp = GameDataLoader.BalancePreview ? rules.maxHp : save.heroMaxHp;
                int hp = Mathf.Clamp(save.heroHp, 0, save.heroMaxHp);
                currentHp = hp == 0 ? 0 : Mathf.Max(1,
                    (int)(((long)hp * maxHp + save.heroMaxHp / 2) / save.heroMaxHp));
            }

            SetArrows(save.heroArrows < 0 ? MaxArrows : Mathf.Clamp(save.heroArrows, 0, MaxArrows));
            Gold = Mathf.Max(0, save.gold);
            if (!string.IsNullOrEmpty(save.meleeWeaponId))
                EquippedMeleeWeaponId = save.meleeWeaponId;
            MeleeUpgradeLevel = Mathf.Clamp(save.meleeUpgradeLevel, 0, data.Weapons.blacksmithRules.maxUpgradeLevel);
            if (!string.IsNullOrEmpty(save.rangedWeaponId))
                EquippedRangedWeaponId = save.rangedWeaponId;

            if (!string.IsNullOrEmpty(save.lastCheckpointId))
                SetRespawnAnchor(save.lastCheckpointId, new Vector3(save.respawnX, save.respawnY, respawnPosition.z));
            ResetAtAnchor();
            Fervor.SetPoints(save.fervorPoints);
            RememberFieldResources();
            if (!IsAlive)
                EnterDeathState();
        }
    }
}


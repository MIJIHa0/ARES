#nullable disable

using System;
using UnityEngine;

namespace EpochOfWar.Core
{
    public readonly struct DamagePayload
    {
        public readonly int Amount;
        public readonly long AttackId;
        public readonly float RawSkill, BossFraction;
        public int AgainstBoss(int hp)
        {
            if (BossFraction <= 0 || RawSkill <= 0) return Amount;
            float k = hp * BossFraction;
            return Mathf.Max(1, Mathf.FloorToInt(RawSkill * k / (RawSkill + k)));
        }
        public readonly int PoiseDamage;
        public readonly Vector2 Direction;
        public readonly float KnockbackImpulse;
        public readonly bool GuardBreak;
        public readonly int FervorGainOnHit;
        public readonly int HitstopFrames;
        public readonly GameObject Source;
        public readonly bool IsPlayerAttack;

        public DamagePayload(int amount, int poiseDamage, Vector2 direction, float knockbackImpulse,
            bool guardBreak, int fervorGainOnHit, int hitstopFrames, GameObject source, bool isPlayerAttack, long attackId = 0, float rawSkill = 0, float bossFraction = 0)
        {
            Amount = amount;
            PoiseDamage = poiseDamage;
            Direction = direction;
            KnockbackImpulse = knockbackImpulse;
            GuardBreak = guardBreak;
            FervorGainOnHit = fervorGainOnHit;
            HitstopFrames = hitstopFrames;
            Source = source;
            IsPlayerAttack = isPlayerAttack;
            AttackId = attackId;
            RawSkill = rawSkill;
            BossFraction = bossFraction;
        }
    }

    public readonly struct DamageResult
    {
        public readonly bool Applied;
        public readonly bool BlockedByShield;
        public readonly bool GuardBroken;
        public readonly bool Staggered;
        public readonly bool Killed;
        public readonly int DamageDealt;

        public DamageResult(bool applied, bool blockedByShield, bool guardBroken, bool staggered, bool killed,
            int damageDealt)
        {
            Applied = applied;
            BlockedByShield = blockedByShield;
            GuardBroken = guardBroken;
            Staggered = staggered;
            Killed = killed;
            DamageDealt = damageDealt;
        }
    }

    public interface INavalVolleyTarget : IDamageable
    {
        Bounds BodyBounds { get; }
    }

    public interface IShootableTarget
    {
        bool IsShootableActive { get; }
        bool OnShotByHeroArrow(Vector2 hitPoint, Vector2 arrowDirection, GameObject shooter);
    }

    public static class HeroArrowBallistics
    {
        public const float Gravity = 2.5f;
    }

    public interface IDamageable
    {
        int CurrentHp { get; }
        int MaxHp { get; }
        bool IsAlive { get; }
        DamageResult ApplyDamage(in DamagePayload payload);
    }

    public sealed class FervorGauge
    {
        private readonly int gainOnHurt;
        private readonly int gainOnPerfectDodge;
        private readonly int gainOnPerfectParry;
        private readonly bool disableGainDuringEnchant;

        public FervorGauge(FervorSystem settings)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            if (settings.pointsPerSegment <= 0 || settings.maxPoints <= 0 || settings.segments <= 0)
                throw new ArgumentOutOfRangeException(nameof(settings), "Fervor capacity and segment size must be positive.");

            MaxPoints = settings.maxPoints;
            PointsPerSegment = settings.pointsPerSegment;
            MaxSegments = settings.segments;
            gainOnHurt = settings.gainOnHurt;
            gainOnPerfectDodge = settings.gainOnPerfectDodge;
            gainOnPerfectParry = settings.gainOnPerfectParry;
            disableGainDuringEnchant = settings.disableGainDuringEnchant;
        }

        public int Points { get; private set; }
        public int MaxPoints { get; }
        public int PointsPerSegment { get; }
        public int MaxSegments { get; }
        public int AvailableSegments => Points / PointsPerSegment;
        public float Normalized => (float)Points / MaxPoints;
        public bool IsEnchantActive { get; private set; }

        public event Action<int, int> OnFervorChanged;

        public void AddPoints(int amount, bool bypassEnchantBlock = false)
        {
            if (amount > 0 && (bypassEnchantBlock || !IsEnchantActive || !disableGainDuringEnchant))
                SetPoints(Points + Math.Min(amount, MaxPoints - Points));
        }

        public void AddHurtFervor() => AddPoints(gainOnHurt);
        public void AddPerfectDodgeFervor() => AddPoints(gainOnPerfectDodge);
        public void AddPerfectParryFervor() => AddPoints(gainOnPerfectParry);

        public bool CanSpendSegments(int segments) => segments >= 0 && segments <= AvailableSegments;

        public bool TrySpendSegments(int segments)
        {
            if (!CanSpendSegments(segments))
                return false;

            SetPoints(Points - segments * PointsPerSegment);
            return true;
        }

        public void SetEnchantActive(bool active) => IsEnchantActive = active;

        public void SetPoints(int points)
        {
            int clamped = Math.Clamp(points, 0, MaxPoints);
            if (Points == clamped)
                return;

            Points = clamped;
            OnFervorChanged?.Invoke(Points, MaxPoints);
        }

        public void Reset()
        {
            SetEnchantActive(false);
            SetPoints(0);
        }
    }

    public static class WeaponUpgradeCalculator
    {
        public static int ComputeScaledDamage(WeaponData weapon, int upgradeLevel, BlacksmithRules rules,
            float multiplier = 1f)
        {
            int level = Mathf.Clamp(upgradeLevel, 0, rules.maxUpgradeLevel);
            float damage = weapon.baseDamage * (1f + level * rules.damageBonusPerLevelPct) * multiplier;
            return Mathf.Max(1, Mathf.RoundToInt(damage));
        }

        public static int GetNextUpgradeCost(int currentLevel, BlacksmithRules rules)
        {
            int level = Mathf.Max(0, currentLevel);
            var costs = rules.upgradeGoldCosts;
            return level < rules.maxUpgradeLevel && costs != null && level < costs.Length ? costs[level] : -1;
        }
    }

    public static class CombatEventBus
    {
        public static event Action<GameObject> OnHeroReady;
        public static event Action<GameObject, Vector3, float, WeaponData, Sprite[]> OnHeroArrowReleased;
        public static event Action<GameObject, Vector3, Vector2, WeaponData, Sprite[]> OnHeroAimedArrowReleased;
        public static event Action<Vector3, Vector2, DamageResult, bool> OnPlayerImpact;
        public static event Action<Vector2, int> OnHeroHurt;
        public static event Action<CombatSound> OnCombatSound;
        public static event Action<CombatSound, WeaponData> OnAttackSound;
        public static event Action<string> OnToast;
        public static event Action<Vector3, int> OnQuiverPickedUp;
        public static event Action OnCheckpointRested;
        public static event Action<int, Vector3> OnHealAmount;
        public static event Action<Vector3> OnBrazierIgnited;
        public static event Action<int, int> OnHeroDamaged;
        public static event Action<int, int> OnHeroHealed;
        public static event Action OnHeroDied;
        public static event Action<string, Vector3> OnHeroRespawned;
        public static event Action<string, int> OnFervorSkillCast;
        public static event Action<string, bool, int> OnEnemyKilled;
        public static event Action<string, Vector3> OnCheckpointLit;
        public static event Action<Vector3, float, DamagePayload> OnAlliedSiegeImpact;

        public static void RaiseHeroReady(GameObject hero) => OnHeroReady?.Invoke(hero);
        public static void RaiseHeroArrowReleased(GameObject hero, Vector3 origin, float sign, WeaponData weapon,
            Sprite[] frames) => OnHeroArrowReleased?.Invoke(hero, origin, sign, weapon, frames);

        public static void RaiseHeroAimedArrowReleased(GameObject hero, Vector3 origin, Vector2 direction,
            WeaponData weapon, Sprite[] frames) => OnHeroAimedArrowReleased?.Invoke(hero, origin, direction, weapon, frames);

        public static void RaisePlayerImpact(Vector3 position, Vector2 direction, DamageResult result, bool heavy) =>
            RaisePlayerImpact(position, direction, result, heavy, null);

        public static void RaisePlayerImpact(Vector3 position, Vector2 direction, DamageResult result, bool heavy,
            WeaponData weapon)
        {
            CombatSound sound = result.BlockedByShield ? CombatSound.ShieldClang :
                heavy ? CombatSound.HitHeavy : CombatSound.HitFlesh;
            RaiseImpact(position, direction, result, heavy, weapon, sound, showFeedback: true);
        }

        public static void RaiseProjectileImpact(Vector3 position, Vector2 direction, DamageResult result,
            bool showFeedback = true)
        {
            CombatSound sound = result.BlockedByShield ? CombatSound.ProjectileShield : CombatSound.ProjectileHit;
            RaiseImpact(position, direction, result, false, null, sound, showFeedback);
        }

        private static void RaiseImpact(Vector3 position, Vector2 direction, DamageResult result, bool heavy,
            WeaponData weapon, CombatSound sound, bool showFeedback)
        {
            if (!result.Applied && !result.BlockedByShield)
                return;

            if (showFeedback)
                OnPlayerImpact?.Invoke(position, direction, result, heavy);
            RaiseAttackSound(sound, weapon);
        }
        public static void RaiseHeroHurt(Vector2 direction, int amount) => OnHeroHurt?.Invoke(direction, amount);
        public static void RaiseCombatSound(CombatSound sound) => OnCombatSound?.Invoke(sound);
        public static void RaiseAttackSound(CombatSound sound, WeaponData weapon) => OnAttackSound?.Invoke(sound, weapon);
        public static void RaiseToast(string message) => OnToast?.Invoke(message);
        public static void RaiseQuiverPickedUp(Vector3 position, int arrows) => OnQuiverPickedUp?.Invoke(position, arrows);
        public static void RaiseCheckpointRested() => OnCheckpointRested?.Invoke();
        public static void RaiseHealAmount(int amount, Vector3 position) => OnHealAmount?.Invoke(amount, position);
        public static void RaiseBrazierIgnited(Vector3 position) => OnBrazierIgnited?.Invoke(position);

        public static void RaiseHeroDamaged(int remainingHp, int maxHp) => OnHeroDamaged?.Invoke(remainingHp, maxHp);
        public static void RaiseHeroHealed(int currentHp, int maxHp) => OnHeroHealed?.Invoke(currentHp, maxHp);
        public static void RaiseHeroDied() => OnHeroDied?.Invoke();
        public static void RaiseHeroRespawned(string checkpointId, Vector3 position) =>
            OnHeroRespawned?.Invoke(checkpointId, position);
        public static void RaiseFervorSkillCast(string skillId, int segmentsSpent) =>
            OnFervorSkillCast?.Invoke(skillId, segmentsSpent);
        public static void RaiseEnemyKilled(string enemyId, bool isElite, int goldReward) =>
            OnEnemyKilled?.Invoke(enemyId, isElite, goldReward);
        public static void RaiseCheckpointLit(string checkpointId, Vector3 position) =>
            OnCheckpointLit?.Invoke(checkpointId, position);
        public static void RaiseAlliedSiegeImpact(Vector3 position, float radius, in DamagePayload payload) =>
            OnAlliedSiegeImpact?.Invoke(position, radius, payload);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            OnHeroReady = null;
            OnHeroArrowReleased = null;
            OnHeroAimedArrowReleased = null;
            OnPlayerImpact = null;
            OnHeroHurt = null;
            OnCombatSound = null;
            OnAttackSound = null;
            OnToast = null;
            OnQuiverPickedUp = null;
            OnCheckpointRested = null;
            OnHealAmount = null;
            OnBrazierIgnited = null;
            OnHeroDamaged = null;
            OnHeroHealed = null;
            OnHeroDied = null;
            OnHeroRespawned = null;
            OnFervorSkillCast = null;
            OnEnemyKilled = null;
            OnCheckpointLit = null;
            OnAlliedSiegeImpact = null;
        }
    }
}

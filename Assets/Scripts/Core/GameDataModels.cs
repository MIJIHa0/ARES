#nullable disable

using System;

namespace EpochOfWar.Core
{
    [Serializable]
    public sealed class ErasDatabase
    {
        public int schemaVersion;
        public CampaignRules campaignRules;
        public EraData[] eras;
    }

    [Serializable]
    public sealed class CampaignRules
    {
        public int totalEras;
        public bool allowEndlessLoop;
        public int trackSpacesPerEra;
        public int[] weightedDieFaces;
        // Damage multiplier applied to each target hit by one scheduled support volley.
        public float volleyDamageMultiplier = 0.35f;
        public int warSmokeMax;
        public WarSmokeDeltaByNode warSmokeDeltaByNode;
        public NodeThresholdsPerEra nodeThresholdsPerEra;
        public PreferencePitySegment[] preferencePitySegments;
    }

    [Serializable]
    public sealed class WarSmokeDeltaByNode
    {
        public int Battle;
        public int Blacksmith;
        public int Merchant;
        public int EventDefault;
    }

    [Serializable]
    public sealed class NodeThresholdsPerEra
    {
        public NodeThreshold Battle;
        public NodeThreshold Blacksmith;
        public NodeThreshold Merchant;
        public NodeThreshold Event;
    }

    [Serializable]
    public sealed class NodeThreshold
    {
        public int min;
        public int max;
    }

    [Serializable]
    public sealed class PreferencePitySegment
    {
        public int startTile;
        public int endTile;
        public int guaranteedCount;
    }

    [Serializable]
    public sealed class EraData
    {
        public string id;
        public int order;
        public string nameZh;
        public string nameEn;
        public string heroOutfitId;
        public string bossStageId;
        public string bossId;
        public string[] commonStageIds;
        public string bottomBandType;
        public EraPalette palette;
        public MapLocationData[] mapLocations;
    }

    [Serializable]
    public sealed class EraPalette
    {
        public string skyTop;
        public string skyMid;
        public string skyHorizon;
        public string shadow;
        public string accentCrimson;
        public string metalMid;
    }

    [Serializable]
    public sealed class MapLocationData
    {
        public string id;
        public string nameZh;
        public string regionZh;
        public float mapX;
        public float mapY;
    }

    [Serializable]
    public sealed class WeaponsDatabase
    {
        public int schemaVersion;
        public BlacksmithRules blacksmithRules;
        public WeaponData[] weapons;
    }

    [Serializable]
    public sealed class BlacksmithRules
    {
        public int maxUpgradeLevel;
        public float damageBonusPerLevelPct;
        public int[] upgradeGoldCosts;
    }

    [Serializable]
    public sealed class WeaponData
    {
        public string id;
        public int eraOrder;
        public string slot;
        public string motionFamily;
        public string nameZh;
        public string nameEn;
        public string spriteId;
        public int baseDamage;
        public float[] comboMultipliers;
        public int poiseBreak;
        public int fervorGainPerHit;
        public int[] hitstopFrames;
        public int rangePx;
        public float forwardImpulse;
        public float attackSpeed;
        public int priceGold;
        public bool starter;
        public int fervorCost;
        public float cooldownSec;
        public int projectileSpeedPx;
        public int[] allowedAimAnglesDeg;
        public bool hasGunpowderSmoke;
        public float muzzleLightIntensity;
        public float recoilShakeIntensity;
    }

    [Serializable]
    public sealed class FervorSkillsDatabase
    {
        public int schemaVersion;
        public FervorSystem fervorSystem;
        public FervorSkillData[] skills;
    }

    [Serializable]
    public sealed class FervorSystem
    {
        public int segments;
        public int pointsPerSegment;
        public int maxPoints;
        public int gainOnHurt;
        public int gainOnPerfectDodge;
        public int gainOnPerfectParry;
        public bool disableGainDuringEnchant;
    }

    [Serializable]
    public sealed class FervorSkillData
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public int segmentCost;
        public int navalVolleyWaveCount = 3;
        public float navalVolleyWaveIntervalSec = 0.42f;
        public float castTimeSec;
        public bool interruptibleByHit;
        public float healPercentMaxHp;
        public int hitstopFrames;
        public float cameraShake;
        public float waterShockwaveStrength;
        public bool usesEquippedRangedWeapon;
        public float durationSec;
        public float meleeDamageMultiplier;
        public float attackSpeedMultiplier;
        public float rangedWindupMultiplier;
        public bool addsWeaponPointLight;
        public string pointLightColorHex;
        public float damageMultiplierOfMelee;
        public bool forceGuardBreak;
        public int shockwaveTravelPx;
        public float shockwaveSpeedUnitsPerSec;
        public int shockwaveHitHeightPx;
        public int shockwaveTrailSpacingPx;
        public float shockwaveTrailStrengthMultiplier;
        public float sweepRangeUnits;
        public int sweepHeightPx;
        public float skyDarkenDurationSec;
        public float timeSlowScale;
        public float timeSlowDurationSec;
    }

    [Serializable]
    public sealed class EnemiesDatabase
    {
        public int schemaVersion;
        public string balancePlaceholderNote;
        public EnemyCombatRules combatRules;
        public EnemyData[] enemies;
    }

    [Serializable]
    public sealed class EnemyCombatRules
    {
        public float patrolRadius;
        public float aggroRange;
        public float attackRange;
        public float heavyAttackRange;
        public float windupSeconds;
        public float recoverSeconds;
        public float staggerSeconds;
        public float guardRecoilSeconds;
        public float hurtRecoilSeconds;
        public float hitFlashSeconds;
        public float knockbackImpulse;
        public float preferredMinRange;
        public float rangedAttackRange;
        public float rangedCooldownSeconds = 2f;
        public float eliteGuardSeconds;
        public WarCryBuffRules warCryBuff;
        public EnemyMoveRules basicAttack;
        public EnemyMoveRules rangedShot;
        public EnemyMoveRules shieldBash;
        public EnemyMoveRules spearTripleThrust;
        public EnemyMoveRules overheadCleave;
        public EnemyMoveRules imperialSweep;
        public HostileProjectileRules hostileProjectile;
        public EnemyAnimationRules animation;
        public CannaeEnemyCombatRules cannae;
    }

    [Serializable]
    public sealed class CannaeEnemyCombatRules
    {
        public float shieldWallRange;
        public float cavalryLungeSpeedMultiplier;
        public float cavalryLungeSeconds;
        public float cavalryLungeCooldownSeconds;
        public float cavalryWindupMultiplier;
        public float skirmisherWindupMultiplier;
        public float skirmisherRecoverMultiplier;
        public float wardenVolleyDelaySeconds;
        public float wardenVolleyWidth;
        public float wardenVolleyHeight;
    }

    [Serializable]
    public sealed class WarCryBuffRules
    {
        public float cooldownSeconds;
        public float durationSeconds;
        public float radius;
        public float speedMultiplier;
        public int poiseBonus;
        public float preferredMinRange;
        public float preferredMaxRange;
    }

    [Serializable]
    public sealed class EnemyMoveRules
    {
        public float durationSeconds;
        public float[] contactSeconds;
        public float activeUntilSeconds;
        public float range;
        public float shockwaveRadius;
        public float shockwaveStrength;
        public float[] frameSeconds;
        public int[] contactFrames;
    }

    [Serializable]
    public sealed class HostileProjectileRules
    {
        public float speed;
        public float gravity;
        public float maxLifetimeSeconds;
        public float impactRadius;
        public float impactFlashSeconds;
        public float launchOffset = 0.65f;
        public float launchHeightOffset = 1.65f;
        public float minAimDistance;
        public float animationFps;
    }

    [Serializable]
    public sealed class EnemyAnimationRules
    {
        public float regularWalkCyclePixels;
        public float skirmisherWalkCyclePixels;
        public float eliteWalkCyclePixels;
        public float idleSeconds;
        public float spearmanIdleSeconds;
        public float skirmisherIdleSeconds;
        public float hurtVisualSeconds;
        public float blockVisualSeconds;
        public float deathSeconds;
        public float archerDeathSeconds;
        public float skirmisherDeathSeconds;
        public float eliteDeathSeconds;
    }

    [Serializable]
    public sealed class EnemyData
    {
        public string id;
        public int eraOrder;
        public string faction;
        public string role;
        public bool isElite;
        public string nameZh;
        public int maxHp;
        public int previewDamage;
        public int attackDamage;
        public int poise;
        public bool frontShielded;
        public int moveSpeedPx;
        public int goldFirstClear;
        public int trialGold;
        public string spriteId;
    }

    [Serializable]
    public sealed class BossesDatabase
    {
        public int schemaVersion;
        public string balancePlaceholderNote;
        public BossData[] bosses;
    }

    [Serializable]
    public sealed class BossData
    {
        public string id;
        public int eraOrder;
        public string historicalBattleZh;
        public string nameZh;
        public string titleZh;
        public string stageId;
        public bool lockedUntilDefeated;
        public bool triggersVictoryEnding;
        public int maxHp;
        public float phase2HpThresholdPct;
        public float phase3HpThresholdPct;
        public float finaleHpThresholdPct;
        public int previewDamage;
        public int attackDamage;
        public int hazardDamage;
        public int previewHazard;
        public int previewHeavy;
        public int previewSecondary;
        public int HeavyDamage => GameDataLoader.BalancePreview ? previewHeavy : attackDamage;
        public int SecondaryDamage => GameDataLoader.BalancePreview ? previewSecondary : attackDamage;
        public int goldReward;
        public BossPhaseData[] phases;
        public CannaeBossCombatRules cannae;
        public string spriteId;
        public string summonSpriteId;
    }

    [Serializable]
    public sealed class BossPhaseData
    {
        public int phase;
        public string[] moves;
        public string stageEvent;
        public float elephantChargeCameraShake;
    }

    [Serializable]
    public sealed class CannaeBossCombatRules
    {
        public float openingDelaySeconds;
        public float phaseRoarSeconds;
        public float phaseRoarShake;
        public float firstTierY;
        public float secondTierY;
        public CannaeHazardRules javelin;
        public CannaeHazardRules shockwave;
        public CannaeHazardRules cavalry;
        public CannaeHazardRules banner;
        public CannaeHazardRules towerArrow;
        public float towerShotIntervalSeconds;
        public float towerWindupSeconds;
        public CannaeBossMoveRules[] moves;
    }

    [Serializable]
    public sealed class CannaeHazardRules
    {
        public float speed;
        public float range;
        public float hitWidth;
        public float hitHeight;
    }

    [Serializable]
    public sealed class CannaeBossMoveRules
    {
        public string id;
        public float windupSeconds;
        public float repeatIntervalSeconds;
        public int repeatCount;
        public float recoverySeconds;
        public float range;
        public float speed;
        public float projectileSpeedMultiplier;
        public float hitWidth;
        public float hitHeight;
        public float shake;
    }

    [Serializable]
    public sealed class ItemsAndRelicsDatabase
    {
        public int schemaVersion;
        public int activeItemHudSlots;
        public int passiveRelicMaxSlots;
        public ActiveItemData[] activeItems;
        public PassiveRelicData[] passiveRelics;
    }

    [Serializable]
    public sealed class ActiveItemData
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public int maxCharges;
        public int priceGold;
        public string effectType;
        public float effectValue;
        public string descriptionZh;
    }

    [Serializable]
    public sealed class PassiveRelicData
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public int priceGold;
        public string hook;
        public string statKey;
        public float statValue;
        public string descriptionZh;
    }

    [Serializable]
    public sealed class EventsDatabase
    {
        public int schemaVersion;
        public EventData[] events;
    }

    [Serializable]
    public sealed class EventData
    {
        public string id;
        public int eraOrder;
        public string locationZh;
        public string titleZh;
        public string bodyZh;
        public EventChoiceData[] choices;
    }

    [Serializable]
    public sealed class EventChoiceData
    {
        public string id;
        public string labelZh;
        public int goldDelta;
        public string grantItemId;
        public int warSmokeDelta;
        public string triggerAmbushStageId;
        public int goldRewardBonus;
        public bool freeUpgradeMelee;
    }

    [Serializable]
    public sealed class StagesDatabase
    {
        public int schemaVersion;
        public HeroCombatRules heroCombatRules;
        public StageData[] stages;
    }

    [Serializable]
    public sealed class HeroCombatRules
    {
        public int previewMaxHp;
        public float previewInvulnerabilitySeconds;
        public float previewRespawnInvulnerabilitySeconds;
        public int previewVowReductionPercent;
        public float previewAreaIntervalSeconds;
        public int maxHp;
        public float invulnerabilitySeconds;
        public float hitFlashSeconds;
        public float meleeKnockbackImpulse;
        public float meleeHitCameraShake;
        public float inputBufferSeconds;
        public float dashLungeSeconds;
        public float deathRespawnDelaySeconds = 1.15f;
        public float respawnInvulnerabilitySeconds = 1f;
        public int maxArrows = 12;
        public float plungeWhiffHitstopSeconds;
    }

    [Serializable]
    public sealed class StageData
    {
        public string id;
        public int eraOrder;
        public string nameZh;
        public float lengthScreens;
        public float verticalSpanScreens;
        public bool cameraVerticalFollow;
        public bool bottomBandEnabled;
        public string bottomBandType;
        public float waterLineWorldY;
        public float killZoneWorldY;
        public int checkpointCount;
        public string stageEndEliteId;
        public string bossId;
        public string[] enemyPool;
        public StageVariantData[] variants;
    }

    [Serializable]
    public sealed class StageVariantData
    {
        public string id;
        public string nameZh;
        public string weather;
        public float shipBarrageIntervalSec;
        public float catapultIntervalSec;
        public float elephantWaveCooldownSec;
    }
}

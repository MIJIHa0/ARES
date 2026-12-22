#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EpochOfWar.Core
{
    [Serializable]
    public sealed class TrialWeapon
    {
        public string id;
        public int gain, baseDamage, reach;
    }

    [Serializable]
    public sealed class BalanceTrial
    {
        public float upgrade, heal, enchant, multiplier, cryCooldown, cryDuration, hornCooldown, volley, edict, breaker, salve, laurel, medallion, horn;
        public int maxArrows;
        public int[] bossHp, minTroopHp;
        public float troopScale, eliteScale;
        public int hurt, lateSmoke, forgeLimit, gainCap;
        public int[] forgeGold, bomb, healCaps, lateRewards, lateBossGold, rosterSizes;
        public int waveSize, fallDamage, heavyEnemy, fireline;
        public EnemyData[] era4Enemies;
        public TrialWeapon[] weapons;
    }

    public sealed class GameDataLoader
    {
        public ErasDatabase Eras { get; }
        public WeaponsDatabase Weapons { get; }
        public FervorSkillsDatabase FervorSkills { get; }
        public EnemiesDatabase Enemies { get; }
        public BossesDatabase Bosses { get; }
        public ItemsAndRelicsDatabase ItemsAndRelics { get; }
        public EventsDatabase Events { get; }
        public StagesDatabase Stages { get; }

        // The full campaign uses the tuned profile and keeps the player's regular save slot.
#if UNITY_EDITOR
        public const string PreviewKey = "EpochOfWar.BalancePreview";
        public static bool PreviewInTests { get; set; }
        public static bool BalancePreview => Application.isPlaying
            ? UnityEditor.SessionState.GetBool(PreviewKey, false) : PreviewInTests;
#elif ARES_BALANCE_TRIAL || ARES_FULL_CAMPAIGN
        public static bool BalancePreview => true;
#else
        public static bool BalancePreview => false;
#endif
        internal static bool UsesPreviewSave
        {
            get
            {
#if ARES_FULL_CAMPAIGN && !UNITY_EDITOR
                return false;
#else
                return BalancePreview;
#endif
            }
        }

        private readonly bool preview = BalancePreview;

        public BalanceTrial Trial { get; private set; }
        private void ApplyPreview()
        {
            var hero = Stages.heroCombatRules;
            if (hero.previewMaxHp <= 0 || hero.previewInvulnerabilitySeconds <= 0 ||
                hero.previewRespawnInvulnerabilitySeconds <= 0 || hero.previewAreaIntervalSeconds < 1 ||
                hero.previewVowReductionPercent < 0 || hero.previewVowReductionPercent > 100)
                throw new InvalidDataException("Invalid hero balance preview.");
            hero.maxHp = hero.previewMaxHp;
            if (Trial.maxArrows < 1 || Trial.bossHp?.Length != 4 || Trial.minTroopHp?.Length != 4 ||
                Trial.troopScale < 1 || Trial.eliteScale < 1 || Array.Exists(Trial.bossHp, hp => hp <= 0))
                throw new InvalidDataException("Invalid trial HP or ammunition.");
            hero.maxArrows = Trial.maxArrows;
            void TuneHealth(EnemyData enemy)
            {
                if (enemy.eraOrder < 2) return;
                float scale = enemy.isElite ? Trial.eliteScale : Trial.troopScale;
                enemy.maxHp = Mathf.Max(Trial.minTroopHp[enemy.eraOrder - 1], Mathf.RoundToInt(enemy.maxHp * scale));
            }
            // Keep campaign-only fighters in their existing trial roster. Both rosters
            // share the same baseline data and each fighter is scaled exactly once.
            var campaignIds = new HashSet<string>();
            for (int i = 0; i < Trial.era4Enemies.Length; i++)
            {
                string id = Trial.era4Enemies[i].id;
                var baseline = Find(Enemies.enemies, id, static enemy => enemy.id);
                if (baseline == null || !campaignIds.Add(id))
                    throw new InvalidDataException("Missing or duplicate campaign fighter " + id);
                Trial.era4Enemies[i] = baseline;
            }
            hero.invulnerabilitySeconds = hero.previewInvulnerabilitySeconds;
            hero.respawnInvulnerabilitySeconds = hero.previewRespawnInvulnerabilitySeconds;
            foreach (var enemy in Enemies.enemies)
            {
                if (enemy.attackDamage != 1 || enemy.previewDamage <= 0)
                    throw new InvalidDataException("Invalid damage for " + enemy.id);
                TuneHealth(enemy);
                enemy.attackDamage = enemy.previewDamage;
                enemy.goldFirstClear = enemy.trialGold;
            }
            Enemies.enemies = Array.FindAll(Enemies.enemies, enemy => !campaignIds.Contains(enemy.id));
            foreach (var boss in Bosses.bosses)
            {
                if (boss.attackDamage != 1 || boss.hazardDamage != 1 || boss.previewDamage <= 0 ||
                    boss.previewHazard <= 0 || boss.previewHeavy <= 0 || boss.previewSecondary <= 0)
                    throw new InvalidDataException("Invalid damage for " + boss.id);
                boss.maxHp = Trial.bossHp[boss.eraOrder - 1];
                boss.attackDamage = boss.previewDamage;
                boss.hazardDamage = boss.previewHazard;
            }
        }

        private GameDataLoader(Func<string, string> read)
        {
            Eras = Parse<ErasDatabase>(read("eras"));
            Weapons = Parse<WeaponsDatabase>(read("weapons"));
            FervorSkills = Parse<FervorSkillsDatabase>(read("fervor_skills"));
            Enemies = Parse<EnemiesDatabase>(read("enemies"));
            Bosses = Parse<BossesDatabase>(read("bosses"));
            ItemsAndRelics = Parse<ItemsAndRelicsDatabase>(read("items_and_relics"));
            Events = Parse<EventsDatabase>(read("events"));
            Stages = Parse<StagesDatabase>(read("stages_era1"));
            if (preview)
            {
                Trial = Parse<BalanceTrial>(read("balance_trial"));
                ApplyPreview();
                Weapons.blacksmithRules.damageBonusPerLevelPct = Trial.upgrade;
                foreach (var rule in Trial.weapons)
                {
                    var weapon = GetWeapon(rule.id);
                    weapon.baseDamage = rule.baseDamage;
                    weapon.rangePx = rule.reach;
                    weapon.fervorCost = 0;
                    weapon.fervorGainPerHit = rule.gain;
                }
                FervorSkills.fervorSystem.gainOnHurt = Trial.hurt;
                GetFervorSkill("skill_zhishang").healPercentMaxHp = Trial.heal;
                var enchant = GetFervorSkill("skill_cuihuo");
                enchant.durationSec = Trial.enchant;
                enchant.meleeDamageMultiplier = Trial.multiplier;
                Enemies.combatRules.warCryBuff.cooldownSeconds = Trial.cryCooldown;
                Enemies.combatRules.warCryBuff.durationSeconds = Trial.cryDuration;
                foreach (var item in ItemsAndRelics.activeItems)
                    if (item.id == "item_war_salve") item.effectValue = Trial.salve;
                foreach (var relic in ItemsAndRelics.passiveRelics)
                    switch (relic.id)
                    {
                        case "relic_iron_laurel": relic.statValue = Trial.laurel; break;
                        case "relic_ash_medallion": relic.statValue = Trial.medallion; break;
                        case "relic_powder_horn": relic.statValue = Trial.horn; break;
                    }
            }
        }

        public static GameDataLoader LoadAll()
        {
            return new GameDataLoader(static name =>
            {
                var asset = Resources.Load<TextAsset>("Data/" + name);
                return asset ? asset.text : null;
            });
        }

        public static GameDataLoader LoadFromDirectory(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory))
                throw new ArgumentException("A data directory is required.", nameof(dataDirectory));

            return new GameDataLoader(name =>
            {
                string path = Path.Combine(dataDirectory, name + ".json");
                return File.Exists(path) ? File.ReadAllText(path) : null;
            });
        }

        public EraData GetEra(string id) => Find(Eras?.eras, id, static era => era.id);
        public WeaponData GetWeapon(string id) => Find(Weapons?.weapons, id, static weapon => weapon.id);
        public FervorSkillData GetFervorSkill(string id) => Find(FervorSkills?.skills, id, static skill => skill.id);
        public EnemyData GetEnemy(string id) => Find(Enemies?.enemies, id, static enemy => enemy.id)
            ?? Find(Trial?.era4Enemies, id, static enemy => enemy.id);
        public BossData GetBoss(string id) => Find(Bosses?.bosses, id, static boss => boss.id);
        public StageData GetStage(string id) => Find(Stages?.stages, id, static stage => stage.id);

        public List<string> ValidateInvariants()
        {
            var violations = new List<string>();
            ValidateEntries(Eras?.eras, "eras", violations);
            ValidateEntries(Weapons?.weapons, "weapons", violations);
            ValidateEntries(FervorSkills?.skills, "skills", violations);
            ValidateEntries(Enemies?.enemies, "enemies", violations);
            ValidateEntries(Bosses?.bosses, "bosses", violations);
            ValidateEntries(ItemsAndRelics?.activeItems, "activeItems", violations);
            ValidateEntries(ItemsAndRelics?.passiveRelics, "passiveRelics", violations);
            ValidateEntries(Events?.events, "events", violations);
            ValidateEntries(Stages?.stages, "stages", violations);

            var campaignRules = Eras?.campaignRules;
            if (campaignRules == null)
            {
                violations.Add("Missing campaignRules.");
            }
            else
            {
                if (campaignRules.totalEras != 4)
                    violations.Add("campaignRules.totalEras must be 4.");
                if (campaignRules.allowEndlessLoop)
                    violations.Add("campaignRules.allowEndlessLoop must be false.");
                if (campaignRules.trackSpacesPerEra != 12)
                    violations.Add("campaignRules.trackSpacesPerEra must be 12.");
                if (campaignRules.warSmokeMax != 6)
                    violations.Add("campaignRules.warSmokeMax must be 6.");
            }

            if (Enemies?.enemies != null)
            {
                foreach (var enemy in Enemies.enemies)
                {
                    if (enemy != null && enemy.attackDamage != (preview ? enemy.previewDamage : 1))
                        violations.Add($"Enemy '{enemy.id}' attackDamage does not match the active damage profile.");
                }
            }

            if (Bosses?.bosses != null)
            {
                foreach (var boss in Bosses.bosses)
                {
                    if (boss == null)
                        continue;

                    if (boss.attackDamage != (preview ? boss.previewDamage : 1))
                        violations.Add($"Boss '{boss.id}' attackDamage does not match the active damage profile.");
                    if (boss.hazardDamage != (preview ? boss.previewHazard : 1))
                        violations.Add($"Boss '{boss.id}' hazardDamage does not match the active damage profile.");
                }
            }

            return violations;
        }

        private static T Parse<T>(string json) where T : class
        {
            return string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<T>(json);
        }

        private static T Find<T>(T[] entries, string id, Func<T, string> getId) where T : class
        {
            if (entries == null || string.IsNullOrEmpty(id))
                return null;

            foreach (var entry in entries)
            {
                if (entry != null && string.Equals(getId(entry), id, StringComparison.Ordinal))
                    return entry;
            }

            return null;
        }

        private static void ValidateEntries<T>(T[] entries, string name, List<string> violations) where T : class
        {
            if (entries == null || entries.Length == 0)
            {
                violations.Add($"Missing or empty {name}.");
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i] == null)
                    violations.Add($"Missing {name}[{i}].");
            }
        }
    }
}

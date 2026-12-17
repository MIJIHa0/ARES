using System.Collections.Generic;
using UnityEngine;

namespace EpochOfWar.Core
{
    public enum CombatSound
    {
        SwingLight, SwingHeavy, HitFlesh, HitHeavy, ShieldClang, BowRelease, NavalHorn, HeroHurt, HeroDeath,
        BrazierIgnite, QuiverPickup, SkillHeal, SkillEnchant, SkillLinebreaker, SkillAresEdict,
        GaulWarCry, RopeSnap, DrawbridgeDrop, ElephantRoar, BoulderImpact,
        ProjectileHit, ProjectileShield, ProjectileTerrain, VolleyLaunch, JumpSlash, PlungeLand
    }

    public static class ProceduralCombatAudio
    {
        private const int SampleRate = 22050;
        private static readonly Dictionary<CombatSound, AudioClip> Clips = new Dictionary<CombatSound, AudioClip>();
        private static readonly Dictionary<string, AudioClip> WeaponClips = new Dictionary<string, AudioClip>();
        private static AudioClip pendingRecordingSilence;

        public static AudioClip GetClip(CombatSound sound)
        {
            if (Clips.TryGetValue(sound, out AudioClip clip) && clip)
                return clip;

            string resourceName = sound switch
            {
                CombatSound.SwingLight => "sfx_swing_light",
                CombatSound.SwingHeavy => "sfx_swing_heavy",
                CombatSound.HitFlesh => "sfx_hit_flesh",
                CombatSound.HitHeavy => "sfx_hit_heavy",
                CombatSound.ShieldClang => "sfx_shield_clang",
                CombatSound.BowRelease => "sfx_bow_release",
                CombatSound.NavalHorn => "sfx_naval_horn",
                CombatSound.HeroHurt => "sfx_hero_hurt",
                CombatSound.HeroDeath => "sfx_hero_death",
                CombatSound.BrazierIgnite => "sfx_brazier_ignite",
                CombatSound.QuiverPickup => "sfx_quiver_pickup",
                CombatSound.SkillHeal => "sfx_skill_heal",
                CombatSound.SkillEnchant => "sfx_skill_enchant",
                CombatSound.SkillLinebreaker => "sfx_skill_linebreaker",
                CombatSound.SkillAresEdict => "sfx_skill_ares_edict",
                CombatSound.GaulWarCry => "sfx_gaul_warcry",
                CombatSound.RopeSnap => "sfx_rope_snap",
                CombatSound.DrawbridgeDrop => "sfx_drawbridge_drop",
                CombatSound.ElephantRoar => "sfx_elephant_roar",
                CombatSound.BoulderImpact => "sfx_boulder_impact",
                CombatSound.ProjectileHit => "sfx_projectile_hit",
                CombatSound.ProjectileShield => "sfx_projectile_shield",
                CombatSound.ProjectileTerrain => "sfx_projectile_terrain",
                CombatSound.VolleyLaunch => "sfx_volley_launch",
                CombatSound.JumpSlash => "sfx_jump_slash",
                CombatSound.PlungeLand => "sfx_plunge_land",
                _ => null
            };
            if (resourceName != null)
                clip = Resources.Load<AudioClip>("Audio/SFX/" + resourceName);
            if (!clip && sound is CombatSound.GaulWarCry or CombatSound.RopeSnap or CombatSound.DrawbridgeDrop
                or CombatSound.ElephantRoar or CombatSound.BoulderImpact)
            {
                // Retry the resource next time so recently installed recordings replace the silence.
                if (!pendingRecordingSilence)
                {
                    pendingRecordingSilence = AudioClip.Create("Pending combat recording", 1, 1, SampleRate, false);
                    pendingRecordingSilence.hideFlags = HideFlags.HideAndDontSave;
                }
                return pendingRecordingSilence;
            }
            if (!clip)
                clip = sound switch
                {
                    CombatSound.ProjectileHit => GetClip(CombatSound.HeroHurt),
                    CombatSound.ProjectileShield => GetClip(CombatSound.RopeSnap),
                    CombatSound.ProjectileTerrain => GetClip(CombatSound.QuiverPickup),
                    CombatSound.VolleyLaunch => GetClip(CombatSound.BowRelease),
                    CombatSound.JumpSlash => GetClip(CombatSound.SwingHeavy),
                    CombatSound.PlungeLand => GetClip(CombatSound.HitHeavy),
                    _ => CreateFallback(sound)
                };

            Clips[sound] = clip;
            return clip;
        }

        public static AudioClip GetWeaponClip(CombatSound sound, WeaponData weapon)
        {
            if (weapon == null)
                return GetClip(sound);

            string resourceName = sound switch
            {
                CombatSound.BowRelease => weapon.id switch
                {
                    "wep_e2_arbalest" => "sfx_crossbow_release",
                    "wep_e3_handcannon" or "wep_e4_blunderbuss" => "sfx_handcannon_shot",
                    _ when weapon.motionFamily == "Firearm" => "sfx_arquebus_shot",
                    _ => "sfx_hero_bow_release"
                },
                CombatSound.SwingLight or CombatSound.SwingHeavy => "sfx_swing_" + GetMeleeProfile(weapon),
                CombatSound.HitFlesh or CombatSound.HitHeavy => "sfx_hit_" + GetMeleeProfile(weapon),
                _ => null
            };
            if (resourceName == null)
                return GetClip(sound);

            if (WeaponClips.TryGetValue(resourceName, out AudioClip clip) && clip)
                return clip;

            clip = Resources.Load<AudioClip>("Audio/SFX/" + resourceName);
            if (!clip)
                return GetClip(sound);

            WeaponClips[resourceName] = clip;
            return clip;
        }

        private static string GetMeleeProfile(WeaponData weapon) => weapon.id switch
        {
            "wep_e1_bronze_axe" => "axe",
            "wep_e2_warhammer" => "warhammer",
            "wep_e3_zweihander" => "greatsword",
            _ when weapon.motionFamily == "Polearm" => "polearm",
            _ when weapon.motionFamily == "Heavy" => "greatsword",
            _ => "sword"
        };

        private static AudioClip CreateFallback(CombatSound sound)
        {
            // A softly filtered transient keeps the event audible while its recording is unavailable.
            (float length, float startHz, float endHz, float grit, float overtone) = sound switch
            {
                CombatSound.SwingLight => (0.13f, 480f, 160f, 0.85f, 1.4f),
                CombatSound.SwingHeavy => (0.20f, 285f, 62f, 0.82f, 1.5f),
                CombatSound.HitFlesh => (0.13f, 155f, 63f, 0.64f, 1.2f),
                CombatSound.HitHeavy => (0.24f, 105f, 38f, 0.72f, 1.2f),
                CombatSound.ShieldClang => (0.26f, 1160f, 990f, 0.26f, 2.41f),
                CombatSound.BowRelease => (0.16f, 530f, 108f, 0.41f, 2f),
                CombatSound.NavalHorn => (0.53f, 194f, 162f, 0.06f, 1.5f),
                CombatSound.HeroHurt => (0.24f, 265f, 102f, 0.46f, 1.33f),
                CombatSound.HeroDeath => (0.55f, 131f, 42f, 0.42f, 1.48f),
                CombatSound.BrazierIgnite => (0.42f, 82f, 280f, 0.75f, 1.5f),
                CombatSound.QuiverPickup => (0.25f, 420f, 760f, 0.26f, 1.5f),
                CombatSound.SkillHeal => (0.42f, 440f, 660f, 0.06f, 1.5f),
                CombatSound.SkillEnchant => (0.44f, 160f, 403f, 0.52f, 2f),
                CombatSound.SkillLinebreaker => (0.50f, 134f, 56f, 0.62f, 1.5f),
                _ => (0.78f, 79f, 32f, 0.67f, 1.5f)
            };

            var pcm = new float[Mathf.RoundToInt(SampleRate * length)];
            var random = new System.Random(191 + (int)sound);
            float phase = 0f;
            float noise = 0f;
            for (int i = 0; i < pcm.Length; i++)
            {
                float t = i / (float)pcm.Length;
                phase += 2f * Mathf.PI * Mathf.Lerp(startHz, endHz, t) / SampleRate;
                float envelope = Mathf.Min(1f, t * 60f) * (1f - t) * (1f - t);
                noise = Mathf.Lerp(noise, 2f * (float)random.NextDouble() - 1f, 0.38f);
                float tone = (Mathf.Sin(phase) + 0.42f * Mathf.Sin(phase * overtone)) / 1.42f;
                pcm[i] = Mathf.Lerp(tone, noise, grit) * envelope * 0.28f;
            }

            var clip = AudioClip.Create(sound.ToString(), pcm.Length, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(pcm, 0);
            return clip;
        }
    }
}

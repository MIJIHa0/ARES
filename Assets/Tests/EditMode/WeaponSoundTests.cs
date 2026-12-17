using System.Reflection;
using EpochOfWar.Core;
using EpochOfWar.Player;
using NUnit.Framework;
using UnityEngine;

namespace EpochOfWar.Tests.EditMode
{
    public sealed class WeaponSoundTests
    {
        [TestCase("wep_e1_gladius", "sword")]
        [TestCase("wep_e1_pilum", "polearm")]
        [TestCase("wep_e1_bronze_axe", "axe")]
        [TestCase("wep_e2_longsword", "sword")]
        [TestCase("wep_e2_halberd", "polearm")]
        [TestCase("wep_e2_warhammer", "warhammer")]
        [TestCase("wep_e3_kilij", "sword")]
        [TestCase("wep_e3_partisan", "polearm")]
        [TestCase("wep_e3_zweihander", "greatsword")]
        public void MeleeWeaponUsesItsSwingAndImpactRecordings(string weaponId, string profile)
        {
            WeaponData weapon = GetWeapon(weaponId);
            AssertRecording(CombatSound.SwingLight, weapon, "sfx_swing_" + profile);
            AssertRecording(CombatSound.SwingHeavy, weapon, "sfx_swing_" + profile);
            AssertRecording(CombatSound.HitFlesh, weapon, "sfx_hit_" + profile);
            AssertRecording(CombatSound.HitHeavy, weapon, "sfx_hit_" + profile);
        }

        [TestCase("wep_e1_recurve_bow", "sfx_hero_bow_release")]
        [TestCase("wep_e2_arbalest", "sfx_crossbow_release")]
        [TestCase("wep_e3_arquebus", "sfx_arquebus_shot")]
        [TestCase("wep_e3_handcannon", "sfx_handcannon_shot")]
        public void RangedWeaponUsesItsReleaseRecording(string weaponId, string recordingName) =>
            AssertRecording(CombatSound.BowRelease, GetWeapon(weaponId), recordingName);

        [TestCase(false)]
        [TestCase(true)]
        public void PlayerShotRaisesOneWeaponCueWhenReleased(bool aimed)
        {
            var actor = new GameObject("Test Ranged Weapon Audio");
            int soundCount = 0;
            void CaptureSound(CombatSound sound, WeaponData weapon)
            {
                soundCount++;
                Assert.That(sound, Is.EqualTo(CombatSound.BowRelease));
                Assert.That(weapon.id, Is.EqualTo("wep_e2_arbalest"));
                AssertRecording(sound, weapon, "sfx_crossbow_release");
            }

            CombatEventBus.OnAttackSound += CaptureSound;
            try
            {
                var vitals = actor.AddComponent<HeroVitalsAndFervor>();
                vitals.EquippedRangedWeaponId = "wep_e2_arbalest";
                var combat = actor.AddComponent<HeroCombatController>();
                var animator = actor.GetComponent<HeroAnimatorDriver>();
                animator.rangedShotFrames = new Sprite[12];
                Invoke(actor.GetComponent<HeroMovementController>(), "Awake");
                Invoke(combat, "Awake");
                if (aimed)
                {
                    Assert.That(combat.TriggerAimedBowShot(Vector2.right), Is.True);
                }
                else
                {
                    Assert.That(combat.TriggerBowShot(), Is.True);
                    Assert.That(soundCount, Is.Zero);
                    animator.PlayClip(HeroAnimClip.RangedShot, false, 7);
                }

                Invoke(combat, "Update");
                Assert.That(soundCount, Is.EqualTo(1));
            }
            finally
            {
                CombatEventBus.OnAttackSound -= CaptureSound;
                Object.DestroyImmediate(actor);
            }
        }

        [Test]
        public void BlockedAxeHitUsesTheGenericShieldClipOnce()
        {
            WeaponData axe = GetWeapon("wep_e1_bronze_axe");
            int soundCount = 0;
            void CaptureSound(CombatSound sound, WeaponData weapon)
            {
                soundCount++;
                Assert.That(weapon, Is.SameAs(axe));
                Assert.That(sound, Is.EqualTo(CombatSound.ShieldClang));
                Assert.That(ProceduralCombatAudio.GetWeaponClip(sound, weapon),
                    Is.SameAs(ProceduralCombatAudio.GetClip(CombatSound.ShieldClang)));
            }

            CombatEventBus.OnAttackSound += CaptureSound;
            try
            {
                var miss = new DamageResult(false, false, false, false, false, 0);
                CombatEventBus.RaisePlayerImpact(Vector3.zero, Vector2.right, miss, true, axe);
                Assert.That(soundCount, Is.Zero);

                var block = new DamageResult(false, true, false, false, false, 0);
                CombatEventBus.RaisePlayerImpact(Vector3.zero, Vector2.right, block, true, axe);
                Assert.That(soundCount, Is.EqualTo(1));
            }
            finally
            {
                CombatEventBus.OnAttackSound -= CaptureSound;
            }
        }

        [TestCase(CombatSound.ProjectileHit, "sfx_projectile_hit")]
        [TestCase(CombatSound.ProjectileShield, "sfx_projectile_shield")]
        [TestCase(CombatSound.ProjectileTerrain, "sfx_projectile_terrain")]
        [TestCase(CombatSound.VolleyLaunch, "sfx_volley_launch")]
        [TestCase(CombatSound.JumpSlash, "sfx_jump_slash")]
        [TestCase(CombatSound.PlungeLand, "sfx_plunge_land")]
        public void ProjectileAndPlungeCuesUseTheirDedicatedRecordings(CombatSound sound, string recordingName)
        {
            AudioClip clip = ProceduralCombatAudio.GetClip(sound);
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.name, Is.EqualTo(recordingName));
            Assert.That(clip.samples, Is.Positive);
        }

        [TestCase(false, true, CombatSound.ProjectileHit)]
        [TestCase(true, true, CombatSound.ProjectileShield)]
        [TestCase(false, false, CombatSound.ProjectileHit)]
        public void ProjectileImpactRaisesItsOwnCueAndKeepsExistingFeedback(bool shielded, bool showFeedback,
            CombatSound expected)
        {
            int audioEvents = 0;
            int feedbackEvents = 0;
            void CountSound(CombatSound sound, WeaponData weapon)
            {
                audioEvents++;
                Assert.That(sound, Is.EqualTo(expected));
                Assert.That(weapon, Is.Null);
            }
            void CountFeedback(Vector3 point, Vector2 direction, DamageResult result, bool heavy)
            {
                feedbackEvents++;
                Assert.That(result.BlockedByShield, Is.EqualTo(shielded));
                Assert.That(heavy, Is.False);
            }

            CombatEventBus.OnAttackSound += CountSound;
            CombatEventBus.OnPlayerImpact += CountFeedback;
            try
            {
                CombatEventBus.RaiseProjectileImpact(Vector3.zero, Vector2.right, default, showFeedback);
                Assert.That(audioEvents, Is.Zero);
                Assert.That(feedbackEvents, Is.Zero);

                var result = new DamageResult(!shielded, shielded, false, false, false, shielded ? 0 : 4);
                CombatEventBus.RaiseProjectileImpact(Vector3.zero, Vector2.right, result, showFeedback);
                Assert.That(audioEvents, Is.EqualTo(1));
                Assert.That(feedbackEvents, Is.EqualTo(showFeedback ? 1 : 0));
            }
            finally
            {
                CombatEventBus.OnAttackSound -= CountSound;
                CombatEventBus.OnPlayerImpact -= CountFeedback;
            }
        }

        private static WeaponData GetWeapon(string weaponId)
        {
            WeaponData weapon = GameDataLoader.LoadAll().GetWeapon(weaponId);
            Assert.That(weapon, Is.Not.Null, weaponId);
            return weapon;
        }

        private static void AssertRecording(CombatSound sound, WeaponData weapon, string recordingName)
        {
            AudioClip clip = ProceduralCombatAudio.GetWeaponClip(sound, weapon);
            Assert.That(clip, Is.Not.Null, weapon.id);
            Assert.That(clip.name, Is.EqualTo(recordingName), weapon.id);
            Assert.That(clip.samples, Is.GreaterThan(0), recordingName);
        }

        private static void Invoke(MonoBehaviour component, string methodName) =>
            component.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(component, null);
    }
}

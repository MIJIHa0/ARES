#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EpochOfWar.Player;
using UnityEditor;
using UnityEngine;

namespace EpochOfWar.Editor
{
    /// <summary>
    /// Wires all 15 Era 4 Napoleonic Hero HiRes32 sprite sheets into HeroAnimatorDriver
    /// and HeroWeaponMovesetLibrary so Era 4 scenes render 100% authentic Era 4 animations
    /// across all melee/ranged weapons and combat states with zero Byzantine flash.
    /// </summary>
    public static class Era4HeroWiringUtility
    {
        public const string HeroEra4HiResDir = "Assets/Art/Era4/Hero/HiRes32";

        public static void EnsureEra4HeroSheetsImported()
        {
            if (!Directory.Exists(HeroEra4HiResDir))
                return;

            foreach (string file in Directory.GetFiles(HeroEra4HiResDir, "*_NormalMap.png"))
                AssetDatabase.ImportAsset(file.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);

            foreach (string file in Directory.GetFiles(HeroEra4HiResDir, "*.png")
                         .Where(f => !f.EndsWith("_NormalMap.png", StringComparison.Ordinal)))
            {
                string assetPath = file.Replace('\\', '/');
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                PixelArtAssetPostprocessor.EnsureSheetSliced(assetPath);
                string normalPath = assetPath.Substring(0, assetPath.Length - 4) + "_NormalMap.png";
                if (File.Exists(normalPath))
                    PixelArtAssetPostprocessor.TryBindSecondaryNormalMap(assetPath, normalPath);
            }
        }

        public static void WireEra4HeroMovesets(GameObject heroGo)
        {
            if (!heroGo)
                return;

            EnsureEra4HeroSheetsImported();

            var library = heroGo.GetComponent<HeroWeaponMovesetLibrary>() ?? heroGo.AddComponent<HeroWeaponMovesetLibrary>();
            var driver = heroGo.GetComponent<HeroAnimatorDriver>();

            Sprite[] LoadHero(string file)
            {
                string path = $"{HeroEra4HiResDir}/{file}";
                PixelArtAssetPostprocessor.EnsureSheetSliced(path);
                Sprite[] frames = AssetDatabase.LoadAllAssetsAtPath(path)
                    .OfType<Sprite>()
                    .OrderBy(s => s.name, StringComparer.Ordinal)
                    .ToArray();
                if (frames.Length == 0)
                    Debug.LogWarning($"[Era4HeroWiringUtility] Missing or empty Era 4 Hero sheet: {path}");
                return frames;
            }

            Sprite[] saberIdle = LoadHero("CHAR_Hero_E4_Saber_Idle_12f_Sheet.png");
            Sprite[] saberRun = LoadHero("CHAR_Hero_E4_Saber_Run_12f_Sheet.png");
            Sprite[] saberJump = LoadHero("CHAR_Hero_E4_Saber_Jump_12f_Sheet.png");
            Sprite[] saberDash = LoadHero("CHAR_Hero_E4_Saber_DashAttack_12f_Sheet.png");
            Sprite[] saberJumpAtk = LoadHero("CHAR_Hero_E4_Saber_JumpAttack_12f_Sheet.png");
            Sprite[] saberCombo24 = LoadHero("CHAR_Hero_E4_Saber_Combo24_Sheet.png");
            Sprite[] saberAttack12 = LoadHero("CHAR_Hero_E4_Saber_Attack_12f_Sheet.png");
            Sprite[] bayonetThrust = LoadHero("CHAR_Hero_E4_Bayonet_Thrust_12f_Sheet.png");

            Sprite[] flintlockShot = LoadHero("CHAR_Hero_E4_Flintlock_Shot_12f_Sheet.png");
            Sprite[] blunderbussShot = LoadHero("CHAR_Hero_E4_Blunderbuss_Shot_12f_Sheet.png");
            Sprite[] firearmWalkAim = LoadHero("CHAR_Hero_E4_Firearm_WalkAim_12f_Sheet.png");

            Sprite[] hurt = LoadHero("CHAR_Hero_E4_Common_Hurt_12f_Sheet.png");
            Sprite[] death = LoadHero("CHAR_Hero_E4_Death_12f_Sheet.png");
            Sprite[] ignite = LoadHero("CHAR_Hero_E4_Common_Ignite_12f_Sheet.png");
            Sprite[] callVolley = LoadHero("CHAR_Hero_E4_Common_CallVolley_12f_Sheet.png");

            Sprite[] primaryCombo = saberCombo24.Length > 0 ? saberCombo24 : saberAttack12;
            Sprite[] bayonetCombo = bayonetThrust.Length > 0 ? bayonetThrust : primaryCombo;

            if (driver != null)
            {
                driver.pixelSnapVisual = true;
                if (saberIdle.Length > 0) driver.idleFrames = saberIdle;
                if (saberRun.Length > 0) driver.runFrames = saberRun;
                if (saberJump.Length > 0) driver.jumpFrames = saberJump;
                if (saberDash.Length > 0) driver.dashAttackFrames = saberDash;
                if (saberJumpAtk.Length > 0) driver.jumpAttackFrames = saberJumpAtk;
                if (primaryCombo.Length > 0) driver.combo30Frames = primaryCombo;
                if (flintlockShot.Length > 0) driver.rangedShotFrames = flintlockShot;
                if (firearmWalkAim.Length > 0) driver.bowWalkAimFrames = firearmWalkAim;
                if (hurt.Length > 0) driver.hurtFrames = hurt;
                if (death.Length > 0) driver.deathFrames = death;
                if (ignite.Length > 0) driver.igniteFrames = ignite;
                if (callVolley.Length > 0) driver.callVolleyFrames = callVolley;
                driver.movesetFps = 16f;
                driver.comboFps = 20f;
                if (saberIdle.Length > 0 && driver.targetRenderer)
                    driver.targetRenderer.sprite = saberIdle[0];
                EditorUtility.SetDirty(driver);
            }

            var sets = new List<WeaponAnimationSet>
            {
                new WeaponAnimationSet
                {
                    motionFamily = "OneHand",
                    weaponId = string.Empty,
                    idleFrames = saberIdle,
                    runFrames = saberRun,
                    jumpFrames = saberJump,
                    dashAttackFrames = saberDash,
                    jumpAttackFrames = saberJumpAtk,
                    comboFrames = primaryCombo,
                    hurtFrames = hurt,
                    deathFrames = death,
                    igniteFrames = ignite,
                    movesetFps = 16f,
                    comboFps = 20f
                },
                new WeaponAnimationSet
                {
                    motionFamily = "Polearm",
                    weaponId = string.Empty,
                    idleFrames = saberIdle,
                    runFrames = saberRun,
                    jumpFrames = saberJump,
                    dashAttackFrames = bayonetThrust.Length > 0 ? bayonetThrust : saberDash,
                    jumpAttackFrames = saberJumpAtk,
                    comboFrames = bayonetCombo,
                    hurtFrames = hurt,
                    deathFrames = death,
                    igniteFrames = ignite,
                    movesetFps = 16f,
                    comboFps = 18f
                },
                new WeaponAnimationSet
                {
                    motionFamily = "Heavy",
                    weaponId = string.Empty,
                    idleFrames = saberIdle,
                    runFrames = saberRun,
                    jumpFrames = saberJump,
                    dashAttackFrames = saberDash,
                    jumpAttackFrames = saberJumpAtk,
                    comboFrames = primaryCombo,
                    hurtFrames = hurt,
                    deathFrames = death,
                    igniteFrames = ignite,
                    movesetFps = 15f,
                    comboFps = 18f
                },
                new WeaponAnimationSet
                {
                    motionFamily = "Firearm",
                    weaponId = "wep_e4_blunderbuss",
                    rangedShotFrames = blunderbussShot.Length > 0 ? blunderbussShot : flintlockShot,
                    bowWalkAimFrames = firearmWalkAim,
                    movesetFps = 16f,
                    comboFps = 16f
                },
                new WeaponAnimationSet
                {
                    motionFamily = "Firearm",
                    weaponId = string.Empty,
                    rangedShotFrames = flintlockShot,
                    bowWalkAimFrames = firearmWalkAim,
                    movesetFps = 16f,
                    comboFps = 16f
                },
                new WeaponAnimationSet
                {
                    motionFamily = "BowCrossbow",
                    weaponId = string.Empty,
                    rangedShotFrames = flintlockShot,
                    bowWalkAimFrames = firearmWalkAim,
                    movesetFps = 16f,
                    comboFps = 16f
                }
            };

            var libSo = new SerializedObject(library);
            var setsProp = libSo.FindProperty("animationSets");
            setsProp.arraySize = sets.Count;
            for (int i = 0; i < sets.Count; i++)
            {
                SerializedProperty elem = setsProp.GetArrayElementAtIndex(i);
                WeaponAnimationSet s = sets[i];
                elem.FindPropertyRelative("motionFamily").stringValue = s.motionFamily ?? string.Empty;
                elem.FindPropertyRelative("weaponId").stringValue = s.weaponId ?? string.Empty;
                AssignSprites(elem.FindPropertyRelative("idleFrames"), s.idleFrames);
                AssignSprites(elem.FindPropertyRelative("runFrames"), s.runFrames);
                AssignSprites(elem.FindPropertyRelative("jumpFrames"), s.jumpFrames);
                AssignSprites(elem.FindPropertyRelative("dashAttackFrames"), s.dashAttackFrames);
                AssignSprites(elem.FindPropertyRelative("jumpAttackFrames"), s.jumpAttackFrames);
                AssignSprites(elem.FindPropertyRelative("comboFrames"), s.comboFrames);
                AssignSprites(elem.FindPropertyRelative("rangedShotFrames"), s.rangedShotFrames);
                AssignSprites(elem.FindPropertyRelative("bowWalkAimFrames"), s.bowWalkAimFrames);
                AssignSprites(elem.FindPropertyRelative("hurtFrames"), s.hurtFrames);
                AssignSprites(elem.FindPropertyRelative("deathFrames"), s.deathFrames);
                AssignSprites(elem.FindPropertyRelative("igniteFrames"), s.igniteFrames);
                elem.FindPropertyRelative("movesetFps").floatValue = s.movesetFps;
                elem.FindPropertyRelative("comboFps").floatValue = s.comboFps;
            }
            libSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(library);
        }

        private static void AssignSprites(SerializedProperty prop, Sprite[] sprites)
        {
            if (prop == null)
                return;
            int count = sprites?.Length ?? 0;
            prop.arraySize = count;
            for (int i = 0; i < count; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }
    }
}

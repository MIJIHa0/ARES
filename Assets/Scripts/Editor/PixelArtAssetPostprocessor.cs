using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace EpochOfWar.Editor
{
    /// <summary>
    /// Enforces EpochOfWar zero-mixel pixel-art texture import rules across Assets/Art/:
    /// - Point-filtered, uncompressed FullRect sprites at PPU 16, or PPU 32 for HiRes32 hero sheets
    /// - Automatic grid slicing for Era 1 Spear 12f sheets (4x3, 232x144, PivotX=86, Ground=136)
    ///   and Combo30 sheet (6x5, 208x136, ground-aligned pivot)
    /// - Automatic Secondary Texture binding of matching *_NormalMap.png -> "_NormalMap"
    /// </summary>
    public sealed class PixelArtAssetPostprocessor : AssetPostprocessor
    {
        private const float BasePpu = 16f;
        private const float HeroAnimPpu = 40f; // Old Polearm 104px -> 2.60u (42px virtual) matching ladder clearance until SpearKnight16 approved!

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Art/"))
                return;

            var importer = assetImporter as TextureImporter;
            if (importer == null)
                return;

            string fileName = Path.GetFileName(assetPath);
            bool isNormalMap = fileName.EndsWith("_NormalMap.png");
            bool isMaskTex = fileName.EndsWith("_MaskTex.png");

            bool isArtisanUi = fileName == "UI_WorldMap_ParchmentBase.png" ||
                fileName == "UI_Map_BronzePanel_9Slice.png" ||
                fileName == "UI_Map_TitlePlaque_9Slice.png" ||
                fileName == "UI_Map_ParchmentCard_9Slice.png" ||
                fileName == "UI_Map_VerticalParchment_9Slice.png" ||
                fileName == "UI_Map_SlotCard_9Slice.png" ||
                fileName == "UI_Map_BtnCrimson_9Slice.png" ||
                fileName == "UI_Map_BtnBronze_9Slice.png" ||
                fileName == "UI_Map_TooltipFrame_9Slice.png";
            importer.filterMode = isArtisanUi ? FilterMode.Bilinear : FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.anisoLevel = 0;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = !isNormalMap;
            importer.wrapMode = TextureWrapMode.Clamp;

            if (isNormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
                return;
            }

            if (isMaskTex)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            bool isSlicedSheet = TryGetSheetSpec(assetPath, out _, out _, out _, out _, out _, out float sheetPpu);
            bool isUi9Slice = fileName == "UI_Map_BronzePanel_9Slice.png" ||
                fileName == "UI_Map_TitlePlaque_9Slice.png" ||
                fileName == "UI_Map_ParchmentCard_9Slice.png" ||
                fileName == "UI_Map_VerticalParchment_9Slice.png" ||
                fileName == "UI_Map_SlotCard_9Slice.png" ||
                fileName == "UI_Map_BtnCrimson_9Slice.png" ||
                fileName == "UI_Map_BtnBronze_9Slice.png" ||
                fileName == "UI_Map_TooltipFrame_9Slice.png" ||
                fileName == "UI_Map_WarSmokeFrame.png";
            importer.spritePixelsPerUnit = isSlicedSheet ? sheetPpu : (isUi9Slice ? 100f : BasePpu);

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;

            if (isSlicedSheet)
            {
                settings.spriteMode = (int)SpriteImportMode.Multiple;
                importer.spriteImportMode = SpriteImportMode.Multiple;
            }
            else
            {
                settings.spriteMode = (int)SpriteImportMode.Single;
                if (fileName == "PROP_ArrowQuiver_Full.png" || fileName == "PROP_ArrowQuiver_Empty.png")
                {
                    settings.spriteAlignment = (int)SpriteAlignment.Custom;
                    settings.spritePivot = new Vector2(0.5f, 1f / 32f);
                }
                if (TryGetAlesiaStagePivot(assetPath, out Vector2 stagePivot) ||
                    TryGetCannaeStagePivot(assetPath, out stagePivot) ||
                    TryGetOrleansStagePivot(assetPath, out stagePivot) ||
                    TryGetBurningKeepStagePivot(assetPath, out stagePivot) ||
                    TryGetAgincourtStagePivot(assetPath, out stagePivot) ||
                    TryGetTheodosianStagePivot(assetPath, out stagePivot) ||
                    TryGetGoldenHornStagePivot(assetPath, out stagePivot) ||
                    TryGetLateStagePivot(assetPath, out stagePivot))
                {
                    settings.spriteAlignment = (int)SpriteAlignment.Custom;
                    settings.spritePivot = stagePivot;
                }
                importer.spriteImportMode = SpriteImportMode.Single;
            }

            settings.spriteBorder = fileName switch
            {
                "UI_Map_BronzePanel_9Slice.png" => new Vector4(56f, 52f, 56f, 52f),
                "UI_Map_TitlePlaque_9Slice.png" => new Vector4(86f, 14f, 86f, 14f),
                "UI_Map_ParchmentCard_9Slice.png" => new Vector4(92f, 46f, 92f, 46f),
                "UI_Map_VerticalParchment_9Slice.png" => new Vector4(28f, 28f, 28f, 28f),
                "UI_Map_SlotCard_9Slice.png" => new Vector4(36f, 32f, 36f, 32f),
                "UI_Map_BtnCrimson_9Slice.png" => new Vector4(34f, 22f, 34f, 22f),
                "UI_Map_BtnBronze_9Slice.png" => new Vector4(28f, 20f, 28f, 20f),
                "UI_Map_TooltipFrame_9Slice.png" => new Vector4(42f, 36f, 42f, 36f),
                "UI_Map_WarSmokeFrame.png" => new Vector4(12f, 10f, 12f, 10f),
                "TILE_Orleans_TimberDeck.png" => new Vector4(0f, 0f, 0f, 14f),
                "TILE_Acre_KeepCourtyard.png" => new Vector4(0f, 0f, 0f, 14f),
                "TILE_AcreV2_CorbelLedge.png" => new Vector4(20f, 0f, 20f, 0f),
                "TILE_AcreV2_CharredScaffold.png" => new Vector4(16f, 0f, 16f, 0f),
                "TILE_Agincourt_TimberBastion.png" => new Vector4(0f, 0f, 0f, 14f),
                "TILE_AgincourtV2_DuckboardPlank.png" => new Vector4(16f, 0f, 16f, 0f),
                "TILE_Const_InnerBastion.png" => new Vector4(0f, 0f, 0f, 14f),
                "TILE_Horn_WharfDeck.png" => new Vector4(0f, 0f, 0f, 14f),
                _ => settings.spriteBorder
            };

            importer.SetTextureSettings(settings);
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            // Slice sheets & bind matching *_NormalMap.png cleanly AFTER initial texture import
            foreach (string path in importedAssets)
            {
                if (!path.StartsWith("Assets/Art/") || !path.EndsWith(".png"))
                    continue;

                if (path.EndsWith("_NormalMap.png"))
                {
                    string diffusePath = path.Replace("_NormalMap.png", ".png");
                    TryBindSecondaryNormalMap(diffusePath, path);
                }
                else if (!path.EndsWith("_MaskTex.png"))
                {
                    EnsureSheetSliced(path);
                    string normalPath = path.Substring(0, path.Length - 4) + "_NormalMap.png";
                    TryBindSecondaryNormalMap(path, normalPath);
                }
            }
        }

        public static void EnsureSheetSliced(string assetPath)
        {
            string fileName = Path.GetFileName(assetPath);
            if (!TryGetSheetSpec(assetPath, out int cols, out int rows, out int cellW, out int cellH, out Vector2 pivotNorm, out _))
                return;

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (tex == null || tex.width < cols * cellW || tex.height < rows * cellH)
                return;

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            if (dataProvider == null)
                return;

            dataProvider.InitSpriteEditorDataProvider();
            var existing = dataProvider.GetSpriteRects();
            int expectedCount = cols * rows;
            string baseName = Path.GetFileNameWithoutExtension(fileName);

            bool matches = existing != null
                && existing.Length == expectedCount
                && existing[0].name == $"{baseName}_F01"
                && Mathf.Approximately(existing[0].rect.width, cellW)
                && Mathf.Approximately(existing[0].rect.height, cellH)
                && Vector2.Distance(existing[0].pivot, pivotNorm) < 0.001f;

            if (matches)
                return;

            var rects = new List<SpriteRect>(expectedCount);
            var nameIds = new List<SpriteNameFileIdPair>(expectedCount);
            int frameIndex = 0;
            for (int r = 0; r < rows; r++)
            {
                int yBottom = tex.height - (r + 1) * cellH;
                for (int c = 0; c < cols; c++)
                {
                    frameIndex++;
                    GUID spriteId = (existing != null && frameIndex - 1 < existing.Length)
                        ? existing[frameIndex - 1].spriteID
                        : GUID.Generate();

                    string name = $"{baseName}_F{frameIndex:D2}";
                    nameIds.Add(new SpriteNameFileIdPair(name, spriteId));
                    rects.Add(new SpriteRect
                    {
                        name = name,
                        rect = new Rect(c * cellW, yBottom, cellW, cellH),
                        alignment = SpriteAlignment.Custom,
                        pivot = pivotNorm,
                        spriteID = spriteId
                    });
                }
            }

            dataProvider.SetSpriteRects(rects.ToArray());
            dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(nameIds);
            dataProvider.Apply();
            importer.SaveAndReimport();
        }

        public static void TryBindSecondaryNormalMap(string diffuseAssetPath, string normalAssetPath)
        {
            if (!File.Exists(diffuseAssetPath) || !File.Exists(normalAssetPath))
                return;

            var importer = AssetImporter.GetAtPath(diffuseAssetPath) as TextureImporter;
            var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalAssetPath);
            if (importer == null || normalTex == null)
                return;

            var existing = importer.secondarySpriteTextures;
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    if (existing[i].name == "_NormalMap" && existing[i].texture == normalTex)
                        return;
                }
            }

            var updated = new List<SecondarySpriteTexture>();
            if (existing != null)
            {
                foreach (var entry in existing)
                {
                    if (entry.name != "_NormalMap")
                        updated.Add(entry);
                }
            }

            updated.Add(new SecondarySpriteTexture
            {
                name = "_NormalMap",
                texture = normalTex
            });

            importer.secondarySpriteTextures = updated.ToArray();
            importer.SaveAndReimport();
        }

        public static bool TryGetAlesiaStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            if (!path.Replace('\\', '/').StartsWith("Assets/Art/Era1/StageAlesia/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(path);
            if (fileName == "TILE_Alesia_RoadStrip.png" || fileName == "TILE_Alesia_StoneRampart.png")
            {
                pivot = new Vector2(0.5f, 1f);
                return true;
            }
            if (fileName == "PROP_Alesia_Drawbridge_Leaf.png")
            {
                pivot = new Vector2(0.04f, 0.5f);
                return true;
            }
            if (fileName == "PROP_Alesia_Drawbridge_Rope.png")
            {
                pivot = new Vector2(0.5f, 0.5f);
                return true;
            }

            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            pivot = new Vector2(0.5f, 0f);
            return fileName.StartsWith("PROP_Alesia_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_Alesia_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Alesia_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Alesia_", System.StringComparison.Ordinal);
        }

        public static bool TryGetCannaeStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era1/StageCannae/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Cannae_ScorchedEarth.png" or "TILE_Cannae_AqueductStone.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName is "PROP_Cannae_HangingCauldron.png" or "BG_Sky_CannaeBloodDusk.png" or
                "BG_Cannae_SingleSun.png" or "BG_Cannae_HighClouds.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("BG3_Cannae_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Cannae_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("PROP_Cannae_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        public static bool TryGetOrleansStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era2/StageOrleans/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Orleans_StoneBridge.png" or "TILE_Orleans_TimberDeck.png" or "TILE_OrleansV2_RainStoneBridge.png"
                or "PROP_OrleansV2_CollapsePlank.png" or "PROP_OrleansV2_StonePierCap.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName == "PROP_Orleans_Drawbridge_Leaf.png")
                pivot = new Vector2(0.04f, 0.5f);
            else if (fileName is "PROP_Orleans_Drawbridge_Chain.png" or "BG_Sky_OrleansStorm.png" or "BG_Orleans_StormClouds.png"
                or "BG_Sky_OrleansV5_RainDusk.png" or "BG_Clouds_OrleansV5_StormCumulus.png" or "PROP_OrleansV2_OilValve.png"
                or "PROP_OrleansV2_OverheadRail.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("PROP_Orleans_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("PROP_OrleansV2_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_Orleans_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Orleans_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_OrleansV5_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Orleans_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_OrleansV5_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        public static bool TryGetTheodosianStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era3/StageTheodosian/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Const_TheodosianWall.png" or "TILE_Const_InnerBastion.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName == "PROP_Const_Drawbridge_Leaf.png")
                pivot = new Vector2(0.04f, 0.5f);
            else if (fileName is "PROP_Const_Drawbridge_Chain.png" or "BG_Sky_ConstDusk.png" or "BG_Const_SmokeClouds.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("PROP_Const_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_Const_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Const_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Const_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) TheodosianSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "VFX_Const_MusketBall_8f_Sheet.png": return (2, 32, 12, 16, 6);
                case "VFX_Const_Cannonball_8f_Sheet.png": return (2, 24, 24, 12, 12);
                case "PROP_Const_UrbanCannon_Fire_12f_Sheet.png": return (3, 96, 96, 48, 0);
                case "VFX_Const_HarborBarge_12f_Sheet.png": return (3, 128, 48, 64, 0);
                case "VFX_Const_GunpowderSmoke_12f_Sheet.png": return (3, 128, 96, 64, 48);
            }

            bool janissary = fileName.StartsWith("ENM_E3_Elite_Janissary_", System.StringComparison.Ordinal);
            if (janissary && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 96, 80, 44, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (janissary)
                return (3, 96, 80, 44, 4);
            if (fileName.StartsWith("ENM_E3_Ott_AzabSpear_", System.StringComparison.Ordinal))
                return (3, 80, 64, 36, 4);
            if (fileName.StartsWith("ENM_E3_Ott_KalkanShield_", System.StringComparison.Ordinal))
                return (3, 72, 64, 34, 4);
            if (fileName.StartsWith("ENM_E3_Ott_Arquebusier_", System.StringComparison.Ordinal))
                return (3, 64, 64, 32, 4);

            return default;
        }

        public static bool TryGetLateStagePivot(string assetPath, out Vector2 pivot)
        {
            pivot = default;
            string path = assetPath.Replace('\\', '/');
            if (!(path.Contains("/StageStRomanus/") || path.Contains("/StageTheodosian_V2/") ||
                  path.Contains("/StageGoldenHorn_V2/") || path.Contains("/StageIronBridge/") ||
                  path.Contains("/StageLaHayeSainte/") || path.Contains("/StageWaterloo/") ||
                  path.Contains("/StageFerry/")))
                return false;

            string name = Path.GetFileName(path);
            if (!name.EndsWith(".png") || name.EndsWith("_NormalMap.png") || name.EndsWith("_MaskTex.png") ||
                name.EndsWith("_Sheet.png"))
                return false;
            if (name.StartsWith("TILE_"))
                pivot = new Vector2(.5f, 1f);
            else if (name.StartsWith("PROP_") || name.StartsWith("BG2_") || name.StartsWith("BG3_"))
                pivot = new Vector2(.5f, 0f);
            else if (name.StartsWith("BG_Sky_") || name.StartsWith("VFX_"))
                pivot = new Vector2(.5f, .5f);
            else
                return false;
            return true;
        }

        public static bool TryGetGoldenHornStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era3/StageGoldenHorn/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Horn_SeaWallQuay.png" or "TILE_Horn_WharfDeck.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName == "PROP_Horn_Drawbridge_Leaf.png")
                pivot = new Vector2(0.04f, 0.5f);
            else if (fileName is "PROP_Horn_Drawbridge_Chain.png" or "BG_Sky_GoldenHornNight.png" or "BG_Horn_StormClouds.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("PROP_Horn_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_Horn_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Horn_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Horn_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) GoldenHornSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "VFX_Horn_Grapeshot_8f_Sheet.png": return (2, 32, 12, 16, 6);
                case "VFX_Horn_Firebomb_8f_Sheet.png": return (2, 24, 24, 12, 12);
                case "PROP_Horn_SwivelCannon_Fire_12f_Sheet.png": return (3, 96, 96, 48, 0);
                case "VFX_Horn_WarGalley_12f_Sheet.png": return (3, 128, 48, 64, 0);
                case "VFX_Horn_SeaSprayAsh_12f_Sheet.png": return (3, 128, 96, 64, 48);
            }

            bool admiral = fileName.StartsWith("ENM_E3_Elite_AdmiralCorsair_", System.StringComparison.Ordinal);
            if (admiral && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 96, 80, 44, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (admiral)
                return (3, 96, 80, 44, 4);
            if (fileName.StartsWith("ENM_E3_Horn_CorsairPike_", System.StringComparison.Ordinal))
                return (3, 80, 64, 36, 4);
            if (fileName.StartsWith("ENM_E3_Horn_ShieldMarine_", System.StringComparison.Ordinal))
                return (3, 72, 64, 34, 4);
            if (fileName.StartsWith("ENM_E3_Horn_Bombardier_", System.StringComparison.Ordinal))
                return (3, 64, 64, 32, 4);

            return default;
        }

        public static bool TryGetAgincourtStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era2/StageAgincourt/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Agincourt_MudRoad.png" or "TILE_Agincourt_TimberBastion.png" or "TILE_AgincourtV2_MudTrenchRoad.png"
                or "TILE_AgincourtV2_DuckboardPlank.png" or "PROP_AgincourtV2_TrenchEndCap.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName is "BG_Sky_AgincourtStorm.png" or "BG_Agincourt_HighStormClouds.png" or "BG_Sky_AgincourtV5_StormOvercast.png" or "BG_Clouds_AgincourtV5_StormBanks.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("PROP_Agincourt_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("PROP_AgincourtV2_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Agincourt_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_AgincourtV5_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Agincourt_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_AgincourtV5_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) AgincourtBossSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "PROP_Agincourt_LongbowTower_12f_Sheet.png": return (3, 64, 80, 32, 0);
                case "VFX_Agincourt_MudShockwave_12f_Sheet.png": return (3, 64, 32, 32, 0);
                case "VFX_Agincourt_MudGeyser_12f_Sheet.png": return (3, 48, 64, 24, 0);
                case "VFX_Agincourt_LightningBolt_8f_Sheet.png": return (2, 48, 128, 24, 0);
            }

            if (fileName.StartsWith("BOSS_E2_Agincourt_Mounted_", System.StringComparison.Ordinal) &&
                fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return (3, 144, 112, 72, 4);

            if (fileName.StartsWith("BOSS_E2_Agincourt_Foot_", System.StringComparison.Ordinal))
            {
                if (fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                    return (4, 96, 80, 48, 4);
                if (fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                    return (3, 96, 80, 48, 4);
            }

            bool rainCmd = fileName.StartsWith("ENM_E2_Elite_RainCommander_", System.StringComparison.Ordinal);
            if (rainCmd && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 128, 96, 61, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (rainCmd)
                return (3, 128, 96, 61, 4);
            if (fileName.StartsWith("ENM_E2_AginV2_MudHound_", System.StringComparison.Ordinal))
                return (3, 80, 48, 40, 4);
            if (fileName.StartsWith("ENM_E2_AginV2_StakeAmbusher_", System.StringComparison.Ordinal))
                return (3, 80, 64, 40, 4);
            if (fileName.StartsWith("ENM_E2_AginV2_SignalBannerman_", System.StringComparison.Ordinal))
                return (3, 80, 96, 40, 4);
            if (fileName.StartsWith("ENM_E2_AginV2_CanopyScout_", System.StringComparison.Ordinal))
                return (3, 80, 80, 40, 4);

            return default;
        }

        public static bool TryGetBurningKeepStagePivot(string path, out Vector2 pivot)
        {
            pivot = default;
            string normalizedPath = path.Replace('\\', '/');
            if (!normalizedPath.StartsWith("Assets/Art/Era2/StageBurningKeep/", System.StringComparison.Ordinal))
                return false;

            string fileName = Path.GetFileName(normalizedPath);
            if (!fileName.EndsWith(".png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_NormalMap.png", System.StringComparison.Ordinal) ||
                fileName.EndsWith("_MaskTex.png", System.StringComparison.Ordinal))
                return false;

            if (fileName is "TILE_Acre_LimestoneWall.png" or "TILE_Acre_KeepCourtyard.png" or "TILE_AcreV2_LimestoneCliff.png"
                or "TILE_AcreV2_CorbelLedge.png" or "TILE_AcreV2_CharredScaffold.png" or "PROP_AcreV2_BridgePierCap.png")
                pivot = new Vector2(0.5f, 1f);
            else if (fileName == "PROP_Acre_Drawbridge_Leaf.png")
                pivot = new Vector2(0.04f, 0.5f);
            else if (fileName is "PROP_Acre_Drawbridge_Chain.png" or "BG_Sky_AcreInferno.png" or "BG_Acre_EmberClouds.png" or "BG_Sky_AcreV5_HarborDusk.png" or "BG_Clouds_AcreV5_DuskSmoke.png")
                pivot = new Vector2(0.5f, 0.5f);
            else if (fileName.StartsWith("PROP_Acre_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("PROP_AcreV2_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_Acre_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("LM_AcreV2_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_Acre_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG3_AcreV5_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_Acre_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("BG2_AcreV5_", System.StringComparison.Ordinal))
                pivot = new Vector2(0.5f, 0f);
            else
                return false;

            return true;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) BurningKeepSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "VFX_Acre_CrossbowBolt_8f_Sheet.png": return (2, 32, 12, 16, 6);
                case "VFX_Acre_GreekFirePot_8f_Sheet.png": return (2, 24, 24, 12, 12);
                case "PROP_Acre_Mangonel_Fire_12f_Sheet.png": return (3, 96, 96, 48, 0);
                case "VFX_Acre_HarborGalley_12f_Sheet.png": return (3, 128, 48, 64, 0);
                case "VFX_Acre_EmberAsh_12f_Sheet.png": return (3, 128, 96, 64, 48);
                case "VFX_AcreV2_HeatPlume_12f_Sheet.png": return (3, 32, 64, 16, 0);
            }

            bool chainWarden = fileName.StartsWith("ENM_E2_Elite_ChainWarden_", System.StringComparison.Ordinal);
            if (chainWarden && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 128, 96, 61, 4);

            bool warden = fileName.StartsWith("ENM_E2_Elite_KeepWarden_", System.StringComparison.Ordinal);
            if (warden && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 96, 80, 44, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (chainWarden)
                return (3, 128, 96, 61, 4);
            if (fileName.StartsWith("ENM_E2_AcreV2_CliffAssassin_", System.StringComparison.Ordinal))
                return (3, 80, 80, 40, 4);
            if (fileName.StartsWith("ENM_E2_AcreV2_BarrelRoller_", System.StringComparison.Ordinal))
                return (3, 96, 80, 48, 4);
            if (fileName.StartsWith("ENM_E2_AcreV2_FireCage_", System.StringComparison.Ordinal))
                return (3, 80, 96, 40, 8);
            if (fileName.StartsWith("ENM_E2_AcreV2_SiphonCrew_", System.StringComparison.Ordinal))
                return (3, 128, 80, 64, 4);
            if (warden)
                return (3, 96, 80, 44, 4);
            if (fileName.StartsWith("ENM_E2_Keep_Halberdier_", System.StringComparison.Ordinal))
                return (3, 80, 64, 36, 4);
            if (fileName.StartsWith("ENM_E2_Keep_ShieldKnight_", System.StringComparison.Ordinal))
                return (3, 72, 64, 34, 4);
            if (fileName.StartsWith("ENM_E2_Keep_Crossbow_", System.StringComparison.Ordinal))
                return (3, 64, 64, 32, 4);

            return default;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) OrleansSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "VFX_Orleans_BodkinArrow_8f_Sheet.png": return (2, 32, 12, 16, 6);
                case "VFX_Orleans_FireBoulder_8f_Sheet.png": return (2, 24, 24, 12, 12);
                case "PROP_Orleans_Trebuchet_Fire_12f_Sheet.png": return (3, 96, 96, 48, 0);
                case "VFX_Orleans_MoatBargeClash_12f_Sheet.png": return (3, 128, 48, 64, 0);
                case "VFX_Orleans_RainCurtain_12f_Sheet.png": return (3, 128, 96, 64, 48);
                case "PROP_OrleansV2_DrownedBell_12f_Sheet.png": return (3, 64, 80, 32, 0);
                case "VFX_OrleansV2_BoilingOilPour_8f_Sheet.png": return (2, 40, 96, 20, 0);
                case "VFX_OrleansV2_PowderBlast_12f_Sheet.png": return (3, 96, 96, 48, 12);
            }

            bool oilMaster = fileName.StartsWith("ENM_E2_Elite_OilGateMaster_", System.StringComparison.Ordinal);
            if (oilMaster && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 128, 96, 61, 4);

            bool captain = fileName.StartsWith("ENM_E2_Elite_SiegeCaptain_", System.StringComparison.Ordinal);
            if (captain && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 96, 80, 44, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (oilMaster)
                return (3, 128, 96, 61, 4);
            if (fileName.StartsWith("ENM_E2_OrlV2_PowderPorter_", System.StringComparison.Ordinal))
                return (3, 96, 80, 48, 4);
            if (fileName.StartsWith("ENM_E2_OrlV2_ChainGrappler_", System.StringComparison.Ordinal))
                return (3, 96, 96, 48, 8);
            if (fileName.StartsWith("ENM_E2_OrlV2_OilCart_", System.StringComparison.Ordinal))
                return (3, 128, 80, 58, 4);
            if (fileName.StartsWith("ENM_E2_OrlV2_BridgeSapper_", System.StringComparison.Ordinal))
                return (3, 96, 64, 44, 4);
            if (captain)
                return (3, 96, 80, 44, 4);
            if (fileName.StartsWith("ENM_E2_Orl_Billman_", System.StringComparison.Ordinal))
                return (3, 80, 64, 36, 4);
            if (fileName.StartsWith("ENM_E2_Orl_Pavise_", System.StringComparison.Ordinal))
                return (3, 72, 64, 36, 4);
            if (fileName.StartsWith("ENM_E2_Orl_Longbow_", System.StringComparison.Ordinal))
                return (3, 64, 64, 32, 4);

            return default;
        }

        private static (int rows, int width, int height, int pivotX, int pivotY) AlesiaSheetSpec(string fileName)
        {
            switch (fileName)
            {
                case "VFX_GaulJavelin_8f_Sheet.png": return (2, 28, 12, 14, 6);
                case "VFX_GaulWarCryAura_12f_Sheet.png": return (3, 64, 64, 32, 6);
                case "VFX_CatapultFireBoulder_8f_Sheet.png": return (2, 24, 24, 12, 12);
                case "VFX_Alesia_TrenchClash_12f_Sheet.png": return (3, 112, 48, 56, 0);
                case "VFX_Alesia_TrenchArchers_12f_Sheet.png": return (3, 96, 48, 48, 0);
                case "PROP_Alesia_OnagerCatapult_Fire_12f_Sheet.png": return (3, 80, 56, 40, 0);
                case "VFX_BG_OppidumSmoke_12f_Sheet.png": return (3, 48, 64, 24, 0);
            }

            bool chieftain = fileName.StartsWith("ENM_E1_Gaul_Elite_Chieftain_", System.StringComparison.Ordinal);
            if (chieftain && fileName.EndsWith("_16f_Sheet.png", System.StringComparison.Ordinal))
                return (4, 96, 80, 44, 4);

            if (!fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal))
                return default;

            if (chieftain)
                return (3, 96, 80, 44, 4);
            if (fileName.StartsWith("ENM_E1_Gaul_Berserker_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("ENM_E1_Gaul_Javelin_", System.StringComparison.Ordinal))
                return (3, 64, 64, 32, 4);
            if (fileName.StartsWith("ENM_E1_Gaul_HeavyAxe_", System.StringComparison.Ordinal))
                return (3, 80, 64, 36, 4);
            if (fileName.StartsWith("ENM_E1_Gaul_Drummer_", System.StringComparison.Ordinal))
                return (3, 64, 72, 32, 4);

            return default;
        }

        private static (int rows, int width, int height, int pivotY) CannaeSheetSpec(string path, string fileName)
        {
            if (path.StartsWith("Assets/Art/Era1/StageCannae/", System.StringComparison.Ordinal))
            {
                return fileName switch
                {
                    "VFX_Cannae_LowerBattleClash_12f_Sheet.png" => (3, 128, 48, 0),
                    "VFX_Cannae_VolturnusDust_12f_Sheet.png" => (3, 128, 48, 24),
                    "PROP_Cannae_PunicArcherTower_Fire_8f_Sheet.png" => (2, 96, 144, 0),
                    _ => default
                };
            }

            const string cannaeRoot = "Assets/Art/Era1/Cannae/";
            bool twelveFrames = fileName.EndsWith("_12f_Sheet.png", System.StringComparison.Ordinal);
            if (path.StartsWith(cannaeRoot + "Boss/", System.StringComparison.Ordinal) && twelveFrames)
            {
                if (fileName.StartsWith("BOSS_E1_WarElephant_", System.StringComparison.Ordinal))
                    return (3, 192, 144, 6);
                if (fileName.StartsWith("BOSS_E1_Hannibal_", System.StringComparison.Ordinal))
                    return (3, 72, 64, 4);
            }

            if (path.StartsWith(cannaeRoot + "VFX/", System.StringComparison.Ordinal))
            {
                return fileName switch
                {
                    "VFX_Cannae_NumidianCavalry_12f_Sheet.png" => (3, 96, 64, 4),
                    "VFX_Cannae_GroundShockwave_12f_Sheet.png" => (3, 96, 40, 4),
                    "VFX_Cannae_WarBannerDrop_8f_Sheet.png" => (2, 48, 80, 4),
                    _ => default
                };
            }

            if (!path.StartsWith(cannaeRoot + "Enemies/", System.StringComparison.Ordinal))
                return default;

            if (fileName == "VFX_Cannae_SlingStone_8f_Sheet.png")
                return (2, 20, 20, 10);
            if (fileName == "VFX_Cannae_PunicJavelin_8f_Sheet.png")
                return (2, 32, 12, 6);
            if (!twelveFrames)
                return default;

            if (fileName.StartsWith("ENM_E1_Cannae_LibyanShieldwall_", System.StringComparison.Ordinal))
                return (3, 72, 64, 4);
            if (fileName.StartsWith("ENM_E1_Cannae_BalearicSlinger_", System.StringComparison.Ordinal) ||
                fileName.StartsWith("ENM_E1_Cannae_IberianFalcata_", System.StringComparison.Ordinal))
                return (3, 64, 64, 4);
            if (fileName.StartsWith("ENM_E1_Cannae_NumidianRider_", System.StringComparison.Ordinal))
                return (3, 88, 64, 4);
            if (fileName.StartsWith("ENM_E1_Cannae_ElephantWarden_", System.StringComparison.Ordinal))
                return (3, 72, 72, 4);

            return default;
        }

        public static bool TryGetSheetSpec(
            string path,
            out int cols,
            out int rows,
            out int cellW,
            out int cellH,
            out Vector2 pivotNorm,
            out float pixelsPerUnit)
        {
            string fileName = Path.GetFileName(path);
            string normalizedPath = path.Replace('\\', '/');
            if (fileName.StartsWith("CHAR_Hero_E4_") &&
                (fileName.EndsWith("_12f_Sheet.png") || fileName.EndsWith("_Combo24_Sheet.png") || fileName.EndsWith("_Combo30_Sheet.png")))
            {
                (cols, rows, cellW, cellH) = fileName.EndsWith("_12f_Sheet.png")
                    ? (4, 3, 200, 120)
                    : (fileName.EndsWith("_Combo30_Sheet.png") ? (6, 5, 248, 136) : (6, 4, 248, 136));
                pivotNorm = new Vector2(72f / cellW, 8f / cellH);
                pixelsPerUnit = 32f;
                return true;
            }

            (int width, int height, float x, float y) late = fileName switch
            {
                "VFX_StRomanus_FallingRock_12f_Sheet.png" => (64, 96, .5f, .1f),
                "PROP_IronBridge_Drawbridge_Falling_12f_Sheet.png" => (112, 112, .12f, .25f),
                "PROP_IronBridge_ExitBeacon_Lit_8f_Sheet.png" => (48, 64, .5f, 0f),
                "PROP_IronBridge_Winch_Turn_12f_Sheet.png" => (48, 48, .5f, 0f),
                "PROP_Farm_CourtyardFlag_Lower_12f_Sheet.png" => (48, 96, .5f, 0f),
                "VFX_E4_DebrisStone_8f_Sheet.png" => (64, 64, .5f, .5f),
                "VFX_E4_DebrisWood_8f_Sheet.png" => (64, 64, .5f, .5f),
                "VFX_E4_FlagTelegraph_Double_12f_Sheet.png" => (64, 64, .5f, .5f),
                "VFX_E4_FlagTelegraph_Single_12f_Sheet.png" => (64, 64, .5f, .5f),
                "VFX_E4_MuzzleFlash_8f_Sheet.png" => (48, 48, .15f, .5f),
                "PROP_Ferry_TrainingDummy_Hit_8f_Sheet.png" => (48, 56, .5f, 0f),
                "PROP_Ferry_BeaconTower_Lit_12f_Sheet.png" => (64, 96, .5f, 0f),
                "PROP_Ferry_HangingTarget_Hit_8f_Sheet.png" => (40, 48, .5f, 0f),
                "PROP_Ferry_HangingCauldron_Drop_12f_Sheet.png" => (64, 64, .5f, 0f),
                "PROP_Ferry_Flag_Raise_12f_Sheet.png" => (32, 72, .5f, 0f),
                "VFX_Ferry_RopeSnap_8f_Sheet.png" => (48, 48, .5f, .5f),
                "VFX_E4_CongreveRocket_8f_Sheet.png" => (64, 32, .5f, .5f),
                "VFX_E4_SniperGlint_8f_Sheet.png" => (64, 32, .5f, .5f),
                "PROP_Farm_HaystackFire_8f_Sheet.png" => (64, 64, .5f, 0f),
                "PROP_Farm_WindmillBlades_8f_Sheet.png" => (96, 96, .5f, .5f),
                "VFX_StRomanus_CommandBeam_8f_Sheet.png" => (64, 96, .5f, 0f),
                "VFX_StRomanus_GuardAura_8f_Sheet.png" => (96, 96, .5f, .1f),
                "VFX_StRomanus_GuardSpark_8f_Sheet.png" => (64, 64, .5f, .5f),
                "VFX_StRomanus_StaggerStars_8f_Sheet.png" => (64, 32, .5f, .5f),
                _ when fileName.StartsWith("PROP_Ferry_Courier_") && fileName.EndsWith("_12f_Sheet.png") => (64, 64, .5f, 6f/64f),
                _ => default
            };
            if (late.width > 0)
            {
                cols = 4;
                rows = fileName.EndsWith("_8f_Sheet.png") ? 2 : 3;
                (cellW, cellH) = (late.width, late.height);
                pivotNorm = new Vector2(late.x, late.y);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (normalizedPath.Contains("_V2/") && (fileName.Contains("HornV2_") || fileName.Contains("ConstV2_")) && fileName.EndsWith("_Sheet.png"))
            {
                cols=4;rows=fileName.Contains("_8f")?2:3;
                cellW=fileName.Contains("Fire")||fileName.Contains("TrenchDust")?128:fileName.Contains("Beacon")?48:64;
                cellH=fileName.Contains("Flag")?128:fileName.Contains("BowLine")?32:64;
                pixelsPerUnit=16;pivotNorm=new Vector2(.5f,0);
                return true;
            }
            if (fileName=="VFX_E4_GroundSightline_8f_Sheet.png")
            {
                cols=4;rows=2;cellW=128;cellH=32;
                pixelsPerUnit=16;pivotNorm=new Vector2(.5f,.5f);
                return true;
            }
            if (fileName=="VFX_E4_ArtilleryRing_12f_Sheet.png" || fileName=="VFX_StRomanus_RockShadow_12f_Sheet.png")
            {
                cols=4;rows=3;cellW=fileName.Contains("E4")?96:64;cellH=cellW==96?48:32;
                pixelsPerUnit=16;pivotNorm=new Vector2(.5f,.5f);
                return true;
            }
            if ((normalizedPath.Contains("/Era4/") || normalizedPath.Contains("/BossStRomanus/")) &&
                fileName.EndsWith("_Sheet.png") && (fileName.StartsWith("ENM_") || fileName.StartsWith("CHAR_") ||
                fileName.StartsWith("BOSS_") || fileName.Contains("Minecart") || fileName.Contains("BgInfantryLine")))
            {
                bool hero = fileName.StartsWith("CHAR_");
                bool large = fileName.Contains("Elite") || fileName.StartsWith("BOSS_");
                bool prop = fileName.StartsWith("PROP_");
                cols = 4;
                rows = fileName.Contains("_16f_") ? 4 : 3;
                cellW = hero ? 200 : large ? 96 : fileName.Contains("FlagBearer") ? 80 : fileName.Contains("BgInfantryLine") ? 128 : 64;
                cellH = hero ? 120 : prop ? 48 : large ? 80 : cellW;
                pixelsPerUnit = hero ? 32 : 16;
                pivotNorm = hero ? new Vector2(72f / cellW, 8f / cellH) : new Vector2(.5f, prop ? 0 : .075f);
                return true;
            }
            var cannae = CannaeSheetSpec(normalizedPath, fileName);
            if (cannae.rows > 0)
            {
                cols = 4;
                (rows, cellW, cellH) = (cannae.rows, cannae.width, cannae.height);
                pivotNorm = new Vector2(0.5f, (float)cannae.pivotY / cellH);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (normalizedPath.StartsWith("Assets/Art/Era1/Enemies/Alesia/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era1/StageAlesia/", System.StringComparison.Ordinal))
            {
                var alesia = AlesiaSheetSpec(fileName);
                if (alesia.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (alesia.rows, alesia.width, alesia.height);
                    pivotNorm = new Vector2((float)alesia.pivotX / cellW, (float)alesia.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            if (normalizedPath.StartsWith("Assets/Art/Era2/Enemies/Orleans/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era2/StageOrleans/", System.StringComparison.Ordinal))
            {
                var orleans = OrleansSheetSpec(fileName);
                if (orleans.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (orleans.rows, orleans.width, orleans.height);
                    pivotNorm = new Vector2((float)orleans.pivotX / cellW, (float)orleans.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            if (normalizedPath.StartsWith("Assets/Art/Era2/Enemies/BurningKeep/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era2/StageBurningKeep/", System.StringComparison.Ordinal))
            {
                var keep = BurningKeepSheetSpec(fileName);
                if (keep.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (keep.rows, keep.width, keep.height);
                    pivotNorm = new Vector2((float)keep.pivotX / cellW, (float)keep.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            if (normalizedPath.StartsWith("Assets/Art/Era2/BossAgincourt/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era2/Enemies/Agincourt/", System.StringComparison.Ordinal))
            {
                var agin = AgincourtBossSheetSpec(fileName);
                if (agin.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (agin.rows, agin.width, agin.height);
                    pivotNorm = new Vector2((float)agin.pivotX / cellW, (float)agin.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            if (normalizedPath.StartsWith("Assets/Art/Era3/Enemies/Constantinople/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era3/StageTheodosian/", System.StringComparison.Ordinal))
            {
                var constSpec = TheodosianSheetSpec(fileName);
                if (constSpec.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (constSpec.rows, constSpec.width, constSpec.height);
                    pivotNorm = new Vector2((float)constSpec.pivotX / cellW, (float)constSpec.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            if (normalizedPath.StartsWith("Assets/Art/Era3/Enemies/GoldenHorn/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era3/StageGoldenHorn/", System.StringComparison.Ordinal))
            {
                var hornSpec = GoldenHornSheetSpec(fileName);
                if (hornSpec.rows > 0)
                {
                    cols = 4;
                    (rows, cellW, cellH) = (hornSpec.rows, hornSpec.width, hornSpec.height);
                    pivotNorm = new Vector2((float)hornSpec.pivotX / cellW, (float)hornSpec.pivotY / cellH);
                    pixelsPerUnit = BasePpu;
                    return true;
                }
            }

            bool heroSheet = (fileName.StartsWith("CHAR_Hero_E1_") || fileName.StartsWith("CHAR_Hero_E2_") || fileName.StartsWith("CHAR_Hero_E3_")) &&
                fileName.EndsWith("_12f_Sheet.png");
            bool polearmCombo = fileName == "CHAR_Hero_E1_Polearm_Combo30_Sheet.png" ||
                fileName == "CHAR_Hero_E2_Polearm_Combo30_Sheet.png" ||
                fileName == "CHAR_Hero_E3_Polearm_Combo30_Sheet.png";
            bool heroCombo = polearmCombo ||
                fileName == "CHAR_Hero_E1_OneHand_Combo24_Sheet.png" ||
                fileName == "CHAR_Hero_E1_Heavy_Combo24_Sheet.png" ||
                fileName == "CHAR_Hero_E2_OneHand_Combo24_Sheet.png" ||
                fileName == "CHAR_Hero_E2_Heavy_Combo24_Sheet.png" ||
                fileName == "CHAR_Hero_E3_OneHand_Combo24_Sheet.png" ||
                fileName == "CHAR_Hero_E3_Heavy_Combo24_Sheet.png";
            if (normalizedPath.StartsWith("Assets/Art/Era1/Hero/HiRes32/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era2/Hero/HiRes32/", System.StringComparison.Ordinal) ||
                normalizedPath.StartsWith("Assets/Art/Era3/Hero/HiRes32/", System.StringComparison.Ordinal))
            {
                if (fileName == "HERO_E1_Bow_WalkAim_12f_Sheet.png" ||
                    fileName == "HERO_E2_Bow_WalkAim_12f_Sheet.png" ||
                    fileName == "HERO_E3_Firearm_WalkAim_12f_Sheet.png")
                {
                    (cols, rows, cellW, cellH) = (4, 3, 144, 104);
                    // Match the ranged-shot sheet's pivot in pixels from each cell's lower left.
                    pivotNorm = new Vector2(72f / cellW, 8f / cellH);
                    pixelsPerUnit = 32f;
                    return true;
                }
                if (heroCombo || heroSheet)
                {
                    cols = heroCombo ? 6 : 4;
                    rows = heroCombo ? (polearmCombo ? 5 : 4) : 3;
                    cellW = heroCombo ? 248 : 200;
                    cellH = heroCombo ? 136 : 120;
                    pivotNorm = new Vector2(72f / cellW, 8f / cellH);
                    pixelsPerUnit = 32f;
                    return true;
                }
            }

            if (normalizedPath.Contains("/Hero/Native16/") && (heroCombo || heroSheet))
            {
                cols = heroCombo ? 6 : 4;
                rows = heroCombo ? (polearmCombo ? 5 : 4) : 3;
                cellW = heroCombo ? 112 : 96;
                cellH = heroCombo ? 72 : 64;
                pivotNorm = heroCombo ? new Vector2(40f / 112f, 4f / 72f) : new Vector2(36f / 96f, 4f / 64f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            (int columns, int gridRows, int width, int height, int pivotY) vfx = fileName switch
            {
                "VFX_HostileFireArrow_8f_Sheet.png" or "VFX_HeroWarArrow_8f_Sheet.png" => (4, 2, 28, 12, 6),
                "VFX_HitSlashSpark_8f_Sheet.png" or "VFX_ShieldClangSpark_8f_Sheet.png" => (4, 2, 48, 48, 24),
                "VFX_BrazierIgniteBurst_12f_Sheet.png" or "VFX_Skill_HealStaunch_12f_Sheet.png" => (4, 3, 64, 80, 6),
                "VFX_Skill_TemperFlame_12f_Sheet.png" => (4, 3, 64, 64, 6),
                "VFX_Skill_Linebreaker_12f_Sheet.png" => (4, 3, 64, 48, 4),
                "VFX_Skill_AresEdict_16f_Sheet.png" => (4, 4, 160, 128, 12),
                _ => default
            };
            if (vfx.columns > 0)
            {
                (cols, rows, cellW, cellH) = (vfx.columns, vfx.gridRows, vfx.width, vfx.height);
                pivotNorm = new Vector2(0.5f, (float)vfx.pivotY / cellH);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName.StartsWith("ENM_E1_Sel_Elite_Immortal_") &&
                (fileName.EndsWith("_12f_Sheet.png") || fileName.EndsWith("_16f_Sheet.png")))
            {
                cols = 4;
                rows = fileName.EndsWith("_16f_Sheet.png") ? 4 : 3;
                cellW = 96;
                cellH = 80;
                pivotNorm = new Vector2(44f / 96f, 4f / 80f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName.EndsWith("_12f_Sheet.png") &&
                (fileName.StartsWith("ENM_E1_Sel_Shield_") || fileName.StartsWith("ENM_E1_Sel_Spear_") ||
                    fileName.StartsWith("ENM_E1_Sel_Archer_") || fileName.StartsWith("ENM_E1_Sel_Skirmisher_")))
            {
                bool spear = fileName.StartsWith("ENM_E1_Sel_Spear_");
                cols = 4;
                rows = 3;
                cellW = spear ? 96 : 64;
                cellH = 64;
                pivotNorm = new Vector2((spear ? 40f : 32f) / cellW, 4f / 64f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            // Refined Roman Spear Knight 16-frame sheets (576x384 = 4x4 of 144x96, PivotX=56, Ground=88, native PPU=16)
            if ((fileName.StartsWith("CHAR_Hero_E1_SpearKnight_") || fileName.StartsWith("CHAR_Hero_E1_Kingdom_"))
                && fileName.EndsWith("_16f_Sheet.png"))
            {
                cols = 4;
                rows = 4;
                cellW = 144;
                cellH = 96;
                pivotNorm = new Vector2(56f / 144f, 8f / 96f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            // Living Props 16-frame animated sheets (native PPU=16)
            if (fileName == "VFX_BrazierFire_16f_Sheet.png")
            {
                cols = 4;
                rows = 4;
                cellW = 32;
                cellH = 40;
                pivotNorm = new Vector2(0.5f, 4f / 40f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName == "VFX_WatchtowerFlame_16f_Sheet.png")
            {
                cols = 4;
                rows = 4;
                cellW = 24;
                cellH = 24;
                pivotNorm = new Vector2(0.5f, 3f / 24f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName == "VFX_WatchtowerSmoke_16f_Sheet.png")
            {
                cols = 4;
                rows = 4;
                cellW = 48;
                cellH = 72;
                pivotNorm = new Vector2(0.5f, 4f / 72f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName.StartsWith("PROP_ShipArcherCrew_") && fileName.EndsWith("_16f_Sheet.png"))
            {
                cols = 4;
                rows = 4;
                cellW = 128;
                cellH = 48;
                pivotNorm = new Vector2(0.5f, 5f / 48f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName == "VFX_FireArrow_16f_Sheet.png")
            {
                cols = 4;
                rows = 4;
                cellW = 24;
                cellH = 12;
                pivotNorm = new Vector2(0.5f, 0.5f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (fileName.EndsWith("_12f_Sheet.png") &&
                (fileName.StartsWith("CHAR_Hero_E1_Polearm_") || fileName.StartsWith("CHAR_Hero_E1_OneHand_") ||
                    fileName.StartsWith("CHAR_Hero_E1_Heavy_") || fileName.StartsWith("CHAR_Hero_E1_Bow_")))
            {
                cols = 4;
                rows = 3;
                cellW = 232;
                cellH = 144;
                pivotNorm = new Vector2(86f / 232f, 8f / 144f);
                pixelsPerUnit = HeroAnimPpu;
                return true;
            }

            // World Map UI sprite sheets (horizontal 1-row strips, native PPU=16, center pivot)
            if (fileName == "UI_Map_BoneDie_Sheet.png")
            {
                cols = 14; rows = 1; cellW = 48; cellH = 48;
                pivotNorm = new Vector2(0.5f, 0.5f);
                pixelsPerUnit = BasePpu;
                return true;
            }
            if (fileName == "UI_Map_NodeMedallions_Sheet.png")
            {
                cols = 6; rows = 1; cellW = 48; cellH = 48;
                pivotNorm = new Vector2(0.5f, 0.5f);
                pixelsPerUnit = BasePpu;
                return true;
            }
            if (fileName == "UI_Map_PrefSeals_Sheet.png")
            {
                cols = 4; rows = 1; cellW = 48; cellH = 48;
                pivotNorm = new Vector2(0.5f, 0.5f);
                pixelsPerUnit = BasePpu;
                return true;
            }
            if (fileName == "UI_ItemIcons_Sheet.png")
            {
                cols = 10; rows = 1; cellW = 32; cellH = 32;
                pivotNorm = new Vector2(0.5f, 0.5f);
                pixelsPerUnit = BasePpu;
                return true;
            }

            if (heroCombo)
            {
                cols = 6;
                rows = polearmCombo ? 5 : 4;
                cellW = 208;
                cellH = 136;
                pivotNorm = new Vector2(76f / 208f, 6f / 136f);
                pixelsPerUnit = HeroAnimPpu;
                return true;
            }

            cols = rows = cellW = cellH = 0;
            pivotNorm = new Vector2(0.5f, 0f);
            pixelsPerUnit = BasePpu;
            return false;
        }

        // Grid slicing handled cleanly in EnsureSheetSliced() via OnPostprocessAllAssets.
    }
}


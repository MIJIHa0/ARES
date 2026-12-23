using System;
using System.IO;
using System.Linq;
using EpochOfWar.Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace EpochOfWar.Editor
{
    public static class Era3OverhaulBuilderUtility
    {
        internal const string Walls = "Assets/Scenes/Era3_TheodosianWalls.unity";
        const string Harbor = "Assets/Scenes/Era3_GoldenHorn.unity";
        const string Art = "Assets/Art/Era3/";
        internal const string WallArt = "StageTheodosian_V2/";
        const string PortArt = "StageGoldenHorn_V2/";
        internal static Material Lit => Load<Material>("Assets/Materials/MAT_QuantizedLitSprite.mat");
        internal static Material Unlit => Load<Material>("Assets/Materials/MAT_PixelUnlit.mat");

        static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);

        internal static Sprite Single(string key) => Load<Sprite>(Art + key + ".png");

        internal static Sprite[] Frames(string key)
        {
            string path = Art + key + "_Sheet.png";
            var frames = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .OrderBy(s => s.name, StringComparer.Ordinal).ToArray();
            int expected = key.EndsWith("_16f") ? 16 : key.EndsWith("_8f") ? 8 : 12;
            if (frames.Length != expected || frames.Where((s, i) => !s.name.EndsWith($"_F{i+1:D2}")).Any())
                throw new InvalidDataException("Incomplete animation " + path);
            return frames;
        }

        internal static void Prepare(params string[] folders)
        {
            foreach (string folder in folders)
            foreach (string file in Directory.GetFiles(Art + folder, "*.png", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.EndsWith("_Sheet.png"))
                {
                    if (!PixelArtAssetPostprocessor.TryGetSheetSpec(path, out int cols, out int rows,
                        out int w, out int h, out Vector2 pivot, out float ppu))
                        throw new InvalidDataException(path);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (!importer || importer.spriteImportMode != SpriteImportMode.Multiple || importer.spritePixelsPerUnit != ppu)
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    PixelArtAssetPostprocessor.EnsureSheetSliced(path);
                    var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
                    if (sprites.Length != rows * cols || sprites.Any(s => s.rect.width != w || s.rect.height != h ||
                        Vector2.Distance(s.pivot, Vector2.Scale(pivot, s.rect.size)) > .01f))
                    {
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                        PixelArtAssetPostprocessor.EnsureSheetSliced(path);
                    }
                }
                else if (PixelArtAssetPostprocessor.TryGetLateStagePivot(path, out var anchor))
                {
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (!sprite || sprite.pixelsPerUnit != 16 ||
                        Vector2.Distance(sprite.pivot, Vector2.Scale(anchor, sprite.rect.size)) > .01f)
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
            }
        }

        internal static SpriteRenderer Place(Transform parent, Sprite art, float x, float y, int order = 2,
            string layer = "Play", bool effect = false)
        {
            var r = new GameObject(art.name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(parent, false);
            r.transform.localPosition = new Vector3(x, y);
            r.transform.localScale = Vector3.one;
            r.sprite = art;
            r.sharedMaterial = effect ? Unlit : Lit;
            r.sortingLayerName = layer;
            r.sortingOrder = order;
            return r;
        }

        internal static SpriteRenderer Cue(Transform parent, Sprite frame, float x = 0, float y = 0)
        {
            var r = Place(parent, frame, x, y, 12, "Play", true);
            r.enabled = false;
            return r;
        }

        [MenuItem("Tools/EpochOfWar/Overhaul All Era 3 Stages")]
        public static void BuildAllEra3()
        {
            StRomanusStageBuilderUtility.BuildStRomanusStage();
            Prepare(PortArt);
            Upgrade(Walls, false);
            Upgrade(Harbor, true);
        }

        static void Upgrade(string path, bool port)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            ApplyUpgrade(scene, port);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException(path);
        }

        internal static void ApplyUpgrade(UnityEngine.SceneManagement.Scene scene, bool port)
        {
            // Deduplicate Global Light2Ds so URP 2D never emits duplicate global light errors
            var globals = Object.FindObjectsOfType<Light2D>(true)
                .Where(l => l.lightType == Light2D.LightType.Global)
                .ToArray();
            for (int i = 1; i < globals.Length; i++)
                Object.DestroyImmediate(globals[i].gameObject);
            // Upgrade also runs directly on previously built harbor scenes.
            if (port)
                foreach (var old in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                             .Where(t => t.name == "HarborShadowBacking").ToArray())
                    Object.DestroyImmediate(old.gameObject);
            var siege = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SiegeProgress>(true)).Single();
            var root = siege.transform;
            const string group = "Era3 V2 effects";
            if (root.Find(group)) Object.DestroyImmediate(root.Find(group).gameObject);
            var visuals = new GameObject(group).transform;
            visuals.SetParent(root, false);
            siege.port = port;
            siege.cueMaterial = Unlit;
            siege.raising = Frames(port ? PortArt + "PROP_HornV2_FlagshipFlag_Lower_12f"
                : WallArt + "PROP_ConstV2_VictoryFlag_Raise_12f");
            siege.flag.sprite = siege.raising[0];
            siege.flag.enabled = port;
            siege.flag.sharedMaterial = Lit;
            siege.sailing = Frames(PortArt + "VFX_HornV2_Fireship_12f");
            siege.warning = Frames(PortArt + "VFX_HornV2_FireshipBowLine_8f");
            siege.ship.sprite = siege.sailing[0];
            siege.sight.sprite = siege.warning[0];
            siege.ship.enabled = siege.sight.enabled = false;
            siege.ship.sortingLayerName = siege.sight.sortingLayerName = "Play";
            siege.flag.sortingLayerName = "Play";
            siege.ship.sharedMaterial = siege.sight.sharedMaterial = Unlit;
            siege.danger = Frames(port ? PortArt + "VFX_HornV2_AdmiralFireline_12f"
                : WallArt + "VFX_ConstV2_CannonMuzzleCharge_12f");
            siege.chargeEffects = Enumerable.Range(0, port ? 3 : 1).Select(_ => Cue(visuals, siege.danger[0])).ToArray();
            if (port) HarborArt(siege, visuals);
            else WallEffects(siege, visuals);

            foreach (var latch in siege.GetComponentsInChildren<SiegeLock>(true))
            {
                if (latch.fireship) continue;
                var r = latch.GetComponent<SpriteRenderer>();
                r.sharedMaterial = Lit;
                float x = latch.transform.position.x;
                if (latch.counterweight)
                {
                    r.sprite = WallProp("Counterweight_Hanging");
                    latch.open = WallProp("Counterweight_Dropped");
                    latch.releasedOffset = Vector3.down * 1.4f;
                    latch.transform.position = new Vector3(x, 1.8f);
                    // Anchor counterweight pulley visually onto grounded siege crane beam
                    var craneRig = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Era3/StageStRomanus/PROP_StRomanus_Counterweight_Rig.png");
                    if (craneRig != null)
                        Place(visuals, craneRig, x, 0f, -3);
                    else
                        Place(visuals, WallProp("StoneCoverBlock"), x, 4.6f, -3).color = new Color(0.66f, 0.58f, 0.55f);
                }
                else
                {
                    latch.transform.position = new Vector3(x, 0);
                    r.sprite = port ? PortProp("Anchor_Locked") : WallProp("GroundWinchRope_Intact");
                    latch.open = port ? PortProp("Anchor_Released") : WallProp("GroundWinchRope_Cut");
                    latch.companion = port ? Place(visuals, PortProp("DockHookBollard_Intact"), x - 2.5f, 0)
                        : Place(visuals, WallProp("WhiteRope_Intact"), x, 1.5f);
                    latch.companionOpen = port ? PortProp("DockHookBollard_Cut") : WallProp("WhiteRope_Cut");
                    var pivot = latch.bridge.transform.parent.Find("BridgeLeafPivot");
                    foreach (var old in pivot.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        if (!port || old.name.Contains("PontoonBridge")) Object.DestroyImmediate(old.gameObject);
                        else old.sharedMaterial = Lit;
                    }
                    float mid = pivot.GetComponent<BoxCollider2D>().offset.x;
                    if (port)
                    {
                        // Keep the floating pontoon on the unrotated bridge root so it stays at water level.
                        var bridgeRoot = latch.bridge.transform.parent;
                        foreach (var old in bridgeRoot.GetComponentsInChildren<SpriteRenderer>(true))
                            if (old.name.Contains("PontoonBridge")) Object.DestroyImmediate(old.gameObject);
                        float rootX = pivot.localPosition.x + mid;
                        latch.pontoon = Place(bridgeRoot, PortProp("PontoonBridge_Locked"), rootX, -1.6f, 2);
                        latch.submerged = PortProp("PontoonBridge_Submerged");
                    }
                    else
                    {
                        // The leaf is wider than one plank. Cover its ends at native size.
                        Place(pivot, WallProp("DropPlank"), 3, -1.5f, 1);
                        Place(pivot, WallProp("DropPlank"), mid * 2 - 3, -1.5f, 1);
                    }
                }
                var box = latch.GetComponent<BoxCollider2D>();
                box.offset = r.sprite.bounds.center;
                box.size = r.sprite.bounds.size;
            }
            foreach (var r in siege.GetComponentsInChildren<SpriteRenderer>(true))
            {
                r.transform.localScale = Vector3.one;
                r.drawMode = SpriteDrawMode.Simple;
                if (!r.name.Contains("StoneCoverBlock")) r.color = Color.white;
                if (r.sharedMaterial != Unlit) r.sharedMaterial = Lit;
            }
        }

        static Sprite WallProp(string name) => Single(WallArt + "PROP_ConstV2_" + name);
        static Sprite PortProp(string name) => Single(PortArt + "PROP_HornV2_" + name);

        static void WallEffects(SiegeProgress siege, Transform parent)
        {
            siege.muzzleChargeFrames = siege.danger;
            siege.trenchDustFrames = Frames(WallArt + "VFX_ConstV2_TrenchDustBurst_8f");
            siege.dropLineFrames = Frames(WallArt + "VFX_ConstV2_DropLinePreview_8f");
            siege.exitBeaconRenderer = Place(parent, WallProp("ExitBeacon_Off"), 275, 2);
            siege.exitBeaconLitFrames = Frames(WallArt + "PROP_ConstV2_ExitBeacon_Lit_8f");
            siege.dropEffects = siege.spans.Select(span =>
                Cue(parent, siege.dropLineFrames[0], span.transform.parent.position.x + 3.75f)).ToArray();
            foreach (var r in siege.GetComponentsInChildren<SpriteRenderer>(true))
                if (r.name.Contains("StoneCoverBlock"))
                {
                    r.sprite = WallProp("StoneCoverBlock");
                    r.transform.position = new Vector3(r.transform.position.x, 2);
                }
        }

        static void BuildFireship(SiegeProgress siege, Transform parent, Sprite chain)
        {
            float water = Object.FindObjectOfType<EpochOfWar.Rendering.BattlefieldStageDirector>().waterLineWorldY;
            const float gateX = 122f;
            siege.mooring = new Vector3(102f, water - .125f);
            siege.ship.transform.position = siege.mooring;
            siege.ship.enabled = true;
            siege.ship.sortingOrder = 6;
            siege.sight.sortingOrder = 7;
            siege.sight.transform.position = new Vector3(110f, water + 1f);

            var winch = Place(parent, PortProp("DockHookBollard_Intact"), 105f, 0, 6);
            winch.name = "FireshipMooringLock";
            var trigger = winch.gameObject.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = winch.sprite.bounds.center;
            trigger.size = winch.sprite.bounds.size;
            siege.mooringLock = winch.gameObject.AddComponent<SiegeLock>();
            siege.mooringLock.fireship = siege;
            siege.mooringLock.open = PortProp("DockHookBollard_Cut");
            var light = winch.gameObject.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = new Color(1f, .48f, .12f);
            light.pointLightOuterRadius = 4;
            var settings = new SerializedObject(light);
            var layers = settings.FindProperty("m_ApplyToSortingLayers");
            layers.arraySize = 1;
            layers.GetArrayElementAtIndex(0).intValue = SortingLayer.NameToID("Play");
            settings.ApplyModifiedPropertiesWithoutUndo();
            siege.mooringLock.lantern = light;

            var timber = Load<Sprite>("Assets/Art/Era1/StageAlesia/PROP_Alesia_Palisade_Wall.png");
            var gate = Place(parent, timber, gateX, 0, 8);
            gate.name = "FireshipBarricade";
            gate.gameObject.layer = LayerMask.NameToLayer("Ground");
            siege.barricade = gate.gameObject.AddComponent<BoxCollider2D>();
            siege.barricade.size = timber.bounds.size;
            siege.barricade.offset = timber.bounds.center;
            Place(gate.transform, timber, 0, water, 8);
            foreach (float y in new[] { -1f, 1.5f })
                Place(gate.transform, chain, 0, y, 9).transform.localRotation = Quaternion.Euler(0, 0, 90);
            siege.blastFrames = AssetDatabase.LoadAllAssetsAtPath(
                "Assets/Art/Era2/StageOrleans/VFX_OrleansV2_PowderBlast_12f_Sheet.png")
                .OfType<Sprite>().OrderBy(s => s.name, StringComparer.Ordinal).ToArray();
            if (siege.blastFrames.Length != 12) throw new InvalidDataException("Incomplete fireship blast");
            siege.blast = Cue(parent, siege.blastFrames[0], gateX, -.8f);
        }

        static void HarborArt(SiegeProgress siege, Transform parent)
        {
            var scene = siege.gameObject.scene;
            GoldenHornStageBuilderUtility.ClearFireshipApproach(scene);
            foreach (var shuttle in siege.GetComponentsInChildren<HarborShuttle>(true))
                Object.DestroyImmediate(shuttle.gameObject);
            foreach (var child in siege.transform.Cast<Transform>().ToArray())
                if (child.name == "Horn_Drawbridge_Chain")
                    Object.DestroyImmediate(child.gameObject);

            siege.spans = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<ShootableRopeDrawbridge>(true))
                .OrderBy(span => span.transform.position.x).ToArray();
            var anchors = siege.GetComponentsInChildren<SiegeLock>(true).OrderBy(a => a.transform.position.x).ToArray();
            if (siege.spans.Length != 2 || anchors.Length != siege.spans.Length)
                throw new InvalidDataException("Golden Horn needs two canal bridges and their anchors.");
            for (int i = 0; i < siege.spans.Length; i++)
            {
                siege.spans[i].slot = i;
                siege.spans[i].siege = siege;
                anchors[i].bridge = siege.spans[i];
            }
            BuildFireship(siege, parent, Single("StageGoldenHorn/PROP_Horn_Drawbridge_Chain"));
            foreach (var r in siege.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (r.name != "HornV2_CargoShip_Deck") continue;
                r.transform.localScale = Vector3.one;
                r.drawMode = SpriteDrawMode.Simple;
                // Always derive the deck height from the collider, including on repeat builds.
                var platform = r.transform.parent.GetComponent<BoxCollider2D>();
                var p = platform.transform.TransformPoint(platform.offset + Vector2.up * (platform.size.y / 2));
                if (p.x >= 88 && p.x <= 136)
                {
                    // The platform owns the collider, its child only draws the hull.
                    Object.DestroyImmediate(platform.gameObject);
                    continue;
                }
                if (p.y < 3)
                {
                    r.sprite = PortProp("ShuttleBarge");
                    r.transform.position = new Vector3(p.x, 2.5f - 1.375f);
                    continue;
                }
                r.sprite = PortProp("CargoShip_Deck");
                // The painted walking surface is sixteen pixels above the bottom edge.
                r.transform.position = new Vector3(p.x, p.y - 1);
                Place(parent, PortProp("CargoShip_HullLower"), p.x, p.y - 5, 0);
            }
            foreach (var span in siege.spans)
                if (span.transform.parent.position.x > 136)
                    Place(parent, PortProp("DemoBuoy"), span.transform.parent.position.x + 8.75f, -.5f);
        }
    }
}

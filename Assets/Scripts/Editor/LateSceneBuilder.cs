using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using EpochOfWar.Player;
using EpochOfWar.Rendering;
using EpochOfWar.Combat;
using EpochOfWar.Core;
using Object = UnityEngine.Object;

namespace EpochOfWar.Editor
{
 public static class LateSceneBuilder
 {
    const string RootArt = "Assets/Art/Era4/";
    static Transform terrain, props, enemies;
    static CampaignField field;
    static Material lit, unlit;
    static CampaignSwitch Switch(SpriteRenderer r,int action,string released)
    {
        var c=r.gameObject.AddComponent<BoxCollider2D>();
        c.isTrigger=true;c.size=new Vector2(1.7f,2.4f);c.offset=new Vector2(0,1.2f+r.sprite.bounds.min.y);
        var item=r.gameObject.AddComponent<CampaignSwitch>();
        item.owner=field;item.action=action;item.released=Frames(released)[0];
        return item;
    }
    static string PathIn(string folder, string stem)
    {
        string path = RootArt + folder + "/" + stem + ".png";
        if (!File.Exists(path)) throw new FileNotFoundException("Missing Era 4 sprite", path);
        return path;
    }

    static string PathOf(string part)
    {
        if (part.StartsWith("ENM_E4_")) return PathIn("Enemies", part);
        if (part.StartsWith("BOSS_E4_")) return PathIn("BossWaterloo", part);
        if (part.StartsWith("VFX_E4_")) return PathIn("VFX", part);
        if (part.Contains("Farm")) return PathIn("StageLaHayeSainte", part);
        if (part.Contains("IronBridge")) return PathIn("StageIronBridge", part);
        if (part.Contains("Waterloo")) return PathIn("StageWaterloo", part);
        throw new ArgumentException("Unknown Era 4 sprite " + part);
    }
    static Sprite[] Frames(string part)
    {
        var p=PathOf(part);
        if (PixelArtAssetPostprocessor.TryGetLateStagePivot(p, out var pivot) &&
            AssetImporter.GetAtPath(p) is TextureImporter importer && importer.spritePivot != pivot)
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
        if (p.EndsWith("_Sheet.png"))
        {
            if (AssetImporter.GetAtPath(p) is TextureImporter sheet && sheet.spriteImportMode != SpriteImportMode.Multiple)
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            PixelArtAssetPostprocessor.EnsureSheetSliced(p);
        }
        var frames=AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>().OrderBy(s=>s.name).ToArray();
        int expected = !p.EndsWith("_Sheet.png") ? 1 : p.Contains("_16f_") ? 16 : p.Contains("_12f_") ? 12 : 8;
        if(frames.Length != expected) throw new Exception("Invalid frames "+p+" count="+frames.Length);
        return frames;
    }
    static GameObject Node(string name,Transform parent,float x,float y)
    {
        var o=new GameObject(name);
        o.transform.SetParent(parent,false);
        o.transform.position=new Vector3(x,y,0);
        return o;
    }
    static SpriteRenderer Art(string part,float x,float y,int order=-5,Transform parent=null)
    {
        var s=Frames(part)[0];
        var r=Node(part,parent?parent:props,x,y-s.bounds.min.y).AddComponent<SpriteRenderer>();
        r.sprite=s;
        r.sharedMaterial=part.StartsWith("BG_Sky_") || part.StartsWith("VFX_") ? unlit : lit;
        r.transform.localScale=Vector3.one;
        r.sortingLayerName="Play";
        r.sortingOrder=order;
        return r;
    }
    static void Floor(string tile,float start,float end,float y=0,bool oneWay=false,float? visualStart=null,float? visualEnd=null)
    {
        var size = Frames(tile)[0].bounds.size;
        float width=size.x;
        float drawStart=visualStart??start, drawEnd=visualEnd??end;
        var root=Node(tile+" "+start,terrain,0,0);
        for(float x=drawStart;x<drawEnd;x+=width)
        {
            float span = Mathf.Min(width, drawEnd - x);
            var view = Art(tile, x + span / 2, y - size.y, -3, root.transform);
            // Keep the walkable edge aligned to the collider and expose the space below.
            float height = oneWay ? .55f : size.y;
            view.transform.localScale = new Vector3(span / width, height / size.y, 1);
            view.transform.position = new Vector3(x + span / 2, y - view.sprite.bounds.max.y * height / size.y);
            if (tile == "TILE_IronBridge_Deck" && !oneWay)
            {
                // Visual only. Extend the solid plates down to the skirt without closing either gap.
                var girder = Art(tile, x + span / 2, 0, -12, root.transform);
                girder.sortingLayerName = "PlayBack";
                girder.color = new Color(.28f, .31f, .38f);
                girder.transform.localScale = new Vector3(span / width, 1.6f / size.y, 1);
                girder.transform.position = new Vector3(x + span / 2, -1.35f - girder.sprite.bounds.max.y * girder.transform.localScale.y);
            }
            if (oneWay)
            {
                view.sortingLayerName = "PlayBack";
                view.sortingOrder = 5;
            }
        }
        root.layer=oneWay?11:10;
        var c=root.AddComponent<BoxCollider2D>();
        c.offset=new Vector2((start+end)/2,y-.25f);
        c.size=new Vector2(end-start,.5f);
        if (oneWay)
        {
            c.usedByEffector = true;
            var platform = root.AddComponent<PlatformEffector2D>();
            platform.useOneWay = true;
            platform.useOneWayGrouping = true;
            platform.surfaceArc = 160f;
        }
    }

    static void IronStairs(Vector2 foot)
    {
        Floor("PROP_IronBridge_SideCatwalk", foot.x - 2, foot.x + 2, foot.y + 1.5f, oneWay: true);
        var stair = Art("PROP_IronBridgeV7_IronStair", foot.x, foot.y, 4, terrain);
        stair.sortingLayerName = "PlayBack";
        stair.transform.localScale = Vector3.one * (3f / stair.sprite.bounds.size.y);
        stair.flipX = true;
    }

    static void Loft(string tile, int start, int end)
    {
        Floor(tile, start, end, 3, oneWay: true);
        Floor("TILE_Farm_GranaryFloor", start - 3, start + 3, 1.5f, oneWay: true);
        // Reuse the riveted timber as upright beams with their feet on the cobbles.
        void Post(float x, float height)
        {
            var beam = Art("TILE_Farm_GranaryFloor", x, 0, 3, terrain);
            beam.name = "Timber support";
            beam.sortingLayerName = "PlayBack";
            beam.transform.localScale = new Vector3(height / beam.sprite.bounds.size.x, .5f, 1);
            beam.transform.rotation = Quaternion.Euler(0, 0, 90);
            beam.transform.position += new Vector3(x - beam.bounds.center.x, -beam.bounds.min.y);
        }
        Post(start - 2.5f, 1.5f);
        for (float x = start + .5f; x < end - 1; x += 6) Post(x, 3);
        Post(end - .5f, 3);
    }
    static readonly string[] prefixes={"LineInfantry","Bayonet","FlagBearer","Grenadier","Elite_GuardOfficer","Elite_BridgeCommander"};
    static readonly string[] attacks={"Attack","Attack","RaiseFlag","Attack","GrenadeVolley","FlagCommand"};
    static void Group(int wave,float start,string types,float y=0)
    {
        foreach(char n in types)
        {
            int k = n switch
            {
                'S' => CampaignFighter.Sapper, 'V' => CampaignFighter.Voltigeur,
                'R' => CampaignFighter.Rocketeer, _ => n - '0'
            };
            string unit = n switch { 'S' => "Sapper", 'V' => "Voltigeur", 'R' => "Rocketeer", _ => prefixes[k] };
            string id = "ENM_E4_" + unit + "_";
            Sprite[] Clip(string action, int frames = 12) => Frames($"{id}{action}_{frames}f_Sheet");
            var go=Node("Wave "+wave+" "+unit,enemies,start,y);
            go.layer=9;
            var r=go.AddComponent<SpriteRenderer>();r.sortingLayerName="Play";r.sortingOrder=4;
            r.flipX=true;
            var a=go.AddComponent<CampaignFighter>();
            a.kind=k; a.wave=wave;
            a.idle=Clip("Idle"); a.walk=Clip("Walk");
            r.sharedMaterial = lit;
            a.hit=Clip(k < 0 ? "Attack" : attacks[k], k >= 4 ? 16 : 12);
            if (k == 2 || k == 5) a.command = a.hit;
            if (k < 4) a.hurt = Clip("Hurt");
            a.death=Clip("Death", k >= 4 ? 16 : 12);
            if (k >= 4)
            {
                a.stagger=Clip("Stagger");
                a.charge=Clip(k == 4 ? "SaberStrike" : "SaberSlash", k == 4 ? 12 : 16);
            }
            r.sprite=a.idle[0];
            var box=go.GetComponent<BoxCollider2D>();box.isTrigger=false;
            var body=go.GetComponent<Rigidbody2D>();
            body.gravityScale=3.2f;body.constraints=RigidbodyConstraints2D.FreezeRotation;
            body.collisionDetectionMode=CollisionDetectionMode2D.Continuous;
            box.size=new Vector2(1.5f,k>=4?3.7f:2.6f);box.offset=Vector2.up*box.size.y/2;
            start+=4;
        }
    }
    internal static Sprite[] SharedFrames(string path, int count)
    {
        var frames = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/" + path + ".png")
            .OfType<Sprite>().OrderBy(s => s.name).ToArray();
        if (frames.Length != count) throw new InvalidOperationException(path);
        return frames;
    }

    static CampaignEffects Effects()
    {
        const string sheet = "VFX_E4_MusketTracer_8f_Sheet";
        return new CampaignEffects
        {
            unlit = unlit,
            tracer = Frames(File.Exists(RootArt + "VFX/" + sheet + ".png") ? sheet : "VFX_E4_MusketTracer"),
            glint = Frames("VFX_E4_SniperGlint_8f_Sheet"),
            rocket = Frames("VFX_E4_CongreveRocket_8f_Sheet"),
            fireBurst = SharedFrames("Era2/StageOrleans/VFX_OrleansV2_PowderBlast_12f_Sheet", 12),
            muzzle = Frames("VFX_E4_MuzzleFlash_8f_Sheet"),
            single = Frames("VFX_E4_FlagTelegraph_Single_12f_Sheet"),
            dual = Frames("VFX_E4_FlagTelegraph_Double_12f_Sheet"),
            ring = Frames("VFX_E4_ArtilleryRing_12f_Sheet"),
            crater = Frames("VFX_E4_MudCrater")[0],
            wood = Frames("VFX_E4_DebrisWood_8f_Sheet"),
            stone = Frames("VFX_E4_DebrisStone_8f_Sheet"),
            grenade = SharedFrames("Era3/StageTheodosian/VFX_Const_Cannonball_8f_Sheet", 8)
        };
    }

    static void Waterloo(GameObject hero, Camera camera)
    {
        Floor("TILE_Waterloo_MudSlope",0,40,visualStart:-4f,visualEnd:46f);
        var backing = Node("Waterloo earth backing", terrain, 21, -.275f).AddComponent<SpriteRenderer>();
        backing.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Era1/StageGate2/FX_Pixel_Particle.png");
        backing.sharedMaterial = unlit;
        backing.sortingLayerName = "PlayBack";
        backing.sortingOrder = -25;
        backing.color = new Color(.20f, .14f, .10f);
        var pixel = backing.sprite.bounds;
        backing.transform.localScale = new Vector3(50f / pixel.size.x, .55f / pixel.size.y, 1);
        backing.transform.position -= backing.transform.TransformVector(pixel.center);

        var go = Node("Marshal Ney", enemies, 26, 0);
        go.layer = 9;
        var ney = go.AddComponent<WaterlooBossController>();
        ney.hero = hero.GetComponent<HeroVitalsAndFervor>();
        ney.effects = Effects();
        ney.storm = ambientLight;
        ney.batteries = batteryLights;
        ney.batteryFlashes = batteryLights.Select(light =>
        {
            var flash = Art("VFX_E4_MuzzleFlash_8f_Sheet", light.transform.position.x, 0, 3, light.transform);
            flash.sortingLayerName = "PlayBack";
            flash.transform.localPosition = -flash.sprite.bounds.center;
            flash.flipX = light.transform.position.x > 20;
            flash.enabled = false;
            return flash;
        }).ToArray();
        ney.sightline = Frames("VFX_E4_GroundSightline_8f_Sheet");
        Sprite[] Clip(string suffix) => Frames("BOSS_E4_MarshalNey_" + suffix + "_Sheet");
        ney.idle = Clip("Idle_12f");
        ney.walk = Clip("Walk_12f");
        ney.singleFlagOrder = Clip("SingleFlagOrder_16f");
        ney.doubleFlagOrder = Clip("DoubleFlagOrder_16f");
        ney.saberCharge = Clip("SaberCharge_16f");
        ney.stagger = Clip("Stagger_12f");
        ney.death = Clip("Death_16f");
        var view = go.GetComponent<SpriteRenderer>();
        view.sprite = ney.idle[0];
        view.flipX = true;
        view.sharedMaterial = lit;
        view.sortingLayerName = "Play";
        view.sortingOrder = 4;
        var box = go.GetComponent<BoxCollider2D>();
        box.size = new Vector2(1.5f,3.7f);
        box.offset = Vector2.up * box.size.y / 2;
        var body = go.GetComponent<Rigidbody2D>();
        body.gravityScale = 3.2f;
        body.freezeRotation = true;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        ney.earthworks = new[]{11,33}.Select(x => Art("PROP_Waterloo_Earthwork",x,0).transform).ToArray();
        const string line = "PROP_Waterloo_BgInfantryLine_12f_Sheet";
        ney.infantryVolley = Frames(line);
        ney.infantry = new[]{4,12,20,28,36}.Select(x => Art(line,x,2,-20)).ToArray();
        foreach (var row in ney.infantry) row.sortingLayerName = "PlayBack";
        ney.woodenCart = Art("PROP_Farm_WoodenCart_Intact",20,0).transform;
        ney.cartIntact = ney.woodenCart.GetComponent<SpriteRenderer>().sprite;
        ney.cartCracked = Frames("PROP_Farm_WoodenCart_Cracked")[0];
        ney.cartDestroyed = Frames("PROP_Farm_WoodenCart_Destroyed")[0];
        var pole = Art("PROP_Waterloo_FlagPole_Single",30.5f,0);
        ney.flagSingle = pole.sprite;
        ney.flagDouble = Frames("PROP_Waterloo_FlagPole_Double")[0];
        ney.flag = Switch(pole,5,"PROP_Waterloo_FlagPole_Cut");
        ney.flag.boss = ney;

        var intro = new SerializedObject(go.AddComponent<BossIntroDirector>());
        intro.FindProperty("heroTransform").objectReferenceValue = hero.transform;
        intro.FindProperty("mainCamera").objectReferenceValue = camera;
        intro.FindProperty("customBossBehaviour").objectReferenceValue = ney;
        intro.FindProperty("combatCameraX").floatValue = 20f;
        intro.FindProperty("triggerX").floatValue = 10f;
        intro.FindProperty("panTargetPos").vector2Value = new Vector2(26,4.2f);
        intro.FindProperty("introLocPrefix").stringValue = "boss.boss_e4_marshal_ney.intro.";
        intro.FindProperty("battleSubtitle").stringValue = "1815 年 6 月 18 日 · 滑铁卢 · 圣让山高地";
        intro.FindProperty("bossTitlePrimary").stringValue = "米歇尔·内伊 · 帝国近卫军元帅";
        intro.FindProperty("bossTitleSecondary").stringValue = "勇者中的勇者 · 红发雄狮";
        intro.FindProperty("quoteText").stringValue = "“近卫军宁死不降——全线突击！”";
        intro.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Loop(Transform parent, Sprite[] frames, float x, float y, float fps, float alpha, int order)
    {
        var view = Node(frames[0].name,parent,x,y).AddComponent<SpriteRenderer>();
        view.sprite = frames[0];
        view.sortingLayerName = "PlayBack";
        view.sortingOrder = order;
        view.sharedMaterial = unlit;
        view.color = new Color(1,1,1,alpha);
        var loop = view.gameObject.AddComponent<AnimatedSpriteLoop2D>();
        loop.targetRenderer = view;
        loop.frames = frames;
        loop.framesPerSecond = fps;
        loop.initialPhaseOffset = Mathf.Repeat(x * .625f + y, frames.Length);
    }

    static Light2D ambientLight;
    static Light2D[] batteryLights;

    internal static void Clouds(Transform sky, bool dusk)
    {
        var sprite = SharedFrames(dusk ? "Era2/StageBurningKeep/BG_Clouds_AcreV5_DuskSmoke" :
            "Era2/StageAgincourt/BG_Clouds_AgincourtV5_StormBanks", 1)[0];
        var drift = Node("Drifting battle clouds",sky,0,0).AddComponent<DriftingCloudLayer>();
        drift.tileWidthUnits = sprite.rect.width / sprite.pixelsPerUnit;
        drift.driftSpeedUnitsPerSec = dusk ? .55f : .85f;
        for (int i = -1; i <= 2; i++)
        {
            var r = Era3OverhaulBuilderUtility.Place(drift.transform, sprite, 20 + i * drift.tileWidthUnits,
                7, 2, "Sky", true);
            r.color = new Color(1,1,1,.68f);
        }
    }

    internal static void LightLayers(Light2D light)
    {
        var so = new SerializedObject(light);
        var targets = so.FindProperty("m_ApplyToSortingLayers");
        string[] names = {"BG3","BG2","PlayBack","Play","PlayFront"};
        targets.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            targets.GetArrayElementAtIndex(i).intValue = SortingLayer.NameToID(names[i]);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static readonly int[] BridgeLamps = { 15, 30, 72, 136, 152, 195, 227, 263 };
    static readonly int[] FarmLamps = { 110, 138, 161 };

    static void Setpieces(Transform env, bool farm, bool bridge)
    {
        SpriteRenderer Back(string key, float x, float y = 0)
        {
            var r = Art("PROP_" + key, x, y, 0, env);
            r.sortingLayerName = "PlayBack";
            return r;
        }
        void Frame(string key, float x)
        {
            var r = Art("PROP_" + key, x, 0, 12, env);
            r.sortingLayerName = "PlayFront";
            r.color = new Color(1,1,1,bridge ? .45f : farm ? .32f : .24f);
        }
        var sway = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_QuantizedBanner.mat");
        void Bunker(int x, float y = 0)
        {
            var cover = Back("WaterlooV7_SandbagBunker", x, y);
            cover.transform.SetParent(props, true);
        }
        if (farm)
        {
            Back("FarmV7_StoneGateway", 18);
            Back("Farm_OrchardGate", 74);
            Back("WaterlooV7_OakEagleBanner", 32).sharedMaterial = sway;
            Bunker(51);
            Back("FarmV7_StoneWell", 130);
            Back("FarmV7_StoneGateway", 169);
            Back("WaterlooV7_AmmoCaisson", 196);
            Back("WaterlooV7_SpikedPalisade", 186);
            Back("Waterloo_FieldCannon", 246);
            Bunker(232);
            Back("Farm_CourtyardFlag_Up", 22).sharedMaterial = sway;
            Back("Farm_WindmillTower", 42);
            Loop(env, Frames("PROP_Farm_WindmillBlades_8f_Sheet"), 42, 5.75f, 8, 1, 1);
            var hay = Frames("PROP_Farm_HaystackFire_8f_Sheet");
            foreach (int x in new[] { 38, 79, 183, 236 })
                Loop(env, hay, x, -hay[0].bounds.min.y, 12, 1, 2);
            foreach (int x in FarmLamps) Back("IronBridgeV7_GasLamp", x);
            var flame = SharedFrames("Era1/PropsAnim/VFX_BrazierFire_16f_Sheet", 16);
            foreach (int x in new[] { 211, 236 })
            {
                Back("Farm_BurningBarn", x);
                Loop(env, flame, x - 1, 3.8f - flame[0].bounds.min.y, 14, 1, 2);
                Loop(env, flame, x + 2, 2 - flame[0].bounds.min.y, 12, 1, 2);
            }
            foreach (int x in new[] { 192, 221, 250 }) Back("Waterloo_ChevalDeFrise", x);
            foreach (int x in new[] { 181, 231, 260 }) Frame("Farm_ForePillar", x);
        }
        else if (bridge)
        {
            foreach (int x in BridgeLamps) Back("IronBridgeV7_GasLamp", x);
            foreach (int x in new[] { 21, 58, 87, 108, 143, 172, 199, 250 }) Back("IronBridge_GantryArch", x);
            foreach (int x in new[] { 101, 124, 158, 192 }) Frame("IronBridge_ForeGirder", x);
            foreach (int x in new[] { 40, 155, 221, 255 }) Back("IronBridge_SteelPlate", x);
            foreach (int x in new[] { 62, 112 }) Back("IronBridge_BlastBarrier", x, -3);
            foreach (int x in new[] { 114, 205, 239 }) Back("IronBridge_SteamLamp", x);
            foreach (int x in new[] { 213, 253 }) Back("IronBridge_FlagStand_Up", x);
        }
        else
        {
            foreach (int side in new[] { 1, -1 })
            {
                float Flank(float inset) => side > 0 ? inset : 40 - inset;
                Back("WaterlooV7_SpikedPalisade", Flank(1));
                Back("WaterlooV7_OakEagleBanner", Flank(3)).sharedMaterial = sway;
                Back("WaterlooV7_AmmoCaisson", Flank(8.5f)).sortingOrder = 2;
                Back("Waterloo_FieldCannon", Flank(5)).flipX = side > 0;
                Back("WaterlooV7_SandbagBunker", Flank(6)).sortingOrder = -1;
                Back("Waterloo_ChevalDeFrise", Flank(1.5f)).sortingOrder = -2;
                Frame("Farm_ForePillar", Flank(1));
            }
        }
    }

    static void EnvironmentFor(Camera camera, string stage, int length, bool bridge, bool farm)
    {
        var env = new GameObject("Environment_" + stage).transform;
        var director = env.gameObject.AddComponent<BattlefieldStageDirector>();
        director.trackedCamera = camera;
        director.waterReflectionEnabled = director.autoFireSalvos = false;
        string[] layers = bridge ? new[]{"BG_Sky_IronBridgeStorm","BG3_IronBridge_MistyValley","BG2_IronBridge_DistantTruss"} :
            farm ? new[]{"BG_Sky_FarmOvercast","BG3_Farm_WaterlooRidge","BG2_Farm_OrchardWalls"} :
            new[]{"BG_Sky_WaterlooStorm","BG3_Waterloo_SmokeRidge","BG2_Waterloo_ReverseSlope"};
        director.parallaxLayers = new BattlefieldStageDirector.ParallaxLayerBinding[3];
        for (int i = 0; i < layers.Length; i++)
        {
            var band = Node(layers[i],env,0,0).transform;
            float factor = i == 0 ? 0f : i == 1 ? .18f : farm ? .9f : bridge ? .8f : .45f;
            director.parallaxLayers[i] = new BattlefieldStageDirector.ParallaxLayerBinding {
                label = layers[i], layerRoot = band, parallaxFactorX = factor, parallaxFactorY = i == 2 ? 1 : 0
            };
            // Tile across the entire stage width + generous margins so neither EditMode nor PlayMode ever hits void
            // At camera x the BG2 sample is 20 + (x - 20) * factor.
            // Align 40-unit panel seams with the two crossings in each route.
            for (int x = i == 2 ? -20 : -40; x <= length + 80; x += 40)
            {
                float yPos = i == 0
                    ? (farm ? -2.6f : -3.4f)
                    : i == 1
                        ? (bridge ? -3.4f : -0.8f)
                        : -.15f;
                string key = layers[i];
                if (i == 2)
                {
                    void Depth(string backdrop, int order, float alpha)
                    {
                        var depth = Art(backdrop, x, yPos, order, band);
                        depth.sortingLayerName = "BG2";
                        depth.color = new Color(1, 1, 1, alpha);
                    }
                    if (farm)
                    {
                        if (x >= 160) key = "BG2_Farm_Zone3_Breach";
                        else if (x >= 100) key = "BG2_FarmV7_FortressCourtyard";
                        else if (x >= 60) key = "BG2_Farm_Zone2_Courtyard";
                    }
                    else if (bridge)
                    {
                        if (x >= 340)
                        {
                            key = "BG2_IronBridge_Zone2_Foundry";
                            Depth("BG2_IronBridge_DistantTruss", -97, .30f);
                        }
                        else if (x >= 140)
                        {
                            key = "BG2_IronBridgeV7_ViaductFoundry";
                            if (x >= 220)
                                Depth("BG2_IronBridge_DistantTruss", -97, .28f);
                        }
                    }
                    else
                    {
                        key = "BG2_WaterlooV7_SunkenRidge";
                        Depth("BG2_Waterloo_RidgeBattery", -97, .42f);
                        Depth("BG2_Waterloo_ReverseSlope", -96, .34f);
                    }
                }
                var panel = Art(key, x, yPos, -100+i, band);
                panel.sortingLayerName = i == 0 ? "Sky" : i == 1 ? "BG3" : "BG2";
            }
        }

        Clouds(director.parallaxLayers[0].layerRoot, false);
        Setpieces(env, farm, bridge);

        // Camera-attached clean pixel rain ParticleSystem (follows camera across full 280m, zero tile-grid smudges)
        var oldRain = camera.transform.Find("Era4RainParticles");
        if (oldRain) Object.DestroyImmediate(oldRain.gameObject);
        var rainGo = new GameObject("Era4RainParticles");
        rainGo.transform.SetParent(camera.transform, false);
        rainGo.transform.localPosition = new Vector3(0f, 10f, 10f);
        var ps = rainGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 1.4f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
        main.startColor = farm ? new Color(0.76f, 0.82f, 0.90f, 0.32f) : new Color(0.68f, 0.78f, 0.92f, 0.48f);
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = -3.8f;
        vel.y = -18.5f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(44f, 1f, 0.1f);
        var emission = ps.emission;
        emission.rateOverTime = farm ? 70f : 150f;
        var psr = ps.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.lengthScale = 6f;
        psr.sharedMaterial = unlit;
        psr.sortingLayerName = "PlayFront";
        psr.sortingOrder = 18;
        if (!farm)
        {
            var smoke = SharedFrames("Era3/StageTheodosian/VFX_Const_GunpowderSmoke_12f_Sheet",12);
            var drift = Node("Rolling smoke",director.parallaxLayers[2].layerRoot,0,0)
                .AddComponent<DriftingCloudLayer>();
            drift.tileWidthUnits = 16;
            drift.driftSpeedUnitsPerSec = bridge ? .5f : 1.1f;
            for (int x = -24; x <= length + 40; x += 8)
                Loop(drift.transform,smoke,x,3+x%16*.25f,7,bridge?.35f:.52f,-18);
        }

        var ambient = Node("Overcast",env,0,0).AddComponent<Light2D>();
        ambient.lightType = Light2D.LightType.Global;
        ambient.color = farm ? new Color(.83f,.87f,.93f) : bridge ? new Color(.57f,.68f,.83f) : new Color(.62f,.66f,.77f);
        ambient.intensity = farm ? .94f : .82f;
        ambientLight = ambient;
        if (bridge) field.storm = ambient;
        batteryLights = new Light2D[2];
        int[] points = farm ? new[]{14,38,61,79,88,110,138,161,183,211,236,255} :
            bridge ? new[]{15,30,51,72,98,118,151,175,195,227,263,277} :
            new[]{2,5,9,12,15,18,22,25,28,31,35,38};
        var glows = new System.Collections.Generic.List<Light2D>();
        for (int i = 0; i < points.Length; i++)
        {
            bool cool = farm ? i == 0 || i == 2 : bridge ? points[i] == 51 : i % 3 == 0;
            bool lamp = farm ? FarmLamps.Contains(points[i]) : bridge && BridgeLamps.Contains(points[i]);
            var light = Node(cool ? "Storm light" : farm ? "Farm lamp" : bridge ? "Furnace" : "Artillery glow",
                env,points[i],cool?7:2).AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            if (lamp) light.transform.position = new Vector3(points[i], 4.25f);
            light.color = cool ? new Color(.52f,.71f,1) : lamp ? new Color(1,.72f,.32f) :
                new Color(1,farm?.59f:.42f,.16f);
            light.intensity = cool ? .48f : farm ? .85f : 1.25f;
            light.pointLightInnerRadius = .65f;
            light.pointLightOuterRadius = cool ? 12 : farm ? 6 : 5;
            if (!farm && !bridge && (points[i] == 5 || points[i] == 35))
            {
                bool left = points[i] == 5;
                light.transform.position = new Vector3(left ? 7 : 33, 2);
                batteryLights[left ? 0 : 1] = light;
            }
            else if (!cool) glows.Add(light);
            if (bridge && points[i] == 277)
            {
                field.beaconGlow = light.gameObject;
                light.name = "Exit beacon glow";
                light.gameObject.SetActive(false);
            }
        }
        director.flickeringBraziers = glows.ToArray();
        foreach (var light in env.GetComponentsInChildren<Light2D>(true))
            LightLayers(light);

        // Warm shadowed earth/masonry subsurface strictly BELOW the walkable floor (NEVER flipY on top-pivoted ground tiles!)
        string soil = bridge ? "TILE_IronBridge_MudTrench" : farm ? "TILE_Farm_CobbleGround" : "TILE_Waterloo_MudSlope";
        Color subColor = bridge ? new Color(0.30f, 0.33f, 0.40f) : farm ? new Color(0.46f, 0.41f, 0.38f) : new Color(0.36f, 0.29f, 0.28f);
        var skirt = Node("Ground skirt",terrain,0,0).transform;
        float topStart = bridge ? -5.9f : farm ? -5.8f : -3.55f;
        float stepY = bridge ? 2.4f : farm ? 2.8f : 2.15f;
        for (int x = -15; x <= length + 25; x += 10)
        {
            for (float y = topStart; y >= -15f; y -= stepY)
            {
                var sub = Art(soil, x, y, -22, skirt);
                sub.color = subColor;
            }
        }
    }

    [MenuItem("EpochOfWar/Build Era 4 Scenes")]
    public static void Build()
    {
        lit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_QuantizedLitSprite.mat");
        unlit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MAT_PixelUnlit.mat");
        if (!lit || !unlit) throw new InvalidOperationException("Missing battlefield materials");
        foreach(string name in new[]{"Era4_LaHayeSainte","Era4_IronBridgeTrench","Era4_Boss_Waterloo"})
        {
            string path = "Assets/Scenes/" + name + ".unity";
            var scene = EditorSceneManager.OpenScene(path);
            // Each stage keeps its own HUD, camera, player and checkpoint references.
            // Never open or resave another era as a template.
            var roots=scene.GetRootGameObjects();
            GameObject Root(string part)=>roots.First(g=>g.name.StartsWith(part));
            var hero=Root("Hero_");
            var camera=Root("Main Camera");
            var rig=camera.GetComponent<PixelSafeCameraRig>();
            var old=Root("Landmarks");
            if (!old.transform.Find(name+"_Start") || !old.transform.Find("ArrowQuiver_1"))
                throw new InvalidOperationException("Missing checkpoint template in " + path);
            foreach (var handler in Object.FindObjectsByType<KillZoneRespawnHandler>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (handler && handler.gameObject.scene == scene)
                    Object.DestroyImmediate(handler.gameObject);
            foreach (var root in roots)
            {
                if (!root) continue;
                if (root.name.StartsWith("KillZone") || root.name == "Terrain" || root.name == "Encounters" ||
                    root.name == name || root.name == "Horizon" ||
                    root.name.StartsWith("Environment_") || root.name.StartsWith("GlobalLight2D_"))
                    Object.DestroyImmediate(root);
            }
            // Guarantee zero leftover Global Light2Ds before EnvironmentFor adds the single era Global Light2D
            foreach (var oldGlobal in Object.FindObjectsOfType<Light2D>(true)
                         .Where(l => l.lightType == Light2D.LightType.Global)
                         .ToArray())
                Object.DestroyImmediate(oldGlobal.gameObject);
            bool farm=name.Contains("Haye"),bridge=name.Contains("Bridge");
            int length=farm?260:bridge?280:40;
            terrain=new GameObject("Terrain").transform;
            props=new GameObject("Landmarks").transform;
            enemies=new GameObject("Encounters").transform;
            field = null;
            if (farm || bridge)
            {
                field = new GameObject(name).AddComponent<CampaignField>();
                field.hero = hero.GetComponent<HeroVitalsAndFervor>();
                field.length = length;
                field.bridge = bridge;
                field.farm = farm;
                field.effects = Effects();
            }
            foreach(var t in old.GetComponentsInChildren<Transform>(true).Where(t=>t.name==name+"_Start"||t.name=="ArrowQuiver_1").ToArray())
            {
                t.SetParent(props,true);
                bool quiver = t.name == "ArrowQuiver_1";
                float startX = bridge ? (quiver ? 16.5f : 11.0f) : (quiver ? 9.5f : 3.5f);
                t.position = Vector3.right * startX;
                if (length > 40)
                {
                    var copy = Object.Instantiate(t,Vector3.right * ((bridge?142:64) + (quiver?6:0)),Quaternion.identity,props);
                    if (quiver) copy.name = "ArrowQuiver_2";
                }
            }
            foreach(var shrine in props.GetComponentsInChildren<AresStatueSavepoint>(true))
            {
                shrine.name=name+(shrine.transform.position.x<20?"_Start":"_Mid");
                var sr=shrine.GetComponent<SpriteRenderer>();sr.sortingLayerName="Play";sr.sortingOrder=-1;
                var so=new SerializedObject(shrine);
                so.FindProperty("stageId").stringValue=name;
                so.FindProperty("checkpointId").stringValue=shrine.name;
                var socket=(Transform)so.FindProperty("brazierAnchor").objectReferenceValue;
                if(socket){
                    var fire=Object.Instantiate(socket.parent,props);
                    fire.position=shrine.transform.position+Vector3.right*2.1f;
                    var flame=fire.GetChild(socket.GetSiblingIndex());
                    foreach (var renderer in fire.GetComponentsInChildren<SpriteRenderer>(true))
                    {
                        renderer.sortingLayerName = "Play";
                        renderer.sortingOrder = Mathf.Min(4,renderer.sortingOrder);
                    }
                    so.FindProperty("brazierFireObject").objectReferenceValue=flame.gameObject;
                    so.FindProperty("brazierAnchor").objectReferenceValue=flame;
                    so.FindProperty("brazierPointLight").objectReferenceValue=fire.GetComponentInChildren<UnityEngine.Rendering.Universal.Light2D>(true);
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Object.DestroyImmediate(old);
            hero.transform.position=new Vector3(6,.06f,0);
            Era4HeroWiringUtility.WireEra4HeroMovesets(hero);
            float camY = bridge ? 3.6f : 3.9f;
            rig.minCameraPos=new Vector2(20,camY);
            rig.maxCameraPos=new Vector2(length-20,camY);
            rig.baseGroundCameraY=camY;
            camera.transform.position=new Vector3(20,camY,-10);
            EnvironmentFor(camera.GetComponent<Camera>(), name, length, bridge, farm);
            for(int i=0;i<2;i++){
                var wall=Node("Boundary",terrain,i==0?-.5f:length+.5f,2);
                wall.layer=10;wall.AddComponent<BoxCollider2D>().size=new Vector2(1,30);
            }
            if(farm){
                Floor("TILE_Farm_CobbleGround", 0, 260);
                Loft("TILE_Farm_GranaryFloor", 86, 110);
                Loft("TILE_Farm_BarnRoof", 202, 226);
                foreach(int x in new[]{14,46,76,144,182,213,241})Art("PROP_Farm_StoneWall",x,0);
                foreach (int x in new[]{28,57,97,128,169,225}) Art("PROP_Farm_LowWall",x,0);
                field.eastFence = Art("PROP_Farm_EastFence_Closed",178,0);
                field.eastFence.gameObject.layer = 10;
                var fenceBox = field.eastFence.gameObject.AddComponent<BoxCollider2D>();
                fenceBox.size = field.eastFence.sprite.bounds.size;
                fenceBox.offset = field.eastFence.sprite.bounds.center;
                field.fenceDown = Frames("PROP_Farm_EastFence_Lowered")[0];
                field.lowerFlag = Frames("PROP_Farm_CourtyardFlag_Lower_12f_Sheet");
                field.wood=Art("PROP_Farm_WoodenCart_Intact",115,0);
                Switch(Art("PROP_Farm_BackDoor_Locked",161,0),4,"PROP_Farm_BackDoor_Open");
                Art("PROP_Farm_FlagDais",88,0);field.signal=Art("PROP_Farm_CourtyardFlag_Up",88,2);
                field.lever=Art("PROP_Farm_BarnExitGate_Closed",255,0);field.changed=Frames("PROP_Farm_BarnExitGate_Open")[0];
                Group(0,24,"01"); Group(1,43,"V2"); Group(1,68,"S0");
                Group(1,88,"0V",3); Group(1,106,"R",3);
                Group(2,92,"13"); Group(2,114,"S02"); Group(2,138,"10"); Group(2,158,"3");
                Group(3,184,"S1"); Group(3,198,"03"); Group(3,206,"V",3);
                Group(4,220,"R",3); Group(4,226,"130");
                Group(5,244,"4");
            }else if(bridge){
                Floor("TILE_IronBridge_Deck", 0, 36);
                Floor("TILE_IronBridge_Deck", 36, 135, 0, oneWay: true);
                Floor("TILE_IronBridge_MudTrench", 36, 135, -3);
                Floor("TILE_IronBridge_Deck", 135, 178);
                Floor("TILE_IronBridge_Deck", 184, 266);
                Floor("TILE_IronBridge_Deck", 272, 280);
                // Close the ends below the deck so the hero cannot walk under an abutment.
                foreach (float x in new[] { 35.5f, 135.5f })
                {
                    var wall = Node("Trench abutment", terrain, x, -1.75f);
                    wall.layer = 10;
                    wall.AddComponent<BoxCollider2D>().size = new Vector2(1, 2.5f);
                }
                foreach (int x in new[]{36,135,178,184,266,272})
                    Art("PROP_IronBridge_PierCap",x,-6,-7);
                foreach (int x in new[]{178,184,266,272})
                {
                    bool right = x == 184 || x == 272;
                    var edge = Art("TILE_IronBridge_BrokenEdge",x+(right?1.0f:-1.0f),-2.15f,-8);
                    edge.flipX = right;
                }
                foreach (int x in new[]{49,95,166,212,257}) Art("PROP_IronBridge_BlastBarrier",x,0);
                field.minecart = Frames("PROP_IronBridge_Minecart_12f_Sheet");
                field.winch = Frames("PROP_IronBridge_Winch_Turn_12f_Sheet");
                field.fallingBridge = Frames("PROP_IronBridge_Drawbridge_Falling_12f_Sheet");
                field.beacon = Frames("PROP_IronBridge_ExitBeacon_Lit_8f_Sheet");
                field.middleLeaf = Art("PROP_IronBridge_Drawbridge_Raised",178,-0.35f);
                field.finalLeaf = Art("PROP_IronBridge_Drawbridge_Raised",266,-0.35f);
                Floor("PROP_IronBridge_SideCatwalk",244,256,3,true);
                Floor("PROP_IronBridge_Drawbridge_Flat",266,272);
                var span=terrain.GetChild(terrain.childCount-1);
                span.SetParent(field.transform);span.name="Final span";span.gameObject.SetActive(false);
                foreach (var foot in CampaignField.StairFeet) IronStairs(foot);
                var footPos = CampaignField.LadderFoot;
                var ladder = Art("PROP_IronBridge_ShortLadder", footPos.x, footPos.y, 4, terrain);
                ladder.sortingLayerName = "PlayBack";
                ladder.transform.localScale = new Vector3(1, 3f / ladder.sprite.bounds.size.y, 1);
                foreach(int x in new[]{15,66,113,154,195,228,252})Art("PROP_IronBridge_SteelPlate",x,0);
                field.cart=Art("PROP_IronBridge_Minecart_12f_Sheet",34,0);Switch(Art("PROP_IronBridge_BrakePin_Locked",30,0),1,"PROP_IronBridge_BrakePin_Released");
                Switch(Art("PROP_IronBridge_Sling_Intact",175,0),2,"PROP_IronBridge_Sling_Cut");
                Floor("PROP_IronBridge_Drawbridge_Flat",178,184);
                var mid=terrain.GetChild(terrain.childCount-1);mid.SetParent(field.transform);mid.name="Middle span";mid.gameObject.SetActive(false);
                field.lever=Art("PROP_IronBridge_Winch_Locked",263,0);
                Switch(field.lever,3,"PROP_IronBridge_Winch_Ready");
                field.signal=Art("PROP_IronBridge_ExitBeacon_Off",277,0);
                field.changed=Frames("PROP_IronBridge_Winch_Ready")[0];
                Group(0,24,"01"); Group(1,52,"20"); Group(1,81,"3S"); Group(1,124,"10");
                Group(11,46,"1S",-3); Group(11,84,"03",-3); Group(11,122,"10",-3);
                Group(2,142,"S0"); Group(2,155,"12"); Group(2,168,"V0");
                Group(3,190,"01"); Group(3,210,"3S"); Group(4,232,"10");
                Group(4,246,"VR",3); Group(5,256,"5");
                field.stand=Art("PROP_IronBridge_FlagStand_Up",251,3,3);
                Switch(field.stand,6,"PROP_IronBridge_FlagStand_Down");
            }else{
                Waterloo(hero,camera.GetComponent<Camera>());
            }
            if (field)
            {
                field.fighters = enemies.GetComponentsInChildren<CampaignFighter>();
                field.cracked = Frames("PROP_Farm_WoodenCart_Cracked")[0];
                field.destroyed = Frames("PROP_Farm_WoodenCart_Destroyed")[0];
                field.warning = field.effects.ring;
                field.sightline = Frames("VFX_E4_GroundSightline_8f_Sheet");
                field.mark = Art("VFX_E4_ArtilleryRing_12f_Sheet",16,0,3);
                field.mark.enabled = false;
                field.cover = props.GetComponentsInChildren<SpriteRenderer>().Where(r =>
                    r.name.Contains("SandbagBunker") || r.name.Contains("StoneWall") || r.name.Contains("LowWall") ||
                    r.name.Contains("BlastBarrier") || r.name.Contains("SteelPlate") || r == field.cart).ToArray();
            }

            if(!EditorSceneManager.SaveScene(scene,path))throw new Exception(path);
            Debug.Log("STAGED "+name+" actors="+enemies.childCount);
        }

    }
 }
}

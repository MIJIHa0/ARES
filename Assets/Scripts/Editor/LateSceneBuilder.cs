using System;
using System.IO;
using System.Linq;
using UnityEngine;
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
    static string[] paths;
    static Transform terrain, props, enemies;
    static CampaignField field;
    static void Switch(SpriteRenderer r,int action,string released)
    {
        var c=r.gameObject.AddComponent<BoxCollider2D>();
        c.isTrigger=true;c.size=new Vector2(1.7f,2.4f);c.offset=new Vector2(0,1.2f-r.sprite.bounds.size.y/2);
        var item=r.gameObject.AddComponent<CampaignSwitch>();
        item.owner=field;item.action=action;item.released=Frames(released)[0];
    }
    static string PathOf(string part) => paths.First(p=>Path.GetFileNameWithoutExtension(p).Contains(part));
    static Sprite[] Frames(string part)
    {
        var p=PathOf(part);
        if(p.EndsWith("_Sheet.png")) PixelArtAssetPostprocessor.EnsureSheetSliced(p);
        var frames=AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>().OrderBy(s=>s.name).ToArray();
        if(frames.Length==0 || p.EndsWith("_Sheet.png") && frames.Length<8) throw new Exception("Invalid frames "+p);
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
        r.sortingLayerName="Play";
        r.sortingOrder=order;
        return r;
    }
    static void Floor(string tile,float start,float end,float y=0,bool thin=false)
    {
        float width=Frames(tile)[0].bounds.size.x;
        var root=Node(tile+" "+start,terrain,0,0);
        for(float x=start;x<end;x+=width)
        {
            float w=Mathf.Min(width,end-x);
            var r=Art(tile,x+w/2,y-Frames(tile)[0].bounds.size.y,-3,root.transform);
            r.transform.localScale=new Vector3(w/width,1,1);
            if(tile=="TILE_Horn_WharfDeck"){
                r.sortingOrder=2;r.drawMode=SpriteDrawMode.Tiled;r.size=new Vector2(w,.5f);
                r.transform.localScale=Vector3.one;r.transform.position=new Vector3(x+w/2,y,0);
            }
        }
        root.layer=thin?11:10;
        var c=root.AddComponent<BoxCollider2D>();
        c.offset=new Vector2((start+end)/2,y-.25f);
        c.size=new Vector2(end-start,.5f);
        if(thin){c.usedByEffector=true;root.AddComponent<PlatformEffector2D>();}
    }
    static readonly string[] prefixes={"LineInfantry","Bayonet","FlagBearer","Grenadier","Elite_GuardOfficer","Elite_BridgeCommander","ConstantineXI","MarshalNey"};
    static readonly string[] attacks={"Attack","Attack","RaiseFlag","Attack","GrenadeVolley","FlagCommand","ShieldThrust","SingleFlagOrder"};
    static void Group(int wave,float start,string types,float y=0)
    {
        foreach(char n in types)
        {
            int k=n-'0';
            string id=prefixes[k]+"_";
            var go=Node("Wave "+wave+" "+prefixes[k],enemies,start,y);
            go.layer=9;
            var r=go.AddComponent<SpriteRenderer>();r.sortingLayerName="Play";r.sortingOrder=4;
            var a=go.AddComponent<CampaignFighter>();
            a.kind=k;a.wave=wave;a.idle=Frames(id+"Idle");a.walk=Frames(id+"Walk");a.hit=Frames(id+attacks[k]);a.death=Frames(id+"Death");
            if(k==4 || k==5){
                a.charge=Frames(id+(k==4?"SaberStrike":"SaberSlash"));
                a.stagger=Frames(id+"Stagger");
            }
            if(k>=6){
                a.charge=Frames(id+(k==6?"ShieldThrust":"SaberCharge"));
                a.command=Frames(id+(k==6?"RockfallCommand":"DoubleFlagOrder"));
                a.stagger=Frames(id+"Stagger");
            }
            r.sprite=a.idle[0];
            var box=go.AddComponent<BoxCollider2D>();box.isTrigger=true;
            box.size=new Vector2(1.5f,k>=4?3.7f:2.6f);box.offset=Vector2.up*box.size.y/2;
            start+=4;
        }
    }
    public static void Build()
    {
        paths=Directory.GetFiles("Assets/Art","*.png",SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')).Where(p=>!p.Contains("NormalMap")).ToArray();
        var list=EditorBuildSettings.scenes.ToList();
        foreach(string name in new[]{"Era3_Boss_StRomanus","Era4_LaHayeSainte","Era4_IronBridgeTrench","Era4_Boss_Waterloo"})
        {
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/Era3_TheodosianWalls.unity");
            foreach(var inherited in Object.FindObjectsOfType<SiegeProgress>())Object.DestroyImmediate(inherited.gameObject);
            var roots=scene.GetRootGameObjects();
            GameObject Root(string part)=>roots.First(g=>g.name.StartsWith(part));
            var hero=Root("Hero_");
            var camera=Root("Main Camera");
            var rig=camera.GetComponent<PixelSafeCameraRig>();
            var old=Root("Constantinople");
            bool gate=name.Contains("Romanus"),farm=name.Contains("Haye"),bridge=name.Contains("Bridge");
            int length=farm?260:bridge?280:40;
            terrain=new GameObject("Terrain").transform;
            props=new GameObject("Landmarks").transform;
            enemies=new GameObject("Encounters").transform;
            field=new GameObject(name).AddComponent<CampaignField>();
            field.hero=hero.GetComponent<HeroVitalsAndFervor>();field.length=length;
            field.bridge=bridge;field.farm=farm;field.gate=gate;
            foreach(var t in old.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="ShrineAres_Const_Start"||t.name=="ArrowQuiver_1"))
            {
                t.SetParent(props,true);t.position=new Vector3(t.name.StartsWith("Shrine")?3:9,0,0);
                if(length>40)Object.Instantiate(t,new Vector3(bridge?142:64,0,0),Quaternion.identity,props);
            }
            foreach(var shrine in props.GetComponentsInChildren<AresStatueSavepoint>(true))
            {
                shrine.name=name+(shrine.transform.position.x<10?"_Start":"_Mid");
                var sr=shrine.GetComponent<SpriteRenderer>();sr.sortingLayerName="Play";sr.sortingOrder=-1;
                var so=new SerializedObject(shrine);
                so.FindProperty("stageId").stringValue=name;
                so.FindProperty("checkpointId").stringValue=shrine.name;
                var socket=(Transform)so.FindProperty("brazierAnchor").objectReferenceValue;
                if(socket){
                    var fire=Object.Instantiate(socket.parent,props);
                    fire.position=shrine.transform.position+Vector3.right*2.1f;
                    var flame=fire.GetChild(socket.GetSiblingIndex());
                    so.FindProperty("brazierFireObject").objectReferenceValue=flame.gameObject;
                    so.FindProperty("brazierAnchor").objectReferenceValue=flame;
                    so.FindProperty("brazierPointLight").objectReferenceValue=fire.GetComponentInChildren<UnityEngine.Rendering.Universal.Light2D>(true);
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Object.DestroyImmediate(old);Object.DestroyImmediate(Root("Environment_"));Object.DestroyImmediate(Root("BattlefieldStageDirector"));
            hero.transform.position=new Vector3(6,.06f,0);
            rig.minCameraPos=new Vector2(20,7.6f);rig.maxCameraPos=new Vector2(length-20,7.6f);rig.baseGroundCameraY=7.6f;
            camera.transform.position=new Vector3(20,7.6f,-10);
            var bg=new GameObject("Horizon").transform;
            string[] layers=gate?new[]{"StRomanusDusk","StRomanus_CityDomes","StRomanus_BreachedWalls"}:
                bridge?new[]{"IronBridgeStorm","IronBridge_MistyValley","IronBridge_DistantTruss"}:
                farm?new[]{"FarmOvercast","Farm_WaterlooRidge","Farm_OrchardWalls"}:
                new[]{"WaterlooStorm","Waterloo_SmokeRidge","Waterloo_ReverseSlope"};
            for(int i=0;i<3;i++)for(int x=20;x<length+20;x+=40)
            {
                var r=Art(layers[i],x,bridge?-4:0,-100+i,bg);
                r.transform.localScale=new Vector3(1,bridge?1.32f:1,1);
            }
            for(int i=0;i<2;i++){
                var wall=Node("Boundary",terrain,i==0?-.5f:length+.5f,2);
                wall.layer=10;wall.AddComponent<BoxCollider2D>().size=new Vector2(1,30);
            }
            if(!gate){
                field.still=Frames("Hero_E4_Saber_Idle");field.run=Frames("Hero_E4_Saber_Run");
                field.slash=Frames("Hero_E4_Saber_Attack");field.fire=Frames("Hero_E4_Flintlock_Shot");field.down=Frames("Hero_E4_Death");
                hero.GetComponent<HeroAnimatorDriver>().targetRenderer.sprite=field.still[0];
            }
            if(gate){
                Floor("StRomanus_GateFloor",0,40);
                Art("GatehouseArch",21,0);field.signal=Art("CityGate_Intact",21,0,-4);field.changed=Frames("CityGate_Cracked")[0];
                Art("BrokenStairs",10,0);Floor("UpperWalkway",8,14,2,true);Floor("UpperWalkway",13,25,4,true);
                Art("Counterweight_Rig",31,0);field.lever=Art("GroundLock_Intact",32,0);
                Switch(field.lever,0,"GroundLock_Cut");
                Group(0,25,"6");
            }else if(farm){
                Floor("Farm_CobbleGround",0,260);Floor("Farm_GranaryFloor",68,105,3,true);
                Floor("Farm_BarnRoof",202,228,3,true);
                foreach(int x in new[]{14,46,76,144,182,213,241})Art("Farm_StoneWall",x,0);
                field.wood=Art("Farm_WoodenCart_Intact",115,0);Switch(Art("Farm_BackDoor_Locked",161,0),4,"Farm_BackDoor_Open");
                Art("Farm_FlagDais",88,0);field.signal=Art("CourtyardFlag_Up",88,2);
                field.lever=Art("BarnExitGate_Closed",255,0);field.changed=Frames("BarnExitGate_Open")[0];
                Group(0,25,"00");Group(1,84,"002",3);Group(11,84,"113");Group(2,128,"1100");
                Group(3,88,"200");Group(4,99,"3");Group(5,241,"4");
            }else if(bridge){
                Floor("IronBridge_Deck",0,36);Floor("IronBridge_Deck",36,135,0,true);
                Floor("MudTrench",36,135,-3);Floor("IronBridge_Deck",135,178);Floor("IronBridge_Deck",184,266);Floor("IronBridge_Deck",272,280);
                Floor("SideCatwalk",244,256,3,true);
                Floor("Drawbridge_Flat",266,272);
                var span=terrain.GetChild(terrain.childCount-1);
                span.SetParent(field.transform);span.name="Final span";span.gameObject.SetActive(false);
                foreach(int x in new[]{72,118,246})Art("ShortLadder",x,x>200?0:-3);
                foreach(int x in new[]{15,70,113,149,195,228,252})Art("SteelPlate",x,0);
                field.cart=Art("Minecart_12f",32,0);Switch(Art("BrakePin_Locked",30,0),1,"BrakePin_Released");
                Switch(Art("Sling_Intact",175,0),2,"Sling_Cut");
                Floor("Drawbridge_Flat",178,184);
                var mid=terrain.GetChild(terrain.childCount-1);mid.SetParent(field.transform);mid.name="Middle span";mid.gameObject.SetActive(false);
                field.lever=Art("Winch_Locked",263,0);
                Switch(field.lever,3,"Winch_Ready");
                field.signal=Art("ExitBeacon_Off",277,0);
                field.changed=Frames("Winch_Ready")[0];
                Group(0,25,"00");Group(1,65,"0021");Group(11,65,"1113",-3);
                Group(2,150,"0012");Group(3,193,"113");Group(4,222,"00");Group(5,253,"5");
                field.stand=Art("IronBridge_FlagStand_Up",247,0,3);
                Switch(field.stand,6,"IronBridge_FlagStand_Down");
            }else{
                Floor("Waterloo_MudSlope",0,40);
                foreach(int x in new[]{7,33})Art("Waterloo_Earthwork",x,0);
                foreach(int x in new[]{4,12,20,28,36})Art("BgInfantryLine",x,2,-10);
                field.wood=Art("WoodenCart_Intact",20,0);field.signal=Art("FlagPole_Single",25,0);field.changed=Frames("FlagPole_Double")[0];
                Switch(field.signal,5,"Waterloo_FlagPole_Cut");
                Group(0,26,"7");
            }
            field.fighters=enemies.GetComponentsInChildren<CampaignFighter>();
            field.cracked=Frames("WoodenCart_Cracked")[0];
            field.warning=Frames(gate?"StRomanus_RockShadow":"E4_ArtilleryRing");
            field.sightline=Frames("E4_GroundSightline");
            field.mark=Art(gate?"StRomanus_RockShadow":"E4_ArtilleryRing",16,0,3);
            field.mark.enabled=false;
            field.cover=props.GetComponentsInChildren<SpriteRenderer>().Where(r=>r.name.Contains("Earthwork")||r.name.Contains("StoneWall")||r.name.Contains("SteelPlate")||r==field.cart).ToArray();
            string path="Assets/Scenes/"+name+".unity";
            if(!EditorSceneManager.SaveScene(scene,path))throw new Exception(path);
            list.RemoveAll(e=>e.path==path);list.Add(new EditorBuildSettingsScene(path,true));
            Debug.Log("STAGED "+name+" actors="+field.fighters.Length);
        }
        foreach(bool port in new[]{false,true})
        {
            string path="Assets/Scenes/"+(port?"Era3_GoldenHorn":"Era3_TheodosianWalls")+".unity";
            var scene=EditorSceneManager.OpenScene(path);
            var previous=Object.FindObjectOfType<SiegeProgress>();
            if(previous)Object.DestroyImmediate(previous.gameObject);
            props=new GameObject("Siege mechanisms").transform;
            var progress=props.gameObject.AddComponent<SiegeProgress>();progress.port=port;
            progress.spans=Object.FindObjectsOfType<ShootableRopeDrawbridge>().OrderBy(s=>s.transform.position.x).ToArray();
            if(progress.spans.Length!=2)throw new Exception("Expected two spans: "+path);
            for(int i=0;i<2;i++){
                var b=progress.spans[i];b.siege=progress;b.slot=i;EditorUtility.SetDirty(b);
                float x=(i==0?90:port?227.5f:225)-3;
                var r=Art(port?"HornV2_Anchor_Locked":"ConstV2_GroundWinchRope_Intact",x,0,3);
                var c=r.gameObject.AddComponent<BoxCollider2D>();c.isTrigger=true;
                var target=r.gameObject.AddComponent<SiegeLock>();target.bridge=b;
                target.open=Frames(port?"HornV2_Anchor_Released":"ConstV2_GroundWinchRope_Cut")[0];
            }
            if(!port){
                foreach(int x in new[]{249,268})Art("ConstV2_StoneCoverBlock",x,2);
                var hook=Art("ConstV2_Counterweight_Hanging",254,2,2);
                hook.gameObject.AddComponent<BoxCollider2D>().isTrigger=true;
                var gun=hook.gameObject.AddComponent<SiegeLock>();
                gun.counterweight=progress;gun.open=Frames("ConstV2_Counterweight_Dropped")[0];
            }
            progress.danger=Frames(port?"HornV2_AdmiralFireline":"E4_GroundSightline");
            if(port){
                terrain=props;
                const string board="TILE_Horn_WharfDeck";
                Floor(board,101,108,2.5f,true);Floor(board,107,114,5,true);
                Floor(board,163,170,5,true);Floor(board,169,176,2.5f,true);
                Floor(board,245,252,3,true);Floor(board,263,270,3,true);
                var boat=Node("Shuttle - 6s arrival",props,119,5);
                boat.layer=11;
                var deck=boat.AddComponent<BoxCollider2D>();
                deck.size=new Vector2(10,.4f);deck.offset=Vector2.down*.2f;deck.usedByEffector=true;
                const string chain="Horn_Drawbridge_Chain";
                for(int i=0;i<14;i++){
                    var rail=Art(chain,112+4*i,10,-2);
                    rail.transform.rotation=Quaternion.Euler(0,0,90);
                    rail.transform.localScale=new Vector3(.52f,4/rail.sprite.bounds.size.y,1);
                    rail.transform.position=new Vector3(112+4*i,10,0)-rail.transform.TransformVector(rail.sprite.bounds.center);
                }
                foreach(float side in new[]{-4f,4f}){
                    var rope=Art(chain,119+side,4.45f,1,boat.transform);
                    rope.transform.localScale=new Vector3(.48f,5.55f/rope.sprite.bounds.size.y,1);
                    rope.transform.position=new Vector3(119+side,7.225f,0)-rope.transform.TransformVector(rope.sprite.bounds.center);
                }
                boat.AddComponent<PlatformEffector2D>();boat.AddComponent<HarborShuttle>();
                var hull=Art("HornV2_ShuttleBarge",119,6.05f-Frames("HornV2_ShuttleBarge")[0].bounds.size.y,2,boat.transform);
                hull.transform.localScale=new Vector3(10/hull.sprite.bounds.size.x,1,1);
            }
            progress.sailing=Frames("HornV2_Fireship_12f");
            progress.warning=Frames("HornV2_FireshipBowLine");
            progress.raising=Frames(port?"HornV2_FlagshipFlag_Lower":"ConstV2_VictoryFlag_Raise");
            progress.ship=Art("HornV2_Fireship_12f",94,0,6);
            progress.sight=Art("HornV2_FireshipBowLine",94,0,7);
            progress.flag=Art(port?"HornV2_FlagshipFlag_Lower":"ConstV2_VictoryFlag_Raise",271,2,3);
            progress.ship.enabled=progress.sight.enabled=progress.flag.enabled=false;
            if(!EditorSceneManager.SaveScene(scene))throw new Exception(path);
            Debug.Log("STAGED "+path);
        }
        EditorBuildSettings.scenes=list.ToArray();
        AssetDatabase.SaveAssets();
    }
 }
}


using System.Linq;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using EpochOfWar.Combat;
using EpochOfWar.Player;
using EpochOfWar.Rendering;

namespace EpochOfWar.Editor
{
    public static class FerryBuilder
    {
        const string PathName = "Assets/Scenes/Tutorial_Ferry.unity";
        [MenuItem("Epoch of War/Tutorial/Rebuild ferry from coast")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Gate2_Thermopylae_Sandbox.unity");
            var hero = Object.FindObjectOfType<HeroVitalsAndFervor>();
            Object.DestroyImmediate(hero.GetComponent<CombatHudController>());
            hero.transform.position = new Vector3(2,.08f,0);
            var camera = Object.FindObjectOfType<PixelSafeCameraRig>();
            camera.minCameraPos = new Vector2(16,4);
            camera.maxCameraPos = new Vector2(137,4);
            camera.baseGroundCameraY = 4;
            var root = new GameObject("Ferry • training route").AddComponent<FerryDirector>();
            root.hero = hero;
            var paths = AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/Art/")).ToArray();
            Sprite Art(string id)
            {
                var obj = GameObject.Find(id);
                if (obj)
                {
                    var sr = obj.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r=>r.sprite);
                    if (sr) return sr.sprite;
                }
                return AssetDatabase.LoadAssetAtPath<Sprite>(paths.First(p=>Path.GetFileName(p)==id+".png"));
            }
            var deck = Art("TILE_Horn_WharfDeck");
            var banner = Art("BG1_Roman_Banner");
            var rope = Art("PROP_ConstV2_WhiteRope_Intact");
            var guard = Art("E1_Phalanx_02");
            var shield = Art("E1_TowerShield_01");
            var archer = Art("E1_FireArcher_01");
            var chest = Art("LM_Horn_CargoCrates");
            var quiver = Art("PROP_ArrowQuiver_Full");
            var shrine = Art("ShrineAres_StartGate");
            var brazier = Art("PROP_Brazier_Bowl");
            var pot = Art("LM_Orleans_PitchCauldron");
            foreach (string n in new[]{"Play_LevelGrid","Enemies_Era1_Thermopylae","KillZone_AegeanAbyss",
                "ArrowQuivers","PlayBack_ArchitectureAndShrines","BattlefieldStageDirector"})
            {
                var obj = GameObject.Find(n);
                if (obj) Object.DestroyImmediate(obj);
            }
            foreach (var c in Object.FindObjectsOfType<Collider2D>(true))
                if (!c.transform.IsChildOf(hero.transform)) Object.DestroyImmediate(c);
            foreach (var a in Object.FindObjectsOfType<AresStatueSavepoint>(true)) Object.DestroyImmediate(a.gameObject);

            GameObject Node(string n, float x, float y)
            {
                var o = new GameObject(n);
                o.transform.SetParent(root.transform);
                o.transform.position = new Vector3(x,y,0);
                return o;
            }
            void Paint(GameObject o, Sprite art, float w, float h, int order)
            {
                var child = new GameObject("Art");
                child.transform.SetParent(o.transform,false);
                var sr = child.AddComponent<SpriteRenderer>();
                sr.sprite = art;
                sr.sortingLayerName = "Play";
                sr.sortingOrder = order;
                child.transform.localScale = new Vector3(w/art.bounds.size.x,h/art.bounds.size.y,1);
                child.transform.localPosition = -Vector3.Scale(art.bounds.center,child.transform.localScale);
            }
            GameObject Deck(float start,float end,float y=0,bool thin=false)
            {
                var o = Node("Wharf "+start,(start+end)/2,y-.3f);
                o.layer = thin ? 11 : 10;
                var c = o.AddComponent<BoxCollider2D>();
                c.size = new Vector2(end-start,.6f);
                if (thin) { c.usedByEffector=true; o.AddComponent<PlatformEffector2D>(); }
                for(float x=start;x<end;x+=4)
                {
                    float w=Mathf.Min(4,end-x);
                    Paint(o,deck,w,.65f,1);
                    var tile=o.transform.GetChild(o.transform.childCount-1);
                    tile.localPosition+=Vector3.right*(x+w/2-o.transform.position.x);
                    if (!thin && y==0)
                    {
                        Paint(o,deck,.55f,6,-3);
                        var post=o.transform.GetChild(o.transform.childCount-1);
                        post.localPosition+=new Vector3(x+.3f-o.transform.position.x,-3.2f,0);
                    }
                }
                return o;
            }
            Deck(-4,9); Deck(10,64); Deck(71,138); Deck(145,156);
            Deck(5.5f,8.5f,1.25f,true); Deck(10.5f,14,2.7f,true); Deck(14,20,2.7f,true);
            Deck(39,43,2,true); Deck(125,129,2,true);
            root.west = Deck(64,71); root.east = Deck(138,145);
            root.west.SetActive(false); root.east.SetActive(false);
            foreach (int x in new[]{2,21,46,72,94,112,146}) Paint(Node("Standard",x,2),banner,1.8f,4,-6);
            foreach (int x in new[]{48,62,130}) Paint(Node("Arrows",x,.8f),quiver,1.4f,1.6f,-1);
            Paint(Node("Sanctuary",60,2),shrine,3,4,-4);
            Paint(Node("Supply",96,1),chest,3,2,-4);
            Paint(Node("Signal",149,1),brazier,3,2,-2);
            var fire=GameObject.Find("ProwBrazierFire_16f");
            GameObject Flame(float x,float y)
            {
                var flame=Object.Instantiate(fire,new Vector3(x,y,0),Quaternion.identity,root.transform);
                var sr=flame.GetComponent<SpriteRenderer>();
                sr.sortingLayerName="Play";sr.sortingOrder=8;
                flame.SetActive(false);
                return flame;
            }
            root.beaconFire=Flame(149,1.9f);
            root.statueFire=Flame(60,3.8f);
            root.messenger=Node("Courier",4,1.3f).transform;
            Paint(root.messenger.gameObject,guard,3,2.6f,-1);
            void Target(int id,float x,float y,Sprite sprite,float w=2,float h=2)
            {
                var o=Node("Objective "+id,x,y);
                o.layer=LayerMask.NameToLayer("Enemy");
                var c=o.AddComponent<BoxCollider2D>();
                c.size=new Vector2(Mathf.Min(w,1.6f),h);
                var t=o.AddComponent<FerryTarget>();
                t.id=id; t.owner=root;
                Paint(o,sprite,w,h,3);
            }
            Target(5,25,1,chest); Target(6,29,3.3f,chest);
            Target(7,34,1.4f,guard,3,2.8f); Target(8,39,1,chest); Target(9,43,1.4f,shield,3,2.8f);
            Target(11,52,1.3f,chest,2,2.6f); Target(13,56,4,pot,2,2);
            Target(16,70,2.1f,rope,1.1f,4.2f); Target(18,77,1,chest);
            Target(19,89,1.5f,guard,3,3); Target(24,122,1.4f,shield,3,2.8f);
            Target(25,127,3.4f,archer,3,2.8f); Target(26,135,1.7f,guard,4,3.4f);
            Target(27,144,2.1f,rope,1.1f,4.2f); Target(28,123,5,pot);
            Target(30,105,1,chest); Target(31,109,1,chest);
            if (!EditorSceneManager.SaveScene(scene,PathName)) throw new IOException(PathName);
            if (!EditorBuildSettings.scenes.Any(s=>s.path==PathName))
                EditorBuildSettings.scenes=EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(PathName,true)).ToArray();
            Debug.Log("FERRY SCENE READY");
        }
    }
}

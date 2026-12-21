using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using EpochOfWar.Core;
using EpochOfWar.Player;

namespace EpochOfWar.Combat
{
    [DefaultExecutionOrder(-500)]
    public partial class FerryDirector : MonoBehaviour
    {
        public HeroVitalsAndFervor hero;
        public GameObject west,east,beaconFire,statueFire;
        bool drilling;
        int rackIndex, tray, drillHp, drillEnergy, drillAmmo;
        string previousMelee, previousRanged;
        void Drill()
        {
            if (!drilling)
            {
                previousMelee=hero.EquippedMeleeWeaponId;
                previousRanged=hero.EquippedRangedWeaponId;
                drillHp=hero.CurrentHp;drillEnergy=hero.Fervor.Points;drillAmmo=hero.CurrentArrows;
            }
            drilling=true;
            foreach (var item in training.Data.Weapons.weapons)
                if (!training.State.ownedWeaponIds.Contains(item.id))
                    training.State.ownedWeaponIds=training.State.ownedWeaponIds.Append(item.id).ToArray();
            var w=training.Data.Weapons.weapons[rackIndex];
            if (w.slot=="Melee") hero.EquippedMeleeWeaponId=w.id;
            else hero.EquippedRangedWeaponId=w.id;
            var ids=new[]{"item_war_salve","item_greek_fire_flask","item_ares_draught","item_iron_smoke_pot"};
            for(int i=0;i<2;i++) training.State.activeItems[i]=new ActiveItemSlotState{itemId=ids[tray*2+i],charges=2};
            T(30).gameObject.SetActive(true);T(31).gameObject.SetActive(true);
            Health(50,hero.MaxArrows,tray==0?100:0);
            Place(102);
            SetPage(Page.Play);
        }
        void EndDrill()
        {
            if (!drilling) return;
            drilling=false;
            T(30).gameObject.SetActive(false);T(31).gameObject.SetActive(false);
            hero.EquippedMeleeWeaponId=previousMelee;hero.EquippedRangedWeaponId=previousRanged;
            training.State.activeItems=new[]{new ActiveItemSlotState(),new ActiveItemSlotState()};
            Health(drillHp,drillAmmo,drillEnergy);
            Place(103);
        }
        public Transform messenger;
        public float X => hero.transform.position.x;
        FerryTarget[] targets;
        FerryTarget T(int n)=>targets.First(t=>t.id==n);
        HeroMovementController move;
        HeroCombatController combat;
        RunStateService original,training;
        FerryProgress p;
        int Step=>p.step;
        float idle,bridgeDelay,oldScale=1,signal;
        bool healing,dropped,eastCut,aimed,arrowSpent,leaving;
        int startArrows;
        const string Sword="wep_e1_gladius", Spear="wep_e1_pilum";
        static bool reload;
        enum Page { Play, Resume, Pause, Help, Shrine, Camp, Failed, Table, Invalid, Journal }
        Page page,back;
        static readonly float[] Spawn={2,4,7,16,19,23,27,31,36,41,41,49,50,52,59,59,62,62,75,79,95,104,114,149};
        static readonly float[] Limit={5,9,14,20,22,27,31,36,41,44,46,53,53,58,62,62,64,73,81,94,100,112,152,152};
        void Awake()
        {
            targets=GetComponentsInChildren<FerryTarget>(true);
            move=hero.GetComponent<HeroMovementController>();
            combat=hero.GetComponent<HeroCombatController>();
            original=RunStateService.Active;
            training=new RunStateService(null,Path.Combine(Application.persistentDataPath,"ferry_loan_v2.json"));
            RunStateService.SwapForTraining(training);
            p=FerryProgress.Read();
            if (!GameDataLoader.BalancePreview) { SetPage(Page.Invalid); return; }
            var run=training.StartNewCampaign(21);
            run.ownedWeaponIds=new[]{Spear,Sword,"wep_e1_bronze_axe","wep_e1_recurve_bow"};
            run.equippedMeleeWeaponId=Sword;
            move.DroppedThrough+=Drop;
            combat.MeleeConnected+=Hit;
            CombatEventBus.OnFervorSkillCast+=Skill;
            CombatEventBus.OnHeroArrowReleased+=Flat;
            CombatEventBus.OnHeroAimedArrowReleased+=Aim;
            combat.IsPrimaryClickOverHud=pos=>page!=Page.Play || pos.y>Screen.height*.84f || pos.y<Screen.height*.18f;
        }
        void Start()
        {
            if (page==Page.Invalid) return;
            if (p!=null && !reload) SetPage(Page.Resume);
            else Begin();
            reload=false;
        }
        void OnDestroy()
        {
            move.DroppedThrough-=Drop;
            combat.MeleeConnected-=Hit;
            CombatEventBus.OnFervorSkillCast-=Skill;
            CombatEventBus.OnHeroArrowReleased-=Flat;
            CombatEventBus.OnHeroAimedArrowReleased-=Aim;
            if (RunStateService.Active==training) RunStateService.SwapForTraining(original);
            CampaignShell.Paused=false;
            Time.timeScale=1;
        }
        void SetPage(Page next)
        {
            if (page==Page.Play && next!=Page.Play) oldScale=Time.timeScale>0?Time.timeScale:1;
            page=next;
            CampaignShell.Paused=page!=Page.Play;
            Time.timeScale=CampaignShell.Paused?0:oldScale;
        }
        void Exit(bool title=false)
        {
            if (leaving) return;
            leaving=true;
            if (title) CampaignShell.Started=false;
            RunStateService.SwapForTraining(original);
            CampaignShell.Paused=false;
            Time.timeScale=1;
            SceneManager.LoadScene("WorldMap_Main");
        }
        void Retry()
        {
            p.attempts++;
            if (Step==22) { p.assisted=false; p.arrows=0; }
            p.Save();
            reload=true;
            leaving=true;
            SceneManager.LoadScene("Tutorial_Ferry");
        }
        void Place(float x,float y=.08f)
        {
            move.Body.velocity=Vector2.zero;
            move.Body.position=new Vector2(x,y);
            hero.transform.position=new Vector3(x,y,0);
        }
        void Health(int hp,int ammo,int energy)
        {
            hero.SetRespawnAnchor("ferry",hero.transform.position);
            hero.ApplySaveData(new CheckpointSaveData{heroMaxHp=100,heroHp=hp,heroArrows=ammo});
            hero.Fervor.SetPoints(energy);
        }
        void Begin()
        {
            p??=new FerryProgress();
            SetPage(Page.Play);
            Place(Spawn[Step],Step==2?1.34f:Step==3?2.8f:.08f);
            startArrows=hero.MaxArrows;
            west.SetActive(p.rope);
            statueFire.SetActive(p.lit);beaconFire.SetActive(p.beacon);
            if (Step==12) hero.TryConsumeArrow();
            if (Step==19) hero.Fervor.SetPoints(25);
            if (Step==22 && p.anchorHp>0) Health(p.anchorHp,p.anchorAmmo,p.anchorEnergy);
            if (Step==23) SetPage(Page.Table);
            Prepare();
        }
        void Prepare()
        {
            idle=0;
            foreach (var t in targets)
            {
                bool active=t.id==Step || t.id==9 && Step==10 || t.id==18 && Step==19 && hero.Fervor.Points<25 ||
                    t.id==16 && Step>=13 && Step<=16 && !p.rope ||
                    t.id>=24 && t.id<=28 && Step==22;
                if (t.id==16 && p.rope) active=false;
                t.gameObject.SetActive(active);
            }
            messenger.gameObject.SetActive(Step<5);
            if (Step==18) { healing=false; Health(60,hero.MaxArrows,0); }
            if (Step==20)
            {
                Health(50,hero.CurrentArrows,0);
                training.State.activeItems[0]=new ActiveItemSlotState{itemId="item_war_salve",charges=1};
            }
            if (Step==22 && p.anchorHp==0)
            {
                p.anchorHp=Mathf.Max(60,hero.CurrentHp);
                p.anchorAmmo=Mathf.Max(3,hero.CurrentArrows);
                p.anchorEnergy=Mathf.Max(25,hero.Fervor.Points);
                Health(p.anchorHp,p.anchorAmmo,p.anchorEnergy);
            }
            p.Save();
        }
        void Advance()
        {
            if (Step>=22) return;
            Debug.Log($"FERRY step={Step} assisted={p.assisted} seconds={idle:F1} retries={p.attempts}");
            if (idle>=4) p.assisted=true;
            p.Mark();
            p.step++;
            Prepare();
        }
        void Drop(){ if (Step==3 && X>=14 && X<=20) dropped=true; }
        void Flat(GameObject source,Vector3 at,float sign,WeaponData w,Sprite[] frames) => Shot(source,false);
        void Aim(GameObject source,Vector3 at,Vector2 dir,WeaponData w,Sprite[] frames) => Shot(source,true);
        void Shot(GameObject source,bool aim)
        {
            if (source!=hero.gameObject) return;
            aimed=aim; arrowSpent=true;
            if (Step==22) p.arrows++;
        }
        void Skill(string id,int cost)
        {
            if (Step==18 && id=="skill_zhishang") healing=true;
            if (Step==19) startArrows=hero.CurrentArrows;
        }
        public void Volley()
        {
            if (Step==19 && hero.CurrentArrows==startArrows) Advance();
        }
        void Hit(IDamageable target,HeroCombatState state,string weapon,bool last)
        {
            if (target is not FerryTarget t || t.owner!=this || page!=Page.Play) return;
            float dx=t.transform.position.x-X;
            if (t.id==5 && Step==5 && last ||
                t.id==6 && Step==6 && state==HeroCombatState.JumpAttack ||
                t.id==7 && Step==7 && state==HeroCombatState.DashAttack && t.Counter ||
                t.id==8 && Step==8 && weapon==Spear && dx>2.42f ||
                t.id==9 && Step==9 && dx>0 && state==HeroCombatState.Combo1 ||
                t.id==9 && Step==10 && dx<0) Advance();
        }
        public bool Shoot(int id,Vector2 dir)
        {
            if (page!=Page.Play) return false;
            if (id==11 && Step==11 && arrowSpent && !aimed) Advance();
            else if (id==13 && Step==13 && aimed) Advance();
            else if (id==16 && !p.rope || id==27 && !eastCut)
            {
                if (id==16) p.rope=true;
                else eastCut=true;
                bridgeDelay=.75f;
                var bridge=id==16?west:east;
                bridge.GetComponent<Collider2D>().enabled=false;
                bridge.SetActive(true);
                CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
                p.Save();
            }
            else if (id==28 && Step==22) T(24).gameObject.SetActive(false);
            else return false;
            return true;
        }
        bool Guards => !T(24).isActiveAndEnabled && !T(25).isActiveAndEnabled;
        void Update()
        {
            var k=Keyboard.current;
            if (leaving) return;
            if (k!=null && k.f8Key.wasPressedThisFrame) LocalizationService.ToggleLanguage();
            if (signal>0)
            {
                signal-=Time.deltaTime;
                if (signal<=0) SetPage(Page.Table);
                return;
            }
            if (k!=null && k.escapeKey.wasPressedThisFrame)
            {
                if (page==Page.Play) SetPage(Page.Pause);
                else if (page==Page.Resume || page==Page.Invalid || page==Page.Failed) Exit();
                else if (page==Page.Table) SetPage(Page.Pause);
                else if (page==Page.Journal || page==Page.Help) SetPage(back);
                else SetPage(Step==23?Page.Table:Page.Play);
                return;
            }
            if (page==Page.Table && k!=null && k.spaceKey.wasPressedThisFrame) { Roll(); return; }
            if (page!=Page.Play) return;
            if (!hero.IsAlive) { SetPage(Page.Failed); return; }
            if (k!=null && k.hKey.wasPressedThisFrame)
            {
                p.assisted=true;
                if (Step==22) p.helpedFinal=true;
                back=page; SetPage(Page.Help); return;
            }
            if (Mouse.current==null || !Mouse.current.rightButton.isPressed) idle+=Time.deltaTime;
            if (bridgeDelay>0)
            {
                bridgeDelay=Mathf.Max(0,bridgeDelay-Time.deltaTime);
                var bridge=eastCut?east:west;
                float a=Mathf.SmoothStep(0,85,bridgeDelay/.75f);
                bridge.transform.rotation=Quaternion.Euler(0,0,-a);
                bridge.transform.position=new Vector3(eastCut?145:71,-.3f,0)-bridge.transform.right*3.5f;
                if (bridgeDelay<=0)
                {
                    bridge.GetComponent<Collider2D>().enabled=true;
                    CombatEventBus.RaiseCombatSound(CombatSound.WoodBridgeDrop);
                }
            }
            float y=hero.transform.position.y;
            if (y< -2)
            {
                if (Step==22)
                {
                    hero.RecoverFromFall(10,new Vector3(X>144?146:136,.1f,0));
                    if (!hero.IsAlive) SetPage(Page.Failed);
                }
                else Place(Spawn[Step],Step==2?1.34f:Step==3?2.8f:.1f);
                p.attempts++;
                return;
            }
            bool use=k!=null && k.fKey.wasPressedThisFrame;
            if (Step<=4)
            {
                var dest=new Vector3(new[]{6,7,12,17,20}[Step],new[]{2.55f,2.55f,4,1.3f,1.3f}[Step]);
                messenger.position=Vector3.MoveTowards(messenger.position,dest,5*Time.deltaTime);
            }
            if (Step>=11 && Step<=17 || Step==22)
            {
                float dist=Step==22?Mathf.Abs(X-130):Mathf.Min(Mathf.Abs(X-48),Mathf.Abs(X-62));
                if (dist<(use?3:1) && hero.CurrentArrows<hero.MaxArrows)
                {
                    hero.RefillArrows();
                    if (Step==12) Advance();
                }
            }
            if (Step>=13 && Step<=16 && use && Mathf.Abs(X-60)<2)
            {
                if (!p.lit) { p.lit=true; statueFire.SetActive(true); hero.HealToFull(); hero.RefillArrows(); }
                else { p.visited=true; SetPage(Page.Shrine); }
                p.Save();
            }
            switch (Step)
            {
                case 0: if (X>4) Advance(); break;
                case 1: if (move.IsGrounded && X>5.5f && X<8.5f && y>1) Advance(); break;
                case 2: if (move.IsGrounded && X>=10.5f && X<14 && y>2.4f) Advance(); break;
                case 3: if (dropped && move.IsGrounded && y<.5f) Advance(); break;
                case 4: if (X>18 && use) Advance(); break;
                case 14: if (p.lit) Advance(); break;
                case 15: if (p.visited) Advance(); break;
                case 16: if (west.activeSelf && bridgeDelay<=0) Advance(); break;
                case 17: if (X>71 && move.IsGrounded) Advance(); break;
                case 18: if (healing && hero.CurrentHp>60) Advance(); break;
                case 19:
                    if (hero.Fervor.Points>=25) T(18).gameObject.SetActive(false);
                    break;
                case 20:
                    if (X>93 && k!=null && k.digit1Key.wasPressedThisFrame && hero.TryUseActiveItemSlot(0) && hero.CurrentHp>50) Advance();
                    break;
                case 21:
                    if (drilling && k!=null)
                    {
                        if (k.digit1Key.wasPressedThisFrame) hero.TryUseActiveItemSlot(0);
                        if (k.digit2Key.wasPressedThisFrame) hero.TryUseActiveItemSlot(1);
                    }
                    if (use && X>=100) { EndDrill(); SetPage(Page.Camp); }
                    else if (X>=111 && !drilling) Advance();
                    break;
                case 22:
                    if (use && p.Ignite(Guards,!T(26).isActiveAndEnabled,east.activeSelf && bridgeDelay<=0,Mathf.Abs(X-149)<2 && move.IsGrounded))
                    {
                        beaconFire.SetActive(true); p.Save(); signal=1.8f; move.MovementLocked=true;
                        CombatEventBus.RaiseCombatSound(CombatSound.WoodBridgeDrop);
                    }
                    break;
            }
        }
        void LateUpdate()
        {
            if (page!=Page.Play || p==null) return;
            float cap=Limit[Step];
            if (Step==22) cap=!Guards?131:!east.activeSelf || bridgeDelay>0?138:152;
            float min=drilling?100:Step==22?112:Step>=18?72:Step>=11?46:0;
            if (X<min || X>cap) Place(Mathf.Clamp(X,min,cap),hero.transform.position.y);
        }
    }
}

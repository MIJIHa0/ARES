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
        public SpriteRenderer beaconRenderer;
        public Sprite beaconOffSprite;
        public Sprite[] beaconLitFrames, igniteFrames;
        public SpriteRenderer ignition;
        public SpriteRenderer flagPole, flagCloth, flagHoist;
        public Sprite[] flagFrames;
        public UnityEngine.Rendering.Universal.Light2D flagPulse;
        float hoistFrame = -1f;
        public SpriteRenderer[] embers;
        public Sprite[] courierIdleFrames;
        public Sprite[] courierRunFrames;
        bool drilling;
        int rackIndex, tray, drillHp, drillEnergy, drillAmmo;
        string previousMelee, previousRanged;
        string[] previousOwnedWeapons;
        CombatHudController hud;
        SpriteRenderer courierRenderer;
        float courierTimer;
        bool courierWasMoving, courierFaceRight = true;
        bool beaconOn;
        float beaconTime;
        bool escDeferred;

        void Drill()
        {
            if (!drilling)
            {
                previousMelee=hero.EquippedMeleeWeaponId;
                previousRanged=hero.EquippedRangedWeaponId;
                previousOwnedWeapons=training.State.ownedWeaponIds!=null?(string[])training.State.ownedWeaponIds.Clone():null;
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
            for(int i=0;i<2;i++) training.State.activeItems[i]=new ActiveItemSlotState{itemId=ids[tray*2+i],charges=2,maxCharges=2};
            T(30).gameObject.SetActive(true);T(31).gameObject.SetActive(true);
            Health(50,hero.MaxArrows,tray==0?100:0);
            Place(102);
            SetPage(Page.Play);
            overlayDirty=true;
        }
        void EndDrill()
        {
            if (!drilling) return;
            drilling=false;
            T(30).gameObject.SetActive(false);T(31).gameObject.SetActive(false);
            hero.EquippedMeleeWeaponId=previousMelee;hero.EquippedRangedWeaponId=previousRanged;
            training.State.ownedWeaponIds=previousOwnedWeapons!=null?(string[])previousOwnedWeapons.Clone():System.Array.Empty<string>();
            previousOwnedWeapons=null;
            training.State.activeItems=new[]{new ActiveItemSlotState(),new ActiveItemSlotState()};
            Health(drillHp,drillAmmo,drillEnergy);
            Place(103);
            overlayDirty=true;
        }
        public Transform messenger;
        public float X => hero.transform.position.x;
        public bool InHeroDodgeWindow => combat != null && combat.InDodgeWindow;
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
            hud=hero.GetComponent<CombatHudController>();
            courierRenderer=messenger?messenger.GetComponentInChildren<SpriteRenderer>(true):null;
            original=RunStateService.Active;
            training=new RunStateService(null,Path.Combine(Application.persistentDataPath,"ferry_loan_v2.json"));
            RunStateService.SwapForTraining(training);
            p=FerryProgress.Read();
            var run=training.StartNewCampaign(21);
            run.ownedWeaponIds=new[]{Spear,Sword,"wep_e1_bronze_axe","wep_e1_recurve_bow"};
            run.equippedMeleeWeaponId=Sword;
            move.DroppedThrough+=Drop;
            combat.MeleeConnected+=Hit;
            CombatEventBus.OnFervorSkillCast+=Skill;
            CombatEventBus.OnHeroArrowReleased+=Flat;
            CombatEventBus.OnHeroAimedArrowReleased+=Aim;
            if (beaconRenderer != null && beaconOffSprite != null)
                beaconRenderer.sprite = beaconOffSprite;
            if (beaconFire) beaconFire.SetActive(false);
            combat.IsPrimaryClickOverHud=IsPointerOverFerryHud;
        }
        void Start()
        {
            BuildOverlayUi();
            if (targets!=null)
                foreach (var t in targets)
                    if (t!=null) t.gameObject.SetActive(false);
            if (p!=null && !reload) SetPage(Page.Resume);
            else Begin();
            reload=false;
            combat.IsPrimaryClickOverHud=IsPointerOverFerryHud;
        }
        void OnDestroy()
        {
            if (move) move.DroppedThrough-=Drop;
            if (combat) { combat.MeleeConnected-=Hit; combat.IsPrimaryClickOverHud=null; }
            CombatEventBus.OnFervorSkillCast-=Skill;
            CombatEventBus.OnHeroArrowReleased-=Flat;
            CombatEventBus.OnHeroAimedArrowReleased-=Aim;
            if (RunStateService.Active==training) RunStateService.SwapForTraining(original);
            CampaignShell.Paused=false;
            Time.timeScale=1;
            if (overlayCanvasGo) Destroy(overlayCanvasGo);
        }
        bool IsPointerOverFerryHud(Vector2 screenPosition)
        {
            if (page!=Page.Play) return true;
            if (UnityEngine.EventSystems.EventSystem.current!=null &&
                UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()) return true;
            return false;
        }
        void SetPage(Page next)
        {
            if (page==Page.Play && next!=Page.Play) oldScale=Time.timeScale>0?Time.timeScale:1;
            page=next;
            CampaignShell.Paused=page!=Page.Play;
            Time.timeScale=CampaignShell.Paused?0:oldScale;
            if (next!=Page.Play) signal=0f;
            if (combat!=null) combat.IsPrimaryClickOverHud=IsPointerOverFerryHud;
            overlayDirty=true;
        }
        void HandleEscape()
        {
            if (page==Page.Play) SetPage(Page.Pause);
            else if (page==Page.Resume || page==Page.Invalid || page==Page.Failed) Exit();
            else if (page==Page.Table) SetPage(Page.Pause);
            else if (page==Page.Journal || page==Page.Help) SetPage(back);
            else SetPage(Step==23?Page.Table:Page.Play);
            overlayDirty=true;
        }
        static void MarkTutorialSeen()
        {
            PlayerPrefs.SetInt("EpochOfWar.FirstLaunchTutorialSeen", 1);
            PlayerPrefs.Save();
        }
        void Exit(bool title=false)
        {
            if (leaving) return;
            leaving=true;
            MarkTutorialSeen();
            if (title) CampaignShell.Started=false;
            RunStateService.SwapForTraining(original);
            CampaignShell.Paused=false;
            Time.timeScale=1;
            if (overlayCanvasGo) overlayCanvasGo.SetActive(false);
            SceneManager.LoadScene("WorldMap_Main");
        }
        void Retry()
        {
            p.attempts++;
            if (Step==22) { p.assisted=false; p.arrows=0; }
            p.Save();
            reload=true;
            leaving=true;
            if (overlayCanvasGo) overlayCanvasGo.SetActive(false);
            SceneManager.LoadScene("Tutorial_Ferry");
        }
        static readonly System.Reflection.MethodInfo ResetAfterTeleportMethod =
            typeof(HeroMovementController).GetMethod("ResetAfterTeleport",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
        void ResetMovementAfterTeleport()
        {
            if (move == null) return;
            if (ResetAfterTeleportMethod != null)
                ResetAfterTeleportMethod.Invoke(move, null);
        }
        void Place(float x,float y=.08f)
        {
            combat?.InterruptAttack();
            move.Body.velocity=Vector2.zero;
            move.Body.position=new Vector2(x,y);
            ResetMovementAfterTeleport();
            hero.transform.position=new Vector3(x,y,0);
        }
        void Health(int hp,int ammo,int energy)
        {
            int gold=hero.Gold;
            hero.SetRespawnAnchor("ferry",hero.transform.position);
            hero.ApplySaveData(new CheckpointSaveData{heroMaxHp=100,heroHp=hp,heroArrows=ammo,gold=gold});
            hero.Fervor.SetPoints(energy);
        }
        void SetFlagRaised(bool raised)
        {
            hoistFrame = -1f;
            flagPulse.intensity = 0f;
            flagPole.enabled = flagCloth.enabled = raised;
            flagHoist.enabled = !raised;
            flagHoist.sprite = flagFrames[0];
        }

        bool TryTakeDispatch(bool use, float x)
        {
            if (!use || Step != 4 || x <= 18f || hoistFrame >= 0f) return false;
            hoistFrame = 0f;
            flagHoist.sprite = flagFrames[0];
            return true;
        }

        void AnimateFlag(float dt)
        {
            if (flagPulse.intensity > 0f)
                flagPulse.intensity = Mathf.MoveTowards(flagPulse.intensity, 0f, 8f * dt);
            if (hoistFrame < 0f) return;
            // Keep every crest frame visible even if a slow update spans multiple frames.
            hoistFrame += Mathf.Min(1f, dt * 12f);
            int frame = Mathf.FloorToInt(hoistFrame);
            if (frame < flagFrames.Length)
            {
                flagHoist.sprite = flagFrames[frame];
                return;
            }
            SetFlagRaised(true);
            flagPulse.intensity = 3f;
        }

        void SetBeacon(bool on, bool burst = false)
        {
            if (ignition) ignition.enabled = on && burst;
            beaconOn=on;
            beaconTime=0f;
            if (beaconFire) beaconFire.SetActive(on);
            if (beaconRenderer)
            {
                Sprite s=null;
                if (on && beaconLitFrames!=null && beaconLitFrames.Length>0) s=beaconLitFrames[0];
                else if (beaconOffSprite!=null) s=beaconOffSprite;
                if (s!=null) beaconRenderer.sprite=s;
            }
        }
        void AnimateBeacon(float dt)
        {
            if (!beaconOn || beaconRenderer==null || beaconLitFrames==null || beaconLitFrames.Length==0) return;
            beaconTime+=dt;
            if (ignition && ignition.enabled)
            {
                int index = (int)(beaconTime * 16f);
                if (index < igniteFrames.Length) ignition.sprite = igniteFrames[index];
                else ignition.enabled = false;
            }
            int frame=Mathf.FloorToInt(beaconTime*12f)%beaconLitFrames.Length;
            if (beaconLitFrames[frame]!=null) beaconRenderer.sprite=beaconLitFrames[frame];
        }
        // Follow each deck to its edge, even when the hero advances several lessons in one leap.
        static readonly float[] CourierStops = { 6f, 7f, 12f, 17f, 22f };
        public static Vector3 CourierPosition(float x)
        {
            float Hop(float left, float right, float from, float to, float lift)
            {
                float t = Mathf.InverseLerp(left, right, x);
                return Mathf.Lerp(from, to, t) + 4f * lift * t * (1f - t);
            }
            float groundY = x < 5.5f ? Hop(4.25f, 5.5f, 0, 1.25f, .42f)
                : x < 10.5f ? Hop(8.25f, 10.5f, 1.25f, 2.7f, .65f)
                : Hop(20f, 22f, 2.7f, 0, .8f);
            return new Vector3(x, groundY);
        }

        void PlayCourier(Sprite[] frames, float fps)
        {
            if (courierRenderer==null) return;
            if (frames!=null && frames.Length>0)
            {
                int idx=Mathf.FloorToInt(courierTimer*fps)%frames.Length;
                if (frames[idx]!=null && courierRenderer.sprite!=frames[idx])
                    courierRenderer.sprite=frames[idx];
            }
            courierRenderer.flipX=!courierFaceRight;
        }
        void Begin()
        {
            p??=new FerryProgress();
            foreach (var target in targets) target.gameObject.SetActive(false);
            SetPage(Page.Play);
            if (!GameDataLoader.BalancePreview) hero.MaxHp=100;
            Place(Spawn[Step],Step==2?1.34f:Step==3?2.8f:.08f);
            if (Step < CourierStops.Length)
                messenger.position = CourierPosition(Step == 0 ? 4f : CourierStops[Step - 1]);
            startArrows=hero.MaxArrows;
            west.SetActive(p.rope);
            if (statueFire) statueFire.SetActive(p.lit);
            SetFlagRaised(Step > 4);
            SetBeacon(p.beacon);
            if (Step==12) hero.TryConsumeArrow();
            if (Step==19) hero.Fervor.SetPoints(25);
            if (Step==22 && p.anchorHp>0) Health(p.anchorHp,p.anchorAmmo,p.anchorEnergy);
            if (Step==23) SetPage(Page.Table);
            Prepare();
            overlayDirty=true;
        }
        void Prepare()
        {
            idle=0;
            if (Step==12 && hero.CurrentArrows>=hero.MaxArrows) hero.TryConsumeArrow();
            foreach (var t in targets)
            {
                bool active=t.id==Step || t.id==9 && Step==10 || t.id==18 && Step==19 && hero.Fervor.Points<25 ||
                    t.id==16 && (Step>=13 && Step<=16 && !p.rope || p.rope && Step>=16) ||
                    t.id==27 && Step==22 ||
                    t.id>=24 && t.id<=28 && Step==22;
                if (active) t.gameObject.SetActive(true);
                else t.Retire();
                if (active && t.id==16 && p.rope) t.Cut();
            }
            messenger.gameObject.SetActive(Step<5);
            if (Step==18) { healing=false; Health(60,hero.MaxArrows,0); }
            if (Step==20)
            {
                Health(50,hero.CurrentArrows,0);
                training.State.activeItems[0]=new ActiveItemSlotState{itemId="item_war_salve",charges=1,maxCharges=2};
            }
            if (Step==22 && p.anchorHp==0)
            {
                p.anchorHp=Mathf.Max(60,hero.CurrentHp);
                p.anchorAmmo=Mathf.Max(3,hero.CurrentArrows);
                p.anchorEnergy=Mathf.Max(25,hero.Fervor.Points);
                Health(p.anchorHp,p.anchorAmmo,p.anchorEnergy);
            }
            p.Save();
            overlayDirty=true;
        }
        void Advance()
        {
            if (Step>=22) return;
            Debug.Log($"FERRY step={Step} assisted={p.assisted} seconds={idle:F1} retries={p.attempts}");
            if (idle>=4) p.assisted=true;
            p.Mark();
            p.step++;
            Prepare();
            overlayDirty=true;
        }
        void Drop(){ if (Step==3 && X>=10.5f && X<=20f) dropped=true; }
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
            else if (id==28 && Step==22) return true;
            else return false;
            return true;
        }
        bool Guards => !T(24).IsAlive && !T(25).IsAlive;
        void Update()
        {
            var k=Keyboard.current;
            if (leaving) return;
            if (k!=null && k.f8Key.wasPressedThisFrame && (hud==null || page!=Page.Play)) LocalizationService.ToggleLanguage();
            if (signal>0 && page==Page.Play)
            {
                if (k!=null && k.escapeKey.wasPressedThisFrame) { SetPage(Page.Pause); return; }
                signal-=Time.deltaTime;
                if (signal<=0) SetPage(Page.Table);
                return;
            }
            if (k!=null && k.escapeKey.wasPressedThisFrame)
            {
                if (page==Page.Play) { SetPage(Page.Pause); return; }
                escDeferred=true;
                return;
            }
            if (page==Page.Table && k!=null && k.spaceKey.wasPressedThisFrame) { Roll(); return; }
            if (page==Page.Shrine && k!=null)
            {
                if (k.digit1Key.wasPressedThisFrame) { hero.HealToFull(); hero.RefillArrows(); p.Save(); overlayDirty=true; }
                else if (k.digit2Key.wasPressedThisFrame) { combat.CycleMeleeWeapon(); overlayDirty=true; }
                else if (k.digit3Key.wasPressedThisFrame) { hero.Fervor.SetPoints(100); overlayDirty=true; }
                else if (k.digit4Key.wasPressedThisFrame) SetPage(Page.Play);
                else if (k.digit5Key.wasPressedThisFrame) LocalizationService.ToggleLanguage();
            }
            if (page!=Page.Play) return;
            if (!hero.IsAlive) { SetPage(Page.Failed); return; }
            AnimateFlag(Time.deltaTime);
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
            if (Step<=4 && messenger!=null)
            {
                Vector3 before=messenger.position;
                messenger.position=CourierPosition(Mathf.MoveTowards(before.x, CourierStops[Step], 5f * Time.deltaTime));
                bool moving=(messenger.position-before).sqrMagnitude>0.0000001f;
                if (moving)
                {
                    if (Mathf.Abs(messenger.position.x-before.x)>0.00001f)
                        courierFaceRight=messenger.position.x>before.x;
                }
                else if (hero!=null)
                {
                    courierFaceRight=X>=messenger.position.x;
                }
                if (moving!=courierWasMoving) { courierWasMoving=moving; courierTimer=0f; }
                courierTimer+=Time.deltaTime;
                PlayCourier(moving?courierRunFrames:courierIdleFrames,moving?10f:8f);
            }
            if (Step>=11 && Step<=17 || Step==22)
            {
                float dist=Step==22?Mathf.Abs(X-130):Mathf.Min(Mathf.Abs(X-48),Mathf.Abs(X-58.2f));
                if ((Step>=12 || use) && dist<(use?3:1) && hero.CurrentArrows<hero.MaxArrows)
                {
                    hero.RefillArrows();
                    if (Step==12) Advance();
                }
            }
            if (Step>=13 && Step<=16 && use && Mathf.Abs(X-60)<2)
            {
                if (!p.lit) { p.lit=true; if (statueFire) statueFire.SetActive(true); hero.HealToFull(); hero.RefillArrows(); }
                else { p.visited=true; SetPage(Page.Shrine); }
                p.Save();
            }
            switch (Step)
            {
                case 0: if (X>4) Advance(); break;
                case 1: if (move.IsGrounded && X>5.5f && X<8.5f && y>1) Advance(); break;
                case 2: if (move.IsGrounded && X>=10.5f && X<=14.05f && y>2.4f) Advance(); break;
                case 3: if (dropped && move.IsGrounded && y<.5f) Advance(); break;
                case 4: if (TryTakeDispatch(use, X)) Advance(); break;
                case 14: if (p.lit) Advance(); break;
                case 15: if (p.visited) Advance(); break;
                case 16: if (west.activeSelf && bridgeDelay<=0) Advance(); break;
                case 17: if (X>71 && move.IsGrounded) Advance(); break;
                case 18: if (healing && hero.CurrentHp>60) Advance(); break;
                case 19:
                    if (hero.Fervor.Points>=25) T(18).Retire();
                    break;
                case 20:
                    if (X<=93 && (training.State.activeItems[0]==null || training.State.activeItems[0].charges<1 ||
                        training.State.activeItems[0].itemId!="item_war_salve"))
                        training.State.activeItems[0]=new ActiveItemSlotState{itemId="item_war_salve",charges=1,maxCharges=2};
                    if (X>93 && k!=null && k.digit1Key.wasPressedThisFrame)
                    {
                        hero.TryUseActiveItemSlot(0);
                        if (hero.CurrentHp>50)
                        {
                            training.State.activeItems[0]=new ActiveItemSlotState();
                            Advance();
                        }
                    }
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
                    if (use && p.Ignite(Guards,!T(26).IsAlive,east.activeSelf && bridgeDelay<=0,Mathf.Abs(X-149)<2 && move.IsGrounded))
                    {
                        MarkTutorialSeen();
                        SetBeacon(true, true); p.Save(); signal=1.8f; move.MovementLocked=true;
                        CombatEventBus.RaiseCombatSound(CombatSound.BrazierIgnite);
                    }
                    break;
            }
        }
        void FixedUpdate()
        {
            if (leaving) return;
            ClampHeroX();
        }
        void ClampHeroX()
        {
            if (page!=Page.Play || p==null || hero==null || move==null || move.Body==null) return;
            float cap=Limit[Mathf.Clamp(Step,0,Limit.Length-1)];
            if (Step==22) cap=!Guards?131:!east.activeSelf || bridgeDelay>0?138:152;
            float min=drilling?100:Step==22?112:Step>=18?72:Step>=11?46:0;
            if (X<min || X>cap)
            {
                float clampedX=Mathf.Clamp(X,min,cap);
                Vector2 v=move.Body.velocity;
                if ((X<min && v.x<0f) || (X>cap && v.x>0f)) v.x=0f;
                move.Body.velocity=v;
                Vector2 bp=move.Body.position;
                bp.x=clampedX;
                move.Body.position=bp;
                Vector3 tp=hero.transform.position;
                tp.x=clampedX;
                hero.transform.position=tp;
            }
        }
        void LateUpdate()
        {
            if (leaving)
            {
                if (overlayCanvasGo) overlayCanvasGo.SetActive(false);
                return;
            }
            if (escDeferred)
            {
                escDeferred=false;
                HandleEscape();
                if (leaving) return;
            }
            if (page!=Page.Play && !CampaignShell.Paused)
            {
                CampaignShell.Paused=true;
                Time.timeScale=0f;
            }
            AnimateBeacon(Time.deltaTime);
            if (embers != null)
                for (int i = 0; i < embers.Length; i++)
                {
                    float t = Mathf.Repeat(Time.time * (.12f + .02f * (i % 4)) + i * .618f, 1f);
                    embers[i].transform.position = new Vector3(i * 2.5f + t * 3f + Mathf.Sin(i + t * 6), .5f + t * 6);
                    embers[i].color = new Color(1f, .56f, .18f, .8f * Mathf.Sin(t * Mathf.PI));
                }
            UpdateOverlay();
            if (page!=Page.Play || p==null) return;
            ClampHeroX();
        }
    }
}

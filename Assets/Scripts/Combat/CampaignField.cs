using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using EpochOfWar.Player;
using EpochOfWar.Core;

namespace EpochOfWar.Combat
{
 [DefaultExecutionOrder(200)]
 public sealed class CampaignField : MonoBehaviour
 {
    public HeroVitalsAndFervor hero;
    public CampaignFighter[] fighters;
    public SpriteRenderer[] cover;
    public SpriteRenderer cart,signal,lever;
    public Sprite changed;
    public SpriteRenderer wood,mark;
    public Sprite cracked;
    public Sprite[] warning,sightline;
    public SpriteRenderer stand;
    Sprite standUp;
    bool flagSpent;
    CampaignFighter Commander=>fighters.First(a=>a.kind==5);
    bool phaseTwo,woodBroken;
    float cartStart,impact,nextImpact;
    int batch;
    bool waiting, door, lowering;
    float settles;
    Sprite lockSprite;
    Vector3 originalFlag;
    public bool CanUse(int action)=>!finished && hero.IsAlive && (action switch {
        0=>!used,1=>!cartMoving,2=>!transform.Find("Middle span").gameObject.activeSelf,
        3=>eliteDown && !cleared && !lowering,4=>!door,6=>bridge && !flagSpent && Commander.isActiveAndEnabled && Commander.IsAlive,5=>phaseTwo && !used && fighters[0].IsAlive,_=>false});
    public void Operate(int action)
    {
        if(!CanUse(action))return;
        if(action>=1 && action<=4)campaign?.MarkField(1<<action);
        switch(action){
            case 4: door=true;used=false;break;
            case 0: fighters[0].Cancel(2.2f);used=true;break;
            case 1: cartMoving=true;cartStart=Time.time;break;
            case 2: transform.Find("Middle span").gameObject.SetActive(true);break;
            case 3:
                if (IsIronBridge)
                    CombatEventBus.RaiseCombatSound(CombatSound.IronBridgeWinch);
                lowering=true;settles=Time.time+.9f;
                break;
            case 6: flagSpent=true;Commander.Cancel(2);break;
            case 5: fighters[0].CutFlag();used=true;break;
        }
    }
    public Sprite[] still,run,slash,fire,down;
    public bool gate,bridge,farm;
    public int length;
    HeroAnimatorDriver driver;
    int wave=-1;
    bool cleared,finished,cartMoving,used,dead,eliteDown,falling;
    Vector3 safe=new Vector3(6,.1f,0);
    RunStateService campaign;
    HeroMovementController movement;
    int fallCost;
    Sprite initial;
        private bool IsIronBridge => bridge && gameObject.scene.name == "Era4_IronBridgeTrench";
    static readonly string[] ids={"enm_e4_line","enm_e4_bayonet","enm_e4_flag","enm_e4_grenadier","enm_e4_elite_grenadier_officer","enm_e4_bridge_cmd","boss_e3_constantine_xi","boss_e4_marshal_ney"};
    internal static string FighterId(int kind) => ids[kind];
    void Start()
    {
        driver=hero.GetComponent<HeroAnimatorDriver>();
        var data=GameDataLoader.LoadAll();
        var trial=data.Trial??JsonUtility.FromJson<BalanceTrial>(Resources.Load<TextAsset>("Data/balance_trial").text);
        foreach(var a in fighters)
        {
            var id=ids[a.kind];
            if(a.kind>=6){
                var b=data.GetBoss(id);hazard=b.previewHazard;a.Configure(b);a.Setup(this,b.maxHp,b.previewDamage,b.phase2HpThresholdPct);
            }else{
                var e=trial.era4Enemies.FirstOrDefault(v=>v.id==id)??data.GetEnemy(id);
                a.Setup(this,e.maxHp,e.previewDamage,0);
            }
        }
        movement=hero.GetComponent<HeroMovementController>();
        initial=signal.sprite;originalFlag=signal.transform.position;
        if(wood)intact=wood.sprite;
        fallCost=trial.fallDamage;
        var active=RunStateService.Active;
        if(active!=null && active.LateTrial && active.State.pendingBattleStageId==gameObject.scene.name)
            campaign=active;
        eliteDown=campaign?.State.fieldEliteDown==true;
        if(stand)standUp=stand.sprite;
        if(lever)lockSprite=lever.sprite;
        if(campaign!=null && length>40){
            foreach(var sw in GetComponentsInChildren<CampaignSwitch>(true).Concat(FindObjectsOfType<CampaignSwitch>()).Distinct())
                if(sw.owner==this && campaign.FieldHas(1<<sw.action)){
                    sw.enabled=false;
                    sw.GetComponent<SpriteRenderer>().sprite=sw.released;
                }
            if(bridge && campaign.FieldHas(2)){cartMoving=true;cartStart=Time.time;}
            if(bridge && campaign.FieldHas(4))transform.Find("Middle span").gameObject.SetActive(true);
            door=campaign.FieldHas(16);
        }
        if(bridge && (campaign?.State.fieldSpan==true || campaign?.FieldHas(8)==true))
        {
            transform.Find("Final span").gameObject.SetActive(true);
            lever.sprite=changed;cleared=true;
        }
        Next(campaign?.State.fieldWave??0,campaign?.State.fieldBatch??0,campaign?.State.fieldWaiting??false);
        CombatEventBus.RaiseToast(LocalizationService.Get(gameObject.scene.name switch
        {
            "Era3_Boss_StRomanus" => "hud.objective.romanus",
            "Era4_LaHayeSainte" => "hud.objective.farm",
            "Era4_IronBridgeTrench" => "hud.objective.iron_bridge",
            _ => "hud.objective.waterloo"
        }));
    }
    public void Defeated(CampaignFighter unit)
    {
        if(unit.wave==5)eliteDown=true;
        if(unit.kind>=6){mark.enabled=false;if(campaign!=null)hero.SetVictorySafeState();}
        if(unit.kind==2)CancelVolley();
        if(campaign==null || unit.kind>=6)return;
        campaign.State.fieldEliteDown=eliteDown;
        if(campaign.ClaimSpawn(name+"/"+unit.wave+"/"+unit.transform.GetSiblingIndex()))
        {
            campaign.State.fieldEscrow+=campaign.Data.GetEnemy(ids[unit.kind]).goldFirstClear;
            if(unit.kind<4 && campaign.HasRelic("relic_ash_medallion"))
                hero.RestoreHealth(campaign.ClaimMedallionHeal(hero.MaxHp-hero.CurrentHp));
        }
        campaign.Save();
    }
    CampaignFighter[] group;
    int Limit=>campaign!=null && campaign.State.clearedMask==0?campaign.Data.Trial.waveSize:4;
    void Next(int id,int offset=0,bool done=false)
    {
        wave=id;batch=offset;waiting=done;
        group=fighters.Where(a=>a.wave==wave).Skip(batch).Take(Limit).ToArray();
        if(campaign!=null){
            campaign.State.fieldWave=id;campaign.State.fieldBatch=batch;campaign.State.fieldWaiting=done;
            campaign.Save();
        }
        if(!done&&!eliteDown)foreach(var a in group)a.gameObject.SetActive(true);
    }
    bool engaged;
    public float VolleyDelay(){
        float gap=0;
        for(int i=0;i<=40;i++){
            float nearest=40;
            foreach(var wall in cover)if(wall && wall!=cart && wall.enabled)
                nearest=Mathf.Min(nearest,Mathf.Abs(wall.transform.position.x-i));
            gap=Mathf.Max(gap,nearest);
        }
        return Mathf.Max(2.05f,gap/Mathf.Max(1,movement.BaseMoveSpeed)+.65f);
    }
    public bool SafeStart=>length>40 && wave==0 && !engaged;
    public bool ProtectedNow=>Protection(false);
    public string Objective(){
        bool en=LocalizationService.IsEnglish;
        if(length==40){
            if(gate)return phaseTwo?(en?"Dodge rock shadows | F: counterweight":"避开落石阴影 · F 断配重"):(en?"Break guard or flank | F: counterweight":"破盾或绕背 · F 断配重");
            return phaseTwo?(en?"Dodge artillery, cut the flag":"避开炮击 · 砍断旗座"):(en?"Take cover on flag raise":"举旗时躲入土垒");
        }
        if(SafeStart)return en?"Watch the tracer. Cross x12 to fight.":"观察齐射预警 · 越过 12 米线开始战斗";
        if(cleared)return en?"Exit on the right →":"出口在右侧 →";
        if(bridge && eliteDown)return lowering?(en?"Wait for bridge":"等待桥板落稳"):(en?"F: winch at 263":"前往 263 米绞盘按 F");
        var foe=group?.FirstOrDefault(a=>a.isActiveAndEnabled && a.IsAlive);
        if(foe)return (en?"Enemy ":"\u654c\u4eba ")+Mathf.RoundToInt(foe.transform.position.x)+"m "+(hero.transform.position.x>foe.transform.position.x?"\u2190":"\u2192");
        if(farm && wave==2 && !door)return en?"Unlock rear door at 161 (F)":"后门上锁 · 161 米处按 F";
        if(bridge && wave==2 && !transform.Find("Middle span").gameObject.activeSelf)return en?"F: sling at 175":"吊桥上锁 · 175 米吊索按 F";
        if(farm && wave==2)return en?"← Return to courtyard":"← 折返中庭旗台";
        return en?"Advance →":"继续向右 →";
    }
    public bool NearWave(CampaignFighter actor)
    {
        // Keep bypassed troops pursuing. Do not wake distant troops ahead of the player.
        return length==40 || actor.transform.position.x-hero.transform.position.x<32;
    }
    public void CancelVolley()
    {
        foreach(var a in group)if(a.IsAlive && a.kind==0)a.Cancel(2.5f);
    }
    Sprite intact;
    float woodUntil;
    public bool Covered()=>Protection(true);
    bool Protection(bool hit)
    {
        var p=hero.transform.position;
        if(wood && Mathf.Abs(p.x-wood.transform.position.x)<2 && p.y<2 && (!woodBroken||Time.time<woodUntil)){
            if(hit && !woodBroken){CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);woodBroken=true;woodUntil=Time.time+.3f;wood.sprite=cracked;}
            return true;
        }
        bool inside=cover.Any(r=>r && r.enabled && Mathf.Abs(p.x-r.transform.position.x)<1.6f && Mathf.Abs(p.y-r.bounds.min.y)<2);
        if(hit && inside)CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
        return inside;
    }
    public void PhaseTwo(){
        if(phaseTwo)return;
        phaseTwo=true;signal.sprite=changed;nextImpact=Time.time;
    }
    public bool TryBarrage()
    {
        if(mark.enabled || !phaseTwo || Time.time<nextImpact)return false;
        mark.enabled=true;impact=Time.time+1.4f;
        mark.transform.position=new Vector3(Mathf.Clamp(hero.transform.position.x,2,38),.25f,0);
        return true;
    }
    void Barrage(float x)
    {
        if(!phaseTwo || !fighters[0].IsAlive){mark.enabled=false;return;}
        if(!mark.enabled)return;
        mark.sprite=warning[Mathf.Clamp((int)((1-(impact-Time.time)/1.4f)*warning.Length),0,warning.Length-1)];
        if(Time.time<impact)return;
        mark.enabled=false;nextImpact=Time.time+3;
        if(!gate && !used)signal.transform.position=new Vector3(mark.transform.position.x<20?31:9,originalFlag.y,0);
        if(Mathf.Abs(x-mark.transform.position.x)<2)
            DamageRules.ApplyHostileDamage(hero,Vector2.up,2,gameObject,damage:hazard,attackId:DamageRules.NewAttackId());
    }
    int hazard;
    void LateUpdate()
    {
        if(gate || !driver)return;
        var frames=driver.CurrentClip switch {
            HeroAnimClip.Idle=>still,HeroAnimClip.Run=>run,HeroAnimClip.Death=>down,
            HeroAnimClip.RangedShot=>fire,HeroAnimClip.BowWalkAim=>fire,
            HeroAnimClip.Combo30=>slash,_=>null};
        if(frames is { Length: > 0 })
            driver.targetRenderer.sprite=frames[driver.CurrentFrameIndex%frames.Length];
    }
    void Update()
    {
        if(finished || Time.timeScale<=0)return;
        if(!hero.IsAlive){dead=true;mark.enabled=false;return;}
        if(dead){
            dead=false;engaged=false;
            if(stand && !eliteDown){flagSpent=false;stand.sprite=standUp;stand.GetComponent<CampaignSwitch>().enabled=true;}
            falling=false;
            if(!eliteDown && !waiting)foreach(var a in group)a.Restart();
            if(length==40){
                used=phaseTwo=woodBroken=false;signal.transform.position=originalFlag;signal.sprite=initial;if(wood)wood.sprite=intact;
                var sw=(gate?lever:signal).GetComponent<CampaignSwitch>();sw.enabled=true;
                if(lever){lever.enabled=true;lever.sprite=lockSprite;}
            }
        }
        var pos=hero.transform.position;
        float x=pos.x;
        if(!engaged && length>40 && wave==0 && x>=12){
            engaged=true;
            foreach(var unit in group)if(unit.IsAlive)unit.Cancel(.15f);
        }
        if(length==40)Barrage(x);
        bool interact=Keyboard.current!=null && Keyboard.current.fKey.wasPressedThisFrame;
        if(bridge){
            if(interact && Mathf.Abs(x-247)<3)stand.GetComponent<CampaignSwitch>().OnShotByHeroArrow(pos,Vector2.right,hero.gameObject);
            if(interact && Mathf.Abs(x-30)<3)Operate(1);
            if(interact && Mathf.Abs(x-175)<3)Operate(2);
            if(cartMoving){
                float elapsed=Time.time-cartStart;
                float stops=Mathf.Floor(elapsed/5)+Mathf.Clamp01((elapsed%5)/3);
                cart.transform.position=new Vector3(32+20*Mathf.PingPong(stops,5),0,0);
            }
            movement.TerrainSpeedMultiplier=pos.y< -1 && x>36 && x<135?.70f:1f;
            if(movement.IsGrounded && pos.y>=-.1f && (x<176 || (x>186 && x<264) || x>274)){
                safe=new Vector3(x,.15f,0);falling=false;
            }
            if(pos.y < -4.2f && (!falling || pos.y< -6)){
                falling=true;
                hero.RecoverFromFall(fallCost,safe);
                return;
            }
        }
        if(!gate && length==40 && interact && Mathf.Abs(x-signal.transform.position.x)<3)
            signal.GetComponent<CampaignSwitch>().OnShotByHeroArrow(pos,Vector2.right,hero.gameObject);
        if(gate && !used && interact && Mathf.Abs(x-32)<3){
            Operate(0);lever.enabled=false;
        }
        if(!eliteDown && group.Any(a=>a.gameObject.activeSelf && a.IsAlive))return;
        if(length>40 && !waiting && !eliteDown){
            int after=batch+group.Length;
            if(fighters.Count(a=>a.wave==wave)>after){Next(wave,after);return;}
            Next(wave,batch,true);
        }
        if(farm && wave==2 && !door){
            if(interact && Mathf.Abs(x-161)<4)Operate(4);
            if(!door){if(!used){CombatEventBus.RaiseToast("向右击开后门锁 / Break the rear lock");used=true;}return;}
            used=false;
        }
        if(bridge && wave==2 && !transform.Find("Middle span").gameObject.activeSelf)return;
        if(lowering){
            if(Time.time<settles)return;
            transform.Find("Final span").gameObject.SetActive(true);
            if(campaign!=null){campaign.State.fieldSpan=true;campaign.Save();}
            lowering=false;cleared=true;
            if (IsIronBridge)
                CombatEventBus.RaiseCombatSound(CombatSound.IronBridgeDrop);
            CombatEventBus.RaiseToast("前往出口 / Reach the exit");
        }
        if(length==40){Complete(true);return;}
        switch(wave)
        {
            case 0: if(x>=(farm?75:50)) Next(pos.y>(farm?1.5f:-1.5f)?1:11);break;
            case 1: case 11: if(x>=(farm?109:136))Next(2);break;
            case 2:
                if(farm && x>102){if(!used)CombatEventBus.RaiseToast("返回中庭旗台 / Return to the courtyard");used=true;return;}
                if(farm || x>=185)Next(3);break;
            case 3: Next(4);break;
            case 4: if(x>=220)Next(5);break;
            case 5:
                if(!cleared){
                    lever.sprite=changed;
                    if(bridge){
                        if(!interact || Mathf.Abs(x-263)>4){if(!used)CombatEventBus.RaiseToast("F 放桥 / Lower bridge");used=true;return;}
                        Operate(3);return;
                    }else signal.enabled=false;
                    cleared=true;
                    CombatEventBus.RaiseToast("前往出口 / Reach the exit");
                }
                if(x>=length-5)Complete(false);
                break;
        }
    }
    void Complete(bool boss)
    {
        finished=true;
        var service=RunStateService.Active;
        if(service!=null && service.LateTrial && service.State.pendingBattleStageId==gameObject.scene.name){
            try {service.RecordBattleVictory(service.TrialStageReward(gameObject.scene.name,boss),boss);}
            catch(System.IO.IOException){finished=false;CombatEventBus.RaiseToast("保存失败 / Retry");return;}
            SceneManager.LoadScene("WorldMap_Main");
        }else CombatEventBus.RaiseToast("关卡完成 / Stage clear");
    }
 }
}

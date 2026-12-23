using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using EpochOfWar.Player;
using UnityEngine.Rendering.Universal;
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
    public CampaignEffects effects = new CampaignEffects();
    public Sprite cracked, destroyed, fenceDown;
    public SpriteRenderer eastFence, middleLeaf, finalLeaf;
    public Sprite[] minecart, winch, fallingBridge, beacon, lowerFlag;
    public GameObject beaconGlow;
    float middleStart = -1, flagStart = float.PositiveInfinity;
    const float DropSeconds = .9f;

    void FinishSpan(bool final)
    {
        transform.Find(final ? "Final span" : "Middle span").gameObject.SetActive(true);
        var leaf = final ? finalLeaf : middleLeaf;
        if (leaf) leaf.enabled = false;
        if (!final) { middleStart = -1; return; }
        lever.sprite = changed;
        cleared = true;
        lowering = false;
        if (beaconGlow) beaconGlow.SetActive(true);
        CampaignEffects.Pose(signal, beacon, 0);
    }

    void RefreshFence()
    {
        if (!farm || !eastFence) return;
        if (door) eastFence.sprite = fenceDown;
        var col = eastFence.GetComponent<Collider2D>();
        if (col) col.enabled = !door;
    }

    void AnimateProps()
    {
        if (farm)
        {
            RefreshFence();
            if (wave >= 3 && wave <= 5 && float.IsPositiveInfinity(flagStart)) flagStart = Time.time;
            if (Time.time >= flagStart && signal && lowerFlag is { Length: > 0 })
                CampaignEffects.Pose(signal, lowerFlag, Time.time - flagStart);
            return;
        }
        if (!bridge) return;
        if (middleStart >= 0)
        {
            float t = (Time.time - middleStart) / DropSeconds;
            CampaignEffects.Pose(middleLeaf, fallingBridge, t);
            if (t >= 1) FinishSpan(false);
        }
        if (lowering)
        {
            float t = 1 - (settles - Time.time) / DropSeconds;
            CampaignEffects.Pose(lever, winch, t);
            CampaignEffects.Pose(finalLeaf, fallingBridge, t);
        }
        if (cleared) CampaignEffects.Pose(signal, beacon, Mathf.Repeat(Time.time * 1.5f, 1));
    }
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
        0=>!used,1=>!cartMoving,2=>middleStart<0 && !transform.Find("Middle span").gameObject.activeSelf,
        3=>eliteDown && !cleared && !lowering,4=>!door,6=>bridge && !flagSpent && Commander.isActiveAndEnabled && Commander.IsAlive,5=>phaseTwo && !used && fighters[0].IsAlive,_=>false});
    public void Operate(int action)
    {
        if(!CanUse(action))return;
        if(action>=1 && action<=4)campaign?.MarkField(1<<action);
        switch(action){
            case 4: door=true;used=false;RefreshFence();break;
            case 0: fighters[0].Cancel(2.2f);used=true;break;
            case 1: cartMoving=true;cartStart=Time.time;break;
            case 2: middleStart=Time.time;used=false;break;
            case 3:
                if (IsIronBridge)
                    CombatEventBus.RaiseCombatSound(CombatSound.IronBridgeWinch);
                lowering=true;settles=Time.time+DropSeconds;
                break;
            case 6: flagSpent=true;Commander.Cancel(2);break;
            case 5: fighters[0].CutFlag();used=true;break;
        }
    }
    public bool gate,bridge,farm;
    public int length;
    int wave=-1;
    bool cleared,finished,cartMoving,used,dead,eliteDown,falling;
    Vector3 safe=new Vector3(6,.1f,0);
    RunStateService campaign;
    HeroMovementController movement;
    int fallCost;
    Sprite initial;
    float cartOriginX = 34f;
    bool subscribed;
        private bool IsIronBridge => bridge && gameObject.scene.name == "Era4_IronBridgeTrench";
    static readonly string[] ids={"enm_e4_line","enm_e4_bayonet","enm_e4_flag","enm_e4_grenadier","enm_e4_elite_grenadier_officer","enm_e4_bridge_cmd","boss_e3_constantine_xi","boss_e4_marshal_ney"};
    public static string FighterId(int kind) => kind switch
    {
        CampaignFighter.Sapper => "enm_e4_sapper",
        CampaignFighter.Voltigeur => "enm_e4_voltigeur",
        CampaignFighter.Rocketeer => "enm_e4_rocketeer",
        _ => ids[kind]
    };

    internal static BalanceTrial Roster(GameDataLoader data) => data.Trial ??
        JsonUtility.FromJson<BalanceTrial>(Resources.Load<TextAsset>("Data/balance_trial").text);

    internal void CleaveWood(Vector2 origin, float direction, float reach)
    {
        if (!wood || woodBroken || Mathf.Abs(wood.bounds.min.y - origin.y) > 1) return;
        float distance = (wood.bounds.center.x - origin.x) * direction;
        if (distance < 0 || distance > reach + wood.bounds.extents.x) return;
        woodBroken = true;
        woodUntil = 0;
        wood.sprite = destroyed;
        effects.Play(this, effects.wood, wood.bounds.center, .4f);
        CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
    }

    public Light2D storm;
    internal static void ArtilleryFlashes(Light2D[] batteries, SpriteRenderer[] flashes = null, Sprite[] frames = null)
    {
        if (batteries == null) return;
        for (int i = 0; i < batteries.Length; i++)
        {
            if (!batteries[i]) continue;
            float age = Mathf.Repeat(Time.time + i * 2.3f, 5.7f);
            batteries[i].intensity = .24f + 2.6f * Mathf.Clamp01(1 - age * 4);
            if (flashes == null || i >= flashes.Length || !flashes[i] || frames == null || frames.Length == 0) continue;
            flashes[i].enabled = age < .32f;
            if (flashes[i].enabled) CampaignEffects.Pose(flashes[i], frames, age / .32f);
        }
    }

    internal static void Lightning(Light2D light, float baseline)
    {
        if (!light) return;
        float t = Mathf.Repeat(Time.time + 3, 9.7f);
        light.intensity = baseline + .26f * Mathf.Clamp01(1 - t * 8)
            + .13f * Mathf.Clamp01(1 - Mathf.Abs(t - .23f) * 14);
    }
    void OnEnable() => EnsureSubscribed();

    void EnsureSubscribed()
    {
        if (subscribed) return;
        subscribed = true;
        if (hero && (farm || bridge))
        {
            movement = hero.GetComponent<HeroMovementController>();
            if (movement) movement.DroppedThrough += TrackDrop;
        }
        CombatEventBus.OnHeroRespawned += HandleHeroRespawned;
    }

    void Unsubscribe()
    {
        if (!subscribed) return;
        subscribed = false;
        if (movement) movement.DroppedThrough -= TrackDrop;
        CombatEventBus.OnHeroRespawned -= HandleHeroRespawned;
    }

    void HandleHeroRespawned(string checkpointId, Vector3 position)
    {
        if (!this) return;
        ResetOnRespawn();
    }

    void ResetOnRespawn()
    {
        dead = false;
        engaged = false;
        falling = false;
        used = false;
        woodHits = 0;
        woodUntil = 0f;
        woodBroken = false;
        if (wood && intact) wood.sprite = intact;
        if (stand && !eliteDown)
        {
            flagSpent = false;
            if (standUp) stand.sprite = standUp;
            var standSwitch = stand.GetComponent<CampaignSwitch>();
            if (standSwitch) standSwitch.enabled = true;
        }
        if (!eliteDown && !waiting && group != null)
            foreach (var a in group)
                if (a) a.Restart();
        if (length == 40)
        {
            used = phaseTwo = false;
            if (signal)
            {
                signal.transform.position = originalFlag;
                signal.sprite = initial;
            }
            var sw = (gate ? lever : signal)?.GetComponent<CampaignSwitch>();
            if (sw) sw.enabled = true;
            if (lever) { lever.enabled = true; lever.sprite = lockSprite; }
        }
        if (cart)
        {
            bool resume = campaign != null && campaign.FieldHas(1 << 1);
            cartMoving = resume;
            cartStart = resume ? Time.time : 0f;
            cart.transform.position = new Vector3(cartOriginX, 0f, 0f);
        }
        if (mark) mark.enabled = false;
        if (farm) RefreshFence();
    }

    void Start()
    {
        EnsureSubscribed();
        var data=GameDataLoader.LoadAll();
        var trial=Roster(data);
        foreach(var a in fighters)
        {
            var id=FighterId(a.kind);
            if(a.kind>=6){
                var b=data.GetBoss(id);hazard=b.hazardDamage;a.Configure(b);a.Setup(this,b.maxHp,b.attackDamage,b.phase2HpThresholdPct);
            }else{
                var e=trial.era4Enemies.FirstOrDefault(v=>v.id==id)??data.GetEnemy(id);
                a.ConfigureSoldier(e, data.Enemies.combatRules,
                    data.GetEnemy("enm_e4_elite_grenadier_officer").moveSpeedPx / 16f);
                // Trial-only troops inherit the development damage lock from line infantry.
                int power = data.Trial != null ? e.attackDamage : (data.GetEnemy(id) ?? data.GetEnemy(ids[0])).attackDamage;
                a.Setup(this,e.maxHp,power,0);
            }
        }
        movement=hero.GetComponent<HeroMovementController>();
        initial=signal ? signal.sprite : null;originalFlag=signal ? signal.transform.position : Vector3.zero;
        if(wood)intact=wood.sprite;
        cartOriginX = cart ? cart.transform.position.x : 34f;
        fallCost=trial.fallDamage;
        var active=RunStateService.Active;
        if(active!=null && active.State?.pendingBattleStageId==gameObject.scene.name)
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
            if(bridge && campaign.FieldHas(4))FinishSpan(false);
            door=campaign.FieldHas(16);
        }
        if(bridge && (campaign?.State.fieldSpan==true || campaign?.FieldHas(8)==true))
        {
            FinishSpan(true);
        }
        Next(campaign?.State.fieldWave??0,campaign?.State.fieldBatch??0,campaign?.State.fieldWaiting??false);
        if (farm && wave >= 3 && wave <= 5) flagStart = Time.time - 1;
        AnimateProps();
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
            campaign.State.fieldEscrow+=unit.GoldReward;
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
    public void Engage()=>engaged=true;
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
        if (bridge && middleStart >= 0) return en ? "Wait for bridge" : "\u7b49\u5f85\u6865\u677f\u843d\u7a33";
        if(bridge && wave==2 && !transform.Find("Middle span").gameObject.activeSelf)return en?"F: sling at 175":"吊桥上锁 · 175 米吊索按 F";
        if(farm && wave==2)return en?"← Return to courtyard":"← 折返中庭旗台";
        return en?"Advance →":"继续向右 →";
    }
    public void CancelVolley()
    {
        if(group!=null)foreach(var a in group)if(a.IsAlive && a.kind==0)a.Cancel(2.5f);
    }
    Sprite intact;
    float woodUntil;
    int woodHits;
    public bool Covered()=>Protection(true);
    bool Protection(bool hit)
    {
        var p=hero.transform.position;
        if(wood && Mathf.Abs(p.x-wood.transform.position.x)<2 && p.y<2 && (!woodBroken||Time.time<woodUntil)){
            if (hit && !woodBroken && Time.time >= woodUntil)
            {
                CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
                woodBroken = ++woodHits >= 2;
                woodUntil = Time.time + .3f;
                wood.sprite = woodBroken ? destroyed : cracked;
                effects.Play(this, effects.wood, wood.bounds.center, .4f);
            }
            return true;
        }
        var inside=cover.FirstOrDefault(r=>r && r.enabled && Mathf.Abs(p.x-r.transform.position.x)<1.6f && Mathf.Abs(p.y-r.bounds.min.y)<2);
        if(hit && inside)
        {
            CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
            effects.Play(this, effects.stone, inside.bounds.center, .4f);
        }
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
    // Shared by the scene builder and input handling so every visible stair is usable.
    public static readonly Vector2 LadderFoot = new Vector2(118,-3);
    public static readonly Vector2[] StairFeet =
    {
        new Vector2(44,-3), new Vector2(72,-3), new Vector2(104,-3), new Vector2(128,-3), new Vector2(246,0)
    };

    static readonly Vector2[] ClimbFeet = StairFeet.Append(LadderFoot).ToArray();

    // The 2.45-unit hero can land on a 1.5-unit step before clearing the dropped
    // platform. Release the movement controller's ignore pair on that landing.
    static readonly System.Reflection.MethodInfo RestoreDrop =
        typeof(HeroMovementController).GetMethod("RestorePlatformCollision",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    bool dropPending;
    void TrackDrop() => dropPending = true;

    void RestoreDropIfNeeded()
    {
        if (!dropPending) return;
        RestoreDrop?.Invoke(movement, null);
        dropPending = false;
    }

    bool climbing;
    Vector2 ladderTop;
    float savedGravity;

    float climbElapsed;
    void BeginClimb(Vector3 pos)
    {
        var keys = Keyboard.current;
        if (climbing || movement.MovementLocked || keys == null ||
            !(keys.wKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame)) return;
        foreach (var foot in ClimbFeet)
        {
            float height = pos.y - foot.y;
            if (Mathf.Abs(pos.x - foot.x) > 1.6f ||
                (Mathf.Abs(height) > 1f && Mathf.Abs(height - 1.5f) > 1f)) continue;
            climbing = true;
            movement.MovementLocked = true;
            ladderTop = foot + Vector2.up * 3.15f;
            climbElapsed = 0f;
            var heroCombat = hero.GetComponent<HeroCombatController>();
            if (heroCombat) heroCombat.InterruptAttack();
            savedGravity = movement.Body.gravityScale;
            movement.Body.bodyType = RigidbodyType2D.Kinematic;
            movement.Body.gravityScale = 0;
            movement.Body.velocity = Vector2.zero;
            return;
        }
    }

    void FixedUpdate()
    {
        if (dropPending && movement.IsGrounded && !climbing) RestoreDropIfNeeded();
        if (!climbing) return;
        var rb = movement.Body;
        climbElapsed += Time.fixedDeltaTime;
        var keys = Keyboard.current;
        bool cancel = !hero.IsAlive || climbElapsed > 1.4f ||
            Vector2.Distance(rb.position, ladderTop) < .025f ||
            (keys != null && (keys.spaceKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame ||
                keys.downArrowKey.wasPressedThisFrame));
        if (cancel)
        {
            EndClimb();
            return;
        }
        float climbSpeed = movement.BaseMoveSpeed;
        rb.MovePosition(Vector2.MoveTowards(rb.position, ladderTop, climbSpeed * Time.fixedDeltaTime));
    }

    void EndClimb()
    {
        if (!climbing || !movement) return;
        climbing = false;
        RestoreDropIfNeeded();
        var rb = movement.Body;
        if (rb)
        {
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = savedGravity;
            rb.velocity = Vector2.zero;
        }
        if (hero && hero.IsAlive) movement.MovementLocked = false;
    }

    void OnDisable()
    {
        Unsubscribe();
        EndClimb();
        if (effects != null) effects.Clear(this);
    }

    void Update()
    {
        if(finished || Time.timeScale<=0)return;
        Lightning(storm, .82f);
        AnimateProps();
        if(!hero.IsAlive){EndClimb();dead=true;mark.enabled=false;return;}
        if(dead){ dead=false; ResetOnRespawn(); }
        var pos=hero.transform.position;
        float x=pos.x;
        if(!engaged && length>40 && wave==0 && x>=12){
            engaged=true;
            foreach(var unit in group)if(unit.IsAlive)unit.Cancel(.15f);
        }
        if(length==40)Barrage(x);
        if(bridge){
            BeginClimb(pos);
            if(cartMoving){
                float elapsed=Time.time-cartStart;
                CampaignEffects.Pose(cart, minecart, Mathf.Repeat(Mathf.Min(elapsed % 5, 3), 1));
                float stops=Mathf.Floor(elapsed/5)+Mathf.Clamp01((elapsed%5)/3);
                cart.transform.position=new Vector3(cartOriginX+20*Mathf.PingPong(stops,5),0,0);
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
        if(!eliteDown && group.Any(a=>a.gameObject.activeSelf && a.IsAlive))return;
        if(length>40 && !waiting && !eliteDown){
            int after=batch+group.Length;
            if(fighters.Count(a=>a.wave==wave)>after){Next(wave,after);return;}
            Next(wave,batch,true);
        }
        if(farm && wave==2 && !door){
            if(!used){CombatEventBus.RaiseToast("向右击开后门锁 / Break the rear lock");used=true;}return;
        }
        if(bridge && wave==2 && !transform.Find("Middle span").gameObject.activeSelf){
            if (middleStart >= 0) return;
            if(!used)CombatEventBus.RaiseToast("F 放下中段铁桥 / Lower the middle iron span");
            used=true;
            return;
        }
        if(lowering){
            if(Time.time<settles)return;
            FinishSpan(true);
            if(campaign!=null){campaign.State.fieldSpan=true;campaign.Save();}
            if (IsIronBridge)
                CombatEventBus.RaiseCombatSound(CombatSound.IronBridgeDrop);
            CombatEventBus.RaiseToast("前往出口 / Reach the exit");
        }
        if(length==40){Complete(true);return;}
        switch(wave)
        {
            case 0: if(x>=(farm?90:50)) Next(pos.y>(farm?1.5f:-1.5f)?1:11);break;
            case 1: case 11: if(x>=(farm?109:136))Next(2);break;
            case 2:
                if(farm && x>102){if(!used)CombatEventBus.RaiseToast("返回中庭旗台 / Return to the courtyard");used=true;return;}
                if(farm || x>=185)Next(3);break;
            case 3: if (x >= (farm ? 174 : 215)) Next(4);break;
            case 4: if(x>=220)Next(5);break;
            case 5:
                if(!cleared){
                    lever.sprite=changed;
                    if(bridge){
                        if(!used)CombatEventBus.RaiseToast("F 放桥 / Lower bridge");
                        used=true;
                        return;
                    }
                    cleared=true;
                    CombatEventBus.RaiseToast("前往出口 / Reach the exit");
                }
                if(x>=length-5)Complete(false);
                break;
        }
    }
    void Complete(bool boss)
    {
        if(finished)return;
        finished=true;
        var service=RunStateService.Active;
        bool matches=service!=null && service.State?.pendingBattleStageId==gameObject.scene.name;
        int reward=service!=null && service.LateTrial
            ? service.TrialStageReward(gameObject.scene.name,boss)
            : (boss?220:120);
        if(matches){
            try {service.RecordBattleVictory(reward,boss);}
            catch(System.IO.IOException){finished=false;CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.save_retry"));return;}
        }
        var elite=fighters!=null?fighters.FirstOrDefault(f=>f && f.kind>=4):null;
        int kind=boss?6:(elite?elite.kind:0);
        CombatEventBus.RaiseEnemyKilled(FighterId(kind),boss || kind>=4,reward);
        SceneManager.LoadScene("WorldMap_Main");
    }
 }
}

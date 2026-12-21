using EpochOfWar.Core;
using UnityEngine;

namespace EpochOfWar.Combat
{
 public sealed class CampaignFighter : MonoBehaviour, INavalVolleyTarget
 {
    public int kind, wave;
    public Sprite[] idle,walk,hit,death,charge,command,stagger;
    enum Move { Approach, Windup, Thrust, Volley, Rush, Stunned, Rest }
    Move move;
    float until, direction;
    int secondary, heavy;
    bool second, skipVolley, struck, followRush;
    public bool SecondPhase=>second;
    public string ActionName=>move.ToString();
    public void CutFlag(){
        skipVolley=true;
        if(move==Move.Volley){ClearCues();skipVolley=false;Rest(2);}
    }
    public void Configure(BossData boss){secondary=boss.SecondaryDamage;heavy=boss.HeavyDamage;}
    void Rest(float seconds){move=Move.Rest;until=Time.time+seconds;}
    void Strike(int power){
        if(struck || field.SafeStart)return;
        Debug.Log($"ARES incoming scene={gameObject.scene.name} attacker={name} move={move} t={Time.time:F2} damage={power}");
        struck=true;
        DamageRules.ApplyHostileDamage(field.hero,Vector2.right*direction,4,gameObject,damage:power,attackId:DamageRules.NewAttackId());
    }
    void Boss(float dx)
    {
        var pos=transform.position;
        bool emperor=kind==6;
        float now=Time.time;
        var clip=idle;
        switch(move){
            case Move.Rest: case Move.Stunned:
                if(move==Move.Stunned)clip=stagger;
                if(now>=until)move=Move.Approach;
                break;
            case Move.Approach:
                direction=dx>=0?1:-1;art.flipX=direction<0;
                struck=false;
                if(second && !followRush && field.TryBarrage()){
                    Rest(emperor?2.45f:Mathf.Max(3.55f,field.VolleyDelay()-.1f));break;
                }
                if(!emperor && !followRush){
                    followRush=true;
                    if(skipVolley){skipVolley=false;Rest(1.5f);break;}
                    first.Show(transform,field.sightline,20,.25f,40,1.5f,direction<0);move=Move.Volley;until=now+1.5f;break;
                }
                followRush=false;
                move=Move.Windup;until=now+(emperor?1.2f:.65f);
                break;
            case Move.Volley:
                first.Tick();clip=second?command:hit;
                if(now>=until){
                    Vector3 target = field.hero.transform.position;
                    if(first.ContainsX(target.x) && target.y < 2.5f && !field.Covered() && !field.hero.IsHiddenBySmoke)
                        Strike(secondary);
                    first.Clear();
                    Rest(1.2f);
                }
                break;
            case Move.Windup:
                clip=emperor?hit:charge;
                if(now>=until){move=Move.Rush;until=now+.68f;}
                break;
            case Move.Rush:
                clip=charge;
                pos.x=Mathf.Clamp(pos.x+direction*Time.deltaTime*23,2,38);
                transform.position=pos;
                if(Mathf.Abs(dx)<2.6f && field.hero.transform.position.y<2.8f)Strike(second?heavy:damage);
                if(now>=until || pos.x<=2 || pos.x>=38 || struck){
                    if(emperor){move=Move.Thrust;until=now+.55f;struck=false;}
                    else Rest(1.8f);
                }
                break;
            case Move.Thrust:
                clip=hit;
                if(now>=until){
                    if(dx*direction>=0 && Mathf.Abs(dx)<4 && field.hero.transform.position.y<3)Strike(secondary);
                    Rest(1.25f);
                }
                break;
        }
        if(clip==null || clip.Length==0)clip=idle;
        art.sprite=clip[(int)(now*12)%clip.Length];
    }
    public int CurrentHp {get;private set;}
    public int MaxHp {get;private set;}
    public bool IsAlive => CurrentHp>0;
    public Bounds BodyBounds => box.bounds;
    BoxCollider2D box;
    SpriteRenderer art;
    CampaignField field;
    int damage;
    float windup, next, originY, phase, targetX;
    readonly AttackCue first=new AttackCue(), extra=new AttackCue();
    public int CueCount=>(first.Visible?1:0)+(extra.Visible?1:0);
    bool pair,upper,slashNext;
    float secondX,secondTime,lastOrder,attackStart;
    void ClearCues(){first.Clear();extra.Clear();pair=false;}
    void OnDisable()=>ClearCues();
    void Grenade(AttackCue cue){
        if(cue.ContainsX(field.hero.transform.position.x) && Mathf.Abs(field.hero.transform.position.y-originY)<2.5f)
            DamageRules.ApplyHostileDamage(field.hero,Vector2.up,3,gameObject,damage:damage,attackId:DamageRules.NewAttackId());
    }
    void Soldier(float dx){
        float now=Time.time;
        var hero=field.hero;
        bool grenade=kind==3||kind==4, officer=kind>=4;
        bool ranged=kind!=1;
        var clip=idle;
        if(ranged && hero.IsHiddenBySmoke){Cancel(.5f);return;}
        if(move==Move.Stunned && now<next){
            if(officer)clip=stagger;
        }else if(move==Move.Thrust){
            clip=charge;
            if(now>=until){
                if(dx*direction>=0 && Mathf.Abs(dx)<3.5f && Mathf.Abs(hero.transform.position.y-originY)<2.7f)Strike(damage);
                move=Move.Rest;next=Mathf.Max(next,now+.8f);
            }
        }else if(shooting){
            clip=hit;
            if(pair && !extra.Visible && now>=secondTime-1.4f)
                extra.Show(transform,field.warning,secondX,originY+.25f,4,1.4f,false,9);
            first.Tick();extra.Tick();
            if(now>=windup){
                if(!grenade && ranged)CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);
                if(grenade)Grenade(first);
                else if(kind==5){
                    float y=hero.transform.position.y;
                    if(first.ContainsX(hero.transform.position.x) &&
                        (upper?y>=2.5f && y<5:y<2.5f) && !field.Covered())Strike(damage);
                }
                else if((ranged && first.ContainsX(hero.transform.position.x) &&
                    Mathf.Abs(hero.transform.position.y-originY)<2.5f && !field.Covered()) ||
                    (!ranged && dx*direction>=0 && Mathf.Abs(dx)<4 && Mathf.Abs(hero.transform.position.y-originY)<3))
                    Strike(damage);
                first.Clear();
                windup=float.PositiveInfinity;
                if(!pair)shooting=false;
            }
            if(pair && now>=secondTime){Grenade(extra);extra.Clear();pair=shooting=false;}
            if(!shooting){
                next=kind==5?lastOrder+6:now+(kind==4?2:ranged?4.5f:1.25f);
                slashNext=officer;
                until=now+(kind==4?2:1);
            }
        }else if(officer && slashNext && now>=until && Mathf.Abs(dx)<3 && (kind==4 || next-now>1.5f)){
            move=Move.Thrust;attackStart=now;struck=slashNext=false;direction=Mathf.Sign(dx);until=now+.6f;
        }else if(!(field.SafeStart && wave==0) && Mathf.Abs(dx)>(ranged?15:2.3f) && kind!=5 && (!officer || now>=next)){
            clip=walk;transform.position+=Vector3.right*(Mathf.Sign(dx)*Time.deltaTime*3.5f);
        }else if(now>=next && (kind!=5 || Mathf.Abs(dx)<=23)){
            move=Move.Windup;shooting=true;struck=slashNext=false;direction=Mathf.Sign(dx);
            attackStart=now;windup=now+(grenade?1.4f:ranged?1.5f:.55f);
            targetX=hero.transform.position.x;
            if(grenade){
                first.Show(transform,field.warning,targetX,originY+.25f,4,1.4f);
                if(kind==4 && CurrentHp*2<=MaxHp){
                    pair=true;secondTime=windup+.55f;
                    // Cluster toward the officer, leaving the opposite escape route clear.
                    secondX=targetX+(targetX<228?5:targetX>252?-5:-direction*5);
                }
            }else if(kind==5){
                lastOrder=now;upper=CurrentHp*2<=MaxHp && !upper;
                first.Show(transform,field.sightline,248,upper?3.25f:.25f,36,1.5f,dx<0);
            }else if(ranged){
                first.Show(transform,field.sightline,transform.position.x+direction*8,originY+.25f,16,1.5f,dx<0);
            }
        }
        art.flipX=(shooting || move==Move.Thrust)?direction<0:dx<0;
        art.sprite=clip[(int)(((shooting || move==Move.Thrust)?now-attackStart:now)*10)%clip.Length];
    }
    Vector3 spawn;
    bool shooting;
    public void Setup(CampaignField owner,int hp,int power,float threshold)
    {
        field=owner; MaxHp=CurrentHp=hp;damage=power;phase=threshold;
        art=GetComponent<SpriteRenderer>();box=GetComponent<BoxCollider2D>();
        spawn=transform.position;originY=spawn.y;
        gameObject.SetActive(false);
    }
    public DamageResult ApplyDamage(in DamagePayload p)
    {
        if(!IsAlive || !gameObject.activeInHierarchy || !p.IsPlayerAttack || p.Amount<=0)return default;
        if(kind==6 && move==Move.Windup && (field.hero.transform.position.x-transform.position.x)*direction>0){
            if(!p.GuardBreak)return new DamageResult(false,true,false,false,false,0);
            Cancel(1.2f);
        }
        int amount=Mathf.Min(CurrentHp,kind>=6?p.AgainstBoss(MaxHp):p.Amount);
        CurrentHp-=amount;
        if(!IsAlive){ClearCues();box.enabled=false;art.sprite=death[death.Length-1];field.Defeated(this);}
        else if(kind>=6 && !second && CurrentHp<=MaxHp*phase){
            ClearCues();second=true;followRush=false;field.PhaseTwo();Rest(.1f);
        }
        return new DamageResult(true,false,false,false,!IsAlive,amount);
    }
    public void Cancel(float delay){ClearCues();shooting=slashNext=false;move=Move.Stunned;until=next=Time.time+delay;art.sprite=idle[0];}
    public void Restart(){upper=false;second=followRush=skipVolley=struck=false;transform.position=spawn;CurrentHp=MaxHp;box.enabled=true;Cancel(1);}
    void Update()
    {
        if(!IsAlive || Time.timeScale<=0)return;
        if(!field.hero.IsAlive){ClearCues();return;}
        if(!shooting && !field.NearWave(this))return;
        var hero=field.hero;
        if(field.SafeStart && shooting && Time.time>=windup){CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);first.Clear();shooting=false;next=Time.time+4.5f;return;}
        float dx=hero.transform.position.x-transform.position.x;
        if(kind>=6){
            if(move==Move.Rest || move==Move.Stunned || move==Move.Approach)art.flipX=dx<0;
            Boss(dx);return;
        }
        Soldier(dx);
    }
 }
}

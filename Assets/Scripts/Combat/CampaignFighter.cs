using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;

namespace EpochOfWar.Combat
{
 [System.Serializable]
 public sealed class CampaignEffects
 {
    public Sprite[] tracer, muzzle, single, dual, ring, grenade, wood, stone;
    public Sprite crater;
    public Material unlit;
    [System.NonSerialized] readonly Dictionary<MonoBehaviour, List<GameObject>> activeViews = new();

    internal static void Pose(SpriteRenderer view, Sprite[] frames, float progress)
    {
        if (view && frames is { Length: > 0 })
            view.sprite = frames[Mathf.Clamp((int)(progress * frames.Length), 0, frames.Length - 1)];
    }

    internal void Fire(MonoBehaviour owner, Vector3 from, Vector3 to)
    {
        Play(owner, muzzle, from, .25f, left: to.x < from.x);
        Play(owner, tracer, from, .2f, to, left: to.x < from.x);
    }

    internal void Impact(MonoBehaviour owner, Vector3 point)
    {
        Play(owner, stone, point + Vector3.up * .6f, .45f);
        if (crater) Play(owner, new[] { crater }, point, 6, order: 1);
    }

    internal void Play(MonoBehaviour owner, Sprite[] frames, Vector3 start, float duration,
        Vector3? end = null, bool left = false, int order = 10, System.Func<bool> cancelled = null)
    {
        if (!Application.isPlaying || !owner || !owner.isActiveAndEnabled || frames == null || frames.Length == 0) return;
        owner.StartCoroutine(Animate(owner, owner.transform, frames, start, duration, end, left, order, cancelled));
    }

    internal void Clear(MonoBehaviour owner)
    {
        if (!owner || !activeViews.TryGetValue(owner, out var list)) return;
        activeViews.Remove(owner);
        if (list == null) return;
        foreach (var view in list)
        {
            if (!view) continue;
            if (Application.isPlaying) Object.Destroy(view);
            else Object.DestroyImmediate(view);
        }
        list.Clear();
    }

    internal void ClearAll()
    {
        foreach (var list in activeViews.Values)
        {
            if (list == null) continue;
            foreach (var view in list)
            {
                if (!view) continue;
                if (Application.isPlaying) Object.Destroy(view);
                else Object.DestroyImmediate(view);
            }
            list.Clear();
        }
        activeViews.Clear();
    }

    System.Collections.IEnumerator Animate(MonoBehaviour owner, Transform parent, Sprite[] frames, Vector3 start, float duration,
        Vector3? end, bool left, int order, System.Func<bool> cancelled)
    {
        var view = new GameObject(frames[0].name).AddComponent<SpriteRenderer>();
        view.transform.SetParent(parent, false);
        view.sortingLayerName = "Play";
        view.sortingOrder = order;
        view.flipX = left;
        if (unlit) view.sharedMaterial = unlit;
        bool arc = frames == grenade;
        if (arc) view.transform.localScale = new Vector3(.42f, .42f, 1);
        if (frames == tracer && end.HasValue)
        {
            Vector3 delta = end.Value - start;
            view.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }
        if (owner)
        {
            if (!activeViews.TryGetValue(owner, out var list) || list == null)
            {
                list = new List<GameObject>();
                activeViews[owner] = list;
            }
            list.Add(view.gameObject);
        }
        for (float age = 0; age < duration && cancelled?.Invoke() != true; age += Time.deltaTime)
        {
            if (!view) yield break;
            float t = age / duration;
            Pose(view, frames, t);
            if (frames == tracer && frames.Length == 1) t = Mathf.Floor(t * 8) / 7;
            var point = Vector3.Lerp(start, end ?? start, t);
            if (arc) point.y += 14 * t * (1 - t);
            view.transform.position = point;
            yield return null;
        }
        if (owner && activeViews.TryGetValue(owner, out var tracked) && tracked != null)
            tracked.Remove(view ? view.gameObject : null);
        if (view) Object.Destroy(view.gameObject);
    }
 }

 [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
 public sealed class CampaignFighter : MonoBehaviour, INavalVolleyTarget
 {
    public int kind, wave;
    public Sprite[] idle,walk,hurt,hit,death,charge,command,stagger;
    MaterialPropertyBlock flash;
    Transform hpRoot, hpFill;
    float stunStart, flashUntil, hurtStart = float.NegativeInfinity;
    int cueVersion;

    void Flash(bool on)
    {
        flash ??= new MaterialPropertyBlock();
        art.GetPropertyBlock(flash);
        flash.SetColor("_HitFlashColor", Color.white);
        flash.SetFloat("_HitFlash", on ? 1 : 0);
        art.SetPropertyBlock(flash);
        flashUntil = on ? Time.time + .08f : 0;
    }

    void RefreshBar()
    {
        if (kind >= 4 || !IsAlive || CurrentHp >= MaxHp)
        {
            if (hpRoot) hpRoot.gameObject.SetActive(false);
            return;
        }
        if (!hpRoot)
        {
            hpRoot = new GameObject("Enemy Mini HP").transform;
            hpRoot.SetParent(transform, false);
            hpRoot.localPosition = Vector3.up * (box.offset.y + box.size.y / 2 + .35f);
            Transform Strip(string label, Color color, int order)
            {
                var r = new GameObject(label).AddComponent<SpriteRenderer>();
                r.transform.SetParent(hpRoot, false);
                r.sprite = CombatFeedbackDirector.Pixel;
                r.sortingLayerName = "PlayFront";
                r.sortingOrder = order;
                r.color = color;
                return r.transform;
            }
            Strip("Frame", new Color32(33,21,24,255), 28).localScale = new Vector3(22,4,1);
            hpFill = Strip("Fill", new Color32(216,61,49,255), 29);
        }
        hpRoot.gameObject.SetActive(true);
        int width = Mathf.CeilToInt(20f * CurrentHp / MaxHp);
        hpFill.localScale = new Vector3(width,2,1);
        hpFill.localPosition = Vector3.right * ((width - 20) / 32f);
    }

    enum Move { Approach, Windup, Thrust, Volley, Rush, Stunned, Rest, Death }
    Move move;
    float until, direction;
    int secondary, heavy;
    bool second, skipVolley, struck, followRush;
    public bool SecondPhase=>kind == 4 || kind == 5 ? IsAlive && CurrentHp * 2 <= MaxHp : second;
    public string ActionName=>move.ToString();
    public void CutFlag(){
        skipVolley=true;
        if(move==Move.Volley){ClearCues();skipVolley=false;Rest(2);}
    }
    public void Configure(BossData boss){secondary=boss.SecondaryDamage;heavy=boss.HeavyDamage;}
    void Rest(float seconds){move=Move.Rest;until=Time.time+seconds;}
    void Strike(int power){
        if(struck || field.SafeStart || !IsAlive)return;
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
    int damage, poise, maxPoise, goldReward;
    Rigidbody2D body;
    EnemyCombatRules rules;
    float speed, desiredSpeed, recoilUntil, deathAge;
    public int DeathFrame { get; private set; }
    const int TerrainMask = (1 << 10) | (1 << 11);

    internal static Rigidbody2D ConfigureBody(BoxCollider2D collider)
    {
        collider.gameObject.layer = 9;
        collider.isTrigger = false;
        if (!collider.TryGetComponent(out Rigidbody2D rb))
            rb = collider.gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 3.2f;
        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        return rb;
    }

    internal static bool Settle(Rigidbody2D rb, BoxCollider2D collider)
    {
        if (rb.bodyType == RigidbodyType2D.Kinematic) return true;
        if (Mathf.Abs(rb.velocity.y) > .08f || !collider.IsTouchingLayers(TerrainMask)) return false;
        var bounds = collider.bounds;
        if (!Physics2D.Raycast(bounds.center, Vector2.down, bounds.extents.y + .12f, TerrainMask)) return false;
        rb.velocity = Vector2.zero;
        rb.bodyType = RigidbodyType2D.Kinematic;
        collider.enabled = false;
        return true;
    }

    internal void ConfigureSoldier(EnemyData data, EnemyCombatRules combat, float defaultSpeed)
    {
        rules = combat;
        maxPoise = poise = data.poise;
        speed = data.moveSpeedPx > 0 ? data.moveSpeedPx / 16f : defaultSpeed;
    }

    bool HasFloorAhead(float vx)
    {
        var bounds = box.bounds;
        float step = Mathf.Abs(vx) * Time.fixedDeltaTime + .0625f;
        var probe = new Vector2(bounds.center.x + Mathf.Sign(vx) * (bounds.extents.x + step),
            bounds.min.y + .125f);
        return Physics2D.Raycast(probe, Vector2.down, .3f, TerrainMask).collider;
    }

    void FixedUpdate()
    {
        if (!body || !IsAlive || kind >= 6) return;
        float vx = Time.time < recoilUntil ? body.velocity.x : desiredSpeed;
        if (!field || !field.hero || !field.hero.IsAlive || (vx != 0 && !HasFloorAhead(vx))) vx = 0;
        body.velocity = new Vector2(vx, body.velocity.y);
    }
    float windup, next, originY, phase, targetX;
    readonly AttackCue first=new AttackCue(), extra=new AttackCue();
    public int CueCount=>(first.Visible?1:0)+(extra.Visible?1:0);
    bool pair,upper,slashNext;
    float secondX,secondTime,lastOrder,attackStart;
    void ClearCues(){cueVersion++;first.Clear();extra.Clear();pair=false;}
    void OnDisable()
    {
        ClearCues();
        if (field && field.effects != null) field.effects.Clear(this);
    }
    void Throw(float x)
    {
        int version = cueVersion;
        field.effects.Play(this, field.effects.grenade, transform.position + Vector3.up * 2, 1.4f,
            new Vector3(x, originY, 0), cancelled: () => version != cueVersion);
    }
    void Grenade(AttackCue cue){
        field.effects.Impact(this, new Vector3(cue == first ? targetX : secondX, originY, 0));
        if(!field.SafeStart && cue.ContainsX(field.hero.transform.position.x) && Mathf.Abs(field.hero.transform.position.y-originY)<2.5f)
            DamageRules.ApplyHostileDamage(field.hero,Vector2.up,3,gameObject,damage:damage,attackId:DamageRules.NewAttackId());
    }
    void Soldier(float dx){
        float now=Time.time;
        var hero=field.hero;
        bool grenade=kind==3||kind==4, officer=kind>=4;
        bool ranged=kind!=1;
        var clip=idle;
        if(ranged && hero.IsHiddenBySmoke && (shooting || move != Move.Stunned)) Cancel(.5f);
        if(move==Move.Stunned && now<next){
            if(officer)clip=stagger;
        }else if(move==Move.Thrust){
            if(now>=until){
                if(dx*direction>=0 && Mathf.Abs(dx)<3.5f && Mathf.Abs(hero.transform.position.y-originY)<2.7f)Strike(damage);
                move=Move.Rest;next=Mathf.Max(next,now+.8f);
            }
        }else if(shooting){
            if(pair && !extra.Visible && now>=secondTime-1.4f)
            {
                extra.Show(transform,field.warning,secondX,originY+.25f,4,1.4f,false,9);
                Throw(secondX);
            }
            first.Tick();extra.Tick();
            if(now>=windup){
                if(!grenade && ranged)
                {
                    CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);
                    FireVolley();
                }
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
            desiredSpeed = Mathf.Sign(dx) * speed;
            if (HasFloorAhead(desiredSpeed)) clip = walk;
        }else if(now>=next && (kind!=5 || Mathf.Abs(dx)<=23)){
            move=Move.Windup;shooting=true;struck=slashNext=false;direction=Mathf.Sign(dx);
            attackStart=now;windup=now+(grenade?1.4f:ranged?1.5f:.55f);
            targetX=hero.transform.position.x;
            if(kind == 2 || kind == 5)
            {
                int version = cueVersion;
                field.effects.Play(this, SecondPhase ? field.effects.dual : field.effects.single,
                    transform.position + Vector3.up * 4, windup - now, cancelled: () => version != cueVersion);
            }
            if(grenade){
                Throw(targetX);
                first.Show(transform,field.warning,targetX,originY+.25f,4,1.4f);
                if(kind==4 && SecondPhase){
                    pair=true;secondTime=windup+.55f;
                    // Cluster toward the officer, leaving the opposite escape route clear.
                    secondX=targetX+(targetX<228?5:targetX>252?-5:-direction*5);
                }
            }else if(kind==5){
                lastOrder=now;upper=SecondPhase && !upper;
                first.Show(transform,field.sightline,248,upper?3.25f:.25f,36,1.5f,dx<0);
            }else if(ranged){
                first.Show(transform,field.sightline,transform.position.x+direction*8,originY+.25f,16,1.5f,dx<0);
            }
        }
        art.flipX=(shooting || move==Move.Thrust)?direction<0:dx<0;
        if (now - hurtStart < .32f && hurt is { Length: > 0 })
            CampaignEffects.Pose(art, hurt, (now - hurtStart) / .32f);
        else if (shooting || move == Move.Thrust)
            CampaignEffects.Pose(art, move == Move.Thrust ? charge : command is { Length: > 0 } ? command : hit,
                (now - attackStart) / ((move == Move.Thrust ? until : pair ? secondTime : windup) - attackStart));
        else if (move == Move.Stunned && now < next && clip == stagger)
            CampaignEffects.Pose(art, stagger, Mathf.InverseLerp(stunStart, next, now));
        else if (clip is { Length: > 0 })
            art.sprite = clip[(int)(now * 12) % clip.Length];
    }

    void FireVolley()
    {
        float y = kind == 5 && upper ? 4.3f : originY + 1.35f;
        var origin = new Vector3(transform.position.x + direction * 1.5f, y, 0);
        field.effects.Fire(this, origin, new Vector3(kind == 5 ? (direction < 0 ? 230 : 266) :
            transform.position.x + direction * 16, y, 0));
    }
    Vector3 spawn;
    bool shooting;
    public void Setup(CampaignField owner,int hp,int power,float threshold)
    {
        field=owner; MaxHp=CurrentHp=hp;damage=power;phase=threshold;
        art=GetComponent<SpriteRenderer>();box=GetComponent<BoxCollider2D>();
        spawn=transform.position;originY=spawn.y;
        body = ConfigureBody(box);
        var db = GameDataLoader.LoadAll();
        if (kind >= 6)
            goldReward = db.GetBoss(CampaignField.FighterId(kind))?.goldReward ?? 0;
        else
        {
            var enemy = db.GetEnemy(CampaignField.FighterId(kind));
            goldReward = enemy != null ? enemy.goldFirstClear : 0;
            if (rules == null && enemy != null)
                ConfigureSoldier(enemy, db.Enemies.combatRules,
                    db.GetEnemy("enm_e4_elite_grenadier_officer").moveSpeedPx / 16f);
        }
        gameObject.SetActive(false);
    }
    public DamageResult ApplyDamage(in DamagePayload p)
    {
        if(!IsAlive || !isActiveAndEnabled || !p.IsPlayerAttack || p.Amount<=0)return default;
        if (field && field.SafeStart) field.Engage();
        if(kind==6 && move==Move.Windup && (field.hero.transform.position.x-transform.position.x)*direction>0){
            if(!p.GuardBreak)return new DamageResult(false,true,false,false,false,0);
            Cancel(1.2f);
        }
        int amount=Mathf.Min(CurrentHp,kind>=6?p.AgainstBoss(MaxHp):p.Amount);
        CurrentHp-=amount;
        Flash(true);
        hurtStart = Time.time;
        if (IsAlive) CampaignEffects.Pose(art, hurt, 0);
        RefreshBar();
        bool staggered = false;
        if (!IsAlive)
        {
            ClearCues();
            shooting = false;
            move = Move.Death;
            CampaignEffects.Pose(art, death, 0);
            desiredSpeed = deathAge = 0;
            DeathFrame = 0;
            body.velocity = new Vector2(0, body.velocity.y);
            if (field) field.Defeated(this);
            CombatEventBus.RaiseEnemyKilled(CampaignField.FighterId(kind), kind >= 4, goldReward);
        }
        else if (kind < 6)
        {
            poise -= Mathf.Max(0, p.PoiseDamage);
            staggered = poise <= 0 || p.GuardBreak;
            if (staggered)
            {
                poise = maxPoise;
                Cancel(Mathf.Max(rules.staggerSeconds, move == Move.Stunned ? next - Time.time : 0));
            }
            recoilUntil = Time.time + rules.hurtRecoilSeconds;
            body.velocity = new Vector2(0, body.velocity.y);
            float impulse = p.Direction.normalized.x * p.KnockbackImpulse;
            if (impulse != 0 && HasFloorAhead(impulse / body.mass))
                body.AddForce(Vector2.right * impulse, ForceMode2D.Impulse);
        }
        else if(kind>=6 && !second && CurrentHp<=MaxHp*phase){
            ClearCues();second=true;followRush=false;field.PhaseTwo();Rest(.1f);
        }
        return new DamageResult(true,false,false,staggered,!IsAlive,amount);
    }
    public void Cancel(float delay)
    {
        if (!IsAlive) return;
        desiredSpeed = 0;
        ClearCues();
        shooting = slashNext = false;
        move = Move.Stunned;
        stunStart = Time.time;
        until = next = stunStart + delay;
        CampaignEffects.Pose(art, stagger is { Length: > 0 } ? stagger : idle, 0);
    }
    public void Restart()
    {
        upper = second = followRush = skipVolley = struck = false;
        body.bodyType = RigidbodyType2D.Dynamic;
        body.velocity = Vector2.zero;
        body.position = spawn;
        box.enabled = true;
        CurrentHp = MaxHp;
        RefreshBar();
        Flash(false);
        hurtStart = float.NegativeInfinity;
        poise = maxPoise;
        recoilUntil = deathAge = 0;
        DeathFrame = 0;
        Cancel(1);
        CampaignEffects.Pose(art, idle, 0);
    }
    void AdvanceDeath(float dt)
    {
        deathAge += Mathf.Min(dt, 1f / 12);
        int count = death?.Length ?? 0;
        DeathFrame = Mathf.Clamp((int)(deathAge * 12 + .0001f), 0, Mathf.Max(0, count - 1));
        if (count > 0) art.sprite = death[DeathFrame];
        if (deathAge >= count / 12f) Settle(body, box);
    }

    void Update()
    {
        if (Time.timeScale <= 0 || !body) return;
        if (flashUntil > 0 && Time.time >= flashUntil) Flash(false);
        desiredSpeed = 0;
        if (!IsAlive)
        {
            AdvanceDeath(Time.deltaTime);
            return;
        }
        if (!field || !field.hero) return;
        originY = body.position.y;
        if(!field.hero.IsAlive){ClearCues();shooting=false;return;}
        var hero=field.hero;
        if(field.SafeStart && shooting && Time.time>=windup){CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);FireVolley();first.Clear();shooting=false;next=Time.time+4.5f;return;}
        float dx=hero.transform.position.x-transform.position.x;
        if(kind>=6){
            if(move==Move.Rest || move==Move.Stunned || move==Move.Approach)art.flipX=dx<0;
            Boss(dx);return;
        }
        Soldier(dx);
    }
 }
}

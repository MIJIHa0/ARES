using System.Linq;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Combat
{
    [DefaultExecutionOrder(20)]
    public sealed class SiegeProgress : MonoBehaviour
    {
        public bool port;
        public ShootableRopeDrawbridge[] spans;
        public SpriteRenderer ship, flag, sight;
        public Sprite[] sailing, raising, warning;
        public SpriteRenderer exitBeaconRenderer;
        public Sprite[] exitBeaconLitFrames, muzzleChargeFrames, trenchDustFrames, dropLineFrames;
        public SpriteRenderer[] dropEffects;
        public Material cueMaterial;
        public SpriteRenderer[] chargeEffects;
        float chargeStart, chargeDuration, chargeDirection;
        readonly float[] drops = { -1f, -1f };

        internal void BeginCharge(float direction, float seconds, bool visible)
        {
            chargeStart = Time.time;
            chargeDuration = visible ? seconds : 0;
            chargeDirection = direction;
        }

        static Sprite Frame(Sprite[] frames, float fraction) =>
            frames[Mathf.Clamp((int)(fraction * frames.Length), 0, frames.Length - 1)];

        void UpdateEffects()
        {
            if (chargeEffects != null)
            {
                bool show = hero.IsAlive && elite.isActiveAndEnabled && elite.IsAlive &&
                    elite.SiegeStep > 0 && Time.time - chargeStart < chargeDuration;
                for (int i = 0; i < chargeEffects.Length; i++)
                {
                    var cue = chargeEffects[i];
                    cue.enabled = show;
                    if (!show) continue;
                    cue.sprite = Frame(port ? danger : muzzleChargeFrames, (Time.time - chargeStart) / chargeDuration);
                    cue.flipX = chargeDirection < 0;
                    float dx = port ? (i - 1) * cue.sprite.bounds.size.x : chargeDirection * 2;
                    cue.transform.position = elite.transform.position + new Vector3(dx, port ? 0 : .65f);
                }
            }
            if (port || dropEffects == null) return;
            for (int i = 0; i < dropEffects.Length; i++)
            {
                if (drops[i] < 0) continue;
                float age = Time.time - drops[i];
                var cue = dropEffects[i];
                cue.enabled = age < 1.6f;
                if (!cue.enabled) { drops[i] = -1; continue; }
                cue.sprite = age < .9f ? Frame(dropLineFrames, age / .9f)
                    : Frame(trenchDustFrames, (age - .9f) / .7f);
            }
        }

        RunStateService run;
        HeroVitalsAndFervor hero;
        EnemyUnitController[] units;
        Vector3[] homes;
        EnemyUnitController elite;
        Vector3 eliteHome;
        int batch, offset;
        float crossing=-1, victory=-1;
        bool dead, hit, done, falling, eliteEngaged, warnedAboutSpans;
        Vector3 safe;
        public bool Active=>run!=null;
        public bool BreakGun(){
            if(!Active || !elite.isActiveAndEnabled || !elite.IsAlive || interrupted)return false;
            interrupted=true;elite.InterruptSiege(2f);return true;
        }
        public Sprite[] danger;
        bool interrupted;
        void Start()
        {
            var service=RunStateService.Active;
            if(gameObject.scene.name!=(port?"Era3_GoldenHorn":"Era3_TheodosianWalls") || service==null || !service.FieldActive || service.State.fieldScene!=gameObject.scene.name)return;
            run=service;
            hero=FindObjectsByType<HeroVitalsAndFervor>(FindObjectsSortMode.None)
                .First(h=>h.gameObject.scene==gameObject.scene);
            safe=hero.transform.position;
            var all=FindObjectsByType<EnemyUnitController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(a=>a.gameObject.scene==gameObject.scene).OrderBy(a=>a.transform.position.x).ToArray();
            elite=all.First(a=>a.IsElite);eliteHome=elite.transform.position;elite.siegeFrames=danger;
            if (chargeEffects != null && chargeEffects.Length > 0) elite.siegeVisuals = this;
            var normal=all.Where(a=>!a.IsElite).ToArray();
            int count=Mathf.Min(normal.Length,run.Data.Trial.rosterSizes[port?1:0]);
            units=Enumerable.Range(0,count).Select(i=>normal[Mathf.RoundToInt(i*(normal.Length-1f)/Mathf.Max(1,count-1))]).ToArray();
            homes=units.Select(a=>a.transform.position).ToArray();
            foreach(var a in all)a.gameObject.SetActive(false);
            batch=run.State.clearedMask==0?Mathf.Max(1,run.Data.Trial.waveSize):4;
            offset=Mathf.Clamp(run.State.fieldBatch,0,units.Length);
            for(int i=0;i<spans.Length;i++)if(run.FieldHas(1<<i))spans[i].RestoreLowered();
            Activate();
            CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.objective"));
        }
        public string Objective(){
            bool en=LocalizationService.IsEnglish;
            string label=port?(en?"Harbor · anchors ":"金角湾 · 解双锚 "):(en?"Walls · ropes ":"断墙 · 放桥 ");
            int left=System.Array.FindIndex(spans,b=>!b.IsLowered);
            var foe=units.FirstOrDefault(a=>a && a.isActiveAndEnabled && a.IsAlive);
            if(elite.isActiveAndEnabled && elite.IsAlive)foe=elite;
            if(run.State.fieldEliteDown)foe=null;
            if(foe && (left<0 || foe.transform.position.x<(left==0?90:228)))
                return label+(en?"Enemy ":"击败敌人 ")+Mathf.RoundToInt(foe.transform.position.x)+"m "+(hero.transform.position.x<foe.transform.position.x?"→":"←");
            if(left>=0)return label+(left==0?"87":"222")+"m · F";
            return label+(en?"Reach flag → 270m":"前往旗台 → 270m");
        }
        void Activate()
        {
            if(!run.State.fieldEliteDown && (offset>=units.Length || eliteEngaged) && !elite.isActiveAndEnabled)
                ActivateElite();
            for(int i=offset;i<Mathf.Min(offset+batch,units.Length);i++){
                var a=units[i];a.transform.position=homes[i];a.gameObject.SetActive(true);a.Initialize(a.EnemyId);
            }
        }

        private void ActivateElite()
        {
            eliteEngaged=true;
            elite.transform.position=eliteHome;
            elite.gameObject.SetActive(true);
            elite.Initialize(elite.EnemyId);
            elite.SetTarget(hero.transform);
        }
        public void Unlock(int i)
        {
            if(!Active || !run.MarkField(1<<i))return;
            if (!port) drops[i] = Time.time;
            if(port){
                CombatEventBus.RaiseToast((run.FieldHas(1)?1:0)+(run.FieldHas(2)?1:0)+" / 2");
                if(i==0 && run.MarkField(4)){crossing=Time.time;hit=false;}
            }
        }
        public void Fall()
        {
            if(hero.IsAlive && Time.timeScale>0 && !falling && !done){
                falling=true;hero.RecoverFromFall(run.Data.Trial.fallDamage,safe);
            }
        }
        void Update()
        {
            if(!Active||done||Time.timeScale<=0)return;
            UpdateEffects();
            if(!hero.IsAlive){
                dead=true;crossing=-1;ship.enabled=sight.enabled=false;
                return;
            }
            if(dead){
                dead=false;interrupted=false;
                foreach(var latch in GetComponentsInChildren<SiegeLock>(true))if(latch.counterweight)latch.ResetLock();
                foreach(var shot in FindObjectsOfType<HostileArrowProjectile>())shot.gameObject.SetActive(false);
                if(eliteEngaged && !run.State.fieldEliteDown)
                    ActivateElite();
                Activate();
            }
            var p=hero.transform.position;
            // A fast descent can cross a thin trigger between physics samples.
            if(p.y< -5f){falling=false;Fall();return;}
            if(p.y>=-.1f)falling=false;
            if(UnityEngine.InputSystem.Keyboard.current?.fKey.wasPressedThisFrame==true)
                foreach(var latch in GetComponentsInChildren<SiegeLock>())
                    if(latch.IsShootableActive && Mathf.Abs(latch.transform.position.x-p.x)<4)
                        latch.OnShotByHeroArrow(p,Vector2.right,hero.gameObject);
            if(hero.GetComponent<HeroMovementController>().IsGrounded && p.y>=0 && !(port && p.y>4 && p.x>114 && p.x<163) && spans.All(s=>Mathf.Abs(s.transform.position.x-p.x)>11))
                {safe=p+Vector3.up*.15f;falling=false;}
            // The commander guards the exit. A skipped soldier elsewhere must not hide this encounter.
            if(!eliteEngaged && !run.State.fieldEliteDown && p.x>=eliteHome.x-22f)
            {
                ActivateElite();
                CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.elite_arrived"));
            }
            for(int j=offset;j<Mathf.Min(offset+batch,units.Length);j++){
                var enemy=units[j];
                if(!enemy.IsAlive)continue;
                if(!enemy.gameObject.activeSelf || enemy.transform.position.y< -5){
                    enemy.transform.position=homes[j];enemy.gameObject.SetActive(true);
                    if(enemy.TryGetComponent<Rigidbody2D>(out var rb))rb.velocity=Vector2.zero;
                }
            }
            if(elite.isActiveAndEnabled && elite.IsAlive && elite.transform.position.y< -5f){
                elite.transform.position=eliteHome;
                if(elite.TryGetComponent<Rigidbody2D>(out var body))body.velocity=Vector2.zero;
            }
            if(offset<units.Length && units.Skip(offset).Take(batch).All(a=>!a.IsAlive)){
                offset=Mathf.Min(units.Length,offset+batch);
                run.State.fieldBatch=offset;run.Save();
                if(offset<units.Length || !eliteEngaged)
                    Activate();
            }
            if(run.State.fieldEliteDown){
                ship.enabled=sight.enabled=false;
                if(spans.Any(s=>!s.IsLowered))
                {
                    if(!warnedAboutSpans)
                    {
                        warnedAboutSpans=true;
                        CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.spans_remaining"));
                    }
                    return;
                }
                if(victory<0)
                {
                    victory=Time.time;
                    CombatEventBus.RaiseToast(LocalizationService.Get("hud.siege.reach_flag"));
                }
                if (exitBeaconRenderer && exitBeaconLitFrames?.Length > 0)
                    exitBeaconRenderer.sprite = exitBeaconLitFrames[(int)((Time.time - victory) * 12) % exitBeaconLitFrames.Length];
                flag.enabled=true;
                flag.sprite=raising[Mathf.Min(raising.Length-1,(int)((Time.time-victory)*12))];
                if(Time.time-victory>=1 && p.x>=270){
                    try
                    {
                        run.RecordBattleVictory(run.TrialStageReward(gameObject.scene.name,false),false);
                    }
                    catch(System.IO.IOException)
                    {
                        victory=Time.time;
                        CombatEventBus.RaiseToast(LocalizationService.Get("hud.toast.save_retry"));
                        return;
                    }
                    done=true;SceneManager.LoadScene("WorldMap_Main");
                }
                return;
            }
            if(!port || crossing<0)return;
            float t=Time.time-crossing;
            sight.enabled=t<1.5f;
            if(sight.enabled){sight.sprite=warning[(int)(t*10)%warning.Length];return;}
            float x=94+(t-1.5f)*9;
            ship.enabled=x<134;
            if(!ship.enabled){crossing=-1;return;}
            ship.transform.position=new Vector3(x,0);
            ship.sprite=sailing[(int)(t*12)%sailing.Length];
            if(!hit && Mathf.Abs(p.x-x)<3 && p.y<1.8f){
                hit=true;DamageRules.ApplyHostileDamage(hero,Vector2.right,3,ship.gameObject,damage:run.Data.Trial.fireline,attackId:DamageRules.NewAttackId());
            }
            foreach(var a in units)
                if(a.isActiveAndEnabled && a.IsAlive && a.transform.position.y<1.8f && Mathf.Abs(a.transform.position.x-x)<2 && burned.Add(a))
                    a.ApplyDamage(new DamagePayload(48,0,Vector2.right,0,true,0,0,ship.gameObject,false));
        }
        readonly System.Collections.Generic.HashSet<EnemyUnitController> burned=new();
    }
}

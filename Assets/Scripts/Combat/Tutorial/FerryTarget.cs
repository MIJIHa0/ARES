using UnityEngine;
using EpochOfWar.Core;

namespace EpochOfWar.Combat
{
    public class FerryTarget : MonoBehaviour, INavalVolleyTarget, IShootableTarget
    {
        public FerryDirector owner;
        public int id;
        public int MaxHp => id == 26 ? 105 : id == 24 ? 45 : 30;
        public int CurrentHp { get; private set; }
        public bool IsAlive => CurrentHp > 0 && isActiveAndEnabled;
        public Bounds BodyBounds => GetComponent<BoxCollider2D>().bounds;
        public bool IsShootableActive => IsAlive && (id==11 || Mechanism);
        bool Mechanism => id==13 || id==16 || id==27 || id==28;
        bool Soldier => id>=24 && id<=26;
        float clock, flash, aim;
        SpriteRenderer art;
        public bool Warning => clock>0 && clock<=1.5f;
        public float Aim => aim;
        public bool Recovery => clock>2 && clock<=3.5f;
        bool dodged;
        public bool Counter => Recovery && dodged;
        void Awake()
        {
            CurrentHp=MaxHp;
            art=GetComponentInChildren<SpriteRenderer>();
        }
        public bool OnShotByHeroArrow(Vector2 point,Vector2 direction,GameObject shooter)
        {
            if (shooter!=owner.hero.gameObject || !IsShootableActive) return false;
            if (owner.Shoot(id,direction)) gameObject.SetActive(false);
            return true;
        }
        public void VolleyHit(GameObject shooter)
        {
            if (id==19 && shooter==owner.hero.gameObject) owner.Volley();
        }
        public DamageResult ApplyDamage(in DamagePayload hit)
        {
            if (!IsAlive || !hit.IsPlayerAttack || Mechanism) return default;
            bool blocked=(id==9 || id==24) && owner.X<transform.position.x && !hit.GuardBreak;
            int damage=Mathf.Max(1,blocked?hit.Amount/3:hit.Amount);
            flash=.14f;
            if (Soldier) CurrentHp=Mathf.Max(0,CurrentHp-damage);
            if (CurrentHp==0) gameObject.SetActive(false);
            return new DamageResult(true,blocked,hit.GuardBreak,false,CurrentHp==0,damage);
        }
        void Update()
        {
            if (CampaignShell.Paused) return;
            flash-=Time.deltaTime;
            art.color=flash>0?Color.red:Warning?new Color(1,.58f,.25f):Color.white;
            if (id!=7 && !Soldier) return;
            float distance=Mathf.Abs(owner.X-transform.position.x);
            if (clock<=0)
            {
                if (distance>(id==25?10:4) || (Soldier && owner.X<120)) return;
                clock=3.51f;
            }
            float previous=clock;
            clock-=Time.deltaTime;
            if (previous>1.5f && clock<=1.5f)
                aim=id==25?owner.X:transform.position.x+Mathf.Sign(owner.X-transform.position.x)*1.6f;
            if (previous>0 && clock<=0)
            {
                dodged=Mathf.Abs(owner.X-aim)>(id==25?1.3f:1.8f) || owner.hero.transform.position.y>1.6f;
                if (!dodged)
                    owner.hero.ApplyDamage(new DamagePayload(id==26?18:9,0,Vector2.left,1,false,0,0,gameObject,false,DamageRules.NewAttackId()));
                clock=3.5f;
                if (distance>11) clock=0;
            }
        }
    }
}

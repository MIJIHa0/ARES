using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
    public sealed class WaterlooBossController : MonoBehaviour, IDamageable, INavalVolleyTarget, IBossEncounter
    {
        enum Move { Idle, Walk, SingleFlagOrder, DoubleFlagOrder, Windup, SaberCharge, Stagger, Death }

        public HeroVitalsAndFervor hero;
        public CampaignSwitch flag;
        public Transform[] earthworks;
        public Transform woodenCart;
        public float arenaMinX = 2f, arenaMaxX = 38f;
        public Sprite[] idle, walk, singleFlagOrder, doubleFlagOrder, saberCharge, stagger, death;
        public Sprite[] infantryVolley;
        public SpriteRenderer[] infantry;
        public Sprite flagSingle, flagDouble, cartIntact, cartCracked, cartDestroyed;
        public CampaignEffects effects = new CampaignEffects();
        SpriteRenderer art;
        int orderVersion;

        void RefreshProps()
        {
            if (flag) flag.GetComponent<SpriteRenderer>().sprite =
                flagCut ? flag.released : CurrentPhase == 2 ? flagDouble : flagSingle;
            if (woodenCart && woodenCart.TryGetComponent(out SpriteRenderer cart))
                cart.sprite = cartHits == 0 ? cartIntact : cartHits == 1 ? cartCracked : cartDestroyed;
        }

        void Pose()
        {
            bool order = move == Move.SingleFlagOrder || move == Move.DoubleFlagOrder;
            var frames = move switch
            {
                Move.Walk => walk,
                Move.SingleFlagOrder => singleFlagOrder,
                Move.DoubleFlagOrder => doubleFlagOrder,
                Move.Windup or Move.SaberCharge => saberCharge,
                Move.Stagger => stagger,
                Move.Death => death,
                _ => idle
            };
            float t = duration > 0 ? elapsed / duration : elapsed / .65f;
            if (move == Move.Idle || move == Move.Walk)
                t = Mathf.Repeat(elapsed * 12 / Mathf.Max(1, frames?.Length ?? 0), 1);
            if (move == Move.Windup) t *= .25f;
            if (move == Move.SaberCharge) t = .25f + .75f * t;
            if (move == Move.Death && frames is { Length: > 0 }) art.sprite = frames[DeathFrame];
            else CampaignEffects.Pose(art, frames, t);
            if (infantry != null)
                foreach (var line in infantry) CampaignEffects.Pose(line, infantryVolley, order ? t : 0);
        }

        void SignalOrder(bool artillery)
        {
            int version = orderVersion;
            effects.Play(this, artillery ? effects.dual : effects.single, transform.position + Vector3.up * 5,
                duration, cancelled: () => orderVersion != version);
            if (artillery)
                effects.Play(this, effects.ring, new Vector3(impactX, .25f, 0), duration,
                    cancelled: () => orderVersion != version);
        }

        void Volley()
        {
            if (infantry == null) return;
            foreach (var line in infantry)
            {
                if (!line) continue;
                var muzzle = line.transform.position + Vector3.up * 1.25f;
                effects.Fire(this, muzzle, new Vector3(muzzle.x + facing * 8, 1.25f, 0));
            }
        }
        public string BossId => "boss_e4_marshal_ney";
        public string BossNameLocalizationKey => "boss.marshal_ney";
        public bool IsActive { get; private set; }
        public bool IsAlive => CurrentHp > 0;
        public int CurrentHp { get; private set; }
        public int MaxHp => data?.maxHp ?? 0;
        public int CurrentPhase { get; private set; } = 1;
        public Bounds BodyBounds => box ? box.bounds : new Bounds(transform.position, Vector3.zero);
        public string ActionName => move.ToString();
        public bool CanCutFlag => IsActive && IsAlive && !flagCut;
        public int DeathFrame { get; private set; }

        BossData data;
        EnemyCombatRules rules;
        Rigidbody2D body;
        BoxCollider2D box;
        Move move;
        Vector2 spawn;
        float elapsed, duration, facing, impactX, walkSpeed;
        bool intro, flagCut, dashNext, hit, retry, rewarded;
        int cartHits;

        void Awake() => EnsureInitialized();

        public void EnsureInitialized()
        {
            if (data != null) return;
            var db = GameDataLoader.LoadAll();
            data = db.GetBoss(BossId);
            rules = db.Enemies.combatRules;
            walkSpeed = db.GetEnemy("enm_e4_elite_grenadier_officer").moveSpeedPx / 16f;
            CurrentHp = MaxHp;
            spawn = transform.position;
            box = GetComponent<BoxCollider2D>();
            body = CampaignFighter.ConfigureBody(box);
            art = GetComponent<SpriteRenderer>();
            facing = -1;
            art.flipX = true;
            RefreshProps();
            Pose();
        }

        public void SetIntroPlaying(bool playing)
        {
            EnsureInitialized();
            intro = playing;
            if (playing) IsActive = false;
        }

        public void PlayIntroPreBeat() => Enter(Move.Idle);
        public void PlayIntroRoar()
        {
            Enter(Move.SingleFlagOrder);
            CombatEventBus.RaiseCombatSound(CombatSound.BoulderImpact);
        }
        public void PlayIntroHoldBeat() => Enter(Move.Idle);

        public void ActivateBossFight()
        {
            EnsureInitialized();
            if (!IsAlive || IsActive) return;
            intro = false;
            IsActive = true;
            Enter(Move.Walk, rules.recoverSeconds);
        }

        void Enter(Move next, float seconds = 0)
        {
            orderVersion++;
            move = next;
            elapsed = 0;
            duration = seconds;
            hit = false;
            if (art)
            {
                art.flipX = facing < 0;
                Pose();
            }
            if (IsActive && seconds > 0 && (next == Move.SingleFlagOrder || next == Move.DoubleFlagOrder))
                SignalOrder(next == Move.DoubleFlagOrder);
            if (body) body.velocity = new Vector2(0, body.velocity.y);
        }

        public void CutFlag()
        {
            if (!CanCutFlag) return;
            flagCut = true;
            RefreshProps();
            dashNext = true;
            Enter(Move.Stagger, 2.2f);
        }

        public DamageResult ApplyDamage(in DamagePayload payload)
        {
            if (!IsActive || !IsAlive || intro || !payload.IsPlayerAttack || payload.Amount <= 0) return default;
            int amount = Mathf.Min(CurrentHp, payload.AgainstBoss(MaxHp));
            CurrentHp -= amount;
            if (!IsAlive)
            {
                IsActive = false;
                Enter(Move.Death);
                if (hero) hero.SetVictorySafeState();
            }
            else if (CurrentPhase == 1 && CurrentHp <= MaxHp * data.phase2HpThresholdPct)
            {
                CurrentPhase = 2;
                RefreshProps();
            }
            return new DamageResult(true, false, false, false, !IsAlive, amount);
        }

        void Victory()
        {
            if (rewarded || !Application.isPlaying) return;
            rewarded = true;
            var run = RunStateService.Active;
            int gold = run != null && run.LateTrial && run.State.pendingBattleStageId == gameObject.scene.name
                ? run.TrialStageReward(gameObject.scene.name, true) : data.goldReward;
            // The HUD records the kill synchronously and schedules its spoils overlay.
            var hud = FindObjectOfType<CombatHudController>();
            CombatEventBus.RaiseEnemyKilled(BossId, true, gold);
            if ((!hud || !hud.isActiveAndEnabled) && run != null &&
                run.State.pendingBattleStageId == gameObject.scene.name)
                run.RecordBattleVictory(gold, true);
        }

        void FixedUpdate()
        {
            if (!IsActive || !hero || !hero.IsAlive) return;
            float dx = hero.transform.position.x - body.position.x;
            float speed = 0;
            if (move == Move.Walk)
            {
                facing = Mathf.Sign(dx);
                art.flipX = facing < 0;
                speed = facing * (Mathf.Abs(dx) < rules.preferredMinRange ? -1 : 1) * walkSpeed;
            }
            if (move == Move.SaberCharge)
                speed = facing * rules.hostileProjectile.speed * rules.cannae.cavalryLungeSpeedMultiplier;
            float endpoint = Mathf.Clamp(body.position.x + speed * Time.fixedDeltaTime, arenaMinX, arenaMaxX);
            body.velocity = new Vector2((endpoint - body.position.x) / Time.fixedDeltaTime, body.velocity.y);
        }

        bool Covered(Vector2 target)
        {
            if (woodenCart && cartHits < 2 && Mathf.Abs(target.x - woodenCart.position.x) < 2)
            {
                cartHits++;
                RefreshProps();
                effects.Play(this, effects.wood, woodenCart.position + Vector3.up, .4f);
                CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
                return true;
            }
            if (earthworks != null)
                foreach (var wall in earthworks)
                    if (wall && Mathf.Abs(target.x - wall.position.x) < 1.6f)
                    {
                        effects.Play(this, effects.stone, wall.position + Vector3.up, .4f);
                        CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
                        return true;
                    }
            return false;
        }

        void Strike(Vector2 direction, int damage)
        {
            DamageRules.ApplyHostileDamage(hero, direction, rules.knockbackImpulse, gameObject,
                damage: damage, attackId: DamageRules.NewAttackId());
        }

        void Update() => Advance(intro ? Time.unscaledDeltaTime : Time.deltaTime);

        void Advance(float dt)
        {
            if (dt <= 0 || data == null) return;
            elapsed += IsAlive ? dt : Mathf.Min(dt, 1f / 12);
            if (!IsAlive)
            {
                int frames = death is { Length: > 0 } ? death.Length : 16;
                DeathFrame = Mathf.Min(frames - 1, (int)(elapsed * 12 + .0001f));
                Pose();
                if (elapsed >= frames / 12f && CampaignFighter.Settle(body, box)) Victory();
                return;
            }
            Pose();
            if (!IsActive || intro) return;
            if (move == Move.Stagger && elapsed >= duration) Enter(Move.Walk, rules.recoverSeconds);
            if (!hero) return;
            if (!hero.IsAlive)
            {
                if (!retry) Enter(Move.Idle);
                retry = true;
                return;
            }
            if (retry)
            {
                retry = flagCut = dashNext = false;
                CurrentPhase = 1;
                CurrentHp = MaxHp;
                cartHits = 0;
                RefreshProps();
                body.position = spawn;
                if (flag) flag.enabled = true;
                Enter(Move.Walk, rules.recoverSeconds);
            }

            Vector2 target = hero.transform.position;
            float dx = target.x - body.position.x;
            if (move == Move.SaberCharge && !hit && Mathf.Abs(dx) < rules.heavyAttackRange &&
                Mathf.Abs(target.y - body.position.y) < rules.patrolRadius)
            {
                hit = true;
                Strike(Vector2.right * facing, data.attackDamage);
            }
            if (elapsed < duration) return;
            switch (move)
            {
                case Move.Walk:
                    facing = Mathf.Sign(dx);
                    if (dashNext) Enter(Move.Windup, rules.eliteGuardSeconds);
                    else
                    {
                        impactX = target.x;
                        Enter(CurrentPhase == 1 ? Move.SingleFlagOrder : Move.DoubleFlagOrder, 1.5f);
                    }
                    break;
                case Move.SingleFlagOrder:
                case Move.DoubleFlagOrder:
                    Volley();
                    if (move == Move.DoubleFlagOrder) effects.Impact(this, new Vector3(impactX, 0, 0));
                    CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);
                    if (!hero.IsHiddenBySmoke && target.y < 2.5f && !Covered(target))
                        Strike(Vector2.right * facing, data.attackDamage);
                    if (move == Move.DoubleFlagOrder && Mathf.Abs(target.x - impactX) < 2 && target.y < 2.5f)
                        Strike(Vector2.up, data.hazardDamage);
                    dashNext = true;
                    Enter(Move.Idle, rules.rangedCooldownSeconds);
                    break;
                case Move.Windup:
                    dashNext = false;
                    Enter(Move.SaberCharge, rules.cannae.cavalryLungeSeconds * 2);
                    break;
                default:
                    Enter(Move.Walk, rules.recoverSeconds);
                    break;
            }
        }
    }
}

#nullable disable
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class StRomanusBossController : MonoBehaviour, IDamageable, INavalVolleyTarget, IBossEncounter
    {
        enum Move { Idle, Walk, Guard, Dash, Command, Stagger, Death }
        const float GuardSeconds = 1.2f;
        public float groundY, arenaMinX = 2f, arenaMaxX = 38f;
        public HeroVitalsAndFervor hero;
        public string BossId => "boss_e3_constantine_xi";
        public string BossNameLocalizationKey => "boss.constantine_xi";
        public int CurrentPhase { get; private set; } = 1;
        public int MaxHp => data?.maxHp ?? 0;
        public int CurrentHp { get; private set; }
        public bool IsAlive => CurrentHp > 0;
        public bool IsActive { get; private set; }
        public bool IsGuarding => move == Move.Guard;
        public bool IsStaggered => move == Move.Stagger;
        public int DeathFrame { get; private set; }
        public Bounds BodyBounds => box.bounds;

        public Sprite[] idleFrames, walkFrames, shieldThrustFrames, rockfallCommandFrames, staggerFrames, deathFrames;
        public Sprite[] fallingRockFrames, rockShadowFrames, dustFrames;
        public SpriteRenderer cityGateRenderer, rock, shadow, dust;
        public Sprite cityGateCrackedSprite;
        public ParticleSystem gateEmbers;
        SpriteRenderer view;
        float dustAge = -1f, debrisAge = -1f;

        BossData data;
        EnemyCombatRules rules;
        Rigidbody2D body;
        BoxCollider2D box;
        Collider2D heroBox;
        Move move;
        float age, duration, facing = -1f, walkSpeed, targetX;
        bool intro, struck, commandNext;

        void Awake() => EnsureInitialized();

        public void EnsureInitialized()
        {
            if (data != null) return;
            var database = GameDataLoader.LoadAll();
            data = database.GetBoss(BossId);
            rules = database.Enemies.combatRules;
            // Reuse the era's shield commander movement profile at 16 pixels per unit.
            walkSpeed = database.GetEnemy("enm_e3_elite_admiral_corsair").moveSpeedPx / 16f;
            CurrentHp = MaxHp;
            view = GetComponent<SpriteRenderer>();
            body = GetComponent<Rigidbody2D>();
            box = GetComponent<BoxCollider2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.constraints = RigidbodyConstraints2D.FreezeRotation | RigidbodyConstraints2D.FreezePositionY;
            body.position = Grounded(body.position.x);
            Enter(Move.Idle);
        }

        Vector2 Grounded(float x) => new Vector2(Mathf.Clamp(x, arenaMinX, arenaMaxX), groundY);

        void FixedUpdate()
        {
            float speed = move == Move.Walk ? walkSpeed :
                move == Move.Dash ? rules.preferredMinRange / rules.windupSeconds : 0f;
            if (!IsActive || intro || !hero || !hero.IsAlive) speed = 0f;
            body.MovePosition(Grounded(body.position.x + facing * speed * Time.fixedDeltaTime));
        }

        public void SetIntroPlaying(bool playing)
        {
            EnsureInitialized();
            intro = playing;
            if (playing) IsActive = false;
        }

        public void PlayIntroPreBeat() => Enter(Move.Idle);
        public void PlayIntroRoar() => Enter(Move.Command);
        public void PlayIntroHoldBeat() => Enter(Move.Idle);

        public void ActivateBossFight()
        {
            EnsureInitialized();
            if (!IsAlive || IsActive) return;
            if (!hero) hero = FindObjectOfType<HeroVitalsAndFervor>();
            if (hero) heroBox = hero.GetComponent<Collider2D>();
            intro = false;
            IsActive = true;
            Enter(Move.Idle, rules.recoverSeconds);
        }

        void Enter(Move next, float seconds = 0f)
        {
            move = next;
            duration = seconds;
            age = 0f;
            struck = false;
            DrawPose();
        }

        static void Pose(SpriteRenderer renderer, Sprite[] frames, float progress)
        {
            if (!renderer || frames == null || frames.Length == 0) return;
            renderer.sprite = frames[Mathf.Clamp((int)(progress * frames.Length), 0, frames.Length - 1)];
        }

        void DrawPose()
        {
            float t = duration > 0 ? Mathf.Clamp01(age / duration) : Mathf.Clamp01(age);
            if (view) view.flipX = facing < 0;
            switch (move)
            {
                case Move.Idle: Pose(view, idleFrames, Mathf.Repeat(age, 1)); break;
                case Move.Walk: Pose(view, walkFrames, Mathf.Repeat(age, 1)); break;
                // Wind up and strike are contiguous portions of the same sheet.
                case Move.Guard: Pose(view, shieldThrustFrames, t * .625f); break;
                case Move.Dash: Pose(view, shieldThrustFrames, .625f + t * .375f); break;
                case Move.Command: Pose(view, rockfallCommandFrames, t); break;
                case Move.Stagger: Pose(view, staggerFrames, t); break;
                case Move.Death: Pose(view, deathFrames, DeathFrame / 16f); break;
            }

            bool casting = move == Move.Command && IsActive && !intro;
            if (shadow) shadow.enabled = casting;
            if (rock) rock.enabled = debrisAge >= 0 || (casting && t >= .5f);
            if (!casting) return;
            var impact = new Vector3(targetX, groundY);
            if (shadow)
            {
                shadow.transform.position = impact;
                Pose(shadow, rockShadowFrames, t * 2);
            }
            if (rock && rock.enabled)
            {
                float fall = t * 2 - 1;
                // The final four cells are debris, played separately after damage lands.
                rock.transform.position = impact + Vector3.up * (9f * (1 - fall * fall));
                Pose(rock, fallingRockFrames, Mathf.Min(7, (int)(fall * 8)) / 12f);
            }
        }

        void Burst(Vector3 point)
        {
            if (!dust) return;
            dustAge = 0;
            dust.transform.position = point;
            dust.enabled = true;
            Pose(dust, dustFrames, 0);
        }

        void Update() => Advance(intro || move == Move.Death ? Time.unscaledDeltaTime : Time.deltaTime);

        void Advance(float dt)
        {
            if (dt <= 0f) return;
            if (rock && debrisAge >= 0)
            {
                debrisAge += dt;
                Pose(rock, fallingRockFrames, 8f / 12f + debrisAge);
                if (debrisAge >= 4f / 12f) { rock.enabled = false; debrisAge = -1; }
            }
            if (dust && dustAge >= 0)
            {
                dustAge += dt;
                Pose(dust, dustFrames, dustAge * 1.5f);
                if (dustAge >= 8f / 12f) { dust.enabled = false; dustAge = -1; }
            }
            if (move == Move.Death)
            {
                age += Mathf.Min(dt, 1f / 12f);
                DeathFrame = Mathf.Min(15, (int)(age * 12f + .0001f));
                DrawPose();
                return;
            }
            age += dt;
            DrawPose();
            if (intro || !IsActive || !hero || !hero.IsAlive) return;
            switch (move)
            {
                case Move.Idle:
                case Move.Walk:
                    if (age < duration) return;
                    float dx = hero.transform.position.x - body.position.x;
                    facing = dx < 0f ? -1f : 1f;
                    if (view) view.flipX = facing < 0;
                    if (commandNext)
                    {
                        commandNext = false;
                        targetX = Mathf.Clamp(hero.transform.position.x, arenaMinX, arenaMaxX);
                        Enter(Move.Command, GuardSeconds + rules.recoverSeconds);
                    }
                    else if (Mathf.Abs(dx) <= rules.preferredMinRange)
                        Enter(Move.Guard, GuardSeconds);
                    else if (move != Move.Walk)
                        Enter(Move.Walk);
                    break;
                case Move.Guard:
                    if (age >= duration) Enter(Move.Dash, rules.windupSeconds);
                    break;
                case Move.Dash:
                    Hit(body.position.x + facing * rules.attackRange, rules.heavyAttackRange,
                        Vector2.right * facing, data.attackDamage);
                    if (age >= duration)
                    {
                        commandNext = CurrentPhase == 2;
                        Recover();
                    }
                    break;
                case Move.Command:
                    if (age >= duration)
                    {
                        if (rock)
                        {
                            debrisAge = 0;
                            rock.transform.position = new Vector3(targetX, groundY);
                            Pose(rock, fallingRockFrames, 8f / 12f);
                        }
                        Burst(new Vector3(targetX, groundY));
                        WaterShockwaveBus.RaiseHeavyImpact(.42f, Vector2.down);
                        Hit(targetX, rules.heavyAttackRange, Vector2.down, data.hazardDamage);
                        Recover();
                    }
                    break;
                case Move.Stagger:
                    if (age >= duration) Recover();
                    break;
            }
        }

        void Recover() => Enter(Move.Idle, CurrentPhase == 2 ? rules.guardRecoilSeconds : rules.recoverSeconds);

        void Hit(float x, float radius, Vector2 direction, int damage)
        {
            if (struck || !heroBox) return;
            var area = new Bounds(new Vector3(x, groundY + box.size.y * .5f, 0f),
                new Vector3(radius * 2f, box.size.y, 2f));
            if (!area.Intersects(heroBox.bounds)) return;
            struck = true;
            DamageRules.ApplyHostileDamage(hero, direction, rules.knockbackImpulse, gameObject,
                damage: damage, attackId: DamageRules.NewAttackId());
        }

        public void TriggerCounterweightStagger(float seconds)
        {
            if (!IsActive || intro || !IsAlive || seconds <= 0f) return;
            Enter(Move.Stagger, seconds);
            ApplyDamage(new DamagePayload(data.hazardDamage, 0, Vector2.down, 0f,
                false, 0, 0, gameObject, true, DamageRules.NewAttackId()));
        }

        public DamageResult ApplyDamage(in DamagePayload payload)
        {
            if (!IsActive || intro || !IsAlive || !payload.IsPlayerAttack) return default;
            int damage = Mathf.Min(CurrentHp, payload.AgainstBoss(MaxHp));
            if (damage <= 0) return default;
            float side = payload.Source ? payload.Source.transform.position.x - body.position.x : 0f;
            if (Mathf.Approximately(side, 0f)) side = -payload.Direction.x;
            bool frontal = IsGuarding && side * facing >= 0f;
            if (frontal && !payload.GuardBreak)
                return new DamageResult(false, true, false, false, false, 0);

            CurrentHp -= damage;
            if (!IsAlive)
            {
                IsActive = false;
                box.enabled = false;
                body.velocity = Vector2.zero;
                Enter(Move.Death);
                if (hero) hero.SetVictorySafeState();
                // CombatHudController owns both spoils and RecordBattleVictory.
                CombatEventBus.RaiseEnemyKilled(BossId, true, data.goldReward);
            }
            else
            {
                if (CurrentPhase == 1 && CurrentHp <= MaxHp * data.phase2HpThresholdPct)
                {
                    CurrentPhase = 2;
                    if (cityGateRenderer && cityGateCrackedSprite)
                    {
                        cityGateRenderer.sprite = cityGateCrackedSprite;
                        Burst(cityGateRenderer.transform.position);
                    }
                    if (gateEmbers && Application.isPlaying) gateEmbers.Emit(80);
                    WaterShockwaveBus.RaiseHeavyImpact(.75f, Vector2.down);
                    commandNext = true;
                }
                if (payload.GuardBreak && !IsStaggered) Enter(Move.Stagger, GuardSeconds);
            }
            return new DamageResult(true, false, frontal, IsStaggered, !IsAlive, damage);
        }
    }
}

#nullable disable
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class StRomanusBossController : MonoBehaviour, IDamageable, INavalVolleyTarget, IBossEncounter
    {
        enum Move { Idle, Walk, Guard, Windup, Dash, Command, Stagger, Death }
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
        public Sprite[] guardFrames, guardAuraFrames, guardSparkFrames, commandBeamFrames, staggerStarsFrames;
        public SpriteRenderer guardAura, guardSpark, commandBeam, staggerStars, thrustGlint, thrustTrail;
        float sparkAge = -1f;
        public Sprite[] fallingRockFrames, rockShadowFrames, dustFrames;
        public SpriteRenderer cityGateRenderer, rock, shadow, dust;
        public Sprite cityGateCrackedSprite;
        public ParticleSystem gateEmbers;
        public UnityEngine.Rendering.Universal.Light2D[] distantGuns;
        SpriteRenderer view;
        float dustAge = -1f, debrisAge = -1f;
        float spawnX;
        Sprite cityGateIntactSprite;
        MaterialPropertyBlock flash;
        float flashUntil;
        bool capturedSpawn, subscribed;
        const float RockHitHeight = 2.2f;
        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        static readonly int HitFlashColorId = Shader.PropertyToID("_HitFlashColor");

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
            EnsureSubscribed();
            if (!capturedSpawn) { spawnX = transform.position.x; capturedSpawn = true; }
            if (!cityGateIntactSprite && cityGateRenderer && CurrentPhase == 1)
                cityGateIntactSprite = cityGateRenderer.sprite;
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

        void OnEnable() => EnsureSubscribed();
        void OnDisable() => Unsubscribe();
        void OnDestroy() => Unsubscribe();

        void EnsureSubscribed()
        {
            if (subscribed) return;
            subscribed = true;
            CombatEventBus.OnHeroRespawned += HandleHeroRespawned;
        }

        void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;
            CombatEventBus.OnHeroRespawned -= HandleHeroRespawned;
        }

        void HandleHeroRespawned(string checkpointId, Vector3 position)
        {
            if (!this) return;
            if (data == null) EnsureInitialized();
            ResetEncounter();
        }

        void ResetEncounter()
        {
            if (data == null) return;
            CurrentHp = MaxHp;
            CurrentPhase = 1;
            DeathFrame = 0;
            if (gateEmbers && Application.isPlaying) gateEmbers.Clear();
            commandNext = false;
            debrisAge = dustAge = -1f;
            if (rock) rock.enabled = false;
            if (shadow) shadow.enabled = false;
            if (dust) dust.enabled = false;
            if (cityGateRenderer && cityGateIntactSprite) cityGateRenderer.sprite = cityGateIntactSprite;
            if (body) body.position = Grounded(spawnX);
            facing = -1f;
            if (view) view.flipX = facing < 0;
            if (box) box.enabled = true;
            flashUntil = 0f;
            Flash(false);
            Enter(Move.Idle, rules != null ? rules.recoverSeconds : 0f);
            foreach (var latch in FindObjectsByType<SiegeLock>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (latch && latch.boss == this && latch.gameObject.scene == gameObject.scene)
                    latch.ResetLock();
        }

        void Flash(bool on, bool blocked = false)
        {
            if (!view) return;
            flash ??= new MaterialPropertyBlock();
            view.GetPropertyBlock(flash);
            flash.SetColor(HitFlashColorId, blocked ? new Color(.65f, .86f, 1f) : Color.white);
            flash.SetFloat(HitFlashId, on ? 1f : 0f);
            view.SetPropertyBlock(flash);
            flashUntil = on ? Time.time + .08f : 0f;
        }

        float rockRadius => rules != null ? rules.heavyAttackRange : 1.5f;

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
            if (next != Move.Guard) sparkAge = -1f;
            if (next == Move.Death)
            {
                debrisAge = dustAge = -1f;
                if (dust) dust.enabled = false;
                Flash(false);
            }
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

        void Cue(SpriteRenderer effect, Sprite[] frames, bool visible, float t, float x, float y)
        {
            if (!effect) return;
            effect.enabled = visible && frames is { Length: > 0 };
            if (!effect.enabled) return;
            effect.flipX = facing < 0;
            effect.transform.localPosition = new Vector3(facing * x, y);
            Pose(effect, frames, t);
        }

        void DrawPose()
        {
            float t = duration > 0 ? Mathf.Clamp01(age / duration) : Mathf.Clamp01(age);
            if (view) view.flipX = facing < 0;
            switch (move)
            {
                case Move.Idle: Pose(view, idleFrames, Mathf.Repeat(age, 1)); break;
                case Move.Walk: Pose(view, walkFrames, Mathf.Repeat(age, 1)); break;
                case Move.Guard: Pose(view, guardFrames, Mathf.PingPong(age, .99f)); break;
                case Move.Windup: Pose(view, shieldThrustFrames, .25f + .18f * Mathf.Min(1, t * 2)); break;
                case Move.Dash: Pose(view, shieldThrustFrames, .4375f + t * .5625f); break;
                case Move.Command: Pose(view, rockfallCommandFrames, t); break;
                case Move.Stagger: Pose(view, staggerFrames, t); break;
                case Move.Death: Pose(view, deathFrames, DeathFrame / 16f); break;
            }

            Cue(guardAura, guardAuraFrames, IsGuarding, Mathf.Repeat(age * 1.5f, 1), 1.15f, 0);
            Cue(guardSpark, guardSparkFrames, IsGuarding && sparkAge >= 0 && sparkAge < .24f,
                sparkAge / .24f, 1.65f, 1.9f);
            Cue(commandBeam, commandBeamFrames, move == Move.Command, Mathf.Repeat(age * 1.5f, 1), 0, 0);
            Cue(staggerStars, staggerStarsFrames, IsStaggered, Mathf.Repeat(age * 2, 1), 0, 4.1f);
            Cue(thrustGlint, guardSparkFrames, move == Move.Windup || move == Move.Dash, t,
                move == Move.Dash ? 2.7f : 1.8f, 2.25f);
            if (thrustGlint) thrustGlint.color = Color.Lerp(new Color(1,.12f,.08f), new Color(1,.78f,.25f),
                move == Move.Dash ? 1 : t);
            Cue(thrustTrail, shieldThrustFrames, move == Move.Dash, .4375f + t * .375f, -1.5f * t, 0);
            if (thrustTrail) thrustTrail.color = new Color(1,.24f,.08f,.55f * (1 - t));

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
                if (fallingRockFrames != null && fallingRockFrames.Length > 0)
                {
                    int frame = Mathf.Clamp(Mathf.Min(7, (int)(fall * 8)), 0, fallingRockFrames.Length - 1);
                    rock.sprite = fallingRockFrames[frame];
                }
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

        void Update()
        {
            if (CampaignShell.Paused) return;
            CampaignField.ArtilleryFlashes(distantGuns);
            if (flashUntil > 0f && Time.time >= flashUntil) Flash(false);
            Advance(intro || move == Move.Death ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        void Advance(float dt)
        {
            if (dt <= 0f) return;
            if (sparkAge >= 0) sparkAge += dt;
            if (rock && debrisAge >= 0)
            {
                debrisAge += dt;
                if (fallingRockFrames != null && fallingRockFrames.Length > 0)
                    rock.sprite = fallingRockFrames[Mathf.Clamp(8 + (int)(debrisAge * 12f), 0, fallingRockFrames.Length - 1)];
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
            if (hero && !hero.IsAlive) return;
            age += dt;
            DrawPose();
            if (intro || !IsActive || !hero) return;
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
                    if (age >= duration) Enter(Move.Windup, rules.windupSeconds);
                    break;
                case Move.Windup:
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
                    if (age < duration)
                    {
                        float t = duration > 0f ? age / duration : 1f;
                        if (t >= .5f)
                        {
                            Vector3 point;
                            if (rock) point = rock.transform.position;
                            else
                            {
                                float fall = t * 2f - 1f;
                                point = new Vector3(targetX, groundY + 9f * (1f - fall * fall), 0f);
                            }
                            RockFallHit(point, data.hazardDamage);
                        }
                        break;
                    }
                    if (rock)
                    {
                        debrisAge = 0;
                        rock.transform.position = new Vector3(targetX, groundY);
                        if (fallingRockFrames is { Length: > 8 }) rock.sprite = fallingRockFrames[8];
                    }
                    Burst(new Vector3(targetX, groundY));
                    WaterShockwaveBus.RaiseHeavyImpact(.42f, Vector2.down);
                    RockFallHit(rock ? rock.transform.position : new Vector3(targetX, groundY, 0f), data.hazardDamage);
                    if (!struck) Hit(targetX, rules.heavyAttackRange, Vector2.down, data.hazardDamage);
                    Recover();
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

        void RockFallHit(Vector3 center, int damage)
        {
            if (struck || !heroBox || !hero || !hero.IsAlive) return;
            var area = new Bounds(new Vector3(center.x, center.y, 0f),
                new Vector3(rockRadius * 2f, RockHitHeight, 2f));
            if (!area.Intersects(heroBox.bounds)) return;
            struck = true;
            DamageRules.ApplyHostileDamage(hero, Vector2.down, rules.knockbackImpulse, gameObject,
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
            {
                sparkAge = 0;
                Flash(true, true);
                DrawPose();
                return new DamageResult(false, true, false, false, false, 0);
            }

            CurrentHp -= damage;
            Flash(true);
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

#nullable disable

using System;
using System.Collections.Generic;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;

namespace EpochOfWar.Combat.Modular
{
    public enum EnemyMotorKind
    {
        Walk,
        Crawl,
        ClimbWall,
        PendulumRail,
        RollCart,
        CanopyAnchor,
        Stationary
    }

    public interface IEnemyBehaviorModule
    {
        string ModuleName { get; }
        void Attach(ModularEnemyActor actor);
        void Tick(ModularEnemyActor actor, float dt);
        void OnSignal(ModularEnemyActor actor, in EncounterSignal signal);
        bool OnWeakPointTriggered(ModularEnemyActor actor, WeakPointTag tag, MechanismTriggerKind trigger, Vector2 hitPoint, Vector2 dir, GameObject instigator);
        void Detach(ModularEnemyActor actor);
    }

    /// <summary>
    /// Reusable, data-composable Era 2+ enemy host replacing hardcoded 4-move templates.
    /// Enforces DEC-005 (all damage to hero routes through DamageRules.ApplyHostileDamage),
    /// guarantees Telegraph-before-Hitbox discipline, and supports weak-point tags & encounter signals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModularEnemyActor : MonoBehaviour, IDamageable, INavalVolleyTarget, IWeakPointTarget
    {
        [SerializeField] private string enemyId = "enm_e2_modular";
        [SerializeField] private EnemyMotorKind motorKind = EnemyMotorKind.Walk;
        [SerializeField] private int maxHp = 60;
        [SerializeField] private int goldReward = 18;
        [SerializeField] private bool isElite;
        [SerializeField] private bool directionalFrontShield;
        [SerializeField] private WeakPointTag weakPointTag = WeakPointTag.None;
        [SerializeField] private Transform playerTarget;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private float telegraphMinSec = 0.40f;
        [SerializeField] private float sinkWorldY = -3.35f;

        private readonly List<IEnemyBehaviorModule> modules = new List<IEnemyBehaviorModule>(6);
        private BoxCollider2D bodyCollider;

        /// <summary>Raised after a hit lands (not raised for frontal shield blocks).</summary>
        public event Action<DamageResult> Damaged;
        /// <summary>Raised once when HP reaches zero.</summary>
        public event Action Killed;
        private HeroVitalsAndFervor cachedHero;
        private int currentHp;
        private bool facingRight = true;
        private float staggerRemaining;
        private float hurtFlashRemaining;
        private float knockbackVelX;
        private float corpseFallSpeed;
        private bool corpseSplashed;
        private float telegraphStartedAt = float.NegativeInfinity;
        private float telegraphElapsed;
        private float telegraphDuration;
        private bool telegraphActive;
        private bool weakPointConsumed;
        private const int WallLayerMask = 1 << 10;
        private const int WalkableGroundMask = (1 << 10) | (1 << 11);

        public float SinkWorldY { get => sinkWorldY; set => sinkWorldY = value; }
        public void ResetWeakPoint() => weakPointConsumed = false;
        public void MarkCorpseSplashed() => corpseSplashed = true;

        private int cachedDamage;
        private long telegraphId;
        public long CurrentAttackId => telegraphId;
        public string EnemyId => enemyId;
        public int AttackDamage
        {
            get
            {
                if (!GameDataLoader.BalancePreview) return 1;
                if (cachedDamage == 0)
                    cachedDamage = GameDataLoader.LoadAll().GetEnemy(enemyId)?.attackDamage
                        ?? throw new InvalidOperationException("Missing preview enemy: " + enemyId);
                return cachedDamage;
            }
        }
        public EnemyMotorKind MotorKind => motorKind;
        public int CurrentHp => currentHp;
        public int MaxHp => Mathf.Max(1, maxHp);
        public bool IsAlive => currentHp > 0;
        public bool IsElite => isElite;
        public bool FacingRight => facingRight;
        public bool IsStaggered => staggerRemaining > 0f;
        public bool IsTelegraphReady => telegraphActive &&
            (telegraphElapsed + 0.001f >= Mathf.Max(telegraphMinSec, telegraphDuration) ||
             (Time.time - telegraphStartedAt + 0.001f) >= Mathf.Max(telegraphMinSec, telegraphDuration));
        public Transform PlayerTarget => playerTarget;
        public SpriteRenderer Renderer => spriteRenderer;
        public Bounds BodyBounds => bodyCollider ? bodyCollider.bounds : new Bounds(transform.position + Vector3.up, new Vector3(1.2f, 2.0f, 0.2f));
        public WeakPointTag Tag => weakPointTag;
        public bool IsWeakPointActive => IsAlive && weakPointTag != WeakPointTag.None && !weakPointConsumed;
        public int ModuleCount => modules.Count;

        public void Configure(string id, EnemyMotorKind motor, int hp, int reward, bool elite,
            WeakPointTag weakPoint = WeakPointTag.None, bool frontShield = false, Transform target = null)
        {
            enemyId = id;
            cachedDamage = 0;
            motorKind = motor;
            maxHp = Mathf.Max(1, hp);
            currentHp = maxHp;
            goldReward = Mathf.Max(0, reward);
            isElite = elite;
            weakPointTag = weakPoint;
            directionalFrontShield = frontShield;
            weakPointConsumed = false;
            if (target)
                playerTarget = target;
        }

        public void AddModule(IEnemyBehaviorModule module)
        {
            if (module == null || modules.Contains(module))
                return;
            modules.Add(module);
            module.Attach(this);
        }

        public void ClearModules()
        {
            for (int i = 0; i < modules.Count; i++)
                modules[i].Detach(this);
            modules.Clear();
        }

        private void Awake()
        {
            if (GameDataLoader.BalancePreview && GameDataLoader.LoadAll().GetEnemy(enemyId) is EnemyData entry)
                maxHp = entry.maxHp;
            currentHp = Mathf.Max(1, maxHp);
            bodyCollider = GetComponent<BoxCollider2D>();
            if (!spriteRenderer)
                spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer)
                facingRight = !spriteRenderer.flipX;
        }

        private void OnEnable()
        {
            EncounterSignalBus.OnSignalPublished += HandleEncounterSignal;
        }

        private void OnDisable()
        {
            EncounterSignalBus.OnSignalPublished -= HandleEncounterSignal;
        }

        private void OnDestroy()
        {
            ClearModules();
        }

        private void Update()
        {
            StepTick(Time.deltaTime);
        }

        public void StepTick(float dt)
        {
            if (dt <= 0f)
                return;

            if (!IsAlive)
            {
                StepCorpsePhysics(dt);
                return;
            }

            if (hurtFlashRemaining > 0f)
                hurtFlashRemaining = Mathf.Max(0f, hurtFlashRemaining - dt);
            if (staggerRemaining > 0f)
                staggerRemaining = Mathf.Max(0f, staggerRemaining - dt);
            if (telegraphActive)
                telegraphElapsed += dt;

            if (!spriteRenderer)
                spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer)
            {
                if (hurtFlashRemaining > 0f)
                {
                    spriteRenderer.color = new Color(1f, 0.52f, 0.46f, 1f);
                }
                else if (telegraphActive)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(telegraphElapsed * 28f);
                    spriteRenderer.color = Color.Lerp(new Color(1f, 0.86f, 0.58f, 1f), new Color(1f, 0.56f, 0.36f, 1f), pulse);
                }
                else
                {
                    spriteRenderer.color = Color.white;
                }
            }

            if (Mathf.Abs(knockbackVelX) > 0.05f)
            {
                if (motorKind != EnemyMotorKind.PendulumRail && motorKind != EnemyMotorKind.ClimbWall && motorKind != EnemyMotorKind.CanopyAnchor)
                    MoveGroundedHorizontal(Mathf.Abs(knockbackVelX), Mathf.Sign(knockbackVelX), dt, checkLedge: true);
                knockbackVelX = Mathf.MoveTowards(knockbackVelX, 0f, 18f * dt);
            }

            if (IsStaggered)
                return;

            for (int i = 0; i < modules.Count; i++)
                modules[i].Tick(this, dt);
        }

        /// <summary>
        /// Moves a grounded enemy horizontally only if solid enabled ground exists ahead and no wall blocks the path.
        /// Prevents skating off broken piers/collapsing gaps or clipping into closed gates.
        /// </summary>
        public bool MoveGroundedHorizontal(float speed, float dirSign, float dt, bool checkLedge = true)
        {
            if (speed <= 0f || dt <= 0f || Mathf.Abs(dirSign) < 0.01f)
                return false;

            float sign = dirSign >= 0f ? 1f : -1f;
            float halfW = bodyCollider ? bodyCollider.size.x * 0.5f : 0.55f;
            Vector3 pos = transform.position;

            // Wall check at waist height (solid ground only, never blocked by one-way platforms)
            RaycastHit2D wallHit = Physics2D.Raycast(new Vector2(pos.x, pos.y + 0.85f), new Vector2(sign, 0f), halfW + 0.25f, WallLayerMask);
            if (wallHit.collider && wallHit.collider.enabled)
                return false;

            // Ledge / gap check ahead across both Solid Ground (10) and OneWayPlatform (11)
            if (checkLedge)
            {
                Vector2 probeOrigin = new Vector2(pos.x + sign * (halfW + 0.35f), pos.y + 0.55f);
                RaycastHit2D groundAhead = Physics2D.Raycast(probeOrigin, Vector2.down, 1.35f, WalkableGroundMask);
                if (!groundAhead.collider || !groundAhead.collider.enabled)
                    return false;
            }

            pos.x += sign * speed * dt;
            transform.position = pos;
            return true;
        }

        private bool TryFindSupportingGround(Vector2 feetPos, float maxDrop, out float surfaceY)
        {
            const float probeAbove = 0.16f;
            Vector2 origin = new Vector2(feetPos.x, feetPos.y + probeAbove);
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, Vector2.down, probeAbove + maxDrop, WalkableGroundMask);
            bool found = false;
            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit2D hit = hits[i];
                if (!hit.collider || !hit.collider.enabled || hit.collider.isTrigger)
                    continue;
                // Ignore rays that start INSIDE an overhead deck collider or hit underside/wall normals
                if (hit.distance <= 0.001f || hit.normal.y < 0.5f)
                    continue;
                if (hit.point.y > feetPos.y + probeAbove)
                    continue;
                if (!found || hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    found = true;
                }
            }
            surfaceY = bestY;
            return found;
        }

        private void StepCorpsePhysics(float dt)
        {
            if (corpseSplashed)
                return;

            Vector3 pos = transform.position;
            // Only snap to a valid top surface strictly at/below the corpse's feet (never snag underneath overhead one-way decks!)
            if (corpseFallSpeed <= 0.01f && TryFindSupportingGround(pos, 0.28f, out float supportY))
            {
                corpseFallSpeed = 0f;
                pos.y = supportY;
                transform.position = pos;
                return;
            }

            // Unsupported (airborne grappler, canopy scout, knocked off plank, or collapsing plank vanished): fall naturally under gravity!
            float prevY = pos.y;
            corpseFallSpeed = Mathf.Min(18f, corpseFallSpeed + 26f * dt);
            float fallStep = corpseFallSpeed * dt;
            pos.y -= fallStep;

            // Sweep across the full frame drop from prevY down to pos.y so corpses land cleanly on lower decks without hovering or tunneling
            if (TryFindSupportingGround(new Vector2(pos.x, prevY), fallStep + 0.18f, out float landY) && landY >= pos.y - 0.12f)
            {
                pos.y = landY;
                corpseFallSpeed = 0f;
                transform.position = pos;
                return;
            }

            transform.position = pos;
            if (pos.y <= sinkWorldY)
            {
                corpseSplashed = true;
                WaterShockwaveBus.EmitShockwave(pos.x, 4.6f, 0.55f);
                EncounterSignalBus.Publish(new EncounterSignal("theater.splashdown", pos, 4f, gameObject));
                if (spriteRenderer)
                    spriteRenderer.enabled = false;
                gameObject.SetActive(false);
            }
        }

        public void Face(bool right)
        {
            facingRight = right;
            if (spriteRenderer)
                spriteRenderer.flipX = !right;
        }

        public void BeginTelegraph(float durationSec)
        {
            telegraphStartedAt = Time.time;
            telegraphId = DamageRules.NewAttackId();
            telegraphElapsed = 0f;
            telegraphDuration = Mathf.Max(telegraphMinSec, durationSec);
            telegraphActive = true;
        }

        public void ClearTelegraph()
        {
            telegraphActive = false;
            telegraphStartedAt = float.NegativeInfinity;
            telegraphElapsed = 0f;
            telegraphDuration = 0f;
        }

        public void ApplyStagger(float seconds)
        {
            ClearTelegraph();
            staggerRemaining = Mathf.Max(staggerRemaining, Mathf.Max(0.1f, seconds));
        }

        /// <summary>
        /// Enforces Telegraph-before-Hitbox and DEC-005 (damage == 1) on every modular enemy strike!
        /// Returns false if called without a completed telegraph (preventing unfair un-telegraphed hits).
        /// </summary>
        public bool TryStrikeHero(Vector2 worldCenter, Vector2 boxSize, Vector2 knockbackDir, float knockbackImpulse = 6.5f,
            int damage = 0, bool periodic = false)
        {
            if (!IsAlive || !IsTelegraphReady)
                return false;

            HeroVitalsAndFervor hero = ResolveHero();
            if (!hero || !hero.IsAlive)
                return false;

            Collider2D heroCol = hero.GetComponent<Collider2D>();
            Bounds hb = heroCol ? heroCol.bounds : new Bounds(hero.transform.position + Vector3.up, new Vector3(0.9f, 2.1f, 0.2f));
            var strikeBounds = new Bounds(worldCenter, new Vector3(boxSize.x, boxSize.y, 1f));
            if (!strikeBounds.Intersects(hb))
                return false;

            DamageRules.ApplyHostileDamage(hero, knockbackDir, knockbackImpulse, gameObject,
                damage: damage > 0 ? damage : AttackDamage, attackId: periodic ? 0 : telegraphId);
            return true;
        }

        public DamageResult ApplyDamage(in DamagePayload payload)
        {
            if (!IsAlive)
                return default;

            // Directional shield (NO percentage damage reduction!): blocks frontal non-guard-breaking hits only.
            if (directionalFrontShield && !IsStaggered && !payload.GuardBreak && payload.Direction.sqrMagnitude > 0.001f)
            {
                bool hitFromFront = (facingRight && payload.Direction.x < -0.1f) || (!facingRight && payload.Direction.x > 0.1f);
                if (hitFromFront)
                    return new DamageResult(false, true, false, false, false, 0);
            }

            bool brokeGuard = directionalFrontShield && payload.GuardBreak;
            if (brokeGuard)
                ApplyStagger(1.35f);

            int applied = Mathf.Max(1, payload.Amount);
            currentHp = Mathf.Max(0, currentHp - applied);
            hurtFlashRemaining = 0.12f;

            bool killed = currentHp <= 0;
            if (!killed && payload.KnockbackImpulse > 0.1f && Mathf.Abs(payload.Direction.x) > 0.05f)
            {
                float kbScale = isElite ? 0.25f : 0.65f;
                knockbackVelX = Mathf.Sign(payload.Direction.x) * Mathf.Min(6.5f, payload.KnockbackImpulse * kbScale);
                if (!isElite && staggerRemaining < 0.22f)
                    staggerRemaining = 0.22f;
            }
            if (killed)
            {
                ClearTelegraph();
                hurtFlashRemaining = 0f;
                if (!spriteRenderer)
                    spriteRenderer = GetComponent<SpriteRenderer>() ?? GetComponentInChildren<SpriteRenderer>();
                if (spriteRenderer)
                    spriteRenderer.color = Color.white;
                knockbackVelX = 0f;
                corpseFallSpeed = 0f;
                corpseSplashed = false;
                if (bodyCollider)
                    bodyCollider.enabled = false;
                if (TryGetComponent(out Rigidbody2D body))
                {
                    body.velocity = Vector2.zero;
                    body.bodyType = RigidbodyType2D.Kinematic;
                }
                CombatEventBus.RaiseEnemyKilled(enemyId, isElite,
                    HeroVitalsAndFervor.AwardTrialKill(this, enemyId, isElite, payload, goldReward));
            }
            var result = new DamageResult(true, false, brokeGuard, brokeGuard, killed, applied);
            Damaged?.Invoke(result);
            if (killed)
                Killed?.Invoke();
            return result;
        }

        public bool OnWeakPointTriggered(MechanismTriggerKind trigger, Vector2 hitPoint, Vector2 direction, GameObject instigator)
        {
            if (!IsWeakPointActive)
                return false;

            bool handled = false;
            for (int i = 0; i < modules.Count; i++)
            {
                if (modules[i].OnWeakPointTriggered(this, weakPointTag, trigger, hitPoint, direction, instigator))
                    handled = true;
            }
            if (handled)
                weakPointConsumed = true;
            return handled;
        }

        public void ReceiveSignal(in EncounterSignal signal)
        {
            if (!IsAlive)
                return;
            for (int i = 0; i < modules.Count; i++)
                modules[i].OnSignal(this, signal);
        }

        private void HandleEncounterSignal(EncounterSignal signal) => ReceiveSignal(signal);

        private HeroVitalsAndFervor ResolveHero()
        {
            if (cachedHero && cachedHero.gameObject)
                return cachedHero;
            if (playerTarget && playerTarget.TryGetComponent(out HeroVitalsAndFervor v))
            {
                cachedHero = v;
                return cachedHero;
            }
            cachedHero = FindAnyObjectByType<HeroVitalsAndFervor>();
            if (cachedHero && !playerTarget)
                playerTarget = cachedHero.transform;
            return cachedHero;
        }
    }
}

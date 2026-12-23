#nullable disable

using System;
using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Combat
{
    public enum EnemyAiState
    {
        Idle,
        Patrol,
        Chase,
        Windup,
        Attack,
        Recover,
        Staggered,
        Dead,
        Guard
    }

    public enum EnemyMoveId
    {
        None,
        BasicAttack,
        RangedShot,
        ShieldBash,
        SpearTripleThrust,
        OverheadCleave,
        ImperialSweep
    }

    public enum EnemyReactionId
    {
        None,
        Hurt,
        ShieldBlock,
        Stagger
    }

    [DisallowMultipleComponent]
    public sealed class EnemyUnitController : MonoBehaviour, INavalVolleyTarget
    {
        // None is a timed guard stance in the elite rotation.
        private static readonly EnemyMoveId[] PhaseOne =
        {
            EnemyMoveId.None, EnemyMoveId.ShieldBash, EnemyMoveId.SpearTripleThrust,
            EnemyMoveId.None, EnemyMoveId.OverheadCleave
        };

        private static readonly EnemyMoveId[] PhaseTwo =
        {
            EnemyMoveId.None, EnemyMoveId.ImperialSweep, EnemyMoveId.SpearTripleThrust,
            EnemyMoveId.ShieldBash, EnemyMoveId.OverheadCleave
        };

        internal const float PixelsPerUnit = 16f;

        [SerializeField] private string enemyId = "enm_e1_sel_tower_shield";
        [SerializeField] private bool facingRight = true;
        [SerializeField] private Transform playerTarget;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private AudioSource guardAudioSource;
        [SerializeField] private AudioClip guardRecoilClip;
        [SerializeField] private HostileArrowProjectile hostileArrowPrefab = null;
        [SerializeField] private Sprite[] hostileArrowFrames;
        [SerializeField] private Color windupTint = new Color(1f, 0.66f, 0.42f);

        private readonly Collider2D[] playerHits = new Collider2D[16];
        private GameDataLoader database;
        private EnemyData data;
        private EnemyCombatRules rules;
        private Rigidbody2D body;
        private bool initiallySimulated;
        private Collider2D[] colliders;
        private bool[] initiallyEnabled;
        private Collider2D mainCollider;
        private MaterialPropertyBlock spriteProperties;
        private int hitFlashId;
        private Color normalTint;
        private ContactFilter2D playerFilter;
        private int groundMask;
        private int currentHp;
        private int currentPoise;
        private float spawnX;
        private bool patrolRight;
        private double stateEndsAt;
        private double recoilEndsAt;
        private const double HitAlertDurationSeconds = 12.0;
        private double alertedUntil = double.NegativeInfinity;
        private double flashEndsAt;
        private bool flashing;
        private Collider2D targetCollider;
        private EnemyMoveRules activeMoveRules;
        private EnemyMoveId lastOffensiveMove;
        private double moveStartedAt;
        private int nextContact;
        private long meleeContactId;
        private bool moveHit;
        private int patternPhase;
        private int patternIndex;
        private HostileArrowProjectile[] arrowPool;
        private double nextRangedShotAt;
        private double nextCavalryLungeAt;
        private double cavalryLungeEndsAt;
        private double nextWarCryAt;
        private double warCryEndsAt = double.NegativeInfinity;
        private float warCrySpeedMultiplier = 1f;
        private int warCryPoiseBonus;
        private bool isSettlingCorpse;
        private double corpseSettleDeadline;
        private Transform wardenVolley;
        private readonly SpriteRenderer[] volleyJavelins = new SpriteRenderer[3];
        private double volleyStartsAt;
        private Vector2 volleyTarget;

        private bool IsWarden => data.role == "BeastSupport" && rules.cannae != null;
        private bool IsCavalry => data.role == "CavalryFlanker";
        private bool IsSupport => (data.role == "SupportBuffer" || IsWarden) && rules.warCryBuff != null;
        private bool IsRanged => data.role == "HighGroundRanged" || (IsCavalry && hostileArrowFrames is { Length: > 0 });
        private bool UsesEliteRotation => data.isElite && data.eraOrder >= 1 && data.role == "StageEndElite";

        public string EnemyId => enemyId;
        public EnemyAiState CurrentState { get; private set; }
        public bool FacingRight => facingRight;
        public int CurrentHp { get { EnsureInitialized(); return currentHp; } }
        public int CurrentPoise { get { EnsureInitialized(); return currentPoise; } }
        public int MaxHp { get { EnsureInitialized(); return data.maxHp; } }
        public int AttackDamage { get { EnsureInitialized(); return data.attackDamage; } }
        public bool IsAlive => CurrentHp > 0;
        public bool IsElite { get { EnsureInitialized(); return data.isElite; } }
        public string DisplayName { get { EnsureInitialized(); return data.nameZh; } }
        public int MaxPoise { get { EnsureInitialized(); return data.poise + warCryPoiseBonus; } }
        public bool IsWarCryBuffed => warCryEndsAt > double.NegativeInfinity;
        public float WarCrySpeedMultiplier => IsWarCryBuffed ? warCrySpeedMultiplier : 1f;
        public EnemyMoveId ActiveMove { get; private set; }
        public bool IsGuarding => CurrentState == EnemyAiState.Guard;
        public bool IsAlerted => Time.timeAsDouble < alertedUntil;
        public bool IsGuardOpen { get { EnsureInitialized(); return !CanBlockFront(); } }
        public float MoveElapsedSeconds { get; private set; }
        public float MoveDurationSeconds { get; private set; }
        // Frame indices are zero-based, including the published move frame.
        public int CurrentMoveFrame { get; private set; }
        public int ElitePhase => data != null && data.isElite && currentHp * 2 <= data.maxHp ? 2 : 1;

        public static event Action<Vector3, float> OnWarCryCast;
        public event Action<EnemyReactionId> OnReactionTriggered;
        public event Action<Vector3, bool, int> OnHostileProjectileReleased;

        internal Color StateTint => CurrentState == EnemyAiState.Windup ? normalTint * windupTint : normalTint;
        internal EnemyData AnimationData { get { EnsureInitialized(); return data; } }
        internal EnemyCombatRules CombatRules { get { EnsureInitialized(); return rules; } }
        // Keep chase intent at a cliff, but reset the animator to idle when stopped.
        internal bool IsWalking => (CurrentState == EnemyAiState.Patrol || CurrentState == EnemyAiState.Chase) &&
            moving && (!body || Mathf.Abs(body.velocity.x) > 0.01f);
        private bool moving;
        private bool seesHero;

        private void AlertAllies(double now)
        {
            foreach (var ally in FindObjectsByType<EnemyUnitController>(FindObjectsSortMode.None))
            {
                if (ally == this || !ally.isActiveAndEnabled || ally.gameObject.scene != gameObject.scene ||
                    (ally.transform.position - transform.position).sqrMagnitude > 8f * 8f || !ally.IsAlive)
                    continue;
                if (!ally.playerTarget && playerTarget)
                    ally.SetTarget(playerTarget);
                ally.alertedUntil = now + HitAlertDurationSeconds;
            }
        }
        internal bool IsContactPose => nextContact > 0 &&
            CurrentMoveFrame == activeMoveRules.contactFrames[nextContact - 1] - 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWarCryEvent() => OnWarCryCast = null;

        private void Awake() => EnsureInitialized();

        private void OnEnable()
        {
            CombatEventBus.OnAlliedSiegeImpact += OnAlliedSiegeImpact;
            CombatEventBus.OnHeroRespawned += ResetForRespawn;
        }

        private void ResetForRespawn(string checkpointId, Vector3 position)
        {
            alertedUntil = double.NegativeInfinity;
            seesHero = false;
        }

        private void Start()
        {
            if (!playerTarget)
            {
                var hero = FindAnyObjectByType<HeroVitalsAndFervor>();
                if (hero)
                    SetTarget(hero.transform);
            }
            else
            {
                SetTarget(playerTarget);
            }
        }

        private void OnDestroy()
        {
            if (arrowPool == null)
                return;

            foreach (HostileArrowProjectile arrow in arrowPool)
            {
                if (!arrow)
                    continue;
                if (Application.isPlaying)
                    Destroy(arrow.gameObject);
                else
                    DestroyImmediate(arrow.gameObject);
            }
        }

        private void EnsureInitialized()
        {
            if (data == null)
                Initialize(enemyId);
        }

        public void Initialize(string enemyId)
        {
            database ??= GameDataLoader.LoadAll();
            EnemyData enemy = database.GetEnemy(enemyId);
            if (enemy == null)
                throw new ArgumentException($"Unknown enemy ID '{enemyId}'.", nameof(enemyId));
            if (enemy.attackDamage != (GameDataLoader.BalancePreview ? enemy.previewDamage : 1) || enemy.attackDamage <= 0)
                throw new InvalidOperationException($"Enemy '{enemyId}' violates the active damage profile.");

            if (colliders == null)
            {
                body = GetComponent<Rigidbody2D>();
                initiallySimulated = body && body.simulated;
                colliders = GetComponentsInChildren<Collider2D>(true);
                initiallyEnabled = new bool[colliders.Length];
                for (int i = 0; i < colliders.Length; i++)
                {
                    initiallyEnabled[i] = colliders[i].enabled;
                    if (!mainCollider && !colliders[i].isTrigger)
                        mainCollider = colliders[i];
                }
                if (!mainCollider && colliders.Length > 0)
                    mainCollider = colliders[0];

                if (!spriteRenderer)
                    spriteRenderer = GetComponentInChildren<SpriteRenderer>();
                if (spriteRenderer)
                    normalTint = spriteRenderer.color;
                spriteProperties = new MaterialPropertyBlock();
                hitFlashId = Shader.PropertyToID("_HitFlash");
                playerFilter = new ContactFilter2D { useTriggers = true };
                playerFilter.SetLayerMask(LayerMask.GetMask("Player"));
                groundMask = LayerMask.GetMask("Ground", "OneWayPlatform");
            }

            this.enemyId = enemyId;
            rules = database.Enemies.combatRules;
            data = enemy;
            siegeCue.Clear();siegeStep=0;siegeAt=0;currentHp = data.maxHp;
            currentPoise = data.poise;
            spawnX = transform.position.x;
            patrolRight = facingRight;
            recoilEndsAt = double.NegativeInfinity;
            alertedUntil = double.NegativeInfinity;
            seesHero = false;
            nextRangedShotAt = double.NegativeInfinity;
            nextCavalryLungeAt = double.NegativeInfinity;
            cavalryLungeEndsAt = double.NegativeInfinity;
            nextWarCryAt = double.NegativeInfinity;
            ClearWardenVolley();
            ClearWarCryBuff();
            isSettlingCorpse = false;
            CancelMove();
            lastOffensiveMove = EnemyMoveId.None;
            patternPhase = 0;
            patternIndex = 0;
            if (body)
                body.simulated = initiallySimulated;
            SetHorizontalSpeed(0f);
            SetHitFlash(false);
            SetFacing(facingRight);
            EnterState(EnemyAiState.Idle, Time.timeAsDouble);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i])
                    colliders[i].enabled = initiallyEnabled[i];
            }

            if (IsRanged && Application.isPlaying)
                EnsureArrowPool();
        }

        public void SetTarget(Transform target)
        {
            playerTarget = target;
            targetCollider = target ? target.GetComponent<Collider2D>() : null;
        }

        public Sprite[] siegeFrames;
        internal SiegeProgress siegeVisuals;
        readonly AttackCue siegeCue=new AttackCue();
        public int SiegeStep=>siegeStep;
        private float siegeAt;
        private int siegeStep;
        private float siegeDir;
        public void InterruptSiege(float seconds)
        {
            siegeCue.Clear();siegeStep=0;siegeAt=Time.time+seconds;
            CancelMove();SetHorizontalSpeed(0);
            EnterState(EnemyAiState.Staggered,Time.timeAsDouble,seconds);
        }
        private void FixedUpdate()
        {
            if(IsAlive && IsElite && playerTarget && RunStateService.Active?.FieldActive==true &&
                RunStateService.Active.State.eraOrder==3 && gameObject.scene.name==RunStateService.Active.State.fieldScene){
                SiegeAttack();return;
            }
            TickAi(Time.fixedTimeAsDouble);
        }
        private void SiegeAttack()
        {
            var target=playerTarget.GetComponent<HeroVitalsAndFervor>();
            if(!target || !target.IsAlive){siegeCue.Clear();SetHorizontalSpeed(0);return;}
            siegeCue.Tick();
            float now=Time.time,dx=playerTarget.position.x-transform.position.x;
            bool gun=enemyId=="enm_e3_elite_janissary_gunner";
            if(siegeStep==0){
                if(now<siegeAt || Mathf.Abs(dx)>22)return;
                siegeDir=Mathf.Sign(dx);SetFacing(dx>0);
                siegeStep=1;siegeAt=now+(gun?1.2f:1.4f);
                if (gun)
                {
                    EnterState(EnemyAiState.Windup,now);
                }
                else
                {
                    ActiveMove = EnemyMoveId.None;
                    activeMoveRules = null;
                    moveStartedAt = now;
                    MoveDurationSeconds = siegeAt - now;
                    MoveElapsedSeconds = 0f;
                    CurrentMoveFrame = 0;
                    nextContact = 0;
                    EnterState(EnemyAiState.Guard, now);
                }
                if (siegeVisuals) siegeVisuals.BeginCharge(siegeDir, siegeAt - now, gun || ElitePhase == 2);
                if (gun)
                {
                    if (siegeFrames is { Length: > 0 })
                        siegeCue.Show(transform, siegeFrames, transform.position.x + 13f * siegeDir,
                            transform.position.y + .3f, 26f, 1.2f, siegeDir < 0);
                }
                else if (!siegeVisuals && ElitePhase == 2 && siegeFrames is { Length: > 0 })
                    siegeCue.Show(transform, siegeFrames, transform.position.x, transform.position.y + .3f,
                        24f, 1.4f, siegeDir < 0);
                return;
            }
            if(siegeStep==3){
                AdvanceSiegePose(now);
                if(now>=siegeAt || (siegeDir<0 && transform.position.x<=244) || (siegeDir>0 && transform.position.x>=273)){
                    InterruptSiege(1.8f);return;
                }
                if(Mathf.Abs(dx)<2.4f && Mathf.Abs(target.transform.position.y-transform.position.y)<3){
                    DamageRules.ApplyHostileDamage(target,Vector2.right*siegeDir,6,gameObject,damage:database.Trial.heavyEnemy,attackId:DamageRules.NewAttackId());
                    InterruptSiege(1.8f);
                }
                return;
            }
            if(now<siegeAt){
                if(!gun && siegeStep==1){
                    MoveElapsedSeconds = Mathf.Min(Mathf.Max(0f, now - (float)moveStartedAt), MoveDurationSeconds);
                }
                if(!gun && siegeStep==1 && ElitePhase==1 && Mathf.Abs(dx)>3)SetHorizontalSpeed(siegeDir*1.8f);
                return;
            }
            siegeCue.Clear();
            if(gun){
                float x=playerTarget.position.x;
                bool cover=Mathf.Abs(x-249)<1.7f || Mathf.Abs(x-268)<1.7f;
                if(!cover && dx*siegeDir>0 && Mathf.Abs(dx)<26 && Mathf.Abs(playerTarget.position.y-transform.position.y)<2.8f)
                    DamageRules.ApplyHostileDamage(target,Vector2.right*siegeDir,4,gameObject,damage:database.Trial.heavyEnemy,attackId:DamageRules.NewAttackId());
                if(siegeStep==1 && ElitePhase==2){siegeStep=2;siegeAt=now+.95f;
                    if (siegeVisuals) siegeVisuals.BeginCharge(siegeDir, siegeAt - now, true);
                    if (siegeFrames is { Length: > 0 })
                        siegeCue.Show(transform, siegeFrames, transform.position.x + 13f * siegeDir,
                            transform.position.y + .3f, 26f, .95f, siegeDir < 0);
                    return;
                }
                InterruptSiege(2);return;
            }
            if(siegeStep==1 && ElitePhase==2){
                if(Mathf.Abs(dx)<12 && playerTarget.position.y<4)
                    DamageRules.ApplyHostileDamage(target,Vector2.up,2,gameObject,damage:database.Trial.fireline,attackId:DamageRules.NewAttackId());
                siegeStep=2;siegeAt=now+1.1f;return;
            }
            siegeStep=3;siegeAt=now+1.3f;ActiveMove=EnemyMoveId.ShieldBash;
            activeMoveRules = GetMoveRules(EnemyMoveId.ShieldBash);
            moveStartedAt = now;
            MoveDurationSeconds = 1.3f;
            MoveElapsedSeconds = 0f;
            CurrentMoveFrame = 0;
            nextContact = 0;
            EnterState(EnemyAiState.Attack,now);
            SetHorizontalSpeed(12*siegeDir);
        }

        private void AdvanceSiegePose(float now)
        {
            MoveElapsedSeconds = Mathf.Clamp(now - (float)moveStartedAt, 0f, MoveDurationSeconds);
            float span = activeMoveRules != null && activeMoveRules.durationSeconds > 0f
                ? activeMoveRules.durationSeconds : Mathf.Max(.01f, MoveDurationSeconds);
            int frames = activeMoveRules?.frameSeconds?.Length ?? 12;
            if (frames > 0)
                CurrentMoveFrame = Mathf.Clamp(Mathf.FloorToInt(MoveElapsedSeconds / span * frames), 0, frames - 1);
        }

        private void TickAi(double now)
        {
            ExpireWarCryBuff(now);
            if (!IsAlive)
            {
                if (isSettlingCorpse)
                    TickCorpse(now);
                return;
            }

            TickWardenVolley(now);
            if (!IsAlive || !isActiveAndEnabled)
                return;

            if (IsGuarding || ActiveMove != EnemyMoveId.None)
            {
                TickMove(now);
                return;
            }

            if (CurrentState == EnemyAiState.Staggered)
            {
                if (now < stateEndsAt)
                    return;

                currentPoise = MaxPoise;
                EnterState(EnemyAiState.Idle, now);
            }

            if (now < recoilEndsAt)
                return;

            if (playerTarget)
            {
                Vector2 offset = playerTarget.position - transform.position;
                float aggroRange = IsRanged ? rules.rangedAttackRange : rules.aggroRange;
                if (IsSupport)
                    aggroRange += 4f;
                bool visible = offset.sqrMagnitude <= aggroRange * aggroRange ||
                    (!IsRanged && Mathf.Abs(offset.y) <= 4.5f && Mathf.Abs(offset.x) < 14f);
                if (visible && !seesHero)
                    AlertAllies(now);
                seesHero = visible;
                if (now < alertedUntil || visible)
                {
                    Chase(offset, now);
                    return;
                }
            }

            Patrol(now);
        }

        private void Update()
        {
            ExpireWarCryBuff(Time.timeAsDouble);
            if (flashing && Time.timeAsDouble >= flashEndsAt)
                SetHitFlash(false);
        }

        private void OnDisable()
        {
            siegeCue.Clear();
            CombatEventBus.OnAlliedSiegeImpact -= OnAlliedSiegeImpact;
            CombatEventBus.OnHeroRespawned -= ResetForRespawn;
            ClearWarCryBuff();
            ClearWardenVolley();
            if (flashing)
                SetHitFlash(false);
        }

        private void OnAlliedSiegeImpact(Vector3 point, float radius, DamagePayload payload)
        {
            if (!payload.Source || payload.Source.scene != gameObject.scene || !IsAlive)
                return;

            if (((Vector2)(transform.position - point)).sqrMagnitude <= radius * radius)
                ApplyDamage(payload);
        }

        private void Patrol(double now)
        {
            if (rules.patrolRadius <= 0f)
            {
                EnterState(EnemyAiState.Idle, now);
                SetHorizontalSpeed(0f);
                return;
            }

            EnterState(EnemyAiState.Patrol, now);
            float offset = transform.position.x - spawnX;
            if (offset >= rules.patrolRadius)
                patrolRight = false;
            else if (offset <= -rules.patrolRadius)
                patrolRight = true;

            if (!TryMove(patrolRight))
                patrolRight = !patrolRight;
        }

        private void Chase(Vector2 offset, double now)
        {
            EnterState(EnemyAiState.Chase, now);
            if (offset.x != 0f)
                SetFacing(offset.x > 0f);

            float distance = Mathf.Abs(offset.x);
            if (IsRanged && !IsCavalry)
            {
                if (offset.sqrMagnitude > rules.rangedAttackRange * rules.rangedAttackRange)
                {
                    TryMove(facingRight);
                    return;
                }
                // Back away on safe ground while continuing to face the target.
                if (distance < rules.preferredMinRange && TryMove(!facingRight, faceTravel: false))
                    return;
                SetHorizontalSpeed(0f);
                if (now >= nextRangedShotAt)
                    BeginMove(EnemyMoveId.RangedShot, now);
                return;
            }

            if (IsCavalry && IsRanged && distance >= rules.preferredMinRange && now >= nextRangedShotAt)
            {
                BeginMove(EnemyMoveId.RangedShot, now);
                return;
            }

            if (IsSupport)
            {
                PositionForWarCry(distance, now);
                return;
            }

            EnemyMoveId move = UsesEliteRotation ? SelectEliteMove() : EnemyMoveId.BasicAttack;
            Bounds bounds = BodyBounds;
            Vector2 targetCenter = targetCollider ? targetCollider.bounds.center : playerTarget.position;
            if (Mathf.Abs(targetCenter.x - bounds.center.x) > GetMoveRange(move))
            {
                TryMove(facingRight, speedMultiplier: CavalryApproachMultiplier(now));
                return;
            }

            SetHorizontalSpeed(0f);
            if (Mathf.Abs(targetCenter.y - bounds.center.y) > bounds.size.y)
                return;

            if (UsesEliteRotation)
            {
                int length = (patternPhase == 1 ? PhaseOne : PhaseTwo).Length;
                patternIndex = (patternIndex + 1) % length;
            }
            BeginMove(move, now);
        }

        private float CavalryApproachMultiplier(double now)
        {
            CannaeEnemyCombatRules cannae = rules.cannae;
            if (!IsCavalry || cannae == null)
                return 1f;
            if (now >= nextCavalryLungeAt)
            {
                cavalryLungeEndsAt = now + cannae.cavalryLungeSeconds;
                nextCavalryLungeAt = now + cannae.cavalryLungeCooldownSeconds;
            }
            return now < cavalryLungeEndsAt ? cannae.cavalryLungeSpeedMultiplier : 1f;
        }

        private void PositionForWarCry(float distance, double now)
        {
            WarCryBuffRules buff = rules.warCryBuff;
            // The caster counts as a living faction member in its own radius.
            if (now >= nextWarCryAt)
            {
                BeginMove(EnemyMoveId.BasicAttack, now);
                return;
            }

            if (distance < buff.preferredMinRange)
                TryMove(!facingRight, faceTravel: false);
            else if (distance > buff.preferredMaxRange)
                TryMove(facingRight);
            else
                SetHorizontalSpeed(0f);
        }

        private EnemyMoveId SelectEliteMove()
        {
            if (patternPhase != ElitePhase)
            {
                patternPhase = ElitePhase;
                patternIndex = 0;
            }

            var pattern = patternPhase == 1 ? PhaseOne : PhaseTwo;
            if (pattern[patternIndex] != EnemyMoveId.None && pattern[patternIndex] == lastOffensiveMove)
                patternIndex = (patternIndex + 1) % pattern.Length;

            return pattern[patternIndex];
        }

        private EnemyMoveRules GetMoveRules(EnemyMoveId move) => move switch
        {
            EnemyMoveId.BasicAttack => rules.basicAttack,
            EnemyMoveId.RangedShot => rules.rangedShot,
            EnemyMoveId.ShieldBash => rules.shieldBash,
            EnemyMoveId.SpearTripleThrust => rules.spearTripleThrust,
            EnemyMoveId.OverheadCleave => rules.overheadCleave,
            EnemyMoveId.ImperialSweep => rules.imperialSweep,
            _ => null
        };

        private float GetMoveRange(EnemyMoveId move)
        {
            if (move == EnemyMoveId.None)
            {
                var pattern = patternPhase == 1 ? PhaseOne : PhaseTwo;
                move = pattern[(patternIndex + 1) % pattern.Length];
            }

            if (move != EnemyMoveId.BasicAttack)
                return GetMoveRules(move).range;

            return data.role switch
            {
                "Heavy" => Mathf.Max(rules.attackRange, rules.heavyAttackRange),
                "ShieldWall" when rules.cannae != null => rules.cannae.shieldWallRange,
                _ => rules.attackRange
            };
        }

        private float BasicWindup()
        {
            if (rules.cannae == null)
                return rules.windupSeconds;
            return rules.windupSeconds * (data.role switch
            {
                "CavalryFlanker" => rules.cannae.cavalryWindupMultiplier,
                "ShieldSkirmisher" => rules.cannae.skirmisherWindupMultiplier,
                _ => 1f
            });
        }

        private bool TargetInSmoke => playerTarget &&
            playerTarget.TryGetComponent<HeroVitalsAndFervor>(out var hero) && hero.IsHiddenBySmoke;

        private void BeginMove(EnemyMoveId move, double now)
        {
            if (move == EnemyMoveId.RangedShot && TargetInSmoke)
                return;
            SetHorizontalSpeed(0f);
            moveStartedAt = now;
            if (move == EnemyMoveId.None)
            {
                MoveDurationSeconds = rules.eliteGuardSeconds;
                EnterState(EnemyAiState.Guard, now);
                return;
            }

            lastOffensiveMove = move;
            ActiveMove = move;
            activeMoveRules = GetMoveRules(move);
            float recoverSeconds = data.role == "ShieldSkirmisher" && rules.cannae != null
                ? rules.recoverSeconds * rules.cannae.skirmisherRecoverMultiplier : rules.recoverSeconds;
            MoveDurationSeconds = move == EnemyMoveId.BasicAttack
                ? BasicWindup() + recoverSeconds
                : activeMoveRules.durationSeconds;
            EnterState(EnemyAiState.Windup, now);
        }

        private void TickMove(double now)
        {
            if (ActiveMove == EnemyMoveId.RangedShot && TargetInSmoke)
            {
                CancelMove();
                nextRangedShotAt = now + rules.rangedCooldownSeconds;
                EnterState(EnemyAiState.Chase, now);
                return;
            }
            MoveElapsedSeconds = Mathf.Min((float)(now - moveStartedAt), MoveDurationSeconds);
            if (!IsGuarding)
            {
                bool basic = ActiveMove == EnemyMoveId.BasicAttack;
                float firstContact = basic ? BasicWindup() : activeMoveRules.contactSeconds[0];
                float activeEnd = basic ? firstContact + activeMoveRules.frameSeconds[activeMoveRules.contactFrames[0] - 1]
                    : activeMoveRules.activeUntilSeconds;
                EnemyAiState pose = MoveElapsedSeconds < firstContact ? EnemyAiState.Windup :
                    MoveElapsedSeconds < activeEnd ? EnemyAiState.Attack : EnemyAiState.Recover;
                EnterState(pose, now);

                int contactCount = basic ? 1 : activeMoveRules.contactSeconds.Length;
                int priorContact = nextContact;
                while (nextContact < contactCount && MoveElapsedSeconds >=
                       (basic ? firstContact : activeMoveRules.contactSeconds[nextContact]))
                {
                    CurrentMoveFrame = activeMoveRules.contactFrames[nextContact++] - 1;
                    ResolveContact(now);
                    if (ActiveMove == EnemyMoveId.None)
                        return; // A damage or projectile callback interrupted this move.
                }

                if (ActiveMove == EnemyMoveId.ImperialSweep && nextContact == priorContact &&
                    MoveElapsedSeconds >= firstContact && MoveElapsedSeconds < activeEnd)
                {
                    TryApplyMeleeContact(activeMoveRules.range);
                    if (ActiveMove == EnemyMoveId.None)
                        return;
                }

                UpdateMoveFrame(priorContact);
            }

            if (MoveElapsedSeconds >= MoveDurationSeconds)
            {
                if (ActiveMove == EnemyMoveId.RangedShot)
                    nextRangedShotAt = now + rules.rangedCooldownSeconds;
                CancelMove();
                EnterState(EnemyAiState.Chase, now);
            }
        }

        private void UpdateMoveFrame(int priorContact)
        {
            float[] durations = activeMoveRules.frameSeconds;
            int[] contactFrames = activeMoveRules.contactFrames;
            int frame = 0;
            float boundary = durations[0];
            while (frame < durations.Length - 1 && MoveElapsedSeconds >= boundary)
                boundary += durations[++frame];

            // Hold the last anticipation frame until physics resolves the contact.
            if (nextContact < contactFrames.Length)
                frame = Mathf.Min(frame, contactFrames[nextContact] - 2);
            if (nextContact > priorContact)
                frame = contactFrames[nextContact - 1] - 1;
            else if (nextContact > 0)
                frame = Mathf.Max(frame, contactFrames[nextContact - 1] - 1);

            CurrentMoveFrame = frame;
        }

        private void ResolveContact(double now)
        {
            if (ActiveMove == EnemyMoveId.RangedShot)
            {
                ReleaseProjectile();
                return;
            }

            if (ActiveMove == EnemyMoveId.BasicAttack && IsSupport)
            {
                BroadcastWarCry(now);
                return;
            }

            if (activeMoveRules.shockwaveStrength > 0f)
                WaterShockwaveBus.EmitShockwave(BodyBounds.center.x +
                    (facingRight ? activeMoveRules.range : -activeMoveRules.range), activeMoveRules.shockwaveRadius,
                    activeMoveRules.shockwaveStrength, (float)now);

            // Imperial Sweep checks several frames for one contact.
            meleeContactId = DamageRules.NewAttackId();
            TryApplyMeleeContact(GetMoveRange(ActiveMove));
        }

        private void BroadcastWarCry(double now)
        {
            WarCryBuffRules buff = rules.warCryBuff;
            nextWarCryAt = now + buff.cooldownSeconds;
            Vector3 origin = transform.position;
            float radiusSquared = buff.radius * buff.radius;
            foreach (EnemyUnitController ally in FindObjectsByType<EnemyUnitController>(UnityEngine.FindObjectsSortMode.None))
            {
                if (ally.gameObject.scene != gameObject.scene || !ally.IsAlive ||
                    ally.data.faction != data.faction ||
                    ((Vector2)(ally.transform.position - origin)).sqrMagnitude > radiusSquared)
                    continue;

                ally.ApplyWarCryBuff(buff.durationSeconds, buff.speedMultiplier, buff.poiseBonus, now);
            }

            if (Application.isPlaying)
                CombatEventBus.RaiseCombatSound(CombatSound.GaulWarCry);
            if (IsWarden && playerTarget)
                BeginWardenVolley(now);
            OnWarCryCast?.Invoke(origin, buff.radius);
        }

        private void BeginWardenVolley(double now)
        {
            ClearWardenVolley();
            volleyStartsAt = now;
            CannaeEnemyCombatRules cannae = rules.cannae;
            volleyTarget = playerTarget.position;
            if (targetCollider)
                volleyTarget.y = targetCollider.bounds.min.y;

            var root = new GameObject("Elephant Warden Volley");
            if (root.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            wardenVolley = root.transform;
            CannaeBossController.CreateWarningStrip(wardenVolley, spriteRenderer,
                volleyTarget + Vector2.up * (1f / PixelsPerUnit),
                new Vector2(cannae.wardenVolleyWidth, 3f / PixelsPerUnit));
            for (int i = 0; i < volleyJavelins.Length; i++)
            {
                SpriteRenderer javelin = CannaeBossController.CreateEffectRenderer(wardenVolley, spriteRenderer, "Punic Sky Javelin");
                javelin.transform.rotation = Quaternion.Euler(0f, 0f, -90f);
                if (hostileArrowFrames is { Length: > 0 } && hostileArrowFrames[0])
                {
                    javelin.sprite = hostileArrowFrames[0];
                }
                else
                {
                    javelin.sprite = CombatFeedbackDirector.Pixel;
                    javelin.color = new Color32(251, 186, 107, 255);
                    javelin.transform.localScale = new Vector3(13f, 2f, 1f);
                }
                javelin.enabled = false;
                volleyJavelins[i] = javelin;
            }
        }

        private void TickWardenVolley(double now)
        {
            if (!wardenVolley)
                return;

            CannaeEnemyCombatRules cannae = rules.cannae;
            float elapsed = (float)(now - volleyStartsAt);
            float descent = Mathf.Clamp01(elapsed / cannae.wardenVolleyDelaySeconds * 3f - 2f);
            for (int i = 0; i < volleyJavelins.Length; i++)
            {
                SpriteRenderer javelin = volleyJavelins[i];
                javelin.enabled = descent > 0f;
                if (!javelin.enabled)
                    continue;
                float x = volleyTarget.x + (i - 1) * cannae.wardenVolleyWidth / 3f;
                float y = volleyTarget.y + Mathf.Lerp(cannae.wardenVolleyHeight * 2f, 0f, descent);
                javelin.transform.position = new Vector2(x, y);
                if (hostileArrowFrames is { Length: > 0 })
                {
                    int frame = Mathf.Min((int)(descent * hostileArrowFrames.Length), hostileArrowFrames.Length - 1);
                    if (hostileArrowFrames[frame])
                        javelin.sprite = hostileArrowFrames[frame];
                }
            }
            if (elapsed < cannae.wardenVolleyDelaySeconds)
                return;

            ClearWardenVolley();
            var center = volleyTarget + Vector2.up * (cannae.wardenVolleyHeight * 0.5f);
            var size = new Vector2(cannae.wardenVolleyWidth, cannae.wardenVolleyHeight);
            int count = Physics2D.OverlapBox(center, size, 0f, playerFilter, playerHits);
            for (int i = 0; i < count; i++)
            {
                IDamageable target = playerHits[i] ? playerHits[i].GetComponentInParent<IDamageable>() : null;
                if (target == null || !target.IsAlive)
                    continue;
                target.ApplyDamage(new DamagePayload(data.attackDamage, 0, Vector2.down, rules.knockbackImpulse,
                    false, 0, 0, gameObject, false, DamageRules.NewAttackId()));
                break;
            }
        }

        private void ClearWardenVolley()
        {
            if (wardenVolley)
                CannaeBossController.DestroyTemporary(wardenVolley.gameObject);
            wardenVolley = null;
        }

        private void ApplyWarCryBuff(float duration, float speedMultiplier, int poiseBonus, double now)
        {
            ExpireWarCryBuff(now);
            // Overlapping horns extend the buff without repeatedly granting bonus poise.
            currentPoise = Mathf.Clamp(currentPoise + poiseBonus - warCryPoiseBonus, 0, data.poise + poiseBonus);
            warCryPoiseBonus = poiseBonus;
            warCrySpeedMultiplier = speedMultiplier;
            warCryEndsAt = now + duration;
        }

        private void ExpireWarCryBuff(double now)
        {
            if (IsWarCryBuffed && now >= warCryEndsAt)
                ClearWarCryBuff();
        }

        private void ClearWarCryBuff()
        {
            warCryEndsAt = double.NegativeInfinity;
            warCrySpeedMultiplier = 1f;
            warCryPoiseBonus = 0;
            if (data != null)
                currentPoise = Mathf.Min(currentPoise, data.poise);
        }

        private void TryApplyMeleeContact(float range)
        {
            if (!moveHit && AttackPlayer(range) && ActiveMove != EnemyMoveId.None)
                moveHit = true;
        }

        private void CancelMove()
        {
            ActiveMove = EnemyMoveId.None;
            activeMoveRules = null;
            MoveElapsedSeconds = 0f;
            MoveDurationSeconds = 0f;
            CurrentMoveFrame = 0;
            nextContact = 0;
            moveHit = false;
        }

        private void EnsureArrowPool()
        {
            if (arrowPool != null)
                return;

            HostileProjectileRules projectile = rules.hostileProjectile;
            int capacity = Mathf.CeilToInt((projectile.maxLifetimeSeconds + projectile.impactFlashSeconds)
                / rules.rangedShot.durationSeconds);
            arrowPool = new HostileArrowProjectile[capacity];
            for (int i = 0; i < capacity; i++)
            {
                arrowPool[i] = HostileArrowProjectile.Create(hostileArrowPrefab, spriteRenderer, gameObject.scene);
                if (hostileArrowFrames is { Length: > 0 })
                    arrowPool[i].ConfigureFrames(hostileArrowFrames);
            }
        }

        private void ReleaseProjectile()
        {
            HostileProjectileRules projectile = rules.hostileProjectile;
            Bounds bounds = BodyBounds;
            float sign = facingRight ? 1f : -1f;
            var origin = new Vector3(bounds.center.x + sign * projectile.launchOffset,
                bounds.min.y + projectile.launchHeightOffset, transform.position.z);
            Vector2 velocity = new Vector2(sign * projectile.speed, 0f);
            if (playerTarget)
            {
                Vector2 aim = targetCollider ? targetCollider.bounds.center : playerTarget.position;
                float flightTime = Mathf.Max((aim.x - origin.x) * sign, projectile.minAimDistance) / projectile.speed;
                velocity.y = (aim.y - origin.y) / flightTime + 0.5f * projectile.gravity * flightTime;
            }

            EnsureArrowPool();
            foreach (HostileArrowProjectile arrow in arrowPool)
            {
                if (arrow.IsActive)
                    continue;

                arrow.Launch(origin, velocity, gameObject, projectile, data.attackDamage);
                OnHostileProjectileReleased?.Invoke(origin, facingRight, data.attackDamage);
                break;
            }
        }

        public Bounds BodyBounds => mainCollider ? mainCollider.bounds : new Bounds(transform.position, Vector3.one);

        private bool TryMove(bool right, bool faceTravel = true, float speedMultiplier = 1f)
        {
            if (faceTravel)
                SetFacing(right);
            float speed = data.moveSpeedPx / PixelsPerUnit * WarCrySpeedMultiplier * speedMultiplier;
            float sign = right ? 1f : -1f;
            Bounds bounds = BodyBounds;
            // Probe one pixel beyond the leading edge and the next physics step.
            float pixel = 1f / PixelsPerUnit;
            Vector2 probe = new Vector2(bounds.center.x + sign * (bounds.extents.x + speed * Time.fixedDeltaTime + pixel),
                bounds.min.y + 0.18f);
            // The fallback still tests the leading edge after the next physics step.
            bool groundAhead = Physics2D.Raycast(probe, Vector2.down, 0.65f, groundMask).collider ||
                Physics2D.Raycast(probe - Vector2.right * (sign * pixel), Vector2.down, 0.65f, groundMask).collider;
            SetHorizontalSpeed(groundAhead ? sign * speed : 0f);
            return groundAhead;
        }

        private void SetHorizontalSpeed(float speed)
        {
            moving = Mathf.Abs(speed) > 0.01f;
            if (body)
            {
                Vector2 velocity = body.velocity;
                velocity.x = speed;
                body.velocity = velocity;
            }
            else if (speed != 0f)
            {
                transform.position += Vector3.right * (speed * Time.fixedDeltaTime);
            }
        }

        private void SetFacing(bool right)
        {
            facingRight = right;
            if (spriteRenderer)
                spriteRenderer.flipX = !right;
        }

        private void EnterState(EnemyAiState state, double now, float duration = 0f)
        {
            if (spriteRenderer && CurrentState != state)
            {
                if (state == EnemyAiState.Windup)
                    spriteRenderer.color = normalTint * windupTint;
                else if (CurrentState == EnemyAiState.Windup)
                    spriteRenderer.color = normalTint;
            }

            CurrentState = state;
            stateEndsAt = now + duration;
        }

        private bool AttackPlayer(float range)
        {
            Vector2 direction = facingRight ? Vector2.right : Vector2.left;
            Bounds bounds = BodyBounds;
            Vector2 center = (Vector2)bounds.center + direction * range * 0.5f;
            var size = new Vector2(range, bounds.size.y);
            int count = Physics2D.OverlapBox(center, size, 0f, playerFilter, playerHits);
            int amount = data.attackDamage;
            if (database.Trial != null)
            {
                if (enemyId == "enm_e3_elite_admiral_corsair")
                {
                    if (ActiveMove == EnemyMoveId.ShieldBash) amount = database.Trial.heavyEnemy;
                    if (ActiveMove == EnemyMoveId.ImperialSweep) amount = database.Trial.fireline;
                }
                if (enemyId == "enm_e3_elite_janissary_gunner" && ActiveMove == EnemyMoveId.OverheadCleave)
                    amount = database.Trial.heavyEnemy;
            }
            var payload = new DamagePayload(amount, 0, direction, rules.knockbackImpulse,
                false, 0, 0, gameObject, false, meleeContactId);
            for (int i = 0; i < count; i++)
            {
                if (!playerHits[i])
                    continue;
                IDamageable target = playerHits[i].GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive)
                    return target.ApplyDamage(payload).Applied;
            }

            return false;
        }

        private bool CanBlockFront()
        {
            if (!data.frontShielded || CurrentState == EnemyAiState.Staggered || CurrentState == EnemyAiState.Dead)
                return false;

            return !data.isElite || CurrentState == EnemyAiState.Idle || CurrentState == EnemyAiState.Patrol ||
                CurrentState == EnemyAiState.Chase || IsGuarding ||
                (ActiveMove == EnemyMoveId.ShieldBash && CurrentState == EnemyAiState.Windup);
        }

        public DamageResult ApplyDamage(in DamagePayload payload)
        {
            if (!IsAlive || payload.Amount <= 0)
                return default;

            float relativeDirection = payload.Direction.x * (facingRight ? 1f : -1f);
            double now = Time.timeAsDouble;
            ExpireWarCryBuff(now);
            bool canBlock = CanBlockFront();
            bool blocked = canBlock && relativeDirection < 0f && !payload.GuardBreak;
            bool guardBroken = canBlock && (payload.GuardBreak || relativeDirection > 0f);
            HeroVitalsAndFervor attacker = payload.Source ? payload.Source.GetComponentInParent<HeroVitalsAndFervor>() : null;
            bool playerHit = payload.IsPlayerAttack || attacker;
            if (playerHit)
            {
                alertedUntil = now + HitAlertDurationSeconds;
                if (!playerTarget && attacker)
                    SetTarget(attacker.transform);
                AlertAllies(now);
                float attackerOffsetX = attacker ? attacker.transform.position.x - transform.position.x : -payload.Direction.x;
                if (attackerOffsetX != 0f)
                    SetFacing(attackerOffsetX > 0f);
            }
            int damage = Mathf.Min(currentHp, blocked ? Mathf.Max(1, Mathf.RoundToInt(payload.Amount * 0.5f)) : payload.Amount);
            int poiseDamage = blocked ? Mathf.Max(1, payload.PoiseDamage / 2) : payload.PoiseDamage;
            currentHp -= damage;
            currentPoise -= Mathf.Clamp(poiseDamage, 0, currentPoise);
            bool killed = currentHp == 0;
            bool staggered = !killed && currentPoise <= 0;
            flashEndsAt = now + rules.hitFlashSeconds;
            SetHitFlash(true);
            if (blocked)
                RecoilFromShield(now);
            if (killed)
            {
                Die(payload);
            }
            else
            {
                if (playerHit && playerTarget && !staggered &&
                    CurrentState is EnemyAiState.Idle or EnemyAiState.Patrol)
                    EnterState(EnemyAiState.Chase, now);

                if (staggered && CurrentState != EnemyAiState.Staggered)
                {
                    CancelMove();
                    SetHorizontalSpeed(0f);
                    EnterState(EnemyAiState.Staggered, now, rules.staggerSeconds);
                }

                if (!blocked)
                {
                    recoilEndsAt = now + rules.hurtRecoilSeconds;
                    SetHorizontalSpeed(0f);
                    if (body && payload.KnockbackImpulse > 0f)
                        body.AddForce(payload.Direction.normalized * payload.KnockbackImpulse, ForceMode2D.Impulse);
                }
                if (staggered || !blocked)
                    OnReactionTriggered?.Invoke(staggered ? EnemyReactionId.Stagger : EnemyReactionId.Hurt);
            }

            return new DamageResult(true, blocked, guardBroken, staggered, killed, damage);
        }

        private void RecoilFromShield(double now)
        {
            SetHorizontalSpeed(0f);
            recoilEndsAt = Math.Max(recoilEndsAt, now + rules.guardRecoilSeconds);
            OnReactionTriggered?.Invoke(EnemyReactionId.ShieldBlock);

            if (guardAudioSource && guardRecoilClip)
                guardAudioSource.PlayOneShot(guardRecoilClip);
        }

        private void Die(in DamagePayload payload)
        {
            siegeCue.Clear();
            ClearWarCryBuff();
            ClearWardenVolley();
            CancelMove();
            EnterState(EnemyAiState.Dead, Time.timeAsDouble);
            isSettlingCorpse = body && body.simulated && mainCollider && !mainCollider.isTrigger;
            corpseSettleDeadline = Time.timeAsDouble + 1.8d;
            foreach (Collider2D damageCollider in colliders)
            {
                if (damageCollider && damageCollider != mainCollider && damageCollider.isTrigger)
                    damageCollider.enabled = false;
            }

            if (isSettlingCorpse)
                body.velocity = new Vector2(payload.Direction.x * 2.2f, body.velocity.y);
            else
                FinishCorpseSettling();

            int gold = HeroVitalsAndFervor.AwardTrialKill(this, enemyId, data.isElite, payload, data.goldFirstClear);
            if (!GameDataLoader.BalancePreview && payload.IsPlayerAttack && payload.Source &&
                payload.Source.GetComponentInParent<HeroVitalsAndFervor>() is HeroVitalsAndFervor hero)
                hero.Gold += gold;
            CombatEventBus.RaiseEnemyKilled(enemyId, data.isElite, gold);
        }

        private void TickCorpse(double now)
        {
            Bounds bounds = BodyBounds;
            bool grounded = Mathf.Abs(body.velocity.y) < 0.08f &&
                Physics2D.Raycast(bounds.center, Vector2.down, bounds.extents.y + 0.12f, groundMask).collider;
            if (grounded || now >= corpseSettleDeadline)
                FinishCorpseSettling();
        }

        private void FinishCorpseSettling()
        {
            isSettlingCorpse = false;
            if (body)
            {
                body.velocity = Vector2.zero;
                body.angularVelocity = 0f;
                body.simulated = false;
            }
            foreach (Collider2D collider in colliders)
            {
                if (collider)
                    collider.enabled = false;
            }
        }

        private void SetHitFlash(bool active)
        {
            flashing = active;
            if (!spriteRenderer)
                return;

            spriteRenderer.GetPropertyBlock(spriteProperties);
            spriteProperties.SetFloat(hitFlashId, active ? 1f : 0f);
            spriteRenderer.SetPropertyBlock(spriteProperties);
        }
    }
}

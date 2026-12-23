using EpochOfWar.Core;
using EpochOfWar.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EpochOfWar.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
    public sealed class WaterlooBossController : MonoBehaviour, IDamageable, INavalVolleyTarget, IBossEncounter
    {
        enum Move { Idle, Walk, SingleFlagOrder, DoubleFlagOrder, PistolVolley, CrossCleave, Windup, SaberCharge, Stagger, Death }

        public HeroVitalsAndFervor hero;
        public Light2D storm;
        public Light2D[] batteries;
        public SpriteRenderer[] batteryFlashes;
        public CampaignSwitch flag;
        public Transform[] earthworks;
        public Transform woodenCart;
        public float arenaMinX = 2f, arenaMaxX = 38f;
        public Sprite[] idle, walk, singleFlagOrder, doubleFlagOrder, saberCharge, stagger, death;
        public Sprite[] infantryVolley;
        public SpriteRenderer[] infantry;
        public Sprite[] sightline;
        public Sprite flagSingle, flagDouble, cartIntact, cartCracked, cartDestroyed;
        public CampaignEffects effects = new CampaignEffects();
        SpriteRenderer art;
        int orderVersion;
        MaterialPropertyBlock flash;
        float flashUntil;
        bool subscribed;
        const float SaberHitHeight = 2.2f;
        const float PistolWindup = .50f, FirstSlash = .45f, SecondSlash = .82f;
        SpriteRenderer weaponGlint;
        int strikes, shots;
        float shotInterval;
        bool pistolPending, cleavePending;
        float Recovery => rules.recoverSeconds * (CurrentPhase == 2 ? .75f : 1f);
        Vector3 Muzzle => transform.position + new Vector3(facing * 1.25f, 1.55f, 0);

        void PoseGlint()
        {
            bool pistol = move == Move.PistolVolley && elapsed < PistolWindup;
            bool blade = move == Move.CrossCleave && elapsed < FirstSlash;
            var frames = effects?.glint is { Length: > 0 } ? effects.glint : effects?.muzzle;
            if ((!pistol && !blade) || frames == null || frames.Length == 0)
            {
                if (weaponGlint) weaponGlint.enabled = false;
                return;
            }
            if (!weaponGlint)
            {
                weaponGlint = new GameObject("Ney weapon glint").AddComponent<SpriteRenderer>();
                weaponGlint.transform.SetParent(transform, false);
                weaponGlint.transform.localScale = new Vector3(.55f, .55f, 1);
                weaponGlint.sortingLayerID = art.sortingLayerID;
                weaponGlint.sortingOrder = art.sortingOrder + 1;
                if (effects.unlit) weaponGlint.sharedMaterial = effects.unlit;
            }
            float progress = elapsed / (pistol ? PistolWindup : FirstSlash);
            weaponGlint.enabled = true;
            weaponGlint.flipX = facing < 0;
            weaponGlint.transform.position = pistol ? Muzzle : Muzzle + Vector3.up;
            Color gold = new Color(1, .82f, .32f);
            weaponGlint.color = pistol ? gold : Color.Lerp(new Color(1, .12f, .08f), gold, progress);
            CampaignEffects.Pose(weaponGlint, frames, progress);
        }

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
                Move.SingleFlagOrder or Move.PistolVolley => singleFlagOrder,
                Move.DoubleFlagOrder => doubleFlagOrder,
                Move.Windup or Move.SaberCharge or Move.CrossCleave => saberCharge,
                Move.Stagger => stagger,
                Move.Death => death,
                _ => idle
            };
            float t = duration > 0 ? elapsed / duration : elapsed / .65f;
            if (move == Move.Idle || move == Move.Walk)
                t = Mathf.Repeat(elapsed * 12 / Mathf.Max(1, frames?.Length ?? 0), 1);
            if (move == Move.Windup) t *= .25f;
            if (move == Move.SaberCharge) t = .25f + .75f * t;
            if (move == Move.PistolVolley) t = .45f * Mathf.Clamp01(elapsed / PistolWindup);
            if (move == Move.CrossCleave)
                t = elapsed < FirstSlash ? .25f * elapsed / FirstSlash :
                    elapsed < .65f ? Mathf.Lerp(.25f, .85f, (elapsed - FirstSlash) / .20f) :
                    Mathf.Lerp(0, 1, (elapsed - .65f) / (SecondSlash - .65f));
            PoseGlint();
            if (move == Move.Death && frames is { Length: > 0 }) art.sprite = frames[DeathFrame];
            else CampaignEffects.Pose(art, frames, t);
            if (infantry != null)
                foreach (var line in infantry) CampaignEffects.Pose(line, infantryVolley, order ? t : 0);
        }

        void SignalOrder(bool artillery)
        {
            int version = orderVersion;
            effects.Play(this, artillery ? effects.dual : effects.single, new Vector3(transform.position.x, BodyBounds.max.y + .35f),
                duration, cancelled: () => orderVersion != version, style: AttackCue.Style.Flag);
            if (sightline is { Length: > 0 })
                effects.Play(this, sightline, new Vector3(impactX, .18f, 0), duration,
                    cancelled: () => orderVersion != version, style: AttackCue.Style.Sightline);
            if (artillery)
                effects.Play(this, effects.ring, new Vector3(impactX, .25f, 0), duration,
                    cancelled: () => orderVersion != version, style: AttackCue.Style.Ring);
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
        public bool IsHeroCovered => hero && CoveredAt(hero.transform.position, false);

        public string Objective()
        {
            bool en = LocalizationService.IsEnglish;
            return CurrentPhase == 2
                ? (en ? "Dodge artillery, cut the flag" : "避开炮击 · 砍断旗座")
                : (en ? "Take cover on flag raise" : "举旗时躲入土垒");
        }

        BossData data;
        EnemyCombatRules rules;
        Rigidbody2D body;
        BoxCollider2D box;
        Move move;
        Vector2 spawn;
        float elapsed, duration, facing, impactX, walkSpeed;
        bool intro, flagCut, dashNext, hit, retry, rewarded, volleyFired;
        int cartHits;
        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        static readonly int HitFlashColorId = Shader.PropertyToID("_HitFlashColor");

        void Awake() => EnsureInitialized();

        void OnEnable() => EnsureSubscribed();
        void OnDisable()
        {
            Unsubscribe();
            if (weaponGlint) weaponGlint.enabled = false;
            if (effects != null) effects.Clear(this);
        }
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

        public void EnsureInitialized()
        {
            EnsureSubscribed();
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

        void ResetEncounter()
        {
            if (data == null) return;
            CurrentHp = MaxHp;
            CurrentPhase = 1;
            flagCut = dashNext = hit = retry = rewarded = false;
            pistolPending = cleavePending = false;
            DeathFrame = 0;
            volleyFired = false;
            cartHits = 0;
            orderVersion++;
            if (effects != null) effects.Clear(this);
            RefreshProps();
            if (flag) flag.enabled = true;
            if (body)
            {
                body.velocity = Vector2.zero;
                body.position = spawn;
            }
            transform.position = spawn;
            facing = -1f;
            if (art) art.flipX = true;
            if (box) box.enabled = true;
            flashUntil = 0f;
            Flash(false);
            Enter(IsActive ? Move.Walk : Move.Idle, rules != null ? rules.recoverSeconds : 0f);
        }

        void Flash(bool on)
        {
            if (!art) return;
            flash ??= new MaterialPropertyBlock();
            art.GetPropertyBlock(flash);
            flash.SetColor(HitFlashColorId, Color.white);
            flash.SetFloat(HitFlashId, on ? 1f : 0f);
            art.SetPropertyBlock(flash);
            flashUntil = on ? Time.time + .08f : 0f;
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
            CombatEventBus.RaiseToast(LocalizationService.Get("hud.objective.waterloo"));
        }

        void Enter(Move next, float seconds = 0)
        {
            orderVersion++;
            move = next;
            elapsed = 0;
            duration = seconds;
            strikes = shots = 0;
            shotInterval = 0;
            if (next == Move.PistolVolley)
            {
                shots = CurrentPhase == 2 ? 3 : 2;
                shotInterval = CurrentPhase == 2 ? .22f : .26f;
                duration = PistolWindup + (shots - 1) * shotInterval;
            }
            if (next == Move.CrossCleave) duration = SecondSlash;
            hit = false;
            volleyFired = false;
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
            Flash(true);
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

        bool Covered(Vector2 target) => CoveredAt(target, true);

        bool CoveredAt(Vector2 target, bool apply)
        {
            if (target.y >= 2.0f) return false;
            if (woodenCart && cartHits < 2 && Mathf.Abs(target.x - woodenCart.position.x) < 2)
            {
                if (apply)
                {
                    cartHits++;
                    RefreshProps();
                    effects.Play(this, effects.wood, woodenCart.position + Vector3.up, .4f);
                    CombatEventBus.RaiseCombatSound(CombatSound.RopeSnap);
                }
                return true;
            }
            if (earthworks != null)
                foreach (var wall in earthworks)
                    if (wall && Mathf.Abs(target.x - wall.position.x) < 1.6f)
                    {
                        if (apply)
                        {
                            effects.Play(this, effects.stone, wall.position + Vector3.up, .4f);
                            CombatEventBus.RaiseCombatSound(CombatSound.ProjectileTerrain);
                        }
                        return true;
                    }
            return false;
        }

        void Strike(Vector2 direction, int damage)
        {
            DamageRules.ApplyHostileDamage(hero, direction, rules.knockbackImpulse, gameObject,
                damage: damage, attackId: DamageRules.NewAttackId());
        }

        void FireOrderVolley(Vector2 target)
        {
            Volley();
            CombatEventBus.RaiseCombatSound(CombatSound.VolleyLaunch);
            if (!hero.IsHiddenBySmoke && target.y < 2.5f && !Covered(target))
                Strike(Vector2.right * facing, data.attackDamage);
        }

        void FirePistol(Vector2 target)
        {
            // Track distance on each shot, but never turn through a dash or aim up at a jump.
            float distance = (target.x - Muzzle.x) * facing;
            effects.Fire(this, Muzzle, Muzzle + Vector3.right * (facing * Mathf.Max(1f, distance)));
            CombatEventBus.RaiseCombatSound(CombatSound.BowRelease);
            if ((target.x - body.position.x) * facing >= 0 && target.y < 1.85f &&
                !hero.IsHiddenBySmoke && !Covered(target))
                Strike(Vector2.right * facing, data.attackDamage);
        }

        void Slash(Vector2 target, bool heavy)
        {
            Vector2 start = body.position;
            float step = heavy ? 3f : 3.5f;
            float reach = heavy ? 4.4f : 3.6f;
            float x = Mathf.Clamp(start.x + facing * step, arenaMinX, arenaMaxX);
            body.position = new Vector2(x, start.y);
            var blade = new Vector3(x + facing * reach, start.y, 0);
            effects.Play(this, effects.glint, new Vector3(x, start.y + (heavy ? 2.5f : 1.4f), 0),
                .18f, blade + Vector3.up * (heavy ? .25f : 1.4f), left: facing < 0);
            CombatEventBus.RaiseCombatSound(heavy ? CombatSound.SwingHeavy : CombatSound.SwingLight);
            if (heavy) effects.Play(this, effects.stone, blade, .4f);
            bool wave = heavy && CurrentPhase == 2;
            if (wave) effects.Impact(this, new Vector3(x + facing * 5.2f, start.y, 0));

            // Sweep the step too. The blade and its shockwave share one hit.
            float ahead = (target.x - x) * facing;
            bool inBlade = (target.x - start.x) * facing >= 0 && ahead <= reach &&
                Mathf.Abs(target.y - start.y) < SaberHitHeight;
            if (inBlade || (wave && ahead >= 0 && ahead <= 6.2f &&
                hero.TryGetComponent(out HeroMovementController movement) && movement.IsGrounded))
                Strike(Vector2.right * facing, wave ? data.HeavyDamage : data.attackDamage);
        }

        void FinishOrder()
        {
            pistolPending = cleavePending = true;
            Enter(Move.Idle, rules.rangedCooldownSeconds * (CurrentPhase == 2 ? .75f : 1f));
        }

        void Update()
        {
            if (CampaignShell.Paused) return;
            CampaignField.Lightning(storm, .82f);
            CampaignField.ArtilleryFlashes(batteries, batteryFlashes, effects?.muzzle);
            if (flashUntil > 0f && Time.time >= flashUntil) Flash(false);
            Advance(intro ? Time.unscaledDeltaTime : Time.deltaTime);
        }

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
            if (move == Move.Stagger && elapsed >= duration) Enter(Move.Walk, Recovery);
            if (!hero) return;
            if (!hero.IsAlive)
            {
                if (!retry) Enter(Move.Idle);
                retry = true;
                return;
            }
            if (retry) ResetEncounter();

            Vector2 target = hero.transform.position;
            float dx = target.x - body.position.x;
            if (move == Move.PistolVolley)
            {
                while (strikes < shots && elapsed >= PistolWindup + strikes * shotInterval)
                {
                    strikes++;
                    FirePistol(target);
                }
            }
            if (move == Move.CrossCleave)
            {
                if (strikes == 0 && elapsed >= FirstSlash)
                {
                    strikes++;
                    Slash(target, false);
                }
                if (strikes == 1 && elapsed >= SecondSlash)
                {
                    strikes++;
                    Slash(target, true);
                }
            }
            if (move == Move.SaberCharge && !hit && Mathf.Abs(dx) < rules.heavyAttackRange &&
                Mathf.Abs(target.y - body.position.y) < SaberHitHeight)
            {
                hit = true;
                Strike(Vector2.right * facing, data.attackDamage);
            }
            if (move == Move.DoubleFlagOrder && !volleyFired && elapsed >= 1.5f)
            {
                volleyFired = true;
                FireOrderVolley(target);
            }
            if (elapsed < duration) return;
            switch (move)
            {
                case Move.Walk:
                    facing = Mathf.Sign(dx);
                    if (dashNext) Enter(Move.Windup, rules.eliteGuardSeconds);
                    else if (cleavePending && (!pistolPending || Mathf.Abs(dx) <= 7.5f))
                    {
                        cleavePending = false;
                        Enter(Move.CrossCleave);
                    }
                    else if (pistolPending)
                    {
                        pistolPending = false;
                        Enter(Move.PistolVolley);
                    }
                    else
                    {
                        impactX = target.x;
                        if (CurrentPhase == 1) Enter(Move.SingleFlagOrder, 1.5f);
                        else Enter(Move.DoubleFlagOrder, 2.25f);
                    }
                    break;
                case Move.SingleFlagOrder:
                    FireOrderVolley(target);
                    FinishOrder();
                    break;
                case Move.DoubleFlagOrder:
                    if (!volleyFired)
                    {
                        volleyFired = true;
                        FireOrderVolley(target);
                    }
                    effects.Impact(this, new Vector3(impactX, 0, 0));
                    if (Mathf.Abs(target.x - impactX) < 2 && target.y < 2.5f)
                        Strike(Vector2.up, data.hazardDamage);
                    FinishOrder();
                    break;
                case Move.CrossCleave:
                case Move.PistolVolley:
                    dashNext = !cleavePending && !pistolPending;
                    Enter(Move.Idle, move == Move.CrossCleave ? .65f : Recovery);
                    break;
                case Move.Windup:
                    dashNext = false;
                    cleavePending = pistolPending = false;
                    Enter(Move.SaberCharge, rules.cannae.cavalryLungeSeconds * 2);
                    break;
                default:
                    Enter(Move.Walk, Recovery);
                    break;
            }
        }
    }
}

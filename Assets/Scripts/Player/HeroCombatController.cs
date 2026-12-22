#nullable disable

using System.Collections.Generic;
using EpochOfWar.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EpochOfWar.Player
{
    public enum HeroCombatState
    {
        Idle,
        Run,
        Jump,
        Combo1,
        Combo2,
        Combo3,
        DashAttack,
        JumpAttack,
        PlungeRecover,
        CallVolley,
        BowShot
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(HeroMovementController), typeof(HeroAnimatorDriver))]
    public sealed class HeroCombatController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float dashSpeed = 14f;
        [SerializeField, Min(0f)] private float plungeSpeed = 22f;
        [SerializeField] private bool requireFervorForVolley = true;
        [SerializeField] private Sprite[] heroArrowFrames;
        [SerializeField, Range(0f, 1f)] private float bowReleasePoint = 0.58f;

        private const string GladiusId = "wep_e1_gladius";
        private const string BronzeAxeId = "wep_e1_bronze_axe";
        private const string LongswordId = "wep_e2_longsword";
        private const string HalberdId = "wep_e2_halberd";
        private const string WarhammerId = "wep_e2_warhammer";
        private const string KilijId = "wep_e3_kilij";
        private const string PartisanId = "wep_e3_partisan";
        private const string ZweihanderId = "wep_e3_zweihander";
        private const float PixelsPerUnit = 16f;
        private const float BowRestHeight = 1.953125f;
        private const float BowRestForward = 30f / 32f;
        private const float VolleyTargetDistance = 9f;

        private readonly Collider2D[] meleeHits = new Collider2D[64];
        private int awardedThisSwing;
        private readonly HashSet<int> hitTargets = new HashSet<int>(128);

        private HeroMovementController movement;
        private HeroAnimatorDriver animator;
        private HeroVitalsAndFervor vitals;
        private Collider2D heroCollider;
        private GameDataLoader data;
        private HeroCombatRules rules;
        private WeaponData equippedMelee;
        private HeroWeaponMovesetLibrary movesetLibrary;
        private string loadedMeleeId;
        private string loadedRangedId;
        private ContactFilter2D enemyFilter;
        private bool enemyFilterInitialized;
        private int comboHitAtFrame;
        private bool comboSwept;
        private Vector2 swingDirection;
        private double comboBufferedUntil = double.NegativeInfinity;
        private double dashBufferedUntil = double.NegativeInfinity;
        private double swordFastCancelUntil = double.NegativeInfinity;
        private double dashLungeUntil;
        private bool dashLunging;
        private int comboStepCount;
        private int comboCancelAtFrame;
        private double nextVolleyTime;
        private double nextWaveAt;
        private int pendingVolleyWaves;
        private FervorSkillData volleySettings;
        private bool volleyFacingRight;
        private string volleyWeaponId;
        private bool bowReleased;
        private bool aiming;
        private Transform aimPreview;
        private readonly Transform[] aimDots = new Transform[5];
        private static Sprite aimPixel;

        // Only a committed lunge counts, never buffered input or attack recovery.
        public bool InDodgeWindow => isActiveAndEnabled && dashLunging &&
            CurrentState == HeroCombatState.DashAttack && Time.timeAsDouble < dashLungeUntil;

        public int PendingVolleyWaves => pendingVolleyWaves;
        public string CurrentMeleeWeaponName => equippedMelee?.nameZh;

        public HeroCombatState CurrentState { get; private set; }
        public event System.Action<IDamageable, HeroCombatState, string, bool> MeleeConnected;
        public int ComboStepCount => comboStepCount;

        private bool IsCombo => CurrentState >= HeroCombatState.Combo1 && CurrentState <= HeroCombatState.Combo3;
        private int ComboIndex => (int)CurrentState - (int)HeroCombatState.Combo1;
        private bool HasNextComboStep => ComboIndex + 1 < comboStepCount;
        private bool RecoveryCancelOpen => animator.CurrentFrameIndex >= comboCancelAtFrame ||
            (equippedMelee?.id == LongswordId && Time.timeAsDouble <= swordFastCancelUntil);

        public System.Func<Vector2, bool> IsPrimaryClickOverHud { private get; set; }

        private void Awake()
        {
            movement = GetComponent<HeroMovementController>();
            animator = GetComponent<HeroAnimatorDriver>();
            movesetLibrary = GetComponent<HeroWeaponMovesetLibrary>();

            vitals = GetComponent<HeroVitalsAndFervor>();
            heroCollider = GetComponent<Collider2D>();
            data = GameDataLoader.LoadAll();
            rules = data.Stages.heroCombatRules;
            volleySettings = data.GetFervorSkill("skill_ranged_shot");
            int playerLayer = LayerMask.NameToLayer("Player");
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (playerLayer >= 0 && enemyLayer >= 0)
            {
                Physics2D.IgnoreLayerCollision(playerLayer, enemyLayer, true);
                Physics2D.IgnoreLayerCollision(enemyLayer, enemyLayer, true);
            }
            RefreshWeapon();
        }

        private void OnEnable()
        {
            movement.Jumped += OnJumped;
        }

        private void Update()
        {
            if(EpochOfWar.Core.CampaignShell.Paused)return;
            HeroCombatTime.Tick();
            if (!vitals)
                TryGetComponent(out vitals);
            RefreshWeapon();
            if (vitals && !vitals.IsAlive)
            {
                EndAim();
                return;
            }

            TickVolley(Time.timeAsDouble);
            if (movement.MovementLocked)
            {
                EndAim();
                return;
            }

            ReadAttackInput();
            bool attacking = IsCombo || CurrentState == HeroCombatState.DashAttack ||
                CurrentState == HeroCombatState.JumpAttack;
            animator.SetFacingRight(attacking ? swingDirection.x > 0f : movement.FacingRight);

            if (aiming || HeroCombatTime.IsInHitstop)
                return;

            switch (CurrentState)
            {
                case HeroCombatState.Combo1:
                case HeroCombatState.Combo2:
                case HeroCombatState.Combo3:
                    UpdateCombo();
                    break;
                case HeroCombatState.DashAttack:
                    if (dashLunging)
                    {
                        SweepMelee();
                        if (Time.timeAsDouble >= dashLungeUntil)
                            StopDashLunge();
                    }
                    if (animator.IsFinished)
                        ResumeLocomotion();
                    break;
                case HeroCombatState.JumpAttack:
                    SweepMelee();
                    if (movement.IsGrounded)
                        LandPlunge();
                    break;
                case HeroCombatState.BowShot:
                    if (!bowReleased && animator.CurrentFrameIndex >= BowReleaseFrame)
                        ReleaseBow();
                    if (animator.IsFinished)
                        ResumeLocomotion();
                    break;
                case HeroCombatState.PlungeRecover:
                case HeroCombatState.CallVolley:
                    if (animator.IsFinished)
                        ResumeLocomotion();
                    break;
                default:
                    SyncLocomotion();
                    break;
            }
        }

        private void OnDisable()
        {
            if (movement)
            {
                movement.Jumped -= OnJumped;
                movement.MoveSpeedMultiplier = 1f;
            }
            ResetCombatState();
        }

        internal void ResetCombatState()
        {
            HeroCombatTime.Release(this);
            pendingVolleyWaves = 0;
            nextVolleyTime = 0d;
            InterruptAttack();
        }

        public void InterruptAttack()
        {
            EndAim();
            if (!movement || !animator)
                return;

            if (dashLunging)
                StopDashLunge();

            movement.StopComboLunge();
            ClearAttackInput();
            hitTargets.Clear();
            awardedThisSwing = 0;
            movement.AttackMovementLocked = false;
            movement.JumpAllowedDuringAttack = false;
            CurrentState = HeroCombatState.Idle;
            animator.PlayClip(HeroAnimClip.Idle, true);
        }

        public void TriggerComboAttack()
        {
            if (!isActiveAndEnabled || movement.MovementLocked)
                return;

            if (IsCombo)
            {
                if (HasNextComboStep)
                    comboBufferedUntil = Time.timeAsDouble + rules.inputBufferSeconds;
                return;
            }

            if (!CanStartAttack())
                return;

            RefreshWeapon();
            if (movement.IsGrounded)
                StartCombo(0);
            else
                TriggerJumpAttack();
        }

        public void TriggerDashAttack()
        {
            if (!isActiveAndEnabled || movement.MovementLocked)
                return;

            if (IsCombo)
            {
                if (HeroCombatTime.IsInHitstop || !RecoveryCancelOpen)
                {
                    dashBufferedUntil = Time.timeAsDouble + rules.inputBufferSeconds;
                    return;
                }
            }
            else if (!CanStartAttack())
            {
                return;
            }

            RefreshWeapon();
            ClearAttackInput();
            BeginSwing();
            movement.StopComboLunge();
            PlaySwingSound(true);
            SetAttackState(HeroCombatState.DashAttack, HeroAnimClip.DashAttack);
            Vector2 direction = movement.FacingRight ? Vector2.right : Vector2.left;
            float speedMult = equippedMelee?.id == HalberdId ? 1.18f : (equippedMelee?.id == LongswordId ? 1.10f : 1f);
            movement.ApplyImpulseVelocity(direction * (dashSpeed * speedMult));
            dashLungeUntil = Time.timeAsDouble + rules.dashLungeSeconds;
            dashLunging = true;

            WaterShockwaveBus.RaiseHeavyImpact(0.28f, direction);
        }

        public void TriggerJumpAttack()
        {
            if (!isActiveAndEnabled || movement.MovementLocked || movement.IsGrounded || HeroCombatTime.IsInHitstop)
                return;

            if (IsCombo ? !RecoveryCancelOpen : !CanStartAttack())
                return;

            RefreshWeapon();
            ClearAttackInput();
            BeginSwing();
            movement.StopComboLunge();
            int jumpLen = animator.GetClipLength(HeroAnimClip.JumpAttack);
            int descentEnd = jumpLen >= 8 ? (jumpLen / 2 - 1) : -1;
            CurrentState = HeroCombatState.JumpAttack;
            movement.AttackMovementLocked = true;
            movement.JumpAllowedDuringAttack = false;
            animator.SetFacingRight(movement.FacingRight);
            animator.PlayClip(HeroAnimClip.JumpAttack, descentEnd > 0, 0, descentEnd);
            movement.ApplyImpulseVelocity(Vector2.down * plungeSpeed);
            CombatEventBus.RaiseCombatSound(CombatSound.JumpSlash);
        }

        private int BowReleaseFrame =>
            Mathf.RoundToInt((animator.GetClipLength(HeroAnimClip.RangedShot) - 1) * bowReleasePoint);

        public bool TriggerBowShot() => TryStartBowShot(false, Vector2.zero);

        public bool TriggerAimedBowShot(Vector2 aimDirection)
        {
            if (!TryStartBowShot(true, aimDirection))
                return false;

            Vector2 direction = aimDirection.normalized;
            if (direction == Vector2.zero || !float.IsFinite(direction.x) || !float.IsFinite(direction.y))
                direction = movement.FacingRight ? Vector2.right : Vector2.left;
            bowReleased = true;
            WeaponData rangedWeapon = GetEquippedRangedWeapon();
            CombatEventBus.RaiseHeroAimedArrowReleased(gameObject, GetBowOrigin(), direction,
                rangedWeapon, heroArrowFrames);
            CombatEventBus.RaiseAttackSound(CombatSound.BowRelease, rangedWeapon);
            return true;
        }

        private bool TryStartBowShot(bool immediate, Vector2 aimDirection)
        {
            if (!vitals)
                TryGetComponent(out vitals);
            if (!isActiveAndEnabled || !movement || movement.MovementLocked || !CanStartAttack() ||
                !vitals || !vitals.TryConsumeArrow())
                return false;

            ClearAttackInput();
            bowReleased = false;
            if (immediate && !aiming && float.IsFinite(aimDirection.x) && aimDirection.x != 0f)
                movement.Face(aimDirection.x > 0f);
            SetAttackState(HeroCombatState.BowShot, HeroAnimClip.RangedShot, immediate ? BowReleaseFrame : 0);
            movement.ApplyImpulseVelocity(new Vector2(0f, movement.Body.velocity.y));
            return true;
        }

        private void ReleaseBow()
        {
            bowReleased = true;
            float sign = movement.FacingRight ? 1f : -1f;
            Vector3 origin = GetBowOrigin();
            // Preserve the old socket for callers with no authored bow release frame.
            if (animator.rangedShotFrames is not { Length: > 0 } || !animator.rangedShotFrames[BowReleaseFrame])
                origin = new Vector3(transform.position.x + sign * 0.75f, origin.y - BowRestHeight + 1.55f, origin.z);
            WeaponData rangedWeapon = GetEquippedRangedWeapon();
            CombatEventBus.RaiseHeroArrowReleased(gameObject, origin, sign,
                rangedWeapon, heroArrowFrames);
            CombatEventBus.RaiseAttackSound(CombatSound.BowRelease, rangedWeapon);
        }

        private Vector3 GetBowOrigin()
        {
            float sign = movement.FacingRight ? 1f : -1f;
            float feetY = heroCollider ? heroCollider.bounds.min.y : transform.position.y;
            // HiRes32 F06 arrow rest at (102, 49.5 from the top), pivot at (72, 8 from the bottom).
            return new Vector3(transform.position.x + sign * BowRestForward, feetY + BowRestHeight, transform.position.z);
        }

        public void TriggerNavalVolley()
        {
            if (!isActiveAndEnabled || movement.MovementLocked || !CanStartAttack() ||
                pendingVolleyWaves > 0 || Time.timeAsDouble < nextVolleyTime)
                return;

            RefreshWeapon();
            if ((vitals && !vitals.TrySpendForRangedVolley(requireFervorForVolley)) ||
                (!vitals && requireFervorForVolley))
                return;

            string rangedId = vitals ? vitals.EquippedRangedWeaponId : HeroVitalsAndFervor.DefaultRangedWeaponId;
            float cooldown = data.GetWeapon(rangedId)?.cooldownSec ??
                data.GetWeapon(HeroVitalsAndFervor.DefaultRangedWeaponId).cooldownSec;
            if (data.Trial != null && RunStateService.Active?.HasRelic("relic_powder_horn") == true)
                cooldown *= data.Trial.hornCooldown;
            nextVolleyTime = Time.timeAsDouble + cooldown;
            ClearAttackInput();
            HeroAnimClip clip = animator.HasClip(HeroAnimClip.CallVolley) ? HeroAnimClip.CallVolley :
                animator.HasClip(HeroAnimClip.RangedShot) ? HeroAnimClip.RangedShot : HeroAnimClip.Idle;
            SetAttackState(HeroCombatState.CallVolley, clip, lastFrame: clip == HeroAnimClip.Idle ? 0 : -1);
            var velocity = movement.Body.velocity;
            velocity.x = 0f;
            movement.Body.velocity = velocity;

            volleyFacingRight = movement.FacingRight;
            volleyWeaponId = rangedId;
            pendingVolleyWaves = Mathf.Max(1, volleySettings.navalVolleyWaveCount);
            nextWaveAt = Time.timeAsDouble;
            TickVolley(nextWaveAt);
            WaterShockwaveBus.RaiseHeavyImpact(0.22f, Vector2.up);
        }

        private void TickVolley(double now)
        {
            while (pendingVolleyWaves > 0 && now >= nextWaveAt)
            {
                pendingVolleyWaves--;
                nextWaveAt += Mathf.Max(0.01f, volleySettings.navalVolleyWaveIntervalSec);
                Vector2 origin = transform.position;
                float sign = volleyFacingRight ? 1f : -1f;
                var target = origin + Vector2.right * (sign * VolleyTargetDistance);
                float bestScore = float.PositiveInfinity;
                foreach (var candidate in FindObjectsByType<MonoBehaviour>(UnityEngine.FindObjectsSortMode.None))
                {
                    if (candidate is not INavalVolleyTarget enemy || candidate.gameObject.scene != gameObject.scene ||
                        !enemy.IsAlive)
                        continue;
                    Bounds bounds = enemy.BodyBounds;
                    float dx = bounds.center.x - origin.x;
                    if (dx * sign < -1.5f || dx * sign > 26f)
                        continue;

                    float score = Mathf.Abs(dx) + Mathf.Abs(bounds.center.y - origin.y) * 0.25f;
                    if (score >= bestScore)
                        continue;

                    bestScore = score;
                    target = new Vector2(bounds.center.x, bounds.min.y);
                }

                NavalArcherVolleyBus.RequestVolley(origin, volleyFacingRight, target, gameObject, volleyWeaponId,
                    explicitElevation: !float.IsPositiveInfinity(bestScore), scheduledWave: true);
            }
        }

        // The hit resolver reports a confirmed hit so missed swings do not trigger weapon hitstop.
        public void NotifyAttackHit()
        {
            if (isActiveAndEnabled)
                HeroCombatTime.HitstopFrames(this, GetHitstopFrames());
        }

        private void ReadAttackInput()
        {
            bool dashPressed;
            bool attackPressed;
            bool volleyPressed = false;
            bool bowPressed = false;
            if (movement.UsesSimulatedInput)
            {
                EndAim();
                movement.ConsumeSimulatedAttackInput(out dashPressed, out attackPressed);
            }
            else
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                dashPressed = keyboard != null &&
                    (keyboard.leftShiftKey.wasPressedThisFrame || keyboard.kKey.wasPressedThisFrame);
                attackPressed = (keyboard != null && keyboard.jKey.wasPressedThisFrame) ||
                    (mouse != null && mouse.leftButton.wasPressedThisFrame &&
                     IsPrimaryClickOverHud?.Invoke(mouse.position.ReadValue()) != true);
                volleyPressed = keyboard != null && keyboard.eKey.wasPressedThisFrame;
                bowPressed = keyboard != null && keyboard.uKey.wasPressedThisFrame;
                if (!bowPressed && !volleyPressed && ReadBowAim(mouse))
                    return;
                EndAim();
                if (keyboard != null && keyboard.tabKey.wasPressedThisFrame && vitals && !movement.MovementLocked)
                {
                    CycleMeleeWeapon();
                }
                ReadFervorInput(keyboard);
            }

            if (volleyPressed)
                TriggerNavalVolley();
            else if (bowPressed)
                TriggerBowShot();
            else if (dashPressed)
                TriggerDashAttack();
            else if (attackPressed)
                TriggerComboAttack();
        }

        private bool ReadBowAim(Mouse mouse)
        {
            if (!CanStartAttack() || (!aiming && (mouse == null || !mouse.rightButton.wasPressedThisFrame)))
                return false;

            bool released = mouse == null || mouse.rightButton.wasReleasedThisFrame || !mouse.rightButton.isPressed;
            aiming = true;
            movement.MoveSpeedMultiplier = 0.55f;
            if (!released)
                UpdateAimPose();

            Camera camera = Camera.main;
            bool hasCursor = mouse != null && camera && !Application.isBatchMode;
            Vector2 cursor = default;
            if (hasCursor)
            {
                Vector3 screen = mouse.position.ReadValue();
                screen.z = camera.WorldToScreenPoint(transform.position).z;
                cursor = camera.ScreenToWorldPoint(screen);
                if (cursor.x != transform.position.x)
                    movement.Face(cursor.x > transform.position.x);
            }

            Vector3 origin = GetBowOrigin();
            Vector2 direction = hasCursor ? (cursor - (Vector2)origin).normalized : Vector2.zero;
            if (direction == Vector2.zero)
                direction = movement.FacingRight ? Vector2.right : Vector2.left;

            if (released)
            {
                TriggerAimedBowShot(direction);
                EndAim();
            }
            else if (hasCursor)
            {
                DrawAim(origin, cursor, direction);
            }
            else if (aimPreview)
            {
                aimPreview.gameObject.SetActive(false);
            }
            return true;
        }

        private void UpdateAimPose()
        {
            bool aimWalking = movement.IsGrounded && Mathf.Abs(movement.HorizontalInput) > 0.05f &&
                animator.bowWalkAimFrames is { Length: > 0 } && animator.bowWalkAimFrames[0];
            if (aimWalking)
            {
                if (animator.CurrentClip != HeroAnimClip.BowWalkAim)
                    animator.PlayClip(HeroAnimClip.BowWalkAim, true);
            }
            else if (animator.CurrentClip != HeroAnimClip.RangedShot && animator.HasClip(HeroAnimClip.RangedShot))
            {
                int pose = Mathf.Max(0, BowReleaseFrame - 1);
                animator.PlayClip(HeroAnimClip.RangedShot, false, pose, pose);
            }
        }

        private void EndAim()
        {
            if (!aiming)
                return;

            aiming = false;
            if (movement)
                movement.MoveSpeedMultiplier = 1f;
            if (aimPreview)
                aimPreview.gameObject.SetActive(false);
            if (CurrentState != HeroCombatState.BowShot && animator &&
                (animator.CurrentClip == HeroAnimClip.RangedShot || animator.CurrentClip == HeroAnimClip.BowWalkAim))
                SyncLocomotion(force: true);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                EndAim();
        }

        private Transform CreateAimMark(Vector2 offset, Vector2 size)
        {
            if (!aimPixel)
            {
                aimPixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
                    Vector2.one * 0.5f, PixelsPerUnit, 0, SpriteMeshType.FullRect);
                aimPixel.hideFlags = HideFlags.HideAndDontSave;
            }
            var mark = new GameObject("Bow aim mark").AddComponent<SpriteRenderer>();
            mark.transform.SetParent(aimPreview, false);
            mark.transform.localPosition = offset / PixelsPerUnit;
            mark.transform.localScale = new Vector3(size.x, size.y, 1f);
            mark.sprite = aimPixel;
            mark.sortingLayerName = "PlayFront";
            mark.sortingOrder = 30;
            mark.color = new Color32(207, 231, 214, 222);
            return mark.transform;
        }

        private static Vector3 SnapAim(Vector3 p) => new Vector3(
            Mathf.Round(p.x * PixelsPerUnit) / PixelsPerUnit,
            Mathf.Round(p.y * PixelsPerUnit) / PixelsPerUnit, p.z);

        private void DrawAim(Vector3 origin, Vector2 cursor, Vector2 direction)
        {
            if (!aimPreview)
            {
                aimPreview = new GameObject("Bow aim preview").transform;
                aimPreview.SetParent(transform, false);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    CreateAimMark(Vector2.right * (3 * sign), new Vector2(2, 1));
                    CreateAimMark(Vector2.up * (3 * sign), new Vector2(1, 2));
                }
                for (int i = 0; i < aimDots.Length; i++)
                    aimDots[i] = CreateAimMark(Vector2.zero, Vector2.one);
            }

            aimPreview.position = SnapAim(new Vector3(cursor.x, cursor.y, origin.z));
            WeaponData rangedWeapon = GetEquippedRangedWeapon();
            float speed = (rangedWeapon != null && rangedWeapon.projectileSpeedPx > 0
                ? rangedWeapon.projectileSpeedPx
                : data.GetWeapon(HeroVitalsAndFervor.DefaultRangedWeaponId).projectileSpeedPx) / PixelsPerUnit;
            float span = Mathf.Min(Vector2.Distance(origin, cursor), speed * 0.4f);
            for (int i = 0; i < aimDots.Length; i++)
            {
                float distance = span * (i + 1) / (aimDots.Length + 1);
                float time = distance / Mathf.Max(speed, 0.01f);
                Vector2 offset = direction * distance + Vector2.down * (0.5f * HeroArrowBallistics.Gravity * time * time);
                aimDots[i].position = SnapAim(origin + (Vector3)offset);
            }
            aimPreview.gameObject.SetActive(true);
        }

        public void CycleMeleeWeapon()
        {
            if (!vitals && !TryGetComponent(out vitals))
                return;

            string current = vitals.EquippedMeleeWeaponId;
            string[] eraWeapons = current?.StartsWith("wep_e4_", System.StringComparison.Ordinal) == true
                ? new[] { "wep_e4_cavalry_saber", "wep_e4_bayonet_musket" }
                : current?.StartsWith("wep_e3_", System.StringComparison.Ordinal) == true
                ? new[] { KilijId, PartisanId, ZweihanderId }
                : !string.IsNullOrEmpty(current) && current.StartsWith("wep_e2_", System.StringComparison.Ordinal)
                    ? new[] { LongswordId, HalberdId, WarhammerId }
                    : new[] { HeroVitalsAndFervor.DefaultMeleeWeaponId, GladiusId, BronzeAxeId };

            RunStateService run = RunStateService.Active;
            var owned = new List<string>(eraWeapons.Length);
            foreach (string id in eraWeapons)
            {
                // A scene can be opened without a campaign service in editor previews.
                // In that case retain the old all-weapons preview behavior.
                if (run == null || run.OwnsWeapon(id))
                    owned.Add(id);
            }
            if (owned.Count == 0)
                return;

            int currentIndex = owned.IndexOf(current);
            vitals.EquippedMeleeWeaponId = owned[(currentIndex + 1 + owned.Count) % owned.Count];
            if (run?.State != null)
            {
                run.State.equippedMeleeWeaponId = vitals.EquippedMeleeWeaponId;
                run.Save();
            }
            RefreshWeapon();
        }

        private bool CanStartAttack()
        {
            return !HeroCombatTime.IsInHitstop && (CurrentState == HeroCombatState.Idle ||
                CurrentState == HeroCombatState.Run || CurrentState == HeroCombatState.Jump ||
                (CurrentState == HeroCombatState.CallVolley && animator.IsFinished));
        }

        private void StartCombo(int step)
        {
            int clipLength = animator.GetClipLength(HeroAnimClip.Combo30);
            int firstFrame = clipLength <= 12 && comboStepCount > 1 ? 0 : GetComboBoundary(clipLength, step);
            int lastFrame = clipLength <= 12 && comboStepCount > 1
                ? Mathf.Max(0, clipLength - 1)
                : Mathf.Max(firstFrame, GetComboBoundary(clipLength, step + 1) - 1);
            int cancelPct = equippedMelee?.id == LongswordId ? 32 : (equippedMelee?.id == WarhammerId ? 58 : 45);
            comboHitAtFrame = firstFrame + Mathf.Max(0, lastFrame - firstFrame) / 3;
            int rawCancel = firstFrame + Mathf.Max(2, (lastFrame - firstFrame) * cancelPct / 100);
            // Always guarantee >= 2 active slash frames after comboHitAtFrame before recovery cancel opens!
            comboCancelAtFrame = Mathf.Min(lastFrame, Mathf.Max(comboHitAtFrame + 2, rawCancel));
            comboSwept = false;
            if (movement.HorizontalInput != 0f)
                movement.Face(movement.HorizontalInput > 0f);
            BeginSwing();
            PlaySwingSound(equippedMelee?.motionFamily == "Heavy" || step == comboStepCount - 1);
            SetAttackState((HeroCombatState)((int)HeroCombatState.Combo1 + step), HeroAnimClip.Combo30,
                firstFrame, lastFrame);

            float forwardImpulse = equippedMelee?.motionFamily switch
            {
                "Polearm" when equippedMelee.rangePx / PixelsPerUnit >= 3.5f && equippedMelee.forwardImpulse > 0f =>
                    equippedMelee.forwardImpulse,
                "Heavy" => 5.2f,
                "OneHand" => 4.5f,
                _ => 3.6f
            };
            movement.StartComboLunge(forwardImpulse);
        }

        private bool IsHeavySwing => equippedMelee?.motionFamily == "Heavy" ||
            (IsCombo && !HasNextComboStep) || CurrentState == HeroCombatState.JumpAttack;

        private void PlaySwingSound(bool heavy) => CombatEventBus.RaiseAttackSound(
            heavy ? CombatSound.SwingHeavy : CombatSound.SwingLight, equippedMelee);

        private int GetComboBoundary(int clipLength, int step)
        {
            if (clipLength == 16 && comboStepCount == 2 && step == 1)
                return 7; // The legacy two-hit clip includes two extra frames of final recovery.

            return step * clipLength / comboStepCount;
        }

        private void UpdateCombo()
        {
            int frame = animator.CurrentFrameIndex;
            if (frame >= comboHitAtFrame && (!comboSwept || frame <= comboCancelAtFrame))
            {
                comboSwept = true;
                if (SweepMelee())
                    return;
            }

            movement.JumpAllowedDuringAttack = RecoveryCancelOpen;
            double now = Time.timeAsDouble;
            if (RecoveryCancelOpen && now <= dashBufferedUntil && !movement.MovementLocked)
            {
                TriggerDashAttack();
                return;
            }

            if (!animator.IsFinished)
                return;

            if (HasNextComboStep && now <= comboBufferedUntil && !movement.MovementLocked)
            {
                comboBufferedUntil = double.NegativeInfinity;
                StartCombo(ComboIndex + 1);
            }
            else
            {
                ResumeLocomotion();
            }
        }

        private void OnJumped()
        {
            ResumeLocomotion();
        }

        private void StopDashLunge()
        {
            dashLunging = false;
            Vector2 velocity = movement.Body.velocity;
            velocity.x = 0f;
            movement.ApplyImpulseVelocity(velocity);
        }

        private void LandPlunge()
        {
            movement.ApplyImpulseVelocity(Vector2.zero);
            bool hit = SweepMelee();
            if (equippedMelee?.id == WarhammerId || equippedMelee?.motionFamily == "Heavy")
                TriggerWarhammerShockwave(2.05f);
            if (!hit)
                HeroCombatTime.Hitstop(this, rules.plungeWhiffHitstopSeconds);
            CurrentState = HeroCombatState.PlungeRecover;
            CombatEventBus.RaiseCombatSound(CombatSound.PlungeLand);
            int jumpLen = animator.GetClipLength(HeroAnimClip.JumpAttack);
            if (jumpLen >= 8)
                animator.PlayClip(HeroAnimClip.JumpAttack, false, jumpLen / 2, jumpLen - 1);
            float waveRadius = equippedMelee?.id == WarhammerId ? 11.0f : 8.5f;
            WaterShockwaveBus.EmitShockwave(transform.position.x, waveRadius, equippedMelee?.id == WarhammerId ? 1.35f : 1.15f);
            WaterShockwaveBus.RaiseHeavyImpact(equippedMelee?.id == WarhammerId ? 0.92f : 0.75f, Vector2.down);
        }

        private void TriggerWarhammerShockwave(float radius)
        {
            Vector2 center = heroCollider ? (Vector2)heroCollider.bounds.center : (Vector2)transform.position + Vector2.up * 0.8f;
            Collider2D[] overlaps = Physics2D.OverlapCircleAll(center, radius);
            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider2D col = overlaps[i];
                if (!col || col.gameObject == gameObject)
                    continue;
                Vector2 dir = ((Vector2)col.bounds.center - center);
                if (dir.sqrMagnitude < 0.001f)
                    dir = swingDirection;
                else
                    dir.Normalize();

                IWeakPointTarget wp = col.GetComponentInParent<IWeakPointTarget>();
                if (wp != null && wp.IsWeakPointActive)
                    wp.OnWeakPointTriggered(MechanismTriggerKind.WarhammerSlam, col.bounds.center, dir, gameObject);

                IInteractiveMechanism mech = col.GetComponentInParent<IInteractiveMechanism>();
                if (mech != null && mech.CanTrigger(MechanismTriggerKind.WarhammerSlam))
                    mech.TriggerMechanism(MechanismTriggerKind.WarhammerSlam, col.bounds.center, dir, gameObject);

                IDamageable dmgTarget = col.GetComponentInParent<IDamageable>();
                if (dmgTarget is Component comp && comp && comp.gameObject != gameObject && dmgTarget.IsAlive &&
                    hitTargets.Add(comp.GetInstanceID()))
                {
                    int shockDmg = Mathf.Max(8, Mathf.RoundToInt((equippedMelee?.baseDamage ?? 24) * 0.75f));
                    var shockPayload = new DamagePayload(shockDmg, 95, dir, rules.meleeKnockbackImpulse * 1.45f,
                        true, 6, 5, gameObject, true);
                    DamageResult res = dmgTarget.ApplyDamage(shockPayload);
                    CombatEventBus.RaisePlayerImpact(col.bounds.center, dir, res, true, equippedMelee);
                }
            }
        }

        private void SetAttackState(HeroCombatState state, HeroAnimClip clip, int firstFrame = 0, int lastFrame = -1)
        {
            CurrentState = state;
            movement.AttackMovementLocked = true;
            movement.JumpAllowedDuringAttack = false;
            animator.SetFacingRight(movement.FacingRight);
            animator.PlayClip(clip, false, firstFrame, lastFrame);
        }

        private void ResumeLocomotion()
        {
            if (dashLunging)
                StopDashLunge();

            movement.StopComboLunge();
            ClearAttackInput();
            movement.AttackMovementLocked = false;
            movement.JumpAllowedDuringAttack = false;
            SyncLocomotion();
        }

        private void ClearAttackInput()
        {
            comboBufferedUntil = double.NegativeInfinity;
            dashBufferedUntil = double.NegativeInfinity;
        }

        private void SyncLocomotion(bool force = false)
        {
            HeroCombatState state = HeroCombatState.Jump;
            if (movement.IsGrounded)
                state = movement.HorizontalInput == 0f ? HeroCombatState.Idle : HeroCombatState.Run;

            if (animator.CurrentClip == HeroAnimClip.Hurt && !animator.IsFinished)
                return;
            if (!force && state == CurrentState && animator.CurrentClip != HeroAnimClip.Hurt)
                return;

            CurrentState = state;
            switch (state)
            {
                case HeroCombatState.Jump:
                    animator.PlayClip(HeroAnimClip.Jump, false);
                    break;
                case HeroCombatState.Run:
                    animator.PlayClip(HeroAnimClip.Run, true);
                    break;
                default:
                    animator.PlayClip(HeroAnimClip.Idle, true);
                    break;
            }
        }

        private void ReadFervorInput(Keyboard keyboard)
        {
            if (!vitals || keyboard == null || movement.MovementLocked || HeroCombatTime.IsInHitstop)
                return;

            // Keep 1/2 reserved exclusively for Active Item slots in CombatHudController (no keybind overlap).
            if (keyboard.qKey.wasPressedThisFrame)
                vitals.TryCastHeal();
            else if (keyboard.rKey.wasPressedThisFrame)
                vitals.TryCastWeaponEnchant();
            else if (keyboard.cKey.wasPressedThisFrame)
                vitals.TryCastLinebreaker();
            else if (keyboard.vKey.wasPressedThisFrame)
                vitals.TryCastAresEdict();
        }

        private WeaponData GetEquippedRangedWeapon()
        {
            data ??= GameDataLoader.LoadAll();
            if (!vitals)
                TryGetComponent(out vitals);
            string rangedId = vitals ? vitals.EquippedRangedWeaponId : HeroVitalsAndFervor.DefaultRangedWeaponId;
            return data.GetWeapon(rangedId) ?? data.GetWeapon(HeroVitalsAndFervor.DefaultRangedWeaponId);
        }

        private void RefreshWeapon()
        {
            data ??= GameDataLoader.LoadAll();
            if (!vitals)
                TryGetComponent(out vitals);
            if (!animator)
                TryGetComponent(out animator);
            if (!movesetLibrary)
                TryGetComponent(out movesetLibrary);

            string id = vitals ? vitals.EquippedMeleeWeaponId : HeroVitalsAndFervor.DefaultMeleeWeaponId;
            string rangedId = vitals ? vitals.EquippedRangedWeaponId : HeroVitalsAndFervor.DefaultRangedWeaponId;
            // Finish a committed move with the same weapon data and frame ranges it started with.
            if ((id != loadedMeleeId || rangedId != loadedRangedId || comboStepCount == 0) &&
                (CurrentState <= HeroCombatState.Jump ||
                    (CurrentState == HeroCombatState.CallVolley && (!animator || animator.IsFinished))))
            {
                equippedMelee = data.GetWeapon(id);
                loadedMeleeId = id;
                loadedRangedId = rangedId;
                int maxComboSteps = (int)HeroCombatState.Combo3 - (int)HeroCombatState.Combo1 + 1;
                comboStepCount = Mathf.Clamp(equippedMelee?.comboMultipliers?.Length ?? 1, 1, maxComboSteps);
                if (movesetLibrary && animator)
                    movesetLibrary.ApplyForWeapon(equippedMelee, data.GetWeapon(rangedId), animator);
            }

            if (animator)
            {
                float baseSpeed = equippedMelee != null && equippedMelee.attackSpeed > 0f ? equippedMelee.attackSpeed : 1f;
                animator.ComboSpeedMultiplier = baseSpeed * (vitals ? vitals.ActiveAttackSpeedMultiplier : 1f);
            }
        }

        private void BeginSwing()
        {
            hitTargets.Clear();
            awardedThisSwing = 0;
            swingDirection = movement.FacingRight ? Vector2.right : Vector2.left;
        }

        private int GetHitstopFrames()
        {
            var frames = equippedMelee?.hitstopFrames;
            if (frames == null || frames.Length == 0)
                return 0;

            int index;
            if (IsCombo)
                index = ComboIndex;
            else if (CurrentState == HeroCombatState.JumpAttack)
                index = frames.Length - 1;
            else if (CurrentState == HeroCombatState.DashAttack)
                index = 0;
            else
                return 0;

            return frames[Mathf.Min(index, frames.Length - 1)];
        }

        public static float EnemyReach(string family, float reach, float halfWidth) =>
            family == "OneHand" || family == "Heavy" ? reach + halfWidth : reach;

        private bool SweepMelee()
        {
            WeaponData weapon = equippedMelee;
            if (weapon == null || weapon.rangePx <= 0)
                return false;

            if (!enemyFilterInitialized)
            {
                enemyFilter = new ContactFilter2D { useTriggers = true };
                enemyFilter.SetLayerMask(LayerMask.GetMask("Enemy"));
                enemyFilterInitialized = true;
            }

            float range = weapon.rangePx / PixelsPerUnit;
            bool isWarhammer = weapon.id == WarhammerId;
            bool isHalberd = weapon.id == HalberdId;
            bool isLongsword = weapon.id == LongswordId;
            bool isFinisher = (IsCombo && !HasNextComboStep) || CurrentState == HeroCombatState.JumpAttack;
            if (isHalberd && (isFinisher || CurrentState == HeroCombatState.DashAttack))
                range *= 1.25f;
            Bounds bounds = heroCollider ? heroCollider.bounds : new Bounds(transform.position, Vector3.one);
            Vector2 origin = bounds.center;
            // Start the overlap at the chest so the thrust covers both point-blank and maximum reach.
            Vector2 center = origin + swingDirection * (range * 0.5f);
            Vector2 size = new Vector2(range, Mathf.Min(range, bounds.size.y));

            // Allow any melee swing to activate interactive world mechanisms (valves, chains, stake gates),
            // while reserving enemy weak-point melee triggers for Warhammer / Heavy finishers.
            {
                MechanismTriggerKind trig = isWarhammer ? MechanismTriggerKind.WarhammerSlam : MechanismTriggerKind.HeavyMelee;
                Collider2D[] mechHits = Physics2D.OverlapBoxAll(center, size, 0f);
                for (int m = 0; m < mechHits.Length; m++)
                {
                    Collider2D mc = mechHits[m];
                    if (!mc || mc.gameObject == gameObject) continue;
                    if (isWarhammer || isFinisher)
                    {
                        IWeakPointTarget wp = mc.GetComponentInParent<IWeakPointTarget>();
                        if (wp != null && wp.IsWeakPointActive)
                            wp.OnWeakPointTriggered(trig, mc.bounds.center, swingDirection, gameObject);
                    }
                    IInteractiveMechanism mech = mc.GetComponentInParent<IInteractiveMechanism>();
                    if (mech != null && mech.CanTrigger(trig) &&
                        mech.TriggerMechanism(trig, mc.bounds.center, swingDirection, gameObject))
                    {
                        CombatEventBus.RaisePlayerImpact(mc.bounds.center, swingDirection,
                            new DamageResult(true, false, false, false, false, 1), isWarhammer);
                        HeroCombatTime.HitstopFrames(this, 3);
                        WaterShockwaveBus.RaiseHeavyImpact(0.24f, swingDirection);
                    }
                }
            }

            // Blade reach begins at the forward edge of the body. Keep the inner edge at
            // the chest for contact hits, without extending the mechanism trigger box.
            if (heroCollider)
            {
                range = EnemyReach(weapon.motionFamily, range, bounds.extents.x);
                size.x = range;
                center = origin + swingDirection * (range * 0.5f);
            }
            int count = Physics2D.OverlapBox(center, size, 0f, enemyFilter, meleeHits);
            if (count == 0)
            {
                if (isWarhammer && IsCombo && !HasNextComboStep)
                    TriggerWarhammerShockwave(1.9f);
                return false;
            }

            float[] multipliers = weapon.comboMultipliers;
            float comboMultiplier = 1f;
            if (multipliers != null && multipliers.Length > 0)
            {
                int last = multipliers.Length - 1;
                if (IsCombo)
                    comboMultiplier = multipliers[Mathf.Min(ComboIndex, last)];
                else
                    comboMultiplier = CurrentState == HeroCombatState.JumpAttack ? multipliers[last] : multipliers[0];
            }
            int level = vitals ? vitals.MeleeUpgradeLevel : 0;
            float enchantMultiplier = vitals ? vitals.ActiveMeleeDamageMultiplier : 1f;
            int scaledDamage = WeaponUpgradeCalculator.ComputeScaledDamage(weapon, level, data.Weapons.blacksmithRules);
            int damage = Mathf.Max(1, Mathf.RoundToInt(scaledDamage * comboMultiplier * enchantMultiplier));
            bool dashOrPlunge = CurrentState == HeroCombatState.DashAttack || CurrentState == HeroCombatState.JumpAttack;
            bool hasLaurel = dashOrPlunge && RunStateService.Active != null && RunStateService.Active.HasRelic("relic_iron_laurel");
            float poiseMult = hasLaurel ? 1.25f : 1f;
            if (isWarhammer && isFinisher)
                poiseMult *= 1.9f;
            else if (isHalberd && isFinisher)
                poiseMult *= 1.45f;
            int poiseBreak = Mathf.RoundToInt(weapon.poiseBreak * poiseMult);
            bool breaksGuard = (isWarhammer && isFinisher) || (isHalberd && IsCombo && !HasNextComboStep);
            float knockback = rules.meleeKnockbackImpulse * (isWarhammer && isFinisher ? 1.45f : (isHalberd && isFinisher ? 1.25f : 1f));
            int bonusLaurelFervor = hasLaurel ? Mathf.RoundToInt(RunStateService.Active.GetRelicData("relic_iron_laurel")?.statValue ?? 15f) : 0;
            var payload = new DamagePayload(damage, poiseBreak, swingDirection, knockback,
                breaksGuard, weapon.fervorGainPerHit + bonusLaurelFervor, GetHitstopFrames(), gameObject, true);

            bool applied = false;
            for (int i = 0; i < count; i++)
            {
                if (!meleeHits[i])
                    continue;
                IDamageable target = meleeHits[i].GetComponentInParent<IDamageable>();
                if (target is not Component component || !component || !target.IsAlive ||
                    !hitTargets.Add(component.GetInstanceID()))
                    continue;

                Vector3 contact = meleeHits[i].ClosestPoint(origin + swingDirection * range);
                DamageResult result = target.ApplyDamage(payload);
                if (result.Applied || result.BlockedByShield)
                    MeleeConnected?.Invoke(target, CurrentState, weapon.id, IsCombo && !HasNextComboStep);
                bool heavy = IsHeavySwing;
                CombatEventBus.RaisePlayerImpact(contact, swingDirection, result, heavy, weapon);
                if (data.Trial != null && vitals && (result.Applied || result.BlockedByShield))
                {
                    float gain = weapon.fervorGainPerHit * vitals.RelicFervorGainMultiplier + bonusLaurelFervor;
                    int best = Mathf.Min(data.Trial.gainCap, Mathf.FloorToInt(gain * (result.BlockedByShield ? 0.5f : 1f) + 0.5f));
                    if (best > awardedThisSwing)
                    {
                        vitals.Fervor.AddPoints(best - awardedThisSwing);
                        awardedThisSwing = best;
                    }
                }
                if (result.BlockedByShield)
                {
                    movement.StopComboLunge();
                    movement.ApplyImpulseVelocity(new Vector2(-swingDirection.x * 1.6f, movement.Body.velocity.y));
                    movement.StartRecoilDecay();
                    HeroCombatTime.HitstopFrames(this, 2);
                    applied = true;
                    continue;
                }
                if (!result.Applied)
                    continue;

                applied = true;
                if (isLongsword)
                    swordFastCancelUntil = Time.timeAsDouble + 0.15;
                HeroCombatTime.HitstopFrames(this, Mathf.Max(GetHitstopFrames(), heavy ? 6 : 4));
                if (vitals && data.Trial == null)
                    vitals.Fervor.AddPoints(Mathf.Max(1, Mathf.RoundToInt(payload.FervorGainOnHit * vitals.RelicFervorGainMultiplier)));
                WaterShockwaveBus.RaiseHeavyImpact(heavy ? 0.38f : rules.meleeHitCameraShake, swingDirection);
            }

            if (isWarhammer && IsCombo && !HasNextComboStep)
                TriggerWarhammerShockwave(1.9f);

            return applied;
        }
    }
}

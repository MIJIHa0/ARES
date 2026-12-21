#nullable disable

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EpochOfWar.Player
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class HeroMovementController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 7f;
        [SerializeField, Min(0f)] private float acceleration = 65f;
        [SerializeField, Min(0f)] private float deceleration = 85f;
        [SerializeField, Min(0f)] private float jumpSpeed = 11f;
        [SerializeField, Range(0f, 1f)] private float jumpCutMultiplier = 0.45f;
        [SerializeField, Min(0f)] private float dropSpeed = 3f;
        [SerializeField] private LayerMask groundMask = Physics2D.DefaultRaycastLayers;
        [SerializeField] private Transform groundCheck = null;
        [SerializeField] private Vector2 groundCheckSize = new Vector2(0.65f, 0.16f);

        private const double JumpBufferSeconds = 0.12d;
        private const double CoyoteSeconds = 0.10d;

        private readonly Collider2D[] groundHits = new Collider2D[16];
        private Collider2D[] heroColliders;
        private Collider2D mainCollider;
        private Collider2D groundCollider;
        private Collider2D droppedPlatform;
        private double jumpBufferedUntil = double.NegativeInfinity;
        private double coyoteUntil = double.NegativeInfinity;
        private double jumpUngroundUntil = double.NegativeInfinity;
        private bool dropRequested;
        private bool jumpHeld;
        private bool canCutJump;
        private bool usesSimulatedInput;
        private bool simulatedDashPressed;
        private bool simulatedAttackPressed;
        private float comboLungeRemaining;
        private float comboLungeVelocity;
        private bool apexBonusUsedThisJump;
        private const float ComboLungeDuration = 0.07f;

        public bool IsGrounded { get; private set; }
        public bool FacingRight { get; private set; } = true;
        public float HorizontalInput { get; private set; }
        public Rigidbody2D Body { get; private set; }
        public bool MovementLocked { get; set; }
        public float BaseMoveSpeed => moveSpeed;
        public float BaseJumpSpeed => jumpSpeed;
        public float TerrainSpeedMultiplier { get; set; } = 1f;
        public float AirWindDriftX { get; set; } = 0f;

        internal bool UsesSimulatedInput => usesSimulatedInput;
        internal float MoveSpeedMultiplier { get; set; } = 1f;
        internal bool AttackMovementLocked { get; set; }
        internal bool JumpAllowedDuringAttack { get; set; }
        internal event Action Jumped;

        /// <summary>
        /// Adds a one-shot extra apex height (e.g. Acre heat plume +1.8u) during an ascending jump.
        /// Never stacks within the same jump and resets automatically on landing or disable.
        /// </summary>
        public bool ApplyApexBonusOnce(float extraHeight)
        {
            if (IsGrounded || apexBonusUsedThisJump || extraHeight <= 0f || !Body)
                return false;
            Vector2 vel = Body.velocity;
            if (vel.y <= 0.01f)
                return false;
            float g = Mathf.Abs(Physics2D.gravity.y * Mathf.Max(0.1f, Body.gravityScale));
            if (g < 0.01f)
                g = 17.794f;
            float currentRise = (vel.y * vel.y) / (2f * g);
            vel.y = Mathf.Sqrt(2f * g * (currentRise + extraHeight));
            Body.velocity = vel;
            canCutJump = false;
            apexBonusUsedThisJump = true;
            return true;
        }

        public void ResetApexBonus() => apexBonusUsedThisJump = false;

        private void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.interpolation = RigidbodyInterpolation2D.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        private void Start()
        {
            heroColliders = GetComponentsInChildren<Collider2D>(true);
            foreach (var collider in heroColliders)
            {
                if (!collider.isTrigger && collider.attachedRigidbody == Body)
                {
                    mainCollider = collider;
                    break;
                }
            }

            RefreshGrounding();
        }

        private void Update()
        {
            if(EpochOfWar.Core.CampaignShell.Paused)return;
            if (usesSimulatedInput)
                return;

            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                SetHorizontalInput(0f);
                jumpHeld = false;
                return;
            }

            bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
            bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
            SetHorizontalInput((right ? 1f : 0f) - (left ? 1f : 0f));

            jumpHeld = keyboard.spaceKey.isPressed || keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
            if (keyboard.spaceKey.wasPressedThisFrame)
                BufferJump(keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed);
            else if (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame)
                BufferJump(false);
            else if (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame)
                TriggerDropThrough();
        }

        private void FixedUpdate()
        {
            UpdateDroppedPlatform();
            RefreshGrounding();

            if (MovementLocked)
                return;

            Vector2 velocity = Body.velocity;
            if (comboLungeRemaining > 0f)
            {
                comboLungeRemaining = Mathf.Max(0f, comboLungeRemaining - Time.fixedDeltaTime);
                velocity.x = comboLungeVelocity * (comboLungeRemaining / ComboLungeDuration);
            }
            else if (!AttackMovementLocked)
            {
                float terrainMul = IsGrounded ? Mathf.Clamp(TerrainSpeedMultiplier, 0.25f, 2f) : 1f;
                float windDrift = IsGrounded ? 0f : AirWindDriftX;
                float targetSpeed = HorizontalInput * moveSpeed * MoveSpeedMultiplier * terrainMul + windDrift;
                float rate = HorizontalInput == 0f ? deceleration : acceleration;
                velocity.x = Mathf.MoveTowards(velocity.x, targetSpeed, rate * Time.fixedDeltaTime);
            }

            if (IsGrounded)
                apexBonusUsedThisJump = false;

            bool jumped = false;
            if ((!AttackMovementLocked || JumpAllowedDuringAttack) && Time.timeAsDouble <= jumpBufferedUntil)
            {
                if (dropRequested)
                {
                    if (TryDropThrough())
                        velocity.y = -dropSpeed;

                    jumpBufferedUntil = double.NegativeInfinity;
                }
                else if (Time.timeAsDouble <= coyoteUntil)
                {
                    velocity.y = jumpSpeed;
                    canCutJump = true;
                    jumpUngroundUntil = Time.timeAsDouble + 0.08d;
                    ClearGrounding();
                    jumpBufferedUntil = double.NegativeInfinity;
                    jumped = true;
                }
            }

            if (canCutJump && !jumpHeld && velocity.y > 0f && !jumped)
            {
                velocity.y *= jumpCutMultiplier;
                canCutJump = false;
            }
            else if (velocity.y <= 0f)
            {
                canCutJump = false;
            }

            Body.velocity = velocity;
            if (jumped)
                Jumped?.Invoke();
        }

        private void OnDisable()
        {
            MoveSpeedMultiplier = 1f;
            TerrainSpeedMultiplier = 1f;
            AirWindDriftX = 0f;
            apexBonusUsedThisJump = false;
            RestorePlatformCollision();
            ClearGrounding();
            ClearSimulatedInput();
            StopComboLunge();
            jumpBufferedUntil = double.NegativeInfinity;
            jumpUngroundUntil = double.NegativeInfinity;
            canCutJump = false;
        }

        public void SetSimulatedInput(float moveX, bool jumpPressed, bool dashPressed, bool attackPressed)
        {
            usesSimulatedInput = true;
            SetHorizontalInput(Mathf.Clamp(moveX, -1f, 1f));
            jumpHeld = jumpPressed;
            if (jumpPressed)
                BufferJump(false);
            simulatedDashPressed |= dashPressed;
            simulatedAttackPressed |= attackPressed;
        }

        public void TriggerDropThrough()
        {
            if (groundCollider && IsOneWayPlatform(groundCollider))
                BufferJump(true);
        }

        public void ClearSimulatedInput()
        {
            if (usesSimulatedInput)
            {
                SetHorizontalInput(0f);
                jumpHeld = false;
                jumpBufferedUntil = double.NegativeInfinity;
            }

            usesSimulatedInput = false;
            simulatedDashPressed = false;
            simulatedAttackPressed = false;
        }

        public void ApplyImpulseVelocity(Vector2 velocity)
        {
            canCutJump = false;
            Body.velocity = velocity;
        }

        internal void Face(bool right) => FacingRight = right;

        internal void StartComboLunge(float speed)
        {
            comboLungeRemaining = ComboLungeDuration;
            comboLungeVelocity = FacingRight ? speed : -speed;
            ApplyImpulseVelocity(new Vector2(comboLungeVelocity, Body.velocity.y));
        }

        internal void StartRecoilDecay()
        {
            comboLungeRemaining = ComboLungeDuration;
            comboLungeVelocity = Body.velocity.x;
        }

        internal void StopComboLunge() => comboLungeRemaining = 0f;

        internal void ResetAfterTeleport()
        {
            StopComboLunge();
            RestorePlatformCollision();
            ClearGrounding();
            jumpBufferedUntil = double.NegativeInfinity;
            coyoteUntil = double.NegativeInfinity;
            jumpUngroundUntil = double.NegativeInfinity;
            dropRequested = false;
            canCutJump = false;
            simulatedDashPressed = false;
            simulatedAttackPressed = false;
        }

        internal void ConsumeSimulatedAttackInput(out bool dashPressed, out bool attackPressed)
        {
            dashPressed = simulatedDashPressed;
            attackPressed = simulatedAttackPressed;
            simulatedDashPressed = false;
            simulatedAttackPressed = false;
        }

        private void SetHorizontalInput(float moveX)
        {
            HorizontalInput = moveX;
            if (moveX != 0f && !MovementLocked && !AttackMovementLocked)
                FacingRight = moveX > 0f;
        }

        private void BufferJump(bool drop)
        {
            jumpBufferedUntil = Time.timeAsDouble + JumpBufferSeconds;
            dropRequested = drop;
        }

        private void RefreshGrounding()
        {
            groundCollider = null;
            bool allowSolidSlopeGround = Time.timeAsDouble >= jumpUngroundUntil && Body.velocity.y <= 7.5f;
            bool allowOneWayGround = Time.timeAsDouble >= jumpUngroundUntil && Body.velocity.y <= 0.15f;
            if (allowSolidSlopeGround)
            {
                Vector2 size = groundCheckSize;
                Vector2 center = Body.position;
                float feetY = center.y;
                if (mainCollider)
                {
                    Bounds bounds = mainCollider.bounds;
                    center.x = bounds.center.x;
                    feetY = bounds.min.y;
                    center.y = feetY;
                    if (!groundCheck)
                        size.x = Mathf.Min(size.x, bounds.size.x);
                }

                if (groundCheck)
                {
                    center = groundCheck.position;
                    if (!mainCollider)
                        feetY = center.y;
                }

                var filter = new ContactFilter2D { useTriggers = false };
                filter.SetLayerMask(groundMask.value == 0 ? Physics2D.DefaultRaycastLayers : groundMask.value);
                int hitCount = Physics2D.OverlapBox(center, size, 0f, filter, groundHits);
                for (int i = 0; i < hitCount; i++)
                {
                    var hit = groundHits[i];
                    if (hit.attachedRigidbody == Body || hit == droppedPlatform)
                        continue;

                    if (!IsOneWayPlatform(hit))
                    {
                        groundCollider = hit;
                        break;
                    }

                    if (allowOneWayGround && feetY + size.y * 0.5f >= hit.bounds.max.y)
                        groundCollider = hit;
                }
            }

            IsGrounded = groundCollider;
            if (IsGrounded)
                coyoteUntil = Time.timeAsDouble + CoyoteSeconds;
        }

        private static bool IsOneWayPlatform(Collider2D collider)
        {
            return collider.usedByEffector && collider.TryGetComponent<PlatformEffector2D>(out var effector)
                && effector.useOneWay;
        }

        public event System.Action DroppedThrough;
        private bool TryDropThrough()
        {
            if (!groundCollider || !mainCollider || droppedPlatform || !IsOneWayPlatform(groundCollider))
                return false;

            droppedPlatform = groundCollider;
            DroppedThrough?.Invoke();
            SetPlatformCollisionIgnored(true);
            canCutJump = false;
            ClearGrounding();
            return true;
        }

        private void UpdateDroppedPlatform()
        {
            if (!droppedPlatform)
                return;

            Bounds platformBounds = droppedPlatform.bounds;
            foreach (var collider in heroColliders)
            {
                if (collider && collider.enabled && !collider.isTrigger && collider.attachedRigidbody == Body)
                {
                    Bounds bounds = collider.bounds;
                    if (bounds.max.x > platformBounds.min.x && bounds.min.x < platformBounds.max.x
                        && bounds.max.y >= platformBounds.min.y)
                        return;
                }
            }

            RestorePlatformCollision();
        }

        private void RestorePlatformCollision()
        {
            if (droppedPlatform)
                SetPlatformCollisionIgnored(false);

            droppedPlatform = null;
        }

        private void SetPlatformCollisionIgnored(bool ignored)
        {
            foreach (var collider in heroColliders)
            {
                if (collider && !collider.isTrigger && collider.attachedRigidbody == Body)
                    Physics2D.IgnoreCollision(collider, droppedPlatform, ignored);
            }
        }

        private void ClearGrounding()
        {
            groundCollider = null;
            IsGrounded = false;
            coyoteUntil = double.NegativeInfinity;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Ember.Core;
using Ember.Data;
using Ember.World;

namespace Ember.Player
{
    /// <summary>
    /// Core 2D platformer movement for the Spirit: acceleration (7 u/s), 2.5 u variable jump with
    /// 0.1 s coyote time & 0.12 s jump buffer, safe solid ground return on gap falls (-1 Flame),
    /// dash physics override (4 u in 0.2 s, invincible), and Warden hit knockback/freeze (0.4 s)
    /// (SRS FR-MOV-01..04, FR-EN-04, 5.1).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class PlayerController2D : MonoBehaviour
    {
        public MovementConfig config;
        public LayerMask groundMask = ~0;
        public float killY = -4f;
        public SpriteRenderer facingSprite;

        public bool IsGrounded { get; private set; }
        public bool IsCrouching { get; private set; }
        public int Facing { get; private set; } = 1;
        public bool IsDashing => dashTimer > 0f;
        public bool IsInvincible => dashTimer > 0f || invincibilityTimer > 0f || ControlsLocked;
        public bool IsStunned => stunTimer > 0f;
        public bool ControlsLocked { get; set; }
        public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;

        public event Action OnFellIntoGap;
        public event Action OnJumped;

        Rigidbody2D rb;
        Collider2D col;
        Flame flame;
        FlameVisuals visuals;

        float baseGravityScale = 3f;
        float moveInput;
        bool crouchHeld;
        bool jumpHeld;
        bool isJumping;
        CapsuleCollider2D capsuleCol;
        BoxCollider2D boxCol;
        Vector2 standColSize;
        Vector2 standColOffset;
        float standBottomY;
        float coyoteTimer;
        float jumpBufferTimer;

        float dashTimer;
        float dashSpeed;
        float dashDir;

        float stunTimer;
        float invincibilityTimer;
        Vector2 lastSafePosition;
        MovingPlatform groundPlatform; // set by CheckGrounded when we stand on a moving platform

        readonly List<Collider2D> groundHits = new List<Collider2D>();
        ContactFilter2D groundFilter;

        float MoveSpeed => config != null ? config.moveSpeed : 7f;
        float CrouchSpeedMult => config != null ? config.crouchSpeedMultiplier : 0.45f;
        float CrouchHeightRatio => config != null ? config.crouchColliderHeightRatio : 0.56f;
        float GroundAccel => config != null ? config.groundAcceleration : 72f;
        float GroundDecel => config != null ? config.groundDeceleration : 86f;
        float AirAccel => config != null ? config.airAcceleration : 46f;
        float AirDecel => config != null ? config.airDeceleration : 28f;
        float JumpHeight => config != null ? config.jumpHeight : 2.5f;
        float FallGravMult => config != null ? config.fallGravityMultiplier : 1.6f;
        float JumpCutMult => config != null ? config.jumpCutMultiplier : 0.5f;
        float MaxFallSpeed => config != null ? config.maxFallSpeed : 20f;
        float CoyoteTime => config != null ? config.coyoteTime : 0.1f;
        float JumpBufferTime => config != null ? config.jumpBufferTime : 0.12f;
        float GroundCheckDepth => config != null ? config.groundCheckDepth : 0.1f;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
            capsuleCol = col as CapsuleCollider2D;
            boxCol = col as BoxCollider2D;
            if (capsuleCol != null)
            {
                standColSize = capsuleCol.size;
                standColOffset = capsuleCol.offset;
                standBottomY = standColOffset.y - standColSize.y * 0.5f;
            }
            else if (boxCol != null)
            {
                standColSize = boxCol.size;
                standColOffset = boxCol.offset;
                standBottomY = standColOffset.y - standColSize.y * 0.5f;
            }
            flame = GetComponent<Flame>();
            visuals = GetComponent<FlameVisuals>();
            if (facingSprite == null) facingSprite = GetComponentInChildren<SpriteRenderer>();

            baseGravityScale = config != null ? config.gravityScale : rb.gravityScale;
            rb.gravityScale = baseGravityScale;
            rb.constraints |= RigidbodyConstraints2D.FreezeRotation;

            groundFilter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = groundMask
            };
            lastSafePosition = rb.position;
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;

            bool canAct = !ControlsLocked && stunTimer <= 0f;
            moveInput = canAct ? EmberInput.MoveX : 0f;
            crouchHeld = canAct && EmberInput.CrouchHeld;
            jumpHeld = canAct && EmberInput.JumpHeld;

            if (canAct && EmberInput.JumpPressed)
                jumpBufferTimer = JumpBufferTime;
            else
                jumpBufferTimer = Mathf.Max(0f, jumpBufferTimer - Time.deltaTime);

            // Variable jump height on early button release (SRS FR-MOV-02)
            if (isJumping && !jumpHeld && rb.linearVelocity.y > 0f && !IsDashing)
            {
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, rb.linearVelocity.y * JumpCutMult);
                isJumping = false;
            }

            if (Mathf.Abs(moveInput) > 0.05f && !IsDashing)
                Facing = moveInput < 0f ? -1 : 1;

            if (facingSprite != null)
                facingSprite.flipX = Facing < 0;
        }

        void FixedUpdate()
        {
            if (!rb.simulated) return;

            float dt = Time.fixedDeltaTime;
            IsGrounded = CheckGrounded();

            // ride the moving platform: move with it by the same amount it moved
            if (groundPlatform != null && !isJumping)
                rb.position += groundPlatform.Delta;

            if (IsGrounded)
            {
                coyoteTimer = CoyoteTime;
                if (rb.linearVelocity.y <= 0.1f) isJumping = false;

                // Record safe ground only when both feet margins are solidly supported.
                // not on a moving platform though, it won't be there when we respawn
                if (groundPlatform == null && CheckSolidFootMargin())
                    lastSafePosition = rb.position;
            }
            else
            {
                coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
            }

            if (stunTimer > 0f) stunTimer -= dt;
            if (invincibilityTimer > 0f) invincibilityTimer -= dt;

            // Dash physics: crisp horizontal distance in fixed time, zero gravity (SRS FR-MOV-03)
            if (dashTimer > 0f)
            {
                dashTimer -= dt;
                rb.gravityScale = 0f;
                rb.linearVelocity = new Vector2(dashDir * dashSpeed, 0f);
                if (dashTimer <= 0f)
                {
                    rb.gravityScale = baseGravityScale;
                    rb.linearVelocity = new Vector2(dashDir * MoveSpeed * 0.6f, 0f);
                }
                return;
            }

            // Execute buffered jump with coyote time (SRS FR-MOV-02)
            if (jumpBufferTimer > 0f && coyoteTimer > 0f && !ControlsLocked && stunTimer <= 0f && (!IsCrouching || !HasCeilingAbove()))
            {
                SetCrouching(false);
                float g = Mathf.Abs(Physics2D.gravity.y) * baseGravityScale;
                float jumpVel = Mathf.Sqrt(2f * g * JumpHeight);
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpVel);
                isJumping = true;
                coyoteTimer = 0f;
                jumpBufferTimer = 0f;
                AudioManager.Play(SfxId.Jump, 0.72f, 0.07f);
                if (visuals != null) visuals.TriggerJumpStretch();
                OnJumped?.Invoke();
            }

            // Update grounded crouch state & hitbox height (keeps feet bottom anchored on ground!)
            bool wantCrouch = IsGrounded && !isJumping && !ControlsLocked && stunTimer <= 0f && crouchHeld;
            bool nextCrouch = wantCrouch || (IsCrouching && IsGrounded && HasCeilingAbove());
            SetCrouching(nextCrouch);

            // Horizontal acceleration / deceleration (SRS FR-MOV-01)
            if (stunTimer <= 0f)
            {
                float maxSpd = IsCrouching ? MoveSpeed * CrouchSpeedMult : MoveSpeed;
                float targetVx = moveInput * maxSpd;
                float rate = IsGrounded
                    ? (Mathf.Abs(targetVx) > 0.05f ? GroundAccel : GroundDecel)
                    : (Mathf.Abs(targetVx) > 0.05f ? AirAccel : AirDecel);
                float nextVx = Mathf.MoveTowards(rb.linearVelocity.x, targetVx, rate * dt);
                rb.linearVelocity = new Vector2(nextVx, rb.linearVelocity.y);
            }

            // Snappier falling arc + terminal velocity
            rb.gravityScale = rb.linearVelocity.y < -0.05f ? baseGravityScale * FallGravMult : baseGravityScale;
            if (rb.linearVelocity.y < -MaxFallSpeed)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, -MaxFallSpeed);

            // Gap fall rule (SRS FR-MOV-04): costs 1 Flame and returns to last solid ground
            if (rb.position.y < killY && !ControlsLocked)
                HandleFallIntoGap();
        }

        public void StartDash(int direction, float distance, float duration)
        {
            SetCrouching(false);
            dashDir = direction >= 0 ? 1f : -1f;
            Facing = direction >= 0 ? 1 : -1;
            dashTimer = Mathf.Max(0.05f, duration);
            dashSpeed = distance / dashTimer;
            isJumping = false;
            rb.gravityScale = 0f;
            rb.linearVelocity = new Vector2(dashDir * dashSpeed, 0f);
            if (visuals != null) visuals.TriggerDashStreak();
        }

        /// <summary>Applies Warden contact damage: -1 Flame, 0.4 s input freeze, knockback away (SRS FR-EN-04).</summary>
        public bool ApplyContactHit(Vector2 hazardWorldPos, int flameCost, float freezeSeconds, Vector2 knockback)
        {
            if (IsInvincible) return false;

            float dir = transform.position.x >= hazardWorldPos.x ? 1f : -1f;
            stunTimer = freezeSeconds;
            invincibilityTimer = config != null ? config.invincibilityAfterHit : 0.85f;
            dashTimer = 0f;
            isJumping = false;
            SetCrouching(false);
            rb.gravityScale = baseGravityScale;
            rb.linearVelocity = new Vector2(dir * knockback.x, knockback.y);

            AudioManager.Play(SfxId.Hurt, 0.95f, 0.04f);
            CameraFollow2D.Shake(0.24f, 0.22f);
            if (visuals != null) visuals.TriggerHurtFlash(invincibilityTimer);

            if (flame != null)
                flame.ForceSpend(flameCost);

            return true;
        }

        public void StopImmediately()
        {
            dashTimer = 0f;
            stunTimer = 0f;
            isJumping = false;
            SetCrouching(false);
            if (rb != null)
            {
                rb.gravityScale = baseGravityScale;
                rb.linearVelocity = Vector2.zero;
            }
        }

        public void TeleportTo(Vector3 worldPos)
        {
            StopImmediately();
            transform.position = worldPos;
            if (rb != null) rb.position = worldPos;
        }

        public void SetSafePosition(Vector2 worldPos)
        {
            lastSafePosition = worldPos;
        }

        public void SetPhysicsSimulated(bool simulated)
        {
            if (rb != null)
            {
                rb.simulated = simulated;
                if (simulated) rb.linearVelocity = Vector2.zero;
            }
        }

        void HandleFallIntoGap()
        {
            int cost = config != null ? config.gapFallFlameCost : 1;
            AudioManager.Play(SfxId.Hurt, 0.85f, 0.04f);
            CameraFollow2D.Shake(0.2f, 0.2f);
            OnFellIntoGap?.Invoke();

            if (flame != null && flame.Current - cost <= 0)
            {
                flame.ForceSpend(cost); // triggers RespawnManager extinguish routine
                return;
            }

            TeleportTo(lastSafePosition + Vector2.up * 0.2f);
            invincibilityTimer = 0.65f;
            if (visuals != null) visuals.TriggerHurtFlash(0.65f);
            if (flame != null) flame.ForceSpend(cost);
        }

        bool CheckGrounded()
        {
            groundPlatform = null;
            Bounds b = col.bounds;
            Vector2 center = new Vector2(b.center.x, b.min.y - GroundCheckDepth * 0.5f);
            Vector2 size = new Vector2(b.size.x * 0.86f, GroundCheckDepth);
            groundHits.Clear();
            int count = Physics2D.OverlapBox(center, size, 0f, groundFilter, groundHits);
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit == null || hit == col) continue;
                // Ignore one-way PlatformEffector2D ledges while jumping up through them or overlapping their underside
                if (hit.usedByEffector && (rb.linearVelocity.y > 0.25f || b.min.y < hit.bounds.max.y - 0.18f))
                    continue;
                groundPlatform = hit.GetComponent<MovingPlatform>();
                return true;
            }
            return false;
        }

        bool CheckSolidFootMargin()
        {
            Bounds b = col.bounds;
            float half = b.extents.x * 0.65f;
            Vector2 left = new Vector2(b.center.x - half, b.min.y - 0.05f);
            Vector2 right = new Vector2(b.center.x + half, b.min.y - 0.05f);
            bool hitL = Physics2D.Raycast(left, Vector2.down, 0.35f, groundMask).collider != null;
            bool hitR = Physics2D.Raycast(right, Vector2.down, 0.35f, groundMask).collider != null;
            return hitL && hitR;
        }

        void SetCrouching(bool active)
        {
            if (IsCrouching == active) return;
            IsCrouching = active;
            if (capsuleCol != null)
            {
                float h = active ? Mathf.Max(standColSize.x * 0.85f, standColSize.y * CrouchHeightRatio) : standColSize.y;
                capsuleCol.size = new Vector2(standColSize.x, h);
                capsuleCol.offset = new Vector2(standColOffset.x, standBottomY + h * 0.5f);
            }
            else if (boxCol != null)
            {
                float h = active ? standColSize.y * CrouchHeightRatio : standColSize.y;
                boxCol.size = new Vector2(standColSize.x, h);
                boxCol.offset = new Vector2(standColOffset.x, standBottomY + h * 0.5f);
            }
        }

        bool HasCeilingAbove()
        {
            if (standColSize.y <= 0.05f) return false;
            float crouchH = standColSize.y * CrouchHeightRatio;
            float extraH = standColSize.y - crouchH;
            if (extraH <= 0.05f) return false;

            float worldBottom = transform.position.y + standBottomY;
            Vector2 center = new Vector2(transform.position.x + standColOffset.x, worldBottom + crouchH + extraH * 0.5f);
            Vector2 size = new Vector2(standColSize.x * 0.8f, extraH * 0.88f);
            groundHits.Clear();
            int count = Physics2D.OverlapBox(center, size, 0f, groundFilter, groundHits);
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit == null || hit == col) continue;
                // One-way jump-through branches should never trap the player in a crouch
                if (hit.usedByEffector) continue;
                return true;
            }
            return false;
        }
    }
}

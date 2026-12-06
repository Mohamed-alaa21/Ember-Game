using UnityEngine;

namespace Ember.Data
{
    /// <summary>
    /// Tuning values for Spirit locomotion and jump feel (SRS 3.2, NFR-06).
    /// </summary>
    [CreateAssetMenu(fileName = "MovementConfig", menuName = "Ember/Configs/Movement Config")]
    public class MovementConfig : ScriptableObject
    {
        [Header("Horizontal (SRS FR-MOV-01)")]
        public float moveSpeed = 7f;
        public float groundAcceleration = 72f;
        public float groundDeceleration = 86f;
        public float airAcceleration = 46f;
        public float airDeceleration = 28f;

        [Header("Crouch")]
        [Range(0.1f, 1f)] public float crouchSpeedMultiplier = 0.45f;
        [Range(0.35f, 0.9f)] public float crouchColliderHeightRatio = 0.56f;

        [Header("Jump (SRS FR-MOV-02: 2.5 u, 0.1 s coyote, 0.12 s buffer)")]
        public float jumpHeight = 2.5f;
        public float gravityScale = 3f;
        public float fallGravityMultiplier = 1.6f;
        [Range(0f, 1f)] public float jumpCutMultiplier = 0.5f;
        public float maxFallSpeed = 20f;
        public float coyoteTime = 0.1f;
        public float jumpBufferTime = 0.12f;

        [Header("Ground Check & Hazards (SRS FR-MOV-04)")]
        public float groundCheckDepth = 0.1f;
        public int gapFallFlameCost = 1;

        [Header("Damage & Knockback (SRS FR-EN-04)")]
        public float contactFreezeDuration = 0.4f;
        public Vector2 knockbackVelocity = new Vector2(6.5f, 5.2f);
        public float invincibilityAfterHit = 0.85f;
    }
}

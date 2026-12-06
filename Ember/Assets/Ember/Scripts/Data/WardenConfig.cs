using UnityEngine;

namespace Ember.Data
{
    /// <summary>
    /// Tuning values for Obsidian Warden enemies (SRS 3.6, 5.2).
    /// Supports both standard (2 hits to dispel) and heavy Zone 4 variants (3 hits, FR-EN-06).
    /// </summary>
    [CreateAssetMenu(fileName = "WardenConfig", menuName = "Ember/Configs/Warden Config")]
    public class WardenConfig : ScriptableObject
    {
        [Header("Detection & Patrol (SRS FR-EN-02, FR-EN-03)")]
        public float detectionRadius = 3f;
        public float verticalDetectTolerance = 2.2f;
        public float patrolSpeed = 2.1f;

        [Header("Charge (SRS FR-EN-03: 2.5x patrol speed)")]
        public float chargeSpeedMultiplier = 2.5f;
        public float chargeTelegraphDuration = 0.18f;
        public float chargeOvershoot = 1.1f;
        public float maxChargeDuration = 1.4f;
        public float chargeCooldown = 1.1f;

        [Header("Reactions (SRS FR-LB-02, FR-FIRE-05..06)")]
        public float backAwaySpeed = 3.4f;
        public float backAwayDuration = 3f;
        public float staggerDuration = 2f;
        [Min(1)] public int hitsToDispel = 2;
        public float dispelDissolveDuration = 0.75f;

        [Header("Contact Damage (SRS FR-EN-04)")]
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.4f;
        public Vector2 knockbackVelocity = new Vector2(6.8f, 5.2f);

        [Header("Rewards")]
        [Tooltip("Flame health granted to the player when this Warden is dispelled (clamped to max Flame).")]
        [Min(0)] public int dispelFlameReward = 3;
    }
}

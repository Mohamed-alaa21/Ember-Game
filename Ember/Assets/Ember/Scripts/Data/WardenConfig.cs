using UnityEngine;

namespace Ember.Data
{
    // Tuning for the Obsidian Warden. The heavy zone 4 version just uses a different asset
    // with hitsToDispel = 3.
    [CreateAssetMenu(fileName = "WardenConfig", menuName = "Ember/Configs/Warden Config")]
    public class WardenConfig : ScriptableObject
    {
        [Header("Detection / Patrol")]
        public float detectionRadius = 3f;
        public float verticalDetectTolerance = 2.2f;
        public float patrolSpeed = 2.1f;

        [Header("Charge")]
        public float chargeSpeedMultiplier = 2.5f;
        public float chargeTelegraphDuration = 0.18f;
        public float chargeOvershoot = 1.1f;
        public float maxChargeDuration = 1.4f;
        public float chargeCooldown = 1.1f;

        [Header("Reactions")]
        public float backAwaySpeed = 3.4f;
        public float backAwayDuration = 3f;
        public float staggerDuration = 2f;
        [Min(1)] public int hitsToDispel = 2;
        public float dispelDissolveDuration = 0.75f;

        [Header("Contact Damage")]
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.4f;
        public Vector2 knockbackVelocity = new Vector2(6.8f, 5.2f);

        [Header("Rewards")]
        [Tooltip("Flame given back to the player when this warden is killed.")]
        [Min(0)] public int dispelFlameReward = 3;
    }
}

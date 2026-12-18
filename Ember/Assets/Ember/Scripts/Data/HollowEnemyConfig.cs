using UnityEngine;

namespace Ember.Data
{
    public enum HollowEnemyKind
    {
        AbyssKnight, // ranged orb + melee charge
        GreyWolf     // fast melee, usually paired with a knight
    }

    // Tuning values for the Zone 2 enemies (knight and wolf). Kept in an asset so they can be
    // tweaked without touching code (NFR-06).
    [CreateAssetMenu(fileName = "HollowEnemyConfig", menuName = "Ember/Configs/Hollow Enemy Config")]
    public class HollowEnemyConfig : ScriptableObject
    {
        [Header("Identity")]
        public HollowEnemyKind kind = HollowEnemyKind.AbyssKnight;

        [Header("Detection & Patrol")]
        public float detectionRadius = 4.2f;
        public float verticalDetectTolerance = 2.8f;
        public float patrolSpeed = 2.0f;

        [Header("Melee Charge / Lunge")]
        public float chargeSpeedMultiplier = 2.4f;
        public float chargeTelegraphDuration = 0.28f;
        public float chargeOvershoot = 1.25f;
        public float maxChargeDuration = 1.35f;
        public float chargeCooldown = 1.35f;

        [Header("Dark Orb (knight only)")]
        public bool canThrowDarkOrb = true;
        [Tooltip("Max distance the knight will throw from.")]
        public float orbThrowRange = 10.5f;
        [Tooltip("Closer than this and the knight goes for melee instead.")]
        public float orbMinRange = 2.6f;
        [Tooltip("Wind-up time before the orb is thrown.")]
        public float orbChargeDuration = 0.62f;
        public float orbCooldown = 2.9f;
        public float orbSpeed = 8.4f;
        public float orbMaxRange = 13.5f;
        public float orbHitRadius = 0.34f;
        [Tooltip("Flame lost when the orb hits.")]
        [Min(1)] public int orbFlameDamage = 3;
        [Tooltip("If the player has 3+ Flame, the orb can't take them below 1.")]
        public bool leaveOneFlameIfHealthy = true;

        [Header("Reactions")]
        public float backAwaySpeed = 3.2f;
        public float backAwayDuration = 3f;
        public float staggerDuration = 2.2f;
        [Min(1)] public int hitsToDispel = 2;
        public float dispelDissolveDuration = 0.8f;

        [Header("Contact Damage")]
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.4f;
        public Vector2 knockbackVelocity = new Vector2(6.8f, 5.2f);

        [Header("Reward")]
        [Tooltip("Flame given back on kill (capped at max).")]
        [Min(0)] public int dispelFlameReward = 3;
    }
}

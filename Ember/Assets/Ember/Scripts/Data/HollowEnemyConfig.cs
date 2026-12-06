using UnityEngine;

namespace Ember.Data
{
    public enum HollowEnemyKind
    {
        AbyssKnight, // knight_artorias (throws draining Black Orb + greatsword melee charge)
        GreyWolf     // great_grey_wolf_sif (fast agile quadruped hunter accompanying the Knight)
    }

    /// <summary>
    /// Tuning ScriptableObject for Zone 2 Hollow enemies: Abyss Knight (Artorias) and Great Grey Wolf (Sif)
    /// (SRS NFR-06: all combat & movement values live in data assets).
    /// </summary>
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

        [Header("Abyss Black Ball (Knight Ranged Attack)")]
        public bool canThrowDarkOrb = true;
        [Tooltip("Maximum distance at which the Knight stops to throw a Black Ball.")]
        public float orbThrowRange = 10.5f;
        [Tooltip("Closer than this the Knight prefers a melee greatsword lunge instead.")]
        public float orbMinRange = 2.6f;
        [Tooltip("Telegraph charge duration with the growing black orb in hand before release.")]
        public float orbChargeDuration = 0.62f;
        public float orbCooldown = 2.9f;
        public float orbSpeed = 8.4f;
        public float orbMaxRange = 13.5f;
        public float orbHitRadius = 0.34f;
        [Tooltip("Heavy Flame health drain when the Black Ball hits the player.")]
        [Min(1)] public int orbFlameDamage = 3;
        [Tooltip("If player has >= 3 Flame, leave at least 1 Flame (critical low health) instead of one-shotting from respawn.")]
        public bool leaveOneFlameIfHealthy = true;

        [Header("Reactions (Fireball & Light Burst)")]
        public float backAwaySpeed = 3.2f;
        public float backAwayDuration = 3f;
        public float staggerDuration = 2.2f;
        [Min(1)] public int hitsToDispel = 2;
        public float dispelDissolveDuration = 0.8f;

        [Header("Contact Damage")]
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.4f;
        public Vector2 knockbackVelocity = new Vector2(6.8f, 5.2f);

        [Header("Kill Flame Reward")]
        [Tooltip("Flame health gained when dispelling this enemy (clamped to max 10).")]
        [Min(0)] public int dispelFlameReward = 3;
    }
}

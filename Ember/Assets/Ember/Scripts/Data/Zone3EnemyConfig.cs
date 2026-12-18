using UnityEngine;

namespace Ember.Data
{
    public enum Zone3EnemyKind
    {
        HandTrap, // hides under the ground, hands come up
        MonsterPlant, // stays in place, bites and spits
        VampireFly // flies and swoops
    }

    // Numbers for the Zone 3 enemies (one asset per enemy type).
    [CreateAssetMenu(fileName = "Zone3EnemyConfig", menuName = "Ember/Configs/Zone 3 Enemy Config")]
    public class Zone3EnemyConfig : ScriptableObject
    {
        [Header("Identity")]
        public Zone3EnemyKind kind = Zone3EnemyKind.HandTrap;

        [Header("Detection & Patrol")]
        public float detectionRadius = 5.5f;
        public float verticalDetectTolerance = 3.2f;
        public float patrolSpeed = 2.4f;

        [Header("Attack / Trigger Timing")]
        public float triggerRadius = 1.65f;
        public float telegraphDuration = 0.40f;
        public float attackDuration = 0.82f;
        public float cooldownDuration = 1.9f;
        public float swoopSpeed = 6.8f;

        [Header("Spit (plant only)")]
        public bool canSpitVenom = false;
        public float spitRange = 9.6f;
        public float spitMinRange = 2.6f;
        public float spitSpeed = 7.8f;
        public float spitCooldown = 3.1f;
        [Min(1)] public int spitFlameDamage = 2;

        [Header("Reactions & Reward")]
        public float staggerDuration = 2.2f;
        public float suppressDuration = 3.2f;
        [Min(1)] public int hitsToDispel = 2;
        public float dispelDissolveDuration = 0.75f;
        [Min(0)] public int dispelFlameReward = 3;

        [Header("Contact Damage")]
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.45f;
        public Vector2 knockbackVelocity = new Vector2(6.4f, 5.4f);
    }
}

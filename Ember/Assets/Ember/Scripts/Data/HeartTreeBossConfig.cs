using UnityEngine;

namespace Ember.Data
{
    [CreateAssetMenu(fileName = "HeartTreeBossConfig", menuName = "Ember/Heart Tree Boss Config")]
    public class HeartTreeBossConfig : ScriptableObject
    {
        [Header("Identity")]
        public string bossTitle = "THE HOLLOW SOVEREIGN";
        public string bossSubtitle = "Last Warden of the Heart Tree";

        [Header("Health & Phases (in fireball hits)")]
        [Range(4, 20)] public int maxHits = 10;
        [Tooltip("Phase 2 starts at this HP")]
        public int phase2Threshold = 6;
        [Tooltip("Phase 3 starts at this HP (summons the wolf)")]
        public int phase3Threshold = 3;
        public int hitsPerStagger = 3;
        public float staggerDuration = 2.6f;
        [Tooltip("Flame the player gets when the boss staggers")]
        public int staggerFlameBonus = 2;

        [Header("Locomotion & Combat")]
        public float walkSpeed = 2.6f;
        public float chargeSpeed = 7.4f;
        public float chargeTelegraphDuration = 0.44f;
        public float leapHeight = 6.2f;
        public float leapDuration = 0.78f;
        public float orbChargeDuration = 0.62f;
        public float orbSpeed = 8.8f;
        public float shockwaveSpeed = 9.2f;
        public int orbFlameDamage = 2;
        public int shockwaveFlameDamage = 2;
        public int contactFlameCost = 1;
        public float contactFreezeDuration = 0.42f;
        public Vector2 knockbackVelocity = new Vector2(7.6f, 5.8f);

        [Header("Ember Help")]
        [Tooltip("Min Flame when respawning at the boss checkpoint")]
        public int minRetryFlame = 5;
        [Tooltip("If player Flame goes this low during the fight the tree drops an ember")]
        public int lowFlameAssistThreshold = 2;
        public float assistCooldown = 5.5f;
        public int maxAliveAssistEmbers = 2;
    }
}

using UnityEngine;

namespace Ember.Data
{
    /// <summary>
    /// Tuning values for Dash, Light Burst, Fireball, and Give a Spark (SRS 3.1, 3.4, 3.5, 3.7, 5.2).
    /// </summary>
    [CreateAssetMenu(fileName = "AbilityConfig", menuName = "Ember/Configs/Ability Config")]
    public class AbilityConfig : ScriptableObject
    {
        [Header("Dash (SRS FR-MOV-03: 4 u in 0.2 s, -1 Flame, invincible)")]
        public int dashCost = 1;
        public int minFlameForDash = 1;
        public float dashDistance = 4f;
        public float dashDuration = 0.2f;
        public float dashCooldown = 0.35f;

        [Header("Light Burst (SRS FR-LB-01..03: -1 Flame, 4 u wave, 3 s duration)")]
        public int burstCost = 1;
        public int minFlameForBurst = 1;
        public float burstRadius = 4f;
        public float burstEffectDuration = 3f;
        public float burstCooldown = 0.85f;

        [Header("Fireball (SRS FR-FIRE-01..06: 12 u/s, 8 u range, -1 Flame, min 2 Flame, 0.6 s cd)")]
        public int fireballCost = 1;
        public int minFlameForFireball = 2;
        public float fireballSpeed = 12f;
        public float fireballRange = 8f;
        public float fireballCooldown = 0.6f;
        public float fireballLightRadius = 1.5f;
        public float fireballStaggerDuration = 2f;
        public bool allowOnlyOneInFlight = true;
        [Tooltip("SRS FR-FIRE-11: allow aiming upward and diagonally with W/S or stick.")]
        public bool allowDirectionalAim = true;

        [Header("Give a Spark (SRS FR-OBJ-01: hold 1 s within 1 u, -2 Flame)")]
        public int sparkCost = 2;
        public int minFlameForSpark = 2;
        public float sparkHoldDuration = 1f;
        [Tooltip("Edge-to-center interaction distance in Unity units (SRS: 1 u).")]
        public float sparkInteractRadius = 1f;
    }
}

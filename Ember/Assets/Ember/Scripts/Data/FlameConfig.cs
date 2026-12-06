using UnityEngine;

namespace Ember.Data
{
    /// <summary>
    /// Tuning values for the Spirit's single resource, Flame (SRS 3.3, 5.2, NFR-06).
    /// </summary>
    [CreateAssetMenu(fileName = "FlameConfig", menuName = "Ember/Configs/Flame Config")]
    public class FlameConfig : ScriptableObject
    {
        [Header("Economy (SRS FR-FLM-01)")]
        [Min(1)] public int maxFlame = 10;
        [Min(0)] public int startFlame = 3;
        [Min(1)] public int respawnFlame = 3;
        [Min(1)] public int lowFlameThreshold = 2;

        [Header("Light2D Radius (SRS FR-FLM-02: Flame x 0.5 u eased over 0.3 s)")]
        [Tooltip("Outer Light2D radius gained per 1 Flame point (SRS: 0.5 u).")]
        public float radiusPerFlame = 0.5f;
        [Tooltip("Soft extra halo radius offset so 1 Flame still keeps the Spirit readable (NFR-04).")]
        public float baseMinimumRadius = 0.55f;
        [Tooltip("Duration in seconds to ease radius and scale when Flame changes.")]
        public float easeDuration = 0.3f;
        [Range(0.05f, 0.8f)] public float innerRadiusRatio = 0.32f;

        [Header("Visual Scaling & Brightness (SRS FR-FLM-05, NFR-05)")]
        public float minSpriteScale = 0.62f;
        public float maxSpriteScale = 1.48f;
        public float minLightIntensity = 0.65f;
        public float maxLightIntensity = 1.85f;
        public float flickerAmplitude = 0.08f;
        public float flickerSpeed = 6.5f;
        public Color lowFlameColor = new Color(1f, 0.44f, 0.16f, 1f);
        public Color midFlameColor = new Color(1f, 0.72f, 0.34f, 1f);
        public Color highFlameColor = new Color(1f, 0.90f, 0.58f, 1f);

        [Header("Warm Color Glimpse")]
        [Range(0f, 0.6f)] public float spiritColorGlimpse = 0.24f;

        public float ComputeTargetRadius(int flame)
        {
            if (flame <= 0) return 0f;
            return flame * radiusPerFlame;
        }
    }
}

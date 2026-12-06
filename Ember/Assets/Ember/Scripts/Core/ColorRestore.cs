using System.Collections.Generic;
using UnityEngine;

namespace Ember.Core
{
    /// <summary>
    /// Expands world-space radial color-restoration circles via global URP 2D shader arrays
    /// read by Ember/URP2D/Sprite-Lit-ColorRestore and Ember/URP2D/Warden-Lit (SRS 2.2, 5.1, 6.3).
    /// </summary>
    public class ColorRestore : MonoBehaviour
    {
        public const int MaxZones = 16;

        static readonly int PropCount = Shader.PropertyToID("_EmberRestoreCount");
        static readonly int PropZones = Shader.PropertyToID("_EmberRestoreZones");
        static readonly int PropGlobal = Shader.PropertyToID("_EmberGlobalRestore");
        static readonly int PropProgress = Shader.PropertyToID("_EmberZoneProgress");
        static readonly int PropSpirit = Shader.PropertyToID("_EmberSpiritPos");

        public static ColorRestore Instance { get; private set; }

        class ZoneCircle
        {
            public Vector2 center;
            public float targetRadius;
            public float currentRadius;
            public float duration;
            public float elapsed;
            public float edgeGlow;
            public bool permanentEdgeShimmer;
        }

        readonly List<ZoneCircle> activeZones = new List<ZoneCircle>();
        readonly Vector4[] gpuBuffer = new Vector4[MaxZones];

        float globalRestore;
        float targetGlobalRestore;
        float globalSpeed = 0.35f;
        float zoneProgress;
        float targetZoneProgress;
        Vector4 spiritPos;

        void Awake()
        {
            Instance = this;
            ResetAll();
        }

        void OnDestroy()
        {
            if (Instance == this)
                ResetGlobalsOnly();
        }

        public void ResetAll()
        {
            activeZones.Clear();
            globalRestore = 0f;
            targetGlobalRestore = 0f;
            zoneProgress = 0f;
            targetZoneProgress = 0f;
            PushToShader();
        }

        public static void ResetGlobalsOnly()
        {
            Shader.SetGlobalFloat(PropCount, 0f);
            Shader.SetGlobalFloat(PropGlobal, 0f);
            Shader.SetGlobalFloat(PropProgress, 0f);
            Shader.SetGlobalVector(PropSpirit, Vector4.zero);
        }

        /// <summary>Begins expanding a new circle of restored color from worldPos (e.g. awakened Dead Spirit or lit lantern).</summary>
        public void AddRestoreCircle(Vector2 worldPos, float targetRadius, float expandSeconds = 2.6f, bool subtleShimmer = false)
        {
            if (activeZones.Count >= MaxZones)
                activeZones.RemoveAt(0);

            activeZones.Add(new ZoneCircle
            {
                center = worldPos,
                targetRadius = Mathf.Max(0.5f, targetRadius),
                currentRadius = 0.2f,
                duration = Mathf.Max(0.2f, expandSeconds),
                elapsed = 0f,
                edgeGlow = 1f,
                permanentEdgeShimmer = subtleShimmer
            });
        }

        /// <summary>Immediately sets a restored circle (useful for editor previews and captures).</summary>
        public void AddImmediateCircle(Vector2 worldPos, float radius)
        {
            if (activeZones.Count >= MaxZones)
                activeZones.RemoveAt(0);

            activeZones.Add(new ZoneCircle
            {
                center = worldPos,
                targetRadius = radius,
                currentRadius = radius,
                duration = 1f,
                elapsed = 1f,
                edgeGlow = 0.08f
            });
            PushToShader();
        }

        /// <summary>Sets zone-wide Dead Spirit progress (0..1) so far parallax layers gradually regain color.</summary>
        public void SetZoneProgress(float fraction)
        {
            targetZoneProgress = Mathf.Clamp01(fraction);
        }

        /// <summary>Spreads full color across the entire map (SRS FR-OBJ-05 Heart Tree ending / zone finish).</summary>
        public void RestoreEntireMap(float durationSeconds = 3f)
        {
            targetGlobalRestore = 1f;
            globalSpeed = 1f / Mathf.Max(0.2f, durationSeconds);
        }

        /// <summary>Updates the Spirit's world position and Flame light radius for rim lighting and warm color glimpse.</summary>
        public static void SetSpiritLight(Vector2 worldPos, float lightRadius, float colorGlimpse)
        {
            Vector4 v = new Vector4(worldPos.x, worldPos.y, lightRadius, colorGlimpse);
            if (Instance != null) Instance.spiritPos = v;
            Shader.SetGlobalVector(PropSpirit, v);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < activeZones.Count; i++)
            {
                var z = activeZones[i];
                if (z.elapsed < z.duration)
                {
                    z.elapsed = Mathf.Min(z.duration, z.elapsed + dt);
                    float u = z.elapsed / z.duration;
                    // Smooth cubic ease-out so the wave bursts outward then settles poetically
                    float eased = 1f - Mathf.Pow(1f - u, 3f);
                    z.currentRadius = Mathf.Lerp(0.2f, z.targetRadius, eased);
                    z.edgeGlow = Mathf.Sin(u * Mathf.PI) * 1.15f + (1f - u) * 0.35f;
                }
                else
                {
                    z.currentRadius = z.targetRadius;
                    float floor = z.permanentEdgeShimmer ? 0.14f : 0.05f;
                    z.edgeGlow = Mathf.MoveTowards(z.edgeGlow, floor, dt * 0.6f);
                }
            }

            globalRestore = Mathf.MoveTowards(globalRestore, targetGlobalRestore, dt * globalSpeed);
            zoneProgress = Mathf.MoveTowards(zoneProgress, targetZoneProgress, dt * 0.32f);
            PushToShader();
        }

        void PushToShader()
        {
            int count = Mathf.Min(activeZones.Count, MaxZones);
            for (int i = 0; i < count; i++)
            {
                var z = activeZones[i];
                gpuBuffer[i] = new Vector4(z.center.x, z.center.y, z.currentRadius, z.edgeGlow);
            }
            for (int i = count; i < MaxZones; i++)
                gpuBuffer[i] = Vector4.zero;

            Shader.SetGlobalFloat(PropCount, count);
            Shader.SetGlobalVectorArray(PropZones, gpuBuffer);
            Shader.SetGlobalFloat(PropGlobal, globalRestore);
            Shader.SetGlobalFloat(PropProgress, zoneProgress);
            Shader.SetGlobalVector(PropSpirit, spiritPos);
        }
    }
}

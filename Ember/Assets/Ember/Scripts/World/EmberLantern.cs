using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;

namespace Ember.World
{
    /// <summary>
    /// Abandoned forest spirit lantern. Hitting it with a Fireball lights it permanently for the run,
    /// granting a fixed 3 u warm Light2D and a cozy restored-color pocket (SRS FR-FIRE-08, 4.3, 4.6, 5.1).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class EmberLantern : MonoBehaviour
    {
        public float litLightRadius = 3f;
        public float litRestoreRadius = 4.2f;
        public Light2D lanternLight;
        public SpriteRenderer flameGlowRenderer;
        public ParticleSystem sparkBurst;

        public bool IsLit { get; private set; }
        float phase;

        void Awake()
        {
            phase = Random.Range(0f, 6.28f);
            if (lanternLight != null) lanternLight.enabled = false;
            if (flameGlowRenderer != null) flameGlowRenderer.enabled = false;
        }

        public void Ignite()
        {
            if (IsLit) return;
            IsLit = true;
            AudioManager.Play(SfxId.LanternIgnite, 0.9f, 0.05f);

            if (lanternLight != null)
            {
                lanternLight.enabled = true;
                lanternLight.color = new Color(1f, 0.72f, 0.34f, 1f);
                lanternLight.pointLightOuterRadius = litLightRadius;
                lanternLight.pointLightInnerRadius = litLightRadius * 0.32f;
                lanternLight.intensity = 1.45f;
            }
            if (flameGlowRenderer != null)
                flameGlowRenderer.enabled = true;
            if (sparkBurst != null)
                sparkBurst.Emit(14);
            if (ColorRestore.Instance != null)
            {
                Vector2 center = lanternLight != null ? (Vector2)lanternLight.transform.position : (Vector2)transform.position;
                ColorRestore.Instance.AddRestoreCircle(center, litRestoreRadius, 1.4f, subtleShimmer: true);
            }
        }

        void Update()
        {
            if (!IsLit) return;
            float flick = 1f + Mathf.Sin(Time.time * 7.2f + phase) * 0.07f;
            if (lanternLight != null)
                lanternLight.intensity = 1.45f * flick;
            if (flameGlowRenderer != null)
                flameGlowRenderer.transform.localScale = Vector3.one * (0.48f * flick);
        }
    }
}

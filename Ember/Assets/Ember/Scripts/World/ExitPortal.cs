using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;

namespace Ember.World
{
    /// <summary>
    /// Zone exit portal arch leading down into the roots of Zone 2 (The Hollow).
    /// Displays diegetic floating rune orbs showing awakened Dead Spirits vs required,
    /// and unlocks only when all required Dead Spirits are awake (SRS FR-OBJ-03, 4.2).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class ExitPortal : MonoBehaviour
    {
        public SpriteRenderer archRenderer;
        public SpriteRenderer innerVortexRenderer;
        public SpriteRenderer[] spiritRuneOrbs;
        public Light2D portalLight;
        public ParticleSystem activeParticles;

        bool isOpen;

        public void UpdateProgress(int awakened, int required, bool open)
        {
            isOpen = open;
            if (spiritRuneOrbs != null)
            {
                for (int i = 0; i < spiritRuneOrbs.Length; i++)
                {
                    if (spiritRuneOrbs[i] == null) continue;
                    bool lit = i < awakened;
                    spiritRuneOrbs[i].color = lit
                        ? new Color(0.42f, 0.98f, 0.88f, 1f)
                        : new Color(0.28f, 0.32f, 0.38f, 0.6f);
                    spiritRuneOrbs[i].transform.localScale = Vector3.one * (lit ? 0.36f : 0.22f);
                }
            }

            if (archRenderer != null)
                archRenderer.color = open ? Color.white : new Color(0.62f, 0.66f, 0.72f, 0.92f);

            if (innerVortexRenderer != null)
                innerVortexRenderer.enabled = open;

            if (portalLight != null)
            {
                portalLight.intensity = open ? 2.1f : 0.25f + 0.2f * awakened;
                portalLight.pointLightOuterRadius = open ? 5.6f : 2.2f + 0.5f * awakened;
            }

            if (activeParticles != null)
            {
                var em = activeParticles.emission;
                em.rateOverTime = open ? 18f : 0f;
            }
        }

        void Update()
        {
            if (isOpen)
            {
                if (portalLight != null)
                    portalLight.intensity = 2.1f + Mathf.Sin(Time.time * 3.2f) * 0.28f;
                if (innerVortexRenderer != null)
                {
                    float pulse = 0.86f + Mathf.Sin(Time.time * 2.6f) * 0.08f;
                    innerVortexRenderer.color = new Color(0.42f, 0.98f, 0.88f, 0.42f + Mathf.Sin(Time.time * 3.5f) * 0.14f);
                    innerVortexRenderer.transform.localScale = new Vector3(1.5f * pulse, 2.3f * pulse, 1f);
                }
            }
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            if (!isOpen || !other.CompareTag("Player")) return;
            if (ZoneManager.Instance != null)
                ZoneManager.Instance.OnPlayerEnteredExitPortal();
        }
    }
}

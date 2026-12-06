using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;

namespace Ember.World
{
    /// <summary>
    /// Burnable obsidian thorn barrier. A single Fireball burns it away in 1 s, opening the path
    /// (SRS FR-FIRE-07, FR-FIRE-10, 5.1).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class ThornBarrier : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        public ParticleSystem burnParticles;
        public float burnDuration = 1f;

        public bool IsBurned { get; private set; }
        bool burning;

        public void Ignite()
        {
            if (burning || IsBurned) return;
            burning = true;
            AudioManager.Play(SfxId.ThornBurn, 0.95f, 0.03f);
            CameraFollow2D.Shake(0.14f, 0.25f);
            StartCoroutine(BurnRoutine());
        }

        IEnumerator BurnRoutine()
        {
            var lightGo = new GameObject("BurnLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            var burnLight = lightGo.AddComponent<Light2D>();
            burnLight.lightType = Light2D.LightType.Point;
            burnLight.color = new Color(1f, 0.45f, 0.1f, 1f);
            burnLight.pointLightOuterRadius = 3.2f;
            burnLight.intensity = 2.1f;

            if (burnParticles != null)
            {
                var em = burnParticles.emission;
                em.rateOverTime = 36f;
                burnParticles.Play();
            }

            Vector3 startScale = spriteRenderer != null ? spriteRenderer.transform.localScale : Vector3.one;
            Color emberColor = new Color(1f, 0.44f, 0.08f, 1f);
            float t = 0f;
            while (t < burnDuration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / burnDuration);
                if (spriteRenderer != null)
                {
                    Color c = Color.Lerp(Color.white, emberColor, Mathf.Clamp01(u * 2.2f));
                    c.a = 1f - u * u;
                    spriteRenderer.color = c;
                    float shrinkY = Mathf.Lerp(1f, 0.18f, u * u);
                    float jitterX = Mathf.Sin(Time.time * 40f) * (1f - u) * 0.04f;
                    spriteRenderer.transform.localScale = new Vector3(startScale.x, startScale.y * shrinkY, startScale.z);
                    spriteRenderer.transform.localPosition = new Vector3(jitterX, 0f, 0f);
                }
                burnLight.intensity = Mathf.Sin(u * Mathf.PI) * 2.6f;
                yield return null;
            }

            IsBurned = true;
            var col = GetComponent<Collider2D>();
            if (col != null) col.enabled = false;
            if (spriteRenderer != null) spriteRenderer.enabled = false;
            if (burnParticles != null)
            {
                var em = burnParticles.emission;
                em.rateOverTime = 0f;
            }
            Destroy(lightGo);
            Destroy(gameObject, 1.2f);
        }
    }
}

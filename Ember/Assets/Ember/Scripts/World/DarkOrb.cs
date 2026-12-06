using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Player;

namespace Ember.World
{
    /// <summary>
    /// Abyssal Black Ball thrown by Zone 2 Abyss Knights.
    /// Deals heavy Flame health drain on hit (dropping the player to critical low health),
    /// can be jumped over, dashed through (Dash grants invincibility), or shattered by Light Burst [Q].
    /// </summary>
    public class DarkOrb : MonoBehaviour
    {
        public SpriteRenderer orbRenderer;
        public SpriteRenderer outerAuraRenderer;
        public Light2D darkLight;
        public ParticleSystem trailParticles;
        public Sprite sparkSprite;
        public float hitRadius = 0.34f;

        static Material sharedBurstMat;

        Vector2 direction = Vector2.left;
        float speed = 8.4f;
        float maxRange = 13.5f;
        int flameDamage = 3;
        bool leaveOneIfHealthy = true;
        float traveled;
        bool launched;
        bool impacted;
        LayerMask groundMask;
        LayerMask playerMask;

        public void Launch(
            Vector2 dir, float spd, float range, float radius,
            int dmg, bool leaveOneFlameIfHealthy)
        {
            direction = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.left;
            speed = spd;
            maxRange = range;
            hitRadius = Mathf.Max(0.18f, radius);
            flameDamage = Mathf.Max(1, dmg);
            leaveOneIfHealthy = leaveOneFlameIfHealthy;
            traveled = 0f;
            launched = true;
            impacted = false;

            groundMask = LayerMask.GetMask(EmberLayers.Ground);
            playerMask = LayerMask.GetMask(EmberLayers.Player);
            if (trailParticles != null) trailParticles.Play();
        }

        void Update()
        {
            if (!launched || impacted) return;
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;

            float dt = Time.deltaTime;
            float step = speed * dt;

            // Animate spinning menacing black abyss sphere
            if (orbRenderer != null)
            {
                orbRenderer.transform.Rotate(0f, 0f, -340f * dt);
                float pulse = 1f + Mathf.Sin(Time.time * 18f) * 0.08f;
                orbRenderer.transform.localScale = Vector3.one * (0.95f * pulse);
            }
            if (outerAuraRenderer != null)
            {
                outerAuraRenderer.transform.Rotate(0f, 0f, 190f * dt);
                float ap = 1.15f + Mathf.Cos(Time.time * 14f) * 0.14f;
                outerAuraRenderer.transform.localScale = Vector3.one * ap;
            }
            if (darkLight != null)
                darkLight.intensity = 1.15f + Mathf.Sin(Time.time * 20f) * 0.25f;

            // 1) Check player impact along swept circle step
            int pMask = playerMask.value != 0 ? playerMask.value : ~0;
            var pHits = Physics2D.CircleCastAll(transform.position, hitRadius, direction, step, pMask);
            for (int i = 0; i < pHits.Length; i++)
            {
                var c = pHits[i].collider;
                if (c == null || !c.CompareTag("Player")) continue;

                var pc = c.GetComponentInParent<PlayerController2D>();
                var flame = c.GetComponentInParent<Flame>();
                if (pc == null || pc.IsInvincible || (flame != null && flame.IsExtinguished))
                    continue; // Dash invincibility cleanly dodges straight through the Black Ball!

                int finalDmg = flameDamage;
                if (leaveOneIfHealthy && flame != null && flame.Current >= 3 && flame.Current - finalDmg < 1)
                    finalDmg = flame.Current - 1; // Drop straight to critical 1/10 low health rather than unfair instant spawn death

                pc.ApplyContactHit(transform.position, finalDmg, 0.45f, new Vector2(7.6f, 5.4f));

                CameraFollow2D.Shake(0.24f, 0.28f);
                AudioManager.Play(SfxId.WardenStagger, 0.72f, 0.08f);
                Shatter(pHits[i].point, new Color(0.28f, 0.12f, 0.48f, 1f), 22);
                return;
            }

            // 2) Check solid ground collision
            if (groundMask.value != 0)
            {
                var gHit = Physics2D.CircleCast(transform.position, hitRadius * 0.65f, direction, step, groundMask);
                if (gHit.collider != null && !gHit.collider.isTrigger)
                {
                    Shatter(gHit.point, new Color(0.18f, 0.10f, 0.32f, 0.95f), 14);
                    return;
                }
            }

            transform.position += (Vector3)(direction * step);
            traveled += step;

            if (traveled >= maxRange)
                Shatter(transform.position, new Color(0.16f, 0.08f, 0.28f, 0.85f), 10);
        }

        /// <summary>Called when the player unleashes Light Burst [Q] within 4 u to purify/shatter the Black Ball!</summary>
        public void DispelByLightBurst()
        {
            if (impacted) return;
            AudioManager.Play(SfxId.FireballHit, 0.65f, 0.22f);
            Shatter(transform.position, new Color(0.75f, 0.92f, 1f, 1f), 18);
        }

        void Shatter(Vector2 point, Color burstColor, int count)
        {
            impacted = true;
            SpawnAbyssBurst(point, burstColor, count);
            Destroy(gameObject);
        }

        void SpawnAbyssBurst(Vector2 point, Color tint, int count)
        {
            var go = new GameObject("DarkOrbBurst");
            go.transform.position = new Vector3(point.x, point.y, -0.55f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.42f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 5.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startColor = tint;
            main.gravityModifier = 0.25f;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.16f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.05f, 0.03f, 0.09f), 0f),
                    new GradientColorKey(tint, 0.4f),
                    new GradientColorKey(new Color(0.02f, 0.01f, 0.04f), 1f)
                },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            col.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sortingLayerName = EmberLayers.SortFX;
            rend.sortingOrder = 19;
            if (sharedBurstMat == null)
            {
                sharedBurstMat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
                if (sparkSprite != null) sharedBurstMat.mainTexture = sparkSprite.texture;
            }
            rend.sharedMaterial = sharedBurstMat;

            ps.Emit(count);
            ps.Play();
            Destroy(go, 0.9f);
        }
    }
}

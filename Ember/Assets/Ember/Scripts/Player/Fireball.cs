using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.World;

namespace Ember.Player
{
    /// <summary>
    /// Ranged Fireball projectile: 12 u/s, 8 u range, carries 1.5 u Light2D for scouting.
    /// Hits Obsidian Wardens (stagger 2 s -> dispel), Thorn Barriers (burn in 1 s),
    /// Ember Lanterns (permanent 3 u light), and Ground terrain (sparks). Ignores Dead Spirits & Embers
    /// (SRS FR-FIRE-01..09, 5.1, 5.3).
    /// </summary>
    public class Fireball : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        public Light2D scoutLight;
        public ParticleSystem trailParticles;
        public Sprite sparkSprite;
        public float hitRadius = 0.26f;

        static Material sharedSparkMat;
        Vector2 direction = Vector2.right;
        float speed = 12f;
        float maxRange = 8f;
        float staggerDuration = 2f;
        float traveled;
        bool launched;
        bool impacted;
        LayerMask collisionMask;

        public void Launch(Vector2 dir, float spd, float range, float lightRadius, float staggerSec)
        {
            direction = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            speed = spd;
            maxRange = range;
            staggerDuration = staggerSec;
            traveled = 0f;
            launched = true;
            impacted = false;

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);

            if (scoutLight != null)
            {
                scoutLight.pointLightOuterRadius = lightRadius;
                scoutLight.pointLightInnerRadius = lightRadius * 0.28f;
            }

            // SRS 5.3: Projectile collides with Enemy, Ground, and Interactable only
            collisionMask = LayerMask.GetMask(EmberLayers.Enemy, EmberLayers.Ground, EmberLayers.Interactable);
            if (collisionMask.value == 0)
                collisionMask = ~LayerMask.GetMask(EmberLayers.Player);
        }

        void Update()
        {
            if (!launched || impacted) return;

            float step = speed * Time.deltaTime;
            // Sub-step circle cast prevents tunneling through thin walls or charging Wardens
            var hits = Physics2D.CircleCastAll(transform.position, hitRadius, direction, step, collisionMask);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D c = hits[i].collider;
                if (c == null || c.gameObject == gameObject) continue;
                if (c.CompareTag("Player")) continue;

                // SRS FR-FIRE-09: Does NOT affect Dead Spirits or Embers
                if (c.GetComponentInParent<DeadSpirit>() != null) continue;
                if (c.GetComponentInParent<EmberPickup>() != null) continue;
                if (c.GetComponentInParent<ExitPortal>() != null) continue;

                var warden = c.GetComponentInParent<WardenAI>();
                if (warden != null && warden.CurrentState != WardenState.Dispelled)
                {
                    warden.OnFireballHit(staggerDuration);
                    Dissipate(hits[i].point, new Color(1f, 0.72f, 0.28f, 1f), 14);
                    return;
                }

                var hollow = c.GetComponentInParent<HollowEnemyAI>();
                if (hollow != null && hollow.CurrentState != HollowEnemyState.Dispelled)
                {
                    hollow.OnFireballHit(staggerDuration);
                    Dissipate(hits[i].point, new Color(1f, 0.72f, 0.28f, 1f), 16);
                    return;
                }

                var z3 = c.GetComponentInParent<Zone3EnemyAI>();
                if (z3 != null && z3.CurrentState != Zone3EnemyState.Dispelled)
                {
                    z3.OnFireballHit(staggerDuration);
                    Dissipate(hits[i].point, new Color(1f, 0.72f, 0.28f, 1f), 16);
                    return;
                }

                var boss = c.GetComponentInParent<HeartTreeBossAI>();
                if (boss != null && !boss.IsDefeated)
                {
                    boss.OnFireballHit(staggerDuration);
                    Dissipate(hits[i].point, new Color(1f, 0.78f, 0.28f, 1f), 22);
                    return;
                }

                var thorns = c.GetComponentInParent<ThornBarrier>();
                if (thorns != null && !thorns.IsBurned)
                {
                    thorns.Ignite();
                    Dissipate(hits[i].point, new Color(1f, 0.48f, 0.14f, 1f), 16);
                    return;
                }

                var lantern = c.GetComponentInParent<EmberLantern>();
                if (lantern != null && !lantern.IsLit)
                {
                    lantern.Ignite();
                    Dissipate(hits[i].point, new Color(1f, 0.86f, 0.42f, 1f), 12);
                    return;
                }

                // Ignore non-solid story hint triggers
                if (c.isTrigger) continue;

                // Terrain hit -> dissipate with small spark effect (SRS FR-FIRE-09)
                Dissipate(hits[i].point, new Color(1f, 0.65f, 0.25f, 1f), 10);
                return;
            }

            transform.position += (Vector3)(direction * step);
            traveled += step;

            if (scoutLight != null)
                scoutLight.intensity = 1.65f + Mathf.Sin(Time.time * 28f) * 0.2f;

            if (traveled >= maxRange)
                Dissipate(transform.position, new Color(1f, 0.6f, 0.22f, 0.9f), 8);
        }

        void Dissipate(Vector2 point, Color sparkColor, int count)
        {
            impacted = true;
            AudioManager.Play(SfxId.FireballHit, 0.72f, 0.08f);
            SpawnImpactSparks(point, sparkColor, count);
            Destroy(gameObject);
        }

        void SpawnImpactSparks(Vector2 point, Color color, int count)
        {
            var go = new GameObject("FireballSparks");
            go.transform.position = point;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.35f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.startColor = color;
            main.gravityModifier = 0.55f;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.enabled = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.1f;

            var colOver = ps.colorOverLifetime;
            colOver.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.45f), new GradientColorKey(new Color(0.7f, 0.2f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var rend = ps.GetComponent<ParticleSystemRenderer>();
            rend.sortingLayerName = EmberLayers.SortFX;
            rend.sortingOrder = 18;
            if (sharedSparkMat == null)
            {
                sharedSparkMat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
                if (sparkSprite != null) sharedSparkMat.mainTexture = sparkSprite.texture;
            }
            rend.sharedMaterial = sharedSparkMat;

            ps.Emit(count);
            ps.Play();
            Destroy(go, 0.8f);
        }
    }
}

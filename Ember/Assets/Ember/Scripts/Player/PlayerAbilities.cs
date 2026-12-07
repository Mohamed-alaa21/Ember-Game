using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.World;

namespace Ember.Player
{
    /// <summary>
    /// Handles Dash, Fireball, and Light Burst input, Flame costs, cooldowns, and shockwave VFX
    /// (SRS FR-MOV-03, FR-FIRE-01..11, FR-LB-01..03, 5.1).
    /// </summary>
    [RequireComponent(typeof(PlayerController2D), typeof(Flame))]
    public class PlayerAbilities : MonoBehaviour
    {
        public AbilityConfig config;

        [Header("Unlock Flags")]
        public bool dashUnlocked = true;
        public bool fireballUnlocked = false;   // Unlocked at first Dead Spirit in Zone 1 (FR-FIRE-10)
        public bool lightBurstUnlocked = false; // Standard unlock in Zone 2; toggleable via F2 for playtests

        [Header("Prefabs & FX Sprites")]
        public Fireball fireballPrefab;
        public Sprite burstRingSprite;

        public float DashCooldownRemaining => Mathf.Max(0f, dashCooldownTimer);
        public float FireballCooldownRemaining => Mathf.Max(0f, fireballCooldownTimer);
        public float BurstCooldownRemaining => Mathf.Max(0f, burstCooldownTimer);

        PlayerController2D controller;
        Flame flame;
        FlameVisuals visuals;

        float dashCooldownTimer;
        float fireballCooldownTimer;
        float burstCooldownTimer;
        Fireball activeFireball;

        void Awake()
        {
            controller = GetComponent<PlayerController2D>();
            flame = GetComponent<Flame>();
            visuals = GetComponent<FlameVisuals>();
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;

            float dt = Time.deltaTime;
            if (dashCooldownTimer > 0f) dashCooldownTimer -= dt;
            if (fireballCooldownTimer > 0f) fireballCooldownTimer -= dt;
            if (burstCooldownTimer > 0f) burstCooldownTimer -= dt;

            if (EmberInput.DebugUnlockAbilitiesPressed)
            {
                dashUnlocked = true;
                fireballUnlocked = true;
                lightBurstUnlocked = true;
                Debug.Log("[Ember] Playtest unlock: Dash, Fireball, and Light Burst enabled.");
            }

            if (controller.ControlsLocked || controller.IsStunned || flame.IsExtinguished)
                return;

            if (dashUnlocked && EmberInput.DashPressed)
                TryDash();

            if (fireballUnlocked && EmberInput.FireballPressed)
                TryCastFireball();

            if (lightBurstUnlocked && EmberInput.LightBurstPressed)
                TryLightBurst();
        }

        public bool TryDash()
        {
            if (controller.IsDashing || dashCooldownTimer > 0f) return false;
            int cost = config != null ? config.dashCost : 1;
            int minF = config != null ? config.minFlameForDash : 1;
            if (!flame.TrySpend(cost, minF)) return false;

            float dist = config != null ? config.dashDistance : 4f;
            float dur = config != null ? config.dashDuration : 0.2f;
            dashCooldownTimer = config != null ? config.dashCooldown : 0.35f;

            controller.StartDash(controller.Facing, dist, dur);
            AudioManager.Play(SfxId.Dash, 0.9f, 0.05f);
            CameraFollow2D.Shake(0.08f, 0.1f);
            return true;
        }

        public bool TryCastFireball()
        {
            if (fireballPrefab == null || fireballCooldownTimer > 0f) return false;
            bool onlyOne = config == null || config.allowOnlyOneInFlight;
            if (onlyOne && activeFireball != null) return false;

            // SRS FR-FIRE-02: costs 1 Flame, requires Flame >= 2 so the Spirit can never extinguish itself!
            int cost = config != null ? config.fireballCost : 1;
            int minF = config != null ? config.minFlameForFireball : 2;
            if (!flame.TrySpend(cost, minF)) return false;

            fireballCooldownTimer = config != null ? config.fireballCooldown : 0.6f;

            Vector2 dir = ComputeFireballDirection();
            // Spawn right in front of Flame Princess's thrusting hands (lower when crouched!)
            float spawnY = controller.IsCrouching ? 0.22f : 0.58f;
            Vector3 spawnPos = transform.position + new Vector3(0f, spawnY, -0.55f) + (Vector3)(dir * 0.68f);
            Fireball fb = Instantiate(fireballPrefab, spawnPos, Quaternion.identity);
            fb.gameObject.SetActive(true);
            float spd = config != null ? config.fireballSpeed : 12f;
            float rng = config != null ? config.fireballRange : 8f;
            float lightR = config != null ? config.fireballLightRadius : 1.5f;
            float stag = config != null ? config.fireballStaggerDuration : 2f;
            fb.Launch(dir, spd, rng, lightR, stag);
            activeFireball = fb;

            AudioManager.Play(SfxId.Fireball, 0.92f, 0.05f);
            CameraFollow2D.Shake(0.09f, 0.1f);
            if (visuals != null) visuals.TriggerCastFlash(dir);
            return true;
        }

        Vector2 ComputeFireballDirection()
        {
            int face = controller.Facing >= 0 ? 1 : -1;
            bool diag = config == null || config.allowDirectionalAim;
            if (!diag) return new Vector2(face, 0f);

            float aimY = EmberInput.AimY;
            // Allow diagonal / upward shots when player deliberately holds S/Down or stick/Up while airborne
            if (aimY < -0.55f && !controller.IsGrounded)
                return new Vector2(face, -0.75f).normalized;
            if (aimY > 0.65f && !controller.IsGrounded)
                return new Vector2(Mathf.Abs(EmberInput.MoveX) > 0.25f ? face : 0f, 1f).normalized;

            return new Vector2(face, 0f);
        }

        /// <summary>SRS 3.5 (FR-LB-01..03): -1 Flame, 4 u wave, Wardens back away 3 s, hidden platforms reveal 3 s.</summary>
        public bool TryLightBurst()
        {
            if (burstCooldownTimer > 0f) return false;
            int cost = config != null ? config.burstCost : 1;
            int minF = config != null ? config.minFlameForBurst : 1;
            if (!flame.TrySpend(cost, minF)) return false;

            float radius = config != null ? config.burstRadius : 4f;
            float effectDur = config != null ? config.burstEffectDuration : 3f;
            burstCooldownTimer = config != null ? config.burstCooldown : 0.85f;

            Vector2 origin = transform.position;
            var hits = Physics2D.OverlapCircleAll(origin, radius);
            for (int i = 0; i < hits.Length; i++)
            {
                var w = hits[i].GetComponentInParent<WardenAI>();
                if (w != null)
                    w.OnLightBurst(origin, effectDur);

                var he = hits[i].GetComponentInParent<HollowEnemyAI>();
                if (he != null)
                    he.OnLightBurst(origin, effectDur);

                var z3 = hits[i].GetComponentInParent<Zone3EnemyAI>();
                if (z3 != null)
                    z3.OnLightBurst(origin, effectDur);

                var boss = hits[i].GetComponentInParent<HeartTreeBossAI>();
                if (boss != null)
                    boss.OnLightBurst(origin, effectDur);

                var hp = hits[i].GetComponentInParent<HiddenPlatform>();
                if (hp != null)
                    hp.Reveal(effectDur);
            }

            // Purify / shatter any incoming Abyssal Black Balls inside the Light Burst wave!
            var allOrbs = FindObjectsByType<DarkOrb>(FindObjectsSortMode.None);
            foreach (var orb in allOrbs)
            {
                if (orb != null && Vector2.Distance(origin, orb.transform.position) <= radius + 0.6f)
                    orb.DispelByLightBurst();
            }

            // Also reveal any disabled-collider HiddenPlatforms within 4 u
            var allHidden = FindObjectsByType<HiddenPlatform>(FindObjectsSortMode.None);
            foreach (var hp in allHidden)
            {
                if (Vector2.Distance(origin, hp.transform.position) <= radius + 0.5f)
                    hp.Reveal(effectDur);
            }

            AudioManager.Play(SfxId.LightBurst, 0.95f, 0.02f);
            CameraFollow2D.Shake(0.16f, 0.2f);
            if (visuals != null) visuals.TriggerLightBurstPose();
            StartCoroutine(SpawnBurstWaveVisual(origin, radius));
            return true;
        }

        IEnumerator SpawnBurstWaveVisual(Vector2 origin, float radius)
        {
            var go = new GameObject("LightBurstWave");
            go.transform.position = origin;

            SpriteRenderer sr = null;
            if (burstRingSprite != null)
            {
                sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = burstRingSprite;
                sr.sortingLayerName = EmberLayers.SortFX;
                sr.sortingOrder = 15;
                sr.color = new Color(1f, 0.92f, 0.65f, 0.9f);
            }

            var light2D = go.AddComponent<Light2D>();
            light2D.lightType = Light2D.LightType.Point;
            light2D.color = new Color(1f, 0.88f, 0.58f, 1f);
            light2D.intensity = 2.6f;
            light2D.pointLightInnerRadius = 0.2f;
            light2D.pointLightOuterRadius = 0.5f;

            float dur = 0.45f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float eased = 1f - Mathf.Pow(1f - u, 3f);
                float r = Mathf.Lerp(0.3f, radius, eased);
                if (sr != null)
                {
                    float sprSize = burstRingSprite.bounds.size.x;
                    float sc = sprSize > 0.01f ? (r * 2f) / sprSize : r * 2f;
                    go.transform.localScale = new Vector3(sc, sc, 1f);
                    sr.color = new Color(1f, 0.92f, 0.65f, (1f - u) * 0.92f);
                }
                light2D.pointLightOuterRadius = r * 1.15f;
                light2D.intensity = (1f - u) * 2.6f;
                yield return null;
            }

            Destroy(go);
        }
    }
}

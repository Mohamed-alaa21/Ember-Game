using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;

namespace Ember.Player
{
    /// <summary>
    /// Drives the player character's visuals (supports both the 3D flame_princess.glb model and
    /// 2D sprite sheet fallback), scaling, fiery glow brightness, smooth 3/4 left-right turn,
    /// squash-and-stretch, particle trails, and URP 2D Light2D radius (Flame x 0.5 u eased over 0.3 s)
    /// (SRS FR-FLM-02, FR-FLM-05, NFR-04, NFR-05).
    /// </summary>
    public class FlameVisuals : MonoBehaviour
    {
        static readonly int PropFlameLevel = Shader.PropertyToID("_FlameLevel");
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");

        [Header("References")]
        public Flame flame;
        public PlayerController2D controller;
        public Transform visualRoot;
        public float visualBaseY = -0.56f;

        [Header("3D Character Mode (flame_princess_highpole.glb skinned rig)")]
        public Transform modelYawRoot;
        public Renderer[] characterMeshes;
        public FlamePrincessAnimator rigAnimator;
        public float baseModelScale = 2.42f;
        [Tooltip("Y-rotation when facing right (3/4 hero profile toward camera). Facing left mirrors it.")]
        public float facingRightYaw = -54f;
        public float facingLeftYaw = 54f;
        public float turnSpeed = 16f;

        [Header("Optional 2D Sprite Fallback")]
        public SpriteRenderer spriteRenderer;
        public Sprite[] frames;
        public float idleFrameRate = 7.5f;
        public float runFrameRate = 11.5f;

        [Header("Glow, Lights & Particles")]
        public SpriteRenderer innerGlowRenderer;
        public Light2D flameLight;
        public Light2D coreSelfLight;
        public ParticleSystem trailParticles;
        public ParticleSystem burstParticles;

        MaterialPropertyBlock mpb;
        float easedRadius;
        float radiusStart;
        float radiusTarget;
        float radiusTimer;

        float easedScale;
        float easedIntensity;
        Color easedColor;

        float currentYaw;
        float animClock;
        float castFlashTimer;
        float hurtFlashTimer;
        float wakePulseTimer;
        bool extinguishing;
        float extinguishTimer;

        Vector2 squashScale = Vector2.one;
        float crouchVisualBlend;
        bool wasGrounded;

        FlameConfig Cfg => flame != null ? flame.config : null;
        bool Has3DModel => characterMeshes != null && characterMeshes.Length > 0;

        void Awake()
        {
            mpb = new MaterialPropertyBlock();
            currentYaw = facingRightYaw;
        }

        void Start()
        {
            if (flame == null) flame = GetComponent<Flame>();
            if (controller == null) controller = GetComponent<PlayerController2D>();
            if ((characterMeshes == null || characterMeshes.Length == 0) && modelYawRoot != null)
                characterMeshes = modelYawRoot.GetComponentsInChildren<Renderer>(true);
            if (rigAnimator == null && modelYawRoot != null)
                rigAnimator = modelYawRoot.GetComponentInChildren<FlamePrincessAnimator>(true);

            if (flame != null)
                flame.OnFlameChanged += OnFlameChanged;

            SyncImmediate();
        }

        void OnDestroy()
        {
            if (flame != null)
                flame.OnFlameChanged -= OnFlameChanged;
        }

        void SyncImmediate()
        {
            int cur = flame != null ? flame.Current : 3;
            radiusTarget = ComputeOuterRadius(cur);
            radiusStart = radiusTarget;
            easedRadius = radiusTarget;
            radiusTimer = 1f;
            easedScale = ComputeSpriteScale(cur);
            easedIntensity = ComputeIntensity(cur);
            easedColor = ComputeFlameColor(cur);
            extinguishing = cur <= 0;
            ApplyVisuals(cur);
        }

        void OnFlameChanged(int oldVal, int newVal, int maxVal)
        {
            radiusStart = easedRadius;
            radiusTarget = ComputeOuterRadius(newVal);
            radiusTimer = 0f;

            if (newVal > oldVal)
            {
                squashScale = new Vector2(1.16f, 1.18f);
                EmitBurst(12, new Color(1f, 0.88f, 0.45f, 1f), 2.5f);
            }
            else if (newVal < oldVal && newVal > 0)
            {
                squashScale = new Vector2(0.88f, 0.90f);
            }
        }

        public void TriggerCastFlash() => TriggerCastFlash(new Vector2(controller != null ? controller.Facing : 1f, 0f));

        public void TriggerCastFlash(Vector2 aimDir)
        {
            castFlashTimer = 0.22f;
            squashScale = new Vector2(1.14f, 0.92f);
            if (rigAnimator != null) rigAnimator.TriggerFireball(aimDir);
            EmitBurst(12, new Color(1f, 0.64f, 0.18f, 1f), 3.4f);
        }

        public void TriggerLightBurstPose()
        {
            castFlashTimer = 0.25f;
            squashScale = new Vector2(1.18f, 1.12f);
            if (rigAnimator != null) rigAnimator.TriggerLightBurst();
            EmitBurst(18, new Color(1f, 0.90f, 0.52f, 1f), 4.0f);
        }

        public void SetSparkChanneling(bool active, float progress)
        {
            if (rigAnimator != null) rigAnimator.SetSparkChanneling(active, progress);
        }

        public void TriggerHurtFlash(float duration = 0.65f)
        {
            hurtFlashTimer = duration;
            squashScale = new Vector2(0.84f, 1.18f);
            if (rigAnimator != null) rigAnimator.TriggerHurt();
            EmitBurst(16, new Color(1f, 0.42f, 0.14f, 1f), 4.2f);
        }

        public void TriggerJumpStretch()
        {
            squashScale = new Vector2(0.88f, 1.15f);
            if (rigAnimator != null) rigAnimator.TriggerJump();
            EmitBurst(6, new Color(1f, 0.78f, 0.35f, 0.9f), 1.9f);
        }

        public void TriggerDashStreak()
        {
            squashScale = new Vector2(1.20f, 0.88f);
            EmitBurst(14, new Color(1f, 0.75f, 0.28f, 1f), 3.8f);
        }

        public void PulseWakeBurst()
        {
            wakePulseTimer = 0.55f;
            squashScale = new Vector2(1.18f, 0.86f);
            if (rigAnimator != null) rigAnimator.TriggerLand();
            EmitBurst(24, new Color(1f, 0.86f, 0.44f, 1f), 3.8f);
        }

        public void PlayExtinguishEffect()
        {
            extinguishing = true;
            extinguishTimer = 0f;
            if (rigAnimator != null) rigAnimator.TriggerExtinguish();
            EmitBurst(26, new Color(0.75f, 0.65f, 0.58f, 0.85f), 2.6f);
        }

        public void ResetAfterRespawn()
        {
            extinguishing = false;
            extinguishTimer = 0f;
            hurtFlashTimer = 0f;
            castFlashTimer = 0f;
            squashScale = new Vector2(1.14f, 1.14f);
            if (rigAnimator != null) rigAnimator.ResetAfterRespawn();
            if (spriteRenderer != null) spriteRenderer.enabled = true;
            if (Has3DModel)
            {
                for (int i = 0; i < characterMeshes.Length; i++)
                    if (characterMeshes[i] != null) characterMeshes[i].enabled = true;
            }
            SyncImmediate();
            EmitBurst(18, new Color(1f, 0.84f, 0.45f, 1f), 2.8f);
        }

        void EmitBurst(int count, Color col, float speed)
        {
            if (burstParticles == null) return;
            var main = burstParticles.main;
            main.startColor = col;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            burstParticles.Emit(count);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            int cur = flame != null ? flame.Current : 3;

            // Ease Light2D radius over exactly easeDuration (0.3 s per SRS FR-FLM-02)
            float easeDur = Cfg != null ? Mathf.Max(0.05f, Cfg.easeDuration) : 0.3f;
            if (radiusTimer < 1f)
            {
                radiusTimer = Mathf.Min(1f, radiusTimer + dt / easeDur);
                float smooth = radiusTimer * radiusTimer * (3f - 2f * radiusTimer);
                easedRadius = Mathf.Lerp(radiusStart, radiusTarget, smooth);
            }
            else
            {
                easedRadius = radiusTarget;
            }

            easedScale = Mathf.Lerp(easedScale, ComputeSpriteScale(cur), dt * 9f);
            easedIntensity = Mathf.Lerp(easedIntensity, ComputeIntensity(cur), dt * 8f);
            easedColor = Color.Lerp(easedColor, ComputeFlameColor(cur), dt * 6f);
            squashScale = Vector2.Lerp(squashScale, Vector2.one, dt * 11f);

            if (castFlashTimer > 0f) castFlashTimer -= dt;
            if (hurtFlashTimer > 0f) hurtFlashTimer -= dt;
            if (wakePulseTimer > 0f) wakePulseTimer -= dt;

            if (controller != null)
            {
                if (!wasGrounded && controller.IsGrounded && controller.Velocity.y <= 0.5f)
                {
                    squashScale = new Vector2(1.14f, 0.88f);
                    if (rigAnimator != null) rigAnimator.TriggerLand();
                    AudioManager.Play(SfxId.Land, 0.45f, 0.08f);
                }
                wasGrounded = controller.IsGrounded;

                float targetYaw = controller.Facing >= 0 ? facingRightYaw : facingLeftYaw;
                currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, dt * turnSpeed);
            }

            if (extinguishing)
                extinguishTimer += dt;

            UpdateSpriteFrame(dt);
            ApplyVisuals(cur);
        }

        void UpdateSpriteFrame(float dt)
        {
            if (spriteRenderer == null || frames == null || frames.Length < 8) return;
            bool moving = controller != null && Mathf.Abs(controller.Velocity.x) > 0.35f;
            animClock += dt * (moving ? runFrameRate : idleFrameRate);
            int idx;
            if (castFlashTimer > 0f) idx = 7;
            else if (controller != null && controller.IsDashing) idx = 6;
            else if (controller != null && !controller.IsGrounded) idx = controller.Velocity.y >= 0f ? 4 : 5;
            else idx = Mathf.FloorToInt(animClock) % 4;
            spriteRenderer.sprite = frames[idx];
        }

        void ApplyVisuals(int curFlame)
        {
            float flickerAmp = Cfg != null ? Cfg.flickerAmplitude : 0.08f;
            float flickerSpd = Cfg != null ? Cfg.flickerSpeed : 6.5f;
            float flick = 1f + Mathf.Sin(Time.time * flickerSpd) * flickerAmp
                             + Mathf.Sin(Time.time * flickerSpd * 2.31f + 1.4f) * (flickerAmp * 0.45f);
            if (curFlame > 0 && curFlame <= 2)
                flick += Mathf.Sin(Time.time * 19f) * 0.08f;

            float extFactor = extinguishing ? Mathf.Clamp01(1f - extinguishTimer / 0.65f) : 1f;
            float wakeBoost = wakePulseTimer > 0f ? Mathf.Sin((wakePulseTimer / 0.55f) * Mathf.PI) * 0.55f : 0f;
            float maxF = flame != null ? Mathf.Max(1f, flame.Max) : 10f;
            float flameNorm = Mathf.Clamp01(curFlame / maxF);

            bool moving = controller != null && Mathf.Abs(controller.Velocity.x) > 0.35f;
            bool grounded = controller == null || controller.IsGrounded;
            bool dashing = controller != null && controller.IsDashing;
            bool crouching = controller != null && controller.IsCrouching;
            crouchVisualBlend = Mathf.Lerp(crouchVisualBlend, crouching ? 1f : 0f, 1f - Mathf.Exp(-16f * Time.deltaTime));

            if (visualRoot != null)
            {
                float s = (Has3DModel ? baseModelScale * Mathf.Lerp(0.88f, 1.14f, flameNorm) : easedScale) * extFactor;
                float crouchSx = Mathf.Lerp(1f, Has3DModel ? 1.07f : 1.24f, crouchVisualBlend);
                float crouchSy = Mathf.Lerp(1f, Has3DModel ? 0.74f : 0.62f, crouchVisualBlend);
                // When the 11-bone skinned animator drives real 3D lean/stride/bounce, keep outer root subtle
                float runTilt = rigAnimator != null
                    ? (controller != null ? Mathf.Clamp(-controller.Velocity.x * 0.45f, -4f, 4f) : 0f)
                    : (dashing ? (controller.Facing >= 0 ? -18f : 18f) : (controller != null ? Mathf.Clamp(-controller.Velocity.x * 1.55f, -11f, 11f) : 0f));
                float bob = 0f;
                if (grounded && rigAnimator == null)
                {
                    bob = moving
                        ? Mathf.Abs(Mathf.Sin(Time.time * 12.5f)) * (crouching ? 0.04f : 0.09f)
                        : Mathf.Sin(Time.time * 2.9f) * 0.045f + 0.04f;
                }
                visualRoot.localScale = new Vector3(s * squashScale.x * crouchSx, s * squashScale.y * crouchSy, s * crouchSx);
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, runTilt);
                visualRoot.localPosition = new Vector3(0f, visualBaseY + bob, -1.0f);
            }

            if (modelYawRoot != null)
            {
                float swayY = rigAnimator != null ? 0f : (moving ? Mathf.Sin(Time.time * 12.5f) * 7f : Mathf.Sin(Time.time * 1.9f) * 4f);
                modelYawRoot.localRotation = Quaternion.Euler(0f, currentYaw + swayY, 0f);
            }

            if (rigAnimator != null)
            {
                float vx = controller != null ? controller.Velocity.x : 0f;
                float vy = controller != null ? controller.Velocity.y : 0f;
                rigAnimator.TickPose(Time.deltaTime, vx, vy, grounded, dashing, flameNorm, crouching);
            }

            // Drive 3D FlamePrincess shader brightness & hit/cast flash
            if (Has3DModel && mpb != null)
            {
                float flash = 0f;
                if (castFlashTimer > 0f) flash = Mathf.Max(flash, castFlashTimer / 0.2f * 0.45f);
                if (hurtFlashTimer > 0f && Mathf.Sin(hurtFlashTimer * 44f) > 0f) flash = Mathf.Max(flash, 0.72f);

                float shaderLevel = Mathf.Clamp01(flameNorm * 1.15f + 0.15f) * extFactor + wakeBoost;
                for (int i = 0; i < characterMeshes.Length; i++)
                {
                    var mr = characterMeshes[i];
                    if (mr == null) continue;
                    mr.enabled = extFactor > 0.03f;
                    mr.GetPropertyBlock(mpb);
                    mpb.SetFloat(PropFlameLevel, shaderLevel);
                    mpb.SetFloat(PropHitFlash, flash);
                    mr.SetPropertyBlock(mpb);
                }
            }

            if (spriteRenderer != null)
            {
                bool blinkOff = hurtFlashTimer > 0f && Mathf.Sin(hurtFlashTimer * 44f) < -0.25f;
                Color tint = Color.Lerp(new Color(0.88f, 0.52f, 0.30f, 1f), Color.white, Mathf.Clamp01(curFlame / 5f));
                if (hurtFlashTimer > 0f && blinkOff) tint = new Color(1f, 0.85f, 0.72f, 0.35f);
                tint.a *= extFactor;
                spriteRenderer.color = tint;
            }

            if (innerGlowRenderer != null)
            {
                Color gc = easedColor;
                gc.a = Mathf.Clamp01((0.26f + 0.04f * curFlame + wakeBoost * 0.35f) * extFactor * flick);
                innerGlowRenderer.color = gc;
                float gs = (1.55f + curFlame * 0.20f + wakeBoost) * flick * extFactor;
                innerGlowRenderer.transform.localScale = new Vector3(gs, gs * 1.25f, 1f);
            }

            float finalOuter = Mathf.Max(0.01f, (easedRadius + wakeBoost * 1.6f) * flick * extFactor);
            if (flameLight != null)
            {
                float innerRatio = Cfg != null ? Cfg.innerRadiusRatio : 0.32f;
                flameLight.pointLightOuterRadius = finalOuter;
                flameLight.pointLightInnerRadius = finalOuter * innerRatio;
                flameLight.intensity = (easedIntensity + wakeBoost * 1.2f) * flick * extFactor;
                flameLight.color = easedColor;
            }

            if (coreSelfLight != null)
            {
                float minR = Cfg != null ? Cfg.baseMinimumRadius : 0.75f;
                coreSelfLight.pointLightOuterRadius = (curFlame > 0 ? minR + curFlame * 0.14f : 0.01f) * extFactor;
                coreSelfLight.intensity = (curFlame > 0 ? 1.05f : 0f) * extFactor;
            }

            if (trailParticles != null)
            {
                var em = trailParticles.emission;
                em.rateOverTime = curFlame > 0 && !extinguishing ? (5f + curFlame * 2.4f) : 0f;
            }

            float glimpse = Cfg != null ? Cfg.spiritColorGlimpse : 0.28f;
            float effectiveShaderLight = Mathf.Max(finalOuter, curFlame > 0 ? 1.8f : 0f);
            ColorRestore.SetSpiritLight(transform.position, effectiveShaderLight, curFlame > 0 ? glimpse : 0f);
        }

        float ComputeOuterRadius(int f)
        {
            if (f <= 0) return 0f;
            return Cfg != null ? Cfg.ComputeTargetRadius(f) : f * 0.5f;
        }

        float ComputeSpriteScale(int f)
        {
            if (f <= 0) return 0.25f;
            float t = Mathf.Clamp01((f - 1f) / Mathf.Max(1f, (flame != null ? flame.Max : 10) - 1f));
            float minS = Cfg != null ? Cfg.minSpriteScale : 0.66f;
            float maxS = Cfg != null ? Cfg.maxSpriteScale : 1.46f;
            return Mathf.Lerp(minS, maxS, t);
        }

        float ComputeIntensity(int f)
        {
            if (f <= 0) return 0f;
            float t = Mathf.Clamp01((f - 1f) / Mathf.Max(1f, (flame != null ? flame.Max : 10) - 1f));
            float minI = Cfg != null ? Cfg.minLightIntensity : 0.85f;
            float maxI = Cfg != null ? Cfg.maxLightIntensity : 2.15f;
            return Mathf.Lerp(minI, maxI, t);
        }

        Color ComputeFlameColor(int f)
        {
            if (Cfg == null) return new Color(1f, 0.72f, 0.35f, 1f);
            if (f <= Cfg.lowFlameThreshold) return Cfg.lowFlameColor;
            float t = Mathf.Clamp01((f - Cfg.lowFlameThreshold) / (float)Mathf.Max(1, Cfg.maxFlame - Cfg.lowFlameThreshold));
            return t < 0.5f
                ? Color.Lerp(Cfg.lowFlameColor, Cfg.midFlameColor, t * 2f)
                : Color.Lerp(Cfg.midFlameColor, Cfg.highFlameColor, (t - 0.5f) * 2f);
        }
    }
}

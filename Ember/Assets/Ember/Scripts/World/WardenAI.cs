using System.Collections;
using UnityEngine;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    public enum WardenState
    {
        Patrolling,
        Charging,
        BackingAway,
        Staggered,
        Dispelled
    }

    // Obsidian Warden (zone 1 enemy).
    // State machine: patrol -> charge when the player gets close, backs away from Light Burst,
    // staggers on fireball hits and gets dispelled after enough hits.
    // The procedural animation for the sprite rig (legs, torso, cloak, head, arm, sword) is in
    // WardenAI.Animation.cs (it also sets the Animator parameters when an Animator is used).
    [RequireComponent(typeof(Collider2D))]
    public partial class WardenAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");

        [Header("Data & Variant")]
        public WardenConfig config;
        [Tooltip("Zone 4 heavy version (3 hits instead of 2).")]
        public bool isHeavyVariant = false;

        [Header("Patrol Range")]
        public float minX;
        public float maxX;
        [Tooltip("The art faces left at scale.x = +1.")]
        public bool spriteFacesLeft = true;

        [Header("Unity Animator")]
        public Animator unityAnimator;
        public bool useUnityAnimator = true;

        static readonly int AnimState = Animator.StringToHash("State");
        static readonly int AnimTelegraph = Animator.StringToHash("Telegraph");
        static readonly int AnimIsAttacking = Animator.StringToHash("IsAttacking");
        static readonly int AnimIsKneeling = Animator.StringToHash("IsKneeling");
        static readonly int AnimSlash = Animator.StringToHash("Slash");

        bool UsingUnityAnimator => useUnityAnimator && unityAnimator != null && unityAnimator.runtimeAnimatorController != null;

        [Header("Rig Parts")]
        public Transform visualRoot;
        public Transform torsoPivot;
        public Transform headPivot;
        public Transform cloakPivot;
        public Transform armPivot;
        public Transform swordPivot;
        public Transform legFrontPivot;
        public Transform legBackPivot;
        public SpriteRenderer[] rigRenderers;
        public SpriteRenderer eyeGlintRenderer;
        public SpriteRenderer slashArcRenderer;

        [Header("Single Sprite Fallback")]
        public SpriteRenderer spriteRenderer;

        [Header("FX & Audio")]
        public SpriteRenderer freedSpiritRenderer;
        public ParticleSystem shatterParticles;
        public ParticleSystem dustParticles;
        public ParticleSystem slashSparks;
        public AudioSource humSource;

        public WardenState CurrentState { get; private set; } = WardenState.Patrolling;

        Collider2D bodyCol;
        PlayerController2D player;
        MaterialPropertyBlock mpb;

        // rest poses of the parts (local to visualRoot, facing left)
        Vector3 torsoBase, headBase, cloakBase, armBase, swordBase, legFBase, legBBase;
        bool hasRig;

        Vector3 spawnPos;
        int patrolDir = 1;
        float facing = -1f;

        // charge / slash
        float chargeTargetX;
        float chargeTelegraphTimer;
        float chargeElapsed;
        float chargeRecoveryTimer;
        float chargeCooldownTimer;
        bool hasSlashedThisCharge;
        float slashAnimTimer;      // > 0 during the slash
        float slashCooldownTimer;  // so it can slash again on a long charge
        float slashArcAlpha;

        // walk cycle
        float stridePhase;
        float lastStrideHalfStep;
        float smoothedSpeed;
        float prevWorldX;

        // smoothed values so the poses blend instead of snapping
        float curTorsoRot, curHeadRot, curCloakRot, curArmRot, curSwordRot, curLegFRot, curLegBRot;
        Vector3 curTorsoOff, curSwordOff, curLegFOff, curLegBOff;

        float backAwayTimer;
        float backAwayDir = 1f;

        float staggerTimer;
        int staggerHits;
        float hitFlash;
        float dispelProgress;
        bool hasCountedFreedThisLife;
        Coroutine dispelRoutine;

        const float SlashSwingDuration = 0.24f;
        const float ChargeRecoveryDuration = 0.26f;

        float TelegraphDur => Mathf.Max(0.24f, config.chargeTelegraphDuration); // shorter than this is unfair
        int HitsToDispel => isHeavyVariant ? 3 : config.hitsToDispel;
        int DispelFlameReward
        {
            get
            {
                int r = config.dispelFlameReward;
                // heavy one using the normal config gets +1 since it takes an extra hit
                if (isHeavyVariant && r > 0 && config.hitsToDispel < 3) r++;
                return r;
            }
        }

        void Awake()
        {
            if (config == null) Debug.LogError(name + ": WardenAI has no config", this);
            bodyCol = GetComponent<Collider2D>();
            mpb = new MaterialPropertyBlock();
            spawnPos = transform.position;
            prevWorldX = spawnPos.x;

            if (maxX <= minX)
            {
                minX = spawnPos.x - 3f;
                maxX = spawnPos.x + 3f;
            }

            if (unityAnimator == null && visualRoot != null)
                unityAnimator = visualRoot.GetComponent<Animator>();

            hasRig = torsoPivot != null && swordPivot != null && legFrontPivot != null && legBackPivot != null;
            if (hasRig)
            {
                torsoBase = torsoPivot.localPosition;
                if (headPivot != null) headBase = headPivot.localPosition;
                if (cloakPivot != null) cloakBase = cloakPivot.localPosition;
                if (armPivot != null) armBase = armPivot.localPosition;
                swordBase = swordPivot.localPosition;
                legFBase = legFrontPivot.localPosition;
                legBBase = legBackPivot.localPosition;
            }

            if (freedSpiritRenderer != null)
                freedSpiritRenderer.gameObject.SetActive(false);
            if (slashArcRenderer != null)
                slashArcRenderer.color = new Color(1f, 0.5f, 0.28f, 0f);
        }

        void Start()
        {
            player = FindFirstObjectByType<PlayerController2D>();
            if (humSource != null && AudioManager.Instance != null && AudioManager.Instance.wardenHum != null)
            {
                humSource.clip = AudioManager.Instance.wardenHum;
                humSource.loop = true;
                humSource.spatialBlend = 1f; // 3D sound
                humSource.Play();
            }
            UpdateShaderParams(0f, 0f, 0f, 0f);
        }

        public void RespawnWarden()
        {
            if (dispelRoutine != null)
            {
                StopCoroutine(dispelRoutine);
                dispelRoutine = null;
            }
            transform.position = spawnPos;
            prevWorldX = spawnPos.x;
            CurrentState = WardenState.Patrolling;
            patrolDir = 1;
            staggerHits = 0;
            staggerTimer = 0f;
            backAwayTimer = 0f;
            chargeCooldownTimer = 0f;
            chargeRecoveryTimer = 0f;
            slashAnimTimer = 0f;
            slashArcAlpha = 0f;
            hitFlash = 0f;
            dispelProgress = 0f;
            hasCountedFreedThisLife = false;

            if (bodyCol != null) bodyCol.enabled = true;
            SetBodyVisible(true);
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            if (slashArcRenderer != null) slashArcRenderer.color = new Color(1f, 0.5f, 0.28f, 0f);
            if (humSource != null && humSource.clip != null && !humSource.isPlaying)
                humSource.Play();
            UpdateShaderParams(0f, 0f, 0f, 0f);
        }

        void SetBodyVisible(bool visible)
        {
            if (rigRenderers != null && rigRenderers.Length > 0)
            {
                for (int i = 0; i < rigRenderers.Length; i++)
                    if (rigRenderers[i] != null) rigRenderers[i].enabled = visible;
            }
            if (spriteRenderer != null) spriteRenderer.enabled = visible;
            if (eyeGlintRenderer != null) eyeGlintRenderer.enabled = visible;
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 5.5f);
            if (chargeCooldownTimer > 0f) chargeCooldownTimer -= dt;
            if (slashCooldownTimer > 0f) slashCooldownTimer -= dt;
            if (slashAnimTimer > 0f) slashAnimTimer = Mathf.Max(0f, slashAnimTimer - dt);
            if (slashArcAlpha > 0f) slashArcAlpha = Mathf.Max(0f, slashArcAlpha - dt * 5.6f);

            if (humSource != null && AudioManager.Instance != null)
                humSource.volume = CurrentState == WardenState.Dispelled ? 0f : AudioManager.Instance.sfxVolume * 0.52f;

            switch (CurrentState)
            {
                case WardenState.Patrolling:
                    TickPatrol(dt);
                    break;
                case WardenState.Charging:
                    TickCharge(dt);
                    break;
                case WardenState.BackingAway:
                    TickBackAway(dt);
                    break;
                case WardenState.Staggered:
                    TickStagger(dt);
                    break;
                case WardenState.Dispelled:
                    break;
            }

            // use the real speed for the stride so the feet don't slide
            float dx = transform.position.x - prevWorldX;
            prevWorldX = transform.position.x;
            float instSpeed = Mathf.Abs(dx) / dt;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, instSpeed, dt * 12f);

            if (hasRig)
                AnimateArticulatedRig(dt, Mathf.Abs(dx));
            else
                AnimateFallbackSprite(dt);

            float stagGlow = CurrentState == WardenState.Staggered ? Mathf.Clamp01(0.58f + staggerHits * 0.25f) : 0f;
            float chgGlow = CurrentState == WardenState.Charging ? (chargeRecoveryTimer > 0f ? 0.35f : 1f) : 0f;
            UpdateShaderParams(hitFlash, stagGlow, chgGlow, dispelProgress);
        }

        void TickPatrol(float dt)
        {
            float x = transform.position.x + patrolDir * config.patrolSpeed * dt;
            if (x >= maxX) { x = maxX; patrolDir = -1; }
            else if (x <= minX) { x = minX; patrolDir = 1; }
            transform.position = new Vector3(x, transform.position.y, transform.position.z);
            facing = patrolDir;

            // player in range and not dashing -> start charge (FR-EN-03)
            if (chargeCooldownTimer <= 0f && player != null && !player.ControlsLocked && !player.IsDashing)
            {
                Vector2 diff = player.transform.position - transform.position;
                if (diff.magnitude <= config.detectionRadius && Mathf.Abs(diff.y) <= config.verticalDetectTolerance)
                {
                    float dir = diff.x >= 0f ? 1f : -1f;
                    facing = dir;
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + dir * config.chargeOvershoot, minX - 1.2f, maxX + 1.2f);
                    chargeTelegraphTimer = TelegraphDur;
                    chargeElapsed = 0f;
                    chargeRecoveryTimer = 0f;
                    hasSlashedThisCharge = false;
                    slashAnimTimer = 0f;
                    slashCooldownTimer = 0f;
                    CurrentState = WardenState.Charging;
                    AudioManager.Play(SfxId.WardenCharge, 0.92f, 0.04f);
                    if (slashSparks != null) slashSparks.Emit(6);
                }
            }
        }

        void TickCharge(float dt)
        {
            // 1. wind-up
            if (chargeTelegraphTimer > 0f)
            {
                chargeTelegraphTimer -= dt;
                if (player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) > 0.15f)
                        facing = dxP >= 0f ? 1f : -1f;
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + facing * config.chargeOvershoot, minX - 1.2f, maxX + 1.2f);
                }
                if (chargeTelegraphTimer <= 0f && dustParticles != null)
                    dustParticles.Emit(8);
                return;
            }

            // 3. short recovery after the charge
            if (chargeRecoveryTimer > 0f)
            {
                chargeRecoveryTimer -= dt;
                float skid = (chargeRecoveryTimer / ChargeRecoveryDuration) * config.patrolSpeed * 0.65f;
                float nx = Mathf.Clamp(transform.position.x + facing * skid * dt, minX - 1.4f, maxX + 1.4f);
                transform.position = new Vector3(nx, transform.position.y, transform.position.z);
                if (chargeRecoveryTimer <= 0f)
                {
                    CurrentState = WardenState.Patrolling;
                    chargeCooldownTimer = config.chargeCooldown;
                    patrolDir = transform.position.x > (minX + maxX) * 0.5f ? -1 : 1;
                }
                return;
            }

            // 2. run at the player
            chargeElapsed += dt;
            float speed = config.patrolSpeed * config.chargeSpeedMultiplier;
            float nextX = Mathf.MoveTowards(transform.position.x, chargeTargetX, speed * dt);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);

            // slash when close to the player or to the end of the charge
            float distToTarget = Mathf.Abs(chargeTargetX - nextX);
            float distToPlayer = player != null ? Mathf.Abs(player.transform.position.x - nextX) : 99f;
            if (slashCooldownTimer <= 0f && (distToPlayer <= 2.35f || (!hasSlashedThisCharge && distToTarget <= 1.75f)))
            {
                TriggerSwordSlash();
            }

            if (distToTarget <= 0.06f || chargeElapsed >= config.maxChargeDuration)
            {
                if (!hasSlashedThisCharge) TriggerSwordSlash();
                chargeRecoveryTimer = ChargeRecoveryDuration;
                if (dustParticles != null) dustParticles.Emit(6);
            }
        }

        void TriggerSwordSlash()
        {
            hasSlashedThisCharge = true;
            slashAnimTimer = SlashSwingDuration;
            slashCooldownTimer = 0.52f;
            slashArcAlpha = 1f;
            AudioManager.Play(SfxId.Dash, 0.65f, 0.14f); // reuse dash whoosh for now
            if (slashSparks != null) slashSparks.Emit(12);
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimSlash);
        }

        void TickBackAway(float dt)
        {
            backAwayTimer -= dt;
            float nextX = Mathf.Clamp(transform.position.x + backAwayDir * config.backAwaySpeed * dt, minX - 1.2f, maxX + 1.2f);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);
            facing = -backAwayDir;
            if (backAwayTimer <= 0f)
                CurrentState = WardenState.Patrolling;
        }

        void TickStagger(float dt)
        {
            staggerTimer -= dt;
            if (staggerTimer <= 0f)
            {
                staggerHits = 0;
                CurrentState = WardenState.Patrolling;
                chargeCooldownTimer = 0.6f;
            }
        }

        public void OnLightBurst(Vector2 burstOrigin, float duration)
        {
            if (CurrentState == WardenState.Dispelled) return;
            backAwayDir = transform.position.x >= burstOrigin.x ? 1f : -1f;
            backAwayTimer = duration;
            chargeRecoveryTimer = 0f;
            slashAnimTimer = 0f;
            hitFlash = 0.65f;
            CurrentState = WardenState.BackingAway;
        }

        public void OnFireballHit(float staggerDurationOverride)
        {
            if (CurrentState == WardenState.Dispelled) return;
            hitFlash = 1f;
            chargeRecoveryTimer = 0f;
            slashAnimTimer = 0f;

            if (CurrentState == WardenState.Staggered) staggerHits++;
            else staggerHits = 1;

            if (staggerHits >= HitsToDispel)
            {
                BeginDispel();
            }
            else
            {
                CurrentState = WardenState.Staggered;
                staggerTimer = config.staggerDuration;
                AudioManager.Play(SfxId.WardenStagger, 0.95f, 0.04f);
                CameraFollow2D.Shake(0.14f, 0.16f);
            }
        }

        void BeginDispel()
        {
            CurrentState = WardenState.Dispelled;
            if (bodyCol != null) bodyCol.enabled = false;
            if (humSource != null) humSource.Stop();
            AudioManager.Play(SfxId.WardenDispel, 1f, 0.02f);
            CameraFollow2D.Shake(0.22f, 0.28f);

            if (!hasCountedFreedThisLife)
            {
                hasCountedFreedThisLife = true;
                if (ZoneManager.Instance != null)
                    ZoneManager.Instance.RegisterWardenFreed();
                GrantDispelFlameReward();
            }
            if (shatterParticles != null)
                shatterParticles.Emit(26);

            dispelRoutine = StartCoroutine(DispelRoutine());
        }

        void GrantDispelFlameReward()
        {
            int reward = DispelFlameReward;
            if (reward <= 0) return;

            if (player == null)
                player = FindFirstObjectByType<PlayerController2D>();
            if (player == null) return;

            var flame = player.GetComponent<Flame>();
            if (flame == null || flame.IsExtinguished) return;

            if (flame.Add(reward))
            {
                AudioManager.Play(SfxId.Pickup, 0.9f, 0.06f);
                if (slashSparks != null)
                    slashSparks.Emit(14);
            }
        }

        IEnumerator DispelRoutine()
        {
            float dur = config.dispelDissolveDuration;
            float t = 0f;

            if (freedSpiritRenderer != null)
            {
                freedSpiritRenderer.gameObject.SetActive(true);
                freedSpiritRenderer.transform.localPosition = new Vector3(0f, 1.15f, 0f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, 0f);
            }

            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                dispelProgress = u;
                UpdateShaderParams(0f, 1f - u, 0f, dispelProgress);
                if (eyeGlintRenderer != null)
                    eyeGlintRenderer.color = new Color(1f, 0.4f, 0.2f, (1f - u) * 0.4f);

                if (freedSpiritRenderer != null)
                {
                    float sway = Mathf.Sin(u * Mathf.PI * 3f) * 0.28f;
                    freedSpiritRenderer.transform.localPosition = new Vector3(sway, 1.15f + u * 2.1f, 0f);
                    freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, Mathf.Sin(u * Mathf.PI * 0.85f) * 0.95f);
                }
                yield return null;
            }

            SetBodyVisible(false);

            float rise = 0f;
            float riseDur = 1.6f;
            while (rise < riseDur && freedSpiritRenderer != null)
            {
                rise += Time.deltaTime;
                float u = Mathf.Clamp01(rise / riseDur);
                float sway = Mathf.Sin((1f + u * 1.5f) * Mathf.PI * 2f) * 0.36f;
                freedSpiritRenderer.transform.localPosition = new Vector3(sway, 3.25f + u * 2.6f, 0f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, (1f - u) * 0.85f);
                yield return null;
            }

            if (freedSpiritRenderer != null)
                freedSpiritRenderer.gameObject.SetActive(false);
            dispelRoutine = null;
        }

        void OnTriggerStay2D(Collider2D other)
        {
            if (CurrentState == WardenState.Staggered || CurrentState == WardenState.Dispelled)
                return;
            if (!other.CompareTag("Player")) return;

            var pc = other.GetComponentInParent<PlayerController2D>();
            if (pc != null && !pc.IsInvincible)
                pc.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.65f, 0.35f, 0.95f, 0.8f);
            Gizmos.DrawLine(new Vector3(minX, transform.position.y + 0.2f, 0f), new Vector3(maxX, transform.position.y + 0.2f, 0f));
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.35f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up, config.detectionRadius);
        }
    }
}

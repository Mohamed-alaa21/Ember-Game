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

    /// <summary>
    /// Obsidian Warden shadow hunter with 5-state FSM (SRS 2.3, 3.6, 4.6, 5.1) AND
    /// realistic multi-part articulated animation: pumping walking/running legs with footstep dust,
    /// breathing hunching torso, billowing tattered cloak, watchful hood with blazing aggro eye glint,
    /// counter-swinging gauntlet arm, and pivoted rune-etched greatsword with overhead telegraph windup,
    /// sweeping chase slash swings, crescent slash trail arc, and glass-shatter dispel.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class WardenAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");

        [Header("Data & Variant")]
        public WardenConfig config;
        [Tooltip("SRS FR-EN-06: heavier Zone 4 variant takes 3 fireball hits to dispel.")]
        public bool isHeavyVariant = false;

        [Header("Patrol Range (SRS FR-EN-02)")]
        public float minX;
        public float maxX;
        [Tooltip("Source warden.png rig faces LEFT (-X) at scale.x = +1.")]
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

        [Header("Articulated Rig Parts (SRS 6.3 step 4)")]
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

        [Header("Legacy Single-Sprite Fallback")]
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

        // Cached rest positions for articulated joints (in visualRoot local space, facing LEFT)
        Vector3 torsoBase, headBase, cloakBase, armBase, swordBase, legFBase, legBBase;
        bool hasRig;

        Vector3 spawnPos;
        int patrolDir = 1;
        float facing = -1f;

        // Charge & sword-slash state
        float chargeTargetX;
        float chargeTelegraphTimer;
        float chargeElapsed;
        float chargeRecoveryTimer;
        float chargeCooldownTimer;
        bool hasSlashedThisCharge;
        float slashAnimTimer;      // > 0 while sweeping cleave downward!
        float slashCooldownTimer;  // allows follow-up cleave on long charges
        float slashArcAlpha;

        // Smooth locomotion phase
        float stridePhase;
        float lastStrideHalfStep;
        float smoothedSpeed;
        float prevWorldX;

        // Smoothed bone angles/positions for weighty organic transitions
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

        float DetectRadius => config != null ? config.detectionRadius : 3f;
        float VerticalTol => config != null ? config.verticalDetectTolerance : 2.2f;
        float PatrolSpeed => config != null ? config.patrolSpeed : 2.1f;
        float ChargeMult => config != null ? config.chargeSpeedMultiplier : 2.5f;
        float TelegraphDur => config != null ? Mathf.Max(0.24f, config.chargeTelegraphDuration) : 0.26f;
        float ChargeOvershoot => config != null ? config.chargeOvershoot : 1.35f;
        float MaxChargeDur => config != null ? config.maxChargeDuration : 1.55f;
        float ChargeCooldown => config != null ? config.chargeCooldown : 1.05f;
        float BackAwaySpeed => config != null ? config.backAwaySpeed : 3.4f;
        int HitsToDispel => isHeavyVariant ? 3 : (config != null ? config.hitsToDispel : 2);
        int DispelFlameReward => config != null
            ? (isHeavyVariant && config.dispelFlameReward > 0 && config.hitsToDispel < 3 ? config.dispelFlameReward + 1 : config.dispelFlameReward)
            : (isHeavyVariant ? 4 : 3);
        int ContactCost => config != null ? config.contactFlameCost : 1;
        float ContactFreeze => config != null ? config.contactFreezeDuration : 0.4f;
        Vector2 Knockback => config != null ? config.knockbackVelocity : new Vector2(6.8f, 5.2f);

        void Awake()
        {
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
                humSource.spatialBlend = 1f; // SRS FR-AUD-05: positional hum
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

            // Compute actual horizontal travel speed for realistic foot-synced stride phase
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
            float x = transform.position.x + patrolDir * PatrolSpeed * dt;
            if (x >= maxX) { x = maxX; patrolDir = -1; }
            else if (x <= minX) { x = minX; patrolDir = 1; }
            transform.position = new Vector3(x, transform.position.y, transform.position.z);
            facing = patrolDir;

            // SRS FR-EN-03: detect Spirit inside 3 u (when not dashing) -> wind up & charge at 2.5x patrol speed
            if (chargeCooldownTimer <= 0f && player != null && !player.ControlsLocked && !player.IsDashing)
            {
                Vector2 diff = player.transform.position - transform.position;
                if (diff.magnitude <= DetectRadius && Mathf.Abs(diff.y) <= VerticalTol)
                {
                    float dir = diff.x >= 0f ? 1f : -1f;
                    facing = dir;
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + dir * ChargeOvershoot, minX - 1.2f, maxX + 1.2f);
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
            // Phase 1: Readable overhead sword telegraph coil!
            if (chargeTelegraphTimer > 0f)
            {
                chargeTelegraphTimer -= dt;
                if (player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) > 0.15f)
                        facing = dxP >= 0f ? 1f : -1f;
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + facing * ChargeOvershoot, minX - 1.2f, maxX + 1.2f);
                }
                if (chargeTelegraphTimer <= 0f && dustParticles != null)
                    dustParticles.Emit(8); // push-off sprint burst!
                return;
            }

            // Phase 3: Brief weighty skid-stop recovery after finishing the lunge slash
            if (chargeRecoveryTimer > 0f)
            {
                chargeRecoveryTimer -= dt;
                float skid = (chargeRecoveryTimer / ChargeRecoveryDuration) * PatrolSpeed * 0.65f;
                float nx = Mathf.Clamp(transform.position.x + facing * skid * dt, minX - 1.4f, maxX + 1.4f);
                transform.position = new Vector3(nx, transform.position.y, transform.position.z);
                if (chargeRecoveryTimer <= 0f)
                {
                    CurrentState = WardenState.Patrolling;
                    chargeCooldownTimer = ChargeCooldown;
                    patrolDir = transform.position.x > (minX + maxX) * 0.5f ? -1 : 1;
                }
                return;
            }

            // Phase 2: Full-speed sprint chase + sweeping sword cleave!
            chargeElapsed += dt;
            float speed = PatrolSpeed * ChargeMult;
            float nextX = Mathf.MoveTowards(transform.position.x, chargeTargetX, speed * dt);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);

            // Trigger dramatic sword cleave when closing in on Flame Princess OR nearing target X!
            float distToTarget = Mathf.Abs(chargeTargetX - nextX);
            float distToPlayer = player != null ? Mathf.Abs(player.transform.position.x - nextX) : 99f;
            if (slashCooldownTimer <= 0f && (distToPlayer <= 2.35f || (!hasSlashedThisCharge && distToTarget <= 1.75f)))
            {
                TriggerSwordSlash();
            }

            if (distToTarget <= 0.06f || chargeElapsed >= MaxChargeDur)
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
            AudioManager.Play(SfxId.Dash, 0.65f, 0.14f); // crisp metallic wind cleave whoosh
            if (slashSparks != null) slashSparks.Emit(12);
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimSlash);
        }

        void TickBackAway(float dt)
        {
            backAwayTimer -= dt;
            float nextX = Mathf.Clamp(transform.position.x + backAwayDir * BackAwaySpeed * dt, minX - 1.2f, maxX + 1.2f);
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
                staggerTimer = config != null ? config.staggerDuration : staggerDurationOverride;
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
            float dur = config != null ? config.dispelDissolveDuration : 0.75f;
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
                pc.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
        }

        /// <summary>
        /// Drives all 7 articulated obsidian joints cleanly in facing-LEFT local space
        /// (visualRoot.localScale.x mirrors to -1 when facing RIGHT!).
        /// Unity 2D Z-rotation: +Z = CCW, -Z = CW.
        /// </summary>
        void AnimateArticulatedRig(float dt, float absDx)
        {
            float baseScale = isHeavyVariant ? 1.22f : 1f;
            float xSign = (spriteFacesLeft ? (facing > 0f ? -1f : 1f) : (facing < 0f ? -1f : 1f));
            visualRoot.localScale = new Vector3(xSign * baseScale, baseScale, 1f);

            float time = Time.time;
            bool isRunning = CurrentState == WardenState.Charging && chargeTelegraphTimer <= 0f && chargeRecoveryTimer <= 0f;
            float phaseRate = isRunning ? 3.85f : 2.95f;
            stridePhase += absDx * phaseRate;

            // Emit subtle ground footstep dust puffs on every running step crossing!
            float halfStep = Mathf.Floor(stridePhase / Mathf.PI);
            if (halfStep != lastStrideHalfStep)
            {
                lastStrideHalfStep = halfStep;
                if (isRunning && dustParticles != null)
                    dustParticles.Emit(3);
            }

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetBool(AnimIsKneeling, false);
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetBool(AnimTelegraph, chargeTelegraphTimer > 0f);
                unityAnimator.SetBool(AnimIsAttacking, slashAnimTimer > 0f);

                // Keep emissive eye glint & crescent slash arc active over the Unity Animator!
                Color eCol = CurrentState == WardenState.Staggered
                    ? new Color(1f, 0.72f, 0.25f, 0.65f)
                    : (CurrentState == WardenState.Charging
                        ? new Color(1f, 0.32f, 0.14f, 0.98f)
                        : new Color(0.92f, 0.35f, 0.25f, CurrentState == WardenState.BackingAway ? 0.14f : 0.28f + 0.08f * Mathf.Sin(time * 3.1f)));
                float eScale = CurrentState == WardenState.Charging ? 0.28f : (CurrentState == WardenState.Staggered ? 0.20f : 0.16f);
                if (eyeGlintRenderer != null && CurrentState != WardenState.Dispelled)
                {
                    eyeGlintRenderer.color = eCol;
                    eyeGlintRenderer.transform.localScale = new Vector3(eScale * 1.4f, eScale * 0.72f, 1f);
                }
                if (slashArcRenderer != null)
                {
                    float a = Mathf.Clamp01(slashArcAlpha);
                    slashArcRenderer.color = new Color(1f, 0.85f, 0.75f, a);
                    float sc = Mathf.Lerp(1.15f, 1.62f, 1f - a);
                    slashArcRenderer.transform.localScale = new Vector3(sc, sc * 1.08f, 1f);
                    slashArcRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-26f, 22f, 1f - a));
                }
                return;
            }

            float sinS = Mathf.Sin(stridePhase);
            float cosS = Mathf.Cos(stridePhase);
            float breath = Mathf.Sin(time * 2.5f);

            // Target joint values (local space, facing LEFT)
            float tTorsoRot = 0f, tHeadRot = 0f, tCloakRot = 0f, tArmRot = 0f, tSwordRot = 0f;
            float tLegFRot = 0f, tLegBRot = 0f;
            Vector3 tTorsoOff = Vector3.zero;
            Vector3 tSwordOff = Vector3.zero;
            Vector3 tLegFOff = Vector3.zero;
            Vector3 tLegBOff = Vector3.zero;
            float blendSpeed = 14f;
            float eyeAlpha = 0.28f;
            float eyeScale = 0.16f;
            Color eyeCol = new Color(0.92f, 0.35f, 0.25f, 1f);

            switch (CurrentState)
            {
                case WardenState.Patrolling:
                {
                    float walkAmt = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.2f, PatrolSpeed));
                    tLegFRot = sinS * 24f * walkAmt;
                    tLegBRot = -sinS * 24f * walkAmt;
                    tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.065f * walkAmt, 0f);
                    tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.065f * walkAmt, 0f);

                    tTorsoRot = 5.5f * walkAmt + breath * 1.4f;
                    tTorsoOff = new Vector3(0f, Mathf.Abs(cosS) * 0.042f * walkAmt + breath * 0.014f, 0f);
                    tHeadRot = -2.5f * walkAmt + Mathf.Sin(time * 1.35f) * 4.5f; // watchful slow scan
                    tArmRot = -sinS * 15f * walkAmt + breath * 2f;
                    // Heavy greatsword carried low, dragging menacingly with subtle stride inertia
                    tSwordRot = 8f + Mathf.Sin(stridePhase - 0.55f) * 9f * walkAmt + breath * 1.8f;
                    tSwordOff = new Vector3(0.02f, -0.02f + Mathf.Abs(cosS) * 0.025f * walkAmt, 0f);
                    // Cloak drifts gently in the forest breeze
                    tCloakRot = 7f * walkAmt + Mathf.Sin(time * 2.8f) * 6.5f + sinS * 4.5f * walkAmt;
                    eyeAlpha = 0.26f + 0.08f * Mathf.Sin(time * 3.1f);
                    blendSpeed = 12f;
                    break;
                }

                case WardenState.Charging:
                {
                    eyeCol = new Color(1.0f, 0.32f, 0.14f, 1f);
                    if (chargeTelegraphTimer > 0f)
                    {
                        // COIL & OVERHEAD SWORD WINDUP (unmistakable dramatic predator tell!)
                        float u = 1f - Mathf.Clamp01(chargeTelegraphTimer / TelegraphDur);
                        float ease = u * u * (3f - 2f * u);
                        tTorsoRot = Mathf.Lerp(4f, -10f, ease);
                        tTorsoOff = new Vector3(0.07f * ease, -0.10f * ease, 0f);
                        tHeadRot = 12f * ease; // eyes locked forward on Flame Princess
                        tLegFRot = -26f * ease; // front boot planted forward
                        tLegBRot = 24f * ease;  // back boot braced wide
                        // Haul greatsword HIGH overhead behind shoulder!
                        tSwordRot = Mathf.Lerp(8f, -152f, ease);
                        tSwordOff = Vector3.Lerp(Vector3.zero, new Vector3(0.18f, 0.56f, 0f), ease);
                        tArmRot = Mathf.Lerp(0f, -118f, ease);
                        tCloakRot = 26f * ease + Mathf.Sin(time * 18f) * 4f;
                        eyeAlpha = 0.95f;
                        eyeScale = 0.29f + 0.06f * Mathf.Sin(time * 32f);
                        blendSpeed = 20f;
                    }
                    else if (slashAnimTimer > 0f)
                    {
                        // VICIOUS DOWNWARD-FORWARD SWORD CLEAVE MID-RUN!
                        float su = 1f - Mathf.Clamp01(slashAnimTimer / SlashSwingDuration);
                        // Fast snap whip curve through the strike zone
                        float whip = 1f - Mathf.Pow(1f - su, 3.2f);
                        tLegFRot = sinS * 48f;
                        tLegBRot = -sinS * 48f;
                        tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.14f, 0f);
                        tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.14f, 0f);

                        tTorsoRot = Mathf.Lerp(10f, 25f, whip); // throw entire body into the slash!
                        tTorsoOff = new Vector3(-0.10f * whip, -0.07f + Mathf.Abs(cosS) * 0.06f, 0f);
                        tHeadRot = -8f * whip;
                        tSwordRot = Mathf.Lerp(-152f, 34f, whip); // sweeping 186-degree overhead cleave!
                        tSwordOff = new Vector3(
                            Mathf.Lerp(0.18f, -0.24f, whip) - Mathf.Sin(whip * Mathf.PI) * 0.22f,
                            Mathf.Lerp(0.56f, -0.08f, whip) + Mathf.Sin(whip * Mathf.PI) * 0.18f,
                            0f);
                        tArmRot = Mathf.Lerp(-118f, 22f, whip);
                        tCloakRot = 48f + Mathf.Sin(time * 26f) * 10f;
                        eyeAlpha = 1f;
                        eyeScale = 0.30f;
                        blendSpeed = 34f;
                    }
                    else if (chargeRecoveryTimer > 0f)
                    {
                        // SKID-STOP FOLLOW-THROUGH AFTER CLEAVE
                        float ru = 1f - Mathf.Clamp01(chargeRecoveryTimer / ChargeRecoveryDuration);
                        tTorsoRot = Mathf.Lerp(22f, 6f, ru);
                        tTorsoOff = new Vector3(Mathf.Lerp(-0.08f, 0f, ru), Mathf.Lerp(-0.08f, 0f, ru), 0f);
                        tLegFRot = Mathf.Lerp(-30f, -6f, ru);
                        tLegBRot = Mathf.Lerp(28f, 6f, ru);
                        tSwordRot = Mathf.Lerp(32f, 10f, ru);
                        tSwordOff = Vector3.Lerp(new Vector3(-0.20f, -0.06f, 0f), Vector3.zero, ru);
                        tArmRot = Mathf.Lerp(18f, 0f, ru);
                        tCloakRot = Mathf.Lerp(36f, 10f, ru);
                        eyeAlpha = Mathf.Lerp(0.9f, 0.35f, ru);
                        eyeScale = Mathf.Lerp(0.24f, 0.16f, ru);
                        blendSpeed = 14f;
                    }
                    else
                    {
                        // FULL-SPEED AGGRESSIVE SPRINT CHASE (blade poised high & back to strike!)
                        tLegFRot = sinS * 48f;
                        tLegBRot = -sinS * 48f;
                        tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.145f, 0f);
                        tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.145f, 0f);

                        tTorsoRot = 18f + cosS * 3.5f;
                        tTorsoOff = new Vector3(-0.05f, -0.06f + Mathf.Abs(cosS) * 0.085f, 0f);
                        tHeadRot = -9f - cosS * 2.5f; // head leveled fiercely forward toward target
                        // Raise blade high & twitching ready to drop the cleave!
                        tSwordRot = -136f + sinS * 14f;
                        tSwordOff = new Vector3(0.14f, 0.48f + Mathf.Abs(cosS) * 0.05f, 0f);
                        tArmRot = -96f - sinS * 16f;
                        // Cloak streaming dramatically behind!
                        tCloakRot = 44f + Mathf.Sin(time * 24f) * 11f;
                        eyeAlpha = 1f;
                        eyeScale = 0.27f;
                        blendSpeed = 20f;
                    }
                    break;
                }

                case WardenState.BackingAway:
                {
                    // Defensive retreat shielded against Light Burst glare
                    tLegFRot = -sinS * 28f;
                    tLegBRot = sinS * 28f;
                    tLegFOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.07f, 0f);
                    tLegBOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.07f, 0f);

                    tTorsoRot = -11f + Mathf.Sin(time * 10f) * 2.5f;
                    tTorsoOff = new Vector3(0.05f, Mathf.Abs(cosS) * 0.04f, 0f);
                    tHeadRot = -14f; // shield eyes away from bright flash
                    tArmRot = -76f + Mathf.Sin(time * 12f) * 5f;
                    tSwordRot = -56f + Mathf.Sin(time * 11f) * 6f; // sword held across chest defensively
                    tSwordOff = new Vector3(-0.06f, 0.24f, 0f);
                    tCloakRot = 16f + Mathf.Sin(time * 14f) * 8f;
                    eyeAlpha = 0.12f;
                    blendSpeed = 14f;
                    break;
                }

                case WardenState.Staggered:
                {
                    // Buckled, trembling in pain with volcanic amber cracks pulsing through glass
                    float tremor = Mathf.Sin(time * 42f);
                    tLegFRot = -16f;
                    tLegBRot = 18f;
                    tTorsoRot = 14f + tremor * 3.5f;
                    tTorsoOff = new Vector3(tremor * 0.045f, -0.14f, 0f);
                    tHeadRot = 18f + tremor * 5f;
                    tArmRot = 16f + tremor * 6f;
                    tSwordRot = 26f + tremor * 4f; // sword drops limp toward ground
                    tSwordOff = new Vector3(-0.08f, -0.10f, 0f);
                    tCloakRot = 6f + tremor * 5f;
                    eyeCol = new Color(1f, 0.72f, 0.25f, 1f);
                    eyeAlpha = 0.45f + 0.35f * Mathf.Abs(tremor);
                    eyeScale = 0.20f;
                    blendSpeed = 18f;
                    break;
                }
            }

            float k = Mathf.Clamp01(dt * blendSpeed);
            curTorsoRot = Mathf.Lerp(curTorsoRot, tTorsoRot, k);
            curHeadRot = Mathf.Lerp(curHeadRot, tHeadRot, k);
            curCloakRot = Mathf.Lerp(curCloakRot, tCloakRot, k);
            curArmRot = Mathf.Lerp(curArmRot, tArmRot, k);
            curSwordRot = Mathf.Lerp(curSwordRot, tSwordRot, k);
            curLegFRot = Mathf.Lerp(curLegFRot, tLegFRot, k);
            curLegBRot = Mathf.Lerp(curLegBRot, tLegBRot, k);

            curTorsoOff = Vector3.Lerp(curTorsoOff, tTorsoOff, k);
            curSwordOff = Vector3.Lerp(curSwordOff, tSwordOff, k);
            curLegFOff = Vector3.Lerp(curLegFOff, tLegFOff, k);
            curLegBOff = Vector3.Lerp(curLegBOff, tLegBOff, k);

            // Apply to hierarchy (head, cloak, arm, sword move with torso offset so joints NEVER separate!)
            torsoPivot.localPosition = torsoBase + curTorsoOff;
            torsoPivot.localRotation = Quaternion.Euler(0f, 0f, curTorsoRot);
            torsoPivot.localScale = new Vector3(1f, 1f + breath * 0.015f, 1f);

            if (headPivot != null)
            {
                headPivot.localPosition = headBase + curTorsoOff * 1.05f;
                headPivot.localRotation = Quaternion.Euler(0f, 0f, curHeadRot);
            }
            if (cloakPivot != null)
            {
                cloakPivot.localPosition = cloakBase + curTorsoOff;
                cloakPivot.localRotation = Quaternion.Euler(0f, 0f, curCloakRot);
                float billow = isRunning ? 1.14f + Mathf.Sin(time * 24f) * 0.06f : 1f;
                cloakPivot.localScale = new Vector3(billow, 1f, 1f);
            }
            if (armPivot != null)
            {
                armPivot.localPosition = armBase + curTorsoOff;
                armPivot.localRotation = Quaternion.Euler(0f, 0f, curArmRot);
            }
            swordPivot.localPosition = swordBase + curTorsoOff + curSwordOff;
            swordPivot.localRotation = Quaternion.Euler(0f, 0f, curSwordRot);

            legFrontPivot.localPosition = legFBase + curLegFOff;
            legFrontPivot.localRotation = Quaternion.Euler(0f, 0f, curLegFRot);

            legBackPivot.localPosition = legBBase + curLegBOff;
            legBackPivot.localRotation = Quaternion.Euler(0f, 0f, curLegBRot);

            if (eyeGlintRenderer != null && CurrentState != WardenState.Dispelled)
            {
                eyeCol.a = eyeAlpha;
                eyeGlintRenderer.color = eyeCol;
                eyeGlintRenderer.transform.localScale = new Vector3(eyeScale * 1.4f, eyeScale * 0.72f, 1f);
            }

            if (slashArcRenderer != null)
            {
                float a = Mathf.Clamp01(slashArcAlpha);
                slashArcRenderer.color = new Color(1f, 0.85f, 0.75f, a);
                float sc = Mathf.Lerp(1.15f, 1.62f, 1f - a);
                slashArcRenderer.transform.localScale = new Vector3(sc, sc * 1.08f, 1f);
                slashArcRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-26f, 22f, 1f - a));
            }
        }

        void AnimateFallbackSprite(float dt)
        {
            if (visualRoot == null || spriteRenderer == null) return;
            spriteRenderer.flipX = spriteFacesLeft ? (facing > 0f) : (facing < 0f);
            float baseScale = isHeavyVariant ? 1.22f : 1f;
            float tilt = CurrentState == WardenState.Charging ? -facing * 15f : -facing * 4.5f;
            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, Vector3.one * baseScale, dt * 12f);
            visualRoot.localRotation = Quaternion.Lerp(visualRoot.localRotation, Quaternion.Euler(0f, 0f, tilt), dt * 12f);
        }

        void UpdateShaderParams(float flash, float stagger, float charge, float dispel)
        {
            if (mpb == null) return;
            if (rigRenderers != null && rigRenderers.Length > 0)
            {
                for (int i = 0; i < rigRenderers.Length; i++)
                {
                    var r = rigRenderers[i];
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat(PropHitFlash, flash);
                    mpb.SetFloat(PropStagger, stagger);
                    mpb.SetFloat(PropCharge, charge);
                    mpb.SetFloat(PropDispel, dispel);
                    r.SetPropertyBlock(mpb);
                }
            }
            else if (spriteRenderer != null)
            {
                spriteRenderer.GetPropertyBlock(mpb);
                mpb.SetFloat(PropHitFlash, flash);
                mpb.SetFloat(PropStagger, stagger);
                mpb.SetFloat(PropCharge, charge);
                mpb.SetFloat(PropDispel, dispel);
                spriteRenderer.SetPropertyBlock(mpb);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.65f, 0.35f, 0.95f, 0.8f);
            Gizmos.DrawLine(new Vector3(minX, transform.position.y + 0.2f, 0f), new Vector3(maxX, transform.position.y + 0.2f, 0f));
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.35f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up, DetectRadius);
        }
    }
}

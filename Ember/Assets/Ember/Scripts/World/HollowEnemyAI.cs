using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    public enum HollowEnemyState
    {
        Patrolling,
        CastingOrb,
        Charging,
        BackingAway,
        Staggered,
        Dispelled
    }

    /// <summary>
    /// Full 3D skinned-rig AI & procedural animator for Zone 2 Hollow enemies:
    ///   - Abyss Knight (knight_artorias, 17 bones): patrols, throws heavy-draining Abyssal Black Balls
    ///     with a visible charging orb in his left hand, and lunges with sweeping greatsword cleaves!
    ///   - Great Grey Wolf (great_grey_wolf_sif, 16 bones): fast quadruped pack hunter accompanying a paired Knight,
    ///     bounding gallop with spine flex, wagging/whipping tail, opening jaw lunge bites, and stagger/howl cues!
    /// Dispelling either enemy grants Flame health (clamped to max 10) and releases a rising Freed Spirit.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class HollowEnemyAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");

        [Header("Data & Pairing")]
        public HollowEnemyConfig config;
        [Tooltip("Optional paired Knight so the Wolf alerts when its master enters combat.")]
        public HollowEnemyAI pairedLeader;
        [Tooltip("Optional override: +1 Fireball hit to dispel (for the final guardian Knight).")]
        public bool isEliteGuardian = false;

        [Header("Patrol Bounds")]
        public float minX;
        public float maxX;

        [Header("Unity Animator")]
        public Animator unityAnimator;
        public bool useUnityAnimator = true;

        static readonly int AnimState = Animator.StringToHash("State");
        static readonly int AnimSpeed = Animator.StringToHash("Speed");
        static readonly int AnimTelegraph = Animator.StringToHash("Telegraph");
        static readonly int AnimOrbFired = Animator.StringToHash("OrbFired");
        static readonly int AnimIsAttacking = Animator.StringToHash("IsAttacking");
        static readonly int AnimAttack = Animator.StringToHash("Attack");

        bool UsingUnityAnimator => useUnityAnimator && unityAnimator != null && unityAnimator.runtimeAnimatorController != null;

        [Header("3D Skinned Rig Root")]
        public Transform yawRoot;
        public SkinnedMeshRenderer skinnedMesh;
        public float facingRightYaw = -64f;
        public float facingLeftYaw = 64f;
        public float turnSpeed = 10f;

        [Header("Knight Bones (17-bone Artorias rig)")]
        public Transform pelvis;
        public Transform spine;
        public Transform chest;
        public Transform neck;
        public Transform head;
        public Transform plume;
        public Transform cloak;
        public Transform armLUpper;
        public Transform armLFore;
        public Transform armRUpper;
        public Transform armRFore;
        public Transform sword;
        public Transform legLUpper;
        public Transform legLLower;
        public Transform legRUpper;
        public Transform legRLower;
        public Transform tasset;

        [Header("Wolf Extra Bones (16-bone Sif rig — shares pelvis/spine/chest/neck/head)")]
        public Transform jaw;
        public Transform tailBase;
        public Transform tailTip;
        public Transform frontLUpper;
        public Transform frontLLower;
        public Transform frontRUpper;
        public Transform frontRLower;
        public Transform backLUpper;
        public Transform backLLower;
        public Transform backRUpper;
        public Transform backRLower;

        [Header("Combat FX & Projectile")]
        public DarkOrb darkOrbPrefab;
        public Transform orbSpawnPoint;
        public SpriteRenderer handOrbChargeRenderer;
        public Light2D handOrbLight;
        public SpriteRenderer slashArcRenderer;
        public SpriteRenderer freedSpiritRenderer;
        public ParticleSystem shatterParticles;
        public ParticleSystem dustParticles;
        public ParticleSystem abyssSparks;
        public AudioSource humSource;

        public HollowEnemyState CurrentState { get; private set; } = HollowEnemyState.Patrolling;
        public HollowEnemyKind Kind => config != null ? config.kind : HollowEnemyKind.AbyssKnight;
        public bool IsInCombat => CurrentState == HollowEnemyState.Charging || CurrentState == HollowEnemyState.CastingOrb;

        Collider2D bodyCol;
        PlayerController2D player;
        MaterialPropertyBlock mpb;

        Vector3 spawnPos;
        Vector3 pelvisRestPos;
        float facing = -1f;
        float currentYaw = 64f;
        int patrolDir = -1;
        float patrolPauseTimer;
        float turnBend;
        float animSeed;
        float pounceHeight;

        float prevWorldX;
        float smoothedSpeed;
        float stridePhase;
        float lastHalfStep;

        // Melee charge / slash state
        float chargeTargetX;
        float chargeTelegraphTimer;
        float chargeElapsed;
        float chargeRecoveryTimer;
        float chargeCooldownTimer;
        bool hasAttackedThisCharge;
        float attackAnimTimer;
        float slashArcAlpha;

        // Ranged Black Ball state (Knight)
        float orbChargeTimer;
        float orbFollowThroughTimer;
        float orbCooldownTimer;
        bool orbFiredThisCast;

        // Reactions
        float backAwayTimer;
        float backAwayDir = 1f;
        float staggerTimer;
        int staggerHits;
        float hitFlash;
        float dispelProgress;
        bool hasCountedFreedThisLife;
        Coroutine dispelRoutine;

        // Smoothed Euler vectors for fluid 3D animation
        readonly Quaternion[] curRots = new Quaternion[22];
        bool rotsInitialized;

        float DetectRadius => config != null ? config.detectionRadius : 4.2f;
        float VerticalTol => config != null ? config.verticalDetectTolerance : 2.8f;
        float PatrolSpeed => config != null ? config.patrolSpeed : 2.0f;
        float ChargeMult => config != null ? config.chargeSpeedMultiplier : 2.4f;
        float TelegraphDur => config != null ? config.chargeTelegraphDuration : 0.28f;
        float ChargeOvershoot => config != null ? config.chargeOvershoot : 1.25f;
        float MaxChargeDur => config != null ? config.maxChargeDuration : 1.35f;
        float ChargeCooldown => config != null ? config.chargeCooldown : 1.35f;
        bool CanThrowOrb => Kind == HollowEnemyKind.AbyssKnight && (config == null || config.canThrowDarkOrb) && darkOrbPrefab != null;
        float OrbThrowRange => config != null ? config.orbThrowRange : 10.5f;
        float OrbMinRange => config != null ? config.orbMinRange : 2.6f;
        float OrbChargeDur => config != null ? config.orbChargeDuration : 0.62f;
        float OrbCooldown => config != null ? config.orbCooldown : 2.9f;
        float BackAwaySpeed => config != null ? config.backAwaySpeed : 3.2f;
        int HitsToDispel => (config != null ? config.hitsToDispel : 2) + (isEliteGuardian ? 1 : 0);
        int ContactCost => config != null ? config.contactFlameCost : 1;
        float ContactFreeze => config != null ? config.contactFreezeDuration : 0.4f;
        Vector2 Knockback => config != null ? config.knockbackVelocity : new Vector2(6.8f, 5.2f);
        int FlameReward
        {
            get
            {
                int baseR = config != null ? config.dispelFlameReward : 3;
                return (isEliteGuardian && baseR > 0) ? baseR + 1 : baseR;
            }
        }

        void Awake()
        {
            bodyCol = GetComponent<Collider2D>();
            mpb = new MaterialPropertyBlock();
            spawnPos = transform.position;
            prevWorldX = spawnPos.x;
            if (pelvis != null) pelvisRestPos = pelvis.localPosition;

            if (maxX <= minX)
            {
                minX = spawnPos.x - 3.5f;
                maxX = spawnPos.x + 3.5f;
            }

            if (unityAnimator == null && yawRoot != null)
                unityAnimator = yawRoot.GetComponent<Animator>();

            currentYaw = facing >= 0f ? facingRightYaw : facingLeftYaw;
            if (yawRoot != null) yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            for (int i = 0; i < curRots.Length; i++) curRots[i] = Quaternion.identity;
            rotsInitialized = true;

            SetHandOrbVisual(0f);
            if (slashArcRenderer != null) slashArcRenderer.color = new Color(0.55f, 0.35f, 0.95f, 0f);
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
        }

        void Start()
        {
            animSeed = Random.Range(0f, 12f);
            player = FindFirstObjectByType<PlayerController2D>();
            orbCooldownTimer = Random.Range(0.4f, 1.1f);
            if (humSource != null && AudioManager.Instance != null && AudioManager.Instance.wardenHum != null)
            {
                humSource.clip = AudioManager.Instance.wardenHum;
                humSource.loop = true;
                humSource.spatialBlend = 1f;
                humSource.pitch = Kind == HollowEnemyKind.GreyWolf ? 1.18f : 0.82f;
                humSource.Play();
            }
            ApplyShaderParams(0f, 0f, 0f, 0f);
        }

        public void RespawnEnemy()
        {
            if (dispelRoutine != null)
            {
                StopCoroutine(dispelRoutine);
                dispelRoutine = null;
            }
            transform.position = spawnPos;
            prevWorldX = spawnPos.x;
            CurrentState = HollowEnemyState.Patrolling;
            patrolDir = -1;
            patrolPauseTimer = 0f;
            turnBend = 0f;
            pounceHeight = 0f;
            facing = -1f;
            currentYaw = facingLeftYaw;
            if (yawRoot != null)
            {
                yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);
                yawRoot.localPosition = Vector3.zero;
            }

            chargeTelegraphTimer = 0f;
            chargeRecoveryTimer = 0f;
            chargeCooldownTimer = 0f;
            attackAnimTimer = 0f;
            slashArcAlpha = 0f;
            orbChargeTimer = 0f;
            orbFollowThroughTimer = 0f;
            orbCooldownTimer = 0.8f;
            orbFiredThisCast = false;
            backAwayTimer = 0f;
            staggerTimer = 0f;
            staggerHits = 0;
            hitFlash = 0f;
            dispelProgress = 0f;
            hasCountedFreedThisLife = false;

            if (bodyCol != null) bodyCol.enabled = true;
            if (skinnedMesh != null) skinnedMesh.enabled = true;
            SetHandOrbVisual(0f);
            if (slashArcRenderer != null) slashArcRenderer.color = new Color(0.55f, 0.35f, 0.95f, 0f);
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            if (humSource != null && humSource.clip != null && !humSource.isPlaying)
                humSource.Play();
            ApplyShaderParams(0f, 0f, 0f, 0f);
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            if (player == null)
                player = FindFirstObjectByType<PlayerController2D>();

            if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 5.2f);
            if (chargeCooldownTimer > 0f) chargeCooldownTimer -= dt;
            if (orbCooldownTimer > 0f) orbCooldownTimer -= dt;
            if (attackAnimTimer > 0f) attackAnimTimer = Mathf.Max(0f, attackAnimTimer - dt);
            if (slashArcAlpha > 0f) slashArcAlpha = Mathf.Max(0f, slashArcAlpha - dt * 5.2f);

            if (humSource != null && AudioManager.Instance != null)
                humSource.volume = CurrentState == HollowEnemyState.Dispelled ? 0f : AudioManager.Instance.sfxVolume * 0.42f;

            switch (CurrentState)
            {
                case HollowEnemyState.Patrolling:
                    TickPatrol(dt);
                    break;
                case HollowEnemyState.CastingOrb:
                    TickCastOrb(dt);
                    break;
                case HollowEnemyState.Charging:
                    TickCharge(dt);
                    break;
                case HollowEnemyState.BackingAway:
                    TickBackAway(dt);
                    break;
                case HollowEnemyState.Staggered:
                    TickStagger(dt);
                    break;
                case HollowEnemyState.Dispelled:
                    break;
            }

            // Smooth 3D turning + natural lateral spine flex into turns
            float targetYaw = facing >= 0f ? facingRightYaw : facingLeftYaw;
            float yawDelta = Mathf.DeltaAngle(currentYaw, targetYaw);
            turnBend = Mathf.Lerp(turnBend, Mathf.Clamp(yawDelta / 90f, -1f, 1f), 1f - Mathf.Exp(-10f * dt));
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
            if (yawRoot != null)
            {
                yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);
                yawRoot.localPosition = new Vector3(0f, pounceHeight, 0f);
            }

            float dx = transform.position.x - prevWorldX;
            prevWorldX = transform.position.x;
            float instSpd = Mathf.Abs(dx) / dt;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, instSpd, 1f - Mathf.Exp(-12f * dt));

            if (Kind == HollowEnemyKind.AbyssKnight)
                AnimateKnight(dt, Mathf.Abs(dx));
            else
                AnimateWolf(dt, Mathf.Abs(dx));

            float stagGlow = CurrentState == HollowEnemyState.Staggered ? Mathf.Clamp01(0.62f + staggerHits * 0.22f) : 0f;
            float chgGlow = 0f;
            if (CurrentState == HollowEnemyState.CastingOrb)
                chgGlow = orbFiredThisCast ? Mathf.Clamp01(orbFollowThroughTimer / 0.34f) : Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.1f, OrbChargeDur));
            else if (CurrentState == HollowEnemyState.Charging)
                chgGlow = chargeRecoveryTimer > 0f ? 0.25f : 0.85f;

            ApplyShaderParams(hitFlash, stagGlow, chgGlow, dispelProgress);
        }

        void TickPatrol(float dt)
        {
            if (patrolPauseTimer > 0f)
            {
                patrolPauseTimer -= dt;
                if (Kind == HollowEnemyKind.GreyWolf && player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) <= 8.5f && Mathf.Abs(player.transform.position.y - transform.position.y) <= VerticalTol + 1.5f)
                        facing = dxP >= 0f ? 1f : -1f;
                }
            }
            else
            {
                float x = transform.position.x + patrolDir * PatrolSpeed * dt;
                if (x >= maxX)
                {
                    x = maxX;
                    patrolDir = -1;
                    if (Kind == HollowEnemyKind.GreyWolf) patrolPauseTimer = Random.Range(0.55f, 1.25f);
                }
                else if (x <= minX)
                {
                    x = minX;
                    patrolDir = 1;
                    if (Kind == HollowEnemyKind.GreyWolf) patrolPauseTimer = Random.Range(0.55f, 1.25f);
                }
                transform.position = new Vector3(x, transform.position.y, transform.position.z);
                facing = patrolDir;
            }

            if (player == null || player.ControlsLocked) return;
            var pFlame = player.GetComponent<Flame>();
            if (pFlame != null && pFlame.IsExtinguished) return;

            Vector2 diff = player.transform.position - transform.position;
            float absX = Mathf.Abs(diff.x);
            float absY = Mathf.Abs(diff.y);
            float dist = diff.magnitude;

            // Paired wolf gets slightly wider alert range when its Knight enters combat!
            bool leaderAlert = pairedLeader != null && pairedLeader.CurrentState != HollowEnemyState.Dispelled && pairedLeader.IsInCombat;
            float effectiveDetect = leaderAlert ? DetectRadius * 1.65f : DetectRadius;

            // 1) Melee charge if player is close (and not mid-dash)
            if (chargeCooldownTimer <= 0f && !player.IsDashing && dist <= effectiveDetect && absY <= VerticalTol)
            {
                BeginCharge(diff.x >= 0f ? 1f : -1f);
                return;
            }

            // 2) Knight throws an Abyssal Black Ball at mid-to-long range!
            if (CanThrowOrb && orbCooldownTimer <= 0f && absX >= OrbMinRange && absX <= OrbThrowRange && absY <= VerticalTol + 1.6f)
            {
                facing = diff.x >= 0f ? 1f : -1f;
                orbChargeTimer = OrbChargeDur;
                orbFollowThroughTimer = 0.34f;
                orbFiredThisCast = false;
                CurrentState = HollowEnemyState.CastingOrb;
                AudioManager.Play(SfxId.WardenCharge, 0.72f, 0.04f);
                if (abyssSparks != null) abyssSparks.Emit(10);
            }
        }

        void BeginCharge(float dir)
        {
            facing = dir;
            float targetX = player != null ? player.transform.position.x + dir * ChargeOvershoot : transform.position.x + dir * 3f;
            chargeTargetX = Mathf.Clamp(targetX, minX - 1.4f, maxX + 1.4f);
            chargeTelegraphTimer = TelegraphDur;
            chargeElapsed = 0f;
            chargeRecoveryTimer = 0f;
            hasAttackedThisCharge = false;
            attackAnimTimer = 0f;
            CurrentState = HollowEnemyState.Charging;
            AudioManager.Play(SfxId.WardenCharge, Kind == HollowEnemyKind.GreyWolf ? 0.78f : 0.9f, 0.08f);
            if (dustParticles != null) dustParticles.Emit(5);
        }

        void TickCastOrb(float dt)
        {
            if (!orbFiredThisCast)
            {
                orbChargeTimer -= dt;
                if (player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) > 0.25f) facing = dxP >= 0f ? 1f : -1f;
                }
                float u = Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.05f, OrbChargeDur));
                SetHandOrbVisual(u);

                if (orbChargeTimer <= 0f)
                {
                    orbFiredThisCast = true;
                    SetHandOrbVisual(0f);
                    FireDarkOrb();
                }
            }
            else
            {
                orbFollowThroughTimer -= dt;
                if (orbFollowThroughTimer <= 0f)
                {
                    orbCooldownTimer = OrbCooldown;
                    CurrentState = HollowEnemyState.Patrolling;
                }
            }
        }

        void FireDarkOrb()
        {
            if (darkOrbPrefab == null) return;
            Vector3 spawn = orbSpawnPoint != null
                ? orbSpawnPoint.position
                : transform.position + new Vector3(facing * 0.9f, 1.45f, -0.5f);
            spawn.z = -0.55f;

            Vector2 dir = new Vector2(facing, 0f);
            if (player != null)
            {
                Vector2 aimTarget = (Vector2)player.transform.position + new Vector2(0f, 0.32f);
                Vector2 delta = aimTarget - (Vector2)spawn;
                if (delta.sqrMagnitude > 0.04f)
                {
                    // Clamp vertical pitch to +-20 deg so jumping cleanly dodges it!
                    float ang = Mathf.Atan2(delta.y, Mathf.Max(0.35f, Mathf.Abs(delta.x)));
                    ang = Mathf.Clamp(ang, -20f * Mathf.Deg2Rad, 20f * Mathf.Deg2Rad);
                    dir = new Vector2(facing * Mathf.Cos(ang), Mathf.Sin(ang)).normalized;
                }
            }

            var orb = Instantiate(darkOrbPrefab, spawn, Quaternion.identity);
            orb.gameObject.SetActive(true);
            float spd = config != null ? config.orbSpeed : 8.4f;
            float rng = config != null ? config.orbMaxRange : 13.5f;
            float rad = config != null ? config.orbHitRadius : 0.34f;
            int dmg = config != null ? config.orbFlameDamage : 3;
            bool leaveOne = config == null || config.leaveOneFlameIfHealthy;
            orb.Launch(dir, spd, rng, rad, dmg, leaveOne);

            AudioManager.Play(SfxId.Fireball, 0.85f, 0.06f);
            CameraFollow2D.Shake(0.11f, 0.14f);
            if (abyssSparks != null) abyssSparks.Emit(16);
        }

        void SetHandOrbVisual(float charge01)
        {
            if (handOrbChargeRenderer != null)
            {
                bool active = charge01 > 0.01f;
                handOrbChargeRenderer.enabled = active;
                if (active)
                {
                    float sc = Mathf.Lerp(0.06f, 0.31f, charge01 * charge01 * (3f - 2f * charge01));
                    float wob = 1f + Mathf.Sin(Time.time * 28f) * 0.1f;
                    handOrbChargeRenderer.transform.localScale = Vector3.one * (sc * wob);
                    handOrbChargeRenderer.transform.Rotate(0f, 0f, -420f * Time.deltaTime);
                    handOrbChargeRenderer.color = new Color(1f, 1f, 1f, Mathf.Clamp01(charge01 * 1.35f));
                }
            }
            if (handOrbLight != null)
            {
                handOrbLight.enabled = charge01 > 0.01f;
                handOrbLight.intensity = charge01 * 1.9f;
                handOrbLight.pointLightOuterRadius = Mathf.Lerp(0.5f, 2.4f, charge01);
            }
        }

        void TickCharge(float dt)
        {
            if (chargeTelegraphTimer > 0f)
            {
                chargeTelegraphTimer -= dt;
                if (player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) > 0.18f) facing = dxP >= 0f ? 1f : -1f;
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + facing * ChargeOvershoot, minX - 1.4f, maxX + 1.4f);
                }
                if (chargeTelegraphTimer <= 0f && dustParticles != null)
                    dustParticles.Emit(10);
                return;
            }

            if (chargeRecoveryTimer > 0f)
            {
                chargeRecoveryTimer -= dt;
                float skid = (chargeRecoveryTimer / 0.28f) * PatrolSpeed * 0.6f;
                float nx = Mathf.Clamp(transform.position.x + facing * skid * dt, minX - 1.5f, maxX + 1.5f);
                transform.position = new Vector3(nx, transform.position.y, transform.position.z);
                if (chargeRecoveryTimer <= 0f)
                {
                    CurrentState = HollowEnemyState.Patrolling;
                    chargeCooldownTimer = ChargeCooldown;
                    patrolDir = transform.position.x > (minX + maxX) * 0.5f ? -1 : 1;
                }
                return;
            }

            chargeElapsed += dt;
            float spd = PatrolSpeed * ChargeMult;
            float nextX = Mathf.MoveTowards(transform.position.x, chargeTargetX, spd * dt);
            transform.position = new Vector3(nextX, transform.position.y, transform.position.z);

            float distToTarget = Mathf.Abs(chargeTargetX - nextX);
            float distToPlayer = player != null ? Mathf.Abs(player.transform.position.x - nextX) : 99f;
            if (!hasAttackedThisCharge && (distToPlayer <= 2.3f || distToTarget <= 1.55f))
            {
                hasAttackedThisCharge = true;
                attackAnimTimer = 0.28f;
                if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                    unityAnimator.SetTrigger(AnimAttack);
                if (Kind == HollowEnemyKind.AbyssKnight)
                {
                    slashArcAlpha = 1f;
                    AudioManager.Play(SfxId.Dash, 0.72f, 0.08f);
                    if (abyssSparks != null) abyssSparks.Emit(12);
                }
                else
                {
                    AudioManager.Play(SfxId.Dash, 0.62f, 0.12f);
                    if (dustParticles != null) dustParticles.Emit(8);
                }
            }

            if (distToTarget <= 0.06f || chargeElapsed >= MaxChargeDur)
            {
                chargeRecoveryTimer = 0.28f;
                if (dustParticles != null) dustParticles.Emit(6);
            }
        }

        void TickBackAway(float dt)
        {
            backAwayTimer -= dt;
            float nx = Mathf.Clamp(transform.position.x + backAwayDir * BackAwaySpeed * dt, minX - 1.4f, maxX + 1.4f);
            transform.position = new Vector3(nx, transform.position.y, transform.position.z);
            facing = -backAwayDir;
            if (backAwayTimer <= 0f)
                CurrentState = HollowEnemyState.Patrolling;
        }

        void TickStagger(float dt)
        {
            staggerTimer -= dt;
            if (staggerTimer <= 0f)
            {
                staggerHits = 0;
                CurrentState = HollowEnemyState.Patrolling;
                chargeCooldownTimer = 0.65f;
                orbCooldownTimer = 1.1f;
            }
        }

        public void OnLightBurst(Vector2 burstOrigin, float duration)
        {
            if (CurrentState == HollowEnemyState.Dispelled) return;
            backAwayDir = transform.position.x >= burstOrigin.x ? 1f : -1f;
            backAwayTimer = duration;
            SetHandOrbVisual(0f);
            orbFiredThisCast = false;
            chargeRecoveryTimer = 0f;
            attackAnimTimer = 0f;
            hitFlash = 0.65f;
            CurrentState = HollowEnemyState.BackingAway;
        }

        public void OnFireballHit(float staggerDurationOverride)
        {
            if (CurrentState == HollowEnemyState.Dispelled) return;
            hitFlash = 1f;
            SetHandOrbVisual(0f);
            orbFiredThisCast = false;
            chargeRecoveryTimer = 0f;
            attackAnimTimer = 0f;

            if (CurrentState == HollowEnemyState.Staggered) staggerHits++;
            else staggerHits = 1;

            if (staggerHits >= HitsToDispel)
            {
                BeginDispel();
            }
            else
            {
                CurrentState = HollowEnemyState.Staggered;
                staggerTimer = config != null ? config.staggerDuration : staggerDurationOverride;
                AudioManager.Play(SfxId.WardenStagger, 0.95f, 0.04f);
                CameraFollow2D.Shake(0.14f, 0.16f);
            }
        }

        void BeginDispel()
        {
            CurrentState = HollowEnemyState.Dispelled;
            SetHandOrbVisual(0f);
            if (bodyCol != null) bodyCol.enabled = false;
            if (humSource != null) humSource.Stop();
            AudioManager.Play(SfxId.WardenDispel, 1f, 0.03f);
            CameraFollow2D.Shake(0.24f, 0.28f);

            if (!hasCountedFreedThisLife)
            {
                hasCountedFreedThisLife = true;
                if (ZoneManager.Instance != null)
                    ZoneManager.Instance.RegisterWardenFreed();
                GrantDispelFlameReward();
            }

            if (shatterParticles != null) shatterParticles.Emit(28);
            if (abyssSparks != null) abyssSparks.Emit(16);
            dispelRoutine = StartCoroutine(DispelRoutine());
        }

        void GrantDispelFlameReward()
        {
            int reward = FlameReward;
            if (reward <= 0) return;

            if (player == null) player = FindFirstObjectByType<PlayerController2D>();
            if (player == null) return;

            var flame = player.GetComponent<Flame>();
            if (flame == null || flame.IsExtinguished) return;

            if (flame.Add(reward))
                AudioManager.Play(SfxId.Pickup, 0.92f, 0.06f);
        }

        IEnumerator DispelRoutine()
        {
            float dur = config != null ? config.dispelDissolveDuration : 0.8f;
            float t = 0f;
            if (freedSpiritRenderer != null)
            {
                freedSpiritRenderer.gameObject.SetActive(true);
                freedSpiritRenderer.transform.localPosition = new Vector3(0f, 1.25f, -0.35f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, 0f);
            }

            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                dispelProgress = u;
                ApplyShaderParams(0f, 1f - u, 0f, u);
                if (freedSpiritRenderer != null)
                {
                    float sway = Mathf.Sin(u * Mathf.PI * 3f) * 0.28f;
                    freedSpiritRenderer.transform.localPosition = new Vector3(sway, 1.25f + u * 2.0f, -0.35f);
                    freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, Mathf.Sin(u * Mathf.PI * 0.85f) * 0.95f);
                }
                yield return null;
            }

            if (skinnedMesh != null) skinnedMesh.enabled = false;

            float rise = 0f;
            while (rise < 1.5f && freedSpiritRenderer != null)
            {
                rise += Time.deltaTime;
                float u = Mathf.Clamp01(rise / 1.5f);
                float sway = Mathf.Sin((1f + u * 1.5f) * Mathf.PI * 2f) * 0.34f;
                freedSpiritRenderer.transform.localPosition = new Vector3(sway, 3.25f + u * 2.4f, -0.35f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, (1f - u) * 0.85f);
                yield return null;
            }

            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            dispelRoutine = null;
        }

        void OnTriggerStay2D(Collider2D other)
        {
            if (CurrentState == HollowEnemyState.Staggered || CurrentState == HollowEnemyState.Dispelled)
                return;
            if (!other.CompareTag("Player")) return;

            var pc = other.GetComponentInParent<PlayerController2D>();
            if (pc != null && !pc.IsInvincible)
                pc.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
        }

        // ---------------- 3D Skinned Procedural Animation ----------------

        void SetBone(int slot, Transform tf, Vector3 targetEuler, float blend)
        {
            if (tf == null || !rotsInitialized) return;
            Quaternion q = Quaternion.Euler(targetEuler);
            curRots[slot] = Quaternion.Slerp(curRots[slot], q, blend);
            tf.localRotation = curRots[slot];
        }

        void AnimateKnight(float dt, float absDx)
        {
            float time = Time.time;
            float breath = Mathf.Sin(time * 2.4f);
            bool running = CurrentState == HollowEnemyState.Charging && chargeTelegraphTimer <= 0f && chargeRecoveryTimer <= 0f;
            stridePhase += absDx * (running ? 3.2f : 2.5f);

            float half = Mathf.Floor(stridePhase / Mathf.PI);
            if (half != lastHalfStep)
            {
                lastHalfStep = half;
                if (running && dustParticles != null) dustParticles.Emit(4);
            }

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetFloat(AnimSpeed, smoothedSpeed);
                unityAnimator.SetBool(AnimTelegraph, chargeTelegraphTimer > 0f);
                unityAnimator.SetBool(AnimOrbFired, orbFiredThisCast);
                unityAnimator.SetBool(AnimIsAttacking, attackAnimTimer > 0f);
                if (slashArcRenderer != null)
                {
                    slashArcRenderer.enabled = slashArcAlpha > 0.01f;
                    slashArcRenderer.color = new Color(0.55f, 0.36f, 0.98f, slashArcAlpha * 0.92f);
                    slashArcRenderer.transform.localScale = new Vector3(facing >= 0f ? -1.45f : 1.45f, 1.45f, 1f);
                }
                return;
            }

            float sinS = Mathf.Sin(stridePhase);
            float cosS = Mathf.Cos(stridePhase);
            float spdN = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.25f, PatrolSpeed * (running ? ChargeMult : 1f)));

            Vector3 rPelv = Vector3.zero;
            Vector3 rSp = new Vector3(-8f + breath * 1.5f, 0f, 0f);
            Vector3 rCh = new Vector3(-6f, 12f, 0f);
            Vector3 rNk = Vector3.zero;
            Vector3 rHd = new Vector3(8f, -10f + Mathf.Sin(time * 1.2f) * 5f, 0f);
            Vector3 rPl = new Vector3(-14f + Mathf.Sin(time * 3.6f) * 9f, 0f, Mathf.Cos(time * 2.5f) * 4f);
            Vector3 rClk = new Vector3(-12f + Mathf.Sin(time * 3.1f) * 7f, 0f, 0f);
            Vector3 rALU = new Vector3(0f, 14f, -64f + breath * 2f);
            Vector3 rALF = new Vector3(0f, 28f, -12f);
            Vector3 rARU = new Vector3(0f, -14f, 58f - breath * 2f);
            Vector3 rARF = new Vector3(0f, -24f, 12f);
            Vector3 rSw = new Vector3(22f, 0f, 0f);
            Vector3 rLLU = new Vector3(8f, 0f, -3f);
            Vector3 rLLL = new Vector3(-10f, 0f, 0f);
            Vector3 rRLU = new Vector3(-8f, 0f, 3f);
            Vector3 rRLL = new Vector3(-10f, 0f, 0f);
            Vector3 rTas = new Vector3(-6f, 0f, 0f);
            float pelvY = 0f;
            float speed = 12f;

            switch (CurrentState)
            {
                case HollowEnemyState.Patrolling:
                {
                    float w = spdN;
                    rLLU = new Vector3(sinS * 26f * w, 0f, -2f);
                    rLLL = new Vector3(-Mathf.Max(0f, -sinS) * 26f * w - 6f, 0f, 0f);
                    rRLU = new Vector3(-sinS * 26f * w, 0f, 2f);
                    rRLL = new Vector3(-Mathf.Max(0f, sinS) * 26f * w - 6f, 0f, 0f);
                    rSp = new Vector3(-10f * w - 5f + breath * 1.4f, -sinS * 6f * w, 0f);
                    rCh = new Vector3(-6f * w - 4f, sinS * 10f * w + 10f, 0f);
                    rHd = new Vector3(10f, -10f - sinS * 5f * w, 0f);
                    rALU = new Vector3(0f, 14f - sinS * 20f * w, -62f);
                    rALF = new Vector3(0f, 30f, -10f);
                    rARU = new Vector3(0f, -10f + sinS * 18f * w, 58f);
                    rARF = new Vector3(0f, -22f, 10f);
                    rSw = new Vector3(24f + sinS * 8f * w, 0f, 0f);
                    rPl = new Vector3(-20f * w - 12f + Mathf.Sin(time * 4.2f) * 10f, 0f, 0f);
                    rClk = new Vector3(-18f * w - 10f + Mathf.Sin(time * 3.5f) * 8f, 0f, 0f);
                    rTas = new Vector3(-10f * w - 4f, 0f, 0f);
                    pelvY = Mathf.Abs(cosS) * 0.018f * w;
                    break;
                }

                case HollowEnemyState.CastingOrb:
                {
                    speed = 15f;
                    if (!orbFiredThisCast)
                    {
                        float u = Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.05f, OrbChargeDur));
                        float tremb = Mathf.Sin(time * 38f) * 3.5f * u;
                        // Coil torso back & lift left hand high-side charging the swirling Black Ball!
                        rSp = new Vector3(10f * u, -22f * u, 0f);
                        rCh = new Vector3(8f * u, -24f * u, 0f);
                        rHd = new Vector3(-10f * u, 36f * u, 0f);
                        rALU = new Vector3(tremb, -28f * u + 10f, Mathf.Lerp(-55f, 18f, u));
                        rALF = new Vector3(0f, 44f * u, 20f * u);
                        rARU = new Vector3(0f, 28f * u, 60f);
                        rARF = new Vector3(0f, -18f, 10f);
                        rSw = new Vector3(32f, 0f, 0f);
                        rLLU = new Vector3(-18f * u, 0f, -5f);
                        rLLL = new Vector3(-22f * u, 0f, 0f);
                        rRLU = new Vector3(22f * u, 0f, 5f);
                        rRLL = new Vector3(-22f * u, 0f, 0f);
                        rPl = new Vector3(-26f - u * 16f + Mathf.Sin(time * 16f) * 6f, 0f, 0f);
                        rClk = new Vector3(-22f - u * 18f, 0f, 0f);
                        pelvY = -0.025f * u;
                    }
                    else
                    {
                        // Explosive forward hurl of the Black Ball!
                        speed = 24f;
                        rSp = new Vector3(-22f, 18f, 0f);
                        rCh = new Vector3(-16f, 28f, 0f);
                        rHd = new Vector3(26f, -38f, 0f);
                        rALU = new Vector3(0f, 84f, -6f);
                        rALF = new Vector3(0f, 8f, 0f);
                        rARU = new Vector3(0f, 38f, 56f);
                        rARF = new Vector3(0f, -14f, 6f);
                        rSw = new Vector3(28f, 0f, 0f);
                        rLLU = new Vector3(-26f, 0f, 0f);
                        rLLL = new Vector3(-18f, 0f, 0f);
                        rRLU = new Vector3(34f, 0f, 0f);
                        rRLL = new Vector3(-28f, 0f, 0f);
                        rPl = new Vector3(-48f, 0f, 0f);
                        rClk = new Vector3(-42f, 0f, 0f);
                        pelvY = -0.032f;
                    }
                    break;
                }

                case HollowEnemyState.Charging:
                {
                    speed = 18f;
                    if (chargeTelegraphTimer > 0f)
                    {
                        // Menacing overhead greatsword windup!
                        rSp = new Vector3(12f, 18f, 0f);
                        rCh = new Vector3(10f, 22f, 0f);
                        rHd = new Vector3(-14f, -30f, 0f);
                        rARU = new Vector3(-15f, -32f, -48f);
                        rARF = new Vector3(0f, -35f, -20f);
                        rSw = new Vector3(-25f, 0f, 0f);
                        rALU = new Vector3(0f, 36f, -48f);
                        rLLU = new Vector3(24f, 0f, 0f); rLLL = new Vector3(-28f, 0f, 0f);
                        rRLU = new Vector3(-22f, 0f, 0f); rRLL = new Vector3(-26f, 0f, 0f);
                        pelvY = -0.045f;
                    }
                    else if (attackAnimTimer > 0f)
                    {
                        // Sweeping Abyssal Greatsword cleave!
                        speed = 26f;
                        float swU = 1f - (attackAnimTimer / 0.28f);
                        float arc = Mathf.Lerp(-55f, 48f, swU * swU * (3f - 2f * swU));
                        rSp = new Vector3(-24f, Mathf.Lerp(24f, -26f, swU), 0f);
                        rCh = new Vector3(-18f, Mathf.Lerp(28f, -32f, swU), 0f);
                        rHd = new Vector3(26f, Mathf.Lerp(-32f, 36f, swU), 0f);
                        rARU = new Vector3(0f, Mathf.Lerp(-30f, -86f, swU), arc);
                        rARF = new Vector3(0f, -22f, 0f);
                        rSw = new Vector3(Mathf.Lerp(-28f, 24f, swU), 0f, 0f);
                        rALU = new Vector3(0f, -36f, -44f);
                        rLLU = new Vector3(34f, 0f, 0f); rLLL = new Vector3(-24f, 0f, 0f);
                        rRLU = new Vector3(-30f, 0f, 0f); rRLL = new Vector3(-22f, 0f, 0f);
                        rPl = new Vector3(-52f, 0f, 0f);
                        rClk = new Vector3(-46f, 0f, 0f);
                        pelvY = -0.038f;
                    }
                    else
                    {
                        // Full-speed heavy knight sprint!
                        rSp = new Vector3(-18f, -sinS * 10f, 0f);
                        rCh = new Vector3(-14f, sinS * 14f + 8f, 0f);
                        rHd = new Vector3(20f, -8f, 0f);
                        rLLU = new Vector3(sinS * 42f, 0f, 0f);
                        rLLL = new Vector3(-Mathf.Max(0f, -sinS) * 44f - 10f, 0f, 0f);
                        rRLU = new Vector3(-sinS * 42f, 0f, 0f);
                        rRLL = new Vector3(-Mathf.Max(0f, sinS) * 44f - 10f, 0f, 0f);
                        rALU = new Vector3(0f, -sinS * 38f + 16f, -54f);
                        rALF = new Vector3(0f, 44f, 0f);
                        rARU = new Vector3(0f, 28f + sinS * 14f, 46f);
                        rARF = new Vector3(0f, -18f, 8f);
                        rSw = new Vector3(30f, 0f, 0f);
                        rPl = new Vector3(-44f + Mathf.Sin(time * 10f) * 8f, 0f, 0f);
                        rClk = new Vector3(-38f + cosS * 10f, 0f, 0f);
                        rTas = new Vector3(-22f, 0f, 0f);
                        pelvY = Mathf.Abs(cosS) * 0.032f - 0.025f;
                    }
                    break;
                }

                case HollowEnemyState.BackingAway:
                {
                    rSp = new Vector3(8f, 0f, 0f);
                    rCh = new Vector3(6f, 18f, 0f);
                    rARU = new Vector3(0f, -58f, 18f);
                    rARF = new Vector3(0f, -48f, -14f);
                    rALU = new Vector3(0f, 52f, -22f);
                    rLLU = new Vector3(-sinS * 20f, 0f, 0f);
                    rRLU = new Vector3(sinS * 20f, 0f, 0f);
                    break;
                }

                case HollowEnemyState.Staggered:
                case HollowEnemyState.Dispelled:
                {
                    float sh = Mathf.Sin(time * 42f) * 4f;
                    rSp = new Vector3(-28f, sh, 0f);
                    rCh = new Vector3(-20f, -sh, 0f);
                    rHd = new Vector3(-18f, sh * 1.4f, 8f);
                    rALU = new Vector3(0f, 24f, -76f);
                    rARU = new Vector3(0f, -16f, 74f);
                    rSw = new Vector3(38f, 0f, 0f);
                    rLLU = new Vector3(28f, 0f, -6f); rLLL = new Vector3(-42f, 0f, 0f);
                    rRLU = new Vector3(-14f, 0f, 6f); rRLL = new Vector3(-34f, 0f, 0f);
                    pelvY = -0.085f;
                    break;
                }
            }

            float b = 1f - Mathf.Exp(-speed * dt);
            SetBone(0, pelvis, rPelv, b);
            SetBone(1, spine, rSp, b);
            SetBone(2, chest, rCh, b);
            SetBone(3, neck, rNk, b);
            SetBone(4, head, rHd, b);
            SetBone(5, plume, rPl, b);
            SetBone(6, cloak, rClk, b);
            SetBone(7, armLUpper, rALU, b);
            SetBone(8, armLFore, rALF, b);
            SetBone(9, armRUpper, rARU, b);
            SetBone(10, armRFore, rARF, b);
            SetBone(11, sword, rSw, b);
            SetBone(12, legLUpper, rLLU, b);
            SetBone(13, legLLower, rLLL, b);
            SetBone(14, legRUpper, rRLU, b);
            SetBone(15, legRLower, rRLL, b);
            SetBone(16, tasset, rTas, b);
            if (pelvis != null)
                pelvis.localPosition = Vector3.Lerp(pelvis.localPosition, pelvisRestPos + new Vector3(0f, pelvY, 0f), b);

            if (slashArcRenderer != null)
            {
                slashArcRenderer.enabled = slashArcAlpha > 0.01f;
                slashArcRenderer.color = new Color(0.55f, 0.36f, 0.98f, slashArcAlpha * 0.92f);
                slashArcRenderer.transform.localScale = new Vector3(facing >= 0f ? -1.45f : 1.45f, 1.45f, 1f);
            }
        }

        void AnimateWolf(float dt, float absDx)
        {
            float time = Time.time + animSeed;
            float breath = Mathf.Sin(time * 2.8f);
            float pant = Mathf.Sin(time * 7.2f);
            bool galloping = CurrentState == HollowEnemyState.Charging && chargeTelegraphTimer <= 0f && chargeRecoveryTimer <= 0f;
            // Paw-locked stride frequency calibrated for sleek 1.24-scale wolf legs (eliminates foot-sliding!)
            stridePhase += absDx * (galloping ? 3.85f : 5.05f);

            float half = Mathf.Floor(stridePhase / Mathf.PI);
            if (half != lastHalfStep)
            {
                lastHalfStep = half;
                if (galloping && dustParticles != null) dustParticles.Emit(4);
                else if (smoothedSpeed > 1.2f && dustParticles != null) dustParticles.Emit(1);
            }

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                float targetPy = 0f;
                if (CurrentState == HollowEnemyState.Charging && chargeTelegraphTimer <= 0f && chargeRecoveryTimer <= 0f && attackAnimTimer > 0f)
                {
                    float lu = 1f - (attackAnimTimer / 0.28f);
                    targetPy = Mathf.Sin(lu * Mathf.PI) * 0.26f;
                }
                pounceHeight = Mathf.Lerp(pounceHeight, targetPy, 1f - Mathf.Exp(-18f * dt));
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetFloat(AnimSpeed, smoothedSpeed);
                unityAnimator.SetBool(AnimTelegraph, chargeTelegraphTimer > 0f);
                unityAnimator.SetBool(AnimOrbFired, false);
                unityAnimator.SetBool(AnimIsAttacking, attackAnimTimer > 0f);
                return;
            }

            float sinS = Mathf.Sin(stridePhase);
            float cosS = Mathf.Cos(stridePhase);
            float w = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.25f, PatrolSpeed));

            // Subtle dynamic awareness when Flame Princess enters prowling sightline (< 9 u)
            float alert = 0f;
            float lookPitch = 0f;
            if (player != null && CurrentState == HollowEnemyState.Patrolling)
            {
                Vector2 toP = player.transform.position - transform.position;
                float d = toP.magnitude;
                if (d < 9.5f)
                {
                    alert = Mathf.Clamp01(1f - (d - 3.5f) / 6.0f);
                    lookPitch = Mathf.Clamp(toP.y * 5.5f, -12f, 18f) * alert;
                }
            }

            // Natural lateral curve through spine/neck/tail when turning around
            float bendYaw = turnBend * (facing >= 0f ? -1f : 1f);

            // Organic standing wolf posture (slight natural canine hind-leg angulation — never stiff straight legs!)
            Vector3 rPelv = new Vector3(2f + breath * 0.8f, 0f, 0f);
            Vector3 rSp = new Vector3(-2f + breath * 1.6f, bendYaw * 16f, 0f);
            Vector3 rCh = new Vector3(-breath * 1.4f, bendYaw * 12f, 0f);
            Vector3 rNk = new Vector3(Mathf.Lerp(5f, -10f, alert) + breath * 1.6f, bendYaw * 18f + Mathf.Sin(time * 1.15f) * 7f * (1f - alert), 0f);
            Vector3 rHd = new Vector3(Mathf.Lerp(-3f, 11f, alert) + lookPitch, Mathf.Sin(time * 0.85f) * 5f * (1f - alert), Mathf.Sin(time * 0.7f) * 2.5f);
            Vector3 rJw = new Vector3(Mathf.Lerp(-4f - Mathf.Max(0f, pant) * 4.5f, -14f, alert), 0f, 0f);
            Vector3 rTB = new Vector3(Mathf.Lerp(24f, 6f, alert) + Mathf.Sin(time * 2.6f) * 5f, -bendYaw * 24f + Mathf.Sin(time * 2.1f) * 8f, 0f);
            Vector3 rTT = new Vector3(Mathf.Lerp(-12f, -4f, alert) + Mathf.Cos(time * 2.6f) * 7f, -bendYaw * 20f + Mathf.Cos(time * 2.1f) * 11f, 0f);

            Vector3 rFLU = new Vector3(3f, 0f, 0f), rFLL = new Vector3(-4f, 0f, 0f);
            Vector3 rFRU = new Vector3(-3f, 0f, 0f), rFRL = new Vector3(-3f, 0f, 0f);
            Vector3 rBLU = new Vector3(7f, 0f, 0f), rBLL = new Vector3(-11f, 0f, 0f);
            Vector3 rBRU = new Vector3(4f, 0f, 0f), rBRL = new Vector3(-9f, 0f, 0f);
            float pelvY = -0.01f;
            float targetPounceY = 0f;
            float speed = 13f;

            switch (CurrentState)
            {
                case HollowEnemyState.Patrolling:
                {
                    if (w < 0.08f && patrolPauseTimer > 0f)
                    {
                        // Calm sniffing / scanning pause at patrol edge
                        float sniff = Mathf.Sin(time * 4.6f) * 2.8f;
                        float dip = (1f - alert) * 0.65f;
                        rNk.x -= 16f * dip - sniff * dip;
                        rHd.x += 6f * dip + sniff * dip;
                        rJw.x = -3f - Mathf.Max(0f, pant) * 5f;
                        pelvY = -0.015f + breath * 0.006f;
                    }
                    else
                    {
                        // Smooth 2-beat diagonal timber-wolf trot (FL+BR paired vs FR+BL, crisp swing-phase wrist/hock fold!)
                        float fL = sinS;
                        float fR = -sinS;
                        float bR = Mathf.Sin(stridePhase - 0.22f);
                        float bL = -Mathf.Sin(stridePhase - 0.22f);
                        float amp = Mathf.Lerp(25f, 29f, alert) * w;

                        rFLU = new Vector3(fL * amp + 2f, 0f, 0f);
                        rFLL = new Vector3(-Mathf.Pow(Mathf.Clamp01(Mathf.Cos(stridePhase)), 1.4f) * 34f * w - 4f, 0f, 0f);
                        rFRU = new Vector3(fR * amp + 2f, 0f, 0f);
                        rFRL = new Vector3(-Mathf.Pow(Mathf.Clamp01(-Mathf.Cos(stridePhase)), 1.4f) * 34f * w - 4f, 0f, 0f);

                        rBLU = new Vector3(bL * (amp * 0.92f) + 6f, 0f, 0f);
                        rBLL = new Vector3(-Mathf.Pow(Mathf.Clamp01(-Mathf.Cos(stridePhase - 0.22f)), 1.3f) * 28f * w - 10f, 0f, 0f);
                        rBRU = new Vector3(bR * (amp * 0.92f) + 6f, 0f, 0f);
                        rBRL = new Vector3(-Mathf.Pow(Mathf.Clamp01(Mathf.Cos(stridePhase - 0.22f)), 1.3f) * 28f * w - 10f, 0f, 0f);

                        // Level, efficient wolf back with subtle roll & head stabilization
                        rPelv = new Vector3(cosS * 2.5f * w, -sinS * 3.5f * w, sinS * 2.5f * w);
                        rSp = new Vector3(-cosS * 3.2f * w, sinS * 5f * w + bendYaw * 15f, 0f);
                        rCh = new Vector3(cosS * 2.2f * w, -sinS * 4f * w + bendYaw * 11f, -sinS * 2f * w);
                        rNk = new Vector3(Mathf.Lerp(-4f, -15f, alert) - cosS * 3.5f * w, bendYaw * 16f, 0f);
                        rHd = new Vector3(Mathf.Lerp(5f, 16f, alert) + lookPitch + cosS * 2.8f * w, 0f, 0f);
                        rTB = new Vector3(Mathf.Lerp(18f, 4f, alert) + cosS * 4f * w, -bendYaw * 20f - sinS * 9f * w, 0f);
                        rTT = new Vector3(-10f - cosS * 6f * w, -bendYaw * 18f - sinS * 12f * w, 0f);
                        pelvY = Mathf.Abs(cosS) * 0.022f * w - 0.015f - alert * 0.025f;
                    }
                    break;
                }

                case HollowEnemyState.Charging:
                {
                    speed = 20f;
                    if (chargeTelegraphTimer > 0f)
                    {
                        // Deep predator stalking/pounce bow: shoulders low, hind legs coiled like springs, jaw snarling!
                        float snarl = Mathf.Sin(time * 34f) * 2.5f;
                        rPelv = new Vector3(-12f, 0f, 0f);
                        rSp = new Vector3(8f, 0f, 0f);
                        rCh = new Vector3(10f, 0f, 0f);
                        rNk = new Vector3(-22f, snarl * 0.4f, 0f);
                        rHd = new Vector3(24f, 0f, snarl * 0.5f);
                        rJw = new Vector3(-30f - Mathf.Abs(snarl), 0f, 0f);
                        rTB = new Vector3(-8f, Mathf.Sin(time * 14f) * 6f, 0f);
                        rTT = new Vector3(-10f, 0f, 0f);
                        rFLU = new Vector3(32f, 0f, 0f); rFLL = new Vector3(-42f, 0f, 0f);
                        rFRU = new Vector3(24f, 0f, 0f); rFRL = new Vector3(-38f, 0f, 0f);
                        rBLU = new Vector3(36f, 0f, 0f); rBLL = new Vector3(-48f, 0f, 0f);
                        rBRU = new Vector3(32f, 0f, 0f); rBRL = new Vector3(-44f, 0f, 0f);
                        pelvY = -0.105f;
                    }
                    else if (chargeRecoveryTimer > 0f)
                    {
                        // Cushioned braking skid-stop planting front paws forward!
                        float rk = chargeRecoveryTimer / 0.28f;
                        rPelv = new Vector3(14f * rk, 0f, 0f);
                        rSp = new Vector3(-8f * rk, 0f, 0f);
                        rNk = new Vector3(8f * rk, 0f, 0f);
                        rHd = new Vector3(-6f * rk, 0f, 0f);
                        rJw = new Vector3(-16f * rk - 4f, 0f, 0f);
                        rFLU = new Vector3(36f * rk, 0f, 0f); rFLL = new Vector3(-14f * rk, 0f, 0f);
                        rFRU = new Vector3(30f * rk, 0f, 0f); rFRL = new Vector3(-18f * rk, 0f, 0f);
                        rBLU = new Vector3(24f * rk + 6f, 0f, 0f); rBLL = new Vector3(-36f * rk - 10f, 0f, 0f);
                        rBRU = new Vector3(18f * rk + 4f, 0f, 0f); rBRL = new Vector3(-32f * rk - 8f, 0f, 0f);
                        pelvY = -0.065f * rk;
                    }
                    else if (attackAnimTimer > 0f)
                    {
                        // Parabolic wolf pounce leap & crisp snapping bite!
                        speed = 26f;
                        float lu = 1f - (attackAnimTimer / 0.28f);
                        float arc = Mathf.Sin(lu * Mathf.PI);
                        rPelv = new Vector3(Mathf.Lerp(-16f, 12f, lu), 0f, 0f);
                        rSp = new Vector3(Mathf.Lerp(14f, -6f, lu), 0f, 0f);
                        rCh = new Vector3(8f * arc, 0f, 0f);
                        rNk = new Vector3(-10f, 0f, 0f);
                        rHd = new Vector3(12f, 0f, 0f);
                        rJw = new Vector3(lu < 0.55f ? Mathf.Lerp(-40f, -44f, lu / 0.55f) : Mathf.Lerp(-44f, -2f, (lu - 0.55f) / 0.45f), 0f, 0f);
                        rTB = new Vector3(-18f + lu * 14f, 0f, 0f);
                        rTT = new Vector3(-14f, 0f, 0f);
                        rFLU = new Vector3(52f, 0f, 0f); rFLL = new Vector3(-12f, 0f, 0f);
                        rFRU = new Vector3(44f, 0f, 0f); rFRL = new Vector3(-16f, 0f, 0f);
                        rBLU = new Vector3(-48f, 0f, 0f); rBLL = new Vector3(18f, 0f, 0f);
                        rBRU = new Vector3(-42f, 0f, 0f); rBRL = new Vector3(14f, 0f, 0f);
                        pelvY = 0.04f * arc;
                        targetPounceY = arc * 0.30f;
                    }
                    else
                    {
                        // Authentic 4-beat asymmetric canine rotary gallop (FL -> FR -> BR -> BL) with flexible spine!
                        float pFL = stridePhase;
                        float pFR = stridePhase - 0.48f;
                        float pBR = stridePhase + Mathf.PI + 0.12f;
                        float pBL = stridePhase + Mathf.PI - 0.36f;

                        float sFL = Mathf.Sin(pFL), sFR = Mathf.Sin(pFR);
                        float sBR = Mathf.Sin(pBR), sBL = Mathf.Sin(pBL);
                        float ext = Mathf.Sin(stridePhase - 0.22f); // +1 = fully extended flight, -1 = coiled gathered

                        rPelv = new Vector3(-ext * 12f, 0f, 0f);
                        rSp = new Vector3(ext * 15f, bendYaw * 10f, 0f);
                        rCh = new Vector3(ext * 10f, bendYaw * 8f, 0f);
                        rNk = new Vector3(-ext * 12f - 8f, 0f, 0f);
                        rHd = new Vector3(ext * 8f + 10f, 0f, 0f);
                        rJw = new Vector3(-20f - Mathf.Max(0f, ext) * 10f, 0f, 0f);
                        rTB = new Vector3(-8f - ext * 12f, 0f, 0f);
                        rTT = new Vector3(-6f - Mathf.Sin(stridePhase - 0.65f) * 16f, 0f, 0f);

                        rFLU = new Vector3(sFL * 44f + 4f, 0f, 0f);
                        rFLL = new Vector3(-Mathf.Lerp(10f, 44f, Mathf.Clamp01((-sFL + 0.4f) * 0.8f)), 0f, 0f);
                        rFRU = new Vector3(sFR * 42f + 4f, 0f, 0f);
                        rFLL.x = Mathf.Clamp(rFLL.x, -48f, -6f);
                        rFRL = new Vector3(-Mathf.Lerp(10f, 44f, Mathf.Clamp01((-sFR + 0.4f) * 0.8f)), 0f, 0f);

                        rBLU = new Vector3(sBL * 44f, 0f, 0f);
                        rBLL = new Vector3(sBL < -0.15f ? 16f * (-sBL) : -34f * Mathf.Clamp01(sBL + 0.2f) - 6f, 0f, 0f);
                        rBRU = new Vector3(sBR * 42f, 0f, 0f);
                        rBRL = new Vector3(sBR < -0.15f ? 14f * (-sBR) : -32f * Mathf.Clamp01(sBR + 0.2f) - 6f, 0f, 0f);

                        // Airborne suspension phase right as legs pass mid-gather/extension
                        pelvY = Mathf.Max(0f, ext) * 0.065f - 0.025f;
                        targetPounceY = Mathf.Max(0f, ext - 0.25f) * 0.09f;
                    }
                    break;
                }

                case HollowEnemyState.BackingAway:
                {
                    // Defensive low snarl while stepping backwards with tucked tail
                    rPelv = new Vector3(8f, 0f, 0f);
                    rSp = new Vector3(-6f, 0f, 0f);
                    rNk = new Vector3(-14f, 0f, 0f);
                    rHd = new Vector3(14f, 0f, 0f);
                    rJw = new Vector3(-22f, 0f, 0f);
                    rTB = new Vector3(34f, 0f, 0f);
                    rTT = new Vector3(22f, 0f, 0f);
                    rFLU = new Vector3(-sinS * 20f, 0f, 0f); rFLL = new Vector3(-16f, 0f, 0f);
                    rFRU = new Vector3(sinS * 20f, 0f, 0f);  rFRL = new Vector3(-16f, 0f, 0f);
                    rBLU = new Vector3(sinS * 18f + 6f, 0f, 0f); rBLL = new Vector3(-18f, 0f, 0f);
                    rBRU = new Vector3(-sinS * 18f + 6f, 0f, 0f); rBRL = new Vector3(-18f, 0f, 0f);
                    pelvY = -0.04f;
                    break;
                }

                case HollowEnemyState.Staggered:
                case HollowEnemyState.Dispelled:
                {
                    float sh = Mathf.Sin(time * 38f) * 4.5f;
                    rPelv = new Vector3(12f, 0f, 0f);
                    rSp = new Vector3(-10f, sh, 0f);
                    rNk = new Vector3(-26f, -sh, 0f);
                    rHd = new Vector3(-12f, sh, 10f);
                    rJw = new Vector3(-22f, 0f, 0f);
                    rTB = new Vector3(40f, 0f, 0f);
                    rTT = new Vector3(28f, 0f, 0f);
                    rFLU = new Vector3(18f, 0f, 0f); rFLL = new Vector3(-38f, 0f, 0f);
                    rFRU = new Vector3(-8f, 0f, 0f); rFRL = new Vector3(-32f, 0f, 0f);
                    rBLU = new Vector3(16f, 0f, 0f); rBLL = new Vector3(-32f, 0f, 0f);
                    rBRU = new Vector3(12f, 0f, 0f); rBRL = new Vector3(-28f, 0f, 0f);
                    pelvY = -0.085f;
                    break;
                }
            }

            pounceHeight = Mathf.Lerp(pounceHeight, targetPounceY, 1f - Mathf.Exp(-18f * dt));
            float b = 1f - Mathf.Exp(-speed * dt);
            SetBone(0, pelvis, rPelv, b);
            SetBone(1, spine, rSp, b);
            SetBone(2, chest, rCh, b);
            SetBone(3, neck, rNk, b);
            SetBone(4, head, rHd, b);
            SetBone(5, jaw, rJw, b);
            SetBone(6, tailBase, rTB, b);
            SetBone(7, tailTip, rTT, b);
            SetBone(8, frontLUpper, rFLU, b);
            SetBone(9, frontLLower, rFLL, b);
            SetBone(10, frontRUpper, rFRU, b);
            SetBone(11, frontRLower, rFRL, b);
            SetBone(12, backLUpper, rBLU, b);
            SetBone(13, backLLower, rBLL, b);
            SetBone(14, backRUpper, rBRU, b);
            SetBone(15, backRLower, rBRL, b);
            if (pelvis != null)
                pelvis.localPosition = Vector3.Lerp(pelvis.localPosition, pelvisRestPos + new Vector3(0f, pelvY, 0f), b);
        }

        void ApplyShaderParams(float flash, float stag, float charge, float dispel)
        {
            if (skinnedMesh == null || mpb == null) return;
            skinnedMesh.GetPropertyBlock(mpb);
            mpb.SetFloat(PropHitFlash, flash);
            mpb.SetFloat(PropStagger, stag);
            mpb.SetFloat(PropCharge, charge);
            mpb.SetFloat(PropDispel, dispel);
            skinnedMesh.SetPropertyBlock(mpb);
        }
    }
}

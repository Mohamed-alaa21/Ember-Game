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

    // AI + procedural animation for the two Zone 2 enemies (3D skinned rigs).
    //  Knight: patrols, throws a dark orb from range, charges and slashes up close.
    //  Wolf:   faster melee enemy, follows a paired knight and joins in when the knight is fighting.
    // Killing either one gives back some Flame and spawns a freed spirit that floats up.
    // The bone animation is in HollowEnemyAI.Animation.cs.
    [RequireComponent(typeof(Collider2D))]
    public partial class HollowEnemyAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");

        [Header("Data & Pairing")]
        public HollowEnemyConfig config;
        [Tooltip("Knight this wolf follows (optional).")]
        public HollowEnemyAI pairedLeader;
        [Tooltip("Takes one extra fireball hit (used for the last knight).")]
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

        [Header("Rig")]
        public Transform yawRoot;
        public SkinnedMeshRenderer skinnedMesh;
        public float facingRightYaw = -64f;
        public float facingLeftYaw = 64f;
        public float turnSpeed = 10f;

        [Header("Knight Bones")]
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

        [Header("Wolf Bones (also uses pelvis/spine/chest/neck/head above)")]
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

        [Header("FX / Projectile")]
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
        public HollowEnemyKind Kind => config.kind;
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

        // melee
        float chargeTargetX;
        float chargeTelegraphTimer;
        float chargeElapsed;
        float chargeRecoveryTimer;
        float chargeCooldownTimer;
        bool hasAttackedThisCharge;
        float attackAnimTimer;
        float slashArcAlpha;

        // orb (knight)
        float orbChargeTimer;
        float orbFollowThroughTimer;
        float orbCooldownTimer;
        bool orbFiredThisCast;

        // stagger / back away
        float backAwayTimer;
        float backAwayDir = 1f;
        float staggerTimer;
        int staggerHits;
        float hitFlash;
        float dispelProgress;
        bool hasCountedFreedThisLife;
        Coroutine dispelRoutine;

        // smoothed bone rotations
        readonly Quaternion[] curRots = new Quaternion[22];
        bool rotsInitialized;

        bool CanThrowOrb => Kind == HollowEnemyKind.AbyssKnight && config.canThrowDarkOrb && darkOrbPrefab != null;
        int HitsToDispel => config.hitsToDispel + (isEliteGuardian ? 1 : 0);
        int FlameReward => (isEliteGuardian && config.dispelFlameReward > 0) ? config.dispelFlameReward + 1 : config.dispelFlameReward;

        void Awake()
        {
            if (config == null) Debug.LogError(name + ": HollowEnemyAI has no config", this);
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

            // turn around smoothly, bend the spine a bit while turning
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
                chgGlow = orbFiredThisCast ? Mathf.Clamp01(orbFollowThroughTimer / 0.34f) : Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.1f, config.orbChargeDuration));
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
                    if (Mathf.Abs(dxP) <= 8.5f && Mathf.Abs(player.transform.position.y - transform.position.y) <= config.verticalDetectTolerance + 1.5f)
                        facing = dxP >= 0f ? 1f : -1f;
                }
            }
            else
            {
                float x = transform.position.x + patrolDir * config.patrolSpeed * dt;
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

            // wolf notices the player from further away if its knight is already fighting
            bool leaderAlert = pairedLeader != null && pairedLeader.CurrentState != HollowEnemyState.Dispelled && pairedLeader.IsInCombat;
            float effectiveDetect = leaderAlert ? config.detectionRadius * 1.65f : config.detectionRadius;

            // close -> melee charge (ignored while the player is dashing)
            if (chargeCooldownTimer <= 0f && !player.IsDashing && dist <= effectiveDetect && absY <= config.verticalDetectTolerance)
            {
                BeginCharge(diff.x >= 0f ? 1f : -1f);
                return;
            }

            // further away -> knight throws an orb
            if (CanThrowOrb && orbCooldownTimer <= 0f && absX >= config.orbMinRange && absX <= config.orbThrowRange && absY <= config.verticalDetectTolerance + 1.6f)
            {
                facing = diff.x >= 0f ? 1f : -1f;
                orbChargeTimer = config.orbChargeDuration;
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
            float targetX = player != null ? player.transform.position.x + dir * config.chargeOvershoot : transform.position.x + dir * 3f;
            chargeTargetX = Mathf.Clamp(targetX, minX - 1.4f, maxX + 1.4f);
            chargeTelegraphTimer = config.chargeTelegraphDuration;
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
                float u = Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.05f, config.orbChargeDuration));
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
                    orbCooldownTimer = config.orbCooldown;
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
                    // limit the aim angle to 20 deg, otherwise you can't jump over it
                    float ang = Mathf.Atan2(delta.y, Mathf.Max(0.35f, Mathf.Abs(delta.x)));
                    ang = Mathf.Clamp(ang, -20f * Mathf.Deg2Rad, 20f * Mathf.Deg2Rad);
                    dir = new Vector2(facing * Mathf.Cos(ang), Mathf.Sin(ang)).normalized;
                }
            }

            var orb = Instantiate(darkOrbPrefab, spawn, Quaternion.identity);
            orb.gameObject.SetActive(true);
            orb.Launch(dir, config.orbSpeed, config.orbMaxRange, config.orbHitRadius, config.orbFlameDamage, config.leaveOneFlameIfHealthy);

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
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + facing * config.chargeOvershoot, minX - 1.4f, maxX + 1.4f);
                }
                if (chargeTelegraphTimer <= 0f && dustParticles != null)
                    dustParticles.Emit(10);
                return;
            }

            if (chargeRecoveryTimer > 0f)
            {
                chargeRecoveryTimer -= dt;
                float skid = (chargeRecoveryTimer / 0.28f) * config.patrolSpeed * 0.6f;
                float nx = Mathf.Clamp(transform.position.x + facing * skid * dt, minX - 1.5f, maxX + 1.5f);
                transform.position = new Vector3(nx, transform.position.y, transform.position.z);
                if (chargeRecoveryTimer <= 0f)
                {
                    CurrentState = HollowEnemyState.Patrolling;
                    chargeCooldownTimer = config.chargeCooldown;
                    patrolDir = transform.position.x > (minX + maxX) * 0.5f ? -1 : 1;
                }
                return;
            }

            chargeElapsed += dt;
            float spd = config.patrolSpeed * config.chargeSpeedMultiplier;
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

            if (distToTarget <= 0.06f || chargeElapsed >= config.maxChargeDuration)
            {
                chargeRecoveryTimer = 0.28f;
                if (dustParticles != null) dustParticles.Emit(6);
            }
        }

        void TickBackAway(float dt)
        {
            backAwayTimer -= dt;
            float nx = Mathf.Clamp(transform.position.x + backAwayDir * config.backAwaySpeed * dt, minX - 1.4f, maxX + 1.4f);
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
                staggerTimer = config.staggerDuration;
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
            float dur = config.dispelDissolveDuration;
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
                pc.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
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

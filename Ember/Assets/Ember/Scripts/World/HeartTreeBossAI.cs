using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;
using Ember.UI;

namespace Ember.World
{
    /// <summary>
    /// Zone 4 Final Boss FSM states — integer values match HollowSovereign.controller's "State" parameter!
    /// </summary>
    public enum BossState
    {
        DormantKneel = 0,
        Stalk = 1,
        PhaseRoar = 2,
        ChargeSlash = 3,
        OrbCast = 4,
        LeapSlam = 5,
        Stagger = 6,
        Defeated = 7
    }

    /// <summary>
    /// The Hollow Sovereign — towering 3-phase final boss atop Zone 4 (The Heart Tree).
    /// Driven by Unity's native Animator (HollowSovereign.controller, 11 keyframed .anim clips)
    /// on the 17-bone 3D skinned Artorias rig with sweeping greatsword lunges, Abyssal DarkOrb barrages,
    /// parabolic Leap Slam ground shockwaves, Phase II arena Hand Traps, Phase III Spectral Wolf summon,
    /// and dynamic Heart Tree Ember assist drops so 0 static scene Embers never soft-locks the fight.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class HeartTreeBossAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");

        static readonly int AnimState = Animator.StringToHash("State");
        static readonly int AnimSpeed = Animator.StringToHash("Speed");
        static readonly int AnimTelegraph = Animator.StringToHash("Telegraph");
        static readonly int AnimOrbFired = Animator.StringToHash("OrbFired");
        static readonly int AnimIsAttacking = Animator.StringToHash("IsAttacking");
        static readonly int AnimAttack = Animator.StringToHash("Attack");

        [Header("Data & Story")]
        public HeartTreeBossConfig config;
        public StoryLine bossIntroLine;
        public StoryLine bossPhase2Line;
        public StoryLine bossPhase3Line;
        public StoryLine bossDefeatLine;

        [Header("Unity Animator & 3D Rig")]
        public Animator unityAnimator;
        public Transform yawRoot;
        public SkinnedMeshRenderer skinnedMesh;
        public float facingRightYaw = -64f;
        public float facingLeftYaw = 64f;
        public float turnSpeed = 9f;

        [Header("Arena Bounds & Triggers")]
        public float arenaFloorY = 32f;
        public float arenaMinX = 3.2f;
        public float arenaMaxX = 36.8f;
        public float triggerMinX = 4.5f;
        public float triggerMinY = 31.2f;
        public Vector3 summitCheckpointPos = new Vector3(5.8f, 32.58f, 0f);
        public GameObject[] arenaBarriers;
        public HeartTreeAltar heartTreeAltar;

        [Header("Phase Hazards & Summons")]
        public Zone3EnemyAI[] arenaHandTraps;
        public HollowEnemyAI summonedWolf;

        [Header("Anti-Softlock Heart Tree Ember Drops")]
        public GameObject emberPickupPrefab;
        public Vector3[] emberDropPositions = new Vector3[]
        {
            new Vector3(9.5f, 33.1f, 0f),
            new Vector3(30.5f, 33.1f, 0f),
            new Vector3(20.0f, 35.1f, 0f)
        };

        [Header("Projectiles & FX")]
        public DarkOrb darkOrbPrefab;
        public DarkOrb shockwaveOrbPrefab;
        public Transform orbSpawnPoint;
        public SpriteRenderer handOrbChargeRenderer;
        public Light2D handOrbLight;
        public Light2D bossAuraLight;
        public SpriteRenderer slashArcRenderer;
        public SpriteRenderer freedSpiritRenderer;
        public ParticleSystem shatterParticles;
        public ParticleSystem dustParticles;
        public ParticleSystem abyssSparks;
        public AudioSource humSource;

        public BossState CurrentState { get; private set; } = BossState.DormantKneel;
        public int CurrentHits { get; private set; }
        public int MaxHits => config != null ? config.maxHits : 10;
        public int CurrentPhase { get; private set; } = 1;
        public bool IsFightActive => CurrentState != BossState.DormantKneel && CurrentState != BossState.Defeated;
        public bool IsDefeated => CurrentState == BossState.Defeated;

        Collider2D bodyCol;
        PlayerController2D player;
        Flame playerFlame;
        MaterialPropertyBlock mpb;

        Vector3 spawnPos;
        float facing = -1f;
        float currentYaw = 64f;
        float prevWorldX;
        float smoothedSpeed;

        // Pattern orchestration
        float actionCooldown;
        float stateTimer;
        int attackCycleIndex;
        int hitsSinceStagger;
        bool hasReachedCheckpoint;

        // Charge / Slash
        float chargeTargetX;
        float chargeTelegraphTimer;
        float attackAnimTimer;
        bool hasSlashedThisCharge;
        float slashArcAlpha;

        // Orb Cast
        bool orbFiredThisCast;
        int orbBurstRemaining;
        float orbFollowTimer;

        // Leap Slam
        Vector3 leapStartPos;
        Vector3 leapEndPos;
        float leapElapsed;
        bool slamImpactFired;

        // Phase Roar
        int pendingPhase = 1;
        bool roarBurstDone;

        // Assist Embers
        float assistTimer;
        readonly List<GameObject> spawnedAssistEmbers = new List<GameObject>();

        // Shader & Defeat
        float hitFlash;
        float dispelProgress;
        Coroutine defeatRoutine;

        int Phase2Threshold => config != null ? config.phase2Threshold : 6;
        int Phase3Threshold => config != null ? config.phase3Threshold : 3;
        int HitsPerStagger => config != null ? Mathf.Max(2, config.hitsPerStagger) : 3;
        float StaggerDur => config != null ? config.staggerDuration : 2.6f;
        int StaggerBonus => config != null ? config.staggerFlameBonus : 2;
        float WalkSpd => config != null ? config.walkSpeed : 2.6f;
        float ChargeSpd => config != null ? config.chargeSpeed : 7.4f;
        float ChargeTeleDur => config != null ? config.chargeTelegraphDuration : 0.44f;
        float LeapHeight => config != null ? config.leapHeight : 6.2f;
        float LeapDur => config != null ? config.leapDuration : 0.78f;
        float OrbChargeDur => config != null ? config.orbChargeDuration : 0.62f;
        float OrbSpd => config != null ? config.orbSpeed : 8.8f;
        float ShockSpd => config != null ? config.shockwaveSpeed : 9.2f;
        int OrbDmg => config != null ? config.orbFlameDamage : 2;
        int ShockDmg => config != null ? config.shockwaveFlameDamage : 2;
        int ContactCost => config != null ? config.contactFlameCost : 1;
        float ContactFreeze => config != null ? config.contactFreezeDuration : 0.42f;
        Vector2 Knockback => config != null ? config.knockbackVelocity : new Vector2(7.6f, 5.8f);
        int MinRetryFlame => config != null ? config.minRetryFlame : 5;
        int AssistThreshold => config != null ? config.lowFlameAssistThreshold : 2;
        float AssistCooldown => config != null ? config.assistCooldown : 5.5f;
        int MaxAssistEmbers => config != null ? config.maxAliveAssistEmbers : 2;

        void Awake()
        {
            bodyCol = GetComponent<Collider2D>();
            mpb = new MaterialPropertyBlock();
            spawnPos = transform.position;
            prevWorldX = spawnPos.x;
            CurrentHits = MaxHits;
            CurrentPhase = 1;

            if (unityAnimator == null && yawRoot != null)
                unityAnimator = yawRoot.GetComponent<Animator>();

            currentYaw = facingLeftYaw;
            if (yawRoot != null)
                yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            SetBarriersActive(false);
            SetPhaseAddonsActive(handTraps: false, wolf: false);
            SetHandOrbVisual(0f);
            if (slashArcRenderer != null) slashArcRenderer.enabled = false;
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            if (heartTreeAltar != null) heartTreeAltar.SetUnlocked(false);
        }

        void Start()
        {
            player = FindFirstObjectByType<PlayerController2D>();
            if (player != null) playerFlame = player.GetComponent<Flame>();

            if (humSource != null && AudioManager.Instance != null && AudioManager.Instance.wardenHum != null)
            {
                humSource.clip = AudioManager.Instance.wardenHum;
                humSource.loop = true;
                humSource.spatialBlend = 0.85f;
                humSource.pitch = 0.58f;
                humSource.Play();
            }

            ApplyShaderParams(0f, 0f, 0f, 0f);
            PushAnimatorParams();
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            if (player == null)
            {
                player = FindFirstObjectByType<PlayerController2D>();
                if (player != null) playerFlame = player.GetComponent<Flame>();
            }

            if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 4.8f);
            if (attackAnimTimer > 0f) attackAnimTimer = Mathf.Max(0f, attackAnimTimer - dt);
            if (slashArcAlpha > 0f) slashArcAlpha = Mathf.Max(0f, slashArcAlpha - dt * 4.8f);
            if (actionCooldown > 0f) actionCooldown -= dt;
            if (assistTimer > 0f) assistTimer -= dt;

            if (humSource != null && AudioManager.Instance != null)
            {
                float vol = CurrentState == BossState.Defeated ? 0f : (CurrentState == BossState.DormantKneel ? 0.25f : 0.58f);
                humSource.volume = AudioManager.Instance.sfxVolume * vol;
            }

            switch (CurrentState)
            {
                case BossState.DormantKneel:
                    TickDormant();
                    break;
                case BossState.Stalk:
                    TickStalk(dt);
                    break;
                case BossState.PhaseRoar:
                    TickPhaseRoar(dt);
                    break;
                case BossState.ChargeSlash:
                    TickChargeSlash(dt);
                    break;
                case BossState.OrbCast:
                    TickOrbCast(dt);
                    break;
                case BossState.LeapSlam:
                    TickLeapSlam(dt);
                    break;
                case BossState.Stagger:
                    TickStagger(dt);
                    break;
                case BossState.Defeated:
                    break;
            }

            if (IsFightActive)
                TickHeartTreeEmberAssist();

            // Smooth 3D turning toward player
            float targetYaw = facing >= 0f ? facingRightYaw : facingLeftYaw;
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
            if (yawRoot != null)
                yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            float dx = transform.position.x - prevWorldX;
            prevWorldX = transform.position.x;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, Mathf.Abs(dx) / dt, 1f - Mathf.Exp(-12f * dt));

            if (slashArcRenderer != null)
            {
                slashArcRenderer.enabled = slashArcAlpha > 0.01f;
                Color arcCol = CurrentPhase >= 3
                    ? new Color(1f, 0.56f, 0.20f, slashArcAlpha * 0.95f)
                    : new Color(0.76f, 0.24f, 0.96f, slashArcAlpha * 0.92f);
                slashArcRenderer.color = arcCol;
                slashArcRenderer.transform.localScale = new Vector3(facing >= 0f ? -2.95f : 2.95f, 2.55f, 1f);
            }

            if (bossAuraLight != null)
            {
                if (CurrentState == BossState.Defeated)
                    bossAuraLight.intensity = Mathf.Lerp(bossAuraLight.intensity, 0f, dt * 3f);
                else if (CurrentPhase >= 3)
                {
                    bossAuraLight.color = new Color(1f, 0.52f, 0.16f, 1f);
                    bossAuraLight.intensity = 2.4f + Mathf.Sin(Time.time * 7.5f) * 0.35f;
                }
                else if (CurrentPhase == 2)
                {
                    bossAuraLight.color = new Color(0.88f, 0.26f, 0.54f, 1f);
                    bossAuraLight.intensity = 1.9f + Mathf.Sin(Time.time * 5.2f) * 0.25f;
                }
                else
                {
                    bossAuraLight.color = new Color(0.55f, 0.36f, 0.92f, 1f);
                    bossAuraLight.intensity = CurrentState == BossState.DormantKneel ? 0.75f : 1.45f;
                }
            }

            float phaseCrack = CurrentPhase >= 3 ? 0.42f : (CurrentPhase == 2 ? 0.16f : 0f);
            float stagGlow = CurrentState == BossState.Stagger ? 0.95f : phaseCrack;
            float chgGlow = 0f;
            if (CurrentState == BossState.PhaseRoar) chgGlow = 1f;
            else if (CurrentState == BossState.OrbCast) chgGlow = orbFiredThisCast ? 0.45f : 0.95f;
            else if (CurrentState == BossState.ChargeSlash || CurrentState == BossState.LeapSlam) chgGlow = 0.88f;

            ApplyShaderParams(hitFlash, stagGlow, chgGlow, dispelProgress);
            PushAnimatorParams();
        }

        void PushAnimatorParams()
        {
            if (unityAnimator == null || !unityAnimator.isActiveAndEnabled || unityAnimator.runtimeAnimatorController == null)
                return;

            unityAnimator.SetInteger(AnimState, (int)CurrentState);
            unityAnimator.SetFloat(AnimSpeed, smoothedSpeed);
            unityAnimator.SetBool(AnimTelegraph, chargeTelegraphTimer > 0f);
            unityAnimator.SetBool(AnimOrbFired, orbFiredThisCast);
            unityAnimator.SetBool(AnimIsAttacking, attackAnimTimer > 0f);
        }

        void TickDormant()
        {
            if (player == null || player.ControlsLocked) return;
            if (playerFlame != null && playerFlame.IsExtinguished) return;

            Vector3 p = player.transform.position;
            if (p.y >= triggerMinY && p.x >= triggerMinX && p.x <= arenaMaxX + 1.5f)
                BeginBossFight();
        }

        void BeginBossFight()
        {
            CurrentHits = MaxHits;
            CurrentPhase = 1;
            hitsSinceStagger = 0;
            attackCycleIndex = 0;
            hasReachedCheckpoint = true;

            if (RespawnManager.Instance != null)
                RespawnManager.Instance.SetCheckpoint(summitCheckpointPos, MinRetryFlame);

            // Top player up slightly if they climbed up running on fumes (never below 4 Flame entering finale!)
            if (playerFlame != null && playerFlame.Current < 4)
                playerFlame.Add(4 - playerFlame.Current);

            SetBarriersActive(true);
            pendingPhase = 1;
            roarBurstDone = false;
            stateTimer = 0.95f;
            CurrentState = BossState.PhaseRoar;
            actionCooldown = 0.75f;
            assistTimer = 2.0f;

            string title = config != null ? config.bossTitle : "THE HOLLOW SOVEREIGN";
            string sub = config != null ? config.bossSubtitle : "Last Warden of the Heart Tree";
            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.ShowBossHealthBar(title, sub, CurrentHits, MaxHits, CurrentPhase);

            if (bossIntroLine != null && SubtitleUI.Instance != null)
                SubtitleUI.Instance.ShowLine(bossIntroLine);

            // Shed one welcoming golden ember if player is under 6 Flame so ranged play feels great right away
            if (playerFlame != null && playerFlame.Current <= 5)
                SpawnAssistEmber(0);

            AudioManager.Play(SfxId.WardenCharge, 1.0f, 0.02f);
            CameraFollow2D.Shake(0.28f, 0.45f);
            if (abyssSparks != null) abyssSparks.Emit(24);
        }

        void TickPhaseRoar(float dt)
        {
            stateTimer -= dt;
            FacePlayer();

            if (!roarBurstDone && stateTimer <= 0.55f)
            {
                roarBurstDone = true;
                CurrentPhase = pendingPhase;
                AudioManager.Play(SfxId.LightBurst, 0.85f, 0.05f);
                CameraFollow2D.Shake(0.32f, 0.36f);
                if (abyssSparks != null) abyssSparks.Emit(34);
                if (dustParticles != null) dustParticles.Emit(22);

                if (CurrentPhase == 2)
                {
                    SetPhaseAddonsActive(handTraps: true, wolf: false);
                    SpawnAssistEmber(0);
                    SpawnAssistEmber(1);
                    if (bossPhase2Line != null && SubtitleUI.Instance != null)
                        SubtitleUI.Instance.ShowLine(bossPhase2Line);
                }
                else if (CurrentPhase == 3)
                {
                    SetPhaseAddonsActive(handTraps: true, wolf: true);
                    SpawnAssistEmber(0);
                    SpawnAssistEmber(2);
                    if (bossPhase3Line != null && SubtitleUI.Instance != null)
                        SubtitleUI.Instance.ShowLine(bossPhase3Line);
                }

                if (EmberRuntimeUI.Instance != null)
                    EmberRuntimeUI.Instance.UpdateBossHealthBar(CurrentHits, MaxHits, CurrentPhase, flash: true);
            }

            if (stateTimer <= 0f)
            {
                CurrentState = BossState.Stalk;
                actionCooldown = CurrentPhase == 3 ? 0.45f : 0.72f;
            }
        }

        void TickStalk(float dt)
        {
            if (player == null) return;
            FacePlayer();

            float dx = player.transform.position.x - transform.position.x;
            float absX = Mathf.Abs(dx);
            float spdMul = CurrentPhase == 3 ? 1.38f : (CurrentPhase == 2 ? 1.18f : 1.0f);

            // Stride slowly toward comfortable mid-range pressure
            if (absX > 3.6f)
            {
                float nx = Mathf.Clamp(transform.position.x + Mathf.Sign(dx) * WalkSpd * spdMul * dt, arenaMinX, arenaMaxX);
                transform.position = new Vector3(nx, arenaFloorY, transform.position.z);
            }

            if (actionCooldown > 0f || player.ControlsLocked) return;
            if (playerFlame != null && playerFlame.IsExtinguished) return;

            ChooseNextAttack(absX);
        }

        void ChooseNextAttack(float distX)
        {
            int step = attackCycleIndex++ % 4;
            if (CurrentPhase == 1)
            {
                // Phase I: readable alternation between Sweeping Charge & single DarkOrb
                if (distX <= 6.2f && step != 1) StartChargeSlash();
                else StartOrbCast(burstCount: 1);
            }
            else if (CurrentPhase == 2)
            {
                // Phase II: Charge -> Triple Fan Orb -> Leap Slam Shockwaves!
                if (step == 0) StartChargeSlash();
                else if (step == 1) StartOrbCast(burstCount: 1); // shoots 3-orb fan in Phase II
                else if (step == 2) StartLeapSlam();
                else StartChargeSlash();
            }
            else
            {
                // Phase III: Relentless combo (Leap Slam -> Rapid Double Orb -> Fast Charge -> Leap Slam)
                if (step == 0) StartLeapSlam();
                else if (step == 1) StartOrbCast(burstCount: 2);
                else if (step == 2) StartChargeSlash();
                else StartLeapSlam();
            }
        }

        void StartChargeSlash()
        {
            FacePlayer();
            float target = player != null ? player.transform.position.x + facing * 1.85f : transform.position.x + facing * 6f;
            chargeTargetX = Mathf.Clamp(target, arenaMinX + 0.5f, arenaMaxX - 0.5f);
            chargeTelegraphTimer = CurrentPhase == 3 ? ChargeTeleDur * 0.78f : ChargeTeleDur;
            stateTimer = 1.45f;
            hasSlashedThisCharge = false;
            attackAnimTimer = 0f;
            CurrentState = BossState.ChargeSlash;
            AudioManager.Play(SfxId.WardenCharge, 0.95f, 0.04f);
            if (dustParticles != null) dustParticles.Emit(12);
        }

        void TickChargeSlash(float dt)
        {
            if (chargeTelegraphTimer > 0f)
            {
                chargeTelegraphTimer -= dt;
                FacePlayer();
                if (player != null)
                    chargeTargetX = Mathf.Clamp(player.transform.position.x + facing * 1.85f, arenaMinX + 0.5f, arenaMaxX - 0.5f);
                if (chargeTelegraphTimer <= 0f && dustParticles != null)
                    dustParticles.Emit(16);
                return;
            }

            stateTimer -= dt;
            float spdMul = CurrentPhase == 3 ? 1.24f : (CurrentPhase == 2 ? 1.12f : 1f);
            float nx = Mathf.MoveTowards(transform.position.x, chargeTargetX, ChargeSpd * spdMul * dt);
            transform.position = new Vector3(nx, arenaFloorY, transform.position.z);

            float distToTarget = Mathf.Abs(chargeTargetX - nx);
            float distToPlayer = player != null ? Mathf.Abs(player.transform.position.x - nx) : 99f;

            if (!hasSlashedThisCharge && (distToPlayer <= 3.1f || distToTarget <= 1.8f))
            {
                hasSlashedThisCharge = true;
                attackAnimTimer = 0.34f;
                slashArcAlpha = 1f;
                if (unityAnimator != null && unityAnimator.isActiveAndEnabled)
                    unityAnimator.SetTrigger(AnimAttack);
                AudioManager.Play(SfxId.Dash, 0.95f, 0.06f);
                CameraFollow2D.Shake(0.18f, 0.22f);
                if (abyssSparks != null) abyssSparks.Emit(18);

                // Generous, fair melee cleave arc hitbox right in front of the blade
                if (player != null && !player.IsInvincible)
                {
                    Vector2 d = player.transform.position - transform.position;
                    if (Mathf.Sign(d.x) == Mathf.Sign(facing) && Mathf.Abs(d.x) <= 3.45f && d.y >= -0.3f && d.y <= 2.35f)
                        player.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
                }
            }

            if ((distToTarget <= 0.08f || stateTimer <= 0f) && attackAnimTimer <= 0.04f)
            {
                CurrentState = BossState.Stalk;
                actionCooldown = CurrentPhase == 3 ? 0.65f : (CurrentPhase == 2 ? 0.92f : 1.15f);
            }
        }

        void StartOrbCast(int burstCount)
        {
            FacePlayer();
            orbBurstRemaining = Mathf.Max(1, burstCount);
            orbFiredThisCast = false;
            stateTimer = CurrentPhase == 3 ? OrbChargeDur * 0.80f : OrbChargeDur;
            orbFollowTimer = 0.36f;
            CurrentState = BossState.OrbCast;
            AudioManager.Play(SfxId.WardenCharge, 0.78f, 0.08f);
            if (abyssSparks != null) abyssSparks.Emit(14);
        }

        void TickOrbCast(float dt)
        {
            if (!orbFiredThisCast)
            {
                FacePlayer();
                stateTimer -= dt;
                float u = Mathf.Clamp01(1f - stateTimer / Mathf.Max(0.1f, OrbChargeDur));
                SetHandOrbVisual(u);

                if (stateTimer <= 0f)
                {
                    orbFiredThisCast = true;
                    SetHandOrbVisual(0f);
                    FireBossOrbs();
                }
            }
            else
            {
                orbFollowTimer -= dt;
                if (orbFollowTimer <= 0f)
                {
                    orbBurstRemaining--;
                    if (orbBurstRemaining > 0)
                    {
                        orbFiredThisCast = false;
                        stateTimer = 0.42f;
                        orbFollowTimer = 0.32f;
                    }
                    else
                    {
                        CurrentState = BossState.Stalk;
                        actionCooldown = CurrentPhase == 3 ? 0.78f : (CurrentPhase == 2 ? 1.05f : 1.35f);
                    }
                }
            }
        }

        void FireBossOrbs()
        {
            if (darkOrbPrefab == null) return;
            Vector3 sp = orbSpawnPoint != null
                ? orbSpawnPoint.position
                : transform.position + new Vector3(facing * 1.45f, 2.25f, -0.55f);
            sp.z = -0.55f;

            float baseAng = 0f;
            if (player != null)
            {
                Vector2 delta = ((Vector2)player.transform.position + new Vector2(0f, 0.35f)) - (Vector2)sp;
                baseAng = Mathf.Atan2(delta.y, Mathf.Max(0.5f, Mathf.Abs(delta.x)));
                baseAng = Mathf.Clamp(baseAng, -22f * Mathf.Deg2Rad, 18f * Mathf.Deg2Rad);
            }

            float[] offsetsDeg = CurrentPhase == 1
                ? new[] { 0f }
                : (CurrentPhase == 2 ? new[] { -14f, 0f, 15f } : new[] { -12f, 4f, 18f });

            for (int i = 0; i < offsetsDeg.Length; i++)
            {
                float a = baseAng + offsetsDeg[i] * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(facing * Mathf.Cos(a), Mathf.Sin(a)).normalized;
                var orb = Instantiate(darkOrbPrefab, sp, Quaternion.identity);
                orb.gameObject.SetActive(true);
                orb.Launch(dir, OrbSpd + (CurrentPhase == 3 ? 1.0f : 0f), 26f, 0.36f, OrbDmg, leaveOneFlameIfHealthy: true);
            }

            AudioManager.Play(SfxId.Fireball, 0.95f, 0.04f);
            CameraFollow2D.Shake(0.16f, 0.18f);
            if (abyssSparks != null) abyssSparks.Emit(22);
        }

        void StartLeapSlam()
        {
            FacePlayer();
            leapStartPos = new Vector3(transform.position.x, arenaFloorY, transform.position.z);
            float aimX = player != null ? player.transform.position.x : (arenaMinX + arenaMaxX) * 0.5f;
            aimX = Mathf.Clamp(aimX, arenaMinX + 2.2f, arenaMaxX - 2.2f);
            leapEndPos = new Vector3(aimX, arenaFloorY, transform.position.z);
            leapElapsed = 0f;
            slamImpactFired = false;
            stateTimer = 0.42f; // brief recovery kneeling into impact
            CurrentState = BossState.LeapSlam;
            AudioManager.Play(SfxId.Jump, 1.0f, 0.04f);
            if (dustParticles != null) dustParticles.Emit(20);
        }

        void TickLeapSlam(float dt)
        {
            if (!slamImpactFired)
            {
                leapElapsed += dt;
                float dur = CurrentPhase == 3 ? LeapDur * 0.88f : LeapDur;
                float u = Mathf.Clamp01(leapElapsed / Mathf.Max(0.2f, dur));
                float x = Mathf.Lerp(leapStartPos.x, leapEndPos.x, u);
                float arc = Mathf.Sin(u * Mathf.PI) * LeapHeight;
                transform.position = new Vector3(x, arenaFloorY + arc, transform.position.z);

                if (u >= 1f)
                {
                    slamImpactFired = true;
                    transform.position = leapEndPos;
                    SpawnGroundShockwaves();
                }
            }
            else
            {
                stateTimer -= dt;
                if (stateTimer <= 0f)
                {
                    CurrentState = BossState.Stalk;
                    actionCooldown = CurrentPhase == 3 ? 0.72f : 1.08f;
                }
            }
        }

        void SpawnGroundShockwaves()
        {
            AudioManager.Play(SfxId.WardenDispel, 0.78f, 0.06f);
            CameraFollow2D.Shake(0.36f, 0.38f);
            if (dustParticles != null) dustParticles.Emit(28);
            if (abyssSparks != null) abyssSparks.Emit(24);

            // Launch dual low ground shockwaves (left & right) — jump over or purify with Light Burst [Q]!
            DarkOrb prefab = shockwaveOrbPrefab != null ? shockwaveOrbPrefab : darkOrbPrefab;
            if (prefab != null)
            {
                float y = arenaFloorY + 0.52f;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 sp = new Vector3(transform.position.x + s * 1.35f, y, -0.55f);
                    var wave = Instantiate(prefab, sp, Quaternion.identity);
                    wave.gameObject.SetActive(true);
                    wave.Launch(new Vector2(s, 0f), ShockSpd, 22f, 0.40f, ShockDmg, leaveOneFlameIfHealthy: true);
                }
            }

            // Close slam impact check
            if (player != null && !player.IsInvincible)
            {
                Vector2 d = player.transform.position - transform.position;
                if (Mathf.Abs(d.x) <= 2.65f && d.y >= -0.3f && d.y <= 1.65f)
                    player.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
            }
        }

        void TickStagger(float dt)
        {
            stateTimer -= dt;
            if (stateTimer <= 0f)
            {
                CurrentState = BossState.Stalk;
                actionCooldown = 0.55f;
            }
        }

        void TickHeartTreeEmberAssist()
        {
            if (emberPickupPrefab == null || playerFlame == null || playerFlame.IsExtinguished) return;

            for (int i = spawnedAssistEmbers.Count - 1; i >= 0; i--)
                if (spawnedAssistEmbers[i] == null) spawnedAssistEmbers.RemoveAt(i);

            if (playerFlame.Current <= AssistThreshold && assistTimer <= 0f && spawnedAssistEmbers.Count < MaxAssistEmbers)
            {
                // Drop opposite side from the boss so grabbing it is tactical and rewarding!
                int slot = transform.position.x > (arenaMinX + arenaMaxX) * 0.5f ? 0 : 1;
                SpawnAssistEmber(slot);
                assistTimer = AssistCooldown;
            }
        }

        void SpawnAssistEmber(int slotIndex)
        {
            if (emberPickupPrefab == null || emberDropPositions == null || emberDropPositions.Length == 0) return;
            for (int i = spawnedAssistEmbers.Count - 1; i >= 0; i--)
                if (spawnedAssistEmbers[i] == null) spawnedAssistEmbers.RemoveAt(i);
            if (spawnedAssistEmbers.Count >= MaxAssistEmbers) return;

            Vector3 pos = emberDropPositions[Mathf.Abs(slotIndex) % emberDropPositions.Length];
            // Avoid stacking on top of an existing assist ember
            foreach (var existing in spawnedAssistEmbers)
            {
                if (existing != null && Vector2.Distance(existing.transform.position, pos) < 1.2f)
                {
                    pos = emberDropPositions[(Mathf.Abs(slotIndex) + 1) % emberDropPositions.Length];
                    break;
                }
            }

            var go = Instantiate(emberPickupPrefab, pos, Quaternion.identity);
            go.name = "HeartTreeAssistEmber";
            go.SetActive(true);
            spawnedAssistEmbers.Add(go);
            AudioManager.Play(SfxId.Spark, 0.55f, 0.12f);
        }

        public void OnFireballHit(float staggerOverride)
        {
            if (CurrentState == BossState.Defeated) return;
            if (CurrentState == BossState.DormantKneel)
            {
                BeginBossFight();
                return;
            }

            hitFlash = 1f;
            CurrentHits = Mathf.Max(0, CurrentHits - 1);
            hitsSinceStagger++;

            AudioManager.Play(SfxId.WardenStagger, 0.95f, 0.06f);
            CameraFollow2D.Shake(0.18f, 0.20f);
            if (shatterParticles != null) shatterParticles.Emit(12);

            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.UpdateBossHealthBar(CurrentHits, MaxHits, CurrentPhase, flash: true);

            if (CurrentHits <= 0)
            {
                BeginDefeat();
                return;
            }

            // Phase transitions override normal stagger
            if (CurrentPhase < 2 && CurrentHits <= Phase2Threshold)
            {
                EnterPhaseTransition(2);
                return;
            }
            if (CurrentPhase < 3 && CurrentHits <= Phase3Threshold)
            {
                EnterPhaseTransition(3);
                return;
            }

            // Every Nth hit staggers the Boss & bursts +2 Flame back to the Spirit!
            if (hitsSinceStagger >= HitsPerStagger && CurrentState != BossState.LeapSlam)
            {
                hitsSinceStagger = 0;
                EnterStagger(StaggerDur, grantBonusFlame: true);
            }
        }

        public void OnLightBurst(Vector2 burstOrigin, float duration)
        {
            if (!IsFightActive) return;
            hitFlash = 0.7f;
            // Interrupt charge windup or orb cast cleanly with a tactical Light Burst [Q]!
            if ((CurrentState == BossState.ChargeSlash && chargeTelegraphTimer > 0f) ||
                (CurrentState == BossState.OrbCast && !orbFiredThisCast))
            {
                EnterStagger(Mathf.Min(1.9f, duration), grantBonusFlame: true);
            }
        }

        void EnterPhaseTransition(int nextPhase)
        {
            SetHandOrbVisual(0f);
            chargeTelegraphTimer = 0f;
            attackAnimTimer = 0f;
            transform.position = new Vector3(transform.position.x, arenaFloorY, transform.position.z);
            pendingPhase = nextPhase;
            roarBurstDone = false;
            stateTimer = 0.95f;
            hitsSinceStagger = 0;
            CurrentState = BossState.PhaseRoar;
            AudioManager.Play(SfxId.WardenCharge, 1.0f, 0.02f);
        }

        void EnterStagger(float dur, bool grantBonusFlame)
        {
            SetHandOrbVisual(0f);
            chargeTelegraphTimer = 0f;
            attackAnimTimer = 0f;
            transform.position = new Vector3(transform.position.x, arenaFloorY, transform.position.z);
            stateTimer = dur;
            CurrentState = BossState.Stagger;
            if (shatterParticles != null) shatterParticles.Emit(18);
            if (grantBonusFlame && playerFlame != null && !playerFlame.IsExtinguished && StaggerBonus > 0)
            {
                if (playerFlame.Add(StaggerBonus))
                    AudioManager.Play(SfxId.Pickup, 0.92f, 0.06f);
            }
        }

        void BeginDefeat()
        {
            CurrentState = BossState.Defeated;
            SetHandOrbVisual(0f);
            chargeTelegraphTimer = 0f;
            attackAnimTimer = 0f;
            slashArcAlpha = 0f;
            transform.position = new Vector3(transform.position.x, arenaFloorY, transform.position.z);
            if (bodyCol != null) bodyCol.enabled = false;
            if (humSource != null) humSource.Stop();

            // Cleanly clear stray boss projectiles & silence phase summons
            var strayOrbs = FindObjectsByType<DarkOrb>(FindObjectsSortMode.None);
            foreach (var o in strayOrbs) if (o != null) Destroy(o.gameObject);
            SetPhaseAddonsActive(handTraps: false, wolf: false);
            SetBarriersActive(false);

            if (ZoneManager.Instance != null)
                ZoneManager.Instance.RegisterWardenFreed();

            // Restore +4 Flame so the Spirit approaches the Heart Tree radiant and whole
            if (playerFlame != null && !playerFlame.IsExtinguished)
                playerFlame.Add(4);

            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.HideBossHealthBar();

            if (ColorRestore.Instance != null)
                ColorRestore.Instance.AddRestoreCircle(transform.position, 28f, 3.2f, subtleShimmer: true);

            if (AudioManager.Instance != null)
                AudioManager.Instance.AddMusicLayer();

            if (bossDefeatLine != null && SubtitleUI.Instance != null)
                SubtitleUI.Instance.ShowLine(bossDefeatLine);

            AudioManager.Play(SfxId.WardenDispel, 1.0f, 0.01f);
            CameraFollow2D.Shake(0.45f, 0.65f);
            if (shatterParticles != null) shatterParticles.Emit(52);
            if (abyssSparks != null) abyssSparks.Emit(38);

            defeatRoutine = StartCoroutine(DefeatRoutine());
        }

        IEnumerator DefeatRoutine()
        {
            // Brief dignified kneeling moment before shattering into golden light
            yield return new WaitForSeconds(0.95f);

            float dur = 1.65f;
            float t = 0f;
            if (freedSpiritRenderer != null)
            {
                freedSpiritRenderer.gameObject.SetActive(true);
                freedSpiritRenderer.transform.localPosition = new Vector3(0f, 2.2f, -0.45f);
                freedSpiritRenderer.color = new Color(1f, 0.94f, 0.72f, 0f);
            }

            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                dispelProgress = u;
                ApplyShaderParams(0f, 1f - u, 0f, u);
                if (freedSpiritRenderer != null)
                {
                    float sway = Mathf.Sin(u * Mathf.PI * 3f) * 0.42f;
                    freedSpiritRenderer.transform.localPosition = new Vector3(sway, 2.2f + u * 2.8f, -0.45f);
                    freedSpiritRenderer.color = new Color(1f, 0.95f, 0.76f, Mathf.Sin(u * Mathf.PI * 0.85f));
                }
                yield return null;
            }

            if (skinnedMesh != null) skinnedMesh.enabled = false;
            if (heartTreeAltar != null) heartTreeAltar.SetUnlocked(true);
            AudioManager.Play(SfxId.PortalOpen, 1.0f, 0f);

            float rise = 0f;
            while (rise < 2.1f && freedSpiritRenderer != null)
            {
                rise += Time.deltaTime;
                float u = Mathf.Clamp01(rise / 2.1f);
                float sway = Mathf.Sin((1f + u * 1.5f) * Mathf.PI * 2f) * 0.5f;
                freedSpiritRenderer.transform.localPosition = new Vector3(sway, 5.0f + u * 3.2f, -0.45f);
                freedSpiritRenderer.color = new Color(0.88f, 0.98f, 1f, (1f - u) * 0.92f);
                yield return null;
            }

            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            defeatRoutine = null;
        }

        public void ResetBossForRespawn()
        {
            if (CurrentState == BossState.Defeated) return;
            if (defeatRoutine != null)
            {
                StopCoroutine(defeatRoutine);
                defeatRoutine = null;
            }

            transform.position = spawnPos;
            prevWorldX = spawnPos.x;
            CurrentHits = MaxHits;
            CurrentPhase = 1;
            CurrentState = BossState.DormantKneel;
            hitsSinceStagger = 0;
            attackCycleIndex = 0;
            chargeTelegraphTimer = 0f;
            attackAnimTimer = 0f;
            slashArcAlpha = 0f;
            orbFiredThisCast = false;
            hitFlash = 0f;
            dispelProgress = 0f;
            facing = -1f;
            currentYaw = facingLeftYaw;
            if (yawRoot != null) yawRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            if (bodyCol != null) bodyCol.enabled = true;
            if (skinnedMesh != null) skinnedMesh.enabled = true;
            SetHandOrbVisual(0f);
            SetBarriersActive(false);
            SetPhaseAddonsActive(handTraps: false, wolf: false);
            ClearAssistEmbers();
            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.HideBossHealthBar();
            ApplyShaderParams(0f, 0f, 0f, 0f);
            PushAnimatorParams();

            if (hasReachedCheckpoint && playerFlame != null && playerFlame.Current < MinRetryFlame)
                playerFlame.SetImmediate(MinRetryFlame, notify: true);
        }

        void ClearAssistEmbers()
        {
            foreach (var e in spawnedAssistEmbers)
                if (e != null) Destroy(e);
            spawnedAssistEmbers.Clear();
        }

        void SetBarriersActive(bool active)
        {
            if (arenaBarriers == null) return;
            for (int i = 0; i < arenaBarriers.Length; i++)
                if (arenaBarriers[i] != null) arenaBarriers[i].SetActive(active);
        }

        void SetPhaseAddonsActive(bool handTraps, bool wolf)
        {
            if (arenaHandTraps != null)
            {
                for (int i = 0; i < arenaHandTraps.Length; i++)
                {
                    var ht = arenaHandTraps[i];
                    if (ht == null) continue;
                    bool wasActive = ht.gameObject.activeSelf;
                    ht.gameObject.SetActive(handTraps);
                    if (handTraps && !wasActive) ht.RespawnEnemy();
                }
            }
            if (summonedWolf != null)
            {
                bool wasActive = summonedWolf.gameObject.activeSelf;
                summonedWolf.gameObject.SetActive(wolf);
                if (wolf && !wasActive) summonedWolf.RespawnEnemy();
            }
        }

        void FacePlayer()
        {
            if (player == null) return;
            float dx = player.transform.position.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.25f) facing = dx >= 0f ? 1f : -1f;
        }

        void SetHandOrbVisual(float charge01)
        {
            if (handOrbChargeRenderer != null)
            {
                bool active = charge01 > 0.01f;
                handOrbChargeRenderer.enabled = active;
                if (active)
                {
                    float sc = Mathf.Lerp(0.10f, 0.46f, charge01 * charge01 * (3f - 2f * charge01));
                    float wob = 1f + Mathf.Sin(Time.time * 30f) * 0.12f;
                    handOrbChargeRenderer.transform.localScale = Vector3.one * (sc * wob);
                    handOrbChargeRenderer.transform.Rotate(0f, 0f, -460f * Time.deltaTime);
                    handOrbChargeRenderer.color = new Color(1f, 0.9f, 0.95f, Mathf.Clamp01(charge01 * 1.35f));
                }
            }
            if (handOrbLight != null)
            {
                handOrbLight.enabled = charge01 > 0.01f;
                handOrbLight.intensity = charge01 * 2.8f;
                handOrbLight.pointLightOuterRadius = Mathf.Lerp(0.8f, 3.6f, charge01);
            }
        }

        void OnTriggerStay2D(Collider2D other)
        {
            if (!IsFightActive || CurrentState == BossState.Stagger || CurrentState == BossState.PhaseRoar)
                return;
            if (!other.CompareTag("Player")) return;

            var pc = other.GetComponentInParent<PlayerController2D>();
            if (pc != null && !pc.IsInvincible)
                pc.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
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

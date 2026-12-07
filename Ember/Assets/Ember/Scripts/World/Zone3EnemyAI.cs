using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    public enum Zone3EnemyState
    {
        IdleOrPatrol,
        Telegraph,
        Attacking,
        Retracting,
        Suppressed, // pushed back / forced underground by Light Burst [Q]
        Staggered,
        Dispelled
    }

    /// <summary>
    /// 3D skinned-rig AI & procedural animator for Zone 3 (The Broken Bridges) enemies:
    ///   - HandTrap (hand_monster.glb): 12 grasping arms + spinning ground vortex that lurk beneath the ground,
    ///     shudder in warning when the player steps close, then erupt straight skyward to snatch & drain Flame!
    ///   - MonsterPlant (monster_plant.glb): swaying bioluminescent carnivorous plant with lunge chomp & venom spit.
    ///   - VampireFly (vampire_fly.glb): flapping 11-bone aerial hunter patrolling chasms & swooping down at the player.
    /// Dispelling any enemy grants Flame health (clamped to max 10) and releases a rising Freed Spirit.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class Zone3EnemyAI : MonoBehaviour
    {
        static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        static readonly int PropStagger = Shader.PropertyToID("_StaggerAmount");
        static readonly int PropCharge = Shader.PropertyToID("_ChargeGlow");
        static readonly int PropDispel = Shader.PropertyToID("_DispelAmount");
        static readonly int PropClipY = Shader.PropertyToID("_ClipWorldY");

        [Header("Config & Bounds")]
        public Zone3EnemyConfig config;
        public float minX;
        public float maxX;
        [Tooltip("For HandTrap: buried Y offset fraction while lurking (keeps eerie fingertips peeking above the vortex).")]
        public float handBuriedY = -0.74f;
        public float handEruptY = 0.04f;

        [Header("Unity Animator")]
        public Animator unityAnimator;
        public bool useUnityAnimator = true;

        static readonly int AnimState = Animator.StringToHash("State");
        static readonly int AnimIsRanged = Animator.StringToHash("IsRanged");

        bool UsingUnityAnimator => useUnityAnimator && unityAnimator != null && unityAnimator.runtimeAnimatorController != null;

        [Header("Visual & Skinned Mesh")]
        public Transform visualRoot;
        public SkinnedMeshRenderer skinnedMesh;
        public Transform vortexRoot;
        public MeshRenderer vortexRenderer;
        public Light2D trapGlowLight;
        public float facingRightYaw = -68f;
        public float facingLeftYaw = 68f;

        [Header("HandTrap Bones (12 individual arms)")]
        public Transform[] handArms;

        [Header("MonsterPlant Bones (6-bone spline)")]
        public Transform plantBase;
        public Transform stemLow;
        public Transform stemMid;
        public Transform plantNeck;
        public Transform plantHead;
        public Transform plantJaw;
        public DarkOrb venomOrbPrefab;
        public Transform spitSpawnPoint;

        [Header("VampireFly Bones (11-bone skeleton)")]
        public Transform flyBody;
        public Transform flyChest;
        public Transform flyHead;
        public Transform wingLIn;
        public Transform wingLOut;
        public Transform wingRIn;
        public Transform wingROut;
        public Transform flyArmL;
        public Transform flyArmR;
        public Transform flyLegs;
        public Transform flyTail;

        [Header("FX & Audio")]
        public SpriteRenderer freedSpiritRenderer;
        public ParticleSystem shatterParticles;
        public ParticleSystem dustParticles;
        public ParticleSystem accentSparks;
        public AudioSource humSource;

        public Zone3EnemyState CurrentState { get; private set; } = Zone3EnemyState.IdleOrPatrol;
        public Zone3EnemyKind Kind => config != null ? config.kind : Zone3EnemyKind.HandTrap;

        Collider2D bodyCol;
        PlayerController2D player;
        MaterialPropertyBlock mpb;

        Vector3 spawnPos;
        float facing = -1f;
        float currentYaw = 68f;
        int patrolDir = -1;
        float animSeed;

        float stateTimer;
        float cooldownTimer;
        float spitCooldownTimer;
        bool actionFiredThisState;
        bool isPlantRangedCast;

        // HandTrap dynamic emerge progress (0 = buried lurking fingertips, 1 = fully erupted skyward!)
        float handEmerge01;
        float handClawCurl01;
        float vortexSpinAngle;
        Vector3[] armRestDirs;

        // VampireFly hover & swoop curve
        Vector3 swoopStart;
        Vector3 swoopTarget;
        float swoopElapsed;
        float suppressDir = 1f;

        // Combat status
        int staggerHits;
        float hitFlash;
        float dispelProgress;
        bool hasCountedFreed;
        Coroutine dispelRoutine;

        float DetectR => config != null ? config.detectionRadius : 5.5f;
        float VertTol => config != null ? config.verticalDetectTolerance : 3.2f;
        float PatrolSpd => config != null ? config.patrolSpeed : 2.4f;
        float TriggerR => config != null ? config.triggerRadius : 1.65f;
        float TelegraphDur => config != null ? config.telegraphDuration : 0.40f;
        float AttackDur => config != null ? config.attackDuration : 0.82f;
        float CooldownDur => config != null ? config.cooldownDuration : 1.9f;
        float SwoopSpd => config != null ? config.swoopSpeed : 6.8f;
        bool CanSpit => Kind == Zone3EnemyKind.MonsterPlant && config != null && config.canSpitVenom && venomOrbPrefab != null;
        int HitsToDispel => config != null ? config.hitsToDispel : 2;
        int FlameReward => config != null ? config.dispelFlameReward : 3;
        int ContactCost => config != null ? config.contactFlameCost : 1;
        float ContactFreeze => config != null ? config.contactFreezeDuration : 0.45f;
        Vector2 Knockback => config != null ? config.knockbackVelocity : new Vector2(6.4f, 5.4f);

        void Awake()
        {
            bodyCol = GetComponent<Collider2D>();
            mpb = new MaterialPropertyBlock();
            spawnPos = transform.position;
            if (maxX <= minX)
            {
                minX = spawnPos.x - 4f;
                maxX = spawnPos.x + 4f;
            }

            if (Kind == Zone3EnemyKind.HandTrap && handArms != null && handArms.Length > 0)
            {
                armRestDirs = new Vector3[handArms.Length];
                for (int i = 0; i < handArms.Length; i++)
                {
                    if (handArms[i] == null) continue;
                    Vector3 d = new Vector3(handArms[i].localPosition.x, 0f, handArms[i].localPosition.z);
                    armRestDirs[i] = d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
                }
            }

            if (unityAnimator == null && visualRoot != null)
                unityAnimator = visualRoot.GetComponent<Animator>();

            if (Kind != Zone3EnemyKind.HandTrap)
            {
                currentYaw = facingLeftYaw;
                if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);
            }
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
        }

        void Start()
        {
            animSeed = Random.Range(0f, 14f);
            player = FindFirstObjectByType<PlayerController2D>();
            spitCooldownTimer = Random.Range(0.7f, 1.5f);

            if (humSource != null && AudioManager.Instance != null && AudioManager.Instance.wardenHum != null)
            {
                humSource.clip = AudioManager.Instance.wardenHum;
                humSource.loop = true;
                humSource.spatialBlend = 1f;
                humSource.pitch = Kind == Zone3EnemyKind.VampireFly ? 1.45f : (Kind == Zone3EnemyKind.HandTrap ? 0.68f : 0.94f);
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
            CurrentState = Zone3EnemyState.IdleOrPatrol;
            stateTimer = 0f;
            cooldownTimer = 0f;
            spitCooldownTimer = 1.0f;
            actionFiredThisState = false;
            handEmerge01 = 0f;
            handClawCurl01 = 0f;
            staggerHits = 0;
            hitFlash = 0f;
            dispelProgress = 0f;
            hasCountedFreed = false;
            patrolDir = -1;
            facing = -1f;

            if (bodyCol != null) bodyCol.enabled = true;
            if (skinnedMesh != null) skinnedMesh.enabled = true;
            if (vortexRenderer != null) vortexRenderer.enabled = true;
            if (trapGlowLight != null) trapGlowLight.enabled = true;
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            if (humSource != null && humSource.clip != null && !humSource.isPlaying) humSource.Play();
            ApplyShaderParams(0f, 0f, 0f, 0f);
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            if (player == null) player = FindFirstObjectByType<PlayerController2D>();
            if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 5.2f);
            if (cooldownTimer > 0f) cooldownTimer -= dt;
            if (spitCooldownTimer > 0f) spitCooldownTimer -= dt;

            if (humSource != null && AudioManager.Instance != null)
            {
                float volMul = Kind == Zone3EnemyKind.HandTrap ? 0.28f : 0.36f;
                humSource.volume = CurrentState == Zone3EnemyState.Dispelled ? 0f : AudioManager.Instance.sfxVolume * volMul;
            }

            switch (Kind)
            {
                case Zone3EnemyKind.HandTrap:
                    TickHandTrap(dt);
                    break;
                case Zone3EnemyKind.MonsterPlant:
                    TickMonsterPlant(dt);
                    break;
                case Zone3EnemyKind.VampireFly:
                    TickVampireFly(dt);
                    break;
            }

            float stagGlow = CurrentState == Zone3EnemyState.Staggered ? Mathf.Clamp01(0.65f + staggerHits * 0.22f) : 0f;
            float chgGlow = (CurrentState == Zone3EnemyState.Telegraph || CurrentState == Zone3EnemyState.Attacking) ? 0.92f : 0f;
            ApplyShaderParams(hitFlash, stagGlow, chgGlow, dispelProgress);
        }

        bool PlayerAliveAndReady(out Vector2 diff)
        {
            diff = Vector2.zero;
            if (player == null || player.ControlsLocked) return false;
            var fl = player.GetComponent<Flame>();
            if (fl != null && fl.IsExtinguished) return false;
            diff = player.transform.position - transform.position;
            return true;
        }

        // =================================================================
        // 1. GROUND HAND TRAP (hand_monster.glb — 12 arms + spinning vortex)
        // =================================================================
        void TickHandTrap(float dt)
        {
            float t = Time.time + animSeed;
            float targetEmerge = 0.06f + Mathf.Sin(t * 2.2f) * 0.025f;
            float targetCurl = 0.12f;
            float emergeSpeed = 6f;
            float spinSpeed = 48f;
            float lightInt = 0.55f + Mathf.Sin(t * 3.1f) * 0.14f;
            Color lightCol = new Color(0.55f, 0.26f, 0.85f, 1f);

            switch (CurrentState)
            {
                case Zone3EnemyState.IdleOrPatrol:
                    if (cooldownTimer <= 0f && PlayerAliveAndReady(out Vector2 d))
                    {
                        if (Mathf.Abs(d.x) <= TriggerR && d.y >= -0.4f && d.y <= 1.85f)
                        {
                            CurrentState = Zone3EnemyState.Telegraph;
                            stateTimer = TelegraphDur;
                            actionFiredThisState = false;
                            AudioManager.Play(SfxId.WardenCharge, 0.72f, 0.08f);
                            if (dustParticles != null) dustParticles.Emit(10);
                        }
                    }
                    break;

                case Zone3EnemyState.Telegraph:
                    stateTimer -= dt;
                    targetEmerge = 0.24f + Mathf.Sin(t * 42f) * 0.05f;
                    targetCurl = -0.35f; // fingers splay wide open right before snapping shut!
                    emergeSpeed = 16f;
                    spinSpeed = 290f;
                    lightInt = 1.65f;
                    lightCol = new Color(0.95f, 0.24f, 0.52f, 1f);
                    if (stateTimer <= 0f)
                    {
                        CurrentState = Zone3EnemyState.Attacking;
                        stateTimer = AttackDur;
                        actionFiredThisState = false;
                        AudioManager.Play(SfxId.Dash, 0.9f, 0.12f);
                        CameraFollow2D.Shake(0.16f, 0.18f);
                        if (dustParticles != null) dustParticles.Emit(18);
                        if (accentSparks != null) accentSparks.Emit(16);
                    }
                    break;

                case Zone3EnemyState.Attacking:
                    stateTimer -= dt;
                    float u = 1f - Mathf.Clamp01(stateTimer / Mathf.Max(0.05f, AttackDur));
                    targetEmerge = 1.0f;
                    // Shoot straight up splayed, then SNAP inward into a clutching claw cage!
                    targetCurl = u < 0.28f ? -0.32f : Mathf.Lerp(-0.32f, 0.88f, Mathf.Clamp01((u - 0.28f) / 0.35f));
                    emergeSpeed = 24f;
                    spinSpeed = 380f;
                    lightInt = 2.05f;
                    lightCol = new Color(0.92f, 0.20f, 0.42f, 1f);

                    // Grab damage check during active eruption burst!
                    if (!actionFiredThisState && u >= 0.10f && u <= 0.78f && PlayerAliveAndReady(out Vector2 gd))
                    {
                        if (!player.IsInvincible && Mathf.Abs(gd.x) <= 1.25f && gd.y >= -0.2f && gd.y <= 1.85f)
                        {
                            actionFiredThisState = true;
                            player.ApplyContactHit(transform.position, ContactCost, ContactFreeze + 0.18f, new Vector2(Knockback.x * 0.72f, Knockback.y * 1.1f));
                            CameraFollow2D.Shake(0.24f, 0.26f);
                            if (accentSparks != null) accentSparks.Emit(18);
                        }
                    }

                    if (stateTimer <= 0f)
                    {
                        CurrentState = Zone3EnemyState.Retracting;
                        stateTimer = 0.55f;
                    }
                    break;

                case Zone3EnemyState.Retracting:
                    stateTimer -= dt;
                    targetEmerge = 0.02f;
                    targetCurl = 0.45f;
                    emergeSpeed = 5.5f;
                    spinSpeed = 95f;
                    if (stateTimer <= 0f)
                    {
                        cooldownTimer = CooldownDur;
                        CurrentState = Zone3EnemyState.IdleOrPatrol;
                    }
                    break;

                case Zone3EnemyState.Suppressed:
                    stateTimer -= dt;
                    targetEmerge = -0.18f; // Driven deep underground by Light Burst [Q]!
                    targetCurl = 0.65f;
                    emergeSpeed = 12f;
                    spinSpeed = 18f;
                    lightInt = 0.18f;
                    if (stateTimer <= 0f)
                        CurrentState = Zone3EnemyState.IdleOrPatrol;
                    break;

                case Zone3EnemyState.Staggered:
                    stateTimer -= dt;
                    targetEmerge = 0.68f; // Exposed scorching hands so 2nd Fireball finishes it cleanly!
                    targetCurl = -0.42f;
                    emergeSpeed = 14f;
                    spinSpeed = 32f;
                    lightInt = 1.4f;
                    lightCol = new Color(1f, 0.62f, 0.18f, 1f);
                    if (stateTimer <= 0f)
                    {
                        staggerHits = 0;
                        CurrentState = Zone3EnemyState.Retracting;
                        stateTimer = 0.45f;
                    }
                    break;

                case Zone3EnemyState.Dispelled:
                    targetEmerge = handEmerge01;
                    spinSpeed = 15f;
                    lightInt = (1f - dispelProgress) * 1.6f;
                    break;
            }

            float k = 1f - Mathf.Exp(-emergeSpeed * dt);
            handEmerge01 = Mathf.Lerp(handEmerge01, targetEmerge, k);
            handClawCurl01 = Mathf.Lerp(handClawCurl01, targetCurl, k);

            if (visualRoot != null)
            {
                float ly = Mathf.Lerp(handBuriedY, handEruptY, handEmerge01);
                float jitterX = (CurrentState == Zone3EnemyState.Telegraph || CurrentState == Zone3EnemyState.Staggered)
                    ? Mathf.Sin(t * 54f) * 0.045f : 0f;
                visualRoot.localPosition = new Vector3(jitterX, ly, 0f);
            }

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetBool(AnimIsRanged, false);
            }
            else if (handArms != null && armRestDirs != null)
            {
                // Individually animate all 12 grasping arms (writhing outward/inward + twist!)
                for (int i = 0; i < handArms.Length; i++)
                {
                    var arm = handArms[i];
                    if (arm == null) continue;
                    float phase = i * 1.17f + t * (CurrentState == Zone3EnemyState.Attacking ? 12.5f : 3.6f);
                    float writhe = Mathf.Sin(phase) * (CurrentState == Zone3EnemyState.Attacking ? 15f : 8f);
                    float twist = Mathf.Cos(phase * 0.8f) * 14f;
                    Vector3 radial = armRestDirs[i];
                    // Positive handClawCurl01 tilts each arm INWARD toward trap center (0, y, 0)!
                    float tilt = handClawCurl01 * 26f + writhe;
                    float rx = radial.z * tilt;
                    float rz = -radial.x * tilt;
                    arm.localRotation = Quaternion.Euler(rx, twist, rz);
                }
            }

            if (vortexRoot != null)
            {
                vortexSpinAngle += spinSpeed * dt;
                // Tilt slightly toward orthographic camera (24 deg X) so the swirling ground portal is always unmistakably readable!
                vortexRoot.localRotation = Quaternion.Euler(24f, vortexSpinAngle, 0f);
                float vSc = CurrentState == Zone3EnemyState.Attacking ? 1.18f : (CurrentState == Zone3EnemyState.Telegraph ? 1.10f : 1.0f);
                vortexRoot.localScale = Vector3.Lerp(vortexRoot.localScale, Vector3.one * vSc, dt * 10f);
            }

            if (trapGlowLight != null)
            {
                trapGlowLight.color = lightCol;
                trapGlowLight.intensity = lightInt;
            }
        }

        // =================================================================
        // 2. MONSTER PLANT (monster_plant.glb — 6-bone chomper & spitter)
        // =================================================================
        void TickMonsterPlant(float dt)
        {
            float t = Time.time + animSeed;
            float sway = Mathf.Sin(t * 2.1f);
            float sway2 = Mathf.Cos(t * 3.2f);

            if (CurrentState == Zone3EnemyState.IdleOrPatrol && PlayerAliveAndReady(out Vector2 pd))
            {
                if (Mathf.Abs(pd.x) > 0.35f) facing = pd.x >= 0f ? 1f : -1f;
                float dist = pd.magnitude;
                if (cooldownTimer <= 0f && dist <= TriggerR && Mathf.Abs(pd.y) <= VertTol)
                {
                    isPlantRangedCast = false;
                    CurrentState = Zone3EnemyState.Telegraph;
                    stateTimer = TelegraphDur;
                    actionFiredThisState = false;
                    AudioManager.Play(SfxId.WardenCharge, 0.72f, 0.08f);
                }
                else if (CanSpit && spitCooldownTimer <= 0f && Mathf.Abs(pd.x) >= config.spitMinRange && Mathf.Abs(pd.x) <= config.spitRange && Mathf.Abs(pd.y) <= VertTol + 1.8f)
                {
                    isPlantRangedCast = true;
                    CurrentState = Zone3EnemyState.Telegraph;
                    stateTimer = 0.54f;
                    actionFiredThisState = false;
                    if (accentSparks != null) accentSparks.Emit(8);
                }
            }
            else if (CurrentState == Zone3EnemyState.Telegraph)
            {
                stateTimer -= dt;
                if (player != null)
                {
                    float dxP = player.transform.position.x - transform.position.x;
                    if (Mathf.Abs(dxP) > 0.35f) facing = dxP >= 0f ? 1f : -1f;
                }
                if (stateTimer <= 0f)
                {
                    CurrentState = Zone3EnemyState.Attacking;
                    stateTimer = isPlantRangedCast ? 0.36f : 0.42f;
                    actionFiredThisState = false;
                    if (isPlantRangedCast)
                    {
                        SpitVenomOrb();
                    }
                    else
                    {
                        AudioManager.Play(SfxId.Dash, 0.85f, 0.10f);
                        if (accentSparks != null) accentSparks.Emit(10);
                    }
                }
            }
            else if (CurrentState == Zone3EnemyState.Attacking)
            {
                stateTimer -= dt;
                if (!isPlantRangedCast && !actionFiredThisState && PlayerAliveAndReady(out Vector2 md))
                {
                    if (!player.IsInvincible && md.magnitude <= TriggerR + 0.55f && Mathf.Sign(md.x) == Mathf.Sign(facing))
                    {
                        actionFiredThisState = true;
                        player.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
                    }
                }
                if (stateTimer <= 0f)
                {
                    if (isPlantRangedCast) spitCooldownTimer = config.spitCooldown;
                    else cooldownTimer = CooldownDur;
                    CurrentState = Zone3EnemyState.IdleOrPatrol;
                }
            }
            else if (CurrentState == Zone3EnemyState.Suppressed || CurrentState == Zone3EnemyState.Staggered)
            {
                stateTimer -= dt;
                if (stateTimer <= 0f)
                {
                    if (CurrentState == Zone3EnemyState.Staggered) staggerHits = 0;
                    CurrentState = Zone3EnemyState.IdleOrPatrol;
                }
            }

            float targetYaw = facing >= 0f ? facingRightYaw : facingLeftYaw;
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, 1f - Mathf.Exp(-7f * dt));
            if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetBool(AnimIsRanged, isPlantRangedCast);
                return;
            }

            // Upward spline bones: -rx leans forward (-Z), +rx coils backward (+Z)
            float sLow = sway * 5f;
            float sMid = sway * 8f - 4f;
            float sNk = -sway2 * 9f - 4f;
            float sHd = sway2 * 7f;
            float sJaw = -6f - (0.5f + 0.5f * Mathf.Sin(t * 3.8f)) * 12f;
            float blend = 10f;

            if (CurrentState == Zone3EnemyState.Telegraph)
            {
                blend = 14f;
                sLow = 14f; sMid = 20f; sNk = 16f; sHd = -12f; sJaw = -34f; // coil wide open!
            }
            else if (CurrentState == Zone3EnemyState.Attacking)
            {
                blend = 26f;
                sLow = -18f; sMid = -26f; sNk = -22f; sHd = 14f;
                sJaw = isPlantRangedCast ? -28f : 12f; // violent jaw snap shut on chomp!
            }
            else if (CurrentState == Zone3EnemyState.Suppressed)
            {
                blend = 10f;
                sLow = 22f; sMid = 24f; sNk = 18f; sHd = 10f; sJaw = 4f; // wilt away from Light Burst
            }
            else if (CurrentState == Zone3EnemyState.Staggered || CurrentState == Zone3EnemyState.Dispelled)
            {
                float sh = Mathf.Sin(t * 38f) * 8f;
                blend = 16f;
                sLow = -14f; sMid = -18f; sNk = -12f; sHd = sh; sJaw = -26f;
            }

            float k = 1f - Mathf.Exp(-blend * dt);
            LerpRot(stemLow, new Vector3(sLow, 0f, sway2 * 4f), k);
            LerpRot(stemMid, new Vector3(sMid, sway * 6f, -sway * 5f), k);
            LerpRot(plantNeck, new Vector3(sNk, 0f, sway2 * 6f), k);
            LerpRot(plantHead, new Vector3(sHd, 0f, 0f), k);
            LerpRot(plantJaw, new Vector3(sJaw, 0f, 0f), k);
        }

        void SpitVenomOrb()
        {
            if (venomOrbPrefab == null) return;
            Vector3 sp = spitSpawnPoint != null
                ? spitSpawnPoint.position
                : transform.position + new Vector3(facing * 0.75f, 1.55f, -0.55f);
            sp.z = -0.55f;

            Vector2 dir = new Vector2(facing, 0f);
            if (player != null)
            {
                Vector2 delta = ((Vector2)player.transform.position + new Vector2(0f, 0.3f)) - (Vector2)sp;
                float ang = Mathf.Atan2(delta.y, Mathf.Max(0.4f, Mathf.Abs(delta.x)));
                ang = Mathf.Clamp(ang, -24f * Mathf.Deg2Rad, 24f * Mathf.Deg2Rad);
                dir = new Vector2(facing * Mathf.Cos(ang), Mathf.Sin(ang)).normalized;
            }

            var orb = Instantiate(venomOrbPrefab, sp, Quaternion.identity);
            orb.gameObject.SetActive(true);
            float spd = config != null ? config.spitSpeed : 7.8f;
            int dmg = config != null ? config.spitFlameDamage : 2;
            orb.Launch(dir, spd, 12.0f, 0.28f, dmg, leaveOneFlameIfHealthy: true);
            AudioManager.Play(SfxId.Fireball, 0.75f, 0.14f);
            if (accentSparks != null) accentSparks.Emit(14);
        }

        // =================================================================
        // 3. VAMPIRE FLY (vampire_fly.glb — 11-bone flapping aerial hunter)
        // =================================================================
        void TickVampireFly(float dt)
        {
            float t = Time.time + animSeed;
            float flapFreq = 11.5f;
            float flapAmp = 34f;
            float bodyPitch = -8f;

            switch (CurrentState)
            {
                case Zone3EnemyState.IdleOrPatrol:
                {
                    float x = transform.position.x + patrolDir * PatrolSpd * dt;
                    if (x >= maxX) { x = maxX; patrolDir = -1; }
                    else if (x <= minX) { x = minX; patrolDir = 1; }
                    float hoverY = spawnPos.y + Mathf.Sin(t * 2.6f) * 0.45f;
                    transform.position = new Vector3(x, Mathf.Lerp(transform.position.y, hoverY, dt * 4f), transform.position.z);
                    facing = patrolDir;

                    if (cooldownTimer <= 0f && PlayerAliveAndReady(out Vector2 pd) && !player.IsDashing)
                    {
                        if (pd.magnitude <= DetectR && Mathf.Abs(pd.y) <= VertTol + 1.5f)
                        {
                            facing = pd.x >= 0f ? 1f : -1f;
                            swoopStart = transform.position;
                            swoopTarget = new Vector3(
                                Mathf.Clamp(player.transform.position.x + facing * 0.9f, minX - 2.2f, maxX + 2.2f),
                                Mathf.Max(3.45f, player.transform.position.y + 0.35f),
                                transform.position.z);
                            CurrentState = Zone3EnemyState.Telegraph;
                            stateTimer = 0.36f;
                            AudioManager.Play(SfxId.WardenCharge, 0.58f, 0.18f);
                        }
                    }
                    break;
                }

                case Zone3EnemyState.Telegraph:
                    stateTimer -= dt;
                    flapFreq = 20f;
                    flapAmp = 44f;
                    bodyPitch = 16f; // rear up high before diving!
                    transform.position += Vector3.up * (1.25f * dt);
                    if (stateTimer <= 0f)
                    {
                        swoopStart = transform.position;
                        swoopElapsed = 0f;
                        CurrentState = Zone3EnemyState.Attacking;
                        AudioManager.Play(SfxId.Dash, 0.62f, 0.16f);
                    }
                    break;

                case Zone3EnemyState.Attacking:
                {
                    flapFreq = 16f;
                    flapAmp = 26f;
                    bodyPitch = -32f; // predatory nose-dive!
                    float dur = Mathf.Max(0.42f, Vector2.Distance(swoopStart, swoopTarget) / Mathf.Max(2f, SwoopSpd));
                    swoopElapsed += dt;
                    float u = Mathf.Clamp01(swoopElapsed / dur);
                    Vector3 p = Vector3.Lerp(swoopStart, swoopTarget, u);
                    p.y -= Mathf.Sin(u * Mathf.PI) * 0.55f;
                    transform.position = p;
                    if (u >= 1f)
                    {
                        CurrentState = Zone3EnemyState.Retracting;
                        stateTimer = 0.72f;
                    }
                    break;
                }

                case Zone3EnemyState.Retracting:
                {
                    stateTimer -= dt;
                    flapFreq = 17f;
                    flapAmp = 42f;
                    bodyPitch = 10f;
                    Vector3 home = new Vector3(Mathf.Clamp(transform.position.x, minX, maxX), spawnPos.y, transform.position.z);
                    transform.position = Vector3.Lerp(transform.position, home, dt * 3.8f);
                    if (stateTimer <= 0f)
                    {
                        cooldownTimer = CooldownDur;
                        CurrentState = Zone3EnemyState.IdleOrPatrol;
                    }
                    break;
                }

                case Zone3EnemyState.Suppressed:
                    stateTimer -= dt;
                    flapFreq = 18f;
                    bodyPitch = 20f;
                    float nx = Mathf.Clamp(transform.position.x + suppressDir * 3.6f * dt, minX - 2.5f, maxX + 2.5f);
                    transform.position = new Vector3(nx, Mathf.Lerp(transform.position.y, spawnPos.y + 0.8f, dt * 3f), transform.position.z);
                    facing = -suppressDir;
                    if (stateTimer <= 0f) CurrentState = Zone3EnemyState.IdleOrPatrol;
                    break;

                case Zone3EnemyState.Staggered:
                case Zone3EnemyState.Dispelled:
                    stateTimer -= dt;
                    flapFreq = 4f;
                    flapAmp = 14f;
                    bodyPitch = 24f + Mathf.Sin(t * 36f) * 8f;
                    transform.position += Vector3.down * (0.28f * dt * (CurrentState == Zone3EnemyState.Staggered ? 1f : 0f));
                    if (CurrentState == Zone3EnemyState.Staggered && stateTimer <= 0f)
                    {
                        staggerHits = 0;
                        CurrentState = Zone3EnemyState.Retracting;
                        stateTimer = 0.6f;
                    }
                    break;
            }

            float targetYaw = facing >= 0f ? facingRightYaw : facingLeftYaw;
            currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, 1f - Mathf.Exp(-10f * dt));
            if (visualRoot != null) visualRoot.localRotation = Quaternion.Euler(0f, currentYaw, 0f);

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetBool(AnimIsRanged, false);
                return;
            }

            float f1 = Mathf.Sin(t * flapFreq);
            float f2 = Mathf.Sin(t * flapFreq - 0.72f); // realistic wingtip aerodynamic lag!
            float k = 1f - Mathf.Exp(-18f * dt);
            LerpRot(flyBody, new Vector3(bodyPitch + f1 * 4f, 0f, 0f), k);
            LerpRot(flyChest, new Vector3(-f1 * 5f, 0f, 0f), k);
            LerpRot(flyHead, new Vector3(-bodyPitch * 0.55f, 0f, 0f), k);
            // WingL is +X, WingR is -X -> symmetric flapping around Z + forward sweep around Y!
            LerpRot(wingLIn, new Vector3(0f, f1 * 18f, f1 * flapAmp), k);
            LerpRot(wingLOut, new Vector3(0f, f2 * 12f, f2 * (flapAmp * 0.78f)), k);
            LerpRot(wingRIn, new Vector3(0f, -f1 * 18f, -f1 * flapAmp), k);
            LerpRot(wingROut, new Vector3(0f, -f2 * 12f, -f2 * (flapAmp * 0.78f)), k);
            LerpRot(flyArmL, new Vector3(CurrentState == Zone3EnemyState.Attacking ? -28f : f1 * 10f, 0f, 0f), k);
            LerpRot(flyArmR, new Vector3(CurrentState == Zone3EnemyState.Attacking ? -28f : -f1 * 10f, 0f, 0f), k);
            LerpRot(flyLegs, new Vector3(-16f + f2 * 12f, 0f, 0f), k);
            LerpRot(flyTail, new Vector3(-10f + f2 * 18f, Mathf.Sin(t * 4f) * 10f, 0f), k);
        }

        // =================================================================
        // SHARED COMBAT REACTIONS (Fireball, Light Burst, Contact, Kill Heal)
        // =================================================================
        public void OnLightBurst(Vector2 origin, float duration)
        {
            if (CurrentState == Zone3EnemyState.Dispelled) return;
            suppressDir = transform.position.x >= origin.x ? 1f : -1f;
            stateTimer = config != null ? config.suppressDuration : duration;
            hitFlash = 0.65f;
            CurrentState = Zone3EnemyState.Suppressed;
        }

        public void OnFireballHit(float staggerOverride)
        {
            if (CurrentState == Zone3EnemyState.Dispelled) return;
            hitFlash = 1f;
            if (CurrentState == Zone3EnemyState.Staggered) staggerHits++;
            else staggerHits = 1;

            if (staggerHits >= HitsToDispel)
            {
                BeginDispel();
            }
            else
            {
                CurrentState = Zone3EnemyState.Staggered;
                stateTimer = config != null ? config.staggerDuration : staggerOverride;
                AudioManager.Play(SfxId.WardenStagger, 0.92f, 0.06f);
                CameraFollow2D.Shake(0.13f, 0.15f);
            }
        }

        void BeginDispel()
        {
            CurrentState = Zone3EnemyState.Dispelled;
            if (bodyCol != null) bodyCol.enabled = false;
            if (humSource != null) humSource.Stop();
            AudioManager.Play(SfxId.WardenDispel, 0.96f, 0.04f);
            CameraFollow2D.Shake(0.22f, 0.24f);

            if (!hasCountedFreed)
            {
                hasCountedFreed = true;
                if (ZoneManager.Instance != null)
                    ZoneManager.Instance.RegisterWardenFreed();
                GrantFlameReward();
            }

            if (shatterParticles != null) shatterParticles.Emit(24);
            if (accentSparks != null) accentSparks.Emit(16);
            dispelRoutine = StartCoroutine(DispelRoutine());
        }

        void GrantFlameReward()
        {
            int reward = FlameReward;
            if (reward <= 0) return;
            if (player == null) player = FindFirstObjectByType<PlayerController2D>();
            if (player == null) return;
            var fl = player.GetComponent<Flame>();
            if (fl == null || fl.IsExtinguished) return;
            if (fl.Add(reward))
                AudioManager.Play(SfxId.Pickup, 0.92f, 0.06f);
        }

        IEnumerator DispelRoutine()
        {
            float dur = config != null ? config.dispelDissolveDuration : 0.75f;
            float t = 0f;
            if (freedSpiritRenderer != null)
            {
                freedSpiritRenderer.gameObject.SetActive(true);
                freedSpiritRenderer.transform.localPosition = new Vector3(0f, 0.9f, -0.35f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, 0f);
            }
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                dispelProgress = u;
                ApplyShaderParams(0f, 1f - u, 0f, u);
                if (vortexRoot != null)
                    vortexRoot.localScale = Vector3.one * (1f - u);
                if (freedSpiritRenderer != null)
                {
                    freedSpiritRenderer.transform.localPosition = new Vector3(Mathf.Sin(u * Mathf.PI * 3f) * 0.24f, 0.9f + u * 2.0f, -0.35f);
                    freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, Mathf.Sin(u * Mathf.PI * 0.85f) * 0.95f);
                }
                yield return null;
            }
            if (skinnedMesh != null) skinnedMesh.enabled = false;
            if (vortexRenderer != null) vortexRenderer.enabled = false;
            if (trapGlowLight != null) trapGlowLight.enabled = false;

            float rise = 0f;
            while (rise < 1.35f && freedSpiritRenderer != null)
            {
                rise += Time.deltaTime;
                float u = Mathf.Clamp01(rise / 1.35f);
                freedSpiritRenderer.transform.localPosition = new Vector3(Mathf.Sin(u * Mathf.PI * 3f) * 0.30f, 2.9f + u * 2.1f, -0.35f);
                freedSpiritRenderer.color = new Color(0.85f, 0.96f, 1f, (1f - u) * 0.85f);
                yield return null;
            }
            if (freedSpiritRenderer != null) freedSpiritRenderer.gameObject.SetActive(false);
            dispelRoutine = null;
        }

        void OnTriggerStay2D(Collider2D other)
        {
            if (Kind == Zone3EnemyKind.HandTrap) return; // HandTrap only damages during active eruption snatch!
            if (CurrentState == Zone3EnemyState.Staggered || CurrentState == Zone3EnemyState.Dispelled || CurrentState == Zone3EnemyState.Suppressed)
                return;
            if (!other.CompareTag("Player")) return;
            var pc = other.GetComponentInParent<PlayerController2D>();
            if (pc != null && !pc.IsInvincible)
                pc.ApplyContactHit(transform.position, ContactCost, ContactFreeze, Knockback);
        }

        static void LerpRot(Transform tf, Vector3 euler, float k)
        {
            if (tf != null) tf.localRotation = Quaternion.Slerp(tf.localRotation, Quaternion.Euler(euler), k);
        }

        void ApplyShaderParams(float flash, float stag, float charge, float dispel)
        {
            if (skinnedMesh == null || mpb == null) return;
            skinnedMesh.GetPropertyBlock(mpb);
            mpb.SetFloat(PropHitFlash, flash);
            mpb.SetFloat(PropStagger, stag);
            mpb.SetFloat(PropCharge, charge);
            mpb.SetFloat(PropDispel, dispel);
            if (Kind == Zone3EnemyKind.HandTrap)
                mpb.SetFloat(PropClipY, spawnPos.y - 0.04f); // Cleanly clips buried arm bases beneath the solid ground surface!
            skinnedMesh.SetPropertyBlock(mpb);
        }
    }
}

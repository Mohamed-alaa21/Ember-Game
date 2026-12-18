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
        Suppressed, // pushed back by Light Burst
        Staggered,
        Dispelled
    }

    // Zone 3 enemies, all three kinds share this script:
    //  - HandTrap: arms hiding under the ground, they shake when you get close then shoot up and grab you
    //  - MonsterPlant: sways in place, bites if you are close, spits if you are further away
    //  - VampireFly: flies over the gaps and swoops down at the player
    // Killing one gives Flame back and spawns a freed spirit.
    [RequireComponent(typeof(Collider2D))]
    public partial class Zone3EnemyAI : MonoBehaviour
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
        [Tooltip("HandTrap only: how deep it hides while waiting")]
        public float handBuriedY = -0.74f;
        public float handEruptY = 0.04f;

        [Header("Unity Animator")]
        public Animator unityAnimator;
        public bool useUnityAnimator = true;

        static readonly int AnimState = Animator.StringToHash("State");
        static readonly int AnimIsRanged = Animator.StringToHash("IsRanged");

        bool UsingUnityAnimator => useUnityAnimator && unityAnimator != null && unityAnimator.runtimeAnimatorController != null;

        [Header("Visual & Mesh")]
        public Transform visualRoot;
        public SkinnedMeshRenderer skinnedMesh;
        public Transform vortexRoot;
        public MeshRenderer vortexRenderer;
        public Light2D trapGlowLight;
        public float facingRightYaw = -68f;
        public float facingLeftYaw = 68f;

        [Header("HandTrap Bones")]
        public Transform[] handArms;

        [Header("MonsterPlant Bones")]
        public Transform plantBase;
        public Transform stemLow;
        public Transform stemMid;
        public Transform plantNeck;
        public Transform plantHead;
        public Transform plantJaw;
        public DarkOrb venomOrbPrefab;
        public Transform spitSpawnPoint;

        [Header("VampireFly Bones")]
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
        public Zone3EnemyKind Kind => config.kind;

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

        // HandTrap emerge amount, 0 = hidden, 1 = fully out
        float handEmerge01;
        float handClawCurl01;
        float vortexSpinAngle;
        Vector3[] armRestDirs;

        // fly hover / swoop
        Vector3 swoopStart;
        Vector3 swoopTarget;
        float swoopElapsed;
        float suppressDir = 1f;

        // combat
        int staggerHits;
        float hitFlash;
        float dispelProgress;
        bool hasCountedFreed;
        Coroutine dispelRoutine;

        bool CanSpit => Kind == Zone3EnemyKind.MonsterPlant && config.canSpitVenom && venomOrbPrefab != null;

        void Awake()
        {
            if (config == null)
                Debug.LogError($"{name}: no config assigned", this);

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

        // ---------- hits / damage (shared) ----------
        public void OnLightBurst(Vector2 origin, float duration)
        {
            if (CurrentState == Zone3EnemyState.Dispelled) return;
            suppressDir = transform.position.x >= origin.x ? 1f : -1f;
            stateTimer = config.suppressDuration;
            hitFlash = 0.65f;
            CurrentState = Zone3EnemyState.Suppressed;
        }

        public void OnFireballHit(float staggerOverride)
        {
            if (CurrentState == Zone3EnemyState.Dispelled) return;
            hitFlash = 1f;
            if (CurrentState == Zone3EnemyState.Staggered) staggerHits++;
            else staggerHits = 1;

            if (staggerHits >= config.hitsToDispel)
            {
                BeginDispel();
            }
            else
            {
                CurrentState = Zone3EnemyState.Staggered;
                stateTimer = config.staggerDuration;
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
            int reward = config.dispelFlameReward;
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
            float dur = config.dispelDissolveDuration;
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
            if (Kind == Zone3EnemyKind.HandTrap) return; // HandTrap only hurts when it erupts
            if (CurrentState == Zone3EnemyState.Staggered || CurrentState == Zone3EnemyState.Dispelled || CurrentState == Zone3EnemyState.Suppressed)
                return;
            if (!other.CompareTag("Player")) return;
            var pc = other.GetComponentInParent<PlayerController2D>();
            if (pc != null && !pc.IsInvincible)
                pc.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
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
                mpb.SetFloat(PropClipY, spawnPos.y - 0.04f); // hide the part of the arms that is under the ground
            skinnedMesh.SetPropertyBlock(mpb);
        }
    }
}

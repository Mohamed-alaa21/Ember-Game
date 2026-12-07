using UnityEngine;

namespace Ember.Player
{
    /// <summary>
    /// Procedural smooth-skinned 11-bone 3D animator for high-poly Flame Princess:
    ///   - Idle: poised stance, soft breathing, gentle flickering flame hair & bangs
    ///   - Run: velocity-synced alternating 3D leg stride, opposite arm pump, torso twist, billowing skirt & hair, footstep sparks
    ///   - Jump (rise): joyful soaring leap, both arms raised high, split aerial leg kick, hair streaming down-back
    ///   - Fall: graceful wide-arm gliding descent, floating upward hair/skirt & gentle air bicycle
    ///   - Land: cushioned hip dip, springy hair/skirt bounce & landing spark puff
    ///   - Dash: horizontal anime comet dive, both arms & legs swept straight back
    ///   - Fireball cast: snappy coil + heroic two-handed forward fire-blast thrust (aimed diagonally if aiming!) + palm flare & ring
    ///   - Light Burst: soaring two-arms-wide radial flare
    ///   - Give a Spark (hold E): warm two-hands-forward channeling bow
    ///   - Hurt recoil & Extinguish kneel
    ///
    /// Verified Unity left-handed Quaternion.Euler conventions in Flame Princess local space (-Z = forward, +Y = up):
    ///   - Upward bones (Hips/Torso/Head/HairMain): -rx = lean FORWARD (-Z), +rx = lean/trail BACK (+Z)
    ///   - Downward bones (Legs/Skirt/Bangs):       +rx = swing FORWARD (-Z), -rx = swing/trail BACK (+Z)
    ///   - ArmL (+X): +ry = reach FORWARD (-Z), -ry = sweep BACK (+Z), +rz = raise UP, -rz = lower DOWN
    ///   - ArmR (-X): -ry = reach FORWARD (-Z), +ry = sweep BACK (+Z), -rz = raise UP, +rz = lower DOWN
    /// </summary>
    public class FlamePrincessAnimator : MonoBehaviour
    {
        [Header("Unity Animator")]
        [Tooltip("Native Unity AnimatorController driving keyframed .anim clips under Assets/Ember/Animations/FlamePrincess.")]
        public Animator unityAnimator;
        public bool useUnityAnimator = true;

        static readonly int AnimSpeed = Animator.StringToHash("Speed");
        static readonly int AnimVelY = Animator.StringToHash("VelY");
        static readonly int AnimGrounded = Animator.StringToHash("IsGrounded");
        static readonly int AnimDashing = Animator.StringToHash("IsDashing");
        static readonly int AnimCrouching = Animator.StringToHash("IsCrouching");
        static readonly int AnimChanneling = Animator.StringToHash("IsChanneling");
        static readonly int AnimExtinguished = Animator.StringToHash("IsExtinguished");
        static readonly int AnimFireball = Animator.StringToHash("Fireball");
        static readonly int AnimLightBurst = Animator.StringToHash("LightBurst");
        static readonly int AnimHurt = Animator.StringToHash("Hurt");
        static readonly int AnimLand = Animator.StringToHash("Land");

        bool UsingUnityAnimator => useUnityAnimator && unityAnimator != null && unityAnimator.runtimeAnimatorController != null;

        [Header("11-Bone Skeleton Transforms")]
        public Transform hips;
        public Transform torso;
        public Transform head;
        public Transform hairMain;
        public Transform bangL;
        public Transform bangR;
        public Transform armL;
        public Transform armR;
        public Transform skirt;
        public Transform legFront;
        public Transform legBack;

        [Header("Action FX")]
        public SpriteRenderer castFlareRenderer;
        public SpriteRenderer castRingRenderer;
        public ParticleSystem footstepSparks;

        [Header("Mode")]
        [Tooltip("True on Boot.unity title screen diorama so she idles gently without a PlayerController2D.")]
        public bool titleIdleOnly;

        Vector3 hipsRestLocalPos;
        bool hasBones;

        float stridePhase;
        float lastHalfStep;
        float prevWorldX;
        float smoothedSpeed;

        // One-shot action timers
        float fireballTimer;
        float fireballAimPitch; // radians/degrees vertical aim offset
        float burstPoseTimer;
        float landTimer;
        float jumpLaunchTimer;
        float hurtTimer;
        bool isChannelingSpark;
        float sparkProgress;
        bool isExtinguishing;
        float extinguishTimer;

        const float FireballDuration = 0.36f;
        const float BurstDuration = 0.42f;
        const float LandDuration = 0.20f;
        const float JumpLaunchDuration = 0.16f;
        const float HurtDuration = 0.36f;

        // Smoothed state
        Vector3 curHipsOff;
        Quaternion qHips = Quaternion.identity, qTorso = Quaternion.identity, qHead = Quaternion.identity;
        Quaternion qHair = Quaternion.identity, qBangL = Quaternion.identity, qBangR = Quaternion.identity;
        Quaternion qArmL = Quaternion.identity, qArmR = Quaternion.identity, qSkirt = Quaternion.identity;
        Quaternion qLegF = Quaternion.identity, qLegB = Quaternion.identity;
        Vector3 curHairScale = Vector3.one, curSkirtScale = Vector3.one;

        void Awake()
        {
            if (unityAnimator == null) unityAnimator = GetComponent<Animator>();
            hasBones = hips != null && torso != null && head != null
                       && armL != null && armR != null && legFront != null && legBack != null;
            if (hasBones)
                hipsRestLocalPos = hips.localPosition;
            prevWorldX = transform.position.x;

            if (castFlareRenderer != null) castFlareRenderer.color = new Color(1f, 0.9f, 0.5f, 0f);
            if (castRingRenderer != null) castRingRenderer.color = new Color(1f, 0.65f, 0.2f, 0f);
        }

        public void TriggerFireball(Vector2 worldDir)
        {
            fireballTimer = FireballDuration;
            float ay = Mathf.Clamp(worldDir.y, -0.85f, 0.95f);
            fireballAimPitch = ay * 42f;
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimFireball);
        }

        public void TriggerLightBurst()
        {
            burstPoseTimer = BurstDuration;
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimLightBurst);
        }

        public void TriggerJump()
        {
            jumpLaunchTimer = JumpLaunchDuration;
            landTimer = 0f;
            if (footstepSparks != null) footstepSparks.Emit(6);
        }

        public void TriggerLand()
        {
            landTimer = LandDuration;
            if (footstepSparks != null) footstepSparks.Emit(7);
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimLand);
        }

        public void TriggerHurt()
        {
            hurtTimer = HurtDuration;
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetTrigger(AnimHurt);
        }

        public void SetSparkChanneling(bool active, float progress)
        {
            isChannelingSpark = active;
            sparkProgress = Mathf.Clamp01(progress);
        }

        public void TriggerExtinguish()
        {
            isExtinguishing = true;
            extinguishTimer = 0f;
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
                unityAnimator.SetBool(AnimExtinguished, true);
        }

        public void ResetAfterRespawn()
        {
            isExtinguishing = false;
            extinguishTimer = 0f;
            hurtTimer = 0f;
            fireballTimer = 0f;
            burstPoseTimer = 0f;
            landTimer = 0f;
            isChannelingSpark = false;
            prevWorldX = transform.position.x;
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetBool(AnimExtinguished, false);
                unityAnimator.SetBool(AnimChanneling, false);
                unityAnimator.SetBool(AnimDashing, false);
                unityAnimator.SetBool(AnimCrouching, false);
                unityAnimator.ResetTrigger(AnimFireball);
                unityAnimator.ResetTrigger(AnimLightBurst);
                unityAnimator.ResetTrigger(AnimHurt);
                unityAnimator.ResetTrigger(AnimLand);
            }
        }

        void Update()
        {
            if (titleIdleOnly)
                TickPose(Time.deltaTime, 0f, 0f, true, false, 0.65f);
        }

        public void TickPose(float dt, float velX, float velY, bool grounded, bool dashing, float flameNorm, bool crouching = false)
        {
            if (!hasBones || dt <= 0.00001f) return;

            if (fireballTimer > 0f) fireballTimer = Mathf.Max(0f, fireballTimer - dt);
            if (burstPoseTimer > 0f) burstPoseTimer = Mathf.Max(0f, burstPoseTimer - dt);
            if (landTimer > 0f) landTimer = Mathf.Max(0f, landTimer - dt);
            if (jumpLaunchTimer > 0f) jumpLaunchTimer = Mathf.Max(0f, jumpLaunchTimer - dt);
            if (hurtTimer > 0f) hurtTimer = Mathf.Max(0f, hurtTimer - dt);
            if (isExtinguishing) extinguishTimer += dt;

            float worldDx = Mathf.Abs(transform.position.x - prevWorldX);
            prevWorldX = transform.position.x;
            float speed = Mathf.Max(Mathf.Abs(velX), worldDx / dt);
            if (titleIdleOnly) speed = 0f;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, dt * 14f);

            bool running = grounded && !dashing && smoothedSpeed > (crouching ? 0.25f : 0.45f) && !isExtinguishing;
            if (running)
            {
                stridePhase += Mathf.Clamp(smoothedSpeed, 1f, 12f) * dt * (crouching ? 2.6f : 2.15f);
                float half = Mathf.Floor(stridePhase / Mathf.PI);
                if (half != lastHalfStep)
                {
                    lastHalfStep = half;
                    if (!crouching && footstepSparks != null && flameNorm > 0.05f)
                        footstepSparks.Emit(2);
                }
            }
            else
            {
                // Softly drift stride phase toward neutral when stopped
                stridePhase = Mathf.Lerp(stridePhase, Mathf.Round(stridePhase / Mathf.PI) * Mathf.PI, dt * 5f);
            }

            // Native Unity Animator path (keeps palm flare, blast ring, and footstep sparks active!)
            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetFloat(AnimSpeed, smoothedSpeed);
                unityAnimator.SetFloat(AnimVelY, velY);
                unityAnimator.SetBool(AnimGrounded, grounded);
                unityAnimator.SetBool(AnimDashing, dashing);
                unityAnimator.SetBool(AnimCrouching, crouching && grounded);
                unityAnimator.SetBool(AnimChanneling, isChannelingSpark);
                unityAnimator.SetBool(AnimExtinguished, isExtinguishing);

                float fa = 0f, ra = 0f, rs = 0.2f;
                if (fireballTimer > 0f)
                {
                    float u = 1f - Mathf.Clamp01(fireballTimer / FireballDuration);
                    if (u < 0.16f)
                    {
                        fa = (u / 0.16f) * 0.65f;
                    }
                    else
                    {
                        float su = (u - 0.16f) / 0.84f;
                        fa = Mathf.Clamp01(1f - su * 1.45f);
                        ra = Mathf.Clamp01(1f - su * 1.25f) * 0.85f;
                        rs = Mathf.Lerp(0.18f, 0.72f, su);
                    }
                }
                UpdateCastFx(fa, ra, rs);
                return;
            }

            float t = Time.time;
            float breath = Mathf.Sin(t * 2.8f);
            float hairFlickA = Mathf.Sin(t * 7.2f) * 5.0f + Mathf.Sin(t * 13.4f) * 2.2f;
            float hairFlickB = Mathf.Cos(t * 6.4f + 0.9f) * 4.5f;

            // Default IDLE targets (neutralizes the ZBrush rest mid-stride cleanly!)
            Vector3 tHipsOff = new Vector3(0f, breath * 0.012f, 0f);
            Vector3 tHipsE  = new Vector3(breath * 1.5f, 0f, 0f);
            Vector3 tTorsoE = new Vector3(breath * 1.8f, Mathf.Sin(t * 1.5f) * 3f, 0f);
            Vector3 tHeadE  = new Vector3(-breath * 2.2f, Mathf.Sin(t * 1.2f) * 4.5f, Mathf.Sin(t * 1.7f) * 2.5f);
            Vector3 tHairE  = new Vector3(4f + hairFlickA, hairFlickB * 0.7f, Mathf.Sin(t * 5.1f) * 3.5f);
            Vector3 tBangLE = new Vector3(-4f + Mathf.Sin(t * 5.8f) * 4f, 0f, 3f + Mathf.Cos(t * 4.6f) * 3f);
            Vector3 tBangRE = new Vector3(-4f + Mathf.Cos(t * 5.4f) * 4f, 0f, -3f - Mathf.Sin(t * 4.9f) * 3f);
            Vector3 tArmLE  = new Vector3(0f, 8f + breath * 4f, -34f + breath * 4.5f);
            Vector3 tArmRE  = new Vector3(0f, -8f - breath * 4f, 34f - breath * 4.5f);
            Vector3 tSkirtE = new Vector3(-6f + Mathf.Sin(t * 3.4f) * 4.5f, 0f, Mathf.Sin(t * 2.2f) * 2f);
            Vector3 tLegFE  = new Vector3(-18f, 0f, 0f);
            Vector3 tLegBE  = new Vector3(16f, 0f, 0f);
            Vector3 tHairSc = new Vector3(1f, 1f + Mathf.Sin(t * 8.5f) * 0.035f, 1f);
            Vector3 tSkirtSc = Vector3.one;
            float blend = 14f;

            // ---- Base Locomotion Layer ----
            if (isExtinguishing)
            {
                float eu = Mathf.Clamp01(extinguishTimer / 0.55f);
                tHipsOff = new Vector3(0f, -0.14f * eu, 0f);
                tHipsE = new Vector3(-24f * eu, 0f, 0f);
                tTorsoE = new Vector3(-18f * eu, 0f, 0f);
                tHeadE = new Vector3(-26f * eu, 0f, 0f);
                tArmLE = new Vector3(0f, 45f * eu, -46f);
                tArmRE = new Vector3(0f, -45f * eu, 46f);
                tLegFE = new Vector3(12f * eu, 0f, 0f);
                tLegBE = new Vector3(-12f * eu, 0f, 0f);
                tHairSc = new Vector3(1f, Mathf.Lerp(1f, 0.55f, eu), 1f);
                blend = 10f;
            }
            else if (dashing)
            {
                // Sleek horizontal anime comet dive!
                tHipsOff = new Vector3(0f, 0.03f, 0f);
                tHipsE = new Vector3(-30f, 0f, 0f);
                tTorsoE = new Vector3(-8f, 0f, 0f);
                tHeadE = new Vector3(26f, 0f, 0f);
                tHairE = new Vector3(46f + hairFlickA * 1.4f, 0f, 0f);
                tBangLE = new Vector3(-44f + hairFlickB, 0f, 8f);
                tBangRE = new Vector3(-44f - hairFlickB, 0f, -8f);
                tArmLE = new Vector3(0f, -68f, -14f);
                tArmRE = new Vector3(0f, 68f, 14f);
                tSkirtE = new Vector3(-42f + Mathf.Sin(t * 28f) * 6f, 0f, 0f);
                tLegFE = new Vector3(-48f, 0f, 0f);
                tLegBE = new Vector3(-24f, 0f, 0f);
                tHairSc = new Vector3(0.92f, 1.18f, 0.92f);
                blend = 26f;
            }
            else if (!grounded)
            {
                if (velY >= 0.4f)
                {
                    // JUMPING / RISING: joyful soaring aerial leap, arms high, legs kicked wide!
                    float riseT = Mathf.Clamp01(velY / 11f);
                    float launchBoost = jumpLaunchTimer > 0f ? Mathf.Sin((jumpLaunchTimer / JumpLaunchDuration) * Mathf.PI) : 0f;
                    tHipsOff = new Vector3(0f, 0.025f * riseT, 0f);
                    tHipsE = new Vector3(-10f * riseT, 0f, 0f);
                    tTorsoE = new Vector3(4f * launchBoost, 0f, 0f);
                    tHeadE = new Vector3(8f * riseT, 0f, 0f);
                    tHairE = new Vector3(22f + 12f * riseT + hairFlickA, 0f, 0f);
                    tBangLE = new Vector3(-24f - 8f * riseT, 0f, 10f);
                    tBangRE = new Vector3(-24f - 8f * riseT, 0f, -10f);
                    tArmLE = new Vector3(0f, -12f, 44f + 16f * launchBoost);
                    tArmRE = new Vector3(0f, 12f, -44f - 16f * launchBoost);
                    tSkirtE = new Vector3(-16f - 10f * riseT, 0f, 0f);
                    tLegFE = new Vector3(36f * riseT - 8f, 0f, 0f);
                    tLegBE = new Vector3(-32f * riseT, 0f, 0f);
                    tHairSc = new Vector3(0.94f, 1.12f, 0.94f);
                    blend = 18f;
                }
                else
                {
                    // FALLING: graceful wide-arm fiery glide, hair & golden skirt floating UP!
                    float fallT = Mathf.Clamp01(-velY / 13f);
                    float flutter = Mathf.Sin(t * 16f) * 6f * fallT;
                    tHipsOff = new Vector3(0f, 0f, 0f);
                    tHipsE = new Vector3(5f * fallT, 0f, 0f);
                    tTorsoE = new Vector3(4f * fallT, 0f, 0f);
                    tHeadE = new Vector3(-10f * fallT, 0f, 0f); // looks down toward landing spot
                    tHairE = new Vector3(12f + flutter, hairFlickB, 0f);
                    tBangLE = new Vector3(-14f + flutter, 0f, 22f * fallT);
                    tBangRE = new Vector3(-14f - flutter, 0f, -22f * fallT);
                    tArmLE = new Vector3(0f, 6f, 22f + 18f * fallT + Mathf.Sin(t * 10f) * 5f);
                    tArmRE = new Vector3(0f, -6f, -22f - 18f * fallT - Mathf.Sin(t * 10f) * 5f);
                    tSkirtE = new Vector3(-24f * fallT + flutter, 0f, 0f);
                    tSkirtSc = new Vector3(1f + 0.18f * fallT, 1f - 0.04f * fallT, 1f + 0.16f * fallT);
                    tLegFE = new Vector3(6f + Mathf.Sin(t * 9f) * 10f * fallT, 0f, 0f);
                    tLegBE = new Vector3(-14f - Mathf.Sin(t * 9f) * 10f * fallT, 0f, 0f);
                    tHairSc = new Vector3(1.04f, 1.15f + 0.08f * fallT, 1.04f);
                    blend = 13f;
                }
            }
            else if (crouching && grounded)
            {
                // CROUCH / STEALTH WALK: sleek low duck keeping boots anchored cleanly on the ground!
                float cWalk = Mathf.Clamp01(smoothedSpeed / 3.2f);
                float s = Mathf.Sin(stridePhase) * cWalk;
                float c = Mathf.Cos(stridePhase) * cWalk;
                tHipsOff = new Vector3(0f, -0.115f + breath * 0.008f + Mathf.Abs(s) * 0.018f, 0f);
                tHipsE = new Vector3(-28f + breath * 1.6f, -s * 6f, s * 2f);
                tTorsoE = new Vector3(-16f + breath * 1.4f, s * 10f, 0f);
                tHeadE = new Vector3(34f - breath * 1.8f, -s * 6f, 0f); // chin up watching ahead!
                tHairE = new Vector3(34f + cWalk * 10f + hairFlickA, hairFlickB * 0.6f, 0f);
                tBangLE = new Vector3(-30f + Mathf.Sin(t * 5.2f) * 3.5f, 0f, 10f);
                tBangRE = new Vector3(-30f + Mathf.Cos(t * 5.0f) * 3.5f, 0f, -10f);
                tArmLE = new Vector3(0f, 18f + s * 26f, -46f + Mathf.Max(0f, s) * 10f);
                tArmRE = new Vector3(0f, -18f + s * 26f, 46f - Mathf.Max(0f, -s) * 10f);
                tSkirtE = new Vector3(-24f - c * 4f, 0f, s * 3f);
                tSkirtSc = new Vector3(1.22f, 0.80f, 1.22f);
                tLegFE = new Vector3(30f + s * 22f, 0f, 0f);
                tLegBE = new Vector3(-34f - s * 22f, 0f, 0f);
                tHairSc = new Vector3(1.04f, 0.88f + Mathf.Sin(t * 8f) * 0.025f, 1.04f);
                blend = 18f;
            }
            else if (running)
            {
                // RUNNING: energetic symmetric 3D alternating leg stride + counter-phase arm swing!
                float rAmt = Mathf.Clamp01(smoothedSpeed / 6.5f);
                float s = Mathf.Sin(stridePhase);
                float c = Mathf.Cos(stridePhase);
                float bounce = Mathf.Abs(s) * 0.045f * rAmt;

                tHipsOff = new Vector3(0f, -0.025f * rAmt + bounce, 0f);
                tHipsE = new Vector3(-15f * rAmt + c * 2.5f, -s * 8f * rAmt, s * 2.5f * rAmt);
                tTorsoE = new Vector3(-4f * rAmt, s * 15f * rAmt, 0f);
                tHeadE = new Vector3(12f * rAmt - c * 2f, -s * 10f * rAmt, 0f);

                // Tall flame hair & side bangs stream dynamically behind!
                tHairE = new Vector3(28f * rAmt + c * 6f + hairFlickA, -s * 8f * rAmt, 0f);
                tBangLE = new Vector3(-26f * rAmt + c * 6f, 0f, 7f * rAmt);
                tBangRE = new Vector3(-26f * rAmt - c * 6f, 0f, -7f * rAmt);

                // Arms pump counter-phase to legs!
                tArmLE = new Vector3(0f, s * 52f * rAmt, -24f + Mathf.Max(0f, s) * 12f);
                tArmRE = new Vector3(0f, s * 52f * rAmt, 24f - Mathf.Max(0f, -s) * 12f);

                // Golden skirt billows backward with each step
                tSkirtE = new Vector3(-28f * rAmt + Mathf.Sin(stridePhase * 2f) * 6f * rAmt, 0f, s * 4f * rAmt);

                // Symmetric stride around neutral (-18/+16 rest offset compensated!)
                float legSwing = s * 40f * rAmt;
                tLegFE = new Vector3(-14f + legSwing, 0f, 0f);
                tLegBE = new Vector3(14f - legSwing, 0f, 0f);
                blend = 20f;
            }

            // ---- Additive Landing Cushion Dip ----
            if (landTimer > 0f && grounded && !dashing)
            {
                float lu = Mathf.Sin((landTimer / LandDuration) * Mathf.PI);
                tHipsOff.y -= 0.068f * lu;
                tHipsE.x -= 14f * lu;
                tHeadE.x -= 8f * lu;
                tHairE.x -= 16f * lu;
                tBangLE.x += 16f * lu;
                tBangRE.x += 16f * lu;
                tArmLE.z += 20f * lu;
                tArmRE.z -= 20f * lu;
                tSkirtSc += new Vector3(0.18f * lu, -0.05f * lu, 0.16f * lu);
                blend = Mathf.Max(blend, 24f);
            }

            // ---- Give a Spark Channeling Overlay (holding E at a Dead Spirit) ----
            if (isChannelingSpark && !dashing && fireballTimer <= 0f)
            {
                float ch = 0.55f + 0.45f * sparkProgress;
                float pulse = Mathf.Sin(t * 14f) * 4f * sparkProgress;
                tTorsoE = Vector3.Lerp(tTorsoE, new Vector3(-10f, 0f, 0f), ch);
                tHeadE = Vector3.Lerp(tHeadE, new Vector3(-14f, 0f, 0f), ch);
                tArmLE = new Vector3(0f, 64f + pulse, -6f + 12f * sparkProgress);
                tArmRE = new Vector3(0f, -64f - pulse, 6f - 12f * sparkProgress);
                tHairSc = new Vector3(1f, 1.08f + 0.12f * sparkProgress, 1f);
            }

            // ---- Light Burst Radial Power-Release Overlay ----
            if (burstPoseTimer > 0f)
            {
                float bu = Mathf.Sin((burstPoseTimer / BurstDuration) * Mathf.PI);
                tHipsOff.y += 0.075f * bu;
                tTorsoE = new Vector3(16f * bu, 0f, 0f);
                tHeadE = new Vector3(18f * bu, 0f, 0f);
                tArmLE = new Vector3(0f, -26f * bu, 56f * bu);
                tArmRE = new Vector3(0f, 26f * bu, -56f * bu);
                tHairSc = new Vector3(1.1f * bu + (1f - bu), 1.30f * bu + (1f - bu), 1.1f * bu + (1f - bu));
                tSkirtSc = new Vector3(1f + 0.25f * bu, 1f, 1f + 0.25f * bu);
                blend = 28f;
            }

            // ---- FIREBALL CAST Upper-Body Thrust Overlay (works grounded AND mid-air!) ----
            float flareAlpha = 0f;
            float ringAlpha = 0f;
            float ringScale = 0.2f;
            if (fireballTimer > 0f)
            {
                float u = 1f - Mathf.Clamp01(fireballTimer / FireballDuration); // 0 -> 1
                if (u < 0.16f)
                {
                    // Snappy coil anticipation gathering fire close to chest
                    float a = u / 0.16f;
                    tTorsoE = new Vector3(8f * a, 22f * a, 0f);
                    tHeadE = new Vector3(-4f * a, -18f * a, 0f);
                    tArmLE = new Vector3(0f, -24f * a, 12f * a);
                    tArmRE = new Vector3(0f, 24f * a, -12f * a);
                    flareAlpha = a * 0.65f;
                }
                else
                {
                    // Explosive two-handed forward Fire-Bender thrust + recoil!
                    float su = (u - 0.16f) / 0.84f;
                    float thrust = Mathf.Sin(Mathf.Clamp01(1f - su * 0.92f) * Mathf.PI * 0.5f);
                    tTorsoE = Vector3.Lerp(tTorsoE, new Vector3(-14f, -20f, 0f), thrust);
                    tHeadE = Vector3.Lerp(tHeadE, new Vector3(14f - fireballAimPitch * 0.35f, 22f, 0f), thrust);
                    // Both arms thrust straight ahead toward the Fireball, angled up/down if aiming!
                    tArmLE = Vector3.Lerp(tArmLE, new Vector3(0f, 76f, 12f + fireballAimPitch), thrust);
                    tArmRE = Vector3.Lerp(tArmRE, new Vector3(0f, -82f, -12f - fireballAimPitch), thrust);
                    // Hair, bangs & skirt whip sharply back from the fiery blast recoil!
                    tHairE.x += 34f * thrust;
                    tBangLE.x -= 28f * thrust;
                    tBangRE.x -= 28f * thrust;
                    tSkirtE.x -= 22f * thrust;
                    tHairSc = Vector3.Lerp(tHairSc, new Vector3(0.95f, 1.22f, 0.95f), thrust);

                    if (grounded && !running)
                    {
                        // Braced grounded firing stance
                        tHipsOff.y -= 0.03f * thrust;
                        tLegFE = Vector3.Lerp(tLegFE, new Vector3(14f, 0f, 0f), thrust);
                        tLegBE = Vector3.Lerp(tLegBE, new Vector3(-20f, 0f, 0f), thrust);
                    }

                    flareAlpha = Mathf.Clamp01(1f - su * 1.45f);
                    ringAlpha = Mathf.Clamp01(1f - su * 1.25f) * 0.85f;
                    ringScale = Mathf.Lerp(0.18f, 0.72f, su);
                }
                blend = 36f;
            }

            // ---- Hurt Knockback Recoil Overlay ----
            if (hurtTimer > 0f)
            {
                float hu = hurtTimer / HurtDuration;
                tTorsoE = new Vector3(24f * hu, 0f, 0f);
                tHeadE = new Vector3(26f * hu, 0f, 0f);
                tArmLE = new Vector3(0f, -35f * hu, 32f * hu);
                tArmRE = new Vector3(0f, 35f * hu, -32f * hu);
                blend = 28f;
            }

            // Smooth spherical interpolation across all 11 bones
            float k = Mathf.Clamp01(dt * blend);
            curHipsOff = Vector3.Lerp(curHipsOff, tHipsOff, k);
            qHips  = Quaternion.Slerp(qHips,  Quaternion.Euler(tHipsE),  k);
            qTorso = Quaternion.Slerp(qTorso, Quaternion.Euler(tTorsoE), k);
            qHead  = Quaternion.Slerp(qHead,  Quaternion.Euler(tHeadE),  k);
            qHair  = Quaternion.Slerp(qHair,  Quaternion.Euler(tHairE),  Mathf.Clamp01(dt * 12f));
            qBangL = Quaternion.Slerp(qBangL, Quaternion.Euler(tBangLE), Mathf.Clamp01(dt * 13f));
            qBangR = Quaternion.Slerp(qBangR, Quaternion.Euler(tBangRE), Mathf.Clamp01(dt * 13f));
            qArmL  = Quaternion.Slerp(qArmL,  Quaternion.Euler(tArmLE),  k);
            qArmR  = Quaternion.Slerp(qArmR,  Quaternion.Euler(tArmRE),  k);
            qSkirt = Quaternion.Slerp(qSkirt, Quaternion.Euler(tSkirtE), Mathf.Clamp01(dt * 11f));
            qLegF  = Quaternion.Slerp(qLegF,  Quaternion.Euler(tLegFE),  k);
            qLegB  = Quaternion.Slerp(qLegB,  Quaternion.Euler(tLegBE),  k);
            curHairScale  = Vector3.Lerp(curHairScale,  tHairSc,  k);
            curSkirtScale = Vector3.Lerp(curSkirtScale, tSkirtSc, k);

            hips.localPosition = hipsRestLocalPos + curHipsOff;
            hips.localRotation = qHips;
            torso.localRotation = qTorso;
            head.localRotation = qHead;
            if (hairMain != null) { hairMain.localRotation = qHair; hairMain.localScale = curHairScale; }
            if (bangL != null) bangL.localRotation = qBangL;
            if (bangR != null) bangR.localRotation = qBangR;
            armL.localRotation = qArmL;
            armR.localRotation = qArmR;
            if (skirt != null) { skirt.localRotation = qSkirt; skirt.localScale = curSkirtScale; }
            legFront.localRotation = qLegF;
            legBack.localRotation = qLegB;

            UpdateCastFx(flareAlpha, ringAlpha, ringScale);
        }

        void UpdateCastFx(float flareAlpha, float ringAlpha, float ringScale)
        {
            // Update palm flare & blast ring during Fireball cast (or soft glow while channeling Spark!)
            float sparkGlow = isChannelingSpark ? (0.35f + 0.45f * sparkProgress) : 0f;
            if (castFlareRenderer != null)
            {
                float fa = Mathf.Max(flareAlpha, sparkGlow);
                castFlareRenderer.color = isChannelingSpark && flareAlpha < 0.05f
                    ? new Color(0.55f, 0.98f, 0.88f, fa)
                    : new Color(1f, 0.88f, 0.48f, fa);
                float fs = Mathf.Lerp(0.18f, 0.48f, fa);
                castFlareRenderer.transform.localScale = Vector3.one * fs;
            }
            if (castRingRenderer != null)
            {
                castRingRenderer.color = new Color(1f, 0.56f, 0.16f, ringAlpha);
                castRingRenderer.transform.localScale = Vector3.one * ringScale;
            }
        }
    }
}

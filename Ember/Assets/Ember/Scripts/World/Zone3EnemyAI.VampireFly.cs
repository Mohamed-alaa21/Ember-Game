using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    // Zone3EnemyAI part: the VampireFly behaviour, swoop and wing flapping
    public partial class Zone3EnemyAI
    {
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
                    float x = transform.position.x + patrolDir * config.patrolSpeed * dt;
                    if (x >= maxX) { x = maxX; patrolDir = -1; }
                    else if (x <= minX) { x = minX; patrolDir = 1; }
                    float hoverY = spawnPos.y + Mathf.Sin(t * 2.6f) * 0.45f;
                    transform.position = new Vector3(x, Mathf.Lerp(transform.position.y, hoverY, dt * 4f), transform.position.z);
                    facing = patrolDir;

                    if (cooldownTimer <= 0f && PlayerAliveAndReady(out Vector2 pd) && !player.IsDashing)
                    {
                        if (pd.magnitude <= config.detectionRadius && Mathf.Abs(pd.y) <= config.verticalDetectTolerance + 1.5f)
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
                    bodyPitch = 16f; // rear up before diving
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
                    bodyPitch = -32f; // dive
                    float dur = Mathf.Max(0.42f, Vector2.Distance(swoopStart, swoopTarget) / Mathf.Max(2f, config.swoopSpeed));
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
                        cooldownTimer = config.cooldownDuration;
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
            float f2 = Mathf.Sin(t * flapFreq - 0.72f); // tips lag behind a little
            float k = 1f - Mathf.Exp(-18f * dt);
            LerpRot(flyBody, new Vector3(bodyPitch + f1 * 4f, 0f, 0f), k);
            LerpRot(flyChest, new Vector3(-f1 * 5f, 0f, 0f), k);
            LerpRot(flyHead, new Vector3(-bodyPitch * 0.55f, 0f, 0f), k);
            // WingL is +X, WingR is -X, flap around Z and sweep around Y
            LerpRot(wingLIn, new Vector3(0f, f1 * 18f, f1 * flapAmp), k);
            LerpRot(wingLOut, new Vector3(0f, f2 * 12f, f2 * (flapAmp * 0.78f)), k);
            LerpRot(wingRIn, new Vector3(0f, -f1 * 18f, -f1 * flapAmp), k);
            LerpRot(wingROut, new Vector3(0f, -f2 * 12f, -f2 * (flapAmp * 0.78f)), k);
            LerpRot(flyArmL, new Vector3(CurrentState == Zone3EnemyState.Attacking ? -28f : f1 * 10f, 0f, 0f), k);
            LerpRot(flyArmR, new Vector3(CurrentState == Zone3EnemyState.Attacking ? -28f : -f1 * 10f, 0f, 0f), k);
            LerpRot(flyLegs, new Vector3(-16f + f2 * 12f, 0f, 0f), k);
            LerpRot(flyTail, new Vector3(-10f + f2 * 18f, Mathf.Sin(t * 4f) * 10f, 0f), k);
        }
    }
}

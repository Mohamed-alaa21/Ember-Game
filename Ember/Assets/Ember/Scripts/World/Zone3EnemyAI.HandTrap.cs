using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    // Zone3EnemyAI part: the HandTrap behaviour and its arm animation
    public partial class Zone3EnemyAI
    {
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
                        if (Mathf.Abs(d.x) <= config.triggerRadius && d.y >= -0.4f && d.y <= 1.85f)
                        {
                            CurrentState = Zone3EnemyState.Telegraph;
                            stateTimer = config.telegraphDuration;
                            actionFiredThisState = false;
                            AudioManager.Play(SfxId.WardenCharge, 0.72f, 0.08f);
                            if (dustParticles != null) dustParticles.Emit(10);
                        }
                    }
                    break;

                case Zone3EnemyState.Telegraph:
                    stateTimer -= dt;
                    targetEmerge = 0.24f + Mathf.Sin(t * 42f) * 0.05f;
                    targetCurl = -0.35f; // open the fingers before closing
                    emergeSpeed = 16f;
                    spinSpeed = 290f;
                    lightInt = 1.65f;
                    lightCol = new Color(0.95f, 0.24f, 0.52f, 1f);
                    if (stateTimer <= 0f)
                    {
                        CurrentState = Zone3EnemyState.Attacking;
                        stateTimer = config.attackDuration;
                        actionFiredThisState = false;
                        AudioManager.Play(SfxId.Dash, 0.9f, 0.12f);
                        CameraFollow2D.Shake(0.16f, 0.18f);
                        if (dustParticles != null) dustParticles.Emit(18);
                        if (accentSparks != null) accentSparks.Emit(16);
                    }
                    break;

                case Zone3EnemyState.Attacking:
                    stateTimer -= dt;
                    float u = 1f - Mathf.Clamp01(stateTimer / Mathf.Max(0.05f, config.attackDuration));
                    targetEmerge = 1.0f;
                    // go straight up open, then close
                    targetCurl = u < 0.28f ? -0.32f : Mathf.Lerp(-0.32f, 0.88f, Mathf.Clamp01((u - 0.28f) / 0.35f));
                    emergeSpeed = 24f;
                    spinSpeed = 380f;
                    lightInt = 2.05f;
                    lightCol = new Color(0.92f, 0.20f, 0.42f, 1f);

                    // only hurts while erupting
                    if (!actionFiredThisState && u >= 0.10f && u <= 0.78f && PlayerAliveAndReady(out Vector2 gd))
                    {
                        if (!player.IsInvincible && Mathf.Abs(gd.x) <= 1.25f && gd.y >= -0.2f && gd.y <= 1.85f)
                        {
                            actionFiredThisState = true;
                            player.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration + 0.18f, new Vector2(config.knockbackVelocity.x * 0.72f, config.knockbackVelocity.y * 1.1f));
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
                        cooldownTimer = config.cooldownDuration;
                        CurrentState = Zone3EnemyState.IdleOrPatrol;
                    }
                    break;

                case Zone3EnemyState.Suppressed:
                    stateTimer -= dt;
                    targetEmerge = -0.18f; // pushed underground by Light Burst
                    targetCurl = 0.65f;
                    emergeSpeed = 12f;
                    spinSpeed = 18f;
                    lightInt = 0.18f;
                    if (stateTimer <= 0f)
                        CurrentState = Zone3EnemyState.IdleOrPatrol;
                    break;

                case Zone3EnemyState.Staggered:
                    stateTimer -= dt;
                    targetEmerge = 0.68f; // stay half out so the 2nd fireball can hit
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
                // animate each arm
                for (int i = 0; i < handArms.Length; i++)
                {
                    var arm = handArms[i];
                    if (arm == null) continue;
                    float phase = i * 1.17f + t * (CurrentState == Zone3EnemyState.Attacking ? 12.5f : 3.6f);
                    float writhe = Mathf.Sin(phase) * (CurrentState == Zone3EnemyState.Attacking ? 15f : 8f);
                    float twist = Mathf.Cos(phase * 0.8f) * 14f;
                    Vector3 radial = armRestDirs[i];
                    // positive curl tilts the arm towards the center
                    float tilt = handClawCurl01 * 26f + writhe;
                    float rx = radial.z * tilt;
                    float rz = -radial.x * tilt;
                    arm.localRotation = Quaternion.Euler(rx, twist, rz);
                }
            }

            if (vortexRoot != null)
            {
                vortexSpinAngle += spinSpeed * dt;
                // tilt it a bit towards the camera so you can see the portal on the ground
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
    }
}

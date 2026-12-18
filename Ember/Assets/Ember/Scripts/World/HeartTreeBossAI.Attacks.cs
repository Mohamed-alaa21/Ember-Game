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
    // HeartTreeBossAI part: the three attacks (charge slash, orb cast, leap slam)
    public partial class HeartTreeBossAI
    {
        void StartChargeSlash()
        {
            FacePlayer();
            float target = player != null ? player.transform.position.x + facing * 1.85f : transform.position.x + facing * 6f;
            chargeTargetX = Mathf.Clamp(target, arenaMinX + 0.5f, arenaMaxX - 0.5f);
            chargeTelegraphTimer = CurrentPhase == 3 ? config.chargeTelegraphDuration * 0.78f : config.chargeTelegraphDuration;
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
            float nx = Mathf.MoveTowards(transform.position.x, chargeTargetX, config.chargeSpeed * spdMul * dt);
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

                // hitbox in front of the sword
                if (player != null && !player.IsInvincible)
                {
                    Vector2 d = player.transform.position - transform.position;
                    if (Mathf.Sign(d.x) == Mathf.Sign(facing) && Mathf.Abs(d.x) <= 3.45f && d.y >= -0.3f && d.y <= 2.35f)
                        player.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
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
            stateTimer = CurrentPhase == 3 ? config.orbChargeDuration * 0.80f : config.orbChargeDuration;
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
                float u = Mathf.Clamp01(1f - stateTimer / Mathf.Max(0.1f, config.orbChargeDuration));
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
                orb.Launch(dir, config.orbSpeed + (CurrentPhase == 3 ? 1.0f : 0f), 26f, 0.36f, config.orbFlameDamage, leaveOneFlameIfHealthy: true);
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
            stateTimer = 0.42f; // short recovery after landing
            CurrentState = BossState.LeapSlam;
            AudioManager.Play(SfxId.Jump, 1.0f, 0.04f);
            if (dustParticles != null) dustParticles.Emit(20);
        }

        void TickLeapSlam(float dt)
        {
            if (!slamImpactFired)
            {
                leapElapsed += dt;
                float dur = CurrentPhase == 3 ? config.leapDuration * 0.88f : config.leapDuration;
                float u = Mathf.Clamp01(leapElapsed / Mathf.Max(0.2f, dur));
                float x = Mathf.Lerp(leapStartPos.x, leapEndPos.x, u);
                float arc = Mathf.Sin(u * Mathf.PI) * config.leapHeight;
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

            // two shockwaves left and right, jump over them or use Light Burst
            DarkOrb prefab = shockwaveOrbPrefab != null ? shockwaveOrbPrefab : darkOrbPrefab;
            if (prefab != null)
            {
                float y = arenaFloorY + 0.52f;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 sp = new Vector3(transform.position.x + s * 1.35f, y, -0.55f);
                    var wave = Instantiate(prefab, sp, Quaternion.identity);
                    wave.gameObject.SetActive(true);
                    wave.Launch(new Vector2(s, 0f), config.shockwaveSpeed, 22f, 0.40f, config.shockwaveFlameDamage, leaveOneFlameIfHealthy: true);
                }
            }

            // hit check at the landing spot
            if (player != null && !player.IsInvincible)
            {
                Vector2 d = player.transform.position - transform.position;
                if (Mathf.Abs(d.x) <= 2.65f && d.y >= -0.3f && d.y <= 1.65f)
                    player.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
            }
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    // Zone3EnemyAI part: the MonsterPlant behaviour, bite / spit and its animation
    public partial class Zone3EnemyAI
    {
        void TickMonsterPlant(float dt)
        {
            float t = Time.time + animSeed;
            float sway = Mathf.Sin(t * 2.1f);
            float sway2 = Mathf.Cos(t * 3.2f);

            if (CurrentState == Zone3EnemyState.IdleOrPatrol && PlayerAliveAndReady(out Vector2 pd))
            {
                if (Mathf.Abs(pd.x) > 0.35f) facing = pd.x >= 0f ? 1f : -1f;
                float dist = pd.magnitude;
                if (cooldownTimer <= 0f && dist <= config.triggerRadius && Mathf.Abs(pd.y) <= config.verticalDetectTolerance)
                {
                    isPlantRangedCast = false;
                    CurrentState = Zone3EnemyState.Telegraph;
                    stateTimer = config.telegraphDuration;
                    actionFiredThisState = false;
                    AudioManager.Play(SfxId.WardenCharge, 0.72f, 0.08f);
                }
                else if (CanSpit && spitCooldownTimer <= 0f && Mathf.Abs(pd.x) >= config.spitMinRange && Mathf.Abs(pd.x) <= config.spitRange && Mathf.Abs(pd.y) <= config.verticalDetectTolerance + 1.8f)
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
                    if (!player.IsInvincible && md.magnitude <= config.triggerRadius + 0.55f && Mathf.Sign(md.x) == Mathf.Sign(facing))
                    {
                        actionFiredThisState = true;
                        player.ApplyContactHit(transform.position, config.contactFlameCost, config.contactFreezeDuration, config.knockbackVelocity);
                    }
                }
                if (stateTimer <= 0f)
                {
                    if (isPlantRangedCast) spitCooldownTimer = config.spitCooldown;
                    else cooldownTimer = config.cooldownDuration;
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

            // -rx leans forward, +rx leans back
            float sLow = sway * 5f;
            float sMid = sway * 8f - 4f;
            float sNk = -sway2 * 9f - 4f;
            float sHd = sway2 * 7f;
            float sJaw = -6f - (0.5f + 0.5f * Mathf.Sin(t * 3.8f)) * 12f;
            float blend = 10f;

            if (CurrentState == Zone3EnemyState.Telegraph)
            {
                blend = 14f;
                sLow = 14f; sMid = 20f; sNk = 16f; sHd = -12f; sJaw = -34f; // open mouth
            }
            else if (CurrentState == Zone3EnemyState.Attacking)
            {
                blend = 26f;
                sLow = -18f; sMid = -26f; sNk = -22f; sHd = 14f;
                sJaw = isPlantRangedCast ? -28f : 12f; // bite
            }
            else if (CurrentState == Zone3EnemyState.Suppressed)
            {
                blend = 10f;
                sLow = 22f; sMid = 24f; sNk = 18f; sHd = 10f; sJaw = 4f; // pulls back from Light Burst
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
            float spd = config.spitSpeed;
            int dmg = config.spitFlameDamage;
            orb.Launch(dir, spd, 12.0f, 0.28f, dmg, leaveOneFlameIfHealthy: true);
            AudioManager.Play(SfxId.Fireball, 0.75f, 0.14f);
            if (accentSparks != null) accentSparks.Emit(14);
        }
    }
}

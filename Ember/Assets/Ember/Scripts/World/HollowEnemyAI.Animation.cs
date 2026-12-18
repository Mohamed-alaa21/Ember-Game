using UnityEngine;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    public partial class HollowEnemyAI
    {
        // ---- procedural animation ----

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
            float spdN = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.25f, config.patrolSpeed * (running ? config.chargeSpeedMultiplier : 1f)));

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
                        float u = Mathf.Clamp01(1f - orbChargeTimer / Mathf.Max(0.05f, config.orbChargeDuration));
                        float tremb = Mathf.Sin(time * 38f) * 3.5f * u;
                        // charging the orb: lean back, left hand up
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
                        // throw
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
                        // sword wind-up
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
                        // slash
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
                        // run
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
            // stride speed tuned for the wolf's scale (1.24) so the paws don't slide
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
            float w = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.25f, config.patrolSpeed));

            // look at the player when they're within ~9 units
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

            // bend spine/neck/tail when turning
            float bendYaw = turnBend * (facing >= 0f ? -1f : 1f);

            // base standing pose, back legs slightly bent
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
                        // idle at the end of the patrol
                        float sniff = Mathf.Sin(time * 4.6f) * 2.8f;
                        float dip = (1f - alert) * 0.65f;
                        rNk.x -= 16f * dip - sniff * dip;
                        rHd.x += 6f * dip + sniff * dip;
                        rJw.x = -3f - Mathf.Max(0f, pant) * 5f;
                        pelvY = -0.015f + breath * 0.006f;
                    }
                    else
                    {
                        // trot: diagonal legs move together (FL+BR, FR+BL)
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

                        // keep the back and head fairly level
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
                        // crouch before the pounce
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
                        // stopping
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
                        // pounce + bite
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
                        // gallop, legs in order FL, FR, BR, BL
                        float pFL = stridePhase;
                        float pFR = stridePhase - 0.48f;
                        float pBR = stridePhase + Mathf.PI + 0.12f;
                        float pBL = stridePhase + Mathf.PI - 0.36f;

                        float sFL = Mathf.Sin(pFL), sFR = Mathf.Sin(pFR);
                        float sBR = Mathf.Sin(pBR), sBL = Mathf.Sin(pBL);
                        float ext = Mathf.Sin(stridePhase - 0.22f); // 1 = stretched out, -1 = legs gathered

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

                        // small hop in the middle of the stride
                        pelvY = Mathf.Max(0f, ext) * 0.065f - 0.025f;
                        targetPounceY = Mathf.Max(0f, ext - 0.25f) * 0.09f;
                    }
                    break;
                }

                case HollowEnemyState.BackingAway:
                {
                    // backing away, tail down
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
    }
}

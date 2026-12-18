using UnityEngine;
using Ember.Core;
using Ember.Data;
using Ember.Player;

namespace Ember.World
{
    public partial class WardenAI
    {
        // Poses the 7 rig parts. Everything is in facing-left space, visualRoot gets
        // scale.x = -1 when facing right. Note: +Z rotation is counter-clockwise.
        void AnimateArticulatedRig(float dt, float absDx)
        {
            float baseScale = isHeavyVariant ? 1.22f : 1f;
            float xSign = (spriteFacesLeft ? (facing > 0f ? -1f : 1f) : (facing < 0f ? -1f : 1f));
            visualRoot.localScale = new Vector3(xSign * baseScale, baseScale, 1f);

            float time = Time.time;
            bool isRunning = CurrentState == WardenState.Charging && chargeTelegraphTimer <= 0f && chargeRecoveryTimer <= 0f;
            float phaseRate = isRunning ? 3.85f : 2.95f;
            stridePhase += absDx * phaseRate;

            // dust on each footstep while running
            float halfStep = Mathf.Floor(stridePhase / Mathf.PI);
            if (halfStep != lastStrideHalfStep)
            {
                lastStrideHalfStep = halfStep;
                if (isRunning && dustParticles != null)
                    dustParticles.Emit(3);
            }

            if (UsingUnityAnimator && unityAnimator.isActiveAndEnabled)
            {
                unityAnimator.SetBool(AnimIsKneeling, false);
                unityAnimator.SetInteger(AnimState, (int)CurrentState);
                unityAnimator.SetBool(AnimTelegraph, chargeTelegraphTimer > 0f);
                unityAnimator.SetBool(AnimIsAttacking, slashAnimTimer > 0f);

                // eye glow and slash arc still need updating when the Animator is driving the pose
                Color eCol = CurrentState == WardenState.Staggered
                    ? new Color(1f, 0.72f, 0.25f, 0.65f)
                    : (CurrentState == WardenState.Charging
                        ? new Color(1f, 0.32f, 0.14f, 0.98f)
                        : new Color(0.92f, 0.35f, 0.25f, CurrentState == WardenState.BackingAway ? 0.14f : 0.28f + 0.08f * Mathf.Sin(time * 3.1f)));
                float eScale = CurrentState == WardenState.Charging ? 0.28f : (CurrentState == WardenState.Staggered ? 0.20f : 0.16f);
                if (eyeGlintRenderer != null && CurrentState != WardenState.Dispelled)
                {
                    eyeGlintRenderer.color = eCol;
                    eyeGlintRenderer.transform.localScale = new Vector3(eScale * 1.4f, eScale * 0.72f, 1f);
                }
                if (slashArcRenderer != null)
                {
                    float a = Mathf.Clamp01(slashArcAlpha);
                    slashArcRenderer.color = new Color(1f, 0.85f, 0.75f, a);
                    float sc = Mathf.Lerp(1.15f, 1.62f, 1f - a);
                    slashArcRenderer.transform.localScale = new Vector3(sc, sc * 1.08f, 1f);
                    slashArcRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-26f, 22f, 1f - a));
                }
                return;
            }

            float sinS = Mathf.Sin(stridePhase);
            float cosS = Mathf.Cos(stridePhase);
            float breath = Mathf.Sin(time * 2.5f);

            // target values for this frame
            float tTorsoRot = 0f, tHeadRot = 0f, tCloakRot = 0f, tArmRot = 0f, tSwordRot = 0f;
            float tLegFRot = 0f, tLegBRot = 0f;
            Vector3 tTorsoOff = Vector3.zero;
            Vector3 tSwordOff = Vector3.zero;
            Vector3 tLegFOff = Vector3.zero;
            Vector3 tLegBOff = Vector3.zero;
            float blendSpeed = 14f;
            float eyeAlpha = 0.28f;
            float eyeScale = 0.16f;
            Color eyeCol = new Color(0.92f, 0.35f, 0.25f, 1f);

            switch (CurrentState)
            {
                case WardenState.Patrolling:
                {
                    float walkAmt = Mathf.Clamp01(smoothedSpeed / Mathf.Max(0.2f, config.patrolSpeed));
                    tLegFRot = sinS * 24f * walkAmt;
                    tLegBRot = -sinS * 24f * walkAmt;
                    tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.065f * walkAmt, 0f);
                    tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.065f * walkAmt, 0f);

                    tTorsoRot = 5.5f * walkAmt + breath * 1.4f;
                    tTorsoOff = new Vector3(0f, Mathf.Abs(cosS) * 0.042f * walkAmt + breath * 0.014f, 0f);
                    tHeadRot = -2.5f * walkAmt + Mathf.Sin(time * 1.35f) * 4.5f; // slow look around
                    tArmRot = -sinS * 15f * walkAmt + breath * 2f;
                    // sword held low, swings a little with the steps
                    tSwordRot = 8f + Mathf.Sin(stridePhase - 0.55f) * 9f * walkAmt + breath * 1.8f;
                    tSwordOff = new Vector3(0.02f, -0.02f + Mathf.Abs(cosS) * 0.025f * walkAmt, 0f);
                    tCloakRot = 7f * walkAmt + Mathf.Sin(time * 2.8f) * 6.5f + sinS * 4.5f * walkAmt;
                    eyeAlpha = 0.26f + 0.08f * Mathf.Sin(time * 3.1f);
                    blendSpeed = 12f;
                    break;
                }

                case WardenState.Charging:
                {
                    eyeCol = new Color(1.0f, 0.32f, 0.14f, 1f);
                    if (chargeTelegraphTimer > 0f)
                    {
                        // wind-up: sword goes up over the head so the player can see the attack coming
                        float u = 1f - Mathf.Clamp01(chargeTelegraphTimer / TelegraphDur);
                        float ease = u * u * (3f - 2f * u);
                        tTorsoRot = Mathf.Lerp(4f, -10f, ease);
                        tTorsoOff = new Vector3(0.07f * ease, -0.10f * ease, 0f);
                        tHeadRot = 12f * ease;
                        tLegFRot = -26f * ease;
                        tLegBRot = 24f * ease;
                        tSwordRot = Mathf.Lerp(8f, -152f, ease);
                        tSwordOff = Vector3.Lerp(Vector3.zero, new Vector3(0.18f, 0.56f, 0f), ease);
                        tArmRot = Mathf.Lerp(0f, -118f, ease);
                        tCloakRot = 26f * ease + Mathf.Sin(time * 18f) * 4f;
                        eyeAlpha = 0.95f;
                        eyeScale = 0.29f + 0.06f * Mathf.Sin(time * 32f);
                        blendSpeed = 20f;
                    }
                    else if (slashAnimTimer > 0f)
                    {
                        // slash
                        float su = 1f - Mathf.Clamp01(slashAnimTimer / SlashSwingDuration);
                        float whip = 1f - Mathf.Pow(1f - su, 3.2f);
                        tLegFRot = sinS * 48f;
                        tLegBRot = -sinS * 48f;
                        tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.14f, 0f);
                        tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.14f, 0f);

                        tTorsoRot = Mathf.Lerp(10f, 25f, whip);
                        tTorsoOff = new Vector3(-0.10f * whip, -0.07f + Mathf.Abs(cosS) * 0.06f, 0f);
                        tHeadRot = -8f * whip;
                        tSwordRot = Mathf.Lerp(-152f, 34f, whip);
                        tSwordOff = new Vector3(
                            Mathf.Lerp(0.18f, -0.24f, whip) - Mathf.Sin(whip * Mathf.PI) * 0.22f,
                            Mathf.Lerp(0.56f, -0.08f, whip) + Mathf.Sin(whip * Mathf.PI) * 0.18f,
                            0f);
                        tArmRot = Mathf.Lerp(-118f, 22f, whip);
                        tCloakRot = 48f + Mathf.Sin(time * 26f) * 10f;
                        eyeAlpha = 1f;
                        eyeScale = 0.30f;
                        blendSpeed = 34f;
                    }
                    else if (chargeRecoveryTimer > 0f)
                    {
                        // recovery
                        float ru = 1f - Mathf.Clamp01(chargeRecoveryTimer / ChargeRecoveryDuration);
                        tTorsoRot = Mathf.Lerp(22f, 6f, ru);
                        tTorsoOff = new Vector3(Mathf.Lerp(-0.08f, 0f, ru), Mathf.Lerp(-0.08f, 0f, ru), 0f);
                        tLegFRot = Mathf.Lerp(-30f, -6f, ru);
                        tLegBRot = Mathf.Lerp(28f, 6f, ru);
                        tSwordRot = Mathf.Lerp(32f, 10f, ru);
                        tSwordOff = Vector3.Lerp(new Vector3(-0.20f, -0.06f, 0f), Vector3.zero, ru);
                        tArmRot = Mathf.Lerp(18f, 0f, ru);
                        tCloakRot = Mathf.Lerp(36f, 10f, ru);
                        eyeAlpha = Mathf.Lerp(0.9f, 0.35f, ru);
                        eyeScale = Mathf.Lerp(0.24f, 0.16f, ru);
                        blendSpeed = 14f;
                    }
                    else
                    {
                        // running, sword raised
                        tLegFRot = sinS * 48f;
                        tLegBRot = -sinS * 48f;
                        tLegFOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.145f, 0f);
                        tLegBOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.145f, 0f);

                        tTorsoRot = 18f + cosS * 3.5f;
                        tTorsoOff = new Vector3(-0.05f, -0.06f + Mathf.Abs(cosS) * 0.085f, 0f);
                        tHeadRot = -9f - cosS * 2.5f;
                        tSwordRot = -136f + sinS * 14f;
                        tSwordOff = new Vector3(0.14f, 0.48f + Mathf.Abs(cosS) * 0.05f, 0f);
                        tArmRot = -96f - sinS * 16f;
                        tCloakRot = 44f + Mathf.Sin(time * 24f) * 11f;
                        eyeAlpha = 1f;
                        eyeScale = 0.27f;
                        blendSpeed = 20f;
                    }
                    break;
                }

                case WardenState.BackingAway:
                {
                    // backing away from the light
                    tLegFRot = -sinS * 28f;
                    tLegBRot = sinS * 28f;
                    tLegFOff = new Vector3(0f, Mathf.Max(0f, sinS) * 0.07f, 0f);
                    tLegBOff = new Vector3(0f, Mathf.Max(0f, -sinS) * 0.07f, 0f);

                    tTorsoRot = -11f + Mathf.Sin(time * 10f) * 2.5f;
                    tTorsoOff = new Vector3(0.05f, Mathf.Abs(cosS) * 0.04f, 0f);
                    tHeadRot = -14f; // look away
                    tArmRot = -76f + Mathf.Sin(time * 12f) * 5f;
                    tSwordRot = -56f + Mathf.Sin(time * 11f) * 6f; // sword across chest
                    tSwordOff = new Vector3(-0.06f, 0.24f, 0f);
                    tCloakRot = 16f + Mathf.Sin(time * 14f) * 8f;
                    eyeAlpha = 0.12f;
                    blendSpeed = 14f;
                    break;
                }

                case WardenState.Staggered:
                {
                    // stagger: hunched and shaking, cracks glow
                    float tremor = Mathf.Sin(time * 42f);
                    tLegFRot = -16f;
                    tLegBRot = 18f;
                    tTorsoRot = 14f + tremor * 3.5f;
                    tTorsoOff = new Vector3(tremor * 0.045f, -0.14f, 0f);
                    tHeadRot = 18f + tremor * 5f;
                    tArmRot = 16f + tremor * 6f;
                    tSwordRot = 26f + tremor * 4f;
                    tSwordOff = new Vector3(-0.08f, -0.10f, 0f);
                    tCloakRot = 6f + tremor * 5f;
                    eyeCol = new Color(1f, 0.72f, 0.25f, 1f);
                    eyeAlpha = 0.45f + 0.35f * Mathf.Abs(tremor);
                    eyeScale = 0.20f;
                    blendSpeed = 18f;
                    break;
                }
            }

            float k = Mathf.Clamp01(dt * blendSpeed);
            curTorsoRot = Mathf.Lerp(curTorsoRot, tTorsoRot, k);
            curHeadRot = Mathf.Lerp(curHeadRot, tHeadRot, k);
            curCloakRot = Mathf.Lerp(curCloakRot, tCloakRot, k);
            curArmRot = Mathf.Lerp(curArmRot, tArmRot, k);
            curSwordRot = Mathf.Lerp(curSwordRot, tSwordRot, k);
            curLegFRot = Mathf.Lerp(curLegFRot, tLegFRot, k);
            curLegBRot = Mathf.Lerp(curLegBRot, tLegBRot, k);

            curTorsoOff = Vector3.Lerp(curTorsoOff, tTorsoOff, k);
            curSwordOff = Vector3.Lerp(curSwordOff, tSwordOff, k);
            curLegFOff = Vector3.Lerp(curLegFOff, tLegFOff, k);
            curLegBOff = Vector3.Lerp(curLegBOff, tLegBOff, k);

            // apply. head/cloak/arm/sword are offset with the torso so the parts stay attached
            torsoPivot.localPosition = torsoBase + curTorsoOff;
            torsoPivot.localRotation = Quaternion.Euler(0f, 0f, curTorsoRot);
            torsoPivot.localScale = new Vector3(1f, 1f + breath * 0.015f, 1f);

            if (headPivot != null)
            {
                headPivot.localPosition = headBase + curTorsoOff * 1.05f;
                headPivot.localRotation = Quaternion.Euler(0f, 0f, curHeadRot);
            }
            if (cloakPivot != null)
            {
                cloakPivot.localPosition = cloakBase + curTorsoOff;
                cloakPivot.localRotation = Quaternion.Euler(0f, 0f, curCloakRot);
                float billow = isRunning ? 1.14f + Mathf.Sin(time * 24f) * 0.06f : 1f;
                cloakPivot.localScale = new Vector3(billow, 1f, 1f);
            }
            if (armPivot != null)
            {
                armPivot.localPosition = armBase + curTorsoOff;
                armPivot.localRotation = Quaternion.Euler(0f, 0f, curArmRot);
            }
            swordPivot.localPosition = swordBase + curTorsoOff + curSwordOff;
            swordPivot.localRotation = Quaternion.Euler(0f, 0f, curSwordRot);

            legFrontPivot.localPosition = legFBase + curLegFOff;
            legFrontPivot.localRotation = Quaternion.Euler(0f, 0f, curLegFRot);

            legBackPivot.localPosition = legBBase + curLegBOff;
            legBackPivot.localRotation = Quaternion.Euler(0f, 0f, curLegBRot);

            if (eyeGlintRenderer != null && CurrentState != WardenState.Dispelled)
            {
                eyeCol.a = eyeAlpha;
                eyeGlintRenderer.color = eyeCol;
                eyeGlintRenderer.transform.localScale = new Vector3(eyeScale * 1.4f, eyeScale * 0.72f, 1f);
            }

            if (slashArcRenderer != null)
            {
                float a = Mathf.Clamp01(slashArcAlpha);
                slashArcRenderer.color = new Color(1f, 0.85f, 0.75f, a);
                float sc = Mathf.Lerp(1.15f, 1.62f, 1f - a);
                slashArcRenderer.transform.localScale = new Vector3(sc, sc * 1.08f, 1f);
                slashArcRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-26f, 22f, 1f - a));
            }
        }

        void AnimateFallbackSprite(float dt)
        {
            if (visualRoot == null || spriteRenderer == null) return;
            spriteRenderer.flipX = spriteFacesLeft ? (facing > 0f) : (facing < 0f);
            float baseScale = isHeavyVariant ? 1.22f : 1f;
            float tilt = CurrentState == WardenState.Charging ? -facing * 15f : -facing * 4.5f;
            visualRoot.localScale = Vector3.Lerp(visualRoot.localScale, Vector3.one * baseScale, dt * 12f);
            visualRoot.localRotation = Quaternion.Lerp(visualRoot.localRotation, Quaternion.Euler(0f, 0f, tilt), dt * 12f);
        }

        void UpdateShaderParams(float flash, float stagger, float charge, float dispel)
        {
            if (mpb == null) return;
            if (rigRenderers != null && rigRenderers.Length > 0)
            {
                for (int i = 0; i < rigRenderers.Length; i++)
                {
                    var r = rigRenderers[i];
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat(PropHitFlash, flash);
                    mpb.SetFloat(PropStagger, stagger);
                    mpb.SetFloat(PropCharge, charge);
                    mpb.SetFloat(PropDispel, dispel);
                    r.SetPropertyBlock(mpb);
                }
            }
            else if (spriteRenderer != null)
            {
                spriteRenderer.GetPropertyBlock(mpb);
                mpb.SetFloat(PropHitFlash, flash);
                mpb.SetFloat(PropStagger, stagger);
                mpb.SetFloat(PropCharge, charge);
                mpb.SetFloat(PropDispel, dispel);
                spriteRenderer.SetPropertyBlock(mpb);
            }
        }
    }
}

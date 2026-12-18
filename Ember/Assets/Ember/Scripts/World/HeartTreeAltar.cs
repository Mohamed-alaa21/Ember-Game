using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;
using Ember.UI;

namespace Ember.World
{
    // The altar at the top of Zone 4. Locked until the boss is dead.
    // Hold E under the glowing leaf -> the whole world gets its color back, all the music
    // layers play, the last quote shows and the game ends.
    public class HeartTreeAltar : MonoBehaviour
    {
        [Header("Interaction")]
        public float interactRadius = 2.45f;
        public float holdDuration = 1.5f;
        public StoryLine endingNarration;

        [Header("Visuals")]
        public SpriteRenderer altarRenderer;
        public SpriteRenderer goldenLeafRenderer;
        public Light2D altarLight;
        public Light2D leafLight;
        public ParticleSystem goldenBurstParticles;
        public ParticleSystem ambientSpores;
        public DiegeticProgressRing progressRing;

        public bool IsUnlocked { get; private set; }
        public bool IsCompleted { get; private set; }

        PlayerController2D player;
        Flame playerFlame;
        FlameVisuals playerVisuals;
        float holdProgress;
        bool wasChanneling;
        Vector3 leafBaseLocalPos;

        void Start()
        {
            player = FindFirstObjectByType<PlayerController2D>();
            if (player != null)
            {
                playerFlame = player.GetComponent<Flame>();
                playerVisuals = player.GetComponent<FlameVisuals>();
            }
            if (goldenLeafRenderer != null)
                leafBaseLocalPos = goldenLeafRenderer.transform.localPosition;
            if (progressRing != null)
                progressRing.SetState(false, 0f, "", true);
            RefreshVisualState();
        }

        public void SetUnlocked(bool unlocked)
        {
            IsUnlocked = unlocked;
            RefreshVisualState();
            if (unlocked && goldenBurstParticles != null)
                goldenBurstParticles.Emit(24);
        }

        void RefreshVisualState()
        {
            if (altarLight != null)
            {
                altarLight.intensity = IsUnlocked ? 2.1f : 0.45f;
                altarLight.color = IsUnlocked
                    ? new Color(1f, 0.86f, 0.42f, 1f)
                    : new Color(0.55f, 0.62f, 0.78f, 1f);
                altarLight.pointLightOuterRadius = IsUnlocked ? 7.2f : 3.2f;
            }
            if (leafLight != null)
            {
                leafLight.intensity = IsUnlocked ? 1.85f : 0.85f;
                leafLight.color = new Color(0.95f, 0.96f, 0.46f, 1f);
            }
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;
            float dt = Time.deltaTime;
            float t = Time.time;

            // leaf sways a little
            if (goldenLeafRenderer != null)
            {
                float lift = IsCompleted ? 0.55f : (IsUnlocked ? 0.18f : 0f);
                goldenLeafRenderer.transform.localPosition = leafBaseLocalPos + new Vector3(Mathf.Sin(t * 1.4f) * 0.14f, Mathf.Sin(t * 2.2f) * 0.12f + lift, 0f);
                goldenLeafRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.8f) * 10f);
                float sc = IsCompleted ? 1.45f : (IsUnlocked ? 1.12f + Mathf.Sin(t * 3.6f) * 0.06f : 0.95f);
                goldenLeafRenderer.transform.localScale = Vector3.one * sc;
            }

            if (altarLight != null && IsUnlocked && !IsCompleted)
                altarLight.intensity = 2.0f + Mathf.Sin(t * 3.0f) * 0.28f + holdProgress * 2.2f;

            if (IsCompleted) return;

            if (player == null)
            {
                player = FindFirstObjectByType<PlayerController2D>();
                if (player != null)
                {
                    playerFlame = player.GetComponent<Flame>();
                    playerVisuals = player.GetComponent<FlameVisuals>();
                }
                return;
            }

            if (player.ControlsLocked)
            {
                StopChanneling(dt);
                return;
            }

            float dist = Vector2.Distance(player.transform.position, transform.position + Vector3.up * 0.9f);
            bool inRange = dist <= interactRadius;

            if (!inRange)
            {
                StopChanneling(dt);
                if (progressRing != null) progressRing.SetState(false, 0f, "", true);
                return;
            }

            if (!IsUnlocked)
            {
                StopChanneling(dt);
                if (progressRing != null)
                    progressRing.SetState(true, 0f, "Defeat the Hollow Sovereign", false);
                return;
            }

            if (EmberInput.InteractHeld)
            {
                holdProgress = Mathf.Min(1f, holdProgress + dt / Mathf.Max(0.2f, holdDuration));
                if (playerVisuals != null) { playerVisuals.SetSparkChanneling(true, holdProgress); wasChanneling = true; }
                if (goldenBurstParticles != null && Random.value < dt * 20f)
                    goldenBurstParticles.Emit(2);
                if (holdProgress >= 1f)
                    StartCoroutine(EndingSequenceRoutine());
            }
            else
            {
                StopChanneling(dt);
            }

            if (progressRing != null && !IsCompleted)
                progressRing.SetState(true, holdProgress, "Hold [E]  Give Your Last Light", true);
        }

        void StopChanneling(float dt)
        {
            holdProgress = Mathf.Max(0f, holdProgress - dt * 2.8f);
            if (wasChanneling && playerVisuals != null)
            {
                playerVisuals.SetSparkChanneling(false, 0f);
                wasChanneling = false;
            }
        }

        IEnumerator EndingSequenceRoutine()
        {
            IsCompleted = true;
            if (wasChanneling && playerVisuals != null)
            {
                playerVisuals.SetSparkChanneling(false, 0f);
                wasChanneling = false;
            }
            if (progressRing != null)
                progressRing.SetState(false, 0f, "", true);

            int carriedFlame = playerFlame != null ? playerFlame.Current : 0;
            if (player != null)
            {
                player.ControlsLocked = true;
                player.StopImmediately();
            }

            AudioManager.Play(SfxId.Spark, 1.0f, 0f);
            AudioManager.Play(SfxId.PortalOpen, 1.0f, 0f);
            CameraFollow2D.Shake(0.28f, 0.7f);

            // give the color back to the whole forest
            if (ColorRestore.Instance != null)
            {
                ColorRestore.Instance.AddRestoreCircle(transform.position + Vector3.up * 1.4f, 60f, 2.8f, subtleShimmer: true);
                ColorRestore.Instance.SetZoneProgress(1f);
                ColorRestore.Instance.RestoreEntireMap(3.0f);
            }

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.UnlockAllMusicLayers();
                AudioManager.Instance.SetBirdsCalmFactor(1f);
            }

            if (goldenBurstParticles != null)
                goldenBurstParticles.Emit(85);
            if (altarLight != null)
            {
                altarLight.intensity = 4.5f;
                altarLight.pointLightOuterRadius = 18f;
            }

            if (endingNarration != null && SubtitleUI.Instance != null)
                SubtitleUI.Instance.ShowLine(endingNarration);

            yield return new WaitForSeconds(3.6f);

            if (ZoneManager.Instance != null)
                ZoneManager.Instance.TriggerHeartTreeEnding(carriedFlame);
        }
    }
}

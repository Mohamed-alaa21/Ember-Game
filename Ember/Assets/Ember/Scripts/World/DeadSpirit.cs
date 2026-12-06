using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Data;
using Ember.Player;
using Ember.UI;

namespace Ember.World
{
    /// <summary>
    /// Dormant forest spirit checkpoint. Holding Interact (E / North) for 1 s within 1 u
    /// at Flame >= 2 spends 2 Flame, awakens it, sets the active checkpoint, restores color in a circle,
    /// adds an adaptive music layer, plays its memory StoryLine, and optionally unlocks Fireball
    /// (SRS FR-OBJ-01..02, FR-FIRE-10, 4.6, 5.1).
    /// </summary>
    public class DeadSpirit : MonoBehaviour
    {
        [Header("Config & Story")]
        public AbilityConfig abilityConfig;
        public StoryLine memoryLine;
        public bool unlocksFireball;
        [Tooltip("Half-width offset so edge-to-center distance checks feel fair for SRS 1 u proximity.")]
        public float playerBodyPadding = 0.48f;

        [Header("Visuals")]
        public SpriteRenderer spriteRenderer;
        public Sprite dormantSprite;
        public Sprite awakenedSprite;
        public Light2D spiritLight;
        public ParticleSystem wakeParticles;
        public DiegeticProgressRing progressRing;

        public bool IsAwakened { get; private set; }
        public float HoldProgress { get; private set; }

        PlayerController2D player;
        Flame playerFlame;
        PlayerAbilities playerAbilities;
        FlameVisuals playerVisuals;
        bool wasChannelingHere;
        Vector3 visualBaseLocalPos;

        int SparkCost => abilityConfig != null ? abilityConfig.sparkCost : 2;
        int MinFlame => abilityConfig != null ? abilityConfig.minFlameForSpark : 2;
        float HoldDuration => abilityConfig != null ? abilityConfig.sparkHoldDuration : 1f;
        float InteractRadius => (abilityConfig != null ? abilityConfig.sparkInteractRadius : 1f) + playerBodyPadding;

        void Start()
        {
            player = FindFirstObjectByType<PlayerController2D>();
            if (player != null)
            {
                playerFlame = player.GetComponent<Flame>();
                playerAbilities = player.GetComponent<PlayerAbilities>();
                playerVisuals = player.GetComponent<FlameVisuals>();
            }
            if (spriteRenderer != null)
            {
                visualBaseLocalPos = spriteRenderer.transform.localPosition;
                if (dormantSprite != null) spriteRenderer.sprite = dormantSprite;
            }
            if (spiritLight != null)
            {
                spiritLight.intensity = 0.22f;
                spiritLight.pointLightOuterRadius = 2.2f;
            }
            if (progressRing != null)
                progressRing.SetState(false, 0f, "", true);
        }

        void Update()
        {
            if (GameFlow.Instance != null && GameFlow.Instance.IsPaused) return;

            float dt = Time.deltaTime;
            if (IsAwakened)
            {
                if (spriteRenderer != null)
                    spriteRenderer.transform.localPosition = visualBaseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * 2.1f) * 0.12f + 0.1f, 0f);
                if (spiritLight != null)
                {
                    spiritLight.intensity = Mathf.Lerp(spiritLight.intensity, 1.45f + Mathf.Sin(Time.time * 3.1f) * 0.14f, dt * 3f);
                    spiritLight.pointLightOuterRadius = Mathf.Lerp(spiritLight.pointLightOuterRadius, 5.2f, dt * 2.2f);
                }
                if (progressRing != null)
                    progressRing.SetState(false, 0f, "", true);
                return;
            }

            // Gentle dim breathing on dormant spirit
            if (spiritLight != null)
                spiritLight.intensity = 0.22f + Mathf.Sin(Time.time * 1.8f) * 0.06f + HoldProgress * 1.1f;

            if (player == null || playerFlame == null || player.ControlsLocked)
            {
                HoldProgress = Mathf.Max(0f, HoldProgress - dt * 2.5f);
                return;
            }

            float dist = Vector2.Distance(player.transform.position, transform.position + Vector3.up * 0.55f);
            bool inRange = dist <= InteractRadius;
            bool canAfford = playerFlame.CanAfford(SparkCost, MinFlame);

            if (inRange)
            {
                if (canAfford && EmberInput.InteractHeld)
                {
                    HoldProgress = Mathf.Min(1f, HoldProgress + dt / Mathf.Max(0.15f, HoldDuration));
                    if (playerVisuals != null) { playerVisuals.SetSparkChanneling(true, HoldProgress); wasChannelingHere = true; }
                    // Subtle vibrating resonance while channeling the Spark
                    if (spriteRenderer != null)
                    {
                        float j = HoldProgress * 0.045f;
                        spriteRenderer.transform.localPosition = visualBaseLocalPos + new Vector3(Mathf.Sin(Time.time * 42f) * j, HoldProgress * 0.08f, 0f);
                    }
                    if (HoldProgress >= 1f)
                        Awaken();
                }
                else
                {
                    HoldProgress = Mathf.Max(0f, HoldProgress - dt * 3f);
                    if (wasChannelingHere && playerVisuals != null) { playerVisuals.SetSparkChanneling(false, 0f); wasChannelingHere = false; }
                    if (spriteRenderer != null) spriteRenderer.transform.localPosition = visualBaseLocalPos;
                }

                if (progressRing != null && !IsAwakened)
                {
                    string label = canAfford ? "Hold [E]  Give Spark (-2)" : "Need 2 Flame";
                    progressRing.SetState(true, HoldProgress, label, canAfford);
                }
            }
            else
            {
                HoldProgress = Mathf.Max(0f, HoldProgress - dt * 3f);
                if (wasChannelingHere && playerVisuals != null) { playerVisuals.SetSparkChanneling(false, 0f); wasChannelingHere = false; }
                if (spriteRenderer != null) spriteRenderer.transform.localPosition = visualBaseLocalPos;
                if (progressRing != null)
                    progressRing.SetState(false, 0f, "", true);
            }
        }

        void Awaken()
        {
            if (IsAwakened || playerFlame == null) return;
            if (!playerFlame.TrySpend(SparkCost, MinFlame)) return;

            IsAwakened = true;
            HoldProgress = 1f;
            if (wasChannelingHere && playerVisuals != null) { playerVisuals.SetSparkChanneling(false, 0f); wasChannelingHere = false; }
            if (progressRing != null)
                progressRing.SetState(false, 0f, "", true);

            if (spriteRenderer != null && awakenedSprite != null)
                spriteRenderer.sprite = awakenedSprite;

            if (spiritLight != null)
                spiritLight.color = new Color(0.45f, 0.96f, 0.88f, 1f);

            if (wakeParticles != null)
                wakeParticles.Emit(32);

            AudioManager.Play(SfxId.Spark, 1f, 0f);
            CameraFollow2D.Shake(0.18f, 0.3f);

            // Set active checkpoint (SRS FR-OBJ-02)
            if (RespawnManager.Instance != null)
                RespawnManager.Instance.SetCheckpoint(transform.position + Vector3.up * 0.65f);

            // SRS FR-FIRE-10: First Dead Spirit in Zone 1 unlocks Fireball!
            if (unlocksFireball && playerAbilities != null && !playerAbilities.fireballUnlocked)
            {
                playerAbilities.fireballUnlocked = true;
                if (SubtitleUI.Instance != null)
                    SubtitleUI.Instance.ShowHint("Fireball unlocked — press F or J (West button) to burn thorns or stagger Wardens. Needs Flame 2+.", 6.5f);
            }

            if (memoryLine != null && SubtitleUI.Instance != null)
                SubtitleUI.Instance.ShowLine(memoryLine);

            if (ZoneManager.Instance != null)
                ZoneManager.Instance.RegisterSpiritAwakened(this);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.35f, 0.95f, 0.85f, 0.5f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.55f, InteractRadius);
        }
    }
}

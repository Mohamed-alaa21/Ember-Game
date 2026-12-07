using System.Collections;
using UnityEngine;
using Ember.Player;
using Ember.UI;
using Ember.World;

namespace Ember.Core
{
    /// <summary>
    /// Handles Flame 0 extinguish sequence, teleport to active Dead Spirit checkpoint with 3 Flame,
    /// and Warden respawn (SRS FR-FLM-04, FR-FIRE-06, 5.1).
    /// </summary>
    public class RespawnManager : MonoBehaviour
    {
        public static RespawnManager Instance { get; private set; }

        public PlayerController2D playerController;
        public Flame playerFlame;
        public FlameVisuals playerVisuals;
        public float extinguishFreezeSeconds = 0.85f;
        public float fadeOutSeconds = 0.45f;
        public float fadeInSeconds = 0.55f;

        Vector3 checkpointPosition;
        int checkpointMinFlame;
        bool isRespawning;

        public Vector3 ActiveCheckpoint => checkpointPosition;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            if (playerController == null) playerController = FindFirstObjectByType<PlayerController2D>();
            if (playerFlame == null && playerController != null) playerFlame = playerController.GetComponent<Flame>();
            if (playerVisuals == null && playerController != null) playerVisuals = playerController.GetComponent<FlameVisuals>();

            if (playerController != null)
                checkpointPosition = playerController.transform.position;

            if (playerFlame != null)
                playerFlame.OnExtinguished += HandleExtinguished;
        }

        void OnDestroy()
        {
            if (playerFlame != null)
                playerFlame.OnExtinguished -= HandleExtinguished;
        }

        public void SetCheckpoint(Vector3 worldPosition, int minRespawnFlame = 0)
        {
            checkpointPosition = worldPosition;
            checkpointMinFlame = Mathf.Max(0, minRespawnFlame);
        }

        void HandleExtinguished()
        {
            if (!isRespawning)
                StartCoroutine(RespawnRoutine());
        }

        IEnumerator RespawnRoutine()
        {
            isRespawning = true;
            if (playerController != null)
            {
                playerController.ControlsLocked = true;
                playerController.StopImmediately();
            }

            AudioManager.Play(SfxId.Extinguish, 1f, 0.02f);
            CameraFollow2D.Shake(0.22f, 0.35f);
            if (playerVisuals != null)
                playerVisuals.PlayExtinguishEffect();

            yield return new WaitForSeconds(extinguishFreezeSeconds);

            if (EmberRuntimeUI.Instance != null)
                yield return EmberRuntimeUI.Instance.FadeTo(1f, fadeOutSeconds);

            // Reset Spirit to last awakened Dead Spirit (or zone start) with 3 Flame (SRS FR-FLM-04)
            if (playerController != null)
            {
                playerController.TeleportTo(checkpointPosition);
                playerController.SetSafePosition(checkpointPosition);
            }
            if (playerFlame != null)
            {
                playerFlame.ResetToRespawnValue();
                if (checkpointMinFlame > playerFlame.Current)
                    playerFlame.SetImmediate(checkpointMinFlame, notify: true);
            }

            if (playerVisuals != null)
                playerVisuals.ResetAfterRespawn();

            // Respawn all Wardens and Zone 2 Hollow enemies, and clear stray Dark Orbs on death reset
            var wardens = FindObjectsByType<WardenAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var w in wardens)
                w.RespawnWarden();

            var hollowEnemies = FindObjectsByType<HollowEnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var he in hollowEnemies)
                if (he.gameObject.activeInHierarchy) he.RespawnEnemy();

            var z3Enemies = FindObjectsByType<Zone3EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var z3 in z3Enemies)
                if (z3.gameObject.activeInHierarchy) z3.RespawnEnemy();

            var bosses = FindObjectsByType<HeartTreeBossAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var b in bosses)
                b.ResetBossForRespawn();

            var activeOrbs = FindObjectsByType<DarkOrb>(FindObjectsSortMode.None);
            foreach (var orb in activeOrbs)
                if (orb != null) Destroy(orb.gameObject);

            if (CameraFollow2D.Instance != null)
                CameraFollow2D.Instance.SnapToTarget();

            if (EmberRuntimeUI.Instance != null)
                yield return EmberRuntimeUI.Instance.FadeTo(0f, fadeInSeconds);

            if (playerController != null)
                playerController.ControlsLocked = false;

            isRespawning = false;
        }
    }
}

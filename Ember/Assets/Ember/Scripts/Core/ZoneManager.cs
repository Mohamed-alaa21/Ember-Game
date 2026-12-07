using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using Ember.Data;
using Ember.Player;
using Ember.UI;
using Ember.World;

namespace Ember.Core
{
    /// <summary>
    /// Tracks Dead Spirits awakened in the active zone, opens the exit portal when all required spirits
    /// are lit, plays the opening intro moment (FR-UI-02), and manages optional randomized spawn budgets
    /// (SRS FR-OBJ-03, FR-OBJ-04, FR-EN-05, 5.1).
    /// </summary>
    public class ZoneManager : MonoBehaviour
    {
        public static ZoneManager Instance { get; private set; }

        [Header("Zone Data (ScriptableObject)")]
        public ZoneConfig config;
        public Tilemap groundTilemap;
        public ExitPortal exitPortal;
        public Light2D globalLight;

        [Header("Intro Moment (SRS FR-UI-02)")]
        public bool playIntroDrop = true;
        public float introDropHeight = 6.5f;
        public float introDropDuration = 1.35f;

        [Header("Prefabs (used when randomized spawn pools are enabled)")]
        public GameObject emberPrefab;
        public GameObject wardenPrefab;

        public int AwakenedSpirits { get; private set; }
        public int RequiredSpirits => config != null ? config.requiredDeadSpirits : 3;
        public bool ExitUnlocked { get; private set; }
        public int EmbersCollected { get; private set; }
        public int WardensFreed { get; private set; }
        public float ElapsedSeconds { get; private set; }

        bool zoneFinished;
        PlayerController2D player;
        Flame playerFlame;
        PlayerAbilities playerAbilities;
        WardenAI[] cachedWardens;
        HollowEnemyAI[] cachedHollowEnemies;
        Zone3EnemyAI[] cachedZone3Enemies;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            // Self-bootstrap persistent GameFlow if Play was pressed directly inside a Zone scene
            GameFlow.EnsureExists();

            player = FindFirstObjectByType<PlayerController2D>();
            if (player != null)
            {
                playerFlame = player.GetComponent<Flame>();
                playerAbilities = player.GetComponent<PlayerAbilities>();
            }

            if (config != null)
            {
                ApplyZoneAtmosphere();
                ApplyRandomizedSpawnsIfEnabled();

                if (playerAbilities != null)
                {
                    playerAbilities.dashUnlocked = config.dashUnlockedAtStart;
                    playerAbilities.fireballUnlocked = config.fireballUnlockedAtStart;
                    playerAbilities.lightBurstUnlocked = config.lightBurstUnlockedAtStart;
                }
            }

            // Carry over Flame from previous zone if applicable (SRS 5.3)
            if (playerFlame != null)
            {
                if (GameFlow.Instance != null && GameFlow.Instance.HasCarryOverFlame)
                    playerFlame.SetImmediate(GameFlow.Instance.ConsumeCarryOverFlame());
                else
                    playerFlame.ResetToStartValue();

                if (AudioManager.Instance != null)
                    AudioManager.Instance.BindFlame(playerFlame);
            }

            cachedWardens = FindObjectsByType<WardenAI>(FindObjectsSortMode.None);
            cachedHollowEnemies = FindObjectsByType<HollowEnemyAI>(FindObjectsSortMode.None);
            cachedZone3Enemies = FindObjectsByType<Zone3EnemyAI>(FindObjectsSortMode.None);

            if (exitPortal != null)
                exitPortal.UpdateProgress(0, RequiredSpirits, false);

            StartCoroutine(IntroSequence());
        }

        void Update()
        {
            if (!zoneFinished && (GameFlow.Instance == null || !GameFlow.Instance.IsPaused))
                ElapsedSeconds += Time.deltaTime;

            // Quiet distant birdsong when the Spirit nears an active Warden, Hollow, or Zone 3 enemy (SRS 4.6)
            if (AudioManager.Instance != null && player != null && (cachedWardens != null || cachedHollowEnemies != null || cachedZone3Enemies != null))
            {
                float nearest = 999f;
                Vector2 pp = player.transform.position;
                if (cachedWardens != null)
                {
                    for (int i = 0; i < cachedWardens.Length; i++)
                    {
                        var w = cachedWardens[i];
                        if (w == null || w.CurrentState == WardenState.Dispelled) continue;
                        float d = Vector2.Distance(pp, w.transform.position);
                        if (d < nearest) nearest = d;
                    }
                }
                if (cachedHollowEnemies != null)
                {
                    for (int i = 0; i < cachedHollowEnemies.Length; i++)
                    {
                        var he = cachedHollowEnemies[i];
                        if (he == null || he.CurrentState == HollowEnemyState.Dispelled) continue;
                        float d = Vector2.Distance(pp, he.transform.position);
                        if (d < nearest) nearest = d;
                    }
                }
                if (cachedZone3Enemies != null)
                {
                    for (int i = 0; i < cachedZone3Enemies.Length; i++)
                    {
                        var z3 = cachedZone3Enemies[i];
                        if (z3 == null || z3.CurrentState == Zone3EnemyState.Dispelled) continue;
                        float d = Vector2.Distance(pp, z3.transform.position);
                        if (d < nearest) nearest = d;
                    }
                }
                float calm = Mathf.Clamp01((nearest - 5f) / 10f);
                AudioManager.Instance.SetBirdsCalmFactor(calm * (0.4f + 0.6f * (AwakenedSpirits / (float)Mathf.Max(1, RequiredSpirits))));
            }
        }

        void ApplyZoneAtmosphere()
        {
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = config.skyFogColor;
            if (globalLight != null)
            {
                globalLight.color = config.ambientLightColor;
                globalLight.intensity = config.ambientLightIntensity;
            }
            if (config.ValidateBudget(playerFlame != null && playerFlame.config != null ? playerFlame.config.respawnFlame : 3, out string report))
                Debug.Log("[Ember] Budget check: " + report);
            else
                Debug.LogWarning("[Ember] Budget check warning: " + report);
        }

        void ApplyRandomizedSpawnsIfEnabled()
        {
            // Optional FR-OBJ-04: pick random Ember positions from ZoneConfig.emberSpawnPool up to emberBudget
            if (config.randomizeEmberSpawns && config.emberSpawnPool != null && config.emberSpawnPool.Length > 0 && emberPrefab != null)
            {
                var existing = FindObjectsByType<EmberPickup>(FindObjectsSortMode.None);
                foreach (var e in existing) Destroy(e.gameObject);

                var pool = new List<Vector2>(config.emberSpawnPool);
                Shuffle(pool);
                int count = Mathf.Min(config.emberBudget, pool.Count);
                for (int i = 0; i < count; i++)
                    Instantiate(emberPrefab, new Vector3(pool[i].x, pool[i].y, 0f), Quaternion.identity);
            }

            // Optional FR-EN-05: pick random Warden spawns from ZoneConfig.wardenSpawnPool
            if (config.randomizeWardenSpawns && config.wardenSpawnPool != null && config.wardenSpawnPool.Length > 0 && wardenPrefab != null)
            {
                var existing = FindObjectsByType<WardenAI>(FindObjectsSortMode.None);
                foreach (var w in existing) Destroy(w.gameObject);

                var pool = new List<WardenSpawnPoint>(config.wardenSpawnPool);
                Shuffle(pool);
                int count = Mathf.Min(config.activeWardenCount, pool.Count);
                for (int i = 0; i < count; i++)
                {
                    var sp = pool[i];
                    var go = Instantiate(wardenPrefab, new Vector3(sp.position.x, sp.position.y, 0f), Quaternion.identity);
                    var ai = go.GetComponent<WardenAI>();
                    if (ai != null)
                    {
                        ai.minX = sp.minX;
                        ai.maxX = sp.maxX;
                        ai.isHeavyVariant = sp.isHeavy;
                    }
                }
            }
        }

        static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>SRS FR-UI-02: the flame falls onto the grey forest floor and the Spirit wakes.</summary>
        IEnumerator IntroSequence()
        {
            if (EmberRuntimeUI.Instance != null)
            {
                EmberRuntimeUI.Instance.SetFadeImmediate(1f);
                EmberRuntimeUI.Instance.ShowGameplayHUD(playerFlame, playerAbilities);
            }

            Vector3 landingPos = player != null ? player.transform.position : Vector3.zero;
            FlameVisuals visuals = player != null ? player.GetComponent<FlameVisuals>() : null;

            if (playIntroDrop && player != null)
            {
                player.ControlsLocked = true;
                player.SetPhysicsSimulated(false);
                Vector3 skyPos = landingPos + Vector3.up * introDropHeight;
                player.transform.position = skyPos;
                if (CameraFollow2D.Instance != null)
                    CameraFollow2D.Instance.SnapToTarget();

                if (EmberRuntimeUI.Instance != null)
                    StartCoroutine(EmberRuntimeUI.Instance.FadeTo(0f, 0.75f));

                float t = 0f;
                while (t < introDropDuration)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / introDropDuration);
                    // Gentle accelerating descent with soft floating drift
                    float yEase = u * u * (3f - 2f * u);
                    float driftX = Mathf.Sin(u * Mathf.PI * 2.5f) * (1f - u) * 0.45f;
                    player.transform.position = Vector3.Lerp(skyPos, landingPos, yEase) + new Vector3(driftX, 0f, 0f);
                    yield return null;
                }

                player.transform.position = landingPos;
                player.SetPhysicsSimulated(true);
                player.SetSafePosition(landingPos);
                AudioManager.Play(SfxId.Spark, 0.7f, 0.02f);
                CameraFollow2D.Shake(0.12f, 0.22f);
                if (visuals != null) visuals.PulseWakeBurst();

                // Small temporary warmth ripple on the grey forest floor
                if (ColorRestore.Instance != null)
                    ColorRestore.Instance.AddRestoreCircle(landingPos, 3.8f, 1.4f, subtleShimmer: false);

                yield return new WaitForSeconds(0.32f);
                player.ControlsLocked = false;
            }
            else if (EmberRuntimeUI.Instance != null)
            {
                yield return EmberRuntimeUI.Instance.FadeTo(0f, 0.6f);
            }

            // Show subtle atmospheric zone title card & play Heart Tree narration WITHOUT blocking input (FR-AUD-04)
            if (config != null)
            {
                if (EmberRuntimeUI.Instance != null)
                    EmberRuntimeUI.Instance.ShowZoneBanner(config.zoneTitle, config.zoneSubtitle);

                if (config.openingNarration != null && SubtitleUI.Instance != null)
                    SubtitleUI.Instance.ShowLine(config.openingNarration);
            }
        }

        public void RegisterEmberCollected()
        {
            EmbersCollected++;
        }

        public void RegisterWardenFreed()
        {
            WardensFreed++;
        }

        public void RegisterSpiritAwakened(DeadSpirit spirit)
        {
            AwakenedSpirits++;
            float progress = Mathf.Clamp01(AwakenedSpirits / (float)Mathf.Max(1, RequiredSpirits));

            if (ColorRestore.Instance != null)
            {
                float radius = config != null ? config.spiritRestoreRadius : 22f;
                ColorRestore.Instance.AddRestoreCircle(spirit.transform.position, radius, 2.8f, subtleShimmer: false);
                ColorRestore.Instance.SetZoneProgress(progress);
            }

            if (globalLight != null && config != null)
            {
                // Slightly warm and brighten the grieving forest as color returns
                globalLight.intensity = Mathf.Lerp(config.ambientLightIntensity, config.ambientLightIntensity + 0.14f, progress);
                globalLight.color = Color.Lerp(config.ambientLightColor, new Color(0.84f, 0.88f, 0.96f, 1f), progress);
            }

            if (AudioManager.Instance != null)
                AudioManager.Instance.AddMusicLayer();

            if (!ExitUnlocked && AwakenedSpirits >= RequiredSpirits)
            {
                ExitUnlocked = true;
                AudioManager.Play(SfxId.PortalOpen, 1f, 0f);
                CameraFollow2D.Shake(0.18f, 0.4f);
                if (exitPortal != null)
                    exitPortal.UpdateProgress(AwakenedSpirits, RequiredSpirits, true);

                StartCoroutine(DelayedExitNarration());
            }
            else if (exitPortal != null)
            {
                exitPortal.UpdateProgress(AwakenedSpirits, RequiredSpirits, false);
            }
        }

        IEnumerator DelayedExitNarration()
        {
            yield return new WaitForSeconds(4.6f);
            if (config != null && config.exitNarration != null && SubtitleUI.Instance != null)
                SubtitleUI.Instance.ShowLine(config.exitNarration);
        }

        public void OnPlayerEnteredExitPortal()
        {
            if (!ExitUnlocked || zoneFinished) return;
            zoneFinished = true;
            StartCoroutine(ExitZoneRoutine());
        }

        public void TriggerHeartTreeEnding(int remainingFlameOverride = -1)
        {
            if (zoneFinished) return;
            zoneFinished = true;
            int rem = remainingFlameOverride >= 0 ? remainingFlameOverride : (playerFlame != null ? playerFlame.Current : 0);
            if (GameFlow.Instance != null)
            {
                GameFlow.Instance.CompleteZone(
                    config,
                    rem,
                    AwakenedSpirits,
                    EmbersCollected,
                    WardensFreed,
                    ElapsedSeconds);
            }
        }

        IEnumerator ExitZoneRoutine()
        {
            if (player != null)
            {
                player.ControlsLocked = true;
                player.StopImmediately();
            }

            AudioManager.Play(SfxId.PortalOpen, 0.9f, 0.05f);
            if (ColorRestore.Instance != null)
                ColorRestore.Instance.RestoreEntireMap(2.4f);

            yield return new WaitForSeconds(1.2f);

            int remainingFlame = playerFlame != null ? playerFlame.Current : 0;
            if (GameFlow.Instance != null)
            {
                GameFlow.Instance.CompleteZone(
                    config,
                    remainingFlame,
                    AwakenedSpirits,
                    EmbersCollected,
                    WardensFreed,
                    ElapsedSeconds);
            }
        }
    }
}

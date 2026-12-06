using System;
using UnityEngine;

namespace Ember.Data
{
    [Serializable]
    public struct WardenSpawnPoint
    {
        public Vector2 position;
        public float minX;
        public float maxX;
        public bool isHeavy;
    }

    /// <summary>
    /// Per-zone rules, Flame budget check, story lines, and optional randomized spawn sets
    /// (SRS 4.1, 4.2, 5.2, FR-EN-05, FR-OBJ-04).
    /// </summary>
    [CreateAssetMenu(fileName = "ZoneConfig", menuName = "Ember/Configs/Zone Config")]
    public class ZoneConfig : ScriptableObject
    {
        [Header("Identity")]
        public int zoneNumber = 1;
        public string zoneTitle = "Zone 1: The Gray Edge";
        public string zoneSubtitle = "Outer Forest";
        public string sceneName = "Zone1_GrayEdge";
        public string nextSceneName = "";
        public bool isFinalZone = false;

        [Header("Objectives & Budget (SRS 4.1)")]
        [Min(1)] public int requiredDeadSpirits = 3;
        [Min(0)] public int emberBudget = 10;
        [Min(0)] public int activeWardenCount = 2;
        [Min(0)] public int requiredAbilitySpends = 2; // Zone 1: 1 Dash + 1 Fireball = 2 (plus 3*2=6 Sparks => 8 of 13)

        [Header("Starting Abilities for Zone")]
        public bool dashUnlockedAtStart = true;
        public bool fireballUnlockedAtStart = false;   // Zone 1 unlocks Fireball at Dead Spirit 1 (FR-FIRE-10)
        public bool lightBurstUnlockedAtStart = false; // Zone 2 unlocks Light Burst at entrance (SRS 4.3)

        [Header("Atmosphere & Color Restore")]
        public Color skyFogColor = new Color32(0x16, 0x1B, 0x26, 0xFF);
        public Color ambientLightColor = new Color(0.68f, 0.76f, 0.96f, 1f);
        [Range(0.02f, 1f)] public float ambientLightIntensity = 0.36f;
        public float spiritRestoreRadius = 22f;
        public float musicCrossfadeSeconds = 2f;

        [Header("Story Lines (SRS 4.6)")]
        public StoryLine openingNarration;
        public StoryLine exitNarration;
        public StoryLine[] deadSpiritMemories;

        [Header("Optional Randomized Spawn Pools (SRS FR-OBJ-04, FR-EN-05)")]
        public bool randomizeEmberSpawns = false;
        public Vector2[] emberSpawnPool;
        public bool randomizeWardenSpawns = false;
        public WardenSpawnPoint[] wardenSpawnPool;

        public bool ValidateBudget(int respawnFlame, out string summary)
        {
            int available = respawnFlame + emberBudget;
            int required = requiredDeadSpirits * 2 + requiredAbilitySpends;
            bool ok = required <= available;
            summary = $"{zoneTitle}: required {required} Flame ({requiredDeadSpirits}x2 Sparks + {requiredAbilitySpends} abilities) vs {available} available ({respawnFlame} start + {emberBudget} Embers) -> {(ok ? "PASS" : "FAIL")}";
            return ok;
        }
    }
}

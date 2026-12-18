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

    // Settings for one zone: objectives, flame budget, lighting, story lines and the
    // optional random spawn lists.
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

        [Header("Objectives / Budget")]
        [Min(1)] public int requiredDeadSpirits = 3;
        [Min(0)] public int emberBudget = 10;
        [Min(0)] public int activeWardenCount = 2;
        [Min(0)] public int requiredAbilitySpends = 2; // zone 1: one dash + one fireball

        [Header("Starting Abilities")]
        public bool dashUnlockedAtStart = true;
        public bool fireballUnlockedAtStart = false;   // zone 1 gives it at the first spirit instead
        public bool lightBurstUnlockedAtStart = false; // true from zone 2 on

        [Header("Atmosphere")]
        public Color skyFogColor = new Color32(0x16, 0x1B, 0x26, 0xFF);
        public Color ambientLightColor = new Color(0.68f, 0.76f, 0.96f, 1f);
        [Range(0.02f, 1f)] public float ambientLightIntensity = 0.36f;
        public float spiritRestoreRadius = 22f;
        public float musicCrossfadeSeconds = 2f;

        [Header("Story")]
        public StoryLine openingNarration;
        public StoryLine exitNarration;
        public StoryLine[] deadSpiritMemories;

        [Header("Random Spawns (optional)")]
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

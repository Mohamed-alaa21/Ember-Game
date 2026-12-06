using UnityEngine;

namespace Ember.Core
{
    /// <summary>
    /// Physics and Sorting Layer names mandated by SRS 5.3.
    /// </summary>
    public static class EmberLayers
    {
        // Physics layers (SRS 5.3)
        public const string Player = "Player";
        public const string Ground = "Ground";
        public const string Enemy = "Enemy";
        public const string Projectile = "Projectile";
        public const string Interactable = "Interactable";
        public const string Hazard = "Hazard";

        // Sorting layers, back to front (SRS 5.3)
        public const string SortBgFar = "Background Far";
        public const string SortBgMid = "Background Mid";
        public const string SortBgNear = "Background Near";
        public const string SortGround = "Ground";
        public const string SortInteractables = "Interactables";
        public const string SortCharacters = "Characters";
        public const string SortFX = "FX";
        public const string SortForeground = "Foreground";

        public static readonly string[] AllPhysicsLayers =
        {
            Player, Ground, Enemy, Projectile, Interactable, Hazard
        };

        public static readonly string[] AllSortingLayers =
        {
            SortBgFar, SortBgMid, SortBgNear, SortGround,
            SortInteractables, SortCharacters, SortFX, SortForeground
        };

        public static int SafeLayer(string layerName)
        {
            int idx = LayerMask.NameToLayer(layerName);
            return idx >= 0 ? idx : 0;
        }
    }
}

using System;
using UnityEngine;
using Ember.Data;

namespace Ember.Player
{
    /// <summary>
    /// Single source of truth for the Spirit's Flame resource (integer 0 to 10).
    /// Health, ability ammo, and light radius are all read from this component (SRS 1.2, 3.3, 5.1).
    /// </summary>
    public class Flame : MonoBehaviour
    {
        public FlameConfig config;

        public int Max => config != null ? config.maxFlame : 10;
        public int StartValue => config != null ? config.startFlame : 3;
        public int RespawnValue => config != null ? config.respawnFlame : 3;
        public int Current { get; private set; } = 3;
        public bool IsExtinguished => Current <= 0;
        public float Normalized => Max > 0 ? (float)Current / Max : 0f;

        /// <summary>Params: (oldFlame, newFlame, maxFlame).</summary>
        public event Action<int, int, int> OnFlameChanged;
        public event Action OnExtinguished;

        bool initialized;

        void Awake()
        {
            if (!initialized)
                SetImmediate(StartValue, notify: false);
        }

        public void ResetToStartValue() => SetImmediate(StartValue, notify: true);

        public void ResetToRespawnValue() => SetImmediate(RespawnValue, notify: true);

        public void SetImmediate(int value, bool notify = true)
        {
            initialized = true;
            int old = Current;
            Current = Mathf.Clamp(value, 0, Max);
            if (notify)
                OnFlameChanged?.Invoke(old, Current, Max);
            if (notify && old > 0 && Current == 0)
                OnExtinguished?.Invoke();
        }

        public bool CanAfford(int amount, int minRequired = 1)
        {
            return amount >= 0 && Current >= Mathf.Max(amount, minRequired);
        }

        /// <summary>
        /// Spends n Flame if Current >= max(n, minRequired).
        /// For Fireball pass minRequired = 2 (SRS FR-FIRE-02).
        /// For Give a Spark pass amount = 2, minRequired = 2 (SRS FR-OBJ-01).
        /// For Dash / Light Burst pass amount = 1, minRequired = 1.
        /// </summary>
        public bool TrySpend(int amount, int minRequired = 1)
        {
            if (!CanAfford(amount, minRequired)) return false;
            ApplyDelta(-amount);
            return true;
        }

        /// <summary>Unconditionally subtracts Flame (e.g. Warden contact or falling into a gap).</summary>
        public void ForceSpend(int amount)
        {
            if (amount <= 0 || Current <= 0) return;
            ApplyDelta(-amount);
        }

        /// <summary>
        /// Adds Flame up to Max (10). Returns false if already full so Embers remain in the world (SRS FR-FLM-03).
        /// </summary>
        public bool Add(int amount)
        {
            if (amount <= 0 || Current >= Max) return false;
            ApplyDelta(amount);
            return true;
        }

        void ApplyDelta(int delta)
        {
            int old = Current;
            int next = Mathf.Clamp(old + delta, 0, Max);
            if (next == old) return;
            Current = next;
            OnFlameChanged?.Invoke(old, Current, Max);
            if (old > 0 && Current == 0)
                OnExtinguished?.Invoke();
        }
    }
}

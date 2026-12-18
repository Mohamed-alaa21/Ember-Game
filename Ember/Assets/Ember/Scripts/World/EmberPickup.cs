using UnityEngine;
using UnityEngine.Rendering.Universal;
using Ember.Core;
using Ember.Player;

namespace Ember.World
{
    // Ember pickup, gives +1 Flame. If the player is already at max Flame it isn't consumed. (FR-FLM-03)
    [RequireComponent(typeof(Collider2D))]
    public class EmberPickup : MonoBehaviour
    {
        public int flameValue = 1;
        public Transform visual;
        public Light2D orbLight;
        public ParticleSystem collectBurst;
        [Tooltip("Degrees per second around the Y axis, like a spinning coin")]
        public float spinSpeed = 140f;

        Vector3 basePos;
        float phase;
        bool collected;

        void Awake()
        {
            phase = Random.Range(0f, Mathf.PI * 2f);
            if (visual != null) basePos = visual.localPosition;
        }

        void Update()
        {
            if (collected) return;
            float bob = Mathf.Sin(Time.time * 2.8f + phase) * 0.12f;
            float pulse = 1f + Mathf.Sin(Time.time * 4.5f + phase) * 0.08f;
            if (visual != null)
            {
                visual.localPosition = basePos + new Vector3(0f, bob, 0f);
                visual.localScale = new Vector3(pulse, pulse, 1f);
                visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f);
            }
            if (orbLight != null)
                orbLight.intensity = 0.95f + Mathf.Sin(Time.time * 4.5f + phase) * 0.18f;
        }

        void OnTriggerStay2D(Collider2D other)
        {
            if (collected || !other.CompareTag("Player")) return;
            var flame = other.GetComponentInParent<Flame>();
            if (flame == null) return;

            // Add() returns false when flame is full, so leave the pickup where it is
            if (!flame.Add(flameValue)) return;

            collected = true;
            AudioManager.Play(SfxId.Pickup, 0.85f, 0.08f);
            if (ZoneManager.Instance != null)
                ZoneManager.Instance.RegisterEmberCollected();

            var col = GetComponent<Collider2D>();
            if (col != null) col.enabled = false;
            if (visual != null) visual.gameObject.SetActive(false);
            if (orbLight != null) orbLight.enabled = false;

            if (collectBurst != null)
            {
                collectBurst.Emit(14);
                Destroy(gameObject, 0.7f);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}

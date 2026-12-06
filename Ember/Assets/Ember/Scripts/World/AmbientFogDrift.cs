using UnityEngine;

namespace Ember.World
{
    /// <summary>
    /// Gently drifts translucent atmospheric mist ribbons across the forest floor.
    /// </summary>
    public class AmbientFogDrift : MonoBehaviour
    {
        public float driftSpeed = 0.45f;
        public float wrapMinX = -14f;
        public float wrapMaxX = 148f;
        public float verticalBob = 0.14f;

        float baseY;
        float phase;

        void Awake()
        {
            baseY = transform.position.y;
            phase = Random.Range(0f, 6.28f);
        }

        void Update()
        {
            Vector3 p = transform.position;
            p.x += driftSpeed * Time.deltaTime;
            if (driftSpeed > 0f && p.x > wrapMaxX) p.x = wrapMinX;
            if (driftSpeed < 0f && p.x < wrapMinX) p.x = wrapMaxX;
            p.y = baseY + Mathf.Sin(Time.time * 0.45f + phase) * verticalBob;
            transform.position = p;
        }
    }
}

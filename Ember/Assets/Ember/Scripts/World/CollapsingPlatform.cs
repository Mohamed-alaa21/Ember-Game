using System.Collections;
using UnityEngine;

namespace Ember.World
{
    /// <summary>
    /// Zone 3 collapsing bridge platform (SRS 4.4, 5.1).
    /// Shakes & falls 0.6 s after the Spirit lands on it, then reforms after 3 s.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class CollapsingPlatform : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        public float warnDuration = 0.6f;
        public float respawnDelay = 3f;

        Collider2D col;
        Vector3 homePos;
        bool triggered;

        void Awake()
        {
            col = GetComponent<Collider2D>();
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            homePos = transform.position;
        }

        void OnCollisionEnter2D(Collision2D collision)
        {
            if (triggered || !collision.collider.CompareTag("Player")) return;
            // Only collapse when landed on from above
            if (collision.collider.bounds.min.y >= col.bounds.center.y)
                StartCoroutine(CollapseRoutine());
        }

        IEnumerator CollapseRoutine()
        {
            triggered = true;
            float t = 0f;
            while (t < warnDuration)
            {
                t += Time.deltaTime;
                float shake = 0.055f * (0.4f + 0.6f * (t / warnDuration));
                transform.position = homePos + new Vector3(Mathf.Sin(Time.time * 52f) * shake, 0f, 0f);
                yield return null;
            }

            if (col != null) col.enabled = false;
            float fall = 0f;
            while (fall < 0.45f)
            {
                fall += Time.deltaTime;
                transform.position = homePos + Vector3.down * (fall * fall * 16f);
                if (spriteRenderer != null)
                {
                    Color c = spriteRenderer.color;
                    c.a = 1f - fall / 0.45f;
                    spriteRenderer.color = c;
                }
                yield return null;
            }

            if (spriteRenderer != null) spriteRenderer.enabled = false;
            yield return new WaitForSeconds(respawnDelay);

            transform.position = homePos;
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = true;
                Color c = spriteRenderer.color;
                c.a = 1f;
                spriteRenderer.color = c;
            }
            if (col != null) col.enabled = true;
            triggered = false;
        }
    }
}

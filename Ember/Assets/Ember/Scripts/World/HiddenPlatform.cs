using UnityEngine;

namespace Ember.World
{
    /// <summary>
    /// Zone 2 hidden platform behaviour (SRS FR-LB-03, 4.3, 5.1).
    /// Invisible and non-solid until revealed by Light Burst within 4 u, staying solid for 3 s.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class HiddenPlatform : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        public float hintAlphaWhenHidden = 0.06f;

        Collider2D col;
        float revealTimer;
        Color baseColor = Color.white;

        void Awake()
        {
            col = GetComponent<Collider2D>();
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null) baseColor = spriteRenderer.color;
            SetRevealed(false, 0f);
        }

        public void Reveal(float duration = 3f)
        {
            revealTimer = Mathf.Max(revealTimer, duration);
            SetRevealed(true, 1f);
        }

        void Update()
        {
            if (revealTimer <= 0f) return;
            revealTimer -= Time.deltaTime;
            if (revealTimer <= 0f)
            {
                SetRevealed(false, 0f);
                return;
            }

            // Gentle flicker warning in the final 0.75 s before vanishing
            float alpha = revealTimer < 0.75f
                ? Mathf.Lerp(0.3f, 0.95f, 0.5f + 0.5f * Mathf.Sin(Time.time * 22f))
                : 0.92f;
            SetRevealed(true, alpha);
        }

        void SetRevealed(bool active, float alpha)
        {
            if (col != null) col.enabled = active;
            if (spriteRenderer != null)
            {
                Color c = baseColor;
                c.a = active ? alpha : hintAlphaWhenHidden;
                spriteRenderer.color = c;
            }
        }
    }
}

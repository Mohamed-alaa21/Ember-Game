using UnityEngine;

namespace Ember.World
{
    // Platform that goes back and forth between two points (pointA -> pointB -> pointA ...).
    // The player rides it: PlayerController2D checks if it's standing on one of these
    // and adds Delta to its own position every physics step.
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class MovingPlatform : MonoBehaviour
    {
        [Tooltip("Offset from the start position to the first end point")]
        public Vector2 pointA = new Vector2(-2.5f, 0f);
        [Tooltip("Offset from the start position to the second end point")]
        public Vector2 pointB = new Vector2(2.5f, 0f);
        public float speed = 2.2f;
        [Tooltip("How long it waits at each end")]
        public float waitAtEnds = 0.6f;

        // how far the platform moved in the last FixedUpdate
        public Vector2 Delta { get; private set; }

        Rigidbody2D rb;
        Vector2 startPos;
        bool goingToB = true;
        float waitTimer;

        void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            startPos = rb.position;
        }

        void FixedUpdate()
        {
            Delta = Vector2.zero;

            if (waitTimer > 0f)
            {
                waitTimer -= Time.fixedDeltaTime;
                return;
            }

            Vector2 target = startPos + (goingToB ? pointB : pointA);
            Vector2 next = Vector2.MoveTowards(rb.position, target, speed * Time.fixedDeltaTime);
            Delta = next - rb.position;
            rb.MovePosition(next);

            if ((next - target).sqrMagnitude < 0.0001f)
            {
                goingToB = !goingToB;
                waitTimer = waitAtEnds;
            }
        }

        void OnDrawGizmosSelected()
        {
            Vector2 origin = Application.isPlaying ? startPos : (Vector2)transform.position;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin + pointA, origin + pointB);
            Gizmos.DrawWireSphere(origin + pointA, 0.15f);
            Gizmos.DrawWireSphere(origin + pointB, 0.15f);
        }
    }
}

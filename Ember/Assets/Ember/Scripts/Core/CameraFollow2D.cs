using UnityEngine;
using Ember.Player;

namespace Ember.Core
{
    /// <summary>
    /// Smooth 2D orthographic follow camera with facing look-ahead, level bounds clamping,
    /// and subtle screen shake for tactile impact feedback (SRS 5.1).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFollow2D : MonoBehaviour
    {
        public static CameraFollow2D Instance { get; private set; }

        public Transform target;
        public Rect bounds = new Rect(0f, 0f, 132f, 22f);
        public bool useBounds = true;

        [Header("Follow & Look-Ahead")]
        public float cameraZ = -24f;
        public Vector2 offset = new Vector2(0f, 1.35f);
        public float lookAheadDistance = 2.2f;
        public float lookAheadSmoothTime = 0.45f;
        public float smoothTimeX = 0.16f;
        public float smoothTimeY = 0.22f;

        Camera cam;
        PlayerController2D player;
        float currentLookAhead;
        float lookAheadVel;
        float velX;
        float velY;
        float shakeAmplitude;
        float shakeDuration;
        float shakeTimer;

        void Awake()
        {
            Instance = this;
            cam = GetComponent<Camera>();
        }

        void Start()
        {
            if (target == null)
            {
                var found = FindFirstObjectByType<PlayerController2D>();
                if (found != null) target = found.transform;
            }
            if (target != null)
            {
                player = target.GetComponent<PlayerController2D>();
                SnapToTarget();
            }
        }

        public static void Shake(float amplitude, float duration = 0.16f)
        {
            if (Instance == null) return;
            if (amplitude >= Instance.shakeAmplitude || Instance.shakeTimer <= 0f)
            {
                Instance.shakeAmplitude = amplitude;
                Instance.shakeDuration = Mathf.Max(0.02f, duration);
                Instance.shakeTimer = Instance.shakeDuration;
            }
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Vector3 desired = ComputeDesiredPosition(instant: true);
            transform.position = desired;
            velX = velY = 0f;
        }

        void LateUpdate()
        {
            if (target == null) return;
            Vector3 pos = ComputeDesiredPosition(instant: false);

            if (shakeTimer > 0f)
            {
                shakeTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(shakeTimer / shakeDuration);
                float mag = shakeAmplitude * t * t;
                pos.x += (Mathf.PerlinNoise(Time.time * 42f, 0.3f) - 0.5f) * 2f * mag;
                pos.y += (Mathf.PerlinNoise(1.7f, Time.time * 42f) - 0.5f) * 2f * mag;
            }

            transform.position = pos;
        }

        Vector3 ComputeDesiredPosition(bool instant)
        {
            int facing = player != null ? player.Facing : 1;
            float targetLook = facing * lookAheadDistance;
            currentLookAhead = instant
                ? targetLook
                : Mathf.SmoothDamp(currentLookAhead, targetLook, ref lookAheadVel, lookAheadSmoothTime);

            float tx = target.position.x + offset.x + currentLookAhead;
            float ty = target.position.y + offset.y;

            float x = instant ? tx : Mathf.SmoothDamp(transform.position.x, tx, ref velX, smoothTimeX);
            float y = instant ? ty : Mathf.SmoothDamp(transform.position.y, ty, ref velY, smoothTimeY);

            if (useBounds && cam != null)
            {
                float halfH = cam.orthographicSize;
                float halfW = halfH * cam.aspect;
                if (bounds.width > halfW * 2f)
                    x = Mathf.Clamp(x, bounds.xMin + halfW, bounds.xMax - halfW);
                else
                    x = bounds.center.x;

                if (bounds.height > halfH * 2f)
                    y = Mathf.Clamp(y, bounds.yMin + halfH, bounds.yMax - halfH);
                else
                    y = bounds.center.y;
            }

            return new Vector3(x, y, cameraZ);
        }
    }
}

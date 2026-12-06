using UnityEngine;

namespace Ember.World
{
    /// <summary>
    /// Multi-plane parallax controller for Far, Mid, and Near forest layers (SRS 5.3, 6.3).
    /// factor = 1 locks to camera (horizon sky); factor = 0 locks to world.
    /// </summary>
    public class ParallaxLayer : MonoBehaviour
    {
        [Range(-0.25f, 1f)] public float horizontalFactor = 0.5f;
        [Range(-0.25f, 1f)] public float verticalFactor = 0.25f;

        Transform cam;
        Vector3 startPos;
        Vector3 camStartPos;
        bool initialized;

        void LateUpdate()
        {
            if (cam == null)
            {
                var main = Camera.main;
                if (main == null) return;
                cam = main.transform;
                startPos = transform.position;
                camStartPos = cam.position;
                initialized = true;
            }
            if (!initialized) return;

            Vector3 delta = cam.position - camStartPos;
            transform.position = new Vector3(
                startPos.x + delta.x * horizontalFactor,
                startPos.y + delta.y * verticalFactor,
                startPos.z);
        }
    }
}

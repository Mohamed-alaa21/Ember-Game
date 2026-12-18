using UnityEngine;

namespace Ember.World
{
    // Decoration around the heart tree: a Warden that just stays kneeling (IsKneeling in the animator).
    public class KneelingWardenStatue : MonoBehaviour
    {
        static readonly int AnimIsKneeling = Animator.StringToHash("IsKneeling");
        public Animator unityAnimator;

        void Start()
        {
            if (unityAnimator == null) unityAnimator = GetComponentInChildren<Animator>();
            if (unityAnimator != null && unityAnimator.runtimeAnimatorController != null)
            {
                unityAnimator.SetBool(AnimIsKneeling, true);
                unityAnimator.speed = Random.Range(0.75f, 1.05f);
            }
        }
    }
}

using UnityEngine;

namespace Ember.World
{
    /// <summary>
    /// Holds a decorative Obsidian Warden in its gentle breathing kneeling pose via
    /// Unity's ObsidianWarden.controller Animator (SRS §4.6: kneeling Wardens around the Heart Tree trunk).
    /// </summary>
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

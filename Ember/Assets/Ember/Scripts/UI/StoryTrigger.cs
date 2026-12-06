using UnityEngine;
using Ember.Data;

namespace Ember.UI
{
    /// <summary>
    /// Plays a StoryLine (voiced narration or non-blocking tutorial whisper) when the Spirit enters
    /// the trigger volume (SRS FR-AUD-04, 5.1).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class StoryTrigger : MonoBehaviour
    {
        public StoryLine storyLine;
        [TextArea(2, 3)] public string fallbackHintText;
        public float fallbackDuration = 5.5f;
        public bool oneShot = true;

        bool triggered;

        void OnTriggerEnter2D(Collider2D other)
        {
            if (triggered && oneShot) return;
            if (!other.CompareTag("Player")) return;
            triggered = true;

            if (SubtitleUI.Instance == null) return;
            if (storyLine != null)
                SubtitleUI.Instance.ShowLine(storyLine);
            else if (!string.IsNullOrEmpty(fallbackHintText))
                SubtitleUI.Instance.ShowHint(fallbackHintText, fallbackDuration);
        }
    }
}

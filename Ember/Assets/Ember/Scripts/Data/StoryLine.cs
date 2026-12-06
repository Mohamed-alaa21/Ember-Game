using UnityEngine;

namespace Ember.Data
{
    /// <summary>
    /// A single Heart Tree narration, Dead Spirit memory, or non-blocking hint line (SRS 4.6, 5.1).
    /// </summary>
    [CreateAssetMenu(fileName = "StoryLine", menuName = "Ember/Story Line")]
    public class StoryLine : ScriptableObject
    {
        public string speaker = "Heart Tree";
        [TextArea(2, 4)] public string text;
        public AudioClip voiceClip;
        [Tooltip("Seconds to display the subtitle (SRS 4.6: 5-8 s for zone narration, 4-6 s for memories).")]
        public float duration = 5.5f;
        public bool isHint;
    }
}

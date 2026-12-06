using System.Collections;
using UnityEngine;
using Ember.Core;
using Ember.Data;

namespace Ember.UI
{
    /// <summary>
    /// Displays voiced Heart Tree / Dead Spirit subtitles at the bottom of the screen and subtle
    /// tutorial hint whispers without ever blocking player input. Respects the Subtitles toggle
    /// (SRS FR-AUD-04, FR-AUD-06, 5.1).
    /// </summary>
    public class SubtitleUI : MonoBehaviour
    {
        public static SubtitleUI Instance { get; private set; }

        const string PrefSubtitles = "Ember_Subtitles_Enabled";

        public bool SubtitlesEnabled { get; private set; } = true;

        Coroutine lineRoutine;
        Coroutine hintRoutine;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            SubtitlesEnabled = PlayerPrefs.GetInt(PrefSubtitles, 1) != 0;
        }

        public void SetSubtitlesEnabled(bool enabled)
        {
            SubtitlesEnabled = enabled;
            PlayerPrefs.SetInt(PrefSubtitles, enabled ? 1 : 0);
            if (!enabled && EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.SetSubtitleAlpha(0f);
        }

        public void ShowLine(StoryLine line)
        {
            if (line == null) return;
            if (line.isHint)
            {
                ShowHint(line.text, line.duration);
                return;
            }

            if (line.voiceClip != null)
                AudioManager.PlayVoice(line.voiceClip);

            if (lineRoutine != null) StopCoroutine(lineRoutine);
            lineRoutine = StartCoroutine(DisplaySubtitleRoutine(line.speaker, line.text, Mathf.Max(2.5f, line.duration)));
        }

        public void ShowHint(string text, float duration = 5.5f)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (hintRoutine != null) StopCoroutine(hintRoutine);
            hintRoutine = StartCoroutine(DisplayHintRoutine(text, Mathf.Max(2f, duration)));
        }

        IEnumerator DisplaySubtitleRoutine(string speaker, string text, float duration)
        {
            var ui = EmberRuntimeUI.Instance;
            if (ui == null) yield break;

            ui.SetSubtitleContent(speaker, text);
            float fade = 0.45f;
            float t = 0f;
            while (t < fade)
            {
                t += Time.deltaTime;
                ui.SetSubtitleAlpha(SubtitlesEnabled ? Mathf.Clamp01(t / fade) : 0f);
                yield return null;
            }

            float hold = Mathf.Max(0.5f, duration - fade * 2f);
            float h = 0f;
            while (h < hold)
            {
                h += Time.deltaTime;
                ui.SetSubtitleAlpha(SubtitlesEnabled ? 1f : 0f);
                yield return null;
            }

            float o = 0f;
            while (o < fade)
            {
                o += Time.deltaTime;
                ui.SetSubtitleAlpha(SubtitlesEnabled ? 1f - Mathf.Clamp01(o / fade) : 0f);
                yield return null;
            }
            ui.SetSubtitleAlpha(0f);
            lineRoutine = null;
        }

        IEnumerator DisplayHintRoutine(string text, float duration)
        {
            var ui = EmberRuntimeUI.Instance;
            if (ui == null) yield break;

            ui.SetHintContent(text);
            float fade = 0.35f;
            float t = 0f;
            while (t < fade)
            {
                t += Time.deltaTime;
                ui.SetHintAlpha(Mathf.Clamp01(t / fade));
                yield return null;
            }
            yield return new WaitForSeconds(Mathf.Max(0.5f, duration - fade * 2f));
            float o = 0f;
            while (o < fade)
            {
                o += Time.deltaTime;
                ui.SetHintAlpha(1f - Mathf.Clamp01(o / fade));
                yield return null;
            }
            ui.SetHintAlpha(0f);
            hintRoutine = null;
        }
    }
}

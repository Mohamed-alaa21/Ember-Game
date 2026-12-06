using UnityEngine;
using UnityEngine.UI;
using Ember.Core;

namespace Ember.UI
{
    /// <summary>
    /// Minimal diegetic world-space radial progress ring shown directly above a dormant Dead Spirit
    /// only when the Spirit stands within 1 u (SRS FR-OBJ-01, 2.4).
    /// </summary>
    public class DiegeticProgressRing : MonoBehaviour
    {
        Canvas canvas;
        CanvasGroup group;
        Image fillBar;
        Text promptLabel;
        float targetAlpha;

        void Awake()
        {
            BuildWorldPrompt();
        }

        void BuildWorldPrompt()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingLayerName = EmberLayers.SortForeground;
            canvas.sortingOrder = 50;

            var rt = GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(260f, 56f);
            rt.localScale = Vector3.one * 0.0115f;

            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            // Soft dark pill backing
            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.78f);

            // Text prompt
            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = new Vector2(0f, 0.30f);
            txtRt.anchorMax = new Vector2(1f, 0.96f);
            txtRt.offsetMin = new Vector2(8f, 0f);
            txtRt.offsetMax = new Vector2(-8f, 0f);
            promptLabel = txtGo.GetComponent<Text>();
            promptLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            promptLabel.fontSize = 18;
            promptLabel.alignment = TextAnchor.MiddleCenter;
            promptLabel.color = new Color(0.95f, 0.93f, 0.86f, 1f);

            // Thin glowing hold-progress bar
            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(transform, false);
            var trRt = trackGo.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0.08f, 0.12f);
            trRt.anchorMax = new Vector2(0.92f, 0.24f);
            trRt.offsetMin = Vector2.zero;
            trRt.offsetMax = Vector2.zero;
            trackGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.16f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            var fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = new Vector2(0f, 1f);
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            fillBar = fillGo.GetComponent<Image>();
            fillBar.color = new Color(0.45f, 0.98f, 0.88f, 1f);
        }

        public void SetState(bool visible, float progress, string text, bool canAfford)
        {
            targetAlpha = visible ? 1f : 0f;
            if (visible)
            {
                if (promptLabel != null)
                {
                    promptLabel.text = text;
                    promptLabel.color = canAfford
                        ? new Color(0.98f, 0.92f, 0.78f, 1f)
                        : new Color(0.95f, 0.48f, 0.40f, 1f);
                }
                if (fillBar != null)
                {
                    var rt = fillBar.rectTransform;
                    rt.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
                    fillBar.color = canAfford
                        ? Color.Lerp(new Color(1f, 0.74f, 0.30f, 1f), new Color(0.42f, 0.98f, 0.88f, 1f), progress)
                        : new Color(0.8f, 0.3f, 0.25f, 0.6f);
                }
            }
        }

        void Update()
        {
            if (group != null)
                group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, Time.deltaTime * 6f);
        }
    }
}

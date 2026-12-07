using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using Ember.Core;
using Ember.Player;

namespace Ember.UI
{
    /// <summary>
    /// Programmatic 1920x1080 responsive uGUI overlay for Title Screen, Pause Menu, Settings
    /// (Music / SFX / Voice sliders + Subtitles toggle), Credits/Licenses, Zone Banner,
    /// Cinematic Subtitles, Non-blocking Hints, F1 Debug Flame Counter, Fade Curtain, and End Screen
    /// (SRS 2.4, FR-FLM-06, FR-UI-01, FR-AUD-04, FR-AUD-06).
    /// </summary>
    public class EmberRuntimeUI : MonoBehaviour
    {
        public static EmberRuntimeUI Instance { get; private set; }

        static readonly Color ColInkBg = new Color(0.045f, 0.058f, 0.090f, 0.88f);
        static readonly Color ColCardBg = new Color(0.080f, 0.100f, 0.145f, 0.92f);
        static readonly Color ColAmber = new Color(1.00f, 0.72f, 0.30f, 1f);
        static readonly Color ColCream = new Color(0.96f, 0.94f, 0.88f, 1f);
        static readonly Color ColMuted = new Color(0.66f, 0.71f, 0.79f, 1f);
        static readonly Color ColTeal = new Color(0.45f, 0.95f, 0.86f, 1f);
        static readonly Color ColBtn = new Color(0.14f, 0.17f, 0.23f, 0.92f);
        static readonly Color ColBtnHover = new Color(0.28f, 0.23f, 0.18f, 0.98f);

        Font uiFont;
        Canvas rootCanvas;

        // Panels
        GameObject titlePanel;
        GameObject settingsPanel;
        GameObject creditsPanel;
        GameObject pausePanel;
        GameObject endPanel;
        bool settingsReturnToTitle = true;

        // End screen labels
        Text endTitleText;
        Text endQuoteText;
        Text endStatsText;
        Text endPrimaryBtnText;
        bool endScreenIsFinal;

        // Top-center Boss Health Bar (Zone 4: The Hollow Sovereign)
        GameObject bossBarPanel;
        Image bossBarBorder;
        Image bossBarFill;
        RectTransform bossBarFillRect;
        Text bossNameText;
        Text bossPhaseText;
        Text bossHpCountText;
        bool bossBarWanted;
        float bossBarFlashTimer;
        int bossBarPhase = 1;
        float bossBarDisplayFill = 1f;
        float bossBarTargetFill = 1f;

        // Settings controls (shared)
        Slider musicSlider, sfxSlider, voiceSlider;
        Text musicValTxt, sfxValTxt, voiceValTxt;
        Toggle subtitlesToggle;

        // Gameplay Flame Health Bar HUD (top-left, visible during active play)
        GameObject flameHudPanel;
        Image flameIconOuter;
        Image flameIconCore;
        Image flameBarBorder;
        Image[] flamePips;
        Image[] spiritDots;
        Text flameCountText;
        Text spiritsLabelText;
        Text abilityStatusText;
        int lastDisplayedFlame = -1;
        float hudPulseTimer;
        bool hudPulseWasGain;

        // Gameplay overlays
        CanvasGroup subtitleGroup;
        Text subtitleSpeaker;
        Text subtitleBody;
        CanvasGroup hintGroup;
        Text hintBody;
        CanvasGroup bannerGroup;
        Text bannerTitle;
        Text bannerSub;

        // F1 optional playtest debug Flame counter (SRS FR-FLM-06)
        GameObject debugPanel;
        Text debugText;
        bool debugVisible;
        Flame trackedFlame;
        PlayerAbilities trackedAbilities;

        // Screen fade curtain
        Image fadeImage;
        Coroutine bannerRoutine;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildCanvas();
        }

        void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.transform.SetParent(transform, false);
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        void Update()
        {
            if (EmberInput.DebugTogglePressed)
            {
                debugVisible = !debugVisible;
                if (debugPanel != null) debugPanel.SetActive(debugVisible);
            }

            if (trackedFlame == null) trackedFlame = FindFirstObjectByType<Flame>();
            if (trackedAbilities == null) trackedAbilities = FindFirstObjectByType<PlayerAbilities>();

            bool onMenu = GameFlow.Instance != null && GameFlow.Instance.IsOnTitleOrEnd;
            bool paused = GameFlow.Instance != null && GameFlow.Instance.IsPaused;
            bool showBar = trackedFlame != null && !onMenu && !paused;
            if (flameHudPanel != null && flameHudPanel.activeSelf != showBar)
                flameHudPanel.SetActive(showBar);

            if (showBar)
                UpdateFlameHealthBar();

            bool showBoss = bossBarWanted && !onMenu && !paused;
            if (bossBarPanel != null && bossBarPanel.activeSelf != showBoss)
                bossBarPanel.SetActive(showBoss);
            if (showBoss)
                TickBossHealthBarVisuals();

            if (debugVisible && debugText != null)
            {
                int cur = trackedFlame != null ? trackedFlame.Current : 0;
                int max = trackedFlame != null ? trackedFlame.Max : 10;
                float rad = trackedFlame != null && trackedFlame.config != null ? trackedFlame.config.ComputeTargetRadius(cur) : cur * 0.5f;
                int spirits = ZoneManager.Instance != null ? ZoneManager.Instance.AwakenedSpirits : 0;
                int req = ZoneManager.Instance != null ? ZoneManager.Instance.RequiredSpirits : 3;
                string ab = "";
                if (trackedAbilities != null)
                {
                    ab = $"Dash:{(trackedAbilities.dashUnlocked ? "ON" : "off")}  " +
                         $"Fireball:{(trackedAbilities.fireballUnlocked ? "ON" : "off")}  " +
                         $"Burst:{(trackedAbilities.lightBurstUnlocked ? "ON" : "off")}";
                }
                debugText.text = $"FLAME  {cur} / {max}   (Light {rad:0.0} u)\n" +
                                 $"Spirits  {spirits} / {req}\n" +
                                 $"{ab}\n" +
                                 $"[F1] Hide   [F2] Unlock All";
            }
        }

        void UpdateFlameHealthBar()
        {
            int cur = trackedFlame.Current;
            int max = Mathf.Max(1, trackedFlame.Max);
            float dt = Time.unscaledDeltaTime;

            if (lastDisplayedFlame >= 0 && cur != lastDisplayedFlame)
            {
                hudPulseTimer = 0.4f;
                hudPulseWasGain = cur > lastDisplayedFlame;
            }
            lastDisplayedFlame = cur;
            if (hudPulseTimer > 0f) hudPulseTimer = Mathf.Max(0f, hudPulseTimer - dt);

            bool low = cur > 0 && cur <= 2;
            float lowBeat = low ? (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8.5f)) : 0f;
            float idleFlick = 0.92f + 0.08f * Mathf.Sin(Time.unscaledTime * 5.2f);
            float pulse = hudPulseTimer / 0.4f;

            if (flameCountText != null)
            {
                flameCountText.text = $"{cur} / {max}";
                flameCountText.color = cur == 0
                    ? new Color(0.55f, 0.58f, 0.65f, 1f)
                    : (low ? Color.Lerp(new Color(1f, 0.36f, 0.18f, 1f), new Color(1f, 0.85f, 0.65f, 1f), lowBeat) : ColAmber);
            }

            if (flameIconOuter != null && flameIconCore != null)
            {
                float iconScale = (cur == 0 ? 0.55f : Mathf.Lerp(0.76f, 1.08f, (float)cur / max) * idleFlick)
                                  + lowBeat * 0.14f + pulse * (hudPulseWasGain ? 0.22f : -0.14f);
                flameIconOuter.rectTransform.localScale = Vector3.one * iconScale;
                flameIconOuter.color = cur == 0
                    ? new Color(0.32f, 0.35f, 0.42f, 0.7f)
                    : (low ? new Color(1f, 0.28f, 0.10f, 1f) : new Color(1f, 0.52f, 0.12f, 1f));
                flameIconCore.color = cur == 0
                    ? new Color(0.45f, 0.48f, 0.54f, 0.5f)
                    : new Color(1f, 0.96f, 0.72f, 1f);
            }

            if (flameBarBorder != null)
            {
                Color baseBorder = low
                    ? Color.Lerp(new Color(0.85f, 0.25f, 0.14f, 0.75f), new Color(1f, 0.55f, 0.28f, 0.95f), lowBeat)
                    : new Color(1f, 0.72f, 0.30f, 0.42f);
                if (pulse > 0f)
                {
                    Color flashCol = hudPulseWasGain ? new Color(1f, 0.92f, 0.55f, 1f) : new Color(1f, 0.28f, 0.18f, 1f);
                    baseBorder = Color.Lerp(baseBorder, flashCol, pulse);
                }
                flameBarBorder.color = baseBorder;
            }

            if (flamePips != null)
            {
                for (int i = 0; i < flamePips.Length; i++)
                {
                    bool activeSlot = i < max;
                    flamePips[i].gameObject.SetActive(activeSlot);
                    if (!activeSlot) continue;

                    bool filled = i < cur;
                    if (filled)
                    {
                        float t = max > 1 ? (float)i / (max - 1) : 1f;
                        Color c = low
                            ? Color.Lerp(new Color(0.98f, 0.24f, 0.09f, 1f), new Color(1f, 0.62f, 0.22f, 1f), lowBeat)
                            : Color.Lerp(new Color(0.98f, 0.42f, 0.10f, 1f), new Color(1f, 0.92f, 0.52f, 1f), t);
                        if (pulse > 0f && hudPulseWasGain && i == cur - 1)
                            c = Color.Lerp(c, Color.white, pulse * 0.75f);
                        flamePips[i].color = c;
                    }
                    else
                    {
                        flamePips[i].color = new Color(0.16f, 0.19f, 0.25f, 0.85f);
                    }
                }
            }

            int awake = ZoneManager.Instance != null ? ZoneManager.Instance.AwakenedSpirits : 0;
            int req = ZoneManager.Instance != null ? ZoneManager.Instance.RequiredSpirits : 3;
            if (spiritDots != null)
            {
                for (int i = 0; i < spiritDots.Length; i++)
                {
                    spiritDots[i].gameObject.SetActive(i < req);
                    spiritDots[i].color = i < awake
                        ? ColTeal
                        : new Color(0.28f, 0.33f, 0.40f, 0.75f);
                }
            }
            if (spiritsLabelText != null)
                spiritsLabelText.text = $"Spirits {awake}/{req}";

            if (abilityStatusText != null && trackedAbilities != null)
            {
                string dashStr = trackedAbilities.dashUnlocked
                    ? (cur >= 1 ? "<color=#FFD27D>[Shift] Dash</color>" : "<color=#666E7D>[Shift] Dash</color>")
                    : "";
                string fbStr = trackedAbilities.fireballUnlocked
                    ? (cur >= 2 ? "  <color=#FFAE52>[F] Fireball</color>" : "  <color=#885544>[F] Need 2</color>")
                    : "";
                string burstStr = trackedAbilities.lightBurstUnlocked
                    ? (cur >= 1 ? "  <color=#76F2D9>[Q] Burst</color>" : "  <color=#666E7D>[Q] Burst</color>")
                    : "";
                abilityStatusText.text = dashStr + fbStr + burstStr;
            }
        }

        void BuildCanvas()
        {
            var go = new GameObject("Canvas");
            go.transform.SetParent(transform, false);
            rootCanvas = go.AddComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            rootCanvas.sortingOrder = 200;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            go.AddComponent<GraphicRaycaster>();
            Transform root = go.transform;

            BuildGameplayOverlays(root);
            BuildTitlePanel(root);
            BuildPausePanel(root);
            BuildSettingsPanel(root);
            BuildCreditsPanel(root);
            BuildEndPanel(root);

            // Fade curtain strictly on top of everything
            var fadeGo = MakeRect("FadeCurtain", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fadeImage = fadeGo.AddComponent<Image>();
            fadeImage.color = new Color(0.02f, 0.025f, 0.04f, 0f);
            fadeImage.raycastTarget = false;

            HideAllMenus();
        }

        void BuildGameplayOverlays(Transform root)
        {
            // Zone title banner (top center, fades out automatically)
            var ban = MakeRect("ZoneBanner", root, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.78f), new Vector2(820f, 130f), Vector2.zero);
            bannerGroup = ban.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            var banLine = MakeRect("Line", ban.transform, new Vector2(0.25f, 0.44f), new Vector2(0.75f, 0.44f), new Vector2(0f, 2f), Vector2.zero);
            banLine.AddComponent<Image>().color = new Color(1f, 0.78f, 0.40f, 0.55f);
            bannerTitle = MakeText("Title", ban.transform, "", 44, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.46f), new Vector2(1f, 1f));
            bannerTitle.fontStyle = FontStyle.Bold;
            bannerSub = MakeText("Sub", ban.transform, "", 20, ColAmber, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.05f), new Vector2(1f, 0.42f));

            // Cinematic Subtitle bar (bottom center — SRS FR-AUD-04)
            var sub = MakeRect("Subtitles", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(1140f, 118f), new Vector2(0f, 82f));
            sub.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.07f, 0.72f);
            subtitleGroup = sub.AddComponent<CanvasGroup>();
            subtitleGroup.alpha = 0f;
            subtitleGroup.blocksRaycasts = false;
            subtitleSpeaker = MakeText("Speaker", sub.transform, "HEART TREE", 17, ColAmber, TextAnchor.MiddleCenter,
                new Vector2(0.04f, 0.62f), new Vector2(0.96f, 0.94f));
            subtitleSpeaker.fontStyle = FontStyle.Italic;
            subtitleBody = MakeText("Body", sub.transform, "", 26, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.65f));

            // Subtle non-blocking Hint whisper (top center, shifted slightly right of Flame bar if narrow)
            var hint = MakeRect("HintToast", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(820f, 52f), new Vector2(90f, -52f));
            hint.AddComponent<Image>().color = new Color(0.04f, 0.05f, 0.09f, 0.62f);
            hintGroup = hint.AddComponent<CanvasGroup>();
            hintGroup.alpha = 0f;
            hintGroup.blocksRaycasts = false;
            hintBody = MakeText("HintText", hint.transform, "", 20, new Color(0.90f, 0.93f, 0.98f, 0.96f), TextAnchor.MiddleCenter,
                new Vector2(0.03f, 0f), new Vector2(0.97f, 1f));

            // Always-visible sleek Flame / Health Bar HUD (top-left)
            BuildFlameHealthBar(root);

            // Top-center Boss Health Bar (hidden until the Zone 4 Hollow Sovereign awakens)
            BuildBossHealthBar(root);

            // Optional F1 Debug Flame Counter (positioned cleanly beneath the health bar)
            debugPanel = MakeRect("DebugFlameCounter", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360f, 112f), new Vector2(208f, -196f));
            debugPanel.AddComponent<Image>().color = new Color(0.03f, 0.04f, 0.07f, 0.78f);
            debugText = MakeText("DebugText", debugPanel.transform, "", 16, ColAmber, TextAnchor.UpperLeft,
                new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.92f));
            debugPanel.SetActive(false);
        }

        void BuildFlameHealthBar(Transform root)
        {
            flameHudPanel = MakeRect("FlameHealthBar", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(416f, 102f), new Vector2(236f, -76f));
            flameBarBorder = flameHudPanel.AddComponent<Image>();
            flameBarBorder.color = new Color(1f, 0.72f, 0.30f, 0.42f);
            flameBarBorder.raycastTarget = false;

            var inner = MakeRect("InnerBg", flameHudPanel.transform, Vector2.zero, Vector2.one, new Vector2(-4f, -4f), Vector2.zero);
            var innerImg = inner.AddComponent<Image>();
            innerImg.color = new Color(0.045f, 0.058f, 0.090f, 0.84f);
            innerImg.raycastTarget = false;

            // Stylized glowing diamond Flame emblem on the left
            var iconHolder = MakeRect("FlameIcon", inner.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(44f, 44f), new Vector2(38f, 4f));
            flameIconOuter = iconHolder.AddComponent<Image>();
            flameIconOuter.color = new Color(1f, 0.52f, 0.12f, 1f);
            flameIconOuter.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            flameIconOuter.raycastTarget = false;

            var coreGo = MakeRect("Core", iconHolder.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(22f, 22f), Vector2.zero);
            flameIconCore = coreGo.AddComponent<Image>();
            flameIconCore.color = new Color(1f, 0.96f, 0.72f, 1f);
            flameIconCore.raycastTarget = false;

            // Header row: "FLAME" + numeric "3 / 10"
            var title = MakeText("Label", inner.transform, "FLAME", 18, ColCream, TextAnchor.MiddleLeft,
                new Vector2(0.18f, 0.68f), new Vector2(0.62f, 0.95f));
            title.fontStyle = FontStyle.Bold;
            title.raycastTarget = false;

            flameCountText = MakeText("Count", inner.transform, "3 / 10", 20, ColAmber, TextAnchor.MiddleRight,
                new Vector2(0.60f, 0.68f), new Vector2(0.95f, 0.95f));
            flameCountText.fontStyle = FontStyle.Bold;
            flameCountText.raycastTarget = false;

            // 10 segmented ember pips representing exact integer Flame (0..10)
            var pipsRow = MakeRect("PipsRow", inner.transform, new Vector2(0.18f, 0.36f), new Vector2(0.95f, 0.63f), Vector2.zero, Vector2.zero);
            flamePips = new Image[10];
            float gap = 0.015f;
            float pipW = (1f - gap * 9f) / 10f;
            for (int i = 0; i < 10; i++)
            {
                float x0 = i * (pipW + gap);
                var pGo = MakeRect($"Pip_{i + 1}", pipsRow.transform, new Vector2(x0, 0f), new Vector2(x0 + pipW, 1f), Vector2.zero, Vector2.zero);
                var pImg = pGo.AddComponent<Image>();
                pImg.color = new Color(0.16f, 0.19f, 0.25f, 0.85f);
                pImg.raycastTarget = false;
                flamePips[i] = pImg;
            }

            // Bottom row: 3 teal Dead Spirit checkpoint dots + unlocked ability readiness tags
            spiritDots = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var dGo = MakeRect($"SpiritDot_{i + 1}", inner.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(11f, 11f), new Vector2(80f + i * 16f, 18f));
                dGo.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                var dImg = dGo.AddComponent<Image>();
                dImg.color = new Color(0.28f, 0.33f, 0.40f, 0.75f);
                dImg.raycastTarget = false;
                spiritDots[i] = dImg;
            }

            spiritsLabelText = MakeText("SpiritsLbl", inner.transform, "Spirits 0/3", 13, ColMuted, TextAnchor.MiddleLeft,
                new Vector2(0.31f, 0.05f), new Vector2(0.55f, 0.31f));
            spiritsLabelText.raycastTarget = false;

            abilityStatusText = MakeText("AbilitiesLbl", inner.transform, "", 13, ColMuted, TextAnchor.MiddleRight,
                new Vector2(0.52f, 0.05f), new Vector2(0.95f, 0.31f));
            abilityStatusText.supportRichText = true;
            abilityStatusText.raycastTarget = false;

            flameHudPanel.SetActive(false);
        }

        void BuildBossHealthBar(Transform root)
        {
            bossBarPanel = MakeRect("BossHealthBar", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(720f, 88f), new Vector2(120f, -68f));
            bossBarBorder = bossBarPanel.AddComponent<Image>();
            bossBarBorder.color = new Color(0.86f, 0.34f, 0.24f, 0.72f);
            bossBarBorder.raycastTarget = false;

            var inner = MakeRect("Inner", bossBarPanel.transform, Vector2.zero, Vector2.one, new Vector2(-4f, -4f), Vector2.zero);
            var innerImg = inner.AddComponent<Image>();
            innerImg.color = new Color(0.045f, 0.042f, 0.078f, 0.88f);
            innerImg.raycastTarget = false;

            bossNameText = MakeText("BossName", inner.transform, "THE HOLLOW SOVEREIGN", 20, ColCream, TextAnchor.MiddleLeft,
                new Vector2(0.03f, 0.56f), new Vector2(0.68f, 0.94f));
            bossNameText.fontStyle = FontStyle.Bold;
            bossNameText.raycastTarget = false;

            bossHpCountText = MakeText("BossHp", inner.transform, "10 / 10", 17, ColAmber, TextAnchor.MiddleRight,
                new Vector2(0.70f, 0.56f), new Vector2(0.97f, 0.94f));
            bossHpCountText.fontStyle = FontStyle.Bold;
            bossHpCountText.raycastTarget = false;

            // Main health track
            var track = MakeRect("Track", inner.transform, new Vector2(0.03f, 0.28f), new Vector2(0.97f, 0.52f), Vector2.zero, Vector2.zero);
            var trackImg = track.AddComponent<Image>();
            trackImg.color = new Color(0.14f, 0.12f, 0.20f, 0.95f);
            trackImg.raycastTarget = false;

            var fillGo = MakeRect("Fill", track.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            bossBarFillRect = fillGo.GetComponent<RectTransform>();
            bossBarFill = fillGo.AddComponent<Image>();
            bossBarFill.color = new Color(0.76f, 0.22f, 0.42f, 1f);
            bossBarFill.raycastTarget = false;

            // Phase threshold divider notches (30% Phase III, 60% Phase II)
            foreach (float frac in new[] { 0.30f, 0.60f })
            {
                var notch = MakeRect("PhaseNotch", track.transform, new Vector2(frac, 0f), new Vector2(frac, 1f), new Vector2(3f, 4f), Vector2.zero);
                var nImg = notch.AddComponent<Image>();
                nImg.color = new Color(1f, 0.90f, 0.64f, 0.85f);
                nImg.raycastTarget = false;
            }

            bossPhaseText = MakeText("PhaseLbl", inner.transform, "PHASE I  ·  THE COLD VIGIL", 13, ColMuted, TextAnchor.MiddleCenter,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.26f));
            bossPhaseText.raycastTarget = false;

            bossBarPanel.SetActive(false);
        }

        void TickBossHealthBarVisuals()
        {
            float dt = Time.unscaledDeltaTime;
            if (bossBarFlashTimer > 0f) bossBarFlashTimer = Mathf.Max(0f, bossBarFlashTimer - dt);
            bossBarDisplayFill = Mathf.Lerp(bossBarDisplayFill, bossBarTargetFill, 1f - Mathf.Exp(-10f * dt));
            if (bossBarFillRect != null)
                bossBarFillRect.anchorMax = new Vector2(Mathf.Clamp01(bossBarDisplayFill), 1f);

            float fl = bossBarFlashTimer / 0.28f;
            Color phaseCol = bossBarPhase >= 3
                ? new Color(1.00f, 0.56f, 0.14f, 1f)
                : (bossBarPhase == 2 ? new Color(0.90f, 0.20f, 0.44f, 1f) : new Color(0.62f, 0.28f, 0.88f, 1f));
            if (bossBarFill != null)
                bossBarFill.color = Color.Lerp(phaseCol, Color.white, fl * 0.65f);
            if (bossBarBorder != null)
                bossBarBorder.color = Color.Lerp(new Color(phaseCol.r, phaseCol.g, phaseCol.b, 0.72f), ColAmber, fl);
        }

        public void ShowBossHealthBar(string title, string subtitle, int cur, int max, int phase)
        {
            bossBarWanted = true;
            if (bossNameText != null)
                bossNameText.text = string.IsNullOrEmpty(title) ? "THE HOLLOW SOVEREIGN" : title.ToUpperInvariant();
            bossBarDisplayFill = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;
            UpdateBossHealthBar(cur, max, phase, flash: true);
            if (bossBarPanel != null) bossBarPanel.SetActive(true);
        }

        public void UpdateBossHealthBar(int cur, int max, int phase, bool flash = false)
        {
            bossBarPhase = Mathf.Clamp(phase, 1, 3);
            bossBarTargetFill = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;
            if (flash) bossBarFlashTimer = 0.28f;
            if (bossHpCountText != null) bossHpCountText.text = $"{Mathf.Max(0, cur)} / {Mathf.Max(1, max)}";
            if (bossPhaseText != null)
            {
                bossPhaseText.text = bossBarPhase switch
                {
                    1 => "PHASE I  ·  THE COLD VIGIL",
                    2 => "PHASE II  ·  GRIEF UNBOUND",
                    _ => "PHASE III  ·  THE CRACKING GLASS"
                };
                bossPhaseText.color = bossBarPhase >= 3 ? ColAmber : (bossBarPhase == 2 ? new Color(1f, 0.68f, 0.78f, 1f) : ColMuted);
            }
        }

        public void HideBossHealthBar()
        {
            bossBarWanted = false;
            if (bossBarPanel != null) bossBarPanel.SetActive(false);
        }

        void BuildTitlePanel(Transform root)
        {
            titlePanel = MakeRect("TitlePanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            titlePanel.AddComponent<Image>().color = new Color(0.035f, 0.045f, 0.075f, 0.62f);

            // Warm centered glow accent behind logo
            var glow = MakeRect("LogoAccent", titlePanel.transform, new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), new Vector2(360f, 4f), Vector2.zero);
            glow.AddComponent<Image>().color = new Color(1f, 0.68f, 0.24f, 0.75f);

            var title = MakeText("GameTitle", titlePanel.transform, "E M B E R", 112, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.15f, 0.68f), new Vector2(0.85f, 0.88f));
            title.fontStyle = FontStyle.Bold;
            AddShadow(title.gameObject, new Color(1f, 0.48f, 0.10f, 0.45f), new Vector2(0f, -4f));

            var tagline = MakeText("Tagline", titlePanel.transform, "GRAY EDGE  ·  THE HOLLOW  ·  BROKEN BRIDGES  ·  THE HEART TREE", 19, ColAmber, TextAnchor.MiddleCenter,
                new Vector2(0.06f, 0.61f), new Vector2(0.94f, 0.67f));

            var quote = MakeText("Quote", titlePanel.transform, "\"Little spark. You are all the light I have left.\"", 20, ColMuted, TextAnchor.MiddleCenter,
                new Vector2(0.2f, 0.55f), new Vector2(0.8f, 0.61f));
            quote.fontStyle = FontStyle.Italic;

            MakeButton(titlePanel.transform, "PLAY ZONE I  ·  GRAY EDGE", new Vector2(0f, -14f), new Vector2(390f, 46f), () => GameFlow.Instance?.StartNewRun(), highlight: true);
            MakeButton(titlePanel.transform, "PLAY ZONE II  ·  HOLLOW", new Vector2(0f, -66f), new Vector2(390f, 44f), () => GameFlow.Instance?.StartZone2(), highlight: true);
            MakeButton(titlePanel.transform, "PLAY ZONE III  ·  BRIDGES", new Vector2(0f, -116f), new Vector2(390f, 44f), () => GameFlow.Instance?.StartZone3(), highlight: true);
            MakeButton(titlePanel.transform, "PLAY ZONE IV  ·  HEART TREE", new Vector2(0f, -166f), new Vector2(390f, 46f), () => GameFlow.Instance?.StartZone4(), highlight: true);
            MakeButton(titlePanel.transform, "SETTINGS", new Vector2(0f, -224f), new Vector2(390f, 40f), () => OpenSettings(fromTitle: true));
            MakeButton(titlePanel.transform, "CREDITS", new Vector2(0f, -270f), new Vector2(390f, 40f), () =>
            {
                AudioManager.Play(SfxId.UiClick, 0.7f, 0f);
                titlePanel.SetActive(false);
                creditsPanel.SetActive(true);
            });
            MakeButton(titlePanel.transform, "QUIT", new Vector2(0f, -316f), new Vector2(390f, 40f), () => GameFlow.Instance?.QuitGame());

            var footer = MakeText("ControlsHint", titlePanel.transform,
                "A / D  Move   ·   S / C / Ctrl  Crouch   ·   Space / W  Jump   ·   Shift  Dash (-1)   ·   F / J  Fireball (-1)   ·   Q  Burst (-1)   ·   E  Spark (-2)",
                14, ColMuted, TextAnchor.MiddleCenter, new Vector2(0.02f, 0.03f), new Vector2(0.98f, 0.08f));
        }

        void BuildPausePanel(Transform root)
        {
            pausePanel = MakeRect("PausePanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            pausePanel.AddComponent<Image>().color = ColInkBg;

            var card = MakeRect("Card", pausePanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(540f, 580f), Vector2.zero);
            card.AddComponent<Image>().color = ColCardBg;

            var hdr = MakeText("Header", card.transform, "PAUSED", 44, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.1f, 0.80f), new Vector2(0.9f, 0.94f));
            hdr.fontStyle = FontStyle.Bold;

            MakeButton(card.transform, "RESUME", new Vector2(0f, 110f), new Vector2(320f, 54f), () => GameFlow.Instance?.Resume(), highlight: true);
            MakeButton(card.transform, "RESTART ZONE", new Vector2(0f, 44f), new Vector2(320f, 50f), () => GameFlow.Instance?.RestartCurrentZone());
            MakeButton(card.transform, "AUDIO & SUBTITLES", new Vector2(0f, -22f), new Vector2(320f, 50f), () => OpenSettings(fromTitle: false));
            MakeButton(card.transform, "TITLE SCREEN", new Vector2(0f, -88f), new Vector2(320f, 50f), () => GameFlow.Instance?.ReturnToTitle());
            MakeButton(card.transform, "QUIT", new Vector2(0f, -154f), new Vector2(320f, 50f), () => GameFlow.Instance?.QuitGame());

            MakeText("Controls", card.transform,
                "Move: A/D or Arrows  |  Jump: Space/W  |  Dash: Shift\nFireball: F or J (Flame 2+)  |  Burst: Q  |  Spark: Hold E\nPlaytest Debug Counter: F1  |  Unlock All Abilities: F2",
                15, ColMuted, TextAnchor.MiddleCenter, new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.19f));
        }

        void BuildSettingsPanel(Transform root)
        {
            settingsPanel = MakeRect("SettingsPanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            settingsPanel.AddComponent<Image>().color = ColInkBg;

            var card = MakeRect("Card", settingsPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(620f, 520f), Vector2.zero);
            card.AddComponent<Image>().color = ColCardBg;

            var hdr = MakeText("Header", card.transform, "SETTINGS", 40, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.1f, 0.80f), new Vector2(0.9f, 0.94f));
            hdr.fontStyle = FontStyle.Bold;

            (musicSlider, musicValTxt) = MakeSliderRow(card.transform, "Music Volume", 92f, v =>
            {
                AudioManager.Instance?.SetMusicVolume(v);
                if (musicValTxt != null) musicValTxt.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });
            (sfxSlider, sfxValTxt) = MakeSliderRow(card.transform, "Sound Effects", 16f, v =>
            {
                AudioManager.Instance?.SetSfxVolume(v);
                if (sfxValTxt != null) sfxValTxt.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });
            (voiceSlider, voiceValTxt) = MakeSliderRow(card.transform, "Voice Volume", -60f, v =>
            {
                AudioManager.Instance?.SetVoiceVolume(v);
                if (voiceValTxt != null) voiceValTxt.text = $"{Mathf.RoundToInt(v * 100f)}%";
            });

            subtitlesToggle = MakeToggleRow(card.transform, "Show Subtitles", -128f, on =>
            {
                SubtitleUI.Instance?.SetSubtitlesEnabled(on);
            });

            MakeButton(card.transform, "BACK", new Vector2(0f, -202f), new Vector2(240f, 50f), CloseSettings, highlight: true);
        }

        void BuildCreditsPanel(Transform root)
        {
            creditsPanel = MakeRect("CreditsPanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            creditsPanel.AddComponent<Image>().color = ColInkBg;

            var card = MakeRect("Card", creditsPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(720f, 520f), Vector2.zero);
            card.AddComponent<Image>().color = ColCardBg;

            var hdr = MakeText("Header", card.transform, "CREDITS & LICENSES", 36, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.1f, 0.80f), new Vector2(0.9f, 0.94f));
            hdr.fontStyle = FontStyle.Bold;

            MakeText("Body", card.transform,
                "EMBER — Atmospheric 2D Platformer (Fall 2026 Course Build)\n\n" +
                "• The Spirit: Original fire spirit 2D sprite art created for Ember.\n" +
                "  (No third-party game character models are included — SRS NFR-09.)\n\n" +
                "• Dark Forest Environment Sprites: Rendered from dark_forest.glb.\n" +
                "  Verify and insert the original creator's Sketchfab / CC BY credit before submission.\n\n" +
                "• Obsidian Warden Sprite: Rendered from obsidian_warden_shadow_hunter.glb.\n" +
                "  Verify and insert the original creator's Sketchfab / CC BY credit before submission.\n\n" +
                "• Music & SFX: Original procedurally synthesized adaptive stems & cues.",
                19, ColMuted, TextAnchor.MiddleLeft, new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.78f));

            MakeButton(card.transform, "BACK", new Vector2(0f, -198f), new Vector2(240f, 50f), () =>
            {
                AudioManager.Play(SfxId.UiClick, 0.7f, 0f);
                creditsPanel.SetActive(false);
                titlePanel.SetActive(true);
            }, highlight: true);
        }

        void BuildEndPanel(Transform root)
        {
            endPanel = MakeRect("EndPanel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            endPanel.AddComponent<Image>().color = new Color(0.03f, 0.045f, 0.075f, 0.84f);

            var card = MakeRect("Card", endPanel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(680f, 520f), Vector2.zero);
            card.AddComponent<Image>().color = ColCardBg;

            endTitleText = MakeText("Title", card.transform, "ZONE I COMPLETE", 46, ColTeal, TextAnchor.MiddleCenter,
                new Vector2(0.06f, 0.76f), new Vector2(0.94f, 0.92f));
            endTitleText.fontStyle = FontStyle.Bold;

            endQuoteText = MakeText("Quote", card.transform, "", 22, ColCream, TextAnchor.MiddleCenter,
                new Vector2(0.08f, 0.62f), new Vector2(0.92f, 0.75f));
            endQuoteText.fontStyle = FontStyle.Italic;

            endStatsText = MakeText("Stats", card.transform, "", 22, ColAmber, TextAnchor.MiddleCenter,
                new Vector2(0.1f, 0.30f), new Vector2(0.9f, 0.60f));

            var primaryBtn = MakeButton(card.transform, "REPLAY ZONE", new Vector2(-142f, -182f), new Vector2(250f, 54f), () =>
            {
                if (endScreenIsFinal) GameFlow.Instance?.StartNewRun();
                else GameFlow.Instance?.RestartCurrentZone();
            }, highlight: true);
            endPrimaryBtnText = primaryBtn.GetComponentInChildren<Text>();
            MakeButton(card.transform, "TITLE SCREEN", new Vector2(142f, -182f), new Vector2(250f, 54f), () => GameFlow.Instance?.ReturnToTitle());
        }

        void OpenSettings(bool fromTitle)
        {
            AudioManager.Play(SfxId.UiClick, 0.7f, 0f);
            settingsReturnToTitle = fromTitle;
            titlePanel.SetActive(false);
            pausePanel.SetActive(false);
            SyncSettingsValues();
            settingsPanel.SetActive(true);
        }

        void CloseSettings()
        {
            AudioManager.Play(SfxId.UiClick, 0.7f, 0f);
            settingsPanel.SetActive(false);
            if (settingsReturnToTitle) titlePanel.SetActive(true);
            else pausePanel.SetActive(true);
        }

        void SyncSettingsValues()
        {
            float m = AudioManager.Instance != null ? AudioManager.Instance.musicVolume : 0.72f;
            float s = AudioManager.Instance != null ? AudioManager.Instance.sfxVolume : 0.90f;
            float v = AudioManager.Instance != null ? AudioManager.Instance.voiceVolume : 0.95f;
            bool sub = SubtitleUI.Instance == null || SubtitleUI.Instance.SubtitlesEnabled;

            if (musicSlider != null) { musicSlider.SetValueWithoutNotify(m); musicValTxt.text = $"{Mathf.RoundToInt(m * 100f)}%"; }
            if (sfxSlider != null) { sfxSlider.SetValueWithoutNotify(s); sfxValTxt.text = $"{Mathf.RoundToInt(s * 100f)}%"; }
            if (voiceSlider != null) { voiceSlider.SetValueWithoutNotify(v); voiceValTxt.text = $"{Mathf.RoundToInt(v * 100f)}%"; }
            if (subtitlesToggle != null) subtitlesToggle.SetIsOnWithoutNotify(sub);
        }

        // ---- Public API ----

        public void HideAllMenus()
        {
            if (titlePanel != null) titlePanel.SetActive(false);
            if (pausePanel != null) pausePanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (creditsPanel != null) creditsPanel.SetActive(false);
            if (endPanel != null) endPanel.SetActive(false);
        }

        public void ShowTitleScreen()
        {
            HideAllMenus();
            HideBossHealthBar();
            if (flameHudPanel != null) flameHudPanel.SetActive(false);
            SetSubtitleAlpha(0f);
            SetHintAlpha(0f);
            if (bannerGroup != null) bannerGroup.alpha = 0f;
            if (titlePanel != null) titlePanel.SetActive(true);
        }

        public void ShowPauseMenu(bool show)
        {
            HideAllMenus();
            if (pausePanel != null) pausePanel.SetActive(show);
            if (flameHudPanel != null) flameHudPanel.SetActive(!show && trackedFlame != null);
            if (bossBarPanel != null) bossBarPanel.SetActive(!show && bossBarWanted);
        }

        public void ShowGameplayHUD(Flame flame, PlayerAbilities abilities)
        {
            trackedFlame = flame;
            trackedAbilities = abilities;
            lastDisplayedFlame = -1;
            HideBossHealthBar();
            HideAllMenus();
            if (flameHudPanel != null && trackedFlame != null)
            {
                flameHudPanel.SetActive(true);
                UpdateFlameHealthBar();
            }
        }

        public void ShowEndScreen(string heading, string quote, int flameLeft, int spirits, int embers, int wardensFreed, float seconds, bool isFinalEnding = false)
        {
            endScreenIsFinal = isFinalEnding;
            HideAllMenus();
            HideBossHealthBar();
            if (flameHudPanel != null) flameHudPanel.SetActive(false);
            SetSubtitleAlpha(0f);
            SetHintAlpha(0f);
            int mins = Mathf.FloorToInt(seconds / 60f);
            int secs = Mathf.FloorToInt(seconds % 60f);
            if (endTitleText != null)
            {
                endTitleText.text = heading;
                endTitleText.fontSize = isFinalEnding ? 36 : 46;
                endTitleText.color = isFinalEnding ? ColAmber : ColTeal;
            }
            if (endQuoteText != null) endQuoteText.text = quote;
            if (endPrimaryBtnText != null) endPrimaryBtnText.text = isFinalEnding ? "PLAY AGAIN" : "REPLAY ZONE";
            if (endStatsText != null)
            {
                string flameLabel = isFinalEnding ? "Light Returned to Heart Tree" : "Flame Carried Forward";
                endStatsText.text =
                    $"{flameLabel}:   {flameLeft} / 10\n" +
                    $"Dead Spirits Awakened:   {spirits}\n" +
                    $"Embers Gathered:   {embers}\n" +
                    $"Guardians Freed:   {wardensFreed}\n" +
                    $"Time:   {mins:00}:{secs:00}";
            }
            if (endPanel != null) endPanel.SetActive(true);
        }

        public void ShowZoneBanner(string title, string subtitle)
        {
            if (bannerRoutine != null) StopCoroutine(bannerRoutine);
            bannerRoutine = StartCoroutine(BannerRoutine(title, subtitle));
        }

        IEnumerator BannerRoutine(string title, string subtitle)
        {
            if (bannerTitle != null) bannerTitle.text = title.ToUpperInvariant();
            if (bannerSub != null) bannerSub.text = subtitle.ToUpperInvariant();
            float t = 0f;
            while (t < 0.75f)
            {
                t += Time.deltaTime;
                if (bannerGroup != null) bannerGroup.alpha = Mathf.Clamp01(t / 0.75f);
                yield return null;
            }
            yield return new WaitForSeconds(2.4f);
            float o = 0f;
            while (o < 1.1f)
            {
                o += Time.deltaTime;
                if (bannerGroup != null) bannerGroup.alpha = 1f - Mathf.Clamp01(o / 1.1f);
                yield return null;
            }
            if (bannerGroup != null) bannerGroup.alpha = 0f;
        }

        public void SetSubtitleContent(string speaker, string text)
        {
            if (subtitleSpeaker != null) subtitleSpeaker.text = string.IsNullOrEmpty(speaker) ? "" : speaker.ToUpperInvariant();
            if (subtitleBody != null) subtitleBody.text = text;
        }

        public void SetSubtitleAlpha(float a)
        {
            if (subtitleGroup != null) subtitleGroup.alpha = Mathf.Clamp01(a);
        }

        public void SetHintContent(string text)
        {
            if (hintBody != null) hintBody.text = text;
        }

        public void SetHintAlpha(float a)
        {
            if (hintGroup != null) hintGroup.alpha = Mathf.Clamp01(a);
        }

        public void SetFadeImmediate(float alpha)
        {
            if (fadeImage != null)
            {
                Color c = fadeImage.color;
                c.a = Mathf.Clamp01(alpha);
                fadeImage.color = c;
            }
        }

        public IEnumerator FadeTo(float targetAlpha, float duration)
        {
            if (fadeImage == null) yield break;
            float start = fadeImage.color.a;
            float t = 0f;
            duration = Mathf.Max(0.02f, duration);
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                SetFadeImmediate(Mathf.Lerp(start, targetAlpha, Mathf.Clamp01(t / duration)));
                yield return null;
            }
            SetFadeImmediate(targetAlpha);
        }

        // ---- UI Builders ----

        static GameObject MakeRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta, Vector2 anchoredPos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = sizeDelta;
            rt.anchoredPosition = anchoredPos;
            return go;
        }

        Text MakeText(string name, Transform parent, string content, int size, Color color, TextAnchor align, Vector2 aMin, Vector2 aMax)
        {
            var go = MakeRect(name, parent, aMin, aMax, Vector2.zero, Vector2.zero);
            var t = go.AddComponent<Text>();
            t.font = uiFont;
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick, bool highlight = false)
        {
            var go = MakeRect("Btn_" + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), size, pos);
            var img = go.AddComponent<Image>();
            img.color = highlight ? new Color(0.62f, 0.36f, 0.12f, 0.96f) : ColBtn;

            var btn = go.AddComponent<Button>();
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = highlight ? new Color(1.18f, 1.12f, 1.0f, 1f) : new Color(1.35f, 1.25f, 1.12f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            cb.selectedColor = cb.highlightedColor;
            btn.colors = cb;
            btn.onClick.AddListener(onClick);

            var txt = MakeText("Label", go.transform, label, 22, ColCream, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            txt.fontStyle = FontStyle.Bold;
            return btn;
        }

        (Slider, Text) MakeSliderRow(Transform parent, string label, float yPos, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var row = MakeRect("Row_" + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(520f, 48f), new Vector2(0f, yPos));
            MakeText("Lbl", row.transform, label, 21, ColCream, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0.38f, 1f));
            var valTxt = MakeText("Val", row.transform, "100%", 19, ColAmber, TextAnchor.MiddleRight, new Vector2(0.86f, 0f), new Vector2(1f, 1f));

            var sGo = MakeRect("Slider", row.transform, new Vector2(0.40f, 0.28f), new Vector2(0.84f, 0.72f), Vector2.zero, Vector2.zero);
            var bg = MakeRect("Background", sGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), Vector2.zero, Vector2.zero);
            bg.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.18f);

            var fillArea = MakeRect("FillArea", sGo.transform, new Vector2(0f, 0.35f), new Vector2(1f, 0.65f), Vector2.zero, Vector2.zero);
            var fill = MakeRect("Fill", fillArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill.AddComponent<Image>().color = ColAmber;

            var handleArea = MakeRect("HandleArea", sGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var handle = MakeRect("Handle", handleArea.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, 22f), Vector2.zero);
            var hImg = handle.AddComponent<Image>();
            hImg.color = ColCream;

            var slider = sGo.AddComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = hImg;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.onValueChanged.AddListener(onChanged);
            return (slider, valTxt);
        }

        Toggle MakeToggleRow(Transform parent, string label, float yPos, UnityEngine.Events.UnityAction<bool> onChanged)
        {
            var row = MakeRect("Row_" + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(520f, 44f), new Vector2(0f, yPos));
            MakeText("Lbl", row.transform, label, 21, ColCream, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0.75f, 1f));

            var box = MakeRect("ToggleBox", row.transform, new Vector2(0.86f, 0.18f), new Vector2(0.86f, 0.82f), new Vector2(30f, 0f), Vector2.zero);
            var bgImg = box.AddComponent<Image>();
            bgImg.color = new Color(1f, 1f, 1f, 0.2f);
            var check = MakeRect("Checkmark", box.transform, new Vector2(0.18f, 0.18f), new Vector2(0.82f, 0.82f), Vector2.zero, Vector2.zero);
            var checkImg = check.AddComponent<Image>();
            checkImg.color = ColTeal;

            var toggle = box.AddComponent<Toggle>();
            toggle.targetGraphic = bgImg;
            toggle.graphic = checkImg;
            toggle.isOn = true;
            toggle.onValueChanged.AddListener(onChanged);
            return toggle;
        }

        static void AddShadow(GameObject go, Color col, Vector2 dist)
        {
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = col;
            sh.effectDistance = dist;
        }
    }
}

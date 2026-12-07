using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Ember.Data;
using Ember.UI;

namespace Ember.Core
{
    /// <summary>
    /// Persistent game flow controller across Boot and Zone scenes:
    /// Title screen, Pause menu, Flame carry-over, zone loading, and End screen (SRS FR-UI-01, 5.1, 5.3).
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public static GameFlow Instance { get; private set; }

        public const string BootSceneName = "Boot";
        public const string FirstZoneSceneName = "Zone1_GrayEdge";
        public const string SecondZoneSceneName = "Zone2_Hollow";
        public const string ThirdZoneSceneName = "Zone3_Bridges";
        public const string FourthZoneSceneName = "Zone4_HeartTree";

        public bool IsPaused { get; private set; }
        public bool IsOnTitleOrEnd { get; private set; }
        public bool HasCarryOverFlame { get; private set; }

        int carryOverFlame = 3;
        bool isLoading;

        public static GameFlow EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("GameFlow (Persistent)");
            return go.AddComponent<GameFlow>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (GetComponentInChildren<EmberRuntimeUI>() == null)
            {
                var uiGo = new GameObject("EmberRuntimeUI");
                uiGo.transform.SetParent(transform, false);
                uiGo.AddComponent<EmberRuntimeUI>();
                uiGo.AddComponent<SubtitleUI>();
            }
        }

        void Start()
        {
            Application.targetFrameRate = 60; // SRS NFR-01: steady 60 fps
            string active = SceneManager.GetActiveScene().name;
            if (active == BootSceneName)
            {
                ShowTitle();
            }
            else
            {
                IsOnTitleOrEnd = false;
                if (EmberRuntimeUI.Instance != null)
                    EmberRuntimeUI.Instance.HideAllMenus();
            }
        }

        void Update()
        {
            if (isLoading || IsOnTitleOrEnd) return;

            if (EmberInput.PausePressed)
            {
                if (IsPaused) Resume();
                else Pause();
            }
        }

        public void ShowTitle()
        {
            IsOnTitleOrEnd = true;
            IsPaused = false;
            Time.timeScale = 1f;
            HasCarryOverFlame = false;
            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.ShowTitleScreen();
        }

        public void StartNewRun()
        {
            StartZone(FirstZoneSceneName);
        }

        public void StartZone2()
        {
            StartZone(SecondZoneSceneName);
        }

        public void StartZone3()
        {
            StartZone(ThirdZoneSceneName);
        }

        public void StartZone4()
        {
            StartZone(FourthZoneSceneName);
        }

        public void StartZone(string sceneName)
        {
            if (isLoading || string.IsNullOrEmpty(sceneName)) return;
            AudioManager.Play(SfxId.UiClick, 0.9f, 0f);
            HasCarryOverFlame = false;
            IsOnTitleOrEnd = false;
            IsPaused = false;
            Time.timeScale = 1f;
            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        public void Pause()
        {
            if (IsPaused || IsOnTitleOrEnd) return;
            IsPaused = true;
            Time.timeScale = 0f;
            AudioManager.Play(SfxId.UiClick, 0.65f, 0f);
            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.ShowPauseMenu(true);
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = 1f;
            AudioManager.Play(SfxId.UiClick, 0.65f, 0f);
            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.ShowPauseMenu(false);
        }

        public void RestartCurrentZone()
        {
            if (isLoading) return;
            AudioManager.Play(SfxId.UiClick, 0.8f, 0f);
            IsPaused = false;
            IsOnTitleOrEnd = false;
            Time.timeScale = 1f;
            HasCarryOverFlame = false;
            StartCoroutine(LoadSceneRoutine(SceneManager.GetActiveScene().name));
        }

        public void ReturnToTitle()
        {
            if (isLoading) return;
            AudioManager.Play(SfxId.UiClick, 0.8f, 0f);
            IsPaused = false;
            Time.timeScale = 1f;
            HasCarryOverFlame = false;
            if (SceneExistsInBuild(BootSceneName))
                StartCoroutine(LoadSceneRoutine(BootSceneName, showTitleAfter: true));
            else
                ShowTitle();
        }

        public void QuitGame()
        {
            AudioManager.Play(SfxId.UiClick, 0.8f, 0f);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public int ConsumeCarryOverFlame()
        {
            HasCarryOverFlame = false;
            return Mathf.Clamp(carryOverFlame, 1, 10);
        }

        public void CompleteZone(ZoneConfig cfg, int remainingFlame, int spiritsAwakened, int embersCollected, int wardensFreed, float elapsedSeconds)
        {
            carryOverFlame = Mathf.Clamp(remainingFlame, 1, 10);
            HasCarryOverFlame = true;

            bool hasNext = cfg != null && !cfg.isFinalZone && !string.IsNullOrEmpty(cfg.nextSceneName) && SceneExistsInBuild(cfg.nextSceneName);
            if (hasNext)
            {
                StartCoroutine(LoadSceneRoutine(cfg.nextSceneName));
                return;
            }

            // Show End / Zone Complete screen (SRS FR-UI-01)
            IsOnTitleOrEnd = true;
            IsPaused = false;
            string roman = cfg != null ? cfg.zoneNumber switch
            {
                1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => cfg.zoneNumber.ToString()
            } : "I";
            string heading = (cfg != null && cfg.isFinalZone)
                ? "THE FOREST REMEMBERS ITS COLOR"
                : $"ZONE {roman} COMPLETE";
            string sub = (cfg != null && cfg.isFinalZone)
                ? "\"Thank you, little spark. Now we burn together.\""
                : (cfg != null && cfg.zoneNumber == 3
                    ? "\"Above the mist rises the Heart Tree. Bring whatever light remains.\""
                    : (cfg != null && cfg.zoneNumber == 2
                        ? "\"Up into the canopy, little spark. The broken bridges await.\""
                        : "\"Down into the roots, little spark. The Hollow is waiting.\""));

            if (EmberRuntimeUI.Instance != null)
            {
                bool isFinal = cfg != null && cfg.isFinalZone;
                EmberRuntimeUI.Instance.ShowEndScreen(heading, sub, remainingFlame, spiritsAwakened, embersCollected, wardensFreed, elapsedSeconds, isFinal);
            }
        }

        IEnumerator LoadSceneRoutine(string sceneName, bool showTitleAfter = false)
        {
            isLoading = true;
            if (EmberRuntimeUI.Instance != null)
                yield return EmberRuntimeUI.Instance.FadeTo(1f, 0.45f);

            if (EmberRuntimeUI.Instance != null)
                EmberRuntimeUI.Instance.HideAllMenus();

            ColorRestore.ResetGlobalsOnly();
            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (op != null && !op.isDone)
                yield return null;

            if (showTitleAfter)
            {
                ShowTitle();
                if (EmberRuntimeUI.Instance != null)
                    yield return EmberRuntimeUI.Instance.FadeTo(0f, 0.5f);
            }
            isLoading = false;
        }

        static bool SceneExistsInBuild(string sceneName)
        {
            return Application.CanStreamedLevelBeLoaded(sceneName);
        }
    }
}

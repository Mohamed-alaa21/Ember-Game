using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Ember.Player;

namespace Ember.Core
{
    public enum SfxId
    {
        Jump,
        Land,
        Dash,
        LightBurst,
        Fireball,
        FireballHit,
        Hurt,
        Pickup,
        Spark,
        Extinguish,
        WardenCharge,
        WardenStagger,
        WardenDispel,
        ThornBurn,
        LanternIgnite,
        PortalOpen,
        UiClick
    }

    /// <summary>
    /// Adaptive zone music with 2 s crossfade, per-Dead-Spirit stem layers, wind + distant birds ambience,
    /// Flame-driven low-pass filter & crackle/heartbeat loop, and separate Music / SFX / Voice volumes
    /// (SRS FR-AUD-01..06, FR-UI-03).
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        const string PrefMusic = "Ember_Vol_Music";
        const string PrefSfx = "Ember_Vol_Sfx";
        const string PrefVoice = "Ember_Vol_Voice";

        [Header("Optional AudioMixer Groups (SRS 5.1)")]
        public AudioMixerGroup musicGroup;
        public AudioMixerGroup sfxGroup;
        public AudioMixerGroup voiceGroup;

        [Header("Volume Levels (0..1)")]
        [Range(0f, 1f)] public float musicVolume = 0.72f;
        [Range(0f, 1f)] public float sfxVolume = 0.90f;
        [Range(0f, 1f)] public float voiceVolume = 0.95f;
        [Range(0f, 1f)] public float ambienceBaseScale = 0.55f;

        [Header("Zone 1 Default Adaptive Music & Ambience")]
        public AudioClip[] musicStems;
        public AudioClip windAmbience;
        public AudioClip birdsAmbience;
        public AudioClip flameCrackleLoop;
        public float lowFlameCutoffHz = 780f;
        public float crossfadeSeconds = 2f;

        [Header("Sound Effects")]
        public AudioClip jump;
        public AudioClip land;
        public AudioClip dash;
        public AudioClip lightBurst;
        public AudioClip fireball;
        public AudioClip fireballHit;
        public AudioClip hurt;
        public AudioClip pickup;
        public AudioClip spark;
        public AudioClip extinguish;
        public AudioClip wardenCharge;
        public AudioClip wardenStagger;
        public AudioClip wardenDispel;
        public AudioClip thornBurn;
        public AudioClip lanternIgnite;
        public AudioClip portalOpen;
        public AudioClip uiClick;
        public AudioClip wardenHum;

        readonly List<AudioSource> stemSources = new List<AudioSource>();
        readonly List<AudioLowPassFilter> stemFilters = new List<AudioLowPassFilter>();
        AudioSource sfxSource;
        AudioSource voiceSource;
        AudioSource windSource;
        AudioSource birdsSource;
        AudioSource crackleSource;
        GameObject musicRoot;

        Flame trackedFlame;
        int unlockedStems = 1;
        float birdCalmFactor = 1f;
        float masterMusicFade = 1f;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            musicVolume = PlayerPrefs.GetFloat(PrefMusic, musicVolume);
            sfxVolume = PlayerPrefs.GetFloat(PrefSfx, sfxVolume);
            voiceVolume = PlayerPrefs.GetFloat(PrefVoice, voiceVolume);

            sfxSource = CreateSource("SFX", sfxGroup, false);
            voiceSource = CreateSource("Voice", voiceGroup, false);
            windSource = CreateSource("Ambience_Wind", musicGroup, true);
            birdsSource = CreateSource("Ambience_Birds", musicGroup, true);
            crackleSource = CreateSource("Flame_Crackle", sfxGroup, true);

            musicRoot = new GameObject("MusicStems");
            musicRoot.transform.SetParent(transform, false);

            StartZoneAudio(musicStems, windAmbience, birdsAmbience, crossfadeSeconds);
            if (flameCrackleLoop != null)
            {
                crackleSource.clip = flameCrackleLoop;
                crackleSource.volume = 0f;
                crackleSource.Play();
            }
        }

        AudioSource CreateSource(string label, AudioMixerGroup group, bool loop)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            if (group != null) src.outputAudioMixerGroup = group;
            return src;
        }

        public void BindFlame(Flame flame)
        {
            trackedFlame = flame;
        }

        public void SetUnlockedMusicLayers(int count)
        {
            unlockedStems = Mathf.Max(1, count);
        }

        public void AddMusicLayer()
        {
            unlockedStems++;
        }

        public void UnlockAllMusicLayers()
        {
            unlockedStems = Mathf.Max(4, stemSources.Count);
        }

        /// <summary>Starts or crossfades into a zone's synchronized adaptive music stems & ambience (FR-AUD-01).</summary>
        public void StartZoneAudio(AudioClip[] stems, AudioClip wind, AudioClip birds, float fadeDuration = 2f)
        {
            crossfadeSeconds = Mathf.Max(0.25f, fadeDuration);

            // Rebuild stem sources synchronized on the audio DSP clock (each on its own child GO
            // so AudioLowPassFilter attaches safely alongside an AudioSource in Unity 6)
            foreach (var s in stemSources)
                if (s != null) Destroy(s.gameObject);
            stemSources.Clear();
            stemFilters.Clear();

            unlockedStems = 1;
            double startAt = AudioSettings.dspTime + 0.15;
            if (stems != null)
            {
                for (int i = 0; i < stems.Length; i++)
                {
                    if (stems[i] == null) continue;
                    var stemGo = new GameObject($"Stem_{i}");
                    stemGo.transform.SetParent(musicRoot.transform, false);
                    var src = stemGo.AddComponent<AudioSource>();
                    src.clip = stems[i];
                    src.loop = true;
                    src.playOnAwake = false;
                    src.volume = 0f;
                    if (musicGroup != null) src.outputAudioMixerGroup = musicGroup;
                    var lpf = stemGo.AddComponent<AudioLowPassFilter>();
                    if (lpf != null)
                    {
                        lpf.cutoffFrequency = 22000f;
                        stemFilters.Add(lpf);
                    }
                    src.PlayScheduled(startAt);
                    stemSources.Add(src);
                }
            }

            if (wind != null && windSource.clip != wind)
            {
                windSource.clip = wind;
                windSource.volume = 0f;
                windSource.Play();
            }
            if (birds != null && birdsSource.clip != birds)
            {
                birdsSource.clip = birds;
                birdsSource.volume = 0f;
                birdsSource.Play();
            }
            masterMusicFade = 1f;
        }

        /// <summary>SRS 4.6: distant birds quiet down when Spirit approaches darkness/Wardens.</summary>
        public void SetBirdsCalmFactor(float factor)
        {
            birdCalmFactor = Mathf.Clamp01(factor);
        }

        public void SetMusicVolume(float v)
        {
            musicVolume = Mathf.Clamp01(v);
            PlayerPrefs.SetFloat(PrefMusic, musicVolume);
        }

        public void SetSfxVolume(float v)
        {
            sfxVolume = Mathf.Clamp01(v);
            PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
        }

        public void SetVoiceVolume(float v)
        {
            voiceVolume = Mathf.Clamp01(v);
            PlayerPrefs.SetFloat(PrefVoice, voiceVolume);
            if (voiceSource != null) voiceSource.volume = voiceVolume;
        }

        public static void Play(SfxId id, float volumeScale = 1f, float pitchJitter = 0.04f)
        {
            if (Instance == null) return;
            AudioClip clip = Instance.ResolveSfx(id);
            if (clip == null) return;
            Instance.sfxSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            Instance.sfxSource.PlayOneShot(clip, Instance.sfxVolume * volumeScale);
        }

        public static void PlayVoice(AudioClip clip)
        {
            if (Instance == null || clip == null) return;
            Instance.voiceSource.Stop();
            Instance.voiceSource.clip = clip;
            Instance.voiceSource.volume = Instance.voiceVolume;
            Instance.voiceSource.Play();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float fadeRate = 1f / Mathf.Max(0.25f, crossfadeSeconds);

            // Flame-driven music muffling & crackle/heartbeat intensity (SRS FR-AUD-03)
            float flameMusicGain = 1f;
            float targetCutoff = 22000f;
            float targetCrackle = 0.06f;

            if (trackedFlame != null)
            {
                int f = trackedFlame.Current;
                float clarity = Mathf.Clamp01((f - 1f) / 3f); // 0 at Flame 0-1, ~0.33 at 2, 1 at 4+
                targetCutoff = Mathf.Lerp(lowFlameCutoffHz, 22000f, clarity * clarity);
                flameMusicGain = Mathf.Lerp(0.55f, 1f, clarity);
                targetCrackle = f <= 0 ? 0f : (f <= 2 ? Mathf.Lerp(0.42f, 0.28f, (f - 1f)) : 0.09f);
            }

            for (int i = 0; i < stemFilters.Count; i++)
            {
                if (stemFilters[i] != null)
                    stemFilters[i].cutoffFrequency = Mathf.Lerp(stemFilters[i].cutoffFrequency, targetCutoff, dt * 3.2f);
            }

            for (int i = 0; i < stemSources.Count; i++)
            {
                float target = (i < unlockedStems ? musicVolume * flameMusicGain * masterMusicFade : 0f);
                stemSources[i].volume = Mathf.MoveTowards(stemSources[i].volume, target, dt * fadeRate);
            }

            if (windSource != null && windSource.isPlaying)
                windSource.volume = Mathf.MoveTowards(windSource.volume, musicVolume * ambienceBaseScale, dt * fadeRate);

            if (birdsSource != null && birdsSource.isPlaying)
            {
                float birdTarget = musicVolume * ambienceBaseScale * 0.55f * birdCalmFactor;
                birdsSource.volume = Mathf.MoveTowards(birdsSource.volume, birdTarget, dt * 0.5f);
            }

            if (crackleSource != null && crackleSource.isPlaying)
                crackleSource.volume = Mathf.MoveTowards(crackleSource.volume, sfxVolume * targetCrackle, dt * 0.8f);
        }

        AudioClip ResolveSfx(SfxId id)
        {
            switch (id)
            {
                case SfxId.Jump: return jump;
                case SfxId.Land: return land;
                case SfxId.Dash: return dash;
                case SfxId.LightBurst: return lightBurst;
                case SfxId.Fireball: return fireball;
                case SfxId.FireballHit: return fireballHit;
                case SfxId.Hurt: return hurt;
                case SfxId.Pickup: return pickup;
                case SfxId.Spark: return spark;
                case SfxId.Extinguish: return extinguish;
                case SfxId.WardenCharge: return wardenCharge;
                case SfxId.WardenStagger: return wardenStagger;
                case SfxId.WardenDispel: return wardenDispel;
                case SfxId.ThornBurn: return thornBurn;
                case SfxId.LanternIgnite: return lanternIgnite;
                case SfxId.PortalOpen: return portalOpen;
                case SfxId.UiClick: return uiClick;
                default: return null;
            }
        }
    }
}

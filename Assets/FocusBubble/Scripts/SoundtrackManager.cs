using System;
using System.Collections;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>One entry in the soundtrack list. A null clip means "no soundtrack".</summary>
    [Serializable]
    public class SoundtrackOption
    {
        public string displayName;
        public Sprite card;
        public AudioClip clip;
    }

    /// <summary>
    /// Plays the chosen background soundtrack on a loop and remembers the choice.
    /// The carousel uses it now; a sidebar can call Play(index) later to switch tracks.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SoundtrackManager : MonoBehaviour
    {
        public static SoundtrackManager Instance { get; private set; }

        public const string PrefKey = "FocusBubble.Soundtrack";
        public const string VolumePrefKey = "FocusBubble.Volume";

        [Tooltip("Option 0 should be 'No soundtrack' (clip left empty).")]
        public SoundtrackOption[] options = Array.Empty<SoundtrackOption>();

        [Range(0f, 1f)] public float volume = 0.6f;
        [Tooltip("Seconds to fade out the old track and fade in the new one.")]
        public float fadeSeconds = 0.6f;

        /// <summary>Index of the option currently playing (or -1 before anything is chosen).</summary>
        public int CurrentIndex { get; private set; } = -1;

        /// <summary>The soundtrack the user actually chose (clicked). Previews don't change it.</summary>
        public int CommittedIndex { get; private set; } = -1;

        /// <summary>Raised whenever the playing option changes, including previews.</summary>
        public event Action<int> TrackChanged;

        public static bool HasSavedChoice => PlayerPrefs.HasKey(PrefKey);
        public static int SavedChoice => PlayerPrefs.GetInt(PrefKey, 0);

        AudioSource source;
        Coroutine switching;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            // 2D audio keeps the left and right channels separate.
            // Binaural beats only work when each ear gets its own channel.
            source.spatialBlend = 0f;
            source.spread = 0f;
            source.dopplerLevel = 0f;
            source.volume = 0f;
            volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, volume));
            if (HasSavedChoice) CommittedIndex = SavedChoice;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Switch to an option. save = true remembers it for the next launch.</summary>
        public void Play(int index, bool save = true)
        {
            if (options == null || index < 0 || index >= options.Length) return;

            if (save)
            {
                CommittedIndex = index;
                PlayerPrefs.SetInt(PrefKey, index);
                PlayerPrefs.Save();
            }

            if (index == CurrentIndex) return;
            CurrentIndex = index;

            if (switching != null) StopCoroutine(switching);
            switching = StartCoroutine(SwitchTo(options[index].clip));
            TrackChanged?.Invoke(index);
        }

        /// <summary>Plays an option without remembering it (used while browsing).</summary>
        public void Preview(int index) => Play(index, save: false);

        /// <summary>Goes back to the chosen soundtrack after a preview.</summary>
        public void RevertToCommitted()
        {
            if (CommittedIndex >= 0) Play(CommittedIndex, save: false);
        }

        /// <summary>Sets and remembers the volume (0 to 1). Applies immediately unless a fade is running.</summary>
        public void SetVolume(float value)
        {
            volume = Mathf.Clamp01(value);
            if (switching == null && source.isPlaying) source.volume = volume;
            volumeDirty = true;
        }

        bool volumeDirty;
        float saveTimer;

        void Update()
        {
            // Save the volume shortly after the user stops adjusting it, not every frame.
            if (!volumeDirty) return;
            saveTimer += Time.unscaledDeltaTime;
            if (saveTimer < 0.5f) return;
            PlayerPrefs.SetFloat(VolumePrefKey, volume);
            PlayerPrefs.Save();
            volumeDirty = false;
            saveTimer = 0f;
        }

        IEnumerator SwitchTo(AudioClip clip)
        {
            yield return FadeTo(0f);
            source.Stop();
            source.clip = clip;

            if (clip != null)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                source.Play();
                yield return FadeTo(volume);
            }
            switching = null;
        }

        IEnumerator FadeTo(float target)
        {
            float start = source.volume;
            if (fadeSeconds <= 0f || Mathf.Approximately(start, target))
            {
                source.volume = target;
                yield break;
            }
            for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                source.volume = Mathf.Lerp(start, target, t / fadeSeconds);
                yield return null;
            }
            source.volume = target;
        }
    }
}

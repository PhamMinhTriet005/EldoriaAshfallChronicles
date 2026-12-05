using System;
using System.Collections.Generic;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// One sound effect. A clip may hold several variations laid out back to back (e.g. a 21-hit pack with one
    /// hit every 3 s): set <see cref="SliceLength"/> / <see cref="SliceCount"/> and a random slice plays each time.
    /// </summary>
    [Serializable]
    public struct SfxClip
    {
        public AudioClip Clip;
        [Range(0f, 1f)] public float Volume;
        [Tooltip("Random pitch offset (±), so repeated sounds do not feel identical.")]
        [Range(0f, 0.5f)] public float PitchVariance;
        [Tooltip("Seconds between variations inside the clip. 0 = the clip is a single sound.")]
        [Min(0f)] public float SliceLength;
        [Tooltip("Number of variations inside the clip (0 = as many as fit).")]
        [Min(0)] public int SliceCount;
        [Tooltip("Stop after this many seconds (0 = slice length, or the whole clip).")]
        [Min(0f)] public float MaxDuration;

        public bool IsValid => Clip != null;
    }

    /// <summary>Pooled 2D sound playback for gameplay feedback (dodge, potion, skills). Purely cosmetic.</summary>
    public static class SfxPlayer
    {
        private const int PoolSize = 16;
        private static readonly List<AudioSource> pool = new List<AudioSource>(PoolSize);
        private static GameObject root;

        /// <summary>Global SFX volume (settings menu hook).</summary>
        public static float MasterVolume { get; set; } = 1f;

        /// <summary>Count of sounds started; read by tests.</summary>
        public static int PlayCount { get; private set; }
        public static AudioClip LastClip { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pool.Clear();
            root = null;
            MasterVolume = 1f;
            PlayCount = 0;
            LastClip = null;
        }

        public static void Play(in SfxClip sfx)
        {
            if (!sfx.IsValid || !Application.isPlaying) return;
            AudioSource source = Acquire();
            if (source == null) return;

            AudioClip clip = sfx.Clip;
            float start = 0f;
            float duration = sfx.MaxDuration > 0f ? sfx.MaxDuration : clip.length;
            if (sfx.SliceLength > 0f)
            {
                int fit = Mathf.Max(1, Mathf.CeilToInt(clip.length / sfx.SliceLength - 0.01f));
                int count = sfx.SliceCount > 0 ? Mathf.Min(sfx.SliceCount, fit) : fit;
                start = UnityEngine.Random.Range(0, count) * sfx.SliceLength;
                if (sfx.MaxDuration <= 0f) duration = sfx.SliceLength;
            }
            duration = Mathf.Min(duration, clip.length - start);

            source.clip = clip;
            source.volume = (sfx.Volume > 0f ? sfx.Volume : 1f) * MasterVolume;
            source.pitch = 1f + UnityEngine.Random.Range(-sfx.PitchVariance, sfx.PitchVariance);
            source.time = Mathf.Clamp(start, 0f, Mathf.Max(0f, clip.length - 0.01f));
            source.Play();
            source.SetScheduledEndTime(AudioSettings.dspTime + duration / Mathf.Max(0.1f, source.pitch));

            PlayCount++;
            LastClip = clip;
        }

        private static AudioSource Acquire()
        {
            if (root == null)
            {
                pool.Clear();
                root = new GameObject("[SfxPlayer]");
                UnityEngine.Object.DontDestroyOnLoad(root);
            }
            foreach (AudioSource s in pool)
                if (s != null && !s.isPlaying) return s;
            if (pool.Count < PoolSize)
            {
                var source = root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f; // top-down camera: plain 2D sound
                pool.Add(source);
                return source;
            }
            return pool[PlayCount % PoolSize]; // all busy: steal the oldest-ish
        }
    }
}

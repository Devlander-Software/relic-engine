using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Sound &amp; area-music hub: gameplay code calls Play(id) for SFX and PlayMusic(trackId) for looping area music.
    /// Clips come from the game's resolver (a sound bank) when present, otherwise from procedural Chirp / AmbientLoop
    /// fallbacks so every hook is audible before real assets exist. Plays are counted so tests can assert hooks fire.
    /// </summary>
    public static class SoundHub
    {
        /// <summary>
        /// The music id for silence.
        /// </summary>
        public const int NoMusic = -1;

        static readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        static readonly Dictionary<int, int> musicCounts = new Dictionary<int, int>();
        static AudioSource source;
        static AudioSource musicSource;

        static float masterVolume = 1f;
        static float sfxVolume = 1f;
        static float musicVolume = 1f;
        static float musicDuck = 1f;
        static float musicClipVolume = 1f;
        static float fadeDuration;
        static float fadeElapsed;
        static bool fadingOut;
        static bool muted;

        /// <summary>
        /// The track last started with PlayMusic, or NoMusic after StopMusic (even while the old track fades out).
        /// </summary>
        public static int CurrentMusicId { get; private set; } = NoMusic;

        // With domain reload turned off (Enter Play Mode Options), statics survive from one play session to the next.
        // Clear what belongs to a session when play starts. Master/SFX/music volumes and mute are settings, so they stay.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionState()
        {
            counts.Clear();
            musicCounts.Clear();
            source = null;
            musicSource = null;
            CurrentMusicId = NoMusic;
            musicDuck = 1f;
            musicClipVolume = 1f;
            fadeDuration = 0f;
            fadeElapsed = 0f;
            fadingOut = false;
        }

        /// <summary>
        /// The overall volume, 0 to 1. A setting: it survives play sessions.
        /// </summary>
        public static float MasterVolume
        {
            get => masterVolume;
            set { masterVolume = Mathf.Clamp01(value); SyncMusicVolume(); }
        }

        /// <summary>
        /// The sound-effect volume, 0 to 1, under MasterVolume.
        /// </summary>
        public static float SfxVolume
        {
            get => sfxVolume;
            set => sfxVolume = Mathf.Clamp01(value);
        }

        /// <summary>
        /// The music volume, 0 to 1, under MasterVolume.
        /// </summary>
        public static float MusicVolume
        {
            get => musicVolume;
            set { musicVolume = Mathf.Clamp01(value); SyncMusicVolume(); }
        }

        /// <summary>
        /// A temporary music level, 0 to 1, such as 0.45 while paused. Not a setting: it resets when play starts.
        /// </summary>
        public static float MusicDuck
        {
            get => musicDuck;
            set { musicDuck = Mathf.Clamp01(value); SyncMusicVolume(); }
        }

        /// <summary>
        /// Silences everything, keeping the volumes.
        /// </summary>
        public static bool Muted
        {
            get => muted;
            set { muted = value; SyncMusicVolume(); }
        }

        /// <summary>
        /// Flips Muted. Returns the new state.
        /// </summary>
        public static bool ToggleMute()
        {
            Muted = !Muted;
            return Muted;
        }

        /// <summary>
        /// What sound effects play at: 0 when muted, else master x SFX.
        /// </summary>
        public static float EffectiveSfxVolume => muted ? 0f : masterVolume * sfxVolume;
        /// <summary>
        /// What music plays at: 0 when muted, else master x music x duck.
        /// </summary>
        public static float EffectiveMusicVolume => muted ? 0f : masterVolume * musicVolume * musicDuck;

        /// <summary>
        /// Puts the volumes back to 1 and unmutes.
        /// </summary>
        public static void ResetAudioSettings()
        {
            masterVolume = 1f;
            sfxVolume = 1f;
            musicVolume = 1f;
            musicDuck = 1f;
            muted = false;
            SyncMusicVolume();
        }

        /// <summary>
        /// How many times a sound effect has played this session, for tests.
        /// </summary>
        public static int Count(int id) => counts.TryGetValue(id, out var n) ? n : 0;
        /// <summary>
        /// How many times a track has started this session, for tests.
        /// </summary>
        public static int MusicCount(int trackId) => musicCounts.TryGetValue(trackId, out var n) ? n : 0;

        /// <summary>
        /// Forgets the sound-effect counts.
        /// </summary>
        public static void ResetCounts() => counts.Clear();
        /// <summary>
        /// Forgets the track counts.
        /// </summary>
        public static void ResetMusicCounts() => musicCounts.Clear();

        /// <summary>
        /// host: the object that carries the AudioSource (null plays nothing, e.g. headless before the game exists).
        /// bankClip: the real sound for the id, or null. placeholder: makes a stand-in clip for the id.
        /// </summary>
        public static void Play(int id, GameObject host, Func<AudioClip> bankClip, Func<AudioClip> placeholder, float volume = 1f)
        {
            counts[id] = Count(id) + 1;
            if (source == null)
            {
                if (host == null) return;
                source = host.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
            }

            float effective = EffectiveSfxVolume;
            if (effective <= 0f) return;

            var clip = bankClip?.Invoke();
            if (clip == null)
            {
                clip = placeholder?.Invoke();
            }

            if (clip != null)
            {
                source.PlayOneShot(clip, Mathf.Clamp01(volume) * 0.5f * effective);
            }
        }

        /// <summary>
        /// Starts or updates a looping area music track. Calling again with the active trackId preserves playback
        /// without restarting or incrementing MusicCount (unless the AudioSource was destroyed by a scene reload).
        /// </summary>
        public static void PlayMusic(
            int trackId,
            GameObject host,
            Func<AudioClip> bankClip,
            Func<AudioClip> fallbackLoop,
            float volume = 1f,
            float fadeSeconds = 0.4f)
        {
            bool sameTrack = trackId == CurrentMusicId;
            musicClipVolume = Mathf.Clamp01(volume);

            if (sameTrack && (host == null || musicSource != null))
            {
                fadingOut = false;
                SyncMusicVolume();
                return;
            }

            if (!sameTrack)
            {
                CurrentMusicId = trackId;
                musicCounts[trackId] = MusicCount(trackId) + 1;
            }

            if (host == null) return;
            if (musicSource == null)
            {
                musicSource = host.AddComponent<AudioSource>();
                musicSource.playOnAwake = false;
                musicSource.loop = true;
                musicSource.spatialBlend = 0f;
            }

            var clip = bankClip?.Invoke();
            if (clip == null)
            {
                clip = fallbackLoop?.Invoke();
            }

            fadingOut = false;
            fadeDuration = Mathf.Max(0f, fadeSeconds);
            fadeElapsed = 0f;

            if (clip != null)
            {
                musicSource.clip = clip;
                SyncMusicVolume();
                musicSource.Play();
            }
            else
            {
                musicSource.Stop();
                musicSource.clip = null;
            }
        }

        /// <summary>
        /// Stops the music, at once or fading out over fadeSeconds (call StepMusic every frame for fades).
        /// </summary>
        public static void StopMusic(float fadeSeconds = 0f)
        {
            CurrentMusicId = NoMusic;
            if (musicSource == null) return;

            if (fadeSeconds <= 0f)
            {
                fadingOut = false;
                fadeDuration = 0f;
                fadeElapsed = 0f;
                musicSource.Stop();
                musicSource.clip = null;
                return;
            }

            fadingOut = true;
            fadeDuration = fadeSeconds;
            fadeElapsed = 0f;
            SyncMusicVolume();
        }

        /// <summary>
        /// Advances a music fade by deltaTime. Call it every frame; unscaled time keeps fades running while the game is
        /// paused.
        /// </summary>
        public static void StepMusic(float deltaTime)
        {
            if (musicSource == null || deltaTime <= 0f) return;
            if (fadeDuration <= 0f || fadeElapsed >= fadeDuration) return;

            fadeElapsed = Mathf.Min(fadeDuration, fadeElapsed + deltaTime);
            SyncMusicVolume();

            if (fadingOut && fadeElapsed >= fadeDuration)
            {
                fadingOut = false;
                musicSource.Stop();
                musicSource.clip = null;
            }
        }

        static void SyncMusicVolume()
        {
            if (musicSource == null) return;
            float fade = fadeDuration > 0f ? Mathf.Clamp01(fadeElapsed / fadeDuration) : 1f;
            if (fadingOut) fade = 1f - fade;
            musicSource.volume = EffectiveMusicVolume * musicClipVolume * fade;
        }

        /// <summary>
        /// A short square/noise chirp sliding from one pitch to another. Placeholder sounds for games without audio
        /// yet.
        /// </summary>
        public static AudioClip Chirp(string name, int seed, float fromHz, float toHz, float seconds, float noise, int rate = 22050)
        {
            int n = Mathf.CeilToInt(seconds * rate);
            var data = new float[n];
            var rng = new System.Random(seed);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                phase += 2 * Mathf.PI * Mathf.Lerp(fromHz, toHz, t) / rate;
                float square = Mathf.Sign(Mathf.Sin((float)phase)) * 0.5f;
                float hiss = (float)(rng.NextDouble() * 2 - 1);
                float envelope = Mathf.Min(1f, t * 40f) * (1f - t);   // quick attack, linear fade
                data[i] = Mathf.Lerp(square, hiss, noise) * envelope * 0.6f;
            }

            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Generates a gentle seamlessly looping arpeggio pad from MIDI note numbers for areas without a bank clip.
        /// </summary>
        public static AudioClip AmbientLoop(string name, int seed, int[] midiNotes, float noteSeconds = 0.45f, float brightness = 0.25f, int rate = 22050)
        {
            if (midiNotes == null || midiNotes.Length == 0) midiNotes = new[] { 60, 64, 67, 72 };
            int perNote = Mathf.Max(1, Mathf.RoundToInt(noteSeconds * rate));
            int total = perNote * midiNotes.Length;
            var data = new float[total];
            var rng = new System.Random(seed);
            float detune = (float)(rng.NextDouble() * 0.002);
            double phase = 0;
            double overtonePhase = 0;
            float mix = Mathf.Clamp01(brightness);

            for (int noteIdx = 0; noteIdx < midiNotes.Length; noteIdx++)
            {
                float hz = 440f * Mathf.Pow(2f, (midiNotes[noteIdx] - 69) / 12f) * (1f + detune);
                for (int j = 0; j < perNote; j++)
                {
                    float u = j / (float)perNote;
                    float attack = Mathf.Min(1f, u * 10f);
                    float release = Mathf.Min(1f, (1f - u) * 5f);
                    float env = attack * release;

                    phase += 2.0 * Math.PI * hz / rate;
                    overtonePhase += 2.0 * Math.PI * (hz * 2f) / rate;
                    float fundamental = Mathf.Sin((float)phase);
                    float harmonic = Mathf.Sin((float)overtonePhase) * 0.4f;
                    data[noteIdx * perNote + j] = Mathf.Lerp(fundamental, fundamental + harmonic, mix) * env * 0.22f;
                }
            }

            var clip = AudioClip.Create(name, total, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

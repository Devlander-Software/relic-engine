using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // Sound hooks: gameplay code calls Play(id) at each event. A clip comes from the game's resolver (a sound bank)
    // when it has one for the id; otherwise from the placeholder generator, so every hook is audible before real sounds
    // exist. Plays are counted, which tests use to check the hooks fire. Ids are plain ints (the game's enum).
    public static class SoundHub
    {
        static readonly Dictionary<int, int> counts = new Dictionary<int, int>();
        static AudioSource source;

        public static int Count(int id) => counts.TryGetValue(id, out var n) ? n : 0;

        public static void ResetCounts() => counts.Clear();

        // host: the object that carries the AudioSource (null plays nothing, e.g. headless before the game exists).
        // bankClip: the real sound for the id, or null. placeholder: makes a stand-in clip for the id.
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

            var clip = bankClip?.Invoke();
            if (clip == null)
            {
                clip = placeholder?.Invoke();
            }

            if (clip != null)
            {
                source.PlayOneShot(clip, volume * 0.5f);
            }
        }

        // A short square/noise chirp sliding from one pitch to another. Placeholder sounds for games without audio yet.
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
    }
}

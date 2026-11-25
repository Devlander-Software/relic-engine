using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    // SoundHub is static, so every test starts and ends from the defaults. The tests check state (counts, the current
    // track, AudioSource clip and volume), not what comes out of the speakers.
    public class SoundHubTests
    {
        GameObject host;
        readonly List<AudioClip> clips = new List<AudioClip>();

        [SetUp]
        public void SetUp()
        {
            ResetHub();
            host = new GameObject("SoundHub test host");
        }

        [TearDown]
        public void TearDown()
        {
            ResetHub();
            Object.DestroyImmediate(host);
            foreach (var clip in clips) Object.DestroyImmediate(clip);
            clips.Clear();
        }

        // Stops our track, restores default volumes, and drops cached AudioSources and counts as play start does.
        static void ResetHub()
        {
            SoundHub.StopMusic();
            SoundHub.ResetAudioSettings();
            PlayStart.Reset(typeof(SoundHub));
        }

        AudioClip Loop()
        {
            var clip = SoundHub.AmbientLoop("test loop", 1, new[] { 60, 64 }, 0.05f);
            clips.Add(clip);
            return clip;
        }

        AudioSource MusicSource()
        {
            foreach (var source in host.GetComponents<AudioSource>())
            {
                if (source.loop) return source;
            }

            return null;
        }

        [Test]
        public void EffectiveVolumesMultiplyAndMuteSilencesBoth()
        {
            SoundHub.MasterVolume = 0.5f;
            SoundHub.SfxVolume = 0.5f;
            SoundHub.MusicVolume = 0.8f;
            SoundHub.MusicDuck = 0.5f;
            Assert.AreEqual(0.25f, SoundHub.EffectiveSfxVolume, 1e-5f);
            Assert.AreEqual(0.2f, SoundHub.EffectiveMusicVolume, 1e-5f);

            Assert.IsTrue(SoundHub.ToggleMute());
            Assert.AreEqual(0f, SoundHub.EffectiveSfxVolume);
            Assert.AreEqual(0f, SoundHub.EffectiveMusicVolume);
            Assert.IsFalse(SoundHub.ToggleMute());
            Assert.AreEqual(0.25f, SoundHub.EffectiveSfxVolume, 1e-5f);
        }

        [Test]
        public void VolumesAreClampedBetweenZeroAndOne()
        {
            SoundHub.MasterVolume = 2f;
            SoundHub.SfxVolume = -1f;
            SoundHub.MusicDuck = 3f;
            Assert.AreEqual(1f, SoundHub.MasterVolume);
            Assert.AreEqual(0f, SoundHub.SfxVolume);
            Assert.AreEqual(1f, SoundHub.MusicDuck);
        }

        [Test]
        public void PlaysAreCountedEvenWithoutAHostOrAClip()
        {
            SoundHub.Play(5, null, null, null);
            SoundHub.Play(5, host, () => null, () => null);
            Assert.AreEqual(2, SoundHub.Count(5));
            Assert.AreEqual(0, SoundHub.Count(6));
            SoundHub.ResetCounts();
            Assert.AreEqual(0, SoundHub.Count(5));
        }

        [Test]
        public void PlayingTheSameTrackAgainKeepsItGoing()
        {
            SoundHub.PlayMusic(1, host, null, Loop);
            var source = MusicSource();
            Assert.IsNotNull(source, "the first track adds a looping AudioSource to the host");
            var first = source.clip;
            Assert.IsNotNull(first);

            SoundHub.PlayMusic(1, host, null, Loop);
            Assert.AreEqual(1, SoundHub.MusicCount(1), "the same track isn't restarted or counted again");
            Assert.AreSame(first, source.clip);

            SoundHub.PlayMusic(2, host, null, Loop);
            Assert.AreEqual(2, SoundHub.CurrentMusicId);
            Assert.AreEqual(1, SoundHub.MusicCount(2));
            Assert.AreNotSame(first, source.clip, "a new track swaps the clip");
        }

        [Test]
        public void ABankClipWinsOverTheFallback()
        {
            var bank = Loop();
            SoundHub.PlayMusic(1, host, () => bank, Loop);
            Assert.AreSame(bank, MusicSource().clip);
        }

        [Test]
        public void MusicFadesInToItsEffectiveVolume()
        {
            SoundHub.MusicVolume = 0.5f;
            SoundHub.PlayMusic(1, host, null, Loop, volume: 0.8f, fadeSeconds: 1f);
            var source = MusicSource();
            Assert.AreEqual(0f, source.volume, 1e-5f, "starts silent");

            SoundHub.StepMusic(0.5f);
            Assert.AreEqual(0.2f, source.volume, 1e-5f, "music 0.5 x track 0.8 x half way");
            SoundHub.StepMusic(0.5f);
            Assert.AreEqual(0.4f, source.volume, 1e-5f);

            SoundHub.Muted = true;
            Assert.AreEqual(0f, source.volume, "mute reaches the playing track at once");
            SoundHub.Muted = false;
            SoundHub.MusicDuck = 0.5f;
            Assert.AreEqual(0.2f, source.volume, 1e-5f, "ducking (the pause menu) halves it");
        }

        [Test]
        public void StopMusicCutsOrFadesOut()
        {
            SoundHub.PlayMusic(1, host, null, Loop, fadeSeconds: 0f);
            var source = MusicSource();
            Assert.AreEqual(1f, source.volume, 1e-5f);

            SoundHub.StopMusic(fadeSeconds: 1f);
            Assert.AreEqual(SoundHub.NoMusic, SoundHub.CurrentMusicId);
            Assert.IsNotNull(source.clip, "still fading out");
            SoundHub.StepMusic(0.5f);
            Assert.AreEqual(0.5f, source.volume, 1e-5f);
            SoundHub.StepMusic(0.5f);
            Assert.IsNull(source.clip, "stopped once the fade ends");

            SoundHub.PlayMusic(2, host, null, Loop, fadeSeconds: 0f);
            Assert.IsNotNull(source.clip);
            SoundHub.StopMusic();
            Assert.IsNull(source.clip, "no fade: stops at once");
        }

        [Test]
        public void GeneratedClipsHaveTheRequestedLength()
        {
            var chirp = SoundHub.Chirp("chirp", 3, 440f, 880f, 0.1f, 0.2f);
            clips.Add(chirp);
            Assert.AreEqual(Mathf.CeilToInt(0.1f * 22050), chirp.samples);

            var loop = SoundHub.AmbientLoop("loop", 3, new[] { 60, 62, 64 }, 0.1f);
            clips.Add(loop);
            Assert.AreEqual(3 * Mathf.RoundToInt(0.1f * 22050), loop.samples, "one slot per note");

            var fallback = SoundHub.AmbientLoop("default", 3, null);
            clips.Add(fallback);
            Assert.Greater(fallback.samples, 0, "no notes falls back to a default chord");
        }
    }
}

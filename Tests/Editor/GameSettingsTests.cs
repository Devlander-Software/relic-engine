using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    public class GameSettingsTests
    {
        sealed class MockInputSource : IInputSource
        {
            public readonly HashSet<KeyCode> Down = new HashSet<KeyCode>();
            public bool GetKey(KeyCode key) => false;
            public bool GetKeyDown(KeyCode key) => key != KeyCode.None && Down.Contains(key);
            public bool GetKeyUp(KeyCode key) => false;
            public float GetAxisRaw(string axisName) => 0f;
        }

        string tempPath;

        [SetUp]
        public void SetUp()
        {
            SoundHub.ResetAudioSettings();
            tempPath = Path.Combine(Path.GetTempPath(), $"relic-engine-settings-{System.Guid.NewGuid():N}.json");
        }

        [TearDown]
        public void TearDown()
        {
            SoundHub.ResetAudioSettings();
            if (!string.IsNullOrEmpty(tempPath) && File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        [Test]
        public void SaveAndLoadAndApply_RoundTripsAudioAndBindings()
        {
            var settings = new GameSettings { FilePath = tempPath };
            var bindings = new InputBindings();
            bindings.RegisterDefault("Attack", KeyCode.J, KeyCode.Space, KeyCode.JoystickButton2);
            bindings.RegisterDefault("Jump", KeyCode.K);

            SoundHub.MasterVolume = 0.8f;
            SoundHub.SfxVolume = 0.5f;
            SoundHub.MusicVolume = 0.3f;
            SoundHub.Muted = true;
            bindings.RebindPrimary("Attack", KeyCode.U);

            settings.Save(bindings);
            Assert.IsTrue(settings.Exists);

            SoundHub.ResetAudioSettings();
            bindings.ResetToDefaults();
            Assert.AreEqual("J", bindings.GetLabel("Attack"));
            Assert.IsFalse(SoundHub.Muted);

            Assert.IsTrue(settings.LoadAndApply(bindings));
            Assert.That(SoundHub.MasterVolume, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(SoundHub.SfxVolume, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(SoundHub.MusicVolume, Is.EqualTo(0.3f).Within(0.001f));
            Assert.IsTrue(SoundHub.Muted);
            Assert.AreEqual("U", bindings.GetLabel("Attack"));
            Assert.AreEqual("K", bindings.GetLabel("Jump"));
        }

        [Test]
        public void ResetToDefaults_RestoresAudioAndBindings()
        {
            var settings = new GameSettings { FilePath = tempPath };
            var bindings = new InputBindings();
            bindings.RegisterDefault("Attack", KeyCode.J);
            SoundHub.SfxVolume = 0.25f;
            SoundHub.Muted = true;
            bindings.RebindPrimary("Attack", KeyCode.P);
            settings.Save(bindings);

            settings.ResetToDefaults(bindings);
            Assert.That(SoundHub.SfxVolume, Is.EqualTo(1f).Within(0.001f));
            Assert.IsFalse(SoundHub.Muted);
            Assert.AreEqual("J", bindings.GetLabel("Attack"));

            Assert.IsTrue(settings.LoadAndApply(bindings));
            Assert.IsFalse(SoundHub.Muted);
            Assert.AreEqual("J", bindings.GetLabel("Attack"));
        }

        [Test]
        public void TryRebindFromNextKey_HandlesKeyboardGamepadAndCancel()
        {
            var mock = new MockInputSource();
            var bindings = new InputBindings(mock);
            bindings.RegisterDefault("Attack", KeyCode.J, KeyCode.Space, KeyCode.JoystickButton2);

            mock.Down.Add(KeyCode.Escape);
            Assert.IsTrue(bindings.TryRebindFromNextKey("Attack", out var cancelledKey, out bool cancelled));
            Assert.IsTrue(cancelled);
            Assert.AreEqual(KeyCode.Escape, cancelledKey);
            Assert.AreEqual("J", bindings.GetLabel("Attack"));

            mock.Down.Clear();
            mock.Down.Add(KeyCode.U);
            Assert.IsTrue(bindings.TryRebindFromNextKey("Attack", out var boundKey, out cancelled));
            Assert.IsFalse(cancelled);
            Assert.AreEqual(KeyCode.U, boundKey);
            Assert.AreEqual("U", bindings.GetLabel("Attack"));

            mock.Down.Clear();
            mock.Down.Add(KeyCode.JoystickButton3);
            Assert.IsTrue(bindings.TryRebindFromNextKey("Attack", out var padKey, out cancelled));
            Assert.IsFalse(cancelled);
            Assert.AreEqual(KeyCode.JoystickButton3, padKey);
            Assert.IsTrue(bindings.TryGet("Attack", out var b) && b.gamepadButton == KeyCode.JoystickButton3);
        }
    }
}

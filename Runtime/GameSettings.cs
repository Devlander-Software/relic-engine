using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    [Serializable]
    public sealed class GameSettingsData
    {
        public int version = 1;
        public float masterVolume = 1f;
        public float sfxVolume = 1f;
        public float musicVolume = 1f;
        public bool muted;
        public string bindingsJson = "";
    }

    /// <summary>
    /// Persistent audio and input-binding settings backed by an atomic JSON <see cref="SaveFile"/>.
    /// Captures and applies <see cref="SoundHub"/> volume/mute state and an <see cref="InputBindings"/> table.
    /// </summary>
    public sealed class GameSettings
    {
        readonly SaveFile file;

        public GameSettings(string fileName = "game-settings.json")
        {
            file = new SaveFile(string.IsNullOrWhiteSpace(fileName) ? "game-settings.json" : fileName);
        }

        public string FilePath
        {
            get => file.Path;
            set => file.Path = value;
        }

        public bool Exists => file.Exists;

        public GameSettingsData Current { get; private set; } = new GameSettingsData();

        // Reads live SoundHub levels/mute state and optional InputBindings into Current.
        public GameSettingsData Capture(InputBindings bindings = null)
        {
            Current ??= new GameSettingsData();
            Current.masterVolume = SoundHub.MasterVolume;
            Current.sfxVolume = SoundHub.SfxVolume;
            Current.musicVolume = SoundHub.MusicVolume;
            Current.muted = SoundHub.Muted;
            if (bindings != null)
            {
                Current.bindingsJson = bindings.ToJson(prettyPrint: false);
            }

            return Current;
        }

        // Applies a GameSettingsData payload to SoundHub and optionally InputBindings.
        public void Apply(GameSettingsData data, InputBindings bindings = null)
        {
            if (data == null) return;
            Current = Sanitize(data);
            SoundHub.MasterVolume = Current.masterVolume;
            SoundHub.SfxVolume = Current.sfxVolume;
            SoundHub.MusicVolume = Current.musicVolume;
            SoundHub.Muted = Current.muted;

            if (bindings != null)
            {
                if (!string.IsNullOrWhiteSpace(Current.bindingsJson))
                {
                    bindings.LoadFromJson(Current.bindingsJson);
                }
                else
                {
                    bindings.ResetToDefaults();
                }
            }
        }

        // Captures live SoundHub + InputBindings state and persists it to disk.
        public GameSettingsData Save(InputBindings bindings = null)
        {
            var data = Capture(bindings);
            file.Save(data);
            return data;
        }

        // Persists an explicit GameSettingsData payload after clamping volume fields.
        public void SaveData(GameSettingsData data)
        {
            Current = Sanitize(data ?? new GameSettingsData());
            file.Save(Current);
        }

        // Loads settings from disk (if present) and applies them to SoundHub and InputBindings.
        // Returns true if a settings file existed and was parsed.
        public bool LoadAndApply(InputBindings bindings = null)
        {
            var loaded = file.Load<GameSettingsData>();
            if (loaded == null) return false;
            Apply(loaded, bindings);
            return true;
        }

        // Restores default SoundHub audio levels and InputBindings, optionally writing the reset file.
        public void ResetToDefaults(InputBindings bindings = null, bool saveImmediately = true)
        {
            SoundHub.ResetAudioSettings();
            bindings?.ResetToDefaults();
            Current = new GameSettingsData();
            if (saveImmediately)
            {
                file.Save(Current);
            }
        }

        public void Delete()
        {
            file.Delete();
            Current = new GameSettingsData();
        }

        static GameSettingsData Sanitize(GameSettingsData src) => new GameSettingsData
        {
            version = src.version > 0 ? src.version : 1,
            masterVolume = Mathf.Clamp01(src.masterVolume),
            sfxVolume = Mathf.Clamp01(src.sfxVolume),
            musicVolume = Mathf.Clamp01(src.musicVolume),
            muted = src.muted,
            bindingsJson = src.bindingsJson ?? "",
        };
    }
}

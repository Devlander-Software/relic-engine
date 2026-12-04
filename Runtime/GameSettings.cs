using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// The settings as saved: volumes, mute and key bindings.
    /// </summary>
    [Serializable]
    public sealed class GameSettingsData
    {
        /// <summary>
        /// The settings format's version.
        /// </summary>
        public int version = 1;
        /// <summary>
        /// The overall volume, 0 to 1.
        /// </summary>
        public float masterVolume = 1f;
        /// <summary>
        /// The sound-effect volume, 0 to 1.
        /// </summary>
        public float sfxVolume = 1f;
        /// <summary>
        /// The music volume, 0 to 1.
        /// </summary>
        public float musicVolume = 1f;
        /// <summary>
        /// Whether all sound is muted.
        /// </summary>
        public bool muted;
        /// <summary>
        /// The key bindings (InputBindings.ToJson); empty keeps the defaults.
        /// </summary>
        public string bindingsJson = "";
    }

    /// <summary>
    /// Persistent audio and input-binding settings backed by an atomic JSON <see cref="SaveFile"/>.
    /// Captures and applies <see cref="SoundHub"/> volume/mute state and an <see cref="InputBindings"/> table.
    /// </summary>
    public sealed class GameSettings
    {
        readonly SaveFile file;

        /// <summary>
        /// Settings saved to fileName in Application.persistentDataPath (a blank name uses the default).
        /// </summary>
        public GameSettings(string fileName = "game-settings.json")
        {
            file = new SaveFile(string.IsNullOrWhiteSpace(fileName) ? "game-settings.json" : fileName);
        }

        /// <summary>
        /// Where the settings file is. Tests point it somewhere temporary.
        /// </summary>
        public string FilePath
        {
            get => file.Path;
            set => file.Path = value;
        }

        /// <summary>
        /// Whether there are saved settings to load.
        /// </summary>
        public bool Exists => file.Exists;

        /// <summary>
        /// The settings last applied, saved or reset (Apply, SaveData, ResetToDefaults).
        /// </summary>
        public GameSettingsData Current { get; private set; } = new GameSettingsData();

        /// <summary>
        /// Reads live SoundHub levels/mute state and optional InputBindings into Current.
        /// </summary>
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

        /// <summary>
        /// Applies a GameSettingsData payload to SoundHub and optionally InputBindings.
        /// </summary>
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

        /// <summary>
        /// Captures live SoundHub + InputBindings state and persists it to disk.
        /// </summary>
        public GameSettingsData Save(InputBindings bindings = null)
        {
            var data = Capture(bindings);
            file.Save(data);
            return data;
        }

        /// <summary>
        /// Persists an explicit GameSettingsData payload after clamping volume fields.
        /// </summary>
        public void SaveData(GameSettingsData data)
        {
            Current = Sanitize(data ?? new GameSettingsData());
            file.Save(Current);
        }

        /// <summary>
        /// Loads settings from disk (if present) and applies them to SoundHub and InputBindings. Returns true if a
        /// settings file existed and was parsed.
        /// </summary>
        public bool LoadAndApply(InputBindings bindings = null)
        {
            var loaded = file.Load<GameSettingsData>();
            if (loaded == null) return false;
            Apply(loaded, bindings);
            return true;
        }

        /// <summary>
        /// Restores default SoundHub audio levels and InputBindings, optionally writing the reset file.
        /// </summary>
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

        /// <summary>
        /// Deletes the settings file and goes back to defaults in Current.
        /// </summary>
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

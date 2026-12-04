using System;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The sample's save: the engine's part (items, the ids of opened chests and unlocked doors, the room to continue in)
    // plus one field of its own. The field names are the JSON keys.
    [Serializable]
    public class MinimalSave : AdventureSaveState
    {
        public float secondsPlayed;
    }

    // The sample's one save slot, in a file of its own (relic-engine-minimal-adventure.json in
    // Application.persistentDataPath), so it never touches your game's saves.
    public static class MinimalSaves
    {
        // The save format. Raise it, and Add a step to Migrator, when MinimalSave changes in a way that needs converting.
        public const int Version = 1;

        public static readonly SaveMigrator<MinimalSave> Migrator = new SaveMigrator<MinimalSave>(Version);

        public static SaveFile File { get; } = new SaveFile("relic-engine-minimal-adventure.json");

        public static bool Exists => File.Exists;

        // Stamps the version and writes the save (SaveFile keeps the previous one as a backup).
        public static void Save(MinimalSave save) => Migrator.Save(File, save);

        // The save, brought up to the current version, or null when there is none.
        public static MinimalSave Load() => Migrator.Load(File);

        public static void Delete() => File.Delete();
    }
}

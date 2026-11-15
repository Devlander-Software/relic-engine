using System;
using System.IO;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // One save slot as JSON. The payload type is the game's own [Serializable] class; the engine only guarantees the
    // write is atomic (a crash mid-write never leaves a half-written save).
    public sealed class SaveFile
    {
        string path;
        readonly string fileName;

        // fileName is placed in Application.persistentDataPath unless Path is set to something else (tests do).
        public SaveFile(string fileName)
        {
            this.fileName = string.IsNullOrWhiteSpace(fileName) ? "save.json" : fileName;
        }

        public string Path
        {
            get => path ??= System.IO.Path.Combine(Application.persistentDataPath, fileName);
            set => path = value;
        }

        public bool Exists => File.Exists(Path);

        public void Save<T>(T data) where T : class
        {
            string temp = Path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data, true));
            if (File.Exists(Path))
            {
                File.Delete(Path);
            }

            File.Move(temp, Path);
        }

        // Null when there is no save or it can't be read.
        public T Load<T>() where T : class
        {
            if (!Exists)
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<T>(File.ReadAllText(Path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveFile: couldn't read {Path}: {e.Message}");
                return null;
            }
        }

        public void Delete()
        {
            if (Exists)
            {
                File.Delete(Path);
            }
        }
    }

    // Where a player stood: a room cell in a world, and the position inside the room.
    [Serializable]
    public class RoomRef
    {
        public string world;
        public int x, y;          // grid cell in that world
        public Vector3 local;     // position inside the room
    }
}

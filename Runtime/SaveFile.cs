using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // One save slot as JSON. The payload type is the game's own [Serializable] class. A crash or power cut while
    // saving never loses the last good save: the new data is written to "<save>.tmp" and flushed to disk, the current
    // save is copied to "<save>.bak", and the .tmp then replaces the save in a single rename. If the save is missing
    // or unreadable, Load falls back to the .tmp and then the .bak.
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

        // The new save while it's being written. Left behind only if a save was interrupted.
        public string TempPath => Path + ".tmp";

        // The previous save, kept each time a save replaces it.
        public string BackupPath => Path + ".bak";

        // There is something to load: the save itself, or a .tmp or .bak that Load can fall back to.
        public bool Exists => File.Exists(Path) || File.Exists(TempPath) || File.Exists(BackupPath);

        public void Save<T>(T data) where T : class
        {
            WriteToDisk(TempPath, JsonUtility.ToJson(data, true));
            if (!File.Exists(Path))
            {
                File.Move(TempPath, Path);
                return;
            }

            // The save stays in place while it's copied, so there is always a complete save on disk. A save that can't
            // be read isn't copied: the older .bak is the better fallback.
            if (TryRead(Path, out T _))
            {
                File.Copy(Path, BackupPath, true);
            }

            try
            {
                File.Replace(TempPath, Path, null);   // one rename: the save is either the old file or the new one
            }
            catch (NotSupportedException)
            {
                // A file system without replace: there is a moment with no save, and Load covers it with the .tmp.
                File.Delete(Path);
                File.Move(TempPath, Path);
            }
        }

        // The save, or if it's missing or unreadable, the .tmp (newest) and then the .bak (the save before).
        // Null when none of them can be read.
        public T Load<T>() where T : class
        {
            if (TryRead(Path, out T data))
            {
                return data;
            }

            foreach (string fallback in new[] { TempPath, BackupPath })
            {
                if (TryRead(fallback, out data))
                {
                    Debug.LogWarning($"SaveFile: {Path} is missing or unreadable, so loaded {fallback} instead.");
                    return data;
                }
            }

            return null;
        }

        // Removes the save and its .tmp and .bak.
        public void Delete()
        {
            foreach (string file in new[] { Path, TempPath, BackupPath })
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
        }

        static bool TryRead<T>(string file, out T data) where T : class
        {
            data = null;
            if (!File.Exists(file))
            {
                return false;
            }

            try
            {
                data = JsonUtility.FromJson<T>(File.ReadAllText(file));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SaveFile: couldn't read {file}: {e.Message}");
                return false;
            }

            return data != null;
        }

        // Writes and flushes to disk, so a rename that follows never exposes a file whose data is still in a cache.
        static void WriteToDisk(string file, string text)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            using (var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
    }

    // Where a player stood: a room cell in a world, and the position inside the room. RoomSession makes and resolves these.
    [Serializable]
    public class RoomRef
    {
        public string world;      // the world's id (WorldDefBase.Id)
        public int x, y;          // grid cell in that world
        public Vector3 local;     // position inside the room

        public RoomRef()
        {
        }

        public RoomRef(string world, Vector2Int cell, Vector3 local)
        {
            this.world = world;
            x = cell.x;
            y = cell.y;
            this.local = local;
        }

        public Vector2Int Cell => new Vector2Int(x, y);

        public override string ToString() => $"{world} ({x},{y}) at {local}";
    }
}

using UnityEngine;

namespace Devlander.RelicEngine
{
    // The shape of a room: how many tiles across and deep, and how big a tile is in world units.
    // Rooms lie on the XZ plane (X east, Z north). A game that wants other dimensions assigns RoomGrid.Current once,
    // before any room asset is validated or built.
    public sealed class RoomGrid
    {
        public int Cols { get; }
        public int Rows { get; }
        public float TileSize { get; }
        public float RoomWidth => Cols * TileSize;
        public float RoomDepth => Rows * TileSize;

        // cols and rows must be even (at least 4) so the two doorway tiles on each edge sit exactly in the middle.
        public RoomGrid(int cols, int rows, float tileSize)
        {
            if (cols < 4 || rows < 4 || cols % 2 != 0 || rows % 2 != 0)
            {
                throw new System.ArgumentException($"Room grids need even dimensions of at least 4 (got {cols} x {rows}).");
            }

            if (tileSize <= 0f)
            {
                throw new System.ArgumentOutOfRangeException(nameof(tileSize), "Tile size must be positive.");
            }

            Cols = cols;
            Rows = rows;
            TileSize = tileSize;
        }

        // 16:9 rooms with square tiles: fills a widescreen view exactly. Use tileSize to scale to your camera.
        public static RoomGrid Widescreen(float tileSize = 1f) => new RoomGrid(32, 18, tileSize);

        static RoomGrid current = new RoomGrid(10, 8, 1.5f);

        public static RoomGrid Current
        {
            get => current;
            set => current = value ?? throw new System.ArgumentNullException(nameof(value));
        }
    }
}

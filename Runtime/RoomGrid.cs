using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// The world plane rooms lie on. XZ (the default): X east, Z north, Y up, for 3D games. XY: X east, Y north, for 2D
    /// games with a camera looking along +Z.
    /// </summary>
    public enum RoomPlane
    {
        /// <summary>
        /// X east, Z north, Y up: rooms lie on the floor of a 3D world.
        /// </summary>
        XZ,
        /// <summary>
        /// X east, Y north: rooms face a camera looking along +Z, for 2D games.
        /// </summary>
        XY,
    }

    /// <summary>
    /// The shape of a room: how many tiles across and deep, how big a tile is in world units, and which plane rooms lie
    /// on. A game that wants other dimensions assigns RoomGrid.Current once, before any room asset is validated or
    /// built. A world can have rooms of its own size (WorldDefBase.Grid); code that reads that world's rooms runs
    /// inside RoomGrid.Use.
    /// </summary>
    public sealed class RoomGrid
    {
        /// <summary>
        /// Tiles per room from west to east. Even, and at least 4.
        /// </summary>
        public int Cols { get; }
        /// <summary>
        /// Tiles per room from south to north. Even, and at least 4.
        /// </summary>
        public int Rows { get; }
        /// <summary>
        /// The size of one tile in world units.
        /// </summary>
        public float TileSize { get; }
        /// <summary>
        /// The plane rooms lie on: XZ for 3D games, XY for 2D games.
        /// </summary>
        public RoomPlane Plane { get; }
        /// <summary>
        /// West to east, in world units: Cols tiles of TileSize.
        /// </summary>
        public float RoomWidth => Cols * TileSize;

        /// <summary>
        /// North to south: along Z on the XZ plane, along Y on the XY plane.
        /// </summary>
        public float RoomDepth => Rows * TileSize;

        /// <summary>
        /// cols and rows must be even (at least 4) so the two doorway tiles on each edge sit exactly in the middle.
        /// </summary>
        public RoomGrid(int cols, int rows, float tileSize, RoomPlane plane = RoomPlane.XZ)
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
            Plane = plane;
        }

        /// <summary>
        /// A position in the room's plane, relative to its centre: east along X, north along Z (XZ) or Y (XY).
        /// </summary>
        public Vector3 OnPlane(float east, float north) =>
            Plane == RoomPlane.XY ? new Vector3(east, north, 0f) : new Vector3(east, 0f, north);

        /// <summary>
        /// How far east and north a position lies from the room's centre. The distance out of the plane is ignored.
        /// </summary>
        public Vector2 PlanePosition(Vector3 local) =>
            Plane == RoomPlane.XY ? new Vector2(local.x, local.y) : new Vector2(local.x, local.z);

        /// <summary>
        /// Out of the room's plane, toward the camera's side: up on XZ, toward -Z on XY.
        /// </summary>
        public Vector3 Normal => Plane == RoomPlane.XY ? Vector3.back : Vector3.up;

        /// <summary>
        /// The centre of tile (col, row), relative to the room's centre. col 0 is the west edge, row 0 the south edge.
        /// </summary>
        public Vector3 TileCenter(int col, int row) =>
            OnPlane((col - (Cols - 1) / 2f) * TileSize, (row - (Rows - 1) / 2f) * TileSize);

        /// <summary>
        /// The tile under a position given relative to the room's centre. False when the position is outside the room.
        /// </summary>
        public bool TryGetTile(Vector3 local, out Vector2Int cell)
        {
            Vector2 at = PlanePosition(local);
            cell = new Vector2Int(Mathf.FloorToInt(at.x / TileSize + Cols / 2f), Mathf.FloorToInt(at.y / TileSize + Rows / 2f));
            return cell.x >= 0 && cell.y >= 0 && cell.x < Cols && cell.y < Rows;
        }

        /// <summary>
        /// The middle of one edge of the room, relative to its centre.
        /// </summary>
        public Vector3 EdgeCenter(RoomDefBase.Side side) => side switch
        {
            RoomDefBase.Side.West => OnPlane(-RoomWidth / 2f, 0f),
            RoomDefBase.Side.East => OnPlane(RoomWidth / 2f, 0f),
            RoomDefBase.Side.North => OnPlane(0f, RoomDepth / 2f),
            _ => OnPlane(0f, -RoomDepth / 2f),
        };

        /// <summary>
        /// 16:9 rooms with square tiles: fills a widescreen view exactly. Use tileSize to scale to your camera.
        /// </summary>
        public static RoomGrid Widescreen(float tileSize = 1f, RoomPlane plane = RoomPlane.XZ) => new RoomGrid(32, 18, tileSize, plane);

        static RoomGrid current = new RoomGrid(10, 8, 1.5f);
        static RoomGrid scoped;

        /// <summary>
        /// The grid in use: inside a Use scope, that scope's grid; otherwise the game's grid (Default). Setting it sets
        /// the game's grid.
        /// </summary>
        public static RoomGrid Current
        {
            get => scoped ?? current;
            set => current = value ?? throw new System.ArgumentNullException(nameof(value));
        }

        /// <summary>
        /// The game's grid, outside any Use scope. Worlds without a grid of their own use it.
        /// </summary>
        public static RoomGrid Default => current;

        /// <summary>
        /// Makes grid the current one until the scope is disposed, for code that reads one world's rooms: using
        /// (RoomGrid.Use(world.Grid)) { ... } Scopes nest. A null grid leaves the current one in use.
        /// </summary>
        public static Scope Use(RoomGrid grid)
        {
            var scope = new Scope(scoped);
            if (grid != null) scoped = grid;
            return scope;
        }

        // A scope left open by an exception would carry into the next play session with domain reload off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetScope() => scoped = null;

        /// <summary>
        /// Ends a Use scope: the grid that was current before it is back.
        /// </summary>
        public readonly struct Scope : System.IDisposable
        {
            readonly RoomGrid previous;
            readonly bool started;

            internal Scope(RoomGrid previous)
            {
                this.previous = previous;
                started = true;
            }

            /// <summary>
            /// Puts back the grid that was current before the Use scope started.
            /// </summary>
            public void Dispose()
            {
                if (started) scoped = previous;
            }
        }
    }
}

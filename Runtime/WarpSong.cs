using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Implemented by world objects (statues, gates, shrines) that react when an instrument or melody is played nearby.
    /// </summary>
    public interface ISongTrigger
    {
        /// <summary>
        /// Returns true if this object reacted to the song (melodyId 0 = basic instrument tune).
        /// </summary>
        bool OnSongPlayed(IActor actor, int melodyId);
    }

    /// <summary>
    /// Finds nearby ISongTrigger components and dispatches a played song once per trigger.
    /// </summary>
    public static class SongTriggerUtility
    {
        /// <summary>
        /// Plays a song to every ISongTrigger with a collider within radius, once each. It finds 3D colliders, and 2D
        /// colliders as well when RoomGrid.Current is on the XY plane (2D games).
        /// </summary>
        /// <param name="origin">Where the song is played.</param>
        /// <param name="radius">How far it carries.</param>
        /// <param name="layerMask">Which physics layers to search.</param>
        /// <param name="actor">Who played it.</param>
        /// <param name="melodyId">Which melody; 0 is the basic instrument tune.</param>
        /// <returns>Whether anything reacted.</returns>
        public static bool TriggerNearby(Vector3 origin, float radius, int layerMask, IActor actor, int melodyId = 0)
        {
            var seen = new HashSet<ISongTrigger>();
            bool triggered = false;
            if (RoomGrid.Current.Plane == RoomPlane.XY)
            {
                foreach (var hit in Physics2D.OverlapCircleAll(origin, radius, layerMask))
                {
                    triggered |= Play(hit, seen, actor, melodyId);
                }
            }

            foreach (var hit in Physics.OverlapSphere(origin, radius, layerMask))
            {
                triggered |= Play(hit, seen, actor, melodyId);
            }

            return triggered;
        }

        // Plays to the trigger on the collider's object or a parent of it, unless it has already heard this song.
        static bool Play(Component hit, HashSet<ISongTrigger> seen, IActor actor, int melodyId)
        {
            if (hit == null) return false;
            var trigger = hit.GetComponentInParent<ISongTrigger>();
            if (trigger == null || !seen.Add(trigger)) return false;
            return trigger.OnSongPlayed(actor, melodyId);
        }
    }

    /// <summary>
    /// A named warp destination inside a world grid (such as a watcher or warp stone).
    /// </summary>
    public readonly struct WarpPoint : IEquatable<WarpPoint>
    {
        /// <summary>
        /// The point's id, "&lt;world id&gt;/&lt;room id&gt;/&lt;col&gt;,&lt;row&gt;" (MakeId); discoveries and saves
        /// use it.
        /// </summary>
        public readonly string Id;
        /// <summary>
        /// A name to show, such as the room's name.
        /// </summary>
        public readonly string DisplayName;
        /// <summary>
        /// the world's WorldDefBase.Id
        /// </summary>
        public readonly string WorldId;
        /// <summary>
        /// The room's cell in the world's grid.
        /// </summary>
        public readonly Vector2Int GridCell;
        /// <summary>
        /// The warp tile in the room (column from the west edge, row from the south edge).
        /// </summary>
        public readonly Vector2Int TileCell;
        /// <summary>
        /// Where a warp lands, relative to the room's centre.
        /// </summary>
        public readonly Vector3 LandingOffset;

        /// <summary>
        /// A warp point; see the fields for what each part is.
        /// </summary>
        public WarpPoint(string id, string displayName, string worldId, Vector2Int gridCell, Vector2Int tileCell, Vector3 landingOffset)
        {
            Id = id;
            DisplayName = displayName;
            WorldId = worldId;
            GridCell = gridCell;
            TileCell = tileCell;
            LandingOffset = landingOffset;
        }

        /// <summary>
        /// The world's id. Deprecated: use WorldId.
        /// </summary>
        [Obsolete("Use WorldId. It holds the world's WorldDefBase.Id, which is the asset name only while the world's id is blank.")]
        public string WorldName => WorldId;

        /// <summary>
        /// "&lt;world id&gt;/&lt;room id&gt;/&lt;col&gt;,&lt;row&gt;".
        /// </summary>
        public static string MakeId(string worldId, string roomId, int col, int row) =>
            $"{worldId}/{roomId}/{col},{row}";

        /// <summary>
        /// Equal when the ids are.
        /// </summary>
        public bool Equals(WarpPoint other) => string.Equals(Id, other.Id, StringComparison.Ordinal);
        /// <summary>
        /// Equal when the other is a WarpPoint with the same id.
        /// </summary>
        public override bool Equals(object obj) => obj is WarpPoint other && Equals(other);
        /// <summary>
        /// A hash of the id.
        /// </summary>
        public override int GetHashCode() => Id != null ? StringComparer.Ordinal.GetHashCode(Id) : 0;
    }

    /// <summary>
    /// Tracks all warp points in a set of worlds, which ones the player has discovered, and cycles between them.
    /// </summary>
    public class WarpRegistry
    {
        readonly List<WarpPoint> points = new List<WarpPoint>();
        readonly Dictionary<string, int> indexById = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly HashSet<string> discovered = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Every registered point, in registration order.
        /// </summary>
        public IReadOnlyList<WarpPoint> All => points;
        /// <summary>
        /// How many points are registered.
        /// </summary>
        public int Count => points.Count;
        /// <summary>
        /// The ids discovered so far, registered or not.
        /// </summary>
        public IEnumerable<string> DiscoveredIds => discovered;

        /// <summary>
        /// How many registered points have been discovered.
        /// </summary>
        public int DiscoveredCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    if (discovered.Contains(points[i].Id)) count++;
                }

                return count;
            }
        }

        /// <summary>
        /// Forgets every point and every discovery.
        /// </summary>
        public void Clear()
        {
            points.Clear();
            indexById.Clear();
            discovered.Clear();
        }

        /// <summary>
        /// Forgets the discoveries, keeping the points (a new game).
        /// </summary>
        public void ClearDiscovered() => discovered.Clear();

        /// <summary>
        /// Adds a point, or replaces the one with the same id. Throws for an empty id.
        /// </summary>
        public void Register(WarpPoint point)
        {
            if (string.IsNullOrEmpty(point.Id))
            {
                throw new ArgumentException("WarpPoint.Id cannot be null or empty.", nameof(point));
            }

            if (indexById.TryGetValue(point.Id, out int existing))
            {
                points[existing] = point;
                return;
            }

            indexById[point.Id] = points.Count;
            points.Add(point);
        }

        /// <summary>
        /// Scans rooms across linked worlds for tiles matching warpTile and registers each as a WarpPoint.
        /// </summary>
        public int RegisterFromWorlds(
            IEnumerable<WorldDefBase> worlds,
            char warpTile,
            Func<RoomDefBase, int, int, Vector3> landingOffsetSelector)
        {
            if (worlds == null) return 0;
            int added = 0;
            foreach (var world in worlds)
            {
                if (world == null) continue;
                using var scope = RoomGrid.Use(world.Grid);
                var grid = RoomGrid.Current;
                for (int x = 0; x < world.width; x++)
                {
                    for (int y = 0; y < world.height; y++)
                    {
                        var room = world.GetRoom(x, y);
                        if (room == null || room.Validate().Count > 0) continue;   // a broken layout can't be read tile by tile
                        for (int c = 0; c < grid.Cols; c++)
                        {
                            for (int r = 0; r < grid.Rows; r++)
                            {
                                if (room.At(c, r) != warpTile) continue;
                                string id = WarpPoint.MakeId(world.Id, room.Id, c, r);
                                Vector3 landing = landingOffsetSelector != null ? landingOffsetSelector(room, c, r) : Vector3.zero;
                                Register(new WarpPoint(id, room.name, world.Id, new Vector2Int(x, y), new Vector2Int(c, r), landing));
                                added++;
                            }
                        }
                    }
                }
            }

            return added;
        }

        /// <summary>
        /// Marks a point discovered. True when it wasn't before.
        /// </summary>
        public bool Discover(string id) => !string.IsNullOrEmpty(id) && discovered.Add(id);

        /// <summary>
        /// Discovers every point in a room. Returns how many were new.
        /// </summary>
        public int DiscoverInRoom(string worldId, int gridX, int gridY)
        {
            if (string.IsNullOrEmpty(worldId)) return 0;
            int newly = 0;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (p.WorldId == worldId && p.GridCell.x == gridX && p.GridCell.y == gridY && discovered.Add(p.Id))
                {
                    newly++;
                }
            }

            return newly;
        }

        /// <summary>
        /// Whether a point has been discovered.
        /// </summary>
        public bool IsDiscovered(string id) => !string.IsNullOrEmpty(id) && discovered.Contains(id);

        /// <summary>
        /// The registered point with this id, if there is one.
        /// </summary>
        public bool TryGet(string id, out WarpPoint point)
        {
            if (!string.IsNullOrEmpty(id) && indexById.TryGetValue(id, out int idx))
            {
                point = points[idx];
                return true;
            }

            point = default;
            return false;
        }

        /// <summary>
        /// The first registered point in a room, if there is one.
        /// </summary>
        public bool TryGetInRoom(string worldId, int gridX, int gridY, out WarpPoint point)
        {
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (p.WorldId == worldId && p.GridCell.x == gridX && p.GridCell.y == gridY)
                {
                    point = p;
                    return true;
                }
            }

            point = default;
            return false;
        }

        /// <summary>
        /// The discovered points, in registration order.
        /// </summary>
        public List<WarpPoint> GetDiscovered()
        {
            var result = new List<WarpPoint>();
            for (int i = 0; i < points.Count; i++)
            {
                if (discovered.Contains(points[i].Id)) result.Add(points[i]);
            }

            return result;
        }

        /// <summary>
        /// Cycles to the next discovered warp point after the current room, or returns the first discovered point if
        /// outside a warp room.
        /// </summary>
        public bool TryGetNextDiscovered(string currentWorldId, Vector2Int currentGridCell, out WarpPoint next)
        {
            var list = GetDiscovered();
            if (list.Count == 0)
            {
                next = default;
                return false;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].WorldId == currentWorldId && list[i].GridCell == currentGridCell)
                {
                    next = list[(i + 1) % list.Count];
                    return true;
                }
            }

            next = list[0];
            return true;
        }

        /// <summary>
        /// Writes the discovered warp points into a save (AdventureSaveState.warps), in the order they were registered.
        /// An id discovered without a registered point isn't written.
        /// </summary>
        public void CaptureState(AdventureSaveState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.warps = new List<string>();
            for (int i = 0; i < points.Count; i++)
            {
                if (discovered.Contains(points[i].Id)) state.warps.Add(points[i].Id);
            }
        }

        /// <summary>
        /// Replaces what has been discovered with the warp points a save lists, and returns how many it restored.
        /// Register the points first: an id with no registered point (its room or world was removed since the save) is
        /// skipped.
        /// </summary>
        public int RestoreState(AdventureSaveState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            discovered.Clear();
            if (state.warps == null) return 0;
            int restored = 0;
            foreach (var id in state.warps)
            {
                if (!string.IsNullOrEmpty(id) && indexById.ContainsKey(id) && discovered.Add(id)) restored++;
            }

            return restored;
        }

        /// <summary>
        /// Replaces the discoveries with these ids, registered or not. RestoreState is the save-model version, which
        /// keeps only registered ids.
        /// </summary>
        public void RestoreDiscovered(IEnumerable<string> ids)
        {
            discovered.Clear();
            if (ids == null) return;
            foreach (var id in ids)
            {
                if (!string.IsNullOrEmpty(id)) discovered.Add(id);
            }
        }
    }
}

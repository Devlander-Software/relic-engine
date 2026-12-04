using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Builds one room's content. The session creates the room's root GameObject at the room's centre and calls Build
    /// while the root is active, then deactivates the root; it is activated again whenever the room is entered.
    /// </summary>
    public interface IRoomFactory
    {
        /// <summary>
        /// Builds a room's objects under room.Root, which already sits at the room's centre. RoomGrid.Current is the
        /// room's world grid while this runs.
        /// </summary>
        void Build(RoomInstance room);
    }

    /// <summary>
    /// Tuning for a RoomSession: where actors arrive, where worlds sit, and how long a slide keeps the old room.
    /// </summary>
    [Serializable]
    public class RoomSessionSettings
    {
        /// <summary>
        /// How far inside a room an actor arrives after crossing an edge, in world units (1.2 tiles of the default
        /// grid).
        /// </summary>
        public float EntryInset = 1.8f;
        /// <summary>
        /// Where worlds sit: world i's start room is centred on i x WorldOffset. Keep it larger than any world.
        /// </summary>
        public Vector3 WorldOffset = new Vector3(0f, 0f, 1000f);
        /// <summary>
        /// How long a room left by a slide stays active when the session has no CameraRig. With a rig, the rig's
        /// SlideTime is used, so the room disappears as the camera arrives.
        /// </summary>
        public float SlideTime = 0.35f;
    }

    /// <summary>
    /// One built room: its data, where it sits and its root GameObject.
    /// </summary>
    public sealed class RoomInstance
    {
        /// <summary>
        /// The world the room belongs to.
        /// </summary>
        public WorldDefBase World { get; }
        /// <summary>
        /// The room's data.
        /// </summary>
        public RoomDefBase Def { get; }
        /// <summary>
        /// grid cell in World
        /// </summary>
        public Vector2Int Cell { get; }
        /// <summary>
        /// world position of the room's centre
        /// </summary>
        public Vector3 Center { get; }
        /// <summary>
        /// The room's root GameObject, at Center. It is active only while the room is current or being slid away from.
        /// </summary>
        public GameObject Root { get; }

        internal RoomInstance(WorldDefBase world, RoomDefBase def, Vector2Int cell, Vector3 center, GameObject root)
        {
            World = world;
            Def = def;
            Cell = cell;
            Center = center;
            Root = root;
        }

        /// <summary>
        /// A save reference to a spot in this room (local is relative to Center).
        /// </summary>
        public RoomRef ToRef(Vector3 local) => new RoomRef(World.Id, Cell, local);

        /// <summary>
        /// "&lt;world&gt;/&lt;room&gt; (x,y)", for logs.
        /// </summary>
        public override string ToString() => $"{World.name}/{Def.name} ({Cell.x},{Cell.y})";
    }

    /// <summary>
    /// An actor crossing a room edge: the side crossed, the room beyond, and where to arrive in it (relative to its
    /// centre).
    /// </summary>
    public readonly struct RoomExit
    {
        /// <summary>
        /// The edge crossed.
        /// </summary>
        public readonly RoomDefBase.Side Side;
        /// <summary>
        /// The room beyond the edge.
        /// </summary>
        public readonly RoomInstance Room;
        /// <summary>
        /// Where to arrive in Room, relative to its centre: the crossing point carried over the edge and EntryInset
        /// inside.
        /// </summary>
        public readonly Vector3 Entry;

        /// <summary>
        /// An exit across side into room, arriving at entry.
        /// </summary>
        public RoomExit(RoomDefBase.Side side, RoomInstance room, Vector3 entry)
        {
            Side = side;
            Room = room;
            Entry = entry;
        }
    }

    /// <summary>
    /// The room-by-room loop of an adventure. Build makes every room of a set of worlds up front through an
    /// IRoomFactory, all inactive. One room is current: entering a room activates it, moves the CameraRig (a slide for
    /// an edge crossing, a snap otherwise, with the room's side-view pitch) and raises RoomEntered, where the game
    /// moves its actor and handles lighting, music, saving and visit tracking. A room left by a slide stays active
    /// until the slide is over, so call Tick every frame. Stairs down go to the start room of the current room's
    /// stairsTo world and remember where the actor stood; stairs up go back there. The way back up always leads out of
    /// the current world: entering another world any other way, such as a warp, forgets the flights of stairs that no
    /// longer apply. Geometry comes from each world's grid (WorldDefBase.Grid: its own, or RoomGrid.Current), so set
    /// RoomGrid.Current before Build. Rooms lie on its plane (XZ, or XY); each world's start room is centred on that
    /// world's origin (see RoomSessionSettings.WorldOffset). While the session builds a room, enters it and raises
    /// RoomEntered, RoomGrid.Current is that room's world's grid; elsewhere, read CurrentGrid.
    /// </summary>
    public sealed class RoomSession
    {
        readonly IRoomFactory factory;
        readonly List<WorldDefBase> worlds = new List<WorldDefBase>();
        readonly Dictionary<WorldDefBase, RoomInstance[,]> rooms = new Dictionary<WorldDefBase, RoomInstance[,]>();
        readonly Stack<(RoomInstance room, Vector3 local)> stairsBack = new Stack<(RoomInstance, Vector3)>();
        float leaveTimer;

        /// <summary>
        /// A session that builds rooms through factory.
        /// </summary>
        /// <param name="factory">Builds each room's objects.</param>
        /// <param name="cameraRig">Slides or snaps to each room entered. Optional.</param>
        /// <param name="settings">Entry inset, world offset and slide time. Optional: defaults when null.</param>
        public RoomSession(IRoomFactory factory, CameraRig cameraRig = null, RoomSessionSettings settings = null)
        {
            this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
            CameraRig = cameraRig;
            Settings = settings ?? new RoomSessionSettings();
        }

        /// <summary>
        /// The settings the session was made with.
        /// </summary>
        public RoomSessionSettings Settings { get; }

        /// <summary>
        /// Moved to every room entered. Optional: without one, move your camera in RoomEntered.
        /// </summary>
        public CameraRig CameraRig { get; set; }

        /// <summary>
        /// After a room is entered: the room left (null the first time; the same room when re-entering it) and the room
        /// entered. Current and EntryLocal are already set. Don't enter another room from a handler.
        /// </summary>
        public event Action<RoomInstance, RoomInstance> RoomEntered;

        /// <summary>
        /// The room the actor is in, or null before the first room is entered.
        /// </summary>
        public RoomInstance Current { get; private set; }

        /// <summary>
        /// The room the camera is sliding away from. It stays active until the slide is over.
        /// </summary>
        public RoomInstance Leaving { get; private set; }

        /// <summary>
        /// Whether a slide is under way, with the room left still showing.
        /// </summary>
        public bool Transitioning => Leaving != null;

        /// <summary>
        /// The grid of the current room's world (RoomGrid.Current before any room is entered).
        /// </summary>
        public RoomGrid CurrentGrid => Current != null ? Current.World.Grid : RoomGrid.Current;

        /// <summary>
        /// Where the actor arrived in the current room, relative to its centre: worth saving, and a fair retry spot.
        /// </summary>
        public Vector3 EntryLocal { get; private set; }

        /// <summary>
        /// Where the actor arrived in the current room, in world space.
        /// </summary>
        public Vector3 EntryPosition => Current != null ? Current.Center + EntryLocal : EntryLocal;

        /// <summary>
        /// How many flights of stairs lead back up.
        /// </summary>
        public int StairsDepth => stairsBack.Count;

        /// <summary>
        /// The built worlds, in build order.
        /// </summary>
        public IReadOnlyList<WorldDefBase> Worlds => worlds;

        /// <summary>
        /// Every built room of every built world, world by world.
        /// </summary>
        public IEnumerable<RoomInstance> AllRooms
        {
            get
            {
                foreach (var world in worlds)
                {
                    foreach (var room in rooms[world])
                    {
                        if (room != null) yield return room;
                    }
                }
            }
        }

        float SlideTime => CameraRig != null ? CameraRig.SlideTime : Settings.SlideTime;

        /// <summary>
        /// Builds a world and every world its stairs lead to.
        /// </summary>
        public void Build(WorldDefBase world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            Build(world.LinkedWorlds());
        }

        /// <summary>
        /// Builds every room of these worlds, replacing anything built before. Null worlds, repeats and empty cells are
        /// skipped, and a world whose rooms array doesn't match its size builds no rooms.
        /// </summary>
        public void Build(IEnumerable<WorldDefBase> toBuild)
        {
            if (toBuild == null) throw new ArgumentNullException(nameof(toBuild));
            Clear();
            foreach (var world in toBuild)
            {
                if (world == null || rooms.ContainsKey(world)) continue;

                var origin = Settings.WorldOffset * worlds.Count;
                var cells = new RoomInstance[Mathf.Max(0, world.width), Mathf.Max(0, world.height)];
                worlds.Add(world);
                rooms[world] = cells;
                using (RoomGrid.Use(world.Grid))
                {
                    var grid = RoomGrid.Current;
                    for (int x = 0; x < world.width; x++)
                    {
                        for (int y = 0; y < world.height; y++)
                        {
                            var def = world.GetRoom(x, y);
                            if (def == null) continue;

                            var center = origin + grid.OnPlane((x - world.start.x) * grid.RoomWidth, (y - world.start.y) * grid.RoomDepth);
                            var root = new GameObject($"Room {def.name}");
                            root.transform.position = center;
                            var room = new RoomInstance(world, def, new Vector2Int(x, y), center, root);
                            cells[x, y] = room;
                            factory.Build(room);
                            root.SetActive(false);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Destroys every built room and forgets the current room and the stairs.
        /// </summary>
        public void Clear()
        {
            foreach (var room in AllRooms)
            {
                if (room.Root == null) continue;
                if (Application.isPlaying) Object.Destroy(room.Root);
                else Object.DestroyImmediate(room.Root);
            }

            worlds.Clear();
            rooms.Clear();
            stairsBack.Clear();
            Current = null;
            Leaving = null;
            EntryLocal = Vector3.zero;
            leaveTimer = 0f;
        }

        /// <summary>
        /// The room built at a cell of a world, or null.
        /// </summary>
        public RoomInstance GetRoom(WorldDefBase world, Vector2Int cell) =>
            world != null && rooms.TryGetValue(world, out var cells) && cell.x >= 0 && cell.y >= 0 &&
            cell.x < cells.GetLength(0) && cell.y < cells.GetLength(1)
                ? cells[cell.x, cell.y]
                : null;

        /// <summary>
        /// A world's start room (WorldDefBase.start), or null if it wasn't built.
        /// </summary>
        public RoomInstance StartRoom(WorldDefBase world) => world != null ? GetRoom(world, world.start) : null;

        /// <summary>
        /// Where an actor starts in a world, relative to its start room's centre: the player start tile (P), or the
        /// centre.
        /// </summary>
        public Vector3 StartSpot(WorldDefBase world)
        {
            var def = world != null ? world.GetRoom(world.start.x, world.start.y) : null;
            using (RoomGrid.Use(world != null ? world.Grid : null))
            {
                return def != null && Fits(def) && def.TryFindStart(out var cell) ? RoomGrid.Current.TileCenter(cell.x, cell.y) : Vector3.zero;
            }
        }

        /// <summary>
        /// The built world with this id (WorldDefBase.Id, the asset name while the world's id is blank), or null.
        /// </summary>
        public WorldDefBase FindWorld(string id)
        {
            foreach (var world in worlds)
            {
                if (world != null && world.Id == id) return world;
            }

            return null;
        }

        /// <summary>
        /// Enters a room with the actor at local (relative to the room's centre). A slide keeps the room being left
        /// active while the camera moves; otherwise it is deactivated at once.
        /// </summary>
        public void Enter(RoomInstance room, Vector3 local, bool slide = true)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));

            var previous = Current;

            // A room still showing from the last slide is put away now, unless it's the one coming back into view.
            if (Leaving != null && Leaving != room) Hide(Leaving);
            Leaving = null;

            if (previous != null && previous != room)
            {
                if (slide && SlideTime > 0f)
                {
                    Leaving = previous;
                    leaveTimer = SlideTime;
                }
                else
                {
                    Hide(previous);
                }
            }

            Current = room;
            EntryLocal = local;
            if (room.Root != null) room.Root.SetActive(true);
            ForgetStairsOutside(room.World);

            using (RoomGrid.Use(room.World.Grid))
            {
                if (CameraRig != null)
                {
                    if (slide) CameraRig.SlideTo(room.Center, room.Def.sideView);
                    else CameraRig.Snap(room.Center, room.Def.sideView);
                }

                RoomEntered?.Invoke(previous, room);
            }
        }

        /// <summary>
        /// Call every frame with the frame time: deactivates the room being left once the slide is over.
        /// </summary>
        public void Tick(float dt)
        {
            if (Leaving == null) return;
            leaveTimer -= dt;
            if (leaveTimer > 0f) return;
            Hide(Leaving);
            Leaving = null;
        }

        /// <summary>
        /// Whether a world position has crossed an edge of the current room into a built neighbour. Entry is the
        /// crossing point carried over the edge and EntryInset inside the neighbour. Off the map or into an empty cell,
        /// false. The room's tiles cover [-half, +half) on each axis (RoomGrid.TryGetTile), so a position exactly on
        /// the east or north edge has already crossed it, and one exactly on the west or south edge is still on the
        /// first tile.
        /// </summary>
        public bool TryFindExit(Vector3 position, out RoomExit exit)
        {
            exit = default;
            if (Current == null) return false;

            var grid = Current.World.Grid;
            Vector2 local = grid.PlanePosition(position - Current.Center);   // x east, y north
            float halfW = grid.RoomWidth / 2f;
            float halfD = grid.RoomDepth / 2f;
            float inset = Settings.EntryInset;

            RoomDefBase.Side side;
            Vector3 entry;
            if (local.x < -halfW) { side = RoomDefBase.Side.West; entry = grid.OnPlane(halfW - inset, local.y); }
            else if (local.x >= halfW) { side = RoomDefBase.Side.East; entry = grid.OnPlane(-halfW + inset, local.y); }
            else if (local.y >= halfD) { side = RoomDefBase.Side.North; entry = grid.OnPlane(local.x, -halfD + inset); }
            else if (local.y < -halfD) { side = RoomDefBase.Side.South; entry = grid.OnPlane(local.x, halfD - inset); }
            else return false;

            var next = GetRoom(Current.World, Current.Cell + WorldDefBase.Step(side));
            if (next == null) return false;

            exit = new RoomExit(side, next, entry);
            return true;
        }

        /// <summary>
        /// Slides into the neighbouring room if a world position has crossed an edge into one.
        /// </summary>
        public bool TakeExit(Vector3 position)
        {
            if (!TryFindExit(position, out var exit)) return false;
            Enter(exit.Room, exit.Entry, slide: true);
            return true;
        }

        /// <summary>
        /// Takes the current room's stairs down to its stairsTo world's start room, remembering the actor's position
        /// for the way back. False if the room has no stairs or their world has no start room built.
        /// </summary>
        public bool TakeStairsDown(Vector3 position)
        {
            var target = Current != null ? Current.Def.stairsTo : null;
            var start = StartRoom(target);
            if (start == null) return false;

            stairsBack.Push((Current, position - Current.Center));
            Enter(start, StartSpot(target), slide: false);
            return true;
        }

        /// <summary>
        /// Goes back up the last stairs taken down, to where the actor stood. False if there are none.
        /// </summary>
        public bool TakeStairsUp()
        {
            if (stairsBack.Count == 0) return false;
            var (room, local) = stairsBack.Pop();
            Enter(room, local, slide: false);
            return true;
        }

        /// <summary>
        /// Forgets every flight of stairs back up.
        /// </summary>
        public void ClearStairs() => stairsBack.Clear();

        /// <summary>
        /// Snaps to a room cell of a world, with the actor at local. False, with a warning, if no room was built there.
        /// </summary>
        public bool WarpTo(WorldDefBase world, Vector2Int cell, Vector3 local)
        {
            var room = GetRoom(world, cell);
            if (room == null)
            {
                Debug.LogWarning($"RoomSession: no room at ({cell.x},{cell.y}) in {(world != null ? world.name : "a missing world")}.");
                return false;
            }

            Enter(room, local, slide: false);
            return true;
        }

        /// <summary>
        /// Snaps to a warp point from a WarpRegistry, landing at its LandingOffset.
        /// </summary>
        public bool WarpTo(WarpPoint point) => WarpTo(FindWorld(point.WorldId), point.GridCell, point.LandingOffset);

        /// <summary>
        /// Snaps to a world's start room, at its player start.
        /// </summary>
        public bool WarpToStart(WorldDefBase world) => WarpTo(world, world != null ? world.start : default, StartSpot(world));

        /// <summary>
        /// The current room and the actor's entry spot, for a save. Null before any room is entered.
        /// </summary>
        public RoomRef CurrentRef() => Current?.ToRef(EntryLocal);

        /// <summary>
        /// The built room a saved reference points at.
        /// </summary>
        public bool TryResolve(RoomRef saved, out RoomInstance room)
        {
            room = saved != null ? GetRoom(FindWorld(saved.world), saved.Cell) : null;
            return room != null;
        }

        /// <summary>
        /// Snaps to a saved spot. False if no built room matches it.
        /// </summary>
        public bool TryEnter(RoomRef saved)
        {
            if (!TryResolve(saved, out var room)) return false;
            Enter(room, saved.local, slide: false);
            return true;
        }

        /// <summary>
        /// The flights of stairs back up, for a save: outermost first.
        /// </summary>
        public List<RoomRef> SaveStairs()
        {
            var back = stairsBack.ToArray();   // innermost first
            var refs = new List<RoomRef>(back.Length);
            for (int i = back.Length - 1; i >= 0; i--)
            {
                refs.Add(back[i].room.ToRef(back[i].local));
            }

            return refs;
        }

        /// <summary>
        /// Replaces the flights of stairs back up with saved ones (outermost first). Rooms that no longer exist are
        /// skipped.
        /// </summary>
        public void RestoreStairs(IEnumerable<RoomRef> saved)
        {
            stairsBack.Clear();
            if (saved == null) return;
            foreach (var r in saved)
            {
                if (TryResolve(r, out var room)) stairsBack.Push((room, r.local));
            }
        }

        /// <summary>
        /// Calls restore once for each dug cell (PersistentIds.ForDug) among doneIds that lies in a built room, with
        /// that room and the cell, so a game can draw its holes again after loading. Other ids, rooms that weren't
        /// built and cells outside the room's grid are skipped. Returns how many cells it restored.
        /// </summary>
        public int RestoreDug(IEnumerable<string> doneIds, Action<RoomInstance, Vector2Int> restore)
        {
            if (restore == null) throw new ArgumentNullException(nameof(restore));
            if (doneIds == null) return 0;

            var byId = new Dictionary<string, RoomInstance>(StringComparer.Ordinal);
            foreach (var room in AllRooms) byId[PersistentIds.ForRoom(room.World, room.Def)] = room;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            int restored = 0;
            foreach (var id in doneIds)
            {
                if (!PersistentIds.TryParseDug(id, out string roomId, out var cell)) continue;
                if (!byId.TryGetValue(roomId, out var room)) continue;
                var grid = room.World.Grid;
                if (cell.x >= grid.Cols || cell.y >= grid.Rows) continue;
                if (!seen.Add(PersistentIds.ForDug(roomId, cell.x, cell.y))) continue;   // once per cell
                restore(room, cell);
                restored++;
            }

            return restored;
        }

        /// <summary>
        /// The current room's tile cell under a world position. False outside the room, or before any room is entered.
        /// </summary>
        public bool TryGetTile(Vector3 position, out Vector2Int cell)
        {
            cell = default;
            return Current != null && Current.World.Grid.TryGetTile(position - Current.Center, out cell);
        }

        /// <summary>
        /// The current room's tile under a world position: a wall outside the room.
        /// </summary>
        public char TileAt(Vector3 position)
        {
            if (!TryGetTile(position, out var cell)) return RoomDefBase.Wall;
            using (RoomGrid.Use(Current.World.Grid))
            {
                return Fits(Current.Def) ? Current.Def.At(cell.x, cell.y) : RoomDefBase.Wall;
            }
        }

        // Drops the flights of stairs back up that can't lead out of this world. The innermost flight left must be the
        // one that came down into it. Stairs keep this true already, so this only trims after a warp to another world.
        void ForgetStairsOutside(WorldDefBase world)
        {
            while (stairsBack.Count > 0 && stairsBack.Peek().room.Def.stairsTo != world)
            {
                stairsBack.Pop();
            }
        }

        static void Hide(RoomInstance room)
        {
            if (room.Root != null) room.Root.SetActive(false);
        }

        // The room's rows match RoomGrid.Current, so its tiles can be read.
        static bool Fits(RoomDefBase def)
        {
            var grid = RoomGrid.Current;
            if (def.rows == null || def.rows.Length != grid.Rows) return false;
            foreach (var row in def.rows)
            {
                if (row == null || row.Length != grid.Cols) return false;
            }

            return true;
        }
    }
}

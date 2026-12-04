using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// What a door is: Locked (a key opens it for good), Boss (the boss key opens it for good) or Shutter (open and
    /// closed by the room's puzzle).
    /// </summary>
    public enum DoorKind { Locked, Boss, Shutter }

    /// <summary>
    /// What a door needs from the game around it.
    /// </summary>
    public interface IDoorHost
    {
        /// <summary>
        /// The HUD hint for a door of this kind, such as "E: Unlock" or "Locked: find the key".
        /// </summary>
        string PromptFor(DoorKind kind);

        /// <summary>
        /// Shutters: true while the player is in this room and it isn't solved yet.
        /// </summary>
        bool IsShutterClosed(Transform roomRoot);

        /// <summary>
        /// Locked and boss doors: try to open (spend a key, check for one). Show your own message and sound on failure.
        /// </summary>
        bool TryUnlock(DoorKind kind);

        /// <summary>
        /// Shutter moved: closed = true when it just shut.
        /// </summary>
        void ShutterMoved(Door door, bool closed);

        /// <summary>
        /// A locked or boss door has just opened for good.
        /// </summary>
        void Opened(Door door);
    }

    /// <summary>
    /// Implemented by any puzzle object in a room (torch, eye switch, pressure plate, etc.) whose state must be
    /// satisfied before a room's Shutter doors can open.
    /// </summary>
    public interface IRoomRequirement
    {
        /// <summary>
        /// Whether this requirement is met.
        /// </summary>
        bool IsSatisfied { get; }
    }

    /// <summary>
    /// Base class for a one-way puzzle trigger (e.g. a torch that lights or an eye switch that wakes) that satisfies an
    /// IRoomRequirement once triggered.
    /// </summary>
    public abstract class PuzzleTriggerBase : MonoBehaviour, IRoomRequirement
    {
        /// <summary>
        /// Whether it has been activated.
        /// </summary>
        public bool Triggered { get; private set; }
        /// <summary>
        /// Met once triggered.
        /// </summary>
        public virtual bool IsSatisfied => Triggered;

        /// <summary>
        /// Triggers it once and calls OnActivated. False when it was already triggered.
        /// </summary>
        public bool Activate()
        {
            if (Triggered)
            {
                return false;
            }

            Triggered = true;
            OnActivated();
            return true;
        }

        protected abstract void OnActivated();
    }

    /// <summary>
    /// Marker interface and base component for a grapple / hookshot anchor post.
    /// </summary>
    public interface IHookTarget
    {
        /// <summary>
        /// Where the anchor is. MonoBehaviours provide this already.
        /// </summary>
        Transform transform { get; }
    }

    /// <summary>
    /// A post a grappling hook can catch on. Derive from it for your hook posts.
    /// </summary>
    public abstract class HookPostBase : MonoBehaviour, IHookTarget
    {
    }

    /// <summary>
    /// Helper for evaluating whether all IRoomRequirement components under a room root are satisfied.
    /// </summary>
    public static class RoomPuzzle
    {
        /// <summary>
        /// Whether every IRoomRequirement under a room's root is satisfied. True for a null root or a room with none.
        /// </summary>
        public static bool AllRequirementsMet(Transform roomRoot)
        {
            if (roomRoot == null) return true;
            foreach (var req in roomRoot.GetComponentsInChildren<IRoomRequirement>())
            {
                if (!req.IsSatisfied) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Everything a game needs to dress a door.
    /// </summary>
    public sealed class DoorBuild
    {
        /// <summary>
        /// Add the door's visuals under this.
        /// </summary>
        public Transform Model;
        /// <summary>
        /// The door's kind.
        /// </summary>
        public DoorKind Kind;
        /// <summary>
        /// the doorway is on the west or east edge
        /// </summary>
        public bool WestEast;
        /// <summary>
        /// -1 on the west/south side, +1 on the east/north side
        /// </summary>
        public float Sign;
        /// <summary>
        /// collider size
        /// </summary>
        public Vector3 Size;
        /// <summary>
        /// How deep the door is across the edge (Door.Thickness).
        /// </summary>
        public float Thickness;
        /// <summary>
        /// The grid's tile size.
        /// </summary>
        public float TileSize;
        /// <summary>
        /// XZ: the door stands on the floor; XY: it lies in the room's plane
        /// </summary>
        public RoomPlane Plane;
    }

    /// <summary>
    /// A door filling one doorway (both tiles). It sits on the outer part of the edge tiles. Locked: interact to spend
    /// a key and open it for good. Boss: interact with the boss key to open it for good. Shutter: closed while the
    /// player is in its room and the room isn't solved; open otherwise.
    /// </summary>
    public class Door : MonoBehaviour, IInteractable, IPrompt
    {
        /// <summary>
        /// How deep a door is across the edge, in world units.
        /// </summary>
        public const float Thickness = 1.0f;

        /// <summary>
        /// The door's kind.
        /// </summary>
        public DoorKind Kind;
        /// <summary>
        /// Whether it blocks the doorway. Locked and boss doors stay closed until opened (then they're gone); shutters
        /// follow the room's puzzle.
        /// </summary>
        public bool Closed { get; private set; } = true;
        /// <summary>
        /// The host's prompt for this kind of door.
        /// </summary>
        public string Prompt => host?.PromptFor(Kind);

        /// <summary>
        /// The plane of the room the door was made for (RoomGrid.Current when Create ran).
        /// </summary>
        public RoomPlane Plane { get; private set; }

        IDoorHost host;
        Transform roomRoot;
        BoxCollider box;       // XZ
        BoxCollider2D box2D;   // XY
        Transform model;
        Vector3 outward;   // XY only: out of the room, across the edge

        /// <summary>
        /// layer: the physics layer for the collider. build: adds the visuals under DoorBuild.Model. The kind of door a
        /// doorway tile stands for: L locked, B boss, S shutter. False for any other tile.
        /// </summary>
        public static bool TryGetKind(char tile, out DoorKind kind)
        {
            switch (tile)
            {
                case RoomDefBase.LockedDoor: kind = DoorKind.Locked; return true;
                case RoomDefBase.BossDoor: kind = DoorKind.Boss; return true;
                case RoomDefBase.Shutter: kind = DoorKind.Shutter; return true;
                default: kind = default; return false;
            }
        }

        /// <summary>
        /// Makes a door filling one doorway of a room at RoomGrid.Current: a 3D collider standing on the floor on XZ,
        /// or a BoxCollider2D in the room's plane on XY.
        /// </summary>
        /// <param name="roomRoot">The room's root, at its centre.</param>
        /// <param name="kind">Locked, Boss or Shutter.</param>
        /// <param name="side">Which edge's doorway.</param>
        /// <param name="host">What the door asks of the game.</param>
        /// <param name="layer">The physics layer for the collider.</param>
        /// <param name="build">Adds the visuals under DoorBuild.Model. Optional.</param>
        /// <returns>The door; RoomBuildPipeline gives locked and boss doors a Persistent.</returns>
        public static Door Create(Transform roomRoot, DoorKind kind, RoomDefBase.Side side, IDoorHost host, int layer, Action<DoorBuild> build)
        {
            var grid = RoomGrid.Current;
            float tile = grid.TileSize;
            bool westEast = side == RoomDefBase.Side.West || side == RoomDefBase.Side.East;
            float sign = side == RoomDefBase.Side.West || side == RoomDefBase.Side.South ? -1f : 1f;
            float edge = (westEast ? grid.RoomWidth : grid.RoomDepth) / 2f - Thickness / 2f;
            bool flat = grid.Plane == RoomPlane.XY;

            // On XZ the door stands a tile tall on the floor, with a 3D collider. On XY it lies in the room's plane with a 2D
            // collider over the doorway; DoorBuild.Size still reaches a tile toward the camera, for dressing models.
            Vector3 localPos, size, center;
            if (flat)
            {
                localPos = westEast ? new Vector3(sign * edge, 0f, 0f) : new Vector3(0f, sign * edge, 0f);
                size = westEast ? new Vector3(Thickness, tile * 2f, tile) : new Vector3(tile * 2f, Thickness, tile);
                center = new Vector3(0f, 0f, -tile / 2f);
            }
            else
            {
                localPos = westEast ? new Vector3(sign * edge, 0f, 0f) : new Vector3(0f, 0f, sign * edge);
                size = westEast ? new Vector3(Thickness, tile, tile * 2f) : new Vector3(tile * 2f, tile, Thickness);
                center = new Vector3(0f, tile / 2f, 0f);
            }

            var go = new GameObject($"{kind} Door") { layer = layer };
            go.transform.SetParent(roomRoot, false);
            go.transform.localPosition = localPos;
            BoxCollider box = null;
            BoxCollider2D box2D = null;
            if (flat)
            {
                box2D = go.AddComponent<BoxCollider2D>();
                box2D.size = new Vector2(size.x, size.y);
            }
            else
            {
                box = go.AddComponent<BoxCollider>();
                box.center = center;
                box.size = size;
            }

            var model = new GameObject("Model").transform;
            model.SetParent(go.transform, false);
            build?.Invoke(new DoorBuild { Model = model, Kind = kind, WestEast = westEast, Sign = sign, Size = size, Thickness = Thickness, TileSize = tile, Plane = grid.Plane });

            var door = go.AddComponent<Door>();
            door.Kind = kind;
            door.host = host;
            door.roomRoot = roomRoot;
            door.box = box;
            door.box2D = box2D;
            door.model = model;
            door.Plane = grid.Plane;
            door.outward = westEast ? new Vector3(sign, 0f, 0f) : new Vector3(0f, sign, 0f);
            return door;
        }

        void Update()
        {
            if (Kind != DoorKind.Shutter || host == null)
            {
                return;
            }

            bool closed = host.IsShutterClosed(roomRoot);
            if (closed != Closed)
            {
                Closed = closed;
                if (box != null) box.enabled = closed;
                if (box2D != null) box2D.enabled = closed;
                host.ShutterMoved(this, closed);
            }

            float tile = RoomGrid.Current.TileSize;
            if (Plane == RoomPlane.XY)
            {
                // Bars slide out of the room across the edge when open; on XY there is no floor to sink into.
                float along = Vector3.Dot(model.localPosition, outward);
                model.localPosition = outward * Mathf.MoveTowards(along, Closed ? 0f : tile + 0.1f, Time.deltaTime * 6f);
                return;
            }

            // Bars slide down into the floor when open.
            float target = Closed ? 0f : -tile - 0.1f;
            var p = model.localPosition;
            model.localPosition = new Vector3(0f, Mathf.MoveTowards(p.y, target, Time.deltaTime * 6f), 0f);
        }

        /// <summary>
        /// Tries to open a locked or boss door through the host: on success it is marked done (Persistent) and
        /// destroyed. Shutters ignore it. True when something happened, even a refusal.
        /// </summary>
        public bool Interact(IActor actor)
        {
            if (Kind == DoorKind.Shutter || host == null)
            {
                return false;
            }

            if (!host.TryUnlock(Kind))
            {
                return true;
            }

            Closed = false;
            Persistent.MarkDone(gameObject);
            host.Opened(this);
            Destroy(gameObject);
            return true;
        }
    }
}

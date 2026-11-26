using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    public enum DoorKind { Locked, Boss, Shutter }

    // What a door needs from the game around it.
    public interface IDoorHost
    {
        string PromptFor(DoorKind kind);

        // Shutters: true while the player is in this room and it isn't solved yet.
        bool IsShutterClosed(Transform roomRoot);

        // Locked and boss doors: try to open (spend a key, check for one). Show your own message and sound on failure.
        bool TryUnlock(DoorKind kind);

        // Shutter moved: closed = true when it just shut.
        void ShutterMoved(Door door, bool closed);

        // A locked or boss door has just opened for good.
        void Opened(Door door);
    }

    // Implemented by any puzzle object in a room (torch, eye switch, pressure plate, etc.)
    // whose state must be satisfied before a room's Shutter doors can open.
    public interface IRoomRequirement
    {
        bool IsSatisfied { get; }
    }

    // Base class for a one-way puzzle trigger (e.g. a torch that lights or an eye switch that wakes)
    // that satisfies an IRoomRequirement once triggered.
    public abstract class PuzzleTriggerBase : MonoBehaviour, IRoomRequirement
    {
        public bool Triggered { get; private set; }
        public virtual bool IsSatisfied => Triggered;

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

    // Marker interface and base component for a grapple / hookshot anchor post.
    public interface IHookTarget
    {
        Transform transform { get; }
    }

    public abstract class HookPostBase : MonoBehaviour, IHookTarget
    {
    }

    // Helper for evaluating whether all IRoomRequirement components under a room root are satisfied.
    public static class RoomPuzzle
    {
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

    // Everything a game needs to dress a door.
    public sealed class DoorBuild
    {
        public Transform Model;
        public DoorKind Kind;
        public bool WestEast;     // the doorway is on the west or east edge
        public float Sign;        // -1 on the west/south side, +1 on the east/north side
        public Vector3 Size;      // collider size
        public float Thickness;
        public float TileSize;
        public RoomPlane Plane;   // XZ: the door stands on the floor; XY: it lies in the room's plane
    }

    // A door filling one doorway (both tiles). It sits on the outer part of the edge tiles.
    //   Locked: interact to spend a key and open it for good.
    //   Boss: interact with the boss key to open it for good.
    //   Shutter: closed while the player is in its room and the room isn't solved; open otherwise.
    public class Door : MonoBehaviour, IInteractable, IPrompt
    {
        public const float Thickness = 1.0f;

        public DoorKind Kind;
        public bool Closed { get; private set; } = true;
        public string Prompt => host?.PromptFor(Kind);

        // The plane of the room the door was made for (RoomGrid.Current when Create ran).
        public RoomPlane Plane { get; private set; }

        IDoorHost host;
        Transform roomRoot;
        BoxCollider box;       // XZ
        BoxCollider2D box2D;   // XY
        Transform model;
        Vector3 outward;   // XY only: out of the room, across the edge

        // layer: the physics layer for the collider. build: adds the visuals under DoorBuild.Model.
        // The kind of door a doorway tile stands for: L locked, B boss, S shutter. False for any other tile.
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

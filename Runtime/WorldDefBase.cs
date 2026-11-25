using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // A grid of rooms. rooms[y * width + x], with y = 0 the southern row; an empty slot means no room there.
    // Derive a ScriptableObject from this to give your game a typed accessor and an asset-menu entry.
    public abstract class WorldDefBase : ScriptableObject
    {
        public int width = 3;
        public int height = 3;
        public RoomDefBase[] rooms;
        [Tooltip("Grid cell of the starting room; it must contain a player start tile (P).")]
        public Vector2Int start;
        [Tooltip("Indoors: a game may use this to pick dimmer light and different materials.")]
        public bool indoor;
        [Tooltip("A game-defined theme name for colours and light.")]
        public string theme = "";

        // This world and every world its stairs lead to, transitively; this one first.
        public List<WorldDefBase> LinkedWorlds()
        {
            var found = new List<WorldDefBase> { this };
            for (int i = 0; i < found.Count; i++)
            {
                if (found[i].rooms == null) continue;
                foreach (var room in found[i].rooms)
                {
                    if (room != null && room.stairsTo != null && !found.Contains(room.stairsTo))
                    {
                        found.Add(room.stairsTo);
                    }
                }
            }

            return found;
        }

        // The rooms array exists and has one slot per grid cell. A world still being set up may not; GetRoom then
        // returns null for every cell and Validate reports the problem.
        public bool RoomsMatchSize => rooms != null && width > 0 && height > 0 && rooms.Length == width * height;

        public RoomDefBase GetRoom(int x, int y) =>
            RoomsMatchSize && x >= 0 && y >= 0 && x < width && y < height ? rooms[y * width + x] : null;

        public static Vector2Int Step(RoomDefBase.Side side) => side switch
        {
            RoomDefBase.Side.West => Vector2Int.left,
            RoomDefBase.Side.East => Vector2Int.right,
            RoomDefBase.Side.North => Vector2Int.up,
            _ => Vector2Int.down,
        };

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (rooms == null || rooms.Length != width * height)
            {
                errors.Add($"needs {width * height} room slots, has {rooms?.Length ?? 0}");
                return errors;
            }

            var startRoom = GetRoom(start.x, start.y);
            if (startRoom == null)
            {
                errors.Add($"start cell ({start.x},{start.y}) has no room");
            }

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var room = GetRoom(x, y);
                    if (room == null)
                    {
                        continue;
                    }

                    var roomErrors = room.Validate();
                    foreach (var e in roomErrors)
                    {
                        errors.Add($"{room.name} ({x},{y}): {e}");
                    }

                    if (roomErrors.Count > 0)
                    {
                        continue;
                    }

                    // Every doorway leads into a neighbour whose facing doorway is also open, and vice versa.
                    foreach (RoomDefBase.Side side in System.Enum.GetValues(typeof(RoomDefBase.Side)))
                    {
                        var step = Step(side);
                        var neighbour = GetRoom(x + step.x, y + step.y);
                        bool here = room.HasDoor(side);
                        bool there = neighbour != null && neighbour.Validate().Count == 0 && neighbour.HasDoor(RoomDefBase.Opposite(side));
                        if (here && neighbour == null)
                        {
                            errors.Add($"{room.name} ({x},{y}): {side} doorway leads off the map");
                        }
                        else if (here != there && neighbour != null)
                        {
                            errors.Add($"{room.name} ({x},{y}): {side} doorway doesn't match {neighbour.name}");
                        }
                    }
                }
            }

            if (startRoom != null && startRoom.Validate().Count == 0 && !startRoom.TryFindStart(out _))
            {
                errors.Add($"start room {startRoom.name} has no player start (P)");
            }

            return errors;
        }
    }
}

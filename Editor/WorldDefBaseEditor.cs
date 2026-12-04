using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Devlander.RelicEngine.Editor
{
    /// <summary>
    /// Describes a single doorway mismatch between a room and the edge of the world or its adjacent neighbour.
    /// </summary>
    public readonly struct DoorwayMismatch
    {
        /// <summary>
        /// One mismatch: see the properties for what each part is.
        /// </summary>
        public DoorwayMismatch(WorldDefBase world, RoomDefBase room, Vector2Int cell, RoomDefBase.Side side,
            RoomDefBase neighbour, bool offMap, string message)
        {
            World = world;
            Room = room;
            Cell = cell;
            Side = side;
            Neighbour = neighbour;
            OffMap = offMap;
            Message = message;
        }

        /// <summary>
        /// The world the room is in.
        /// </summary>
        public WorldDefBase World { get; }
        /// <summary>
        /// The room with the mismatched doorway.
        /// </summary>
        public RoomDefBase Room { get; }
        /// <summary>
        /// The room's grid cell.
        /// </summary>
        public Vector2Int Cell { get; }
        /// <summary>
        /// The edge of the doorway.
        /// </summary>
        public RoomDefBase.Side Side { get; }
        /// <summary>
        /// The room across the edge, or null.
        /// </summary>
        public RoomDefBase Neighbour { get; }
        /// <summary>
        /// Whether the doorway leads off the world's grid.
        /// </summary>
        public bool OffMap { get; }
        /// <summary>
        /// What's wrong, for the inspector and the log.
        /// </summary>
        public string Message { get; }
    }

    /// <summary>
    /// Structured validation summary for a <see cref="WorldDefBase"/>, separating room-layout issues from doorway mismatches.
    /// </summary>
    public sealed class WorldValidationReport
    {
        /// <summary>
        /// A report; see the properties for what each part is. Missing id lists start empty.
        /// </summary>
        public WorldValidationReport(
            WorldDefBase world,
            int roomCount,
            bool startProblem,
            List<string> errors,
            List<DoorwayMismatch> doorwayMismatches,
            Dictionary<Vector2Int, List<string>> roomErrors,
            HashSet<Vector2Int> mismatchCells,
            List<string> idProblems = null,
            HashSet<Vector2Int> idProblemCells = null)
        {
            World = world;
            RoomCount = roomCount;
            StartProblem = startProblem;
            Errors = errors;
            DoorwayMismatches = doorwayMismatches;
            RoomErrors = roomErrors;
            MismatchCells = mismatchCells;
            IdProblems = idProblems ?? new List<string>();
            IdProblemCells = idProblemCells ?? new HashSet<Vector2Int>();
        }

        /// <summary>
        /// The world checked.
        /// </summary>
        public WorldDefBase World { get; }
        /// <summary>
        /// How many rooms the world has.
        /// </summary>
        public int RoomCount { get; }
        /// <summary>
        /// Whether the start cell (WorldDefBase.start) has no room.
        /// </summary>
        public bool StartProblem { get; }
        /// <summary>
        /// Every problem found, as messages.
        /// </summary>
        public List<string> Errors { get; }
        /// <summary>
        /// Doorways that don't match their neighbour or lead off the map.
        /// </summary>
        public List<DoorwayMismatch> DoorwayMismatches { get; }
        /// <summary>
        /// Each room's own layout problems, by grid cell (an empty list for a valid room).
        /// </summary>
        public Dictionary<Vector2Int, List<string>> RoomErrors { get; }
        /// <summary>
        /// The cells of rooms with a doorway mismatch.
        /// </summary>
        public HashSet<Vector2Int> MismatchCells { get; }
        /// <summary>
        /// Save-key problems (WorldValidationUtility.CheckIds); they are in Errors too.
        /// </summary>
        public List<string> IdProblems { get; }
        /// <summary>
        /// Cells whose room has a duplicate or unusable id.
        /// </summary>
        public HashSet<Vector2Int> IdProblemCells { get; }
        /// <summary>
        /// Whether nothing was found.
        /// </summary>
        public bool IsValid => Errors.Count == 0;

        /// <summary>
        /// Whether the room at a cell was checked and its layout has no problems.
        /// </summary>
        public bool IsRoomLayoutValid(Vector2Int cell) =>
            RoomErrors.TryGetValue(cell, out var list) && list.Count == 0;

        /// <summary>
        /// Whether the room at a cell has a layout, doorway or id problem.
        /// </summary>
        public bool HasCellProblem(Vector2Int cell) =>
            (RoomErrors.TryGetValue(cell, out var list) && list.Count > 0) || MismatchCells.Contains(cell) || IdProblemCells.Contains(cell);
    }

    /// <summary>
    /// Reusable validation and doorway-analysis helpers for <see cref="WorldDefBase"/> authoring tools.
    /// </summary>
    public static class WorldValidationUtility
    {
        /// <summary>
        /// How a room's doorway reads: "none" (no room), "closed", "open" or "door 'L'".
        /// </summary>
        public static string DescribeDoorway(RoomDefBase room, RoomDefBase.Side side)
        {
            if (room == null) return "none";
            if (!room.HasDoor(side)) return "closed";
            return room.TryGetDoor(side, out char door) ? $"door '{door}'" : "open";
        }

        /// <summary>
        /// A world's problems, with its rooms read at the world's grid (WorldDefBase.Grid).
        /// </summary>
        public static WorldValidationReport Analyze(WorldDefBase world)
        {
            using (RoomGrid.Use(world != null ? world.Grid : null))
            {
                var report = AnalyzeAtGrid(world);
                if (world != null && world.ownGrid && !world.TryGetOwnGrid(out _, out var gridError)) report.Errors.Insert(0, gridError);
                return report;
            }
        }

        static WorldValidationReport AnalyzeAtGrid(WorldDefBase world)
        {
            var errors = new List<string>();
            var mismatches = new List<DoorwayMismatch>();
            var roomErrorsMap = new Dictionary<Vector2Int, List<string>>();
            var mismatchCells = new HashSet<Vector2Int>();

            if (world == null)
            {
                errors.Add("World is null.");
                return new WorldValidationReport(null, 0, true, errors, mismatches, roomErrorsMap, mismatchCells);
            }

            if (world.width <= 0 || world.height <= 0 || world.rooms == null || world.rooms.Length != world.width * world.height)
            {
                errors.Add($"needs {Mathf.Max(0, world.width) * Mathf.Max(0, world.height)} room slots, has {world.rooms?.Length ?? 0}");
                return new WorldValidationReport(world, 0, true, errors, mismatches, roomErrorsMap, mismatchCells);
            }

            int roomCount = 0;
            bool startProblem = false;
            var startRoom = world.GetRoom(world.start.x, world.start.y);
            if (startRoom == null)
            {
                startProblem = true;
                errors.Add($"start cell ({world.start.x},{world.start.y}) has no room");
            }

            for (int x = 0; x < world.width; x++)
            {
                for (int y = 0; y < world.height; y++)
                {
                    var room = world.GetRoom(x, y);
                    if (room == null) continue;

                    roomCount++;
                    var cell = new Vector2Int(x, y);
                    var rErrors = room.Validate();
                    roomErrorsMap[cell] = rErrors;
                    foreach (var err in rErrors)
                    {
                        errors.Add($"{room.name} ({x},{y}): {err}");
                    }
                }
            }

            for (int x = 0; x < world.width; x++)
            {
                for (int y = 0; y < world.height; y++)
                {
                    var cell = new Vector2Int(x, y);
                    var room = world.GetRoom(x, y);
                    if (room == null || !roomErrorsMap.TryGetValue(cell, out var rErrors) || rErrors.Count > 0)
                    {
                        continue;
                    }

                    foreach (RoomDefBase.Side side in Enum.GetValues(typeof(RoomDefBase.Side)))
                    {
                        var step = WorldDefBase.Step(side);
                        var neighbourCell = new Vector2Int(x + step.x, y + step.y);
                        var neighbour = world.GetRoom(neighbourCell.x, neighbourCell.y);
                        bool here = room.HasDoor(side);

                        if (here && neighbour == null)
                        {
                            string msg = $"{room.name} ({x},{y}): {side} doorway ({DescribeDoorway(room, side)}) leads off the map";
                            errors.Add(msg);
                            mismatchCells.Add(cell);
                            mismatches.Add(new DoorwayMismatch(world, room, cell, side, null, true, msg));
                            continue;
                        }

                        if (neighbour == null) continue;

                        bool neighbourValid = roomErrorsMap.TryGetValue(neighbourCell, out var nErrors) && nErrors.Count == 0;
                        bool there = neighbourValid && neighbour.HasDoor(RoomDefBase.Opposite(side));
                        if (here != there)
                        {
                            string thereDesc = neighbourValid ? DescribeDoorway(neighbour, RoomDefBase.Opposite(side)) : "invalid layout";
                            string msg = $"{room.name} ({x},{y}) {side} ({DescribeDoorway(room, side)}) != {neighbour.name} ({neighbourCell.x},{neighbourCell.y}) {RoomDefBase.Opposite(side)} ({thereDesc})";
                            errors.Add(msg);
                            mismatchCells.Add(cell);
                            if (neighbourValid) mismatchCells.Add(neighbourCell);
                            mismatches.Add(new DoorwayMismatch(world, room, cell, side, neighbour, false, msg));
                        }
                    }
                }
            }

            if (startRoom != null && roomErrorsMap.TryGetValue(world.start, out var startErrors) && startErrors.Count == 0 && !startRoom.TryFindStart(out _))
            {
                startProblem = true;
                errors.Add($"start room {startRoom.name} has no player start (P)");
            }

            var idCells = new HashSet<Vector2Int>();
            var idProblems = CheckIds(world, idCells);
            errors.AddRange(idProblems);
            return new WorldValidationReport(world, roomCount, startProblem, errors, mismatches, roomErrorsMap, mismatchCells, idProblems, idCells);
        }

        /// <summary>
        /// Checks the ids that save keys are built from (<see cref="WorldDefBase.Id"/> and <see cref="RoomDefBase.Id"/>):
        /// two rooms of the world, or two linked worlds, with the same id would share saved state, and an id must not be
        /// empty or contain the separators keys use ('|' and '/'). Returns one message per problem; cells, if given,
        /// receives the grid cells of rooms with a problem.
        /// </summary>
        public static List<string> CheckIds(WorldDefBase world, HashSet<Vector2Int> cells = null)
        {
            var problems = new List<string>();
            if (world == null) return problems;

            string worldId = world.Id;
            CheckIdText(problems, "the world", worldId);
            foreach (var other in world.LinkedWorlds())
            {
                if (other != null && other != world && other.Id == worldId)
                {
                    problems.Add($"world id '{worldId}' is also the id of linked world {other.name}; their saved state would mix");
                }
            }

            if (!world.RoomsMatchSize) return problems;

            var firstCell = new Dictionary<string, Vector2Int>();
            for (int y = 0; y < world.height; y++)
            {
                for (int x = 0; x < world.width; x++)
                {
                    var room = world.GetRoom(x, y);
                    if (room == null) continue;

                    var cell = new Vector2Int(x, y);
                    string roomId = room.Id;
                    if (CheckIdText(problems, $"{room.name} ({x},{y})", roomId)) cells?.Add(cell);
                    if (firstCell.TryGetValue(roomId, out var first))
                    {
                        var firstRoom = world.GetRoom(first.x, first.y);
                        problems.Add($"{room.name} ({x},{y}) has the same room id '{roomId}' as {firstRoom.name} ({first.x},{first.y}); their saved state would mix");
                        cells?.Add(cell);
                        cells?.Add(first);
                    }
                    else
                    {
                        firstCell[roomId] = cell;
                    }
                }
            }

            return problems;
        }

        static bool CheckIdText(List<string> problems, string what, string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                problems.Add($"{what} has no id or name; save keys need one");
                return true;
            }

            if (id.IndexOf('|') >= 0 || id.IndexOf('/') >= 0)
            {
                problems.Add($"{what}: id '{id}' contains '|' or '/', which save keys use as separators");
                return true;
            }

            return false;
        }

        /// <summary>
        /// Validates a world and all transitively linked worlds, logging each world's validation summary to the Console.
        /// Returns the total number of errors across all linked worlds.
        /// </summary>
        public static int LogLinkedWorlds(WorldDefBase root, string logPrefix = "WorldValidation")
        {
            if (root == null) return 0;

            int totalErrors = 0;
            foreach (var world in root.LinkedWorlds())
            {
                var report = Analyze(world);
                totalErrors += report.Errors.Count;
                Debug.Log(report.IsValid
                    ? $"{logPrefix}: {world.name} is valid"
                    : $"{logPrefix}: {world.name} has problems:\n" + string.Join("\n", report.Errors));
            }

            return totalErrors;
        }
    }

    /// <summary>
    /// Custom inspector for <see cref="WorldDefBase"/> assets with interactive grid visualization,
    /// doorway-mismatch reporting, and linked-world validation.
    /// </summary>
    [CustomEditor(typeof(WorldDefBase), true)]
    public class WorldDefBaseEditor : UnityEditor.Editor
    {
        GUIStyle cellButtonStyle;

        /// <summary>
        /// The default inspector, then the world's grid (each cell's room, save id and problems), doorway mismatches
        /// and the other validation problems.
        /// </summary>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var world = (WorldDefBase)target;
            using var scope = RoomGrid.Use(world.Grid);   // the cells' doorway summaries read the rooms at the world's size
            var report = WorldValidationUtility.Analyze(world);

            EditorGUILayout.Space();
            DrawWorldGrid(world, report);

            if (report.DoorwayMismatches.Count > 0)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField($"Doorway Mismatches ({report.DoorwayMismatches.Count})", EditorStyles.boldLabel);
                var mismatchText = string.Join("\n", report.DoorwayMismatches.ConvertAll(m => "• " + m.Message));
                EditorGUILayout.HelpBox(mismatchText, MessageType.Error);
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(
                report.IsValid
                    ? $"World is valid ({report.RoomCount} rooms)."
                    : string.Join("\n", report.Errors),
                report.IsValid ? MessageType.Info : MessageType.Error);

            DrawLinkedWorldsSection(world);
        }

        void DrawWorldGrid(WorldDefBase world, WorldValidationReport report)
        {
            if (world.width <= 0 || world.height <= 0 || world.rooms == null || world.rooms.Length != world.width * world.height)
            {
                return;
            }

            cellButtonStyle ??= new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                wordWrap = true,
                padding = new RectOffset(4, 4, 4, 4),
            };

            EditorGUILayout.LabelField($"World Grid ({world.width}x{world.height}, North ↑)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(string.IsNullOrWhiteSpace(world.id) ? $"Save id: {world.Id} (the asset name)" : $"Save id: {world.Id}", EditorStyles.miniLabel);
            var roomGrid = world.Grid;
            EditorGUILayout.LabelField($"Rooms: {roomGrid.Cols} x {roomGrid.Rows} tiles of {roomGrid.TileSize:0.##} ({(roomGrid != RoomGrid.Default ? "its own grid" : "the game's grid")})", EditorStyles.miniLabel);

            Color prevBg = GUI.backgroundColor;
            for (int y = world.height - 1; y >= 0; y--)
            {
                EditorGUILayout.BeginHorizontal();
                for (int x = 0; x < world.width; x++)
                {
                    var cell = new Vector2Int(x, y);
                    var room = world.GetRoom(x, y);
                    bool isStart = world.start == cell;
                    bool hasProblem = report.HasCellProblem(cell) || (isStart && report.StartProblem);

                    GUI.backgroundColor = GetCellColor(room, isStart, hasProblem);
                    var content = BuildCellContent(room, cell, isStart, hasProblem, report);
                    if (GUILayout.Button(content, cellButtonStyle, GUILayout.Height(52), GUILayout.MinWidth(64), GUILayout.ExpandWidth(true)) && room != null)
                    {
                        EditorGUIUtility.PingObject(room);
                        Selection.activeObject = room;
                    }
                }

                EditorGUILayout.EndHorizontal();
            }

            GUI.backgroundColor = prevBg;
            EditorGUILayout.LabelField("Green: Start   Cyan: Stairs   Red: Error / Mismatch   (Click room to inspect)", EditorStyles.miniLabel);
        }

        static Color GetCellColor(RoomDefBase room, bool isStart, bool hasProblem)
        {
            if (hasProblem) return new Color(1f, 0.55f, 0.55f);
            if (room == null) return new Color(0.75f, 0.75f, 0.75f, 0.6f);
            if (isStart) return new Color(0.65f, 1f, 0.7f);
            if (room.stairsTo != null) return new Color(0.65f, 0.9f, 1f);
            return Color.white;
        }

        static GUIContent BuildCellContent(RoomDefBase room, Vector2Int cell, bool isStart, bool hasProblem, WorldValidationReport report)
        {
            if (room == null)
            {
                string emptyLabel = isStart ? $"({cell.x},{cell.y})\n(empty ★)" : $"({cell.x},{cell.y})\n(empty)";
                return new GUIContent(emptyLabel, isStart ? "Start coordinate has no room assigned." : "Empty grid slot.");
            }

            string title = room.name;
            string meta = $"({cell.x},{cell.y})";
            if (isStart) meta += " ★";
            if (room.stairsTo != null) meta += $" ↘{room.stairsTo.name}";

            string doors = BuildDoorSummary(room, cell, report);
            string label = string.IsNullOrEmpty(doors) ? $"{title}\n{meta}" : $"{title}\n{meta}\n{doors}";
            string tooltip = BuildCellTooltip(room, cell, isStart, hasProblem, report);
            return new GUIContent(label, tooltip);
        }

        static string BuildDoorSummary(RoomDefBase room, Vector2Int cell, WorldValidationReport report)
        {
            if (!report.IsRoomLayoutValid(cell)) return "! invalid";

            var parts = new List<string>(4);
            AppendDoor(parts, room, RoomDefBase.Side.North, "N");
            AppendDoor(parts, room, RoomDefBase.Side.East, "E");
            AppendDoor(parts, room, RoomDefBase.Side.South, "S");
            AppendDoor(parts, room, RoomDefBase.Side.West, "W");
            return parts.Count > 0 ? string.Join(" ", parts) : "sealed";
        }

        static void AppendDoor(List<string> parts, RoomDefBase room, RoomDefBase.Side side, string tag)
        {
            if (!room.HasDoor(side)) return;
            parts.Add(room.TryGetDoor(side, out char door) ? $"{tag}:{door}" : tag);
        }

        static string BuildCellTooltip(RoomDefBase room, Vector2Int cell, bool isStart, bool hasProblem, WorldValidationReport report)
        {
            var lines = new List<string> { $"{room.name} ({cell.x},{cell.y})" };
            lines.Add(string.IsNullOrWhiteSpace(room.id) ? $"Save id: {room.Id} (the asset name)" : $"Save id: {room.Id}");
            if (isStart) lines.Add("Start room");
            if (room.stairsTo != null) lines.Add($"Stairs -> {room.stairsTo.name}");

            if (report.RoomErrors.TryGetValue(cell, out var rErrors) && rErrors.Count > 0)
            {
                lines.Add("Room errors:");
                lines.AddRange(rErrors);
            }

            foreach (var mismatch in report.DoorwayMismatches)
            {
                if (mismatch.Cell == cell)
                {
                    lines.Add("Mismatch: " + mismatch.Message);
                }
            }

            if (report.IdProblemCells.Contains(cell))
            {
                lines.Add("Save id problem: another room has the same id, or the id can't be used (see the errors below)");
            }

            if (!hasProblem) lines.Add("Click to select room asset.");
            return string.Join("\n", lines);
        }

        static void DrawLinkedWorldsSection(WorldDefBase world)
        {
            var linked = world.LinkedWorlds();
            EditorGUILayout.Space(4);

            if (linked.Count > 1)
            {
                EditorGUILayout.LabelField($"Linked Worlds ({linked.Count})", EditorStyles.boldLabel);
                EditorGUILayout.BeginHorizontal();
                foreach (var other in linked)
                {
                    if (other == null) continue;
                    using (new EditorGUI.DisabledScope(other == world))
                    {
                        if (GUILayout.Button(other.name, EditorStyles.miniButton))
                        {
                            EditorGUIUtility.PingObject(other);
                            Selection.activeObject = other;
                        }
                    }
                }

                EditorGUILayout.EndHorizontal();
            }

            if (GUILayout.Button("Validate Linked Worlds"))
            {
                WorldValidationUtility.LogLinkedWorlds(world, world.name);
            }
        }

        [MenuItem("Tools/Relic Engine/Validate Selected World", true)]
        static bool ValidateSelectedWorldMenuCheck() => Selection.activeObject is WorldDefBase;

        [MenuItem("Tools/Relic Engine/Validate Selected World")]
        static void ValidateSelectedWorldMenu()
        {
            if (Selection.activeObject is WorldDefBase world)
            {
                WorldValidationUtility.LogLinkedWorlds(world, "RelicEngine");
            }
        }
    }
}

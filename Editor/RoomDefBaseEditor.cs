using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Devlander.RelicEngine.Editor
{
    /// <summary>
    /// The room inspector: the fields (rows stay editable as text), a paintable grid, the tile legend (each tile's
    /// colour, character, description and what passing it takes), and any validation problems, with the cells they name
    /// outlined. Paint: pick a tile from the palette, then click or drag on the grid. Right-click a cell to pick its
    /// tile. Every stroke is one undo step.
    /// </summary>
    [CustomEditor(typeof(RoomDefBase), true)]
    public class RoomDefBaseEditor : UnityEditor.Editor
    {
        const float CellSize = 22f;
        static readonly Color ErrorOutline = new Color(1f, 0.15f, 0.15f);

        static bool showLegend = true;
        static bool showPainter = true;
        static char brush = RoomDefBase.Wall;

        WorldDefBase world;
        int strokeGroup = -1;
        Vector2Int lastPainted;
        GUIStyle cellLabel;

        void OnEnable() => world = FindWorld(target as RoomDefBase);

        /// <summary>
        /// The world asset that holds this room, so a room of a world with rooms of its own size is checked at that
        /// size. Null for a room no world asset holds.
        /// </summary>
        public static WorldDefBase FindWorld(RoomDefBase room)
        {
            if (room == null || !EditorUtility.IsPersistent(room)) return null;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(WorldDefBase)))
            {
                var candidate = AssetDatabase.LoadAssetAtPath<WorldDefBase>(AssetDatabase.GUIDToAssetPath(guid));
                if (candidate != null && candidate.rooms != null && System.Array.IndexOf(candidate.rooms, room) >= 0) return candidate;
            }

            return null;
        }

        /// <summary>
        /// The default inspector, then the tile legend, the paint grid and the validation problems.
        /// </summary>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var room = (RoomDefBase)target;
            using var scope = RoomGrid.Use(world != null ? world.Grid : null);
            var grid = RoomGrid.Current;
            if (world != null && grid != RoomGrid.Default)
            {
                EditorGUILayout.LabelField($"Checked at {world.name}'s own grid: {grid.Cols} x {grid.Rows} tiles", EditorStyles.miniLabel);
            }

            var errors = room.Validate();
            DrawPainter(room, grid, errors);
            DrawLegend(room.TileSet);

            if (errors.Count == 0)
            {
                EditorGUILayout.HelpBox("Layout is valid. Doorways to neighbours are checked on the World asset.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(string.Join("\n", errors), MessageType.Error);
            }
        }

        void DrawPainter(RoomDefBase room, RoomGrid grid, List<string> errors)
        {
            var tiles = room.TileSet;
            if (tiles == null) return;
            EditorGUILayout.Space();
            showPainter = EditorGUILayout.Foldout(showPainter, "Paint", true);
            if (!showPainter) return;

            if (!tiles.IsKnown(brush)) brush = tiles.Legend.Length > 0 ? tiles.Legend[0] : RoomDefBase.Wall;
            DrawPalette(tiles);
            EditorGUILayout.LabelField($"Brush: {LegendEntry(tiles, brush)}   (right-click a cell to pick its tile)", EditorStyles.miniLabel);

            cellLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            var area = GUILayoutUtility.GetRect(grid.Cols * CellSize, grid.Rows * CellSize, GUILayout.ExpandWidth(false));
            var marked = RoomPainter.CellsNamedBy(errors, room.rows, grid);

            if (Event.current.type == EventType.Repaint)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    for (int c = 0; c < grid.Cols; c++)
                    {
                        var cell = new Vector2Int(c, r);
                        var rect = CellRect(area, grid, cell);
                        bool known = RoomPainter.TryGetTile(room.rows, grid, cell, out char tile);
                        EditorGUI.DrawRect(rect, known ? tiles.ColorOf(tile) : new Color(0.2f, 0.2f, 0.2f));
                        if (marked.Contains(cell)) Outline(rect, ErrorOutline);
                        cellLabel.normal.textColor = known && Brightness(tiles.ColorOf(tile)) > 0.55f ? Color.black : Color.white;
                        GUI.Label(rect, known ? tile.ToString() : "?", cellLabel);
                    }
                }
            }

            HandleMouse(room, grid, area);
        }

        void DrawPalette(TileSet tiles)
        {
            const int perRow = 12;
            var legend = tiles.Legend;
            for (int start = 0; start < legend.Length; start += perRow)
            {
                EditorGUILayout.BeginHorizontal();
                for (int i = start; i < legend.Length && i < start + perRow; i++)
                {
                    char tile = legend[i];
                    var previous = GUI.backgroundColor;
                    GUI.backgroundColor = tiles.ColorOf(tile);
                    var content = new GUIContent(tile.ToString(), LegendEntry(tiles, tile));
                    if (GUILayout.Toggle(brush == tile, content, EditorStyles.miniButton, GUILayout.Width(CellSize + 4f))) brush = tile;
                    GUI.backgroundColor = previous;
                }

                EditorGUILayout.EndHorizontal();
            }
        }

        void HandleMouse(RoomDefBase room, RoomGrid grid, Rect area)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when area.Contains(e.mousePosition):
                    var cell = CellAt(area, grid, e.mousePosition);
                    if (e.button == 1)
                    {
                        if (RoomPainter.TryGetTile(room.rows, grid, cell, out char picked) && room.TileSet.IsKnown(picked)) brush = picked;
                        e.Use();
                        Repaint();
                    }
                    else if (e.button == 0)
                    {
                        GUIUtility.hotControl = id;
                        Undo.IncrementCurrentGroup();
                        strokeGroup = Undo.GetCurrentGroup();
                        Apply(room, RoomPainter.Paint(room.rows, grid, cell, brush));
                        lastPainted = cell;
                        e.Use();
                    }

                    break;

                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    var to = CellAt(area, grid, e.mousePosition);
                    if (to != lastPainted)
                    {
                        Apply(room, RoomPainter.PaintLine(room.rows, grid, lastPainted, to, brush));
                        lastPainted = to;
                    }

                    e.Use();
                    break;

                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (strokeGroup >= 0) Undo.CollapseUndoOperations(strokeGroup);
                    strokeGroup = -1;
                    e.Use();
                    break;
            }
        }

        static void Apply(RoomDefBase room, string[] painted)
        {
            if (painted == null) return;   // nothing changed
            Undo.RecordObject(room, "Paint Room Tiles");
            room.rows = painted;
            EditorUtility.SetDirty(room);
        }

        // Row 0 is the south edge, so it is drawn at the bottom.
        static Rect CellRect(Rect area, RoomGrid grid, Vector2Int cell) =>
            new Rect(area.x + cell.x * CellSize, area.y + (grid.Rows - 1 - cell.y) * CellSize, CellSize - 1f, CellSize - 1f);

        static Vector2Int CellAt(Rect area, RoomGrid grid, Vector2 position)
        {
            int c = Mathf.Clamp(Mathf.FloorToInt((position.x - area.x) / CellSize), 0, grid.Cols - 1);
            int r = grid.Rows - 1 - Mathf.Clamp(Mathf.FloorToInt((position.y - area.y) / CellSize), 0, grid.Rows - 1);
            return new Vector2Int(c, r);
        }

        static void Outline(Rect rect, Color color)
        {
            const float t = 2f;
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, t), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - t, rect.width, t), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, t, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - t, rect.y, t, rect.height), color);
        }

        static float Brightness(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

        static void DrawLegend(TileSet tiles)
        {
            if (tiles == null) return;
            EditorGUILayout.Space(4);
            showLegend = EditorGUILayout.Foldout(showLegend, $"Tile legend ({tiles.Legend.Length} tiles)", true);
            if (!showLegend) return;

            foreach (char tile in tiles.Legend)
            {
                var rect = EditorGUILayout.GetControlRect();
                EditorGUI.DrawRect(new Rect(rect.x, rect.y + 2f, 14f, rect.height - 4f), tiles.ColorOf(tile));
                EditorGUI.LabelField(new Rect(rect.x + 20f, rect.y, rect.width - 20f, rect.height), LegendEntry(tiles, tile));
            }
        }

        /// <summary>
        /// One legend line: the character, its description and what passing it takes, such as "~ water (needs swim)".
        /// </summary>
        public static string LegendEntry(TileSet tiles, char tile)
        {
            string description = tiles.DescriptionOf(tile);
            string pass = tiles.PassCondition(tile);
            string how = pass == null ? "blocks" : pass.Length == 0 ? "" : $"needs {pass}";
            string text = string.IsNullOrEmpty(description) ? "(no description)" : description;
            return how.Length == 0 ? $"{tile}  {text}" : $"{tile}  {text} ({how})";
        }
    }
}

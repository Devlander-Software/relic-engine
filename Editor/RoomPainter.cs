using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Devlander.RelicEngine.Editor
{
    /// <summary>
    /// What the room inspector's painter does to a room's rows, kept apart from the editor UI so it can be tested.
    /// Cells are (col, row) with col 0 the west edge and row 0 the south edge, as RoomDefBase.At reads them; rows are
    /// stored north row first.
    /// </summary>
    public static class RoomPainter
    {
        /// <summary>
        /// Rows of exactly grid.Rows strings of grid.Cols characters: missing rows and characters become fill, extra
        /// ones are dropped. Returns a new array.
        /// </summary>
        public static string[] Fit(string[] rows, RoomGrid grid, char fill = RoomDefBase.Wall)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            var fitted = new string[grid.Rows];
            for (int i = 0; i < grid.Rows; i++)
            {
                string row = rows != null && i < rows.Length && rows[i] != null ? rows[i] : "";
                fitted[i] = row.Length >= grid.Cols ? row.Substring(0, grid.Cols) : row + new string(fill, grid.Cols - row.Length);
            }

            return fitted;
        }

        /// <summary>
        /// The tile at a cell, or false outside the grid or where the rows are too short to hold it.
        /// </summary>
        public static bool TryGetTile(string[] rows, RoomGrid grid, Vector2Int cell, out char tile)
        {
            tile = default;
            if (rows == null || grid == null || !Inside(grid, cell)) return false;
            int index = grid.Rows - 1 - cell.y;
            if (index >= rows.Length || rows[index] == null || cell.x >= rows[index].Length) return false;
            tile = rows[index][cell.x];
            return true;
        }

        /// <summary>
        /// The rows with one cell set to tile, fitted to the grid first (Fit). Null when the cell is outside the grid
        /// or already holds that tile, so the caller knows nothing changed.
        /// </summary>
        public static string[] Paint(string[] rows, RoomGrid grid, Vector2Int cell, char tile) =>
            PaintLine(rows, grid, cell, cell, tile);

        /// <summary>
        /// The rows with every cell on the straight line from one cell to another set to tile, for a drag that moved
        /// more than a cell between two events. Null when nothing changes.
        /// </summary>
        public static string[] PaintLine(string[] rows, RoomGrid grid, Vector2Int from, Vector2Int to, char tile)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            var fitted = Fit(rows, grid);
            bool changed = !SameShape(rows, grid);
            var chars = new char[fitted.Length][];
            for (int i = 0; i < fitted.Length; i++) chars[i] = fitted[i].ToCharArray();

            foreach (var cell in Line(from, to))
            {
                if (!Inside(grid, cell)) continue;
                var row = chars[grid.Rows - 1 - cell.y];
                if (row[cell.x] == tile) continue;
                row[cell.x] = tile;
                changed = true;
            }

            if (!changed) return null;
            var painted = new string[chars.Length];
            for (int i = 0; i < chars.Length; i++) painted[i] = new string(chars[i]);
            return painted;
        }

        /// <summary>
        /// The cells from one to another along a straight line, both ends included (Bresenham).
        /// </summary>
        public static IEnumerable<Vector2Int> Line(Vector2Int from, Vector2Int to)
        {
            int dx = Math.Abs(to.x - from.x), dy = -Math.Abs(to.y - from.y);
            int sx = from.x < to.x ? 1 : -1, sy = from.y < to.y ? 1 : -1;
            int error = dx + dy;
            var cell = from;
            while (true)
            {
                yield return cell;
                if (cell == to) yield break;
                int twice = 2 * error;
                if (twice >= dy) { error += dy; cell.x += sx; }
                if (twice <= dx) { error += dx; cell.y += sy; }
            }
        }

        static readonly Regex CellPattern = new Regex(@"\((\d+),\s*(\d+)\)");
        static readonly Regex UnknownTilePattern = new Regex(@"row (\d+) has unknown tile '(.)'");
        static readonly Regex HalfOpenPattern = new Regex(@"^(West|East|North|South) doorway is half open");

        /// <summary>
        /// The cells that validation messages name: "(col,row)" anywhere in a message, the tiles an "unknown tile"
        /// message means in its row, a half-open doorway's two tiles, and every start tile when there is more than one.
        /// The room inspector outlines them.
        /// </summary>
        public static HashSet<Vector2Int> CellsNamedBy(IEnumerable<string> errors, string[] rows, RoomGrid grid)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            var cells = new HashSet<Vector2Int>();
            if (errors == null) return cells;

            foreach (var error in errors)
            {
                if (string.IsNullOrEmpty(error)) continue;
                foreach (Match m in CellPattern.Matches(error))
                {
                    var cell = new Vector2Int(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
                    if (Inside(grid, cell)) cells.Add(cell);
                }

                var unknown = UnknownTilePattern.Match(error);
                if (unknown.Success)
                {
                    int index = int.Parse(unknown.Groups[1].Value);   // rows are stored north first
                    char tile = unknown.Groups[2].Value[0];
                    if (rows != null && index < rows.Length && rows[index] != null)
                    {
                        for (int c = 0; c < rows[index].Length && c < grid.Cols; c++)
                        {
                            if (rows[index][c] == tile) cells.Add(new Vector2Int(c, grid.Rows - 1 - index));
                        }
                    }
                }

                var halfOpen = HalfOpenPattern.Match(error);
                if (halfOpen.Success)
                {
                    var side = (RoomDefBase.Side)Enum.Parse(typeof(RoomDefBase.Side), halfOpen.Groups[1].Value);
                    using (RoomGrid.Use(grid))
                    {
                        foreach (var (door, _) in RoomDefBase.DoorCells(side)) cells.Add(door);
                    }
                }

                if (error == "more than one player start")
                {
                    for (int r = 0; r < grid.Rows; r++)
                    {
                        for (int c = 0; c < grid.Cols; c++)
                        {
                            if (TryGetTile(rows, grid, new Vector2Int(c, r), out char t) && t == RoomDefBase.Start) cells.Add(new Vector2Int(c, r));
                        }
                    }
                }
            }

            return cells;
        }

        static bool Inside(RoomGrid grid, Vector2Int cell) => cell.x >= 0 && cell.y >= 0 && cell.x < grid.Cols && cell.y < grid.Rows;

        static bool SameShape(string[] rows, RoomGrid grid)
        {
            if (rows == null || rows.Length != grid.Rows) return false;
            foreach (var row in rows)
            {
                if (row == null || row.Length != grid.Cols) return false;
            }

            return true;
        }
    }
}

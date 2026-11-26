using System.Linq;
using Devlander.RelicEngine.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    // The room painter's operations: painting cells and lines, fitting rows to the grid, and finding the cells that
    // validation messages name.
    public class RoomPainterTests
    {
        readonly RoomGrid grid = new RoomGrid(6, 4, 1f);

        static string[] Walled() => new[]
        {
            "######",
            "#....#",
            "#..P.#",
            "######",
        };

        [Test]
        public void PaintingSetsOneCellCountedFromTheSouthWestCorner()
        {
            var rows = Walled();
            var painted = RoomPainter.Paint(rows, grid, new Vector2Int(1, 2), 'k');
            CollectionAssert.AreEqual(new[] { "######", "#k...#", "#..P.#", "######" }, painted, "row 2 of 4 is the second string, north first");
            CollectionAssert.AreEqual(Walled(), rows, "the rows passed in are left alone");
            Assert.IsTrue(RoomPainter.TryGetTile(painted, grid, new Vector2Int(1, 2), out char tile) && tile == 'k');

            Assert.IsNull(RoomPainter.Paint(painted, grid, new Vector2Int(1, 2), 'k'), "painting the same tile changes nothing");
            Assert.IsNull(RoomPainter.Paint(rows, grid, new Vector2Int(6, 0), 'k'), "nor does painting outside the room");
            Assert.IsNull(RoomPainter.Paint(rows, grid, new Vector2Int(-1, 2), 'k'));
        }

        [Test]
        public void ALineOfCellsIsPaintedInOneGo()
        {
            var painted = RoomPainter.PaintLine(Walled(), grid, new Vector2Int(1, 1), new Vector2Int(4, 2), '~');
            CollectionAssert.AreEqual(new[] { "######", "#..~~#", "#~~P.#", "######" }, painted.Select(r => r).ToArray(),
                "a shallow diagonal steps along columns");
            CollectionAssert.AreEqual(new[] { new Vector2Int(2, 2), new Vector2Int(2, 1), new Vector2Int(2, 0) },
                RoomPainter.Line(new Vector2Int(2, 2), new Vector2Int(2, 0)).ToArray(), "both ends included");
            CollectionAssert.AreEqual(new[] { new Vector2Int(3, 3) }, RoomPainter.Line(new Vector2Int(3, 3), new Vector2Int(3, 3)).ToArray());
        }

        [Test]
        public void RowsAreFittedToTheGridBeforePainting()
        {
            CollectionAssert.AreEqual(new[] { "##....", "######", "######", "######" }, RoomPainter.Fit(new[] { "##....##", null }, grid),
                "long rows are cut, short and missing rows filled with walls");
            CollectionAssert.AreEqual(new[] { "......", "......", "......", "......" }, RoomPainter.Fit(null, grid, '.'));

            var painted = RoomPainter.Paint(new[] { "#" }, grid, new Vector2Int(0, 0), '#');
            Assert.IsNotNull(painted, "fitting a half-made room is a change even when the painted cell already held the tile");
            Assert.AreEqual(4, painted.Length);
            Assert.IsTrue(painted.All(r => r == "######"));
            Assert.IsFalse(RoomPainter.TryGetTile(new[] { "#" }, grid, new Vector2Int(3, 3), out _), "a row too short to hold the cell");
        }

        [Test]
        public void ValidationMessagesNameTheCellsToOutline()
        {
            var rows = new[]
            {
                "##..##",
                "#Pz..#",
                ".#.P.#",
                "######",
            };
            var errors = new[]
            {
                "edge tile (0,1) is open but is not a doorway",
                "row 1 has unknown tile 'z'",
                "North doorway is half open, or has two different doors",
                "more than one player start",
                "needs 4 rows, has 3",
                "a game's own message about (9,9), outside the room",
            };

            var cells = RoomPainter.CellsNamedBy(errors, rows, grid);
            CollectionAssert.AreEquivalent(new[]
            {
                new Vector2Int(0, 1),                          // the open edge tile
                new Vector2Int(2, 2),                          // the unknown 'z' (row 1 from the north is row 2 from the south)
                new Vector2Int(2, 3), new Vector2Int(3, 3),    // the north doorway's two tiles
                new Vector2Int(1, 2), new Vector2Int(3, 1),    // both starts
            }, cells.ToArray());
            Assert.AreSame(RoomGrid.Default, RoomGrid.Current, "reading the doorway cells leaves the game's grid in use");
            Assert.IsEmpty(RoomPainter.CellsNamedBy(null, rows, grid));
        }
    }
}

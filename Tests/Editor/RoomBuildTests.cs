using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Devlander.RelicEngine.Tests
{
    // RoomBuildPipeline, TileBuilderRegistry and PersistentIds.
    public class RoomBuildTests
    {
        const RoomDefBase.Side West = RoomDefBase.Side.West, East = RoomDefBase.Side.East, North = RoomDefBase.Side.North;

        sealed class Doors : IDoorHost
        {
            public string PromptFor(DoorKind kind) => null;
            public bool IsShutterClosed(Transform roomRoot) => false;
            public bool TryUnlock(DoorKind kind) => true;
            public void ShutterMoved(Door door, bool closed) { }
            public void Opened(Door door) { }
        }

        RoomGrid savedGrid;
        GameObject root;

        [SetUp]
        public void SetUp()
        {
            savedGrid = RoomGrid.Current;
            RoomGrid.Current = new RoomGrid(10, 8, 1f);
            root = new GameObject("Room");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            RoomGrid.Current = savedGrid;
            Layout.DestroyAll();
        }

        static void Fill(char[,] tiles, RoomDefBase.Side side, char door)
        {
            foreach (var (cell, _) in RoomDefBase.DoorCells(side)) tiles[cell.x, cell.y] = door;
        }

        [Test]
        public void EveryTileIsBuiltOnceColumnByColumn()
        {
            var room = Layout.Room("A", start: true, edit: tiles => tiles[3, 4] = TestRoom.Gate);
            var world = Layout.World("W", 1, 1, room);
            var built = new List<Vector2Int>();
            var each = new List<Vector2Int>();
            TileBuildContext gate = default;
            var registry = new TileBuilderRegistry()
                .Add($"{RoomDefBase.Floor}{RoomDefBase.Wall}{RoomDefBase.Start}", t => built.Add(new Vector2Int(t.Column, t.Row)))
                .Add(TestRoom.Gate, t => { built.Add(new Vector2Int(t.Column, t.Row)); gate = t; });

            var result = RoomBuildPipeline.Build(world, room, root.transform, registry,
                new RoomBuildSettings { EachTile = t => each.Add(new Vector2Int(t.Column, t.Row)) });

            Assert.AreEqual(80, result.TilesBuilt);
            Assert.AreEqual(80, built.Count);
            Assert.AreEqual(80, built.Distinct().Count(), "no tile is built twice");
            CollectionAssert.AreEqual(built, each, "EachTile runs for every tile, just before the tile's builder");
            Assert.AreEqual(new Vector2Int(0, 0), built[0]);
            Assert.AreEqual(new Vector2Int(0, 1), built[1], "a column is built from the south edge up, then the next column");
            Assert.AreEqual(new Vector2Int(1, 0), built[8]);
            Assert.IsEmpty(result.UnknownTiles);
            Assert.IsEmpty(result.Doors, "no door host, no doors");

            Assert.AreEqual(TestRoom.Gate, gate.Tile);
            Assert.AreSame(world, gate.World);
            Assert.AreSame(room, gate.Room);
            Assert.AreSame(root.transform, gate.Root);
            Assert.AreEqual(RoomGrid.Current.TileCenter(3, 4), gate.LocalPosition);
            Assert.AreEqual("W/A", gate.RoomId);
            Assert.AreEqual("W/A/3,4", gate.PersistentId);
        }

        [Test]
        public void TilesWithNoBuilderAreReported()
        {
            var room = Layout.Room("A", new[] { West }, door: RoomDefBase.LockedDoor, start: true, edit: tiles =>
            {
                tiles[3, 3] = TestRoom.Gate;
                tiles[5, 2] = TestRoom.Gate;
            });
            var world = Layout.World("W", 1, 1, room);
            int each = 0;
            var registry = new TileBuilderRegistry().Skip($"{RoomDefBase.Floor}{RoomDefBase.Wall}{RoomDefBase.Start}");

            var result = RoomBuildPipeline.Build(world, room, root.transform, registry, new RoomBuildSettings { EachTile = _ => each++ });

            CollectionAssert.AreEqual(new[] { new Vector2Int(3, 3), new Vector2Int(5, 2) }, result.UnknownTiles,
                "the gates have no builder; the locked door in its doorway counts as built");
            Assert.AreEqual(80, each, "tiles with no builder still get EachTile");
            CollectionAssert.AreEqual(result.UnknownTiles, RoomBuildPipeline.FindUnknownTiles(room, registry));
            Assert.IsEmpty(RoomBuildPipeline.FindUnknownTiles(room, registry.Add(TestRoom.Gate, _ => { })));
        }

        [Test]
        public void DoorsAreBuiltPerSideWithTheSavedIdFormat()
        {
            var room = Layout.Room("Hub", new[] { West, East, North }, start: true, edit: tiles =>
            {
                Fill(tiles, West, RoomDefBase.LockedDoor);
                Fill(tiles, East, RoomDefBase.BossDoor);
                Fill(tiles, North, RoomDefBase.Shutter);
            });
            var world = Layout.World("Vault", 1, 1, room);
            var dressed = new List<DoorKind>();

            var result = RoomBuildPipeline.Build(world, room, root.transform, new TileBuilderRegistry().Skip(".#P"),
                new RoomBuildSettings { DoorHost = new Doors(), DoorLayer = 2, DressDoor = b => dressed.Add(b.Kind) });

            CollectionAssert.AreEqual(new[] { DoorKind.Locked, DoorKind.Boss, DoorKind.Shutter }, result.Doors.Select(d => d.Kind));
            CollectionAssert.AreEqual(new[] { DoorKind.Locked, DoorKind.Boss, DoorKind.Shutter }, dressed);
            CollectionAssert.AreEqual(new[] { "Vault/Hub/door-West", "Vault/Hub/door-East", null },
                result.Doors.Select(d => d.GetComponent<Persistent>()?.Id), "shutters open again by themselves, so they aren't saved");
            Assert.IsTrue(result.Doors.All(d => d.transform.parent == root.transform && d.gameObject.layer == 2));
            Assert.IsEmpty(result.UnknownTiles);
        }

        [Test]
        public void IdsKeepTheFormatsSavesUse()
        {
            var room = Layout.Room("Entry", start: true);
            var world = Layout.World("Sunken Vault", 1, 1, room);
            string roomId = PersistentIds.ForRoom(world, room);
            Assert.AreEqual("Sunken Vault/Entry", roomId);
            Assert.AreEqual("Sunken Vault/Entry/4,5", PersistentIds.ForTile(roomId, 4, 5));
            Assert.AreEqual("Sunken Vault/Entry/door-North", PersistentIds.ForDoor(roomId, North));

            world.id = "vault";
            room.id = "entry";
            Assert.AreEqual("vault/entry", PersistentIds.ForRoom(world, room), "ids come from WorldDefBase.Id and RoomDefBase.Id");
            Assert.Throws<ArgumentNullException>(() => PersistentIds.ForRoom(null, room));
            Assert.Throws<ArgumentNullException>(() => PersistentIds.ForRoom(world, null));
        }

        [Test]
        public void DugIdsRoundTripAndOtherIdsDoNotParse()
        {
            var room = Layout.Room("Field", start: true);
            var world = Layout.World("Plains", 1, 1, room);
            string roomId = PersistentIds.ForRoom(world, room);
            string id = PersistentIds.ForDug(roomId, 3, 4);
            Assert.AreEqual("Plains/Field/dig/3,4", id, "the format saves have always used");

            Assert.IsTrue(PersistentIds.TryParseDug(id, out string parsedRoom, out var cell));
            Assert.AreEqual(roomId, parsedRoom);
            Assert.AreEqual(new Vector2Int(3, 4), cell);
            Assert.IsTrue(PersistentIds.TryParseDug("Plains/Field/dig/12,0", out _, out cell));
            Assert.AreEqual(new Vector2Int(12, 0), cell);

            foreach (var other in new[]
                     {
                         null, "", "Plains/Field/3,4", PersistentIds.ForDoor(roomId, North), "/dig/3,4", "Plains/Field/dig/",
                         "Plains/Field/dig/3", "Plains/Field/dig/3,4,5", "Plains/Field/dig/a,4", "Plains/Field/dig/-1,4",
                         "Plains/Field/dig/3, 4", "Plains/Field/dig/+3,4", "Plains/Field/dig/99999999999,4",
                     })
            {
                Assert.IsFalse(PersistentIds.TryParseDug(other, out string none, out var noCell), $"\"{other}\" isn't a dug tile");
                Assert.IsNull(none);
                Assert.AreEqual(default(Vector2Int), noCell);
            }
        }

        [Test]
        public void TilesSitOnTheGridsPlane()
        {
            RoomGrid.Current = new RoomGrid(10, 8, 1f, RoomPlane.XY);
            var room = Layout.Room("A", start: true);
            var world = Layout.World("W", 1, 1, room);
            var positions = new Dictionary<Vector2Int, Vector3>();
            RoomBuildPipeline.Build(world, room, root.transform,
                new TileBuilderRegistry().Add(".#P", t => positions[new Vector2Int(t.Column, t.Row)] = t.LocalPosition));

            Assert.AreEqual(80, positions.Count);
            Assert.AreEqual(RoomGrid.Current.TileCenter(2, 5), positions[new Vector2Int(2, 5)]);
            Assert.IsTrue(positions.Values.All(p => p.z == 0f), "on XY, tiles lie in the room's plane");
            Assert.Greater(positions[new Vector2Int(0, 7)].y, positions[new Vector2Int(0, 0)].y, "row 7 is north of row 0");
        }

        [Test]
        public void TheRegistryAndArgumentsAreChecked()
        {
            var registry = new TileBuilderRegistry();
            Assert.Throws<ArgumentException>(() => registry.Add("", _ => { }));
            Assert.Throws<ArgumentNullException>(() => registry.Add("a", null));
            int first = 0, second = 0;
            registry.Add('a', _ => first++).Add("ab", _ => second++);
            Assert.IsTrue(registry.TryGet('a', out var build) && registry.Contains('b') && !registry.Contains('c'));
            build(default);
            Assert.AreEqual((0, 1), (first, second), "a later Add replaces the builder");
            CollectionAssert.AreEquivalent(new[] { 'a', 'b' }, registry.Tiles);

            var room = Layout.Room("A", start: true);
            var world = Layout.World("W", 1, 1, room);
            Assert.Throws<ArgumentNullException>(() => RoomBuildPipeline.Build(null, room, root.transform, registry));
            Assert.Throws<ArgumentNullException>(() => RoomBuildPipeline.Build(world, null, root.transform, registry));
            Assert.Throws<ArgumentNullException>(() => RoomBuildPipeline.Build(world, room, null, registry));
            Assert.Throws<ArgumentNullException>(() => RoomBuildPipeline.Build(world, room, root.transform, null));

            room.rows[1] = "#";   // the wrong size: nothing is built
            LogAssert.Expect(LogType.Warning, new Regex("doesn't match the 10 x 8 room grid"));
            var result = RoomBuildPipeline.Build(world, room, root.transform, registry);
            Assert.AreEqual(0, result.TilesBuilt);
            Assert.IsEmpty(RoomBuildPipeline.FindUnknownTiles(room, registry));
        }
    }
}

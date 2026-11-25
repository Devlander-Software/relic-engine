using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Devlander.RelicEngine.Tests
{
    // A tiny game for the tests: three items and a few verbs.
    public sealed class TestCatalog : IItemCatalog
    {
        public const int Sword = 1, Gloves = 2, Key = 3;
        public static readonly TestCatalog Instance = new TestCatalog();

        public bool TryParse(string key, out int id)
        {
            switch (key)
            {
                case "sword": id = Sword; return true;
                case "gloves": id = Gloves; return true;
                case "key": id = Key; return true;
                default: id = Inventory.NoItem; return false;
            }
        }

        public int MaxCount(int id) => id == Key ? 3 : int.MaxValue;

        public static Inventory NewInventory() => new Inventory(Instance);

        public static ConditionEvaluator NewEvaluator(params (string verb, string condition)[] verbs)
        {
            var map = new Dictionary<string, string>();
            foreach (var (verb, condition) in verbs) map[verb] = condition;
            return new ConditionEvaluator(new ConditionVocabulary(Instance, map));
        }
    }

    public sealed class TestRoom : RoomDefBase
    {
        public const char Pit = 'O';
        public const char Down = 'D';
        public const char Gate = 'G';   // needs the sword

        static readonly TileSet Set = new TileSet(".#PLBSOD" + Ladder + Gate, tile => tile switch
        {
            Wall => null,
            Pit => null,
            Gate => "sword",
            LockedDoor => "key",
            _ => "",
        });

        protected override TileSet Tiles => Set;
    }

    public sealed class TestWorld : WorldDefBase
    {
    }

    // Builds rooms and worlds for the tests. Rooms are walled, with the doorways you ask for opened.
    public static class Layout
    {
        static readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

        public static void DestroyAll()
        {
            foreach (var o in created) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            created.Clear();
        }

        public static TestRoom Room(string name = "room", RoomDefBase.Side[] open = null, char door = '.', Action<char[,]> edit = null, bool start = false)
        {
            var grid = RoomGrid.Current;
            var tiles = new char[grid.Cols, grid.Rows];
            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    bool edge = c == 0 || r == 0 || c == grid.Cols - 1 || r == grid.Rows - 1;
                    tiles[c, r] = edge ? RoomDefBase.Wall : RoomDefBase.Floor;
                }
            }

            foreach (var side in open ?? Array.Empty<RoomDefBase.Side>())
            {
                foreach (var (cell, _) in RoomDefBase.DoorCells(side)) tiles[cell.x, cell.y] = door;
            }

            if (start) tiles[2, 2] = RoomDefBase.Start;
            edit?.Invoke(tiles);

            var room = ScriptableObject.CreateInstance<TestRoom>();
            created.Add(room);
            room.name = name;
            room.rows = new string[grid.Rows];
            for (int r = 0; r < grid.Rows; r++)
            {
                var chars = new char[grid.Cols];
                for (int c = 0; c < grid.Cols; c++) chars[c] = tiles[c, r];
                room.rows[grid.Rows - 1 - r] = new string(chars);
            }

            return room;
        }

        // A world of width x height rooms; a null entry leaves the slot empty.
        public static TestWorld World(string name, int width, int height, params RoomDefBase[] rooms)
        {
            var world = ScriptableObject.CreateInstance<TestWorld>();
            created.Add(world);
            world.name = name;
            world.width = width;
            world.height = height;
            world.rooms = rooms;
            return world;
        }
    }

    // Runs a type's [RuntimeInitializeOnLoadMethod(SubsystemRegistration)] method, as Unity does when play starts.
    public static class PlayStart
    {
        public static void Reset(Type type)
        {
            foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var hook = (RuntimeInitializeOnLoadMethodAttribute)Attribute.GetCustomAttribute(method, typeof(RuntimeInitializeOnLoadMethodAttribute));
                if (hook != null && hook.loadType == RuntimeInitializeLoadType.SubsystemRegistration)
                {
                    method.Invoke(null, null);
                    return;
                }
            }

            throw new InvalidOperationException($"{type.Name} has no reset that runs when play starts");
        }
    }

    public sealed class TestFloodRules : IFloodRules
    {
        public ConditionEvaluator Conditions { get; } = TestCatalog.NewEvaluator();
        public bool IsStairs(char tile) => tile == TestRoom.Down;
        public bool IsPit(char tile) => tile == TestRoom.Pit;
        // How many tiles a hop clears (0: no hop).
        public int Span { get; set; }
        public int PitSpan(Inventory items) => Span;

        public bool CanPassDoor(char door, WorldDefBase world, RoomDefBase room, Inventory items, int lockedDoors) =>
            door == RoomDefBase.LockedDoor ? items.InDungeon(world.name, "Key") >= lockedDoors : door == RoomDefBase.Shutter;

        public IEnumerable<TileNode> ExtraMoves(TileNode from, RoomDefBase room, Inventory items) => Array.Empty<TileNode>();
    }
}

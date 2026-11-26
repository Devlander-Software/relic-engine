using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // The tile characters a game's rooms may use, and what each one needs to walk through (condition syntax):
    // "" always passable, null never, anything else is a condition (see ConditionEvaluator).
    // Each tile can also carry a description and a colour (Describe): the room inspector lists them as the legend, and the
    // room painter paints with the colours. The engine's own tiles (floor, wall, start, doors, ladder) have defaults.
    public sealed class TileSet
    {
        readonly string legend;
        readonly Func<char, string> pass;
        readonly Dictionary<char, (string description, Color color)> info = new Dictionary<char, (string, Color)>();

        public TileSet(string legend, Func<char, string> passCondition)
        {
            this.legend = legend ?? throw new ArgumentNullException(nameof(legend));
            pass = passCondition ?? throw new ArgumentNullException(nameof(passCondition));
        }

        public string Legend => legend;

        public bool IsKnown(char tile) => legend.IndexOf(tile) >= 0;

        // What the player needs to get through a tile: "" always, null never.
        public string PassCondition(char tile) => pass(tile);

        // Walkable with no items at all.
        public bool Walkable(char tile) => pass(tile) == "";

        public bool OpensDoorway(char tile) => Walkable(tile) || RoomDefBase.IsDoor(tile);

        // Gives a tile a description and a colour for the legend and the painter. Returns this, so calls chain.
        public TileSet Describe(char tile, string description, Color color)
        {
            if (!IsKnown(tile)) throw new ArgumentException($"'{tile}' isn't in this tile set's legend", nameof(tile));
            info[tile] = (description ?? "", color);
            return this;
        }

        // What a tile is: the description it was given, the engine's default for its own tiles, or "".
        public string DescriptionOf(char tile) =>
            info.TryGetValue(tile, out var entry) ? entry.description : DefaultDescription(tile);

        // The tile's colour in previews and the painter: the colour it was given, the engine's default for its own tiles,
        // or a colour picked from the character so different tiles still look different.
        public Color ColorOf(char tile) =>
            info.TryGetValue(tile, out var entry) ? entry.color : DefaultColor(tile);

        public bool IsDescribed(char tile) => info.ContainsKey(tile);

        static string DefaultDescription(char tile) => tile switch
        {
            RoomDefBase.Floor => "floor",
            RoomDefBase.Wall => "wall",
            RoomDefBase.Start => "player start",
            RoomDefBase.LockedDoor => "locked door (doorways only)",
            RoomDefBase.BossDoor => "boss door (doorways only)",
            RoomDefBase.Shutter => "shutter (doorways only)",
            RoomDefBase.Ladder => "ladder (side-view rooms)",
            _ => "",
        };

        static Color DefaultColor(char tile)
        {
            switch (tile)
            {
                case RoomDefBase.Floor: return new Color(0.80f, 0.80f, 0.76f);
                case RoomDefBase.Wall: return new Color(0.30f, 0.30f, 0.34f);
                case RoomDefBase.Start: return new Color(0.35f, 0.80f, 0.40f);
                case RoomDefBase.LockedDoor: return new Color(0.70f, 0.50f, 0.20f);
                case RoomDefBase.BossDoor: return new Color(0.75f, 0.20f, 0.25f);
                case RoomDefBase.Shutter: return new Color(0.55f, 0.57f, 0.62f);
                case RoomDefBase.Ladder: return new Color(0.55f, 0.38f, 0.22f);
            }

            // Spread the characters round the colour wheel; the same character always gets the same colour.
            float hue = (tile * 0.618034f) % 1f;
            return Color.HSVToRGB(hue, 0.55f, 0.85f);
        }

        // Just floor, walls, a player start and the three door kinds. Useful for tests and prototypes.
        public static TileSet Basic { get; } = new TileSet(
            "" + RoomDefBase.Floor + RoomDefBase.Wall + RoomDefBase.Start + RoomDefBase.LockedDoor + RoomDefBase.BossDoor + RoomDefBase.Shutter,
            tile => tile == RoomDefBase.Wall ? null : "");
    }
}

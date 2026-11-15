using System;

namespace Devlander.RelicEngine
{
    // The tile characters a game's rooms may use, and what each one needs to walk through (condition syntax):
    // "" always passable, null never, anything else is a condition (see ConditionEvaluator).
    public sealed class TileSet
    {
        readonly string legend;
        readonly Func<char, string> pass;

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

        // Just floor, walls, a player start and the three door kinds. Useful for tests and prototypes.
        public static TileSet Basic { get; } = new TileSet(
            "" + RoomDefBase.Floor + RoomDefBase.Wall + RoomDefBase.Start + RoomDefBase.LockedDoor + RoomDefBase.BossDoor + RoomDefBase.Shutter,
            tile => tile == RoomDefBase.Wall ? null : "");
    }
}

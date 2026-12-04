namespace Devlander.RelicEngine.Samples.MinimalAdventure2D
{
    // A room for this sample: the engine's tiles (floor, wall, player start, locked door) plus two chests.
    // K is a chest holding the key, T a chest holding the treasure.
    public sealed class Room2D : RoomDefBase
    {
        public const char KeyChest = 'K';
        public const char TreasureChest = 'T';

        // Floor and the player start are open; walls and chests block. Doors are left to the flood rules.
        static readonly TileSet Set = new TileSet(
            "" + Floor + Wall + Start + LockedDoor + KeyChest + TreasureChest,
            tile => tile == Wall || tile == KeyChest || tile == TreasureChest ? null : "");

        protected override TileSet Tiles => Set;

        // The item in a chest tile, or Inventory.NoItem for any other tile.
        public static int ItemIn(char tile) =>
            tile == KeyChest ? Items2D.Key : tile == TreasureChest ? Items2D.Treasure : Inventory.NoItem;
    }
}

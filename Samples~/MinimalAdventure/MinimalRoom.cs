namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // A room for this sample: the engine's tiles (floor, wall, player start, locked door) plus two chests.
    // K is a chest holding the key, T a chest holding the treasure.
    public sealed class MinimalRoom : RoomDefBase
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
            tile == KeyChest ? MinimalItems.Key : tile == TreasureChest ? MinimalItems.Treasure : Inventory.NoItem;
    }
}

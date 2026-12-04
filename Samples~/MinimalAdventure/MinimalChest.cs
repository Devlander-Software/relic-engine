using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // What a chest needs from the game: who gets its item, and the interact key's label for its prompt.
    public interface IChestOwner
    {
        void Give(int item);
        string InteractLabel { get; }
    }

    // A chest that hands one item to its owner. LootContainerBase opens it once, swings the lid, shows the prompt and
    // marks the chest's Persistent done, so a save keeps it open.
    public sealed class MinimalChest : LootContainerBase
    {
        IChestOwner owner;

        public int Item { get; private set; }

        // The lid hangs from a hinge on the chest's back edge, so it swings up and away from the camera.
        protected override float OpenPitchDegrees => 110f;

        protected override string ClosedPrompt => $"{owner.InteractLabel}: Open";

        public void Setup(IChestOwner chestOwner, int item, Transform hinge)
        {
            owner = chestOwner;
            Item = item;
            Lid = hinge;
        }

        protected override void OnOpened(IActor actor) => owner.Give(Item);
    }
}

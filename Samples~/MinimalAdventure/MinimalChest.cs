using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // A chest that hands one item to the sample's game. LootContainerBase opens it once, swings the lid and shows the prompt.
    public sealed class MinimalChest : LootContainerBase
    {
        MinimalAdventureBootstrap game;

        public int Item { get; private set; }

        // The lid hangs from a hinge on the chest's back edge, so it swings up and away from the camera.
        protected override float OpenPitchDegrees => 110f;

        protected override string ClosedPrompt => $"{game.InteractLabel}: Open";

        public void Setup(MinimalAdventureBootstrap owner, int item, Transform hinge)
        {
            game = owner;
            Item = item;
            Lid = hinge;
        }

        protected override void OnOpened(IActor actor) => game.Give(Item);
    }
}

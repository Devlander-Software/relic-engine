using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure2D
{
    // What a chest needs from the game: who gets its item, and the interact key's label for its prompt.
    public interface IChestOwner
    {
        void Give(int item);
        string InteractLabel { get; }
    }

    // A chest that hands one item to its owner. LootContainerBase opens it once and shows the prompt. A 2D chest has no
    // lid to swing, so opening darkens the lid sprite instead.
    public sealed class Chest2D : LootContainerBase
    {
        static readonly Color OpenLid = new Color(0.25f, 0.16f, 0.1f);

        IChestOwner owner;
        SpriteRenderer lid;

        public int Item { get; private set; }

        protected override string ClosedPrompt => $"{owner.InteractLabel}: Open";

        public void Setup(IChestOwner chestOwner, int item, SpriteRenderer lidSprite)
        {
            owner = chestOwner;
            Item = item;
            lid = lidSprite;
        }

        protected override void Open()
        {
            base.Open();
            if (lid != null) lid.color = OpenLid;
        }

        protected override void OnOpened(IActor actor) => owner.Give(Item);
    }
}

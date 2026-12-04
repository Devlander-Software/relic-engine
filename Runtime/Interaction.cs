using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// Whoever interacts with the world (usually the player character).
    /// </summary>
    public interface IActor
    {
        /// <summary>
        /// Where the actor is. MonoBehaviours provide this already.
        /// </summary>
        Transform transform { get; }
    }

    /// <summary>
    /// Something the actor can use by facing it and pressing the interact key.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// Returns whether anything happened.
        /// </summary>
        bool Interact(IActor actor);
    }

    /// <summary>
    /// Something that shows a hint ("E: Open") while the actor faces it.
    /// </summary>
    public interface IPrompt
    {
        /// <summary>
        /// The HUD hint for the nearest thing, such as "E: Open". Null or empty for none.
        /// </summary>
        string Prompt { get; }
    }

    /// <summary>
    /// Formats interaction prompts with the current interact key label so remapping updates every hint.
    /// </summary>
    public static class InteractionPrompts
    {
        /// <summary>
        /// Hook returning the display label for the interact key (defaults to "E").
        /// </summary>
        public static Func<string> KeyLabel { get; set; } = () => "E";

        /// <summary>
        /// Formats "&lt;key&gt;: &lt;verb&gt;" using KeyLabel (falling back to "E" when null or empty).
        /// </summary>
        public static string Format(string verb)
        {
            string key = KeyLabel != null ? KeyLabel() : null;
            if (string.IsNullOrEmpty(key)) key = "E";
            return string.IsNullOrEmpty(verb) ? key : $"{key}: {verb}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionState() => KeyLabel = () => "E";
    }

    /// <summary>
    /// A reusable persistent chest / loot container that opens once, rotates its lid hinge, marks its Persistent state
    /// done, and invokes a game-supplied reward callback.
    /// </summary>
    public abstract class LootContainerBase : MonoBehaviour, IInteractable, IPrompt, IPersistentRestorable
    {
        /// <summary>
        /// Whether it has been opened, now or in a loaded save.
        /// </summary>
        public bool Opened { get; private set; }
        protected Transform Lid { get; set; }
        protected virtual float OpenPitchDegrees => -110f;
        protected virtual string ClosedPrompt => InteractionPrompts.Format("Open");

        /// <summary>
        /// The open prompt until it's opened, then none.
        /// </summary>
        public virtual string Prompt => Opened ? null : ClosedPrompt;

        /// <summary>
        /// Opens it once: swings the lid, marks it done (Persistent) and gives the reward (OnOpened). False when
        /// already open.
        /// </summary>
        public bool Interact(IActor actor)
        {
            if (Opened)
            {
                return false;
            }

            Open();
            Persistent.MarkDone(gameObject);
            OnOpened(actor);
            return true;
        }

        /// <summary>
        /// After a load: shows it open without giving the reward again. Keeps it in the world.
        /// </summary>
        public bool RestoreDone()
        {
            RestoreOpened();
            return true;
        }

        /// <summary>
        /// Already opened in a loaded save: open visually, without granting the reward again.
        /// </summary>
        public void RestoreOpened()
        {
            if (!Opened) Open();
        }

        protected virtual void Open()
        {
            Opened = true;
            if (Lid != null)
            {
                Lid.localRotation = Quaternion.Euler(OpenPitchDegrees, 0f, 0f) * Lid.localRotation;
            }
        }

        protected abstract void OnOpened(IActor actor);
    }

    /// <summary>
    /// A reusable shop counter that displays a rotating ware, checks currency when interacted with, grants the
    /// purchase, and optionally marks itself sold out (persisted across saves).
    /// </summary>
    public abstract class ShopCounterBase : MonoBehaviour, IInteractable, IPrompt, IPersistentRestorable
    {
        /// <summary>
        /// Whether a one-time ware has been bought, now or in a loaded save.
        /// </summary>
        public bool SoldOut { get; private set; }
        protected Transform Ware { get; set; }
        protected virtual float SpinSpeedDegreesPerSec => 60f;

        protected abstract int Price { get; }
        protected abstract bool OneTimePurchase { get; }
        protected abstract string WareDisplayName { get; }
        protected virtual string CurrencyName => "coins";

        /// <summary>
        /// "Sold out", or the buy prompt with the ware, price and currency.
        /// </summary>
        public virtual string Prompt => SoldOut ? "Sold out" : InteractionPrompts.Format($"Buy {WareDisplayName} for {Price} {CurrencyName}");

        protected virtual void Update()
        {
            if (Ware != null)
            {
                Ware.Rotate(0f, SpinSpeedDegreesPerSec * Time.deltaTime, 0f, Space.World);
            }
        }

        /// <summary>
        /// Buys the ware: spends Price through TrySpend and gives it (GrantPurchase); a one-time ware then sells out
        /// and is marked done (Persistent). Without the money, OnInsufficientFunds. False when sold out.
        /// </summary>
        public bool Interact(IActor actor)
        {
            if (SoldOut)
            {
                return false;
            }

            if (!TrySpend(actor, Price))
            {
                OnInsufficientFunds(actor, Price);
                return true;
            }

            GrantPurchase(actor);

            if (OneTimePurchase)
            {
                SetSoldOut();
                Persistent.MarkDone(gameObject);
            }

            return true;
        }

        /// <summary>
        /// After a load: shows it sold out. Keeps it in the world.
        /// </summary>
        public bool RestoreDone()
        {
            SetSoldOut();
            return true;
        }

        /// <summary>
        /// Marks it sold out and hides the ware.
        /// </summary>
        public virtual void SetSoldOut()
        {
            SoldOut = true;
            if (Ware != null)
            {
                Ware.gameObject.SetActive(false);
            }
        }

        protected abstract bool TrySpend(IActor actor, int price);
        protected abstract void OnInsufficientFunds(IActor actor, int price);
        protected abstract void GrantPurchase(IActor actor);
    }

    /// <summary>
    /// A simple cycling-line speaker (e.g. a shopkeeper or sign) that displays lines in sequence.
    /// </summary>
    public abstract class BarkSpeakerBase : MonoBehaviour, IInteractable, IPrompt
    {
        int lineIndex;
        protected abstract string[] BarkLines { get; }
        protected virtual float MessageDuration => 3.5f;
        /// <summary>
        /// The talk prompt.
        /// </summary>
        public virtual string Prompt => InteractionPrompts.Format("Talk");

        /// <summary>
        /// Shows the next line (ShowLine), cycling back to the first after the last. False when there are no lines.
        /// </summary>
        public bool Interact(IActor actor)
        {
            var lines = BarkLines;
            if (lines == null || lines.Length == 0) return false;
            ShowLine(actor, lines[lineIndex], MessageDuration);
            lineIndex = (lineIndex + 1) % lines.Length;
            return true;
        }

        protected abstract void ShowLine(IActor actor, string text, float duration);
    }

    /// <summary>
    /// A reusable milestone altar that grants one-time persistent rewards when a collectible count reaches each
    /// threshold.
    /// </summary>
    public abstract class MilestoneAltarBase : MonoBehaviour, IInteractable, IPrompt
    {
        /// <summary>
        /// One reward: given once when the count reaches Threshold.
        /// </summary>
        public struct Milestone
        {
            /// <summary>
            /// The count that earns the reward.
            /// </summary>
            public int Threshold;
            /// <summary>
            /// Names the milestone in its saved key ("&lt;room id&gt;/altar/&lt;id&gt;").
            /// </summary>
            public string Id;
            /// <summary>
            /// What the game shows when the reward is given.
            /// </summary>
            public string Message;

            /// <summary>
            /// A milestone at threshold, saved under id, showing message.
            /// </summary>
            public Milestone(int threshold, string id, string message)
            {
                Threshold = threshold;
                Id = id;
                Message = message;
            }
        }

        protected string RoomId { get; set; }
        /// <summary>
        /// The HUD hint near the altar.
        /// </summary>
        public abstract string Prompt { get; }
        protected abstract Milestone[] GetMilestones();
        protected abstract int CurrentCount { get; }

        protected string MilestoneKey(string id) => $"{RoomId}/altar/{id}";

        /// <summary>
        /// Gives the first milestone reached but not yet claimed. Otherwise tells the player the next threshold
        /// (OnNoMilestoneReady) or that all are claimed (OnAllMilestonesClaimed).
        /// </summary>
        public bool Interact(IActor actor)
        {
            var milestones = GetMilestones();
            int count = CurrentCount;
            foreach (var m in milestones)
            {
                string key = MilestoneKey(m.Id);
                if (IsMilestoneDone(key) || count < m.Threshold) continue;
                MarkMilestoneDone(key);
                GrantMilestoneReward(actor, m);
                return true;
            }

            int nextIndex = Array.FindIndex(milestones, m => !IsMilestoneDone(MilestoneKey(m.Id)));
            if (nextIndex < 0)
            {
                OnAllMilestonesClaimed(actor, count);
            }
            else
            {
                OnNoMilestoneReady(actor, count, milestones[nextIndex].Threshold);
            }

            return true;
        }

        protected abstract bool IsMilestoneDone(string key);
        protected abstract void MarkMilestoneDone(string key);
        protected abstract void GrantMilestoneReward(IActor actor, Milestone milestone);
        protected abstract void OnNoMilestoneReady(IActor actor, int currentCount, int nextThreshold);

        /// <summary>
        /// Called when every milestone has already been claimed. Default forwards to OnNoMilestoneReady with
        /// nextThreshold = 0 so existing subclasses continue working without changes.
        /// </summary>
        protected virtual void OnAllMilestonesClaimed(IActor actor, int currentCount)
        {
            OnNoMilestoneReady(actor, currentCount, 0);
        }
    }
}

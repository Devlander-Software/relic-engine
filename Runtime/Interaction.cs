using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // Whoever interacts with the world (usually the player character).
    public interface IActor
    {
        Transform transform { get; }
    }

    // Something the actor can use by facing it and pressing the interact key.
    public interface IInteractable
    {
        // Returns whether anything happened.
        bool Interact(IActor actor);
    }

    // Something that shows a hint ("E: Open") while the actor faces it.
    public interface IPrompt
    {
        string Prompt { get; }
    }

    // Formats interaction prompts with the current interact key label so remapping updates every hint.
    public static class InteractionPrompts
    {
        // Hook returning the display label for the interact key (defaults to "E").
        public static Func<string> KeyLabel { get; set; } = () => "E";

        // Formats "<key>: <verb>" using KeyLabel (falling back to "E" when null or empty).
        public static string Format(string verb)
        {
            string key = KeyLabel != null ? KeyLabel() : null;
            if (string.IsNullOrEmpty(key)) key = "E";
            return string.IsNullOrEmpty(verb) ? key : $"{key}: {verb}";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSessionState() => KeyLabel = () => "E";
    }

    // A reusable persistent chest / loot container that opens once, rotates its lid hinge,
    // marks its Persistent state done, and invokes a game-supplied reward callback.
    public abstract class LootContainerBase : MonoBehaviour, IInteractable, IPrompt, IPersistentRestorable
    {
        public bool Opened { get; private set; }
        protected Transform Lid { get; set; }
        protected virtual float OpenPitchDegrees => -110f;
        protected virtual string ClosedPrompt => InteractionPrompts.Format("Open");

        public virtual string Prompt => Opened ? null : ClosedPrompt;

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

        public bool RestoreDone()
        {
            RestoreOpened();
            return true;
        }

        // Already opened in a loaded save: open visually, without granting the reward again.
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

    // A reusable shop counter that displays a rotating ware, checks currency when interacted with,
    // grants the purchase, and optionally marks itself sold out (persisted across saves).
    public abstract class ShopCounterBase : MonoBehaviour, IInteractable, IPrompt, IPersistentRestorable
    {
        public bool SoldOut { get; private set; }
        protected Transform Ware { get; set; }
        protected virtual float SpinSpeedDegreesPerSec => 60f;

        protected abstract int Price { get; }
        protected abstract bool OneTimePurchase { get; }
        protected abstract string WareDisplayName { get; }
        protected virtual string CurrencyName => "coins";

        public virtual string Prompt => SoldOut ? "Sold out" : InteractionPrompts.Format($"Buy {WareDisplayName} for {Price} {CurrencyName}");

        protected virtual void Update()
        {
            if (Ware != null)
            {
                Ware.Rotate(0f, SpinSpeedDegreesPerSec * Time.deltaTime, 0f, Space.World);
            }
        }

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

        public bool RestoreDone()
        {
            SetSoldOut();
            return true;
        }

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

    // A simple cycling-line speaker (e.g. a shopkeeper or sign) that displays lines in sequence.
    public abstract class BarkSpeakerBase : MonoBehaviour, IInteractable, IPrompt
    {
        int lineIndex;
        protected abstract string[] BarkLines { get; }
        protected virtual float MessageDuration => 3.5f;
        public virtual string Prompt => InteractionPrompts.Format("Talk");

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

    // A reusable milestone altar that grants one-time persistent rewards when a collectible count reaches each threshold.
    public abstract class MilestoneAltarBase : MonoBehaviour, IInteractable, IPrompt
    {
        public struct Milestone
        {
            public int Threshold;
            public string Id;
            public string Message;

            public Milestone(int threshold, string id, string message)
            {
                Threshold = threshold;
                Id = id;
                Message = message;
            }
        }

        protected string RoomId { get; set; }
        public abstract string Prompt { get; }
        protected abstract Milestone[] GetMilestones();
        protected abstract int CurrentCount { get; }

        protected string MilestoneKey(string id) => $"{RoomId}/altar/{id}";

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

        // Called when every milestone has already been claimed. Default forwards to OnNoMilestoneReady with
        // nextThreshold = 0 so existing subclasses continue working without changes.
        protected virtual void OnAllMilestonesClaimed(IActor actor, int currentCount)
        {
            OnNoMilestoneReady(actor, currentCount, 0);
        }
    }
}

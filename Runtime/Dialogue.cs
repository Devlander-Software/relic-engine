using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // A small, deterministic dialogue graph. Conditions use the same item/flag expressions as room gates, and
    // choices carry structured effects so runtime conversations and progression logic share one source of truth.
    public sealed class DialogueEffect
    {
        public int Take;          // item id, Inventory.NoItem for none
        public int TakeCount = 1;
        public int Give;
        public int GiveCount = 1;
        public string[] SetFlags = Array.Empty<string>();
        public string[] ClearFlags = Array.Empty<string>();

        public bool CanApply(Inventory inventory) => Take == Inventory.NoItem || inventory.Has(Take, TakeCount);

        public bool Apply(Inventory inventory)
        {
            if (!CanApply(inventory)) return false;
            bool changed = false;
            if (Take != Inventory.NoItem)
            {
                inventory.Remove(Take, TakeCount);
                changed = true;
            }

            if (Give != Inventory.NoItem)
            {
                inventory.Add(Give, GiveCount);
                changed = true;
            }

            foreach (string flag in SetFlags ?? Array.Empty<string>()) changed |= inventory.Flags.Add(flag);
            foreach (string flag in ClearFlags ?? Array.Empty<string>()) changed |= inventory.Flags.Remove(flag);
            return changed;
        }
    }

    public sealed class DialogueChoice
    {
        public string Text;
        public string Condition;
        public int Next = -1;
        public DialogueEffect Effect;
        // Progression logic takes affirmative, progression-bearing choices. Cosmetic choices ("Rest here") stay runtime-only.
        public bool AdvancesLogic;
    }

    public sealed class DialogueNode
    {
        public string Condition;
        public string Text;
        public int Next = -1;
        public DialogueChoice[] Choices = Array.Empty<DialogueChoice>();
    }

    public sealed class NpcDef
    {
        public string Id;
        public string Name;
        public Color Color;
        public DialogueNode[] Nodes;

        // The first entry node whose condition holds. Nodes that a line or choice leads to are continuations, never
        // openings, even with no condition of their own.
        public int Start(Inventory inventory, ConditionEvaluator conditions)
        {
            var continuations = new HashSet<int>();
            foreach (var node in Nodes)
            {
                if (node.Next >= 0) continuations.Add(node.Next);
                foreach (var choice in node.Choices) if (choice.Next >= 0) continuations.Add(choice.Next);
            }

            for (int i = 0; i < Nodes.Length; i++)
            {
                if (!continuations.Contains(i) && conditions.Evaluate(Nodes[i].Condition, inventory)) return i;
            }

            return -1;
        }

        // Applies at most one beneficial choice. Progression logic repeats until the whole trade chain settles.
        public bool Progress(Inventory inventory, ConditionEvaluator conditions)
        {
            int node = Start(inventory, conditions);
            if (node < 0) return false;
            foreach (var choice in Nodes[node].Choices)
            {
                if (!choice.AdvancesLogic || !conditions.Evaluate(choice.Condition, inventory) || choice.Effect == null) continue;
                if (choice.Effect.Apply(inventory)) return true;
            }

            return false;
        }

        public List<string> Validate(ConditionEvaluator conditions)
        {
            var errors = new List<string>();
            if (Nodes == null || Nodes.Length == 0)
            {
                errors.Add("has no dialogue nodes");
                return errors;
            }

            for (int i = 0; i < Nodes.Length; i++)
            {
                var node = Nodes[i];
                if (node == null)
                {
                    errors.Add($"node {i} is null");
                    continue;
                }

                CheckCondition(conditions, node.Condition, $"node {i} condition", errors);
                if (node.Next < -1 || node.Next >= Nodes.Length)
                {
                    errors.Add($"node {i} next {node.Next} is out of range (0..{Nodes.Length - 1})");
                }

                if (node.Choices == null) continue;
                for (int j = 0; j < node.Choices.Length; j++)
                {
                    var choice = node.Choices[j];
                    if (choice == null)
                    {
                        errors.Add($"node {i} choice {j} is null");
                        continue;
                    }

                    CheckCondition(conditions, choice.Condition, $"node {i} choice {j} condition", errors);
                    if (choice.Next < -1 || choice.Next >= Nodes.Length)
                    {
                        errors.Add($"node {i} choice {j} next {choice.Next} is out of range (0..{Nodes.Length - 1})");
                    }
                }
            }

            return errors;
        }

        static void CheckCondition(ConditionEvaluator conditions, string expression, string context, List<string> errors)
        {
            if (conditions == null || string.IsNullOrWhiteSpace(expression)) return;
            try
            {
                conditions.Check(expression);
            }
            catch (FormatException e)
            {
                errors.Add($"{context}: {e.Message}");
            }
        }
    }

    // What a conversation needs from the game around it.
    public interface IDialogueHost
    {
        Inventory Inventory { get; }
        ConditionEvaluator Conditions { get; }
        void DialogueMoved();                // the highlighted choice changed
        void DialogueSelected();             // a choice was taken
        void DialogueEffectApplied();        // a choice's effect changed the inventory (save here)
        void DialogueEnded();
    }

    public sealed class DialogueSession
    {
        readonly IDialogueHost host;
        readonly NpcDef npc;
        int node;

        public int OpenedFrame { get; } = Time.frameCount;
        public int ChoiceIndex { get; private set; }
        public string Speaker => npc.Name;
        public string Text => node >= 0 ? npc.Nodes[node].Text : "";
        public DialogueChoice[] Choices
        {
            get
            {
                if (node < 0) return Array.Empty<DialogueChoice>();
                var visible = new List<DialogueChoice>();
                foreach (var choice in npc.Nodes[node].Choices)
                {
                    if (host.Conditions.Evaluate(choice.Condition, host.Inventory)) visible.Add(choice);
                }

                return visible.ToArray();
            }
        }

        public DialogueSession(IDialogueHost host, NpcDef npc)
        {
            this.host = host;
            this.npc = npc;
            node = npc.Start(host.Inventory, host.Conditions);
        }

        public void Move(int direction)
        {
            int count = Choices.Length;
            if (count == 0) return;
            ChoiceIndex = (ChoiceIndex + direction + count) % count;
            host.DialogueMoved();
        }

        public void Advance()
        {
            if (Time.frameCount == OpenedFrame) return;
            var choices = Choices;
            if (choices.Length > 0)
            {
                Select(ChoiceIndex);
                return;
            }

            if (node < 0 || node >= npc.Nodes.Length)
            {
                host.DialogueEnded();
                return;
            }

            Go(npc.Nodes[node].Next);
        }

        public bool CanSelect(int index)
        {
            var choices = Choices;
            if (index < 0 || index >= choices.Length) return false;
            var choice = choices[index];
            return choice.Effect == null || (host.Inventory != null && choice.Effect.CanApply(host.Inventory));
        }

        public void Select(int index)
        {
            var choices = Choices;
            if (index < 0 || index >= choices.Length) return;
            var choice = choices[index];
            if (choice.Effect != null)
            {
                if (host.Inventory == null || !choice.Effect.CanApply(host.Inventory)) return;
                if (choice.Effect.Apply(host.Inventory)) host.DialogueEffectApplied();
            }

            host.DialogueSelected();
            Go(choice.Next);
        }

        void Go(int next)
        {
            ChoiceIndex = 0;
            if (next < 0)
            {
                host.DialogueEnded();
                return;
            }

            node = next;
        }
    }
}

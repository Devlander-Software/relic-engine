using System;
using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// A small, deterministic dialogue graph. Conditions use the same item/flag expressions as room gates, and choices
    /// carry structured effects so runtime conversations and progression logic share one source of truth.
    /// </summary>
    public sealed class DialogueEffect
    {
        /// <summary>
        /// item id, Inventory.NoItem for none
        /// </summary>
        public int Take;
        /// <summary>
        /// How many of Take it costs.
        /// </summary>
        public int TakeCount = 1;
        /// <summary>
        /// Item id handed over, Inventory.NoItem for none.
        /// </summary>
        public int Give;
        /// <summary>
        /// How many of Give it hands over.
        /// </summary>
        public int GiveCount = 1;
        /// <summary>
        /// Story flags it sets.
        /// </summary>
        public string[] SetFlags = Array.Empty<string>();
        /// <summary>
        /// Story flags it clears.
        /// </summary>
        public string[] ClearFlags = Array.Empty<string>();

        /// <summary>
        /// Whether the inventory can pay for it: there is nothing to take, or enough of Take.
        /// </summary>
        public bool CanApply(Inventory inventory) => Take == Inventory.NoItem || inventory.Has(Take, TakeCount);

        /// <summary>
        /// Takes, gives and sets or clears flags. False, changing nothing, when it can't be paid for; otherwise whether
        /// the inventory changed.
        /// </summary>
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

    /// <summary>
    /// One answer the player can pick, with the condition that shows it, where it leads and what it does.
    /// </summary>
    public sealed class DialogueChoice
    {
        /// <summary>
        /// The answer as shown.
        /// </summary>
        public string Text;
        /// <summary>
        /// When the choice is offered (condition syntax). Empty: always.
        /// </summary>
        public string Condition;
        /// <summary>
        /// The node the choice leads to, or -1 to end the conversation.
        /// </summary>
        public int Next = -1;
        /// <summary>
        /// What taking the choice does to the inventory, or null for nothing.
        /// </summary>
        public DialogueEffect Effect;
        /// <summary>
        /// Progression logic takes affirmative, progression-bearing choices. Cosmetic choices ("Rest here") stay
        /// runtime-only.
        /// </summary>
        public bool AdvancesLogic;
    }

    /// <summary>
    /// One thing a character says, with what comes next: the next node, or choices.
    /// </summary>
    public sealed class DialogueNode
    {
        /// <summary>
        /// When the conversation can open here (condition syntax). Continuation nodes, which lines and choices lead to,
        /// never open it.
        /// </summary>
        public string Condition;
        /// <summary>
        /// What the character says.
        /// </summary>
        public string Text;
        /// <summary>
        /// The node after this one when there are no choices, or -1 to end.
        /// </summary>
        public int Next = -1;
        /// <summary>
        /// The answers offered here. Empty for a plain line.
        /// </summary>
        public DialogueChoice[] Choices = Array.Empty<DialogueChoice>();
    }

    /// <summary>
    /// A character the player can talk to: who they are and their dialogue graph.
    /// </summary>
    public sealed class NpcDef
    {
        /// <summary>
        /// A stable id for the character.
        /// </summary>
        public string Id;
        /// <summary>
        /// The name shown as the speaker.
        /// </summary>
        public string Name;
        /// <summary>
        /// A colour for the character's name or portrait.
        /// </summary>
        public Color Color;
        /// <summary>
        /// The dialogue graph. Nodes refer to each other by index.
        /// </summary>
        public DialogueNode[] Nodes;

        /// <summary>
        /// The first entry node whose condition holds. Nodes that a line or choice leads to are continuations, never
        /// openings, even with no condition of their own.
        /// </summary>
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

        /// <summary>
        /// Applies at most one beneficial choice. Progression logic repeats until the whole trade chain settles.
        /// </summary>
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

        /// <summary>
        /// Checks the graph: no missing nodes or choices, every link in range, and every condition parses. Returns one
        /// message per problem.
        /// </summary>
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

    /// <summary>
    /// What a conversation needs from the game around it.
    /// </summary>
    public interface IDialogueHost
    {
        /// <summary>
        /// What the player has; conditions read it and effects change it.
        /// </summary>
        Inventory Inventory { get; }
        /// <summary>
        /// Evaluates the conditions on nodes and choices.
        /// </summary>
        ConditionEvaluator Conditions { get; }
        /// <summary>
        /// the highlighted choice changed
        /// </summary>
        void DialogueMoved();
        /// <summary>
        /// a choice was taken
        /// </summary>
        void DialogueSelected();
        /// <summary>
        /// a choice's effect changed the inventory (save here)
        /// </summary>
        void DialogueEffectApplied();
        /// <summary>
        /// The conversation is over: close the dialogue box.
        /// </summary>
        void DialogueEnded();
    }

    /// <summary>
    /// One conversation with a character: the node shown, the choices offered and the highlighted one.
    /// </summary>
    public sealed class DialogueSession
    {
        readonly IDialogueHost host;
        readonly NpcDef npc;
        int node;

        /// <summary>
        /// The frame the conversation opened; Advance ignores that frame, so the key that opened it doesn't also skip
        /// the first line.
        /// </summary>
        public int OpenedFrame { get; } = Time.frameCount;
        /// <summary>
        /// The highlighted choice.
        /// </summary>
        public int ChoiceIndex { get; private set; }
        /// <summary>
        /// The character's name.
        /// </summary>
        public string Speaker => npc.Name;
        /// <summary>
        /// What the character is saying, or empty when no node opened.
        /// </summary>
        public string Text => node >= 0 ? npc.Nodes[node].Text : "";
        /// <summary>
        /// The choices whose conditions hold, in order.
        /// </summary>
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

        /// <summary>
        /// Opens a conversation at the first node whose condition holds (NpcDef.Start).
        /// </summary>
        public DialogueSession(IDialogueHost host, NpcDef npc)
        {
            this.host = host;
            this.npc = npc;
            node = npc.Start(host.Inventory, host.Conditions);
        }

        /// <summary>
        /// Moves the highlight by direction (-1 up, 1 down), wrapping round.
        /// </summary>
        public void Move(int direction)
        {
            int count = Choices.Length;
            if (count == 0) return;
            ChoiceIndex = (ChoiceIndex + direction + count) % count;
            host.DialogueMoved();
        }

        /// <summary>
        /// Takes the highlighted choice, or goes to the next line, or ends the conversation.
        /// </summary>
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

        /// <summary>
        /// Whether a choice can be taken: it exists and its effect can be paid for.
        /// </summary>
        public bool CanSelect(int index)
        {
            var choices = Choices;
            if (index < 0 || index >= choices.Length) return false;
            var choice = choices[index];
            return choice.Effect == null || (host.Inventory != null && choice.Effect.CanApply(host.Inventory));
        }

        /// <summary>
        /// Takes a choice: applies its effect (refused when it can't be paid for) and goes where it leads.
        /// </summary>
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

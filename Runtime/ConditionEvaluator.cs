using System;
using System.Collections.Generic;

namespace Devlander.RelicEngine
{
    // The names a condition string may use besides items and flags: verbs, each defined as a condition itself.
    public sealed class ConditionVocabulary
    {
        public IItemCatalog Items { get; }

        // verb -> the condition it stands for. Share one dictionary with the game to let it add verbs later.
        public IDictionary<string, string> Verbs { get; }

        public ConditionVocabulary(IItemCatalog items, IDictionary<string, string> verbs = null)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
            Verbs = verbs ?? new Dictionary<string, string>();
        }
    }

    // Item-gating conditions as small boolean expressions:
    //   sword | (seeds & boots)      gloves:2      !flippers      cut & hop
    // A name (letters, digits, '-', '_' and '.') is an item key (IItemCatalog), a verb from the vocabulary (itself a
    // condition), a story flag "f.<name>" (Inventory.Flags), or true / false. name:N needs N of an item.
    // Precedence: ! binds tightest, then &, then |. Parsed trees are cached per evaluator by string.
    public sealed class ConditionEvaluator
    {
        const int MaxDepth = 16;

        readonly ConditionVocabulary vocabulary;
        readonly Dictionary<string, Node> cache = new Dictionary<string, Node>();

        public ConditionEvaluator(ConditionVocabulary vocabulary)
        {
            this.vocabulary = vocabulary ?? throw new ArgumentNullException(nameof(vocabulary));
        }

        public ConditionVocabulary Vocabulary => vocabulary;

        // An empty or null condition is always met.
        public bool Evaluate(string expression, Inventory inventory)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return true;
            }

            return Parse(expression).Eval(this, inventory, 0);
        }

        // Throws FormatException for a malformed expression or an unknown name.
        public void Check(string expression)
        {
            if (!string.IsNullOrWhiteSpace(expression))
            {
                Parse(expression);
            }
        }

        Node Parse(string expression)
        {
            if (!cache.TryGetValue(expression, out var node))
            {
                node = new Parser(this, expression).ParseAll();
                cache[expression] = node;
            }

            return node;
        }

        abstract class Node
        {
            public abstract bool Eval(ConditionEvaluator owner, Inventory inv, int depth);
        }

        sealed class And : Node
        {
            readonly Node a, b;
            public And(Node a, Node b) { this.a = a; this.b = b; }
            public override bool Eval(ConditionEvaluator o, Inventory inv, int depth) => a.Eval(o, inv, depth) && b.Eval(o, inv, depth);
        }

        sealed class Or : Node
        {
            readonly Node a, b;
            public Or(Node a, Node b) { this.a = a; this.b = b; }
            public override bool Eval(ConditionEvaluator o, Inventory inv, int depth) => a.Eval(o, inv, depth) || b.Eval(o, inv, depth);
        }

        sealed class Not : Node
        {
            readonly Node a;
            public Not(Node a) { this.a = a; }
            public override bool Eval(ConditionEvaluator o, Inventory inv, int depth) => !a.Eval(o, inv, depth);
        }

        sealed class Ref : Node
        {
            readonly string name;
            readonly int count;
            readonly int item;

            public Ref(ConditionVocabulary vocabulary, string name, int count, Func<string, FormatException> error)
            {
                this.name = name;
                this.count = count;
                bool isItem = vocabulary.Items.TryParse(name, out item) && item != Inventory.NoItem;
                if (!isItem) item = Inventory.NoItem;
                bool known = name == "true" || name == "false" || name.StartsWith("f.") || vocabulary.Verbs.ContainsKey(name) || isItem;
                if (!known)
                {
                    throw error($"unknown name '{name}'");
                }

                if (count != 1 && item == Inventory.NoItem)
                {
                    throw error($"'{name}:{count}' - only items take a count");
                }
            }

            public override bool Eval(ConditionEvaluator o, Inventory inv, int depth)
            {
                if (name == "true") return true;
                if (name == "false") return false;
                if (name.StartsWith("f.")) return inv.Flags.Contains(name.Substring(2));
                if (item != Inventory.NoItem) return inv.Has(item, count);
                if (depth >= MaxDepth)
                {
                    throw new InvalidOperationException($"verb '{name}' nests too deeply (is it recursive?)");
                }

                return o.Parse(o.vocabulary.Verbs[name]).Eval(o, inv, depth + 1);
            }
        }

        sealed class Parser
        {
            readonly ConditionEvaluator owner;
            readonly string s;
            int i;

            public Parser(ConditionEvaluator owner, string s) { this.owner = owner; this.s = s; }

            public Node ParseAll()
            {
                var node = ParseOr();
                Skip();
                if (i < s.Length)
                {
                    throw Error($"unexpected '{s[i]}'");
                }

                return node;
            }

            Node ParseOr()
            {
                var node = ParseAnd();
                while (Accept('|'))
                {
                    node = new Or(node, ParseAnd());
                }

                return node;
            }

            Node ParseAnd()
            {
                var node = ParseUnary();
                while (Accept('&'))
                {
                    node = new And(node, ParseUnary());
                }

                return node;
            }

            Node ParseUnary()
            {
                if (Accept('!'))
                {
                    return new Not(ParseUnary());
                }

                if (Accept('('))
                {
                    var node = ParseOr();
                    Expect(')');
                    return node;
                }

                return ParseRef();
            }

            Node ParseRef()
            {
                Skip();
                int start = i;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '-' || s[i] == '_' || s[i] == '.'))
                {
                    i++;
                }

                if (i == start)
                {
                    throw Error("expected a name");
                }

                string name = s.Substring(start, i - start);
                int count = 1;
                if (Accept(':'))
                {
                    Skip();
                    int digits = i;
                    while (i < s.Length && char.IsDigit(s[i]))
                    {
                        i++;
                    }

                    if (digits == i)
                    {
                        throw Error("expected a number after ':'");
                    }

                    count = int.Parse(s.Substring(digits, i - digits));
                }

                return new Ref(owner.vocabulary, name, count, Error);
            }

            bool Accept(char c)
            {
                Skip();
                if (i < s.Length && s[i] == c)
                {
                    i++;
                    return true;
                }

                return false;
            }

            void Expect(char c)
            {
                if (!Accept(c))
                {
                    throw Error($"expected '{c}'");
                }
            }

            void Skip()
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }

            FormatException Error(string message) => new FormatException($"{message} at position {i} in \"{s}\"");
        }
    }
}

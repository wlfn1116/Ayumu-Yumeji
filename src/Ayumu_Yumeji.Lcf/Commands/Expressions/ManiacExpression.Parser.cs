using System.Globalization;
using System.Runtime.CompilerServices;

namespace Ayumu_Yumeji.Lcf;

public static partial class ManiacExpression
{
    private sealed class Parser
    {
        private readonly string text;
        private readonly List<Token> tokens = [];
        private int at;
        private int depth;

        public Parser(string text)
        {
            this.text = text;
            Tokenize();
        }

        private Token Current => tokens[at];

        private void Deepen()
        {
            if (++depth > MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw new Failure("The expression is nested too deeply");
        }

        public List<Node> Read(bool many)
        {
            var nodes = new List<Node>();
            if (Current.Kind == TokenKind.End) return nodes;
            if (many && !Is("[")) throw new Failure("A list goes in [ ]");
            if (many) at++;
            if (!many || !Is("]"))
                while (true)
                {
                    int start = Current.Start;
                    var node = ParseAssignment();
                    if (nodes.Count > 0 && node.Op == Op.Null)
                        throw new Failure("null can't start an expression after the first");
                    nodes.Add(node);
                    if (!many || !Is(",")) break;
                    at++;
                }
            if (many) Expect("]");
            if (Current.Kind == TokenKind.End) return nodes;
            throw Is(",") && !many ? new Failure("Only one expression can go here") : Unexpected();
        }

        private void Tokenize()
        {
            int i = 0;
            while (true)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                if (i >= text.Length) break;
                int start = i;
                char c = text[i];
                if (char.IsAsciiDigit(c))
                {
                    bool hex = c == '0' && i + 1 < text.Length && text[i + 1] is 'x' or 'X';
                    i += hex ? 2 : 0;
                    int first = i;
                    bool Digit(int pos) => pos < text.Length && (hex ? char.IsAsciiHexDigit(text[pos]) : char.IsAsciiDigit(text[pos]));
                    while (Digit(i) || (i > first && i < text.Length && text[i] == '_' && Digit(i + 1))) i++;
                    if (hex && i == start + 2) throw new Failure("Hex digits are missing after 0x");
                    tokens.Add(new Token(TokenKind.Number, text[start..i], start, i));
                }
                else if (char.IsAsciiLetter(c) || c == '_')
                {
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    tokens.Add(new Token(TokenKind.Name, text[start..i], start, i));
                }
                else
                {
                    string symbol = Symbols.FirstOrDefault(s => string.CompareOrdinal(text, start, s, 0, s.Length) == 0)
                        ?? throw new Failure($"'{c}' isn't something an expression can use");
                    i += symbol.Length;
                    tokens.Add(new Token(TokenKind.Symbol, symbol, start, i));
                }
            }
            tokens.Add(new Token(TokenKind.End, "", text.Length, text.Length));
        }

        private bool Is(string symbol) => Current.Kind == TokenKind.Symbol && Current.Text == symbol;

        private Failure Unexpected() => Current.Kind switch
        {
            TokenKind.End => new Failure("The expression ends too early"),
            TokenKind.Symbol => new Failure($"Unexpected {Current.Text}"),
            _ => new Failure($"An operator is missing before {Current.Text}")
        };

        private void Expect(string symbol)
        {
            if (!Is(symbol)) throw Current.Kind == TokenKind.End ? new Failure($"Missing {symbol}") : Unexpected();
            at++;
        }

        private Node ParseAssignment()
        {
            Deepen();
            var left = ParseTernary();
            if (Current.Kind == TokenKind.Symbol && AssignBySymbol.TryGetValue(Current.Text, out var op))
            {
                if (!IsTarget(left.Op)) throw new Failure($"The left side of {Current.Text} must be V[...] or S[...]");
                at++;
                left = new Node(op, left, ParseAssignment());
            }
            depth--;
            return left;
        }

        private Node ParseTernary()
        {
            var condition = ParseBinary(LevelTernary + 1);
            if (!Is("?")) return condition;
            at++;
            var whenTrue = ParseAssignment();
            Expect(":");
            Deepen();
            var whenFalse = ParseTernary();
            depth--;
            return new Node(Op.Ternary, condition, whenTrue, whenFalse);
        }

        private Node ParseBinary(int least)
        {
            var left = ParseUnary();
            int chain = 0;
            while (Current.Kind == TokenKind.Symbol && BinaryBySymbol.TryGetValue(Current.Text, out var binary) && binary.Level >= least)
            {
                at++;
                Deepen();
                chain++;
                left = new Node(binary.Op, left, ParseBinary(binary.Level + 1));
            }
            depth -= chain;
            return left;
        }

        private Node ParseUnary()
        {
            if (Current.Kind == TokenKind.Symbol && UnaryBySymbol.TryGetValue(Current.Text, out var op))
            {
                if (op == Op.Negate && tokens[at + 1].Kind == TokenKind.Number && tokens[at + 1].Start == Current.End)
                {
                    at++;
                    return ParsePostfix(Literal(true));
                }
                at++;
                Deepen();
                var operand = ParseUnary();
                depth--;
                return new Node(op, operand);
            }
            return ParsePostfix(ParsePrimary());
        }

        private Node ParsePostfix(Node node)
        {
            int chain = 0;
            while (Is("["))
            {
                at++;
                Deepen();
                chain++;
                var index = ParseAssignment();
                Expect("]");
                node = new Node(Op.Subscript, node, index);
            }
            depth -= chain;
            return node;
        }

        private Node Literal(bool negative)
        {
            var token = Current;
            string digits = token.Text.Replace("_", "");
            bool hex = digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (!long.TryParse(hex ? digits.AsSpan(2) : digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                    CultureInfo.InvariantCulture, out long value)
                || value > (hex ? uint.MaxValue : int.MaxValue + (negative ? 1L : 0L)))
                throw new Failure("That number is too big");
            at++;
            int signed = hex ? (negative ? -(int)(uint)value : (int)(uint)value) : (int)(negative ? -value : value);
            return new Node(CanonicalLiteral(signed), signed, NoKids);
        }

        private Node ParsePrimary()
        {
            var token = Current;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    return Literal(false);
                case TokenKind.Name:
                    at++;
                    return ParseName(token);
            }
            if (Is("("))
            {
                at++;
                var inner = ParseAssignment();
                Expect(")");
                return inner;
            }
            if (Is("[")) return ParseArray();
            throw Unexpected();
        }

        private Node ParseArray()
        {
            at++;
            var items = new List<Node>();
            if (!Is("]"))
                do items.Add(ParseAssignment());
                while (Is(",") && ++at > 0);
            Expect("]");
            return new Node(Op.Array, 0, items.ToArray());
        }

        private Node ParseName(Token token)
        {
            string name = token.Text.ToLowerInvariant();
            if (name == "null") return new Node(Op.Null, 0, NoKids);
            if (name is "v" or "s") return ParseBracketed(name == "v");
            if (LiteralByName.TryGetValue(name, out var kind)) return ParseKindLiteral(token, kind);
            if (FunctionByName.TryGetValue(name, out int id))
                return Operands.ContainsKey(id) && Is(id == MiscFunction ? "." : "[") ? ParseOperand(id) : ParseFunction(id);
            if (name.StartsWith("func") && int.TryParse(name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id < 256)
                return ParseFunction(id);
            throw new Failure($"'{token.Text}' isn't a function or V or S");
        }

        private Node ParseBracketed(bool variable)
        {
            Expect("[");
            bool pointer = Current.Kind == TokenKind.Name && Current.Text.Equals("v", StringComparison.OrdinalIgnoreCase)
                           && tokens[at + 1].Text == "[";
            var index = ParseAssignment();
            Expect("]");
            if (pointer && index.Op == Op.Var) return new Node(variable ? Op.VarIndirect : Op.SwitchIndirect, index.Kids[0]);
            return new Node(variable ? Op.Var : Op.Switch, index);
        }

        private Node ParseKindLiteral(Token token, Op kind)
        {
            Expect("(");
            int start = Current.Start;
            bool negative = Is("-");
            if (negative) at++;
            if (Current.Kind != TokenKind.Number) throw Current.Kind == TokenKind.End ? Unexpected() : new Failure("A number goes here");
            var number = Literal(negative);
            Expect(")");
            long limit = kind is Op.U8 or Op.UX8 ? 255 : kind is Op.U16 or Op.UX16 ? 65535 : int.MaxValue;
            long least = kind is Op.S32 or Op.SX32 ? int.MinValue : 0;
            if (number.Value < least || number.Value > limit)
                throw new Failure($"{token.Text} holds {least} to {limit}");
            return new Node(kind, number.Value, NoKids);
        }

        private Node ParseOperand(int id)
        {
            var kids = new List<Node>();
            at++;
            if (id != MiscFunction)
            {
                kids.Add(ParseAssignment());
                Expect("]");
                Expect(".");
            }
            var token = Current;
            int code = token.Kind == TokenKind.Name ? Array.FindIndex(Operands[id], n => n.Equals(token.Text, StringComparison.OrdinalIgnoreCase)) : -1;
            if (code < 0) throw token.Kind == TokenKind.Name
                ? new Failure($"{Functions[id].Name} has no '{token.Text}'")
                : Unexpected();
            at++;
            kids.Add(new Node(Op.U8, code, NoKids));
            return new Node(Op.Function, id, kids.ToArray());
        }

        private Node ParseFunction(int id)
        {
            Expect("(");
            var args = new List<Node>();
            if (!Is(")"))
                do args.Add(ParseAssignment());
                while (Is(",") && ++at > 0);
            Expect(")");
            if (id < Functions.Length && Functions[id].Args != args.Count)
                throw new Failure($"{Functions[id].Name} takes {Words.Counted(Functions[id].Args, "value")}, not {args.Count}");
            if (args.Count >= LongArray) throw new Failure($"A function takes up to {LongArray - 1} values");
            return new Node(Op.Function, id, args.ToArray());
        }
    }
}

namespace PdfLibrary;

internal static partial class TextPattern
{
    private enum NodeKind : byte { Empty, Character, Any, Class, Start, End, Concat, Alternative, Repeat }
    private struct Node
    {
        internal NodeKind Kind;
        internal int Left, Right, Scalar, First, Count, Minimum, Maximum;
        internal bool Negated;
        internal long States, Ranges;
    }
    private readonly record struct Range(int Low, int High);
    private struct ParseFrame { internal int Concat, Alternative; }
    private readonly record struct Escape(int Scalar, char Set = '\0');

    private sealed partial class Engine
    {
        private int Parse()
        {
            ValidatePatternUtf16();
            int capacity = (int)Math.Min(Array.MaxLength, Math.Min(pattern.Length + 1L, (long)settings.Depth + 1));
            var frames = budget.Allocate<ParseFrame>(capacity);
            int depth = 0; frames[0] = EmptyFrame();
            while (position < pattern.Length)
            {
                budget.Work(1); char token = pattern[position];
                if (token == '(')
                {
                    position++;
                    if (position < pattern.Length && pattern[position] == '?') throw Unsupported();
                    if (depth >= settings.Depth) throw budget.Limit("MaxPatternDepth");
                    frames[++depth] = EmptyFrame(); continue;
                }
                if (token == ')')
                {
                    position++; if (depth == 0) throw InvalidPattern();
                    int group = FinishFrame(frames[depth--]);
                    Append(ref frames[depth], Quantify(group)); continue;
                }
                if (token == '|')
                {
                    position++; ref var frame = ref frames[depth];
                    int part = frame.Concat < 0 ? Add(new() { Kind = NodeKind.Empty }) : frame.Concat;
                    frame.Alternative = frame.Alternative < 0 ? part
                        : Add(new() { Kind = NodeKind.Alternative, Left = frame.Alternative, Right = part });
                    frame.Concat = -1; continue;
                }
                int atom = ReadAtom(); Append(ref frames[depth], Quantify(atom));
            }
            if (depth != 0) throw InvalidPattern();
            int root = FinishFrame(frames[0]);
            budget.Drop(ref frames); return root;
        }

        private static ParseFrame EmptyFrame() => new() { Concat = -1, Alternative = -1 };
        private int FinishFrame(ParseFrame frame)
        {
            budget.Work(2); int part = frame.Concat < 0 ? Add(new() { Kind = NodeKind.Empty }) : frame.Concat;
            return frame.Alternative < 0 ? part
                : Add(new() { Kind = NodeKind.Alternative, Left = frame.Alternative, Right = part });
        }
        private void Append(ref ParseFrame frame, int atom)
        {
            budget.Work(1); frame.Concat = frame.Concat < 0 ? atom
                : Add(new() { Kind = NodeKind.Concat, Left = frame.Concat, Right = atom });
        }
        private int Add(Node node)
        {
            budget.Work(1);
            if (nodeCount == Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            budget.Grow(ref nodes, nodeCount + 1); nodes[nodeCount] = node; return nodeCount++;
        }
        private void AddRange(int low, int high)
        {
            budget.Work(1);
            if (rangeCount == Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            budget.Grow(ref ranges, rangeCount + 1); ranges[rangeCount++] = new(low, high);
        }

        private int ReadAtom()
        {
            int scalar = PatternScalar();
            if (scalar == '.') return Add(new() { Kind = NodeKind.Any });
            if (scalar == '^') return Add(new() { Kind = NodeKind.Start });
            if (scalar == '$') return Add(new() { Kind = NodeKind.End });
            if (scalar == '[') return ReadClass();
            if (scalar == '\\')
            {
                var escape = ReadEscape();
                if (escape.Set == '\0') return Add(new() { Kind = NodeKind.Character, Scalar = escape.Scalar });
                int first = rangeCount; AddSet(escape.Set);
                return Add(new() { Kind = NodeKind.Class, First = first, Count = rangeCount - first });
            }
            if (scalar is '*' or '+' or '?' or '{' or '}' or ']') throw InvalidPattern();
            return Add(new() { Kind = NodeKind.Character, Scalar = scalar });
        }

        private int Quantify(int atom)
        {
            if (position >= pattern.Length) return atom;
            budget.Work(1); int minimum, maximum;
            switch (pattern[position])
            {
                case '?': position++; minimum = 0; maximum = 1; break;
                case '*': position++; minimum = 0; maximum = -1; break;
                case '+': position++; minimum = 1; maximum = -1; break;
                case '{':
                    position++; minimum = Decimal();
                    if (position >= pattern.Length) throw InvalidPattern();
                    if (pattern[position] == '}') { position++; maximum = minimum; break; }
                    if (pattern[position++] != ',') throw InvalidPattern();
                    maximum = position < pattern.Length && pattern[position] == '}' ? -1 : Decimal();
                    if (position >= pattern.Length || pattern[position++] != '}' || maximum >= 0 && maximum < minimum)
                        throw InvalidPattern();
                    break;
                default: return atom;
            }
            if (position < pattern.Length)
            {
                budget.Work(1);
                if (pattern[position] is '?' or '+') throw Unsupported(); // Lazy/possessive suffix.
                if (pattern[position] is '*' or '{') throw InvalidPattern();
            }
            return Add(new() { Kind = NodeKind.Repeat, Left = atom, Minimum = minimum, Maximum = maximum });
        }

        private int Decimal()
        {
            int start = position, value = 0;
            while (position < pattern.Length && pattern[position] is >= '0' and <= '9')
            {
                budget.Work(1); int digit = pattern[position++] - '0';
                if (value > (int.MaxValue - digit) / 10) throw InvalidPattern();
                value = value * 10 + digit;
            }
            if (position == start) throw InvalidPattern(); return value;
        }

        private int ReadClass()
        {
            bool negated = position < pattern.Length && pattern[position] == '^';
            if (negated) { budget.Work(1); position++; }
            int first = rangeCount;
            while (true)
            {
                budget.Work(1); if (position >= pattern.Length) throw InvalidPattern();
                if (pattern[position] == ']')
                {
                    position++; if (rangeCount == first) throw InvalidPattern();
                    return Add(new() { Kind = NodeKind.Class, First = first, Count = rangeCount - first, Negated = negated });
                }
                var low = ClassUnit();
                bool hasRange = position < pattern.Length && pattern[position] == '-';
                if (hasRange)
                {
                    if (position + 1 < pattern.Length && pattern[position + 1] == '[') throw Unsupported();
                    position++;
                    if (low.Set != '\0' || position >= pattern.Length || pattern[position] == ']') throw InvalidPattern();
                    var high = ClassUnit();
                    if (high.Set != '\0' || high.Scalar < low.Scalar) throw InvalidPattern();
                    AddRange(low.Scalar, high.Scalar);
                }
                else if (low.Set != '\0') AddSet(low.Set);
                else AddRange(low.Scalar, low.Scalar);
            }
        }

        private Escape ClassUnit()
        {
            if (position + 1 < pattern.Length && pattern[position] == '&' && pattern[position + 1] == '&') throw Unsupported();
            int scalar = PatternScalar();
            if (scalar is '-' or ']') throw InvalidPattern();
            return scalar == '\\' ? ReadEscape() : new(scalar);
        }

        private Escape ReadEscape()
        {
            int scalar = PatternScalar(); budget.Work(1);
            if (scalar is >= '1' and <= '9' or 'g' or 'k' or 'p' or 'P' or 'b' or 'B') throw Unsupported();
            if (scalar is 'd' or 'D' or 'w' or 'W' or 's' or 'S') return new(0, (char)scalar);
            if (scalar is 'n' or 'r' or 't') return new(scalar == 'n' ? 10 : scalar == 'r' ? 13 : 9);
            if (scalar == 'x')
            {
                if (position >= pattern.Length || pattern[position++] != '{') throw InvalidPattern();
                int value = 0, digits = 0;
                while (position < pattern.Length && pattern[position] != '}')
                {
                    budget.Work(1); int digit = Hex(pattern[position++]);
                    if (digit < 0 || ++digits > 6) throw InvalidPattern();
                    value = (value << 4) | digit;
                }
                if (digits == 0 || position >= pattern.Length || pattern[position++] != '}'
                    || value > 0x10FFFF || value is >= 0xD800 and <= 0xDFFF) throw InvalidPattern();
                return new(value);
            }
            if (scalar is '.' or '^' or '$' or '|' or '?' or '*' or '+' or '(' or ')' or '[' or ']' or '{' or '}' or '\\' or '-')
                return new(scalar);
            throw InvalidPattern();
        }

        private void AddSet(char set)
        {
            switch (set)
            {
                case 'd': AddRange(48, 57); break;
                case 'D': AddRange(0, 47); AddRange(58, 0x10FFFF); break;
                case 'w': AddRange(48, 57); AddRange(65, 90); AddRange(95, 95); AddRange(97, 122); break;
                case 'W': AddRange(0, 47); AddRange(58, 64); AddRange(91, 94); AddRange(96, 96); AddRange(123, 0x10FFFF); break;
                case 's': AddRange(9, 13); AddRange(32, 32); break;
                case 'S': AddRange(0, 8); AddRange(14, 31); AddRange(33, 0x10FFFF); break;
                default: throw InvalidPattern();
            }
        }
        private static int Hex(char value) => value is >= '0' and <= '9' ? value - '0'
            : value is >= 'A' and <= 'F' ? value - 'A' + 10 : value is >= 'a' and <= 'f' ? value - 'a' + 10 : -1;
        private int PatternScalar()
        {
            budget.Work(1); if (position >= pattern.Length) throw InvalidPattern();
            char first = pattern[position++];
            if (!char.IsSurrogate(first)) return first;
            budget.Work(1);
            if (!char.IsHighSurrogate(first) || position >= pattern.Length || !char.IsLowSurrogate(pattern[position])) throw InvalidPattern();
            return char.ConvertToUtf32(first, pattern[position++]);
        }
        private void ValidatePatternUtf16()
        {
            for (int i = 0; i < pattern.Length; i++)
            {
                budget.Work(1); char value = pattern[i];
                if (!char.IsSurrogate(value)) continue;
                budget.Work(1);
                if (!char.IsHighSurrogate(value) || ++i >= pattern.Length || !char.IsLowSurrogate(pattern[i])) throw InvalidPattern();
            }
        }
    }
}

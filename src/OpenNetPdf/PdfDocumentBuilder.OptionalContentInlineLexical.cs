namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct InlineOperandSpan(int Start, int End, byte Kind);

    // Reports syntax only. The caller matches admitted OCMD facts and owns the
    // resulting identities/resource overlays; ordinary property dictionaries
    // and inactive optional-content programs are not activated here.
    private static void ScanOptionalInlineDictionaries(byte[] program, Action<long> work,
        Action<long> signedStorage, Action checkpoint, int maxOperands, int maxNesting,
        long maxCommands, Action<long, int, int> emit, string operation,
        Action<long, int, int>? named = null)
    {
        if (maxOperands <= 0) throw new ArgumentOutOfRangeException(nameof(maxOperands));
        if (maxNesting <= 0) throw new ArgumentOutOfRangeException(nameof(maxNesting));
        if (maxCommands <= 0) throw new ArgumentOutOfRangeException(nameof(maxCommands));
        byte[]? stack = null; long stackStorage = 0;
        int at = 0, operands = 0;
        long ordinal = 0;
        InlineOperandSpan first = default, second = default, previous = default, last = default;
        try
        {
            checkpoint();
            while (true)
            {
                Trivia(); if (at == program.Length) break;
                int start = at; byte value = Take(); byte kind;
                if (value == (byte)'/') kind = Name() ? (byte)1 : (byte)4;
                else if (value == (byte)'(') { Literal(); kind = 0; }
                else if (value == (byte)'[') { Compound(1); kind = 0; }
                else if (value == (byte)'<')
                {
                    if (at < program.Length && program[at] == (byte)'<') { Take(); Compound(2); kind = 2; }
                    else { HexString(); kind = 0; }
                }
                else
                {
                    if (Delimiter(value)) throw Malformed();
                    Atom();
                    bool number = value is >= (byte)'0' and <= (byte)'9' or (byte)'+' or (byte)'-' or (byte)'.';
                    if (number) kind = Integer(start, at) ? (byte)3 : (byte)0;
                    else if (Word(start, at, "true"u8) || Word(start, at, "false"u8) || Word(start, at, "null"u8)) kind = 0;
                    else
                    {
                        // A reference is one value, not an R content operator.
                        // Inside compounds all words were already treated as data.
                        if (Word(start, at, "R"u8) && operands >= 2 && previous.Kind == 3 && last.Kind == 3)
                        {
                            operands--; last = new(previous.Start, at, 0);
                            if (operands == 1) first = last;
                            else if (operands == 2) second = last;
                            previous = default;
                            continue;
                        }
                        if (operands > maxOperands) throw Limit("MaxCollectionEntries");
                        if (ordinal >= maxCommands) throw Limit("MaxContentCommandsPerPage");
                        Step();
                        if ((Word(start, at, "BDC"u8) || Word(start, at, "DP"u8))
                            && operands == 2 && first.Kind == 1 && second.Kind == 2)
                        { checkpoint(); emit(ordinal, second.Start, second.End); }
                        if ((Word(start, at, "BDC"u8) || Word(start, at, "DP"u8))
                            && operands == 2 && first.Kind == 1 && second.Kind is 1 or 4)
                        { checkpoint(); named?.Invoke(ordinal, second.Start, second.End); }
                        ordinal++; operands = 0; first = second = previous = last = default;
                        continue;
                    }
                }
                // Keep two bounded lexical lookahead values so an indirect
                // reference's integer/integer/R spelling counts as one operand.
                if ((long)operands >= maxOperands + 2L) throw Limit("MaxCollectionEntries");
                var span = new InlineOperandSpan(start, at, kind);
                Step(); previous = last; last = span; operands++;
                if (operands == 1) first = span;
                else if (operands == 2) second = span;
            }
            if (operands > maxOperands) throw Limit("MaxCollectionEntries");
            if (operands != 0) throw Malformed();
            checkpoint();
        }
        finally
        {
            // The delimiter stack contains bytes, with no source/object aliases.
            stack = null;
            if (stackStorage != 0) signedStorage(-stackStorage);
        }

        PdfException Malformed() => new("MalformedInput", operation, featureId: "PDF-023");
        PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        void Step(long amount = 1) { checkpoint(); work(amount); }
        byte Take() { Step(); if (at == program.Length) throw Malformed(); return program[at++]; }
        static bool White(byte value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        static bool Delimiter(byte value)
            => White(value) || value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>'
                or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
        void Trivia()
        {
            while (at < program.Length)
            {
                Step(); byte value = program[at];
                if (White(value)) { at++; continue; }
                if (value != (byte)'%') return;
                at++;
                while (at < program.Length)
                {
                    Step(); value = program[at++]; if (value is 10 or 13) break;
                }
            }
        }
        void Atom() { while (at < program.Length) { Step(); if (Delimiter(program[at])) break; at++; } }
        bool Word(int start, int end, ReadOnlySpan<byte> word)
        {
            Step(); if (end - start != word.Length) return false;
            for (var i = 0; i < word.Length; i++) { Step(); if (program[start + i] != word[i]) return false; }
            return true;
        }
        bool Integer(int start, int end)
        {
            if (program[start] is (byte)'+' or (byte)'-') start++;
            if (start == end) return false;
            for (var i = start; i < end; i++) { Step(); if (program[i] is < (byte)'0' or > (byte)'9') return false; }
            return true;
        }
        int Hex(byte value) => value is >= (byte)'0' and <= (byte)'9' ? value - '0'
            : value is >= (byte)'A' and <= (byte)'F' ? value - 'A' + 10
            : value is >= (byte)'a' and <= (byte)'f' ? value - 'a' + 10 : throw Malformed();
        bool Name()
        {
            int count = 0; bool oc = true;
            while (at < program.Length)
            {
                Step(); if (Delimiter(program[at])) break;
                var value = Take();
                if (value == (byte)'#') value = (byte)((Hex(Take()) << 4) | Hex(Take()));
                if (count == 0 ? value != (byte)'O' : count == 1 ? value != (byte)'C' : true) oc = false;
                count++;
            }
            return oc && count == 2;
        }
        void Literal()
        {
            int depth = 1;
            while (depth != 0)
            {
                var value = Take();
                if (value == (byte)'\\') { Take(); continue; }
                if (value == (byte)'(')
                { if (depth == maxNesting) throw Limit("MaxDirectNesting"); depth++; }
                else if (value == (byte)')') depth--;
            }
        }
        void HexString() { while (Take() != (byte)'>') { } }
        void Push(byte kind, ref int depth)
        {
            Step(); if (depth >= maxNesting) throw Limit("MaxDirectNesting");
            if (stack is null || depth == stack.Length)
            {
                int capacity = (int)Math.Min(maxNesting, Math.Max(8L, stack is null ? 8L : 2L * stack.Length));
                if (capacity <= depth || capacity > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
                long bytes = (64L + capacity + 7) & ~7L;
                signedStorage(bytes); byte[]? next = null; bool adopted = false;
                try
                {
                    for (int left = capacity; left > 0;) { int n = Math.Min(512, left); Step(n); left -= n; }
                    next = new byte[capacity];
                    for (var i = 0; i < depth; i++) { Step(); next[i] = stack![i]; }
                    long old = stackStorage; stack = next; next = null; stackStorage = bytes; adopted = true;
                    if (old != 0) signedStorage(-old);
                }
                finally { next = null; if (!adopted) signedStorage(-bytes); }
            }
            stack[depth++] = kind;
        }
        void Compound(byte initial)
        {
            int depth = 0; Push(initial, ref depth);
            while (depth != 0)
            {
                Trivia(); var value = Take();
                switch (value)
                {
                    case (byte)'(': Literal(); break;
                    case (byte)'/': Name(); break;
                    case (byte)'[': Push(1, ref depth); break;
                    case (byte)'<':
                        if (at < program.Length && program[at] == (byte)'<') { Take(); Push(2, ref depth); }
                        else HexString();
                        break;
                    case (byte)']': if (stack![depth - 1] != 1) throw Malformed(); depth--; break;
                    case (byte)'>':
                        if (stack![depth - 1] != 2 || Take() != (byte)'>') throw Malformed(); depth--; break;
                    default: if (Delimiter(value)) throw Malformed(); Atom(); break;
                }
            }
        }
    }
}

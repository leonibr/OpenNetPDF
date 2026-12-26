namespace OpenNetPdf;

internal sealed partial class FdfFormDataReader
{
    private enum Kind { Dictionary, Array, Name, Text, Number, Null, Boolean, Reference }
    private sealed class Value(Kind kind, long offset)
    {
        internal readonly Kind Kind = kind;
        internal readonly long Offset = offset;
        internal byte[] Bytes = [];
        internal long? Integer;
        internal List<(byte[] Key, Value Value)>? Entries;
        internal List<Value>? Items;
    }
    private sealed class Definition(long number, long offset, Value value)
    {
        internal readonly long Number = number, Offset = offset;
        internal readonly Value Value = value;
        internal bool Active, Reachable;
    }
    private sealed class Frame(Value value)
    { internal readonly Value Value = value; internal byte[]? Key; }
    private readonly record struct Xref(long Number, long Offset, long Generation, bool InUse);
    private readonly FdfFormDataInput input;
    private readonly FdfFormDataLexer lexer;
    private readonly FormDataImportBudget budget;
    private readonly List<Definition> definitions;
    private readonly List<Xref> xrefs;

    private FdfFormDataReader(Stream source, FormDataImportBudget budget, bool asynchronous)
    {
        this.budget = budget; budget.Reserve(256);
        input = new(source, budget, asynchronous); budget.Reserve(96); lexer = new(input, budget);
        budget.Reserve(192); definitions = []; xrefs = []; names = [];
    }

    // No stream ownership and no target mutation. The caller supplies callbacks
    // from the one held owner operation and closes an owned source before commit.
    internal static async ValueTask<FormDataTransport> Read(Stream source, FormDataImportBudget budget, bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(budget);
        if (!source.CanRead) throw new ArgumentException("The source must be readable.", nameof(source));
        budget.Check(); budget.Reserve(128);
        var reader = new FdfFormDataReader(source, budget, asynchronous);
        return await reader.ReadTransport().ConfigureAwait(false);
    }

    private async ValueTask<Value> ReadFile()
    {
        await lexer.ReadHeader().ConfigureAwait(false);
        long? xrefOffset = null;
        FdfToken token;
        while (true)
        {
            token = await lexer.Next().ConfigureAwait(false);
            if (token.Kind == FdfTokenKind.Eof) throw budget.Unsupported(token.Offset);
            if (Word(token, "xref")) { xrefOffset = token.Offset; await ReadXref().ConfigureAwait(false); token = await lexer.Next().ConfigureAwait(false); break; }
            if (Word(token, "trailer")) break;
            if (token.Kind != FdfTokenKind.Number) throw budget.Malformed(token.Offset);
            long number = Integer(token); if (number <= 0) throw budget.Malformed(token.Offset);
            budget.Object();
            foreach (var definition in definitions) { budget.Work(); if (definition.Number == number) throw budget.Malformed(token.Offset); }
            if (Integer(await lexer.Next().ConfigureAwait(false)) != 0) throw budget.Unsupported(token.Offset);
            await Expect("obj").ConfigureAwait(false);
            Value value = await ReadValue().ConfigureAwait(false);
            var end = await lexer.Next().ConfigureAwait(false);
            if (Word(end, "stream")) throw budget.Unsupported(end.Offset);
            if (!Word(end, "endobj")) throw budget.Malformed(end.Offset);
            budget.Reserve(96); budget.Add(definitions, new Definition(number, token.Offset, value));
        }
        if (!Word(token, "trailer")) throw budget.Malformed(token.Offset);
        Value trailer = await ReadValue().ConfigureAwait(false);
        Require(trailer, Kind.Dictionary); Keys(trailer, "Root", "Size");
        Value root = Entry(trailer, "Root") ?? throw budget.Malformed(trailer.Offset);
        Value? size = Entry(trailer, "Size");
        long? declaredSize = size is null ? null : DirectInteger(size);
        if (declaredSize is <= 0 || xrefOffset is not null && declaredSize is null) throw budget.Malformed(trailer.Offset);
        token = await lexer.Next().ConfigureAwait(false);
        if (Word(token, "startxref"))
        { if (xrefOffset is null || Integer(await lexer.Next().ConfigureAwait(false)) != xrefOffset) throw budget.Malformed(token.Offset); token = await lexer.Next().ConfigureAwait(false); }
        if (token.Kind != FdfTokenKind.Eof) throw budget.Malformed(token.Offset);
        // EOF is terminal; comments or another revision are not recovery input.
        while (true) { int b = await input.Take().ConfigureAwait(false); if (b < 0) break; if (!FdfFormDataLexer.White(b)) throw budget.Unsupported(input.Position - 1); }
        if (xrefOffset is not null) ValidateXref(declaredSize!.Value);
        else if (declaredSize is not null)
        { foreach (var definition in definitions) { budget.Work(); if (definition.Number >= declaredSize) throw budget.Malformed(trailer.Offset); } }
        ValidateGraph(root);
        return root;
    }

    private async ValueTask ReadXref()
    {
        while (true)
        {
            FdfToken first = await lexer.Next().ConfigureAwait(false);
            if (Word(first, "trailer")) { lexer.Push(first); return; }
            long start = Integer(first), count = Integer(await lexer.Next().ConfigureAwait(false));
            if (start < 0 || count <= 0 || start > long.MaxValue - count) throw budget.Malformed(first.Offset);
            int headerEnd;
            do { headerEnd = await input.Take().ConfigureAwait(false); } while (headerEnd is 32 or 9);
            if (headerEnd is not (10 or 13)) throw budget.Malformed(input.Position);
            if (headerEnd == 13 && await input.Peek().ConfigureAwait(false) == 10) await input.Take().ConfigureAwait(false);
            for (long i = 0; i < count; i++)
            {
                budget.Object();
                long offset = input.Position, position = await FixedDecimal(10).ConfigureAwait(false);
                if (await input.Take().ConfigureAwait(false) != 32) throw budget.Malformed(offset);
                long gen = await FixedDecimal(5).ConfigureAwait(false), number = start + i;
                if (await input.Take().ConfigureAwait(false) != 32) throw budget.Malformed(offset);
                budget.Node(); budget.Lexical(1);
                int flag = await input.Take().ConfigureAwait(false);
                if (flag is not ('n' or 'f')) throw budget.Malformed(offset);
                // An xref entry is exactly twenty bytes, including its line end.
                int tail = await input.Take().ConfigureAwait(false);
                if (tail == 13) { if (await input.Take().ConfigureAwait(false) != 10) throw budget.Malformed(offset); }
                else if (tail == 32) { if (await input.Take().ConfigureAwait(false) is not (10 or 13)) throw budget.Malformed(offset); }
                else throw budget.Malformed(offset);
                foreach (var entry in xrefs) { budget.Work(); if (entry.Number == number) throw budget.Malformed(offset); }
                budget.Add(xrefs, new(number, position, gen, flag == 'n'));
            }
        }
    }

    private async ValueTask<long> FixedDecimal(int width)
    {
        budget.Node(); budget.Lexical(width); long result = 0;
        for (int i = 0; i < width; i++) { int digit = await input.Take().ConfigureAwait(false) - '0'; if (digit is < 0 or > 9) throw budget.Malformed(input.Position - 1); result = result * 10 + digit; }
        return result;
    }

    private void ValidateXref(long size)
    {
        bool zero = false; long highest = -1;
        foreach (var entry in xrefs)
        {
            budget.Work(); highest = Math.Max(highest, entry.Number);
            if (entry.Number == 0) { if (entry.InUse || entry.Generation != 65535) throw budget.Malformed(); zero = true; }
            if (entry.InUse)
            {
                if (entry.Generation != 0 || entry.Number == 0) throw budget.Unsupported();
                Definition? definition = FindDefinition(entry.Number);
                if (definition is null || definition.Offset != entry.Offset) throw budget.Malformed();
            }
            else if (entry.Generation > 65535 || entry.Offset >= size) throw budget.Malformed();
        }
        if (!zero || highest == long.MaxValue || highest + 1 != size) throw budget.Malformed();
        foreach (var definition in definitions)
        {
            bool found = false;
            foreach (var entry in xrefs) { budget.Work(); if (entry.Number == definition.Number && entry.InUse) { found = true; break; } }
            if (!found) throw budget.Malformed(definition.Offset);
        }
    }

    private async ValueTask<Value> ReadValue()
    {
        budget.Reserve(64); var frames = new List<Frame>();
        Value? completed = null;
        while (true)
        {
            if (completed is not null)
            {
                if (frames.Count == 0) return completed;
                var parent = frames[^1];
                if (parent.Value.Kind == Kind.Array) budget.Add(parent.Value.Items!, completed);
                else { budget.Add(parent.Value.Entries!, (parent.Key!, completed)); parent.Key = null; }
                completed = null;
            }
            FdfToken token = await lexer.Next().ConfigureAwait(false);
            if (frames.Count != 0)
            {
                Frame frame = frames[^1];
                if (frame.Value.Kind == Kind.Dictionary && frame.Key is null)
                {
                    if (token.Kind == FdfTokenKind.DictionaryEnd) { frames.RemoveAt(frames.Count - 1); completed = frame.Value; continue; }
                    if (token.Kind != FdfTokenKind.Name) throw budget.Malformed(token.Offset);
                    foreach (var entry in frame.Value.Entries!) if (Equal(entry.Key, token.Bytes)) throw budget.Malformed(token.Offset);
                    if (Ascii(token.Bytes, "XFA") || Ascii(token.Bytes, "XDP"))
                    {
                        var failure = budget.Unsupported(token.Offset);
                        failure.Data["PdfLibrary.UnsupportedBoundary"] = "XFA";
                        throw failure;
                    }
                    frame.Key = token.Bytes; continue;
                }
                if (frame.Value.Kind == Kind.Array && token.Kind == FdfTokenKind.ArrayEnd)
                { frames.RemoveAt(frames.Count - 1); completed = frame.Value; continue; }
            }
            budget.Node(); budget.Reserve(96);
            Kind kind = token.Kind switch
            {
                FdfTokenKind.DictionaryStart => Kind.Dictionary, FdfTokenKind.ArrayStart => Kind.Array,
                FdfTokenKind.Name => Kind.Name, FdfTokenKind.Text => Kind.Text, FdfTokenKind.Number => Kind.Number,
                FdfTokenKind.Word when Word(token, "null") => Kind.Null,
                FdfTokenKind.Word when Word(token, "true") || Word(token, "false") => Kind.Boolean,
                _ => throw budget.Malformed(token.Offset)
            };
            var value = new Value(kind, token.Offset) { Bytes = token.Bytes };
            if (kind is Kind.Dictionary or Kind.Array)
            {
                budget.Depth((long)frames.Count + 1); budget.Reserve(128);
                if (kind == Kind.Dictionary) value.Entries = []; else value.Items = [];
                budget.Add(frames, new Frame(value)); continue;
            }
            if (kind == Kind.Number)
            {
                value.Integer = TryInteger(token.Bytes);
                if (value.Integer is >= 0)
                {
                    FdfToken second = await lexer.Next().ConfigureAwait(false);
                    if (second.Kind == FdfTokenKind.Number && TryInteger(second.Bytes) is long generation)
                    {
                        FdfToken third = await lexer.Next().ConfigureAwait(false);
                        if (Word(third, "R"))
                        {
                            if (value.Integer <= 0) throw budget.Malformed(token.Offset);
                            if (generation != 0) throw budget.Unsupported(second.Offset);
                            budget.Reserve(96); completed = new Value(Kind.Reference, token.Offset) { Integer = value.Integer }; continue;
                        }
                        lexer.Push(third);
                    }
                    lexer.Push(second);
                }
            }
            completed = value;
        }
    }

    private readonly record struct GraphFrame(Value Value, long Depth, Definition? Exit);
    private void ValidateGraph(Value root)
    {
        budget.Reserve(64); var stack = new List<GraphFrame>(); budget.Add(stack, new(root, 1, null));
        while (stack.Count != 0)
        {
            var frame = stack[^1]; stack.RemoveAt(stack.Count - 1); budget.Node(); budget.Depth(frame.Depth);
            if (frame.Exit is not null) { frame.Exit.Active = false; continue; }
            var value = frame.Value;
            if (value.Kind == Kind.Reference)
            {
                budget.Object(); Definition definition = FindDefinition(value.Integer!.Value) ?? throw budget.Malformed(value.Offset);
                if (definition.Active) throw budget.Malformed(value.Offset);
                definition.Active = true; definition.Reachable = true;
                budget.Depth(frame.Depth + 1);
                budget.Add(stack, new(value, frame.Depth, definition)); budget.Add(stack, new(definition.Value, frame.Depth + 1, null));
            }
            else if (value.Items is not null)
            { if (value.Items.Count != 0) budget.Depth(frame.Depth + 1); for (int i = value.Items.Count - 1; i >= 0; i--) budget.Add(stack, new(value.Items[i], frame.Depth + 1, null)); }
            else if (value.Entries is not null)
            { if (value.Entries.Count != 0) budget.Depth(frame.Depth + 1); for (int i = value.Entries.Count - 1; i >= 0; i--) budget.Add(stack, new(value.Entries[i].Value, frame.Depth + 1, null)); }
        }
        foreach (var definition in definitions) { budget.Work(); if (!definition.Reachable) throw budget.Unsupported(definition.Offset); }
    }

    private Definition? FindDefinition(long number)
    { foreach (var definition in definitions) { budget.Work(); if (definition.Number == number) return definition; } return null; }
    private Value Resolve(Value value)
    {
        long depth = 0;
        while (value.Kind == Kind.Reference) { budget.Depth(++depth); budget.Object(); value = (FindDefinition(value.Integer!.Value) ?? throw budget.Malformed(value.Offset)).Value; }
        return value;
    }
    private void Require(Value value, Kind kind) { budget.Node(); if (value.Kind != kind) throw budget.Malformed(value.Offset); }
    private Value? Entry(Value dictionary, string key)
    { foreach (var entry in dictionary.Entries!) if (Ascii(entry.Key, key)) return entry.Value; return null; }
    private void Keys(Value dictionary, string first, string? second = null, string? third = null, string? fourth = null, string? fifth = null)
    {
        Require(dictionary, Kind.Dictionary);
        foreach (var entry in dictionary.Entries!)
            if (!Ascii(entry.Key, first) && (second is null || !Ascii(entry.Key, second)) && (third is null || !Ascii(entry.Key, third))
                && (fourth is null || !Ascii(entry.Key, fourth)) && (fifth is null || !Ascii(entry.Key, fifth))) throw budget.Unsupported(dictionary.Offset);
    }
    private bool Equal(byte[] left, byte[] right)
    { budget.Work(); if (left.Length != right.Length) return false; for (int i = 0; i < left.Length; i++) { budget.Work(); if (left[i] != right[i]) return false; } return true; }
    private bool Ascii(byte[] bytes, string text)
    { budget.Work(); if (bytes.Length != text.Length) return false; for (int i = 0; i < bytes.Length; i++) { budget.Work(); if (bytes[i] != text[i]) return false; } return true; }
    private bool Word(FdfToken token, string text) => token.Kind == FdfTokenKind.Word && Ascii(token.Bytes, text);
    private async ValueTask Expect(string text) { FdfToken token = await lexer.Next().ConfigureAwait(false); if (!Word(token, text)) throw budget.Malformed(token.Offset); }
    private long? TryInteger(byte[] bytes)
    {
        int i = 0; bool negative = false;
        if (bytes.Length != 0 && bytes[0] is (byte)'+' or (byte)'-') { negative = bytes[0] == '-'; i++; }
        if (i == bytes.Length) return null;
        long result = 0;
        for (; i < bytes.Length; i++) { budget.Work(); int digit = bytes[i] - '0'; if (digit is < 0 or > 9 || result > (long.MaxValue - digit) / 10) return null; result = result * 10 + digit; }
        return negative ? -result : result;
    }
    private long Integer(FdfToken token) => token.Kind == FdfTokenKind.Number && TryInteger(token.Bytes) is long value ? value : throw budget.Malformed(token.Offset);
    private long DirectInteger(Value value) => value.Kind == Kind.Number && value.Integer is long number ? number : throw budget.Malformed(value.Offset);
}

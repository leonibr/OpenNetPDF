namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private ForwardObjectCursor? objectCursor;
    private readonly record struct ObjectPair(long Number, long Offset);

    private Value ResolveCompressed(Reference reference, Entry entry, int depth)
    {
        if (reference.Generation != 0 || !index.TryGetValue(entry.Offset, out var container)
            || container.Kind != EntryKind.Ordinary || container.Generation != 0)
            throw budget.Malformed();
        if (resolved.TryGetValue(reference.Object, out var cached)) return cached;
        var containerEnd = HistoricalObjectEnd(entry.Offset);
        budget.Storage(512, container.Offset); // Selected cache/active member and container set nodes.
        if (!resolving.Add(reference.Object)) throw budget.Malformed(container.Offset);
        var saved = lexer.Position; var end = lexer.End;
        var addedContainer = false;
        long temporary = 0;
        FlateContentCursor? decodedCursor = null;
        AsciiHexContentCursor? hexCursor = null;
        Ascii85ContentCursor? ascii85Cursor = null;
        FilterChainContentCursor? chainCursor = null;
        long chainStorage = 0;
        long codecStorage = 0;
        Exception? primary = null;
        PdfSecurityStreamWindow? securityWindow = null;
        try
        {
            addedContainer = resolving.Add(entry.Offset);
            if (!addedContainer) throw budget.Malformed(container.Offset);
            lexer.Position = container.Offset; lexer.End = containerEnd;
            if (Unsigned(lexer.Next()) != entry.Offset || Unsigned(lexer.Next()) != 0)
                throw budget.Malformed(container.Offset);
            Expect("obj");
            var dictionary = RequireDictionary(ReadValue(0));
            var securityFilters = ValidateSecurityStreamFilters(dictionary, false);
            if (!securityFilters.IsCompleted) throw new InvalidOperationException("Synchronous security filter admission suspended.");
            dictionary=securityFilters.GetAwaiter().GetResult();
            var securityDecrypt=SecurityStreamDecrypts(dictionary);
            RequireName(dictionary, "Type", "ObjStm");
            Allowed(dictionary, "Type", "N", "First", "Length", "Filter", "DecodeParms", "Extends");
            var count = RequiredInteger(dictionary, "N"); var first = RequiredInteger(dictionary, "First");
            if (count < 0 || first < 0 || entry.MemberIndex < 0 || entry.MemberIndex >= count)
                throw budget.Malformed(container.Offset);
            if (count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", container.Offset);
            if (count > budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", container.Offset);
            var flate = false;
            dictionary = ManagedFilterHeader(dictionary, container.Offset);
            var hex = false;
            var ascii85 = false;
            Array? chain = null;
            if (TryGet(dictionary, "Filter", out var filter) && filter is not Null)
            {
                if (filter is Array ordered)
                {
                    if (ordered.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", container.Offset);
                    foreach (var item in ordered.Items)
                    {
                        budget.Work(1, container.Offset);
                        if (item is not Name stageName) throw budget.Malformed(container.Offset);
                        ReadFilterKind(stageName, container.Offset, xref: false);
                    }
                    chain = ordered;
                }
                else
                {
                if (filter is not Name name) throw budget.Malformed(container.Offset);
                var kind = ReadFilterKind(name, container.Offset, xref: false);
                flate = kind == 1; hex = kind == 0; ascii85 = kind == 2;
                }
            }
            TiffPrediction? prediction = null;
            if (TryGet(dictionary, "DecodeParms", out var parameters) && parameters is not Null)
            {
                if (chain is not null)
                {
                    if (parameters is not Array slots || slots.Items.Count != chain.Items.Count) throw budget.Malformed(container.Offset);
                    foreach (var slot in slots.Items)
                    {
                        budget.Work(1, container.Offset);
                        if (slot is not Null && slot is not Dictionary) throw budget.Malformed(container.Offset);
                    }
                }
                else
                {
                if (parameters is not Dictionary predictionParameters) throw budget.Malformed(container.Offset);
                if (hex || ascii85)
                    throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: container.Offset);
                if (!flate) throw budget.Unsupported(container.Offset);
                prediction = ReadChainPrediction(predictionParameters, container.Offset);
                }
            }
            ValidateObjectCollection(dictionary, entry.Offset, container.Offset, depth);
            var length = ReadObjectStreamLength(dictionary, depth, container.Offset);
            Expect("stream");
            var begin = lexer.Position;
            if (lexer.At(begin) == 10) begin++;
            else if (lexer.At(begin) == 13 && lexer.At(begin + 1) == 10) begin += 2;
            else throw budget.Malformed(begin);
            var chained = chain is { Items.Count: > 0 };
            var encoded = flate || hex || ascii85 || chained;
            if (length < 0 || begin > containerEnd || length > containerEnd - begin || !encoded && first > length)
                throw budget.Malformed(begin);
            var physicalPayloadEnd = checked(begin + length);
            securityWindow = OpenSecurityStream(begin, length,securityDecrypt);
            if (securityWindow is not null) length = securityWindow.Length;
            if (!encoded && first > length) throw budget.Malformed(begin);
            if (!encoded)
            {
                if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", begin);
                if (length > budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes) throw budget.Limit("MaxLifetimeContentBytes", begin);
                budget.AcceptDecoded(length, begin);
                lifetimeContentBytes += length; // Same nonrefundable unfiltered extent admission as content.
            }
            var reservation = checked(4096L + 32L + 160L * count);
            budget.Storage(reservation, begin); temporary = reservation;
            var pairs = new ObjectPair[(int)count];
            var numbers = new SortedSet<long>(new ObjectNumberComparer(budget, begin));
            if (chained)
            {
                var stages = chain!.Items.Count;
                var kindsStorage = 64L + 65L * stages;
                budget.Storage(kindsStorage, begin); chainStorage = kindsStorage;
                var kinds = new byte[stages]; var predictions = new TiffPrediction?[stages];
                FillChainSetup(chain, parameters, begin, kinds, predictions, out var natives, out var rows);
                if (natives != 0) FlateContentCursor.CheckHost(budget, begin);
                var storage = checked(FilterChainContentCursor.Storage(stages, natives) + rows);
                budget.Storage(storage, begin); chainStorage += storage;
                chainCursor = new FilterChainContentCursor(budget, lexer, begin, length,
                    budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, kinds, predictions);
            }
            if (flate)
            {
                FlateContentCursor.CheckHost(budget, begin);
                if (length < 2) throw budget.Malformed(begin);
                var cmf = lexer.At(begin); var flags = lexer.At(begin + 1);
                if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0)
                    throw budget.Malformed(begin);
                if ((flags & 32) != 0)
                    throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: begin);
                var storage = 61_440L + (prediction is { } setup ? 64L + 2L * setup.RowBytes : 0);
                budget.Storage(storage, begin); codecStorage = storage;
                decodedCursor = new FlateContentCursor(budget, lexer, begin, length,
                    budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, prediction);
            }
            if (hex)
            {
                budget.Storage(96, begin); codecStorage = 96;
                hexCursor = new AsciiHexContentCursor(budget, lexer, begin, length,
                    budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
            }
            if (ascii85)
            {
                budget.Storage(96, begin); codecStorage = 96;
                ascii85Cursor = new Ascii85ContentCursor(budget, lexer, begin, length,
                    budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
            }
            var decodedEnd = encoded ? long.MaxValue : length;
            objectCursor = new ForwardObjectCursor(budget, lexer, begin, decodedEnd,
                (DecodedVectorTokenCursor?)decodedCursor ?? (DecodedVectorTokenCursor?)hexCursor
                    ?? (DecodedVectorTokenCursor?)ascii85Cursor ?? chainCursor) { End = first };
            for (var i = 0; i < pairs.Length; i++)
            {
                budget.Work(1, begin);
                var number = Unsigned(objectCursor.Next()); var offset = Unsigned(objectCursor.Next());
                if (number == 0 || !numbers.Add(number) || i == 0 && offset != 0
                    || i > 0 && offset <= pairs[i - 1].Offset || offset > decodedEnd - first)
                    throw budget.Malformed(begin);
                pairs[i] = new(number, offset);
            }
            if (objectCursor.Next().Text.Length != 0) throw budget.Malformed(begin);
            var selected = (int)entry.MemberIndex;
            if (pairs[selected].Number != reference.Object) throw budget.Malformed(begin);
            var selectedStart = first + pairs[selected].Offset;
            var selectedEnd = selected + 1 == pairs.Length ? decodedEnd : first + pairs[selected + 1].Offset;
            objectCursor.End = decodedEnd;
            while (objectCursor.Position < selectedStart)
                if (objectCursor.ReadByte() < 0) throw budget.Malformed(begin);
            objectCursor.End = selectedEnd;
            budget.Storage(64, begin);
            var value = ReadValue(0);
            if (value is Reference || objectCursor.Next().Text.Length != 0) throw budget.Malformed(begin);
            objectCursor.End = decodedEnd;
            while (objectCursor.ReadByte() >= 0) { }
            if (objectCursor.Position < first || pairs[^1].Offset > objectCursor.Position - first)
                throw budget.Malformed(begin);
            objectCursor = null;
            lexer.Position = physicalPayloadEnd;
            if (lexer.At(lexer.Position) == 10) lexer.Position++;
            else if (lexer.At(lexer.Position) == 13)
            {
                lexer.Position++;
                if (lexer.At(lexer.Position) == 10) lexer.Position++;
            }
            for (var i = 0; i < 9; i++)
                if (lexer.At(lexer.Position + i) != "endstream"[i]) throw budget.Malformed(begin);
            Expect("endstream"); Expect("endobj");
            resolved.Add(reference.Object, value);
            return value;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            objectCursor = null;
            try
            {
                if (chainCursor is not null)
                {
                    lifetimeContentBytes += chainCursor.Accepted;
                    try { chainCursor.Dispose(); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                    }
                }
                if (ascii85Cursor is not null)
                {
                    lifetimeContentBytes += ascii85Cursor.Accepted;
                    ascii85Cursor.Dispose();
                }
                if (hexCursor is not null)
                {
                    lifetimeContentBytes += hexCursor.Accepted;
                    hexCursor.Dispose();
                }
                if (decodedCursor is not null)
                {
                    lifetimeContentBytes += decodedCursor.Accepted;
                    try { decodedCursor.Dispose(); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                    }
                }
            }
            finally
            {
            CloseSecurityStream(securityWindow, false);
            if (codecStorage != 0) budget.ReleaseStorage(codecStorage);
            if (chainStorage != 0) budget.ReleaseStorage(chainStorage);
            if (temporary != 0) budget.ReleaseStorage(temporary);
            if (addedContainer) resolving.Remove(entry.Offset);
            resolving.Remove(reference.Object);
            lexer.End = end; lexer.Position = saved;
            }
        }
    }

    private long ReadObjectStreamLength(Dictionary dictionary, int depth, long origin)
    {
        var value = Required(dictionary, "Length");
        if (value is Reference reference)
        {
            budget.Work(1, origin);
            if (!index.TryGetValue(reference.Object, out var entry)
                || entry.Kind == EntryKind.Compressed) throw budget.Malformed(origin);
            value = Resolve(reference, checked(depth + 1));
        }
        return value is Number { Integer: { } length } ? length : throw budget.Malformed(origin);
    }

    private PdfLexer.Token ObjectNext() => objectCursor?.Next() ?? lexer.Next();
    private PdfLexer.Token ObjectPeek() => objectCursor?.Peek() ?? lexer.Peek();
    private void ObjectPush(PdfLexer.Token token) { if (objectCursor is null) lexer.Push(token); else objectCursor.Push(token); }
    private long ObjectPosition => objectCursor?.Origin ?? lexer.Position;
    private long ObjectOffset(long offset, int delta) => objectCursor is null ? offset + delta : objectCursor.Origin;
    private void ObjectExpect(string text) { var token = ObjectNext(); if (token.Text != text) throw budget.Malformed(token.Offset); }

    private sealed class ObjectNumberComparer(ReaderBudget budget, long origin) : IComparer<long>
    {
        public int Compare(long left, long right) { budget.Work(1, origin); return left.CompareTo(right); }
    }

    // Finite object-token lookahead over forward bytes; scalar/container syntax stays in ReadValue.
    private sealed class ForwardObjectCursor(ReaderBudget budget, PdfLexer source, long origin, long length,
        DecodedVectorTokenCursor? decoded = null, bool untilDecodedEnd = false) : IObjectTextInput
    {
        long IObjectTextInput.TextPosition => Position;
        // Forward content has a true-EOF available-byte extent, not a fabricated raw length.
        long IObjectTextInput.TextEnd => untilDecodedEnd ? Position + (PeekByte() < 0 ? 0 : 1) : End;
        public bool HasSourceOffsets => false;
        int IObjectTextInput.PeekTextByte() => PeekByte();
        int IObjectTextInput.TakeTextByte() => ReadByte();
        internal byte[] ReadText(bool hex)
        {
            var bytes = new PdfTextReader.ForwardBytes(budget, origin); // Scalar owner covered by4096 adapter reserve.
            try { PdfTextReader.Scan(this, budget, origin, hex, null, bytes); return bytes.Finish(); }
            finally { bytes.Release(); }
        }
        private readonly Stack<PdfLexer.Token> pending = new(3);
        internal long Origin => decoded?.Provenance.Anchor ?? origin;
        internal (long? Object, int? Generation, long Anchor) Provenance => decoded?.Provenance ?? (null, null, origin);
        internal long Position { get; private set; }
        internal long TokenSourcePosition {get;private set;}
        internal long End { get; set; } = length;
        private sealed class Chunk(int capacity)
        {
            internal readonly char[] Bytes = new char[capacity];
            internal int Count;
            internal Chunk? Next;
        }
        private int cachedByte = -2;
        internal int PeekByte()
        {
            budget.Work(1, origin);
            if (!untilDecodedEnd && Position >= End) return -1;
            if (decoded is null) return source.At(origin + Position);
            if (cachedByte == -2) cachedByte = decoded.ReadByte();
            return cachedByte;
        }
        internal int ReadByte() { var value = PeekByte(); if (value >= 0) { Position++; cachedByte = -2; } return value; }
        internal PdfLexer.Token Peek() { var token = Next(); Push(token); return token; }
        internal void Push(PdfLexer.Token token) => pending.Push(token);
        private static bool White(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool Delimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
        private Chunk Allocate(int capacity) { budget.Storage(80L + 2L * capacity, origin); return new(capacity); }
        internal PdfLexer.Token Next()
        {
            budget.Work(1, origin);
            if (pending.TryPop(out var saved)) return saved;
            while (true)
            {
                while (White(PeekByte())) ReadByte();
                if (PeekByte() != '%') break;
                while (PeekByte() >= 0 && PeekByte() is not (10 or 13)) ReadByte();
            }
            if (PeekByte() < 0) return new("", origin);
            var provenance = decoded?.Provenance ?? (null, null, origin);
            TokenSourcePosition=decoded is null?Position:decoded.SourceDecodedPosition-1;
            budget.Storage(64, origin);
            var first = ReadByte();
            if (first is '[' or ']' or '(' or ')') return new(((char)first).ToString(), provenance.Item3, provenance.Item1, provenance.Item2);
            if (first is '<' or '>')
            {
                if (PeekByte() == first) { ReadByte(); return new(new string((char)first, 2), provenance.Item3, provenance.Item1, provenance.Item2); }
                return new(((char)first).ToString(), provenance.Item3, provenance.Item1, provenance.Item2);
            }
            var head = Allocate(Math.Min(32, budget.Limits.MaxTokenBytes)); var chunk = head;
            chunk.Bytes[chunk.Count++] = (char)first; var count = 1;
            while (PeekByte() >= 0 && !White(PeekByte()) && !Delimiter(PeekByte()))
            {
                if (count >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", origin);
                if (chunk.Count == chunk.Bytes.Length)
                {
                    chunk.Next = Allocate(Math.Min(1024, budget.Limits.MaxTokenBytes - count)); chunk = chunk.Next;
                }
                budget.Work(1, origin); chunk.Bytes[chunk.Count++] = (char)ReadByte(); count++;
            }
            budget.Storage(24L + 2L * count, origin);
            var text = string.Create(count, (head, budget, origin), static (target, state) =>
            {
                var written = 0;
                for (Chunk? part = state.head; part is not null; part = part.Next)
                {
                    state.budget.Work(part.Count, state.origin); part.Bytes.AsSpan(0, part.Count).CopyTo(target[written..]); written += part.Count;
                }
            });
            return new(text, provenance.Item3, provenance.Item1, provenance.Item2);
        }
    }
}

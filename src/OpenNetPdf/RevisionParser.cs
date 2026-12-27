namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class RevisionSection(SortedDictionary<long, Entry> rows, long origin,
        long size, long rowStorage, long bodyEnd, long bound, long tail)
    {
        internal readonly SortedDictionary<long, Entry> Rows = rows;
        internal readonly long Origin = origin, Size = size, RowStorage = rowStorage,
            BodyEnd = bodyEnd, Bound = bound;
        internal RevisionSection? Older;
        internal long Tail = tail;
        internal HistoricalLength? Lengths;
        internal Dictionary? Trailer;
    }

    private sealed class HistoricalLength(Reference reference, long length, HistoricalLength? next)
    {
        internal readonly Reference Reference = reference;
        internal readonly long Length = length;
        internal readonly HistoricalLength? Next = next;
    }
    private RevisionSection? historicalSections;
    private bool retainRevisionSections;

    private long HistoricalObjectEnd(long number)
    {
        if (historicalSections is null) return eof;
        for (var section = historicalSections; section is not null; section = section.Older)
        {
            budget.Work(1, section.Origin);
            if (section.Rows.ContainsKey(number)) return section.Tail;
        }
        throw budget.Malformed();
    }

    private Dictionary ReadClassicSection(SortedDictionary<long, Entry> entries, long origin,
        ref long physicalRows, out long highest, out Value? previous, out Value? supplement,
        bool linearizedMain = false)
    {
        Span<byte> bytes = stackalloc byte[20];
        highest = -1;
        var hasSubsection = false;
        var subsections = 0;
        while (lexer.Peek().Text != "trailer")
        {
            hasSubsection = true;
            subsections++;
            var first = Unsigned(lexer.Next());
            var count = Unsigned(lexer.Next());
            if (count == 0 || first > long.MaxValue - (count - 1)) throw budget.Malformed(lexer.Position);
            if (count > budget.Limits.MaxIndirectObjects - physicalRows)
                throw budget.Limit("MaxIndirectObjects", lexer.Position);
            physicalRows += count;
            lexer.LineEnd();
            // Consecutive object numbers cannot collide within a new table.
            bool emptyAtStart = entries.Count == 0;
            for (long i = 0; i < count; i++)
            {
                var number = first + i;
                var offset = lexer.Position;
                lexer.Read(bytes);
                if (RecoveryRow(bytes, offset, number)) lexer.Position = offset + 19;
                if (bytes[10] != 32 || bytes[16] != 32 || bytes[17] is not (byte)'n' and not (byte)'f'
                    || !((bytes[18] == 32 && bytes[19] is 10 or 13) || (bytes[18] == 13 && bytes[19] == 10)))
                    throw budget.Malformed(offset);
                long target = 0;
                for (var digit = 0; digit < 10; digit++) target = target * 10 + Digit(bytes[digit], offset + digit);
                var generation = 0;
                for (var digit = 11; digit < 16; digit++) generation = generation * 10 + Digit(bytes[digit], offset + digit);
                if (generation > 65535 || (!emptyAtStart && entries.ContainsKey(number))) throw budget.Malformed(offset);
                var inUse = bytes[17] == (byte)'n';
                if (inUse && (target >= lexer.End || target <= 0)) throw budget.Malformed(offset);
                budget.Work(1, offset);
                budget.Storage(96, offset);
                entries.Add(number, new(target, generation, inUse ? EntryKind.Ordinary : EntryKind.Free));
                highest = Math.Max(highest, number);
            }
        }
        if (!hasSubsection) throw budget.Malformed(origin);
        Expect("trailer");
        var trailer = RequireDictionary(ReadValue(0));
        previous = null;
        supplement = null;
        foreach (var pair in trailer.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            // Preserve the standalone whitelist's original comparisons and work.
            if (Matches(pair.Key, "Size") || Matches(pair.Key, "Root") || Matches(pair.Key, "Info")||Matches(pair.Key,"Encrypt")) continue;
            if (Matches(pair.Key, "ID")) { ValidateRevisionIdentifier(pair.Value); continue; }
            if (Matches(pair.Key, "Prev")) { previous = pair.Value; continue; }
            if (Matches(pair.Key, "Metadata"))
                throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-022");
            if (Matches(pair.Key, "XRefStm")) { supplement = pair.Value; continue; }
            throw budget.Unsupported();
        }
        if (linearizedMain && subsections != 1) throw LinearizedIndexProfile(origin);
        if (!linearizedMain && LinearizedMainOffset(trailer, origin, lexer.End) is { } main)
        {
            trailer = ReadLinearizedBase(entries, trailer, origin, main, subsections, ref physicalRows);
            previous = supplement = null;
        }
        else ValidateClassicBackwardRows(entries, origin);
        return trailer;
    }

    private void ReadRevisions(Dictionary latest, long latestOffset, long size, long physicalRows,
        bool streamSection, long latestTail)
    {
        var savedPosition = lexer.Position;
        var savedEnd = lexer.End;
        budget.Work(1, latestOffset);
        budget.Storage(128, latestOffset); // Effective-map and visited-set headers plus scalar coordinator.
        var visited = new SortedSet<long>();
        var physical = index;
        index = new SortedDictionary<long, Entry>();
        var origin = latestOffset;
        var trailer = latest;
        var rowStorage = streamSection ? 160L : 96L;
        long visitedStorage = 0;
        long sectionStorage = 0;
        RevisionSection? firstSection = null, lastSection = null;
        long bodyEnd = -1, sectionBound = savedEnd;
        long sectionTail = latestTail;
        var complete = false;
        var primaryCount = 0;
        try
        {
            Visit(origin);
            budget.Storage(512, origin);
            sectionStorage = 512;
            while (true)
            {
                if (retainRevisionSections && ++primaryCount >= RevisionMaximum) throw budget.Limit("MaxRevisions", origin);
                budget.Work(1, origin);
                var previous = PreviousSection(trailer, origin);
                var declaredSize = RequiredInteger(trailer, "Size");
                if (declaredSize <= 0) throw budget.Malformed(origin);
                var hasZero = physical.TryGetValue(0, out var zero);
                if (hasZero && (zero.Kind != EntryKind.Free || zero.Generation != 65535)
                    || !streamSection && previous is null && (!hasZero || physical.Count == 0))
                    throw budget.Malformed(origin);
                // Retain physical descriptors until every historical envelope has
                // been validated. The admitted 512-byte section includes this node.
                var retainedSection = new RevisionSection(physical, origin, declaredSize,
                    rowStorage, bodyEnd, sectionBound, sectionTail);
                retainedSection.Trailer = trailer;
                if (lastSection is null) firstSection = retainedSection;
                else lastSection.Older = retainedSection;
                lastSection = retainedSection;
                MergeRows(physical, origin);
                var supplementalOffset = streamSection ? null : SupplementalSection(trailer, origin);
                if (supplementalOffset is not null)
                {
                    Visit(supplementalOffset.Value);
                    lexer.End = origin;
                    lexer.Position = supplementalOffset.Value;
                    budget.Storage(512, supplementalOffset.Value);
                    sectionStorage += 512;
                    physical = new SortedDictionary<long, Entry>();
                    rowStorage = 160;
                    var supplementalNumber = Unsigned(lexer.Next());
                    var supplementalGeneration = Unsigned(lexer.Next());
                    if (supplementalNumber == 0 || supplementalGeneration > 65535)
                        throw budget.Malformed(supplementalOffset.Value);
                    Expect("obj");
                    var dictionary = RequireDictionary(ReadValue(0));
                    RequireName(dictionary, "Type", "XRef");
                    Expect("stream");
                    // Supplemental Prev is syntactically parsed but has no
                    // chronological meaning. Its self is checked in this sink.
                    ReadXrefStream(dictionary, supplementalNumber, (int)supplementalGeneration,
                        supplementalOffset.Value, origin, physical, ref physicalRows,
                        out _, out _, retainEndObject: true);
                    if (physical.TryGetValue(0, out var supplementalZero)
                        && (supplementalZero.Kind != EntryKind.Free || supplementalZero.Generation != 65535))
                        throw budget.Malformed(supplementalOffset.Value);
                    // It shares the primary's envelope, not an independent tail.
                    var supplementalSection = new RevisionSection(physical, supplementalOffset.Value,
                        RequiredInteger(dictionary, "Size"), rowStorage, -1, origin, sectionTail);
                    lastSection.Older = supplementalSection;
                    lastSection = supplementalSection;
                    MergeRows(physical, supplementalOffset.Value);
                }
                trailer = latest; // Do not retain the preceding trailer beyond its scalar link.
                if (previous is null) break;
                Visit(previous.Value);
                lexer.End = origin;
                origin = previous.Value;
                lexer.Position = origin;
                budget.Storage(512, origin);
                sectionStorage += 512;
                physical = new SortedDictionary<long, Entry>();
                var enclosingEnd = lexer.End;
                sectionBound = enclosingEnd;
                bodyEnd = -1;
                sectionTail = -1;
                var representation = lexer.Next();
                if (representation.Text != "xref")
                {
                    var objectNumber = Unsigned(representation);
                    var generation = Unsigned(lexer.Next());
                    if (objectNumber == 0 || generation > 65535) throw budget.Malformed(origin);
                    Expect("obj");
                    var dictionary = RequireDictionary(ReadValue(0));
                    RequireName(dictionary, "Type", "XRef");
                    Expect("stream");
                    rowStorage = 160;
                    streamSection = true;
                    trailer = ReadXrefStream(dictionary, objectNumber, (int)generation, origin, enclosingEnd,
                        physical, ref physicalRows, out _, out _, retainEndObject: true);
                    bodyEnd = lexer.Position;
                    continue; // The historical Length view is completed before envelope validation.
                }
                else
                {
                    rowStorage = 96;
                    streamSection = false;
                    trailer = ReadClassicSection(physical, origin, ref physicalRows, out _, out _, out _);
                }
                sectionTail = lexer.Peek().Offset;
                Expect("startxref");
                if (Unsigned(lexer.Next()) != origin) throw budget.Malformed(lexer.Position);
                var end = lexer.Position;
                while (end < lexer.End && lexer.At(end) is 0 or 9 or 10 or 12 or 13 or 32) end++;
                for (var i = 0; i < 5; i++)
                    if (end + i >= enclosingEnd || lexer.At(end + i) != "%%EOF"[i]) throw budget.Malformed(end);
                if (end + 5 < enclosingEnd && lexer.At(end + 5) is not (0 or 9 or 10 or 12 or 13 or 32))
                    throw budget.Malformed(end + 5);
                RecordSignatureRevisionEnd(origin, end + 5);
            }
            for (var section = firstSection; section is not null; section = section.Older)
                if (section.BodyEnd >= 0) ValidateStreamEnvelope(section);
            // A bootstrap Length may have decoded a container using a provisional
            // enclosing bound. With every actual tail known, repeat its resolution
            // in a fresh cache, enforcing the descriptor owner's own tail.
            for (var section = firstSection; section is not null; section = section.Older)
                for (var length = section.Lengths; length is not null; length = length.Next)
                {
                    budget.Work(1, section.Origin);
                    if (HistoricalStreamLength(section, length.Reference, validated: true) != length.Length)
                        throw budget.Malformed(section.Origin);
                }
            var securityRevisions = ValidateSecurityRevisionGraph(latest, firstSection, false);
            if (!securityRevisions.IsCompleted) throw new InvalidOperationException("Synchronous security revision acquisition suspended.");
            securityRevisions.GetAwaiter().GetResult();
            complete = true;
        }
        finally
        {
            if (retainRevisionSections && complete)
            {
                historicalSections = firstSection;
                visited.Clear();
                budget.ReleaseStorage(128 + visitedStorage);
            }
            else
            {
            long remainingPhysicalStorage = 0;
            var currentRetained = false;
            for (var section = firstSection; section is not null;)
            {
                var older = section.Older;
                currentRetained |= ReferenceEquals(section.Rows, physical);
                remainingPhysicalStorage += checked(section.RowStorage * section.Rows.Count);
                section.Rows.Clear();
                for (var length = section.Lengths; length is not null; length = length.Next)
                    remainingPhysicalStorage += 96;
                section.Lengths = null;
                section.Older = null;
                section = older;
            }
            if (!currentRetained)
            {
                remainingPhysicalStorage += checked(rowStorage * physical.Count);
                physical.Clear();
            }
            firstSection = lastSection = null;
            visited.Clear();
            budget.ReleaseStorage(128 + visitedStorage + sectionStorage + remainingPhysicalStorage);
            }
            lexer.End = savedEnd;
            lexer.Position = savedPosition;
        }

        void Visit(long offset)
        {
            budget.Work(1, offset);
            if (visited.Contains(offset)) throw budget.Malformed(offset);
            if (visited.Count >= budget.Limits.MaxIndirectObjects)
                throw budget.Limit("MaxIndirectObjects", offset);
            budget.Storage(256, offset);
            visitedStorage += 256;
            visited.Add(offset);
        }

        void MergeRows(SortedDictionary<long, Entry> rows, long offset)
        {
            foreach (var pair in rows)
            {
                budget.Work(1, offset);
                if (pair.Key >= size || index.ContainsKey(pair.Key)) continue;
                if (index.Count >= budget.Limits.MaxIndirectObjects)
                    throw budget.Limit("MaxIndirectObjects", offset);
                budget.Storage(160, offset);
                index.Add(pair.Key, pair.Value);
            }
        }
    }

    private void ValidateStreamEnvelope(RevisionSection section)
    {
        lexer.End = section.Bound;
        lexer.Position = section.BodyEnd;
        while (true)
        {
            var token = lexer.Next();
            if (token.Text == "startxref")
            {
                if (Unsigned(lexer.Next()) != section.Origin) throw budget.Malformed(token.Offset);
                var end = lexer.Position;
                while (end < section.Bound && lexer.At(end) is 0 or 9 or 10 or 12 or 13 or 32) end++;
                for (var i = 0; i < 5; i++)
                    if (end + i >= section.Bound || lexer.At(end + i) != "%%EOF"[i]) throw budget.Malformed(end);
                if (end + 5 < section.Bound && lexer.At(end + 5) is not (0 or 9 or 10 or 12 or 13 or 32))
                    throw budget.Malformed(end + 5);
                foreach (var pair in section.Rows)
                {
                    budget.Work(1, section.Origin);
                    if (pair.Value.Kind == EntryKind.Ordinary && pair.Value.Offset >= token.Offset)
                        throw budget.Malformed(section.Origin);
                }
                RecordSignatureRevisionEnd(section.Origin, end + 5);
                section.Tail = token.Offset;
                lexer.Position = end + 5;
                return;
            }
            var number = Unsigned(token);
            if (number == 0 || Unsigned(lexer.Next()) > 65535) throw budget.Malformed(token.Offset);
            Expect("obj");
            budget.Storage(64, token.Offset);
            var value = ReadValue(0);
            var ending = lexer.Next();
            if (ending.Text == "stream")
            {
                var dictionary = RequireDictionary(value);
                var lengthValue = Required(dictionary, "Length");
                var length = lengthValue is Reference reference
                    ? HistoricalStreamLength(section, reference)
                    : lengthValue is Number { Integer: >= 0 } direct ? direct.Integer.Value
                    : throw budget.Malformed(ending.Offset);
                if (lengthValue is Reference lengthReference)
                {
                    budget.Storage(96, ending.Offset);
                    section.Lengths = new HistoricalLength(lengthReference, length, section.Lengths);
                }
                var streamEol = lexer.At(lexer.Position);
                if (streamEol == 10) lexer.Position++;
                else if (streamEol == 13 && lexer.At(lexer.Position + 1) == 10) lexer.Position += 2;
                else throw budget.Malformed(lexer.Position);
                var begin = lexer.Position;
                if (length < 0 || begin > section.Bound || length > section.Bound - begin)
                    throw budget.Malformed(begin);
                budget.Work(1, begin);
                budget.Check(begin);
                lexer.Position = begin + length;
                if (lexer.At(lexer.Position) == 10) lexer.Position++;
                else if (lexer.At(lexer.Position) == 13)
                {
                    lexer.Position++;
                    if (lexer.At(lexer.Position) == 10) lexer.Position++;
                }
                Expect("endstream");
                ending = lexer.Next();
            }
            if (ending.Text != "endobj") throw budget.Malformed(ending.Offset);
        }
    }

    private long HistoricalStreamLength(RevisionSection section, Reference reference, bool validated = false)
    {
        var savedIndex = index;
        var savedResolved = resolved;
        var savedResolving = resolving;
        var savedEof = eof;
        var savedSections = historicalSections;
        var savedPosition = lexer.Position;
        var savedEnd = lexer.End;
        budget.Storage(512, section.Origin);
        var historical = new SortedDictionary<long, Entry>();
        long descriptors = 0;
        try
        {
            for (var current = section; current is not null; current = current.Older)
                foreach (var pair in current.Rows)
                {
                    budget.Work(1, section.Origin);
                    if (pair.Key >= section.Size || historical.ContainsKey(pair.Key)) continue;
                    if (historical.Count >= budget.Limits.MaxIndirectObjects)
                        throw budget.Limit("MaxIndirectObjects", section.Origin);
                    budget.Storage(160, section.Origin);
                    descriptors += 160;
                    historical.Add(pair.Key, pair.Value);
                }
            index = historical;
            resolved = new SortedDictionary<long, Value>();
            resolving = new HashSet<long>();
            eof = validated ? section.Tail : section.Bound;
            historicalSections = validated ? section : null;
            var value = Resolve(reference, 0);
            if (value is not Number { Integer: >= 0 } number) throw budget.Malformed(section.Origin);
            return number.Integer.Value;
        }
        finally
        {
            // Resolved syntax keeps its existing conservative admission. No
            // unproved cache/value release is deducted from the storage ledger.
            index = savedIndex;
            resolved = savedResolved;
            resolving = savedResolving;
            eof = savedEof;
            historicalSections = savedSections;
            historical.Clear();
            budget.ReleaseStorage(512 + descriptors);
            lexer.End = savedEnd;
            lexer.Position = savedPosition;
        }
    }

    private long? PreviousSection(Dictionary trailer, long origin)
    {
        if (!TryGet(trailer, "Prev", out var value) || value is Null) return null;
        if (value is Reference) throw budget.Unsupported(origin);
        if (value is not Number { Integer: long target } || target < 0 || target >= origin || target >= budget.Length)
            throw budget.Malformed(origin);
        return target;
    }

    private long? SupplementalSection(Dictionary trailer, long origin)
    {
        if (!TryGet(trailer, "XRefStm", out var value) || value is Null) return null;
        if (value is Reference) throw budget.Unsupported(origin);
        if (value is not Number { Integer: long target } || target < 0 || target >= origin || target >= budget.Length)
            throw budget.Malformed(origin);
        return target;
    }
}

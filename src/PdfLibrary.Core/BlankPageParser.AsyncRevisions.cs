namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private readonly record struct AsyncPhysicalSection(Dictionary Trailer, long Highest, long PhysicalRows, long BodyEnd, bool Stream);
    private readonly record struct AsyncOwnedEntry(Entry Value, AsyncRevisionOwner Owner);
    private sealed class AsyncRevisionOwner(SortedDictionary<long, Entry> rows, AsyncPhysicalSection parsed, long origin, long bound, long tail)
    {
        internal SortedDictionary<long, Entry>? Rows = rows;
        internal Dictionary? Trailer = parsed.Trailer;
        internal readonly long Origin = origin, Bound = bound, BodyEnd = parsed.BodyEnd, RowWidth = parsed.Stream ? 160 : 96;
        internal long DeclaredSize, Tail = tail;
        internal bool Stream = parsed.Stream;
        internal AsyncRevisionOwner? Older, Primary;
        internal HistoricalLength? Lengths;
    }
    private sealed class AsyncRevisionState
    {
        internal AsyncRevisionOwner? First, Last;
        internal SortedDictionary<long, Entry>? PendingRows;
        internal SortedDictionary<long, AsyncOwnedEntry>? Effective;
        internal SortedSet<long>? Visited;
        internal long Held, PendingRowWidth, PhysicalRows, LatestSize;
    }
    private AsyncRevisionState? asyncRevisionState;
    private SortedDictionary<long, AsyncOwnedEntry>? asyncLookup;
    private bool asyncProvisionalLookup;
    private long asyncStandaloneTail = -1;

    private bool TryAsyncEntry(long number, out Entry entry)
    {
        if (asyncLookup is null) return index.TryGetValue(number, out entry);
        budget.Work(1);
        if (asyncLookup.TryGetValue(number, out var selected)) { entry = selected.Value; return true; }
        entry = default; return false;
    }
    private long AsyncObjectEnd(long number)
    {
        if (asyncLookup is null) return asyncStandaloneTail >= 0 ? asyncStandaloneTail : eof;
        budget.Work(1);
        if (!asyncLookup.TryGetValue(number, out var selected)) throw budget.Malformed();
        var owner = selected.Owner.Primary ?? selected.Owner;
        if (owner.Tail >= 0) return owner.Tail;
        if (asyncProvisionalLookup) return owner.Bound;
        throw budget.Malformed(owner.Origin);
    }
    private void ClearAsyncRevisionState()
    {
        asyncLookup = null; asyncProvisionalLookup = false;
        var state = asyncRevisionState; asyncRevisionState = null;
        if (state is null) return;
        long rowStorage = 0;
        state.Effective?.Clear(); state.Effective = null;
        for (var section = state.First; section is not null;)
        {
            var older = section.Older;
            if (section.Rows is { } rows)
            { rowStorage += checked(section.RowWidth * rows.Count); rows.Clear(); section.Rows = null; }
            for (var length = section.Lengths; length is not null; length = length.Next) rowStorage += 96;
            section.Lengths = null; section.Trailer = null; section.Older = null; section.Primary = null;
            section = older;
        }
        if (state.PendingRows is { } pending)
        { rowStorage += checked(state.PendingRowWidth * pending.Count); pending.Clear(); state.PendingRows = null; }
        state.First = state.Last = null; state.Visited?.Clear(); state.Visited = null;
        budget.ReleaseStorage(checked(state.Held + rowStorage)); state.Held = 0;
    }
    private void AllowedAsyncPrimaryHeader(Dictionary dictionary, bool stream)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            if (Matches(pair.Key, "ID")) { ValidateRevisionIdentifier(pair.Value); continue; }
            if (stream && Matches(pair.Key, "Type") || Matches(pair.Key, "Size") || Matches(pair.Key, "Root") || Matches(pair.Key, "Info")||Matches(pair.Key,"Encrypt")) continue;
            if (stream && (Matches(pair.Key, "W") || Matches(pair.Key, "Length") || Matches(pair.Key, "Index") || Matches(pair.Key, "Filter") || Matches(pair.Key, "DecodeParms"))) continue;
            if (Matches(pair.Key, "Prev")) continue;
            if (Matches(pair.Key, "Metadata")) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-022");
            if (Matches(pair.Key, "XRefStm")) { if (stream) throw budget.Unsupported(); continue; }
            throw budget.Unsupported();
        }
    }
    private async ValueTask<long> ReadAsyncEnvelopeEnd(long origin, long bound)
    {
        budget.Storage(512, origin);
        try
        {
        var input = asyncLexer!;
        var marker = await input.NextAsync().ConfigureAwait(false);
        if (marker.Text != "startxref" || Unsigned(await input.NextAsync().ConfigureAwait(false)) != RecoveryTailValue(origin)) throw budget.Malformed(marker.Offset);
        var end = input.Position;
        while (end < bound && await input.AtAsync(end).ConfigureAwait(false) is 0 or 9 or 10 or 12 or 13 or 32) end++;
        if (bound < 5 || end > bound - 5) throw budget.Malformed(end);
        for (var i = 0; i < 5; i++)
            if (end + i >= bound || await input.AtAsync(end + i).ConfigureAwait(false) != "%%EOF"[i]) throw budget.Malformed(end);
        if (end + 5 < bound && await input.AtAsync(end + 5).ConfigureAwait(false) is not (0 or 9 or 10 or 12 or 13 or 32)) throw budget.Malformed(end + 5);
        RecordSignatureRevisionEnd(origin, end + 5);
        input.Position = end + 5;
        return marker.Offset;
        }
        finally { budget.ReleaseStorage(512); }
    }
    private void AddAsyncRevisionVisit(AsyncRevisionState state, long origin)
    {
        budget.Work(1, origin);
        if (state.Visited!.Contains(origin)) throw budget.Malformed(origin);
        if (state.Visited.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", origin);
        budget.Storage(256, origin); state.Held += 256; state.Visited.Add(origin);
    }
    private AsyncRevisionOwner RetainAsyncSection(AsyncRevisionState state, SortedDictionary<long, Entry> rows,
        AsyncPhysicalSection parsed, long origin, long bound, long tail, bool reservationHeld = false)
    {
        if (!reservationHeld) { budget.Storage(512, origin); state.Held += 512; }
        var owner = new AsyncRevisionOwner(rows, parsed, origin, bound, tail) { DeclaredSize = RequiredInteger(parsed.Trailer, "Size") };
        if (owner.DeclaredSize <= 0) throw budget.Malformed(origin);
        if (state.Last is null) state.First = owner; else state.Last.Older = owner;
        state.Last = owner; state.PendingRows = null;
        return owner;
    }
    private SortedDictionary<long, AsyncOwnedEntry> BuildAsyncView(AsyncRevisionOwner start, long size, AsyncRevisionState? state, out long held)
    {
        held = 0;
        var map = new SortedDictionary<long, AsyncOwnedEntry>(new ObjectNumberComparer(budget, start.Origin));
        try
        {
        for (var section = start; section is not null; section = section.Older)
        {
            foreach (var pair in section.Rows!)
            {
                budget.Work(1, section.Origin);
                if (pair.Key >= size || map.ContainsKey(pair.Key)) continue;
                if (map.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", section.Origin);
                if (map.Count == int.MaxValue) throw budget.Limit("MaxAccountedStorageBytes", section.Origin);
                budget.Storage(160, section.Origin); held += 160;
                if (state is not null) state.Held += 160;
                map.Add(pair.Key, new(pair.Value, section));
            }
        }
        return map;
        }
        catch { map.Clear(); throw; }
    }
    private async ValueTask BuildAsyncRevisionIndex(AsyncPhysicalSection latest, long origin, long finalTail, long latestBound)
    {
        budget.Storage(512, origin);
        try
        {
            budget.Storage(2176, origin); // coordinator128 and walk2048, before state construction.
            var state = new AsyncRevisionState { Held = 2176, PhysicalRows = latest.PhysicalRows,
                LatestSize = RequiredInteger(latest.Trailer, "Size") };
            asyncRevisionState = state;
            state.Visited = new SortedSet<long>(new ObjectNumberComparer(budget, origin));
            var first = RetainAsyncSection(state, index, latest, origin, latestBound, latest.Stream ? -1 : finalTail);
            index = null!;
            var current = first;
            var primaryCount = 0;
            AddAsyncRevisionVisit(state, current.Origin);
            while (true)
            {
                if (++primaryCount >= RevisionMaximum) throw budget.Limit("MaxRevisions", current.Origin);
                var previous = PreviousSection(current.Trailer!, current.Origin);
                if (current.Rows!.TryGetValue(0, out var zero) && (zero.Kind != EntryKind.Free || zero.Generation != 65535)
                    || !current.Stream && previous is null && (!current.Rows.ContainsKey(0) || current.Rows.Count == 0)) throw budget.Malformed(current.Origin);
                var supplemental = current.Stream ? null : SupplementalSection(current.Trailer!, current.Origin);
                if (supplemental is { } supplementOrigin)
                {
                    AddAsyncRevisionVisit(state, supplementOrigin);
                    var parsed = await ReadAsyncOlderSection(state, supplementOrigin, current.Origin, supplement: true, current.Tail).ConfigureAwait(false);
                    var owner = RetainAsyncSection(state, state.PendingRows!, parsed, supplementOrigin, current.Origin, current.Tail, reservationHeld: true);
                    owner.Primary = current;
                }
                if (previous is null) break;
                AddAsyncRevisionVisit(state, previous.Value);
                var older = await ReadAsyncOlderSection(state, previous.Value, current.Origin, supplement: false).ConfigureAwait(false);
                current = RetainAsyncSection(state, state.PendingRows!, older, previous.Value, current.Origin,
                    older.Stream ? -1 : asyncLexer!.Position, reservationHeld: true);
                if (!older.Stream)
                {
                    // ReadAsyncOlderSection already consumed the exact classic envelope and records its marker separately.
                    current.Tail = lastAsyncPhysicalTail;
                }
            }
            for (var section = state.First; section is not null; section = section.Older)
                if (section.Stream && section.Primary is null) await ValidateAsyncStreamEnvelope(section).ConfigureAwait(false);
            for (var section = state.First; section is not null; section = section.Older)
            {
                if (section.Primary is not null) section.Tail = section.Primary.Tail;
                foreach (var pair in section.Rows!)
                {
                    budget.Work(1, section.Origin);
                    if (pair.Value.Kind == EntryKind.Ordinary && pair.Value.Offset >= section.Tail) throw budget.Malformed(section.Origin);
                }
            }
            for (var section = state.First; section is not null; section = section.Older)
                for (var length = section.Lengths; length is not null; length = length.Next)
                {
                    budget.Work(1, section.Origin);
                    if (await HistoricalStreamLengthAsync(section, length.Reference, validated: true).ConfigureAwait(false) != length.Length) throw budget.Malformed(section.Origin);
                }
            // Construct only after every envelope is validated, with owner references retained through Parse.
            state.Effective = BuildAsyncView(first, state.LatestSize, state, out _);
            asyncLookup = state.Effective; asyncProvisionalLookup = false;
            await ValidateSecurityRevisionGraph(latest.Trailer, null, true).ConfigureAwait(false);
            resolved.Clear(); resolving.Clear();
        }
        finally { budget.ReleaseStorage(512); }
    }
    private long lastAsyncPhysicalTail;
    private async ValueTask<AsyncPhysicalSection> ReadAsyncOlderSection(AsyncRevisionState state, long origin, long bound, bool supplement, long? primaryTail = null)
    {
        budget.Storage(512, origin);
        try
        {
            budget.Storage(512, origin); state.Held += 512;
            var rows = new SortedDictionary<long, Entry>(new ObjectNumberComparer(budget, origin));
            state.PendingRows = rows;
            var input = asyncLexer!; input.End = bound; input.Position = origin;
            var token = await input.NextAsync().ConfigureAwait(false);
            AsyncPhysicalSection result;
            if (token.Text == "xref")
            {
                if (supplement) throw budget.Malformed(origin);
                state.PendingRowWidth = 96;
                result = await ReadClassicAsync(origin, rows, state.PhysicalRows, permitPointers: true).ConfigureAwait(false);
                lastAsyncPhysicalTail = await ReadAsyncEnvelopeEnd(origin, bound).ConfigureAwait(false);
            }
            else
            {
                state.PendingRowWidth = 160;
                var number = Unsigned(token); var generation = Unsigned(await input.NextAsync().ConfigureAwait(false));
                if (number == 0 || generation > 65535) throw budget.Malformed(origin);
                await ExpectAsync("obj").ConfigureAwait(false);
                var dictionary = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
                RequireName(dictionary, "Type", "XRef");
                result = await ReadXrefStreamAsync(dictionary, number, (int)generation, origin, bound,
                    rows, state.PhysicalRows, permitPointers: true, requireDense: false, ordinaryTargetBound: primaryTail).ConfigureAwait(false);
            }
            state.PhysicalRows += result.PhysicalRows;
            if (rows.TryGetValue(0, out var zero) && (zero.Kind != EntryKind.Free || zero.Generation != 65535)) throw budget.Malformed(origin);
            return result;
        }
        finally { budget.ReleaseStorage(512); }
    }

    private async ValueTask<long> HistoricalStreamLengthAsync(AsyncRevisionOwner section, Reference reference, bool validated = false)
    {
        budget.Storage(1024, section.Origin); // context/cache/set headers512 plus live resolver helper512.
        var savedMap = asyncLookup; var savedProvisional = asyncProvisionalLookup;
        var savedResolved = resolved; var savedResolving = resolving;
        var input = asyncLexer!; var savedPosition = input.Position; var savedEnd = input.End;
        SortedDictionary<long, AsyncOwnedEntry>? view = null;
        SortedDictionary<long, Value>? values = null; HashSet<long>? active = null;
        long held = 0;
        try
        {
            view = BuildAsyncView(section, section.DeclaredSize, null, out held);
            values = new SortedDictionary<long, Value>(); active = new HashSet<long>();
            asyncLookup = view; asyncProvisionalLookup = !validated;
            resolved = values; resolving = active;
            var value = await ResolveAsync(reference, 0, envelopeLength: true).ConfigureAwait(false);
            if (value is not Number { Integer: >= 0 } number) throw budget.Malformed(section.Origin);
            return number.Integer.Value;
        }
        finally
        {
            // Each resolver fully closes its active body before this context can be detached.
            asyncLookup = savedMap; asyncProvisionalLookup = savedProvisional;
            resolved = savedResolved; resolving = savedResolving;
            values?.Clear(); values = null; active?.Clear(); active = null; view?.Clear(); view = null;
            savedMap = null; savedResolved = null!; savedResolving = null!;
            input.End = savedEnd; input.Position = savedPosition; input = null!;
            budget.ReleaseStorage(1024 + held);
        }
    }
    private async ValueTask ValidateAsyncStreamEnvelope(AsyncRevisionOwner? section, long standaloneBodyEnd = 0, long standaloneOrigin = 0, long standaloneBound = 0, long expectedTail = 0)
    {
        var origin = section?.Origin ?? standaloneOrigin;
        var bound = section?.Bound ?? standaloneBound;
        var bodyEnd = section?.BodyEnd ?? standaloneBodyEnd;
        budget.Storage(512, origin);
        try
        {
            var input = asyncLexer!; input.End = bound; input.Position = bodyEnd;
            while (true)
            {
                var token = await input.PeekAsync().ConfigureAwait(false);
                if (token.Text == "startxref")
                {
                    var tail = await ReadAsyncEnvelopeEnd(origin, bound).ConfigureAwait(false);
                    if (section is not null) section.Tail = tail;
                    else if (tail != expectedTail) throw budget.Malformed(origin);
                    return;
                }
                token = await input.NextAsync().ConfigureAwait(false);
                var number = Unsigned(token);
                if (number == 0 || Unsigned(await input.NextAsync().ConfigureAwait(false)) > 65535) throw budget.Malformed(token.Offset);
                await ExpectAsync("obj").ConfigureAwait(false); budget.Storage(64, token.Offset);
                var value = await ReadValueAsync(0).ConfigureAwait(false);
                var ending = await input.NextAsync().ConfigureAwait(false);
                if (ending.Text == "stream")
                {
                    var dictionary = RequireDictionary(value); var lengthValue = Required(dictionary, "Length");
                    long length;
                    if (lengthValue is Reference reference)
                    {
                        if (section is not null)
                        {
                            length = await HistoricalStreamLengthAsync(section, reference).ConfigureAwait(false);
                            budget.Storage(96, ending.Offset);
                            section.Lengths = new HistoricalLength(reference, length, section.Lengths);
                        }
                        else length = await StandaloneEnvelopeLengthAsync(reference, origin).ConfigureAwait(false);
                    }
                    else if (lengthValue is Number { Integer: >= 0 } direct) length = direct.Integer.Value;
                    else throw budget.Malformed(ending.Offset);
                    var eol = await input.AtAsync(input.Position).ConfigureAwait(false);
                    if (eol == 10) input.Position++;
                    else if (eol == 13 && await input.AtAsync(input.Position + 1).ConfigureAwait(false) == 10) input.Position += 2;
                    else throw budget.Malformed(input.Position);
                    var begin = input.Position;
                    if (begin > bound || length > bound - begin) throw budget.Malformed(begin);
                    budget.Work(1, begin); budget.Check(begin); input.Position = begin + length;
                    eol = await input.AtAsync(input.Position).ConfigureAwait(false);
                    if (eol == 10) input.Position++;
                    else if (eol == 13) { input.Position++; if (await input.AtAsync(input.Position).ConfigureAwait(false) == 10) input.Position++; }
                    await ExpectAsync("endstream").ConfigureAwait(false); ending = await input.NextAsync().ConfigureAwait(false);
                }
                if (ending.Text != "endobj") throw budget.Malformed(ending.Offset);
            }
        }
        finally { section = null!; budget.ReleaseStorage(512); }
    }
    private async ValueTask<long> StandaloneEnvelopeLengthAsync(Reference reference, long origin)
    {
        budget.Storage(1024, origin);
        var savedResolved = resolved; var savedResolving = resolving;
        var input = asyncLexer!; var position = input.Position; var end = input.End;
        SortedDictionary<long, Value>? values = null; HashSet<long>? active = null;
        try
        {
            values = new SortedDictionary<long, Value>(); active = new HashSet<long>();
            resolved = values; resolving = active;
            var value = await ResolveAsync(reference, 0, envelopeLength: true).ConfigureAwait(false);
            if (value is not Number { Integer: >= 0 } number) throw budget.Malformed(origin);
            return number.Integer.Value;
        }
        finally
        {
            resolved = savedResolved; resolving = savedResolving;
            values?.Clear(); values = null; active?.Clear(); active = null;
            savedResolved = null!; savedResolving = null!;
            input.End = end; input.Position = position; input = null!; budget.ReleaseStorage(1024);
        }
    }
}

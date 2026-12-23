namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Annex F's forward Prev is the other half of ONE base index, not an
    // incremental revision. Hints and their offsets never direct resolution.
    private PdfException LinearizedIndexProfile(long origin)
    {
        var error = new PdfException("UnsupportedFeature", budget.OperationName,
            featureId: "PDF-061", sourceOffset: origin);
        error.Data["PdfLibrary.LinearizationReason"] = "I54-layout-profile";
        return error;
    }

    private long? LinearizedMainOffset(Dictionary trailer, long origin, long sectionEnd)
    {
        if (!TryGet(trailer, "Prev", out var previous) || previous is not Number { Integer: long target }
            || target <= origin) return null;
        // A historical base cannot point into a newer revision, even when its
        // forward Prev resembles the front index of a linearized document.
        if (target >= sectionEnd) throw budget.Malformed(origin);
        return target;
    }

    private void ValidateClassicBackwardRows(SortedDictionary<long, Entry> rows, long origin)
    {
        foreach (var pair in rows)
        {
            budget.Work(1, origin);
            if (pair.Value.InUse && pair.Value.Offset >= origin) throw budget.Malformed(origin);
        }
    }

    private KeyValuePair<long, Entry> LinearizedFront(SortedDictionary<long, Entry> rows,
        Dictionary trailer, long origin, long main, int subsections)
    {
        if (subsections != 1 || rows.Count == 0 || main <= origin || main >= budget.Length
            || TryGet(trailer, "XRefStm", out var supplement) && supplement is not Null)
            throw LinearizedIndexProfile(origin);
        KeyValuePair<long, Entry> first = default;
        var count = 0L;
        foreach (var pair in rows)
        {
            budget.Work(1, origin);
            if (count == 0) first = pair;
            if (pair.Key != first.Key + count || !pair.Value.InUse || pair.Value.Generation != 0)
                throw LinearizedIndexProfile(origin);
            count++;
        }
        if (first.Key <= 0 || first.Value.Offset >= origin || first.Value.Offset >= 1024
            || RequiredInteger(trailer, "Size") != first.Key + count)
            throw LinearizedIndexProfile(origin);
        var root = RequiredReference(trailer, "Root");
        if (root.Generation != 0 || !rows.ContainsKey(root.Object) || root.Object == first.Key)
            throw LinearizedIndexProfile(origin);
        return first;
    }

    private void ValidateLinearizedMain(SortedDictionary<long, Entry> front,
        SortedDictionary<long, Entry> main, Dictionary trailer, long firstNumber,
        long frontOrigin, long frontEnd, long mainOrigin)
    {
        if (trailer.Items.Count != 1 || !TryGet(trailer, "Size", out _)
            || RequiredInteger(trailer, "Size") != firstNumber || main.Count != firstNumber)
            throw LinearizedIndexProfile(mainOrigin);
        long expected = 0;
        foreach (var pair in main)
        {
            budget.Work(1, mainOrigin);
            if (pair.Key != expected++) throw LinearizedIndexProfile(mainOrigin);
            var row = pair.Value;
            if (pair.Key == 0)
            {
                if (row.Kind != EntryKind.Free || row.Generation != 65535 || row.Offset != 0)
                    throw budget.Malformed(mainOrigin);
            }
            else if (!row.InUse || row.Generation != 0) throw LinearizedIndexProfile(mainOrigin);
            else if (row.Offset < frontEnd || row.Offset >= mainOrigin) throw budget.Malformed(mainOrigin);
        }
        foreach (var pair in front)
        {
            budget.Work(1, frontOrigin);
            if (pair.Key == firstNumber) continue; // The parameter object precedes the front xref.
            if (pair.Value.Offset < frontEnd || pair.Value.Offset >= mainOrigin)
                throw budget.Malformed(frontOrigin);
        }
    }

    private Dictionary LinearizedTrailer(Dictionary front)
    {
        // An operation-owned view; keys and immutable values retain their existing
        // syntax ownership. Do not mutate a parsed trailer or invent a second
        // security context for the main section's Size-only dictionary.
        budget.Storage(128);
        var items = new SortedDictionary<byte[], Value>(new ByteComparer(budget));
        foreach (var pair in front.Items)
        {
            budget.Work(1);
            if (Matches(pair.Key, "Prev")) continue;
            budget.Storage(96);
            items.Add(pair.Key, pair.Value);
        }
        return new Dictionary(items);
    }

    private void MergeLinearizedRows(SortedDictionary<long, Entry> front,
        SortedDictionary<long, Entry> main, long origin)
    {
        foreach (var pair in main)
        {
            budget.Work(1, origin);
            budget.Storage(96, origin); // Both maps coexist until transfer completes.
            front.Add(pair.Key, pair.Value);
        }
    }

    private Dictionary ReadLinearizedBase(SortedDictionary<long, Entry> front,
        Dictionary trailer, long origin, long mainOrigin, int subsections, ref long physicalRows)
    {
        signingLinearizedBase = true;
        var first = LinearizedFront(front, trailer, origin, mainOrigin, subsections);
        var frontEnd = lexer.Position;
        var savedEnd = lexer.End;
        var pending = securityObjectPending;
        var syntax = securitySyntaxOnly;
        try
        {
            lexer.End = Math.Min(origin, 1024);
            lexer.Position = 0;
            var objectNumber = lexer.Next();
            if (objectNumber.Offset != first.Value.Offset || Unsigned(objectNumber) != first.Key || Unsigned(lexer.Next()) != 0
                || lexer.Next().Text != "obj") throw budget.Malformed(first.Value.Offset);
            securityObjectPending = false; securitySyntaxOnly = true;
            var marker = RequireDictionary(ReadValue(0));
            if (!TryGet(marker, "Linearized", out var value) || value is not Number n || n.Real != 1)
                throw LinearizedIndexProfile(first.Value.Offset);
            if (lexer.Next().Text != "endobj") throw budget.Malformed(first.Value.Offset);
        }
        finally
        {
            lexer.End = savedEnd; lexer.Position = frontEnd;
            securityObjectPending = pending; securitySyntaxOnly = syntax;
        }
        budget.Storage(128, mainOrigin);
        var main = new SortedDictionary<long, Entry>();
        try
        {
            lexer.Position = mainOrigin;
            var keyword = lexer.Next();
            if (keyword.Offset != mainOrigin || keyword.Text != "xref") throw LinearizedIndexProfile(mainOrigin);
            var mainTrailer = ReadClassicSection(main, mainOrigin, ref physicalRows, out _, out _, out _, linearizedMain: true);
            ValidateLinearizedMain(front, main, mainTrailer, first.Key, origin, frontEnd, mainOrigin);
            var result = LinearizedTrailer(trailer);
            MergeLinearizedRows(front, main, origin);
            // Leave the cursor at the main trailer's end. The existing caller
            // validates the actual final startxref (which must name the FRONT).
            return result;
        }
        finally
        {
            var storage = checked(128L + 96L * main.Count);
            main.Clear(); budget.ReleaseStorage(storage);
        }
    }

    private async ValueTask<AsyncPhysicalSection> ReadLinearizedBaseAsync(SortedDictionary<long, Entry> front,
        Dictionary trailer, long origin, long mainOrigin, int subsections, long rowsBefore)
    {
        signingLinearizedBase = true;
        var first = LinearizedFront(front, trailer, origin, mainOrigin, subsections);
        var input = asyncLexer!;
        var frontEnd = input.Position; var savedEnd = input.End;
        var pending = securityObjectPending; var syntax = securitySyntaxOnly;
        try
        {
            input.End = Math.Min(origin, 1024); input.Position = 0;
            var objectNumber = await input.NextAsync().ConfigureAwait(false);
            if (objectNumber.Offset != first.Value.Offset || Unsigned(objectNumber) != first.Key
                || Unsigned(await input.NextAsync().ConfigureAwait(false)) != 0
                || (await input.NextAsync().ConfigureAwait(false)).Text != "obj")
                throw budget.Malformed(first.Value.Offset);
            securityObjectPending = false; securitySyntaxOnly = true;
            var marker = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
            if (!TryGet(marker, "Linearized", out var value) || value is not Number n || n.Real != 1)
                throw LinearizedIndexProfile(first.Value.Offset);
            if ((await input.NextAsync().ConfigureAwait(false)).Text != "endobj") throw budget.Malformed(first.Value.Offset);
        }
        finally
        {
            input.End = savedEnd; input.Position = frontEnd;
            securityObjectPending = pending; securitySyntaxOnly = syntax;
        }
        budget.Storage(128, mainOrigin);
        var main = new SortedDictionary<long, Entry>();
        try
        {
            input.Position = mainOrigin;
            var keyword = await input.NextAsync().ConfigureAwait(false);
            if (keyword.Offset != mainOrigin || keyword.Text != "xref") throw LinearizedIndexProfile(mainOrigin);
            var parsed = await ReadClassicAsync(mainOrigin, main, rowsBefore,
                permitPointers: true, linearizedMain: true).ConfigureAwait(false);
            ValidateLinearizedMain(front, main, parsed.Trailer, first.Key, origin, frontEnd, mainOrigin);
            var result = LinearizedTrailer(trailer);
            MergeLinearizedRows(front, main, origin);
            return parsed with { Trailer = result };
        }
        finally
        {
            var storage = checked(128L + 96L * main.Count);
            main.Clear(); budget.ReleaseStorage(storage);
        }
    }
}

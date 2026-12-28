namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal PdfRecoveryCase? RecoveryProbeCase { private get; set; }
    internal RecoveryInterpretation? Recovery { private get; set; }
    private int observedRecoveryRows;

    private long RecoveryXref(PdfLexer.Token operand, long declared)
    {
        if (Recovery is not { } interpretation) return declared;
        if (declared != interpretation.DeclaredXref || operand.Offset != interpretation.OperandOffset
            || operand.Text.Length != interpretation.OperandLength)
            throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnapprovedDamage, operand.Offset);
        return interpretation.Xref;
    }

    private long RecoveryTailValue(long physicalOrigin) => Recovery?.DeclaredXref ?? physicalOrigin;

    private void RecoveryTrailer(Dictionary trailer, long origin, bool stream)
    {
        if (Recovery is null) return;
        if (stream || TryGet(trailer, "Prev", out _) || TryGet(trailer, "XRefStm", out _))
            throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, origin);
        if (Recovery.Frozen)
        {
            var rows = 0;
            foreach (var record in Recovery.Records)
            { budget.Work(1, record.SourceOffset); if (record.Case == PdfRecoveryCase.ClassicInUseOffsetMissingLeadingZero) rows++; }
            if (observedRecoveryRows != rows)
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnapprovedDamage, origin);
        }
    }

    // The row is read at its physical width; the normalized bytes exist only on the parser stack.
    private bool RecoveryRow(Span<byte> bytes, long offset, long number)
    {
        if (RecoveryProbeCase is null && Recovery is null) return false;
        var shape = bytes[9] == 32 && bytes[15] == 32 && bytes[16] == (byte)'n' && bytes[17] == 13 && bytes[18] == 10;
        if (shape)
        {
            for (var i = 0; i < 9; i++) if (bytes[i] is < (byte)'0' or > (byte)'9') shape = false;
            for (var i = 10; i < 15; i++) if (bytes[i] is < (byte)'0' or > (byte)'9') shape = false;
        }
        if (!shape) return false;
        if (RecoveryProbeCase == PdfRecoveryCase.ClassicInUseOffsetMissingLeadingZero) throw new RecoverySeamException(offset);
        if (Recovery is not { Options.Case: PdfRecoveryCase.ClassicInUseOffsetMissingLeadingZero } interpretation) return false;
        long target = 0; var generation = 0;
        for (var i = 0; i < 9; i++) target = target * 10 + bytes[i] - '0';
        for (var i = 10; i < 15; i++) generation = generation * 10 + bytes[i] - '0';
        if (generation > 65535) throw budget.Malformed(offset);
        interpretation.Add(interpretation.Options.Case, offset, 19, number, generation, target, target, budget);
        observedRecoveryRows++;
        bytes[..19].CopyTo(bytes[1..]); bytes[0] = (byte)'0';
        return true;
    }

    // Only the header at the declared startxref target is a recovery seam. A failure
    // in a valid xref stream, graph or content is never converted into a search.
    private (long Number, int Generation, Dictionary Dictionary) ReadXrefStreamHeader(PdfLexer.Token representation)
    {
        try
        {
            var number = Unsigned(representation); var generation = Unsigned(lexer.Next());
            if (number == 0 || generation > 65535) throw budget.Malformed(representation.Offset);
            Expect("obj"); var dictionary = RequireDictionary(ReadValue(0));
            RequireName(dictionary, "Type", "XRef");
            return (number, (int)generation, dictionary);
        }
        catch (PdfException error) when (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes && error.Code == "MalformedInput")
        { throw new RecoverySeamException(representation.Offset); }
    }

    private async ValueTask<(long Number, int Generation, Dictionary Dictionary)> ReadXrefStreamHeaderAsync(PdfLexer.Token representation)
    {
        budget.Storage(512);
        try
        {
            var number = Unsigned(representation); var generation = Unsigned(await asyncLexer!.NextAsync().ConfigureAwait(false));
            if (number == 0 || generation > 65535) throw budget.Malformed(representation.Offset);
            await ExpectAsync("obj").ConfigureAwait(false);
            var dictionary = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false)); RequireName(dictionary, "Type", "XRef");
            return (number, (int)generation, dictionary);
        }
        catch (PdfException error) when (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes && error.Code == "MalformedInput")
        { throw new RecoverySeamException(representation.Offset); }
        finally { budget.ReleaseStorage(512); }
    }

    internal async ValueTask<(long Declared, long Operand, int Length, long Tail)> RecoveryPointer(bool asynchronous)
    {
        if (asynchronous) asyncLexer ??= new PdfAsyncLexer(budget);
        await ReadEditionHeaderCore(asynchronous).ConfigureAwait(false);
        if (HeaderVersion != new PdfVersion(1, 7))
            throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, 5);
        var end = asynchronous ? await asyncLexer!.FindBackwardAsync("%%EOF", budget.Length).ConfigureAwait(false) : lexer.FindBackward("%%EOF", budget.Length);
        var tail = asynchronous ? await asyncLexer!.FindBackwardAsync("startxref", end).ConfigureAwait(false) : lexer.FindBackward("startxref", end);
        if (asynchronous) { asyncLexer!.Position = tail; asyncLexer.End = end; }
        else { lexer.Position = tail; lexer.End = end; }
        var marker = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
        if (marker.Text != "startxref") throw budget.Malformed(marker.Offset);
        var operand = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
        var value = Unsigned(operand);
        var last = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
        if (last.Text.Length != 0) throw budget.Malformed(last.Offset);
        return (value, operand.Offset, operand.Text.Length, tail);
    }

    internal async ValueTask<bool> RecoveryKeyword(long offset, bool asynchronous)
    {
        if (offset < 0 || offset > budget.Length - 4) return false;
        for (var i = 0; i < 4; i++)
            if ((asynchronous ? await asyncLexer!.AtAsync(offset + i).ConfigureAwait(false) : lexer.At(offset + i)) != "xref"[i]) return false;
        var after = asynchronous ? await asyncLexer!.AtAsync(offset + 4).ConfigureAwait(false) : lexer.At(offset + 4);
        return after is 0 or 9 or 10 or 12 or 13 or 32;
    }

    // A single forward lexical walk establishes physical top-level boundaries. It
    // uses the existing value reader so comments, strings and names cannot create anchors.
    internal async ValueTask AnchorRecovery(bool asynchronous, RecoveryScan scan)
    {
        var origin = Recovery!.Xref;
        budget.Storage(512);
        var starts = new SortedDictionary<long, (long Number, int Generation)>(new RecoveryOffsetComparer(budget));
        long held = 512;
        var previousScan = budget.ActiveRecoveryScan;
        budget.ActiveRecoveryScan = scan;
        try
        {
            if (asynchronous) { asyncLexer!.Position = 0; asyncLexer.End = budget.Length; }
            else { lexer.Position = 0; lexer.End = budget.Length; }
            while (true)
            {
                var checkpoint = budget.StorageCheckpoint;
                var token = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                if (token.Text == "xref")
                {
                    if (token.Offset != origin) throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, token.Offset);
                    budget.RestoreStorage(checkpoint); break;
                }
                if (token.Offset >= origin || token.Text.Length == 0) throw budget.Malformed(token.Offset);
                var number = Unsigned(token);
                var generationToken = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                var generation = Unsigned(generationToken);
                if (number == 0 || generation > 65535) throw budget.Malformed(token.Offset);
                if (starts.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", token.Offset);
                if (starts.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", token.Offset);
                var obj = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                if (obj.Text != "obj") throw budget.Malformed(obj.Offset);
                var value = asynchronous ? await ReadValueAsync(0).ConfigureAwait(false) : ReadValue(0);
                var selected = index.TryGetValue(number, out var selectedEntry) && selectedEntry.InUse
                    && selectedEntry.Offset == token.Offset && selectedEntry.Generation == generation;
                InspectRecoverySignatureSyntax(value, !selected, token.Offset, 0);
                var ending = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                if (ending.Text == "stream")
                {
                    if (value is not Dictionary dictionary) throw budget.Malformed(ending.Offset);
                    if (TryGet(dictionary, "Type", out var type) && type is Name name && (Matches(name.Bytes, "ObjStm") || Matches(name.Bytes, "XRef")))
                        throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, token.Offset);
                    if (!TryGet(dictionary, "Length", out var lengthValue) || lengthValue is not Number { Integer: >= 0 } length)
                        throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, ending.Offset);
                    if (asynchronous) await asyncLexer!.LineEndAsync().ConfigureAwait(false); else lexer.LineEnd();
                    var position = asynchronous ? asyncLexer!.Position : lexer.Position;
                    if (length.Integer!.Value > origin - position) throw budget.Malformed(position);
                    if (asynchronous) asyncLexer!.Position = position + length.Integer.Value; else lexer.Position = position + length.Integer.Value;
                    var endStream = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                    if (endStream.Text != "endstream") throw budget.Malformed(endStream.Offset);
                    ending = asynchronous ? await asyncLexer!.NextAsync().ConfigureAwait(false) : lexer.Next();
                }
                if (ending.Text != "endobj") throw budget.Malformed(ending.Offset);
                value = null!;
                budget.RestoreStorage(checkpoint);
                budget.Storage(160, token.Offset); held += 160;
                starts.Add(token.Offset, (number, (int)generation));
            }
            foreach (var pair in index)
            {
                budget.Work(1, origin);
                if (pair.Value.Kind != EntryKind.Free && (!starts.TryGetValue(pair.Value.Offset, out var actual)
                    || actual.Number != pair.Key || actual.Generation != pair.Value.Generation)) throw budget.Malformed(origin);
            }
        }
        finally { starts.Clear(); budget.ActiveRecoveryScan = previousScan; budget.ReleaseStorage(held); }
    }

    private sealed class RecoveryOffsetComparer(ReaderBudget budget) : IComparer<long>
    {
        public int Compare(long left, long right) { budget.Work(1); return left.CompareTo(right); }
    }

    // Inspect parsed syntax only. Inactive definitions have no invented historical
    // reference map; a possible signature that needs such a map is a policy refusal.
    private void InspectRecoverySignatureSyntax(Value value, bool inactive, long offset, int depth)
    {
        budget.Work(1, offset);
        if (depth > budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", offset);
        budget.Storage(128, offset);
        try
        {
        if (value is Dictionary dictionary)
        {
            var hasType = TryGet(dictionary, "Type", out var type) && type is not Null;
            if (hasType && type is Name name && Matches(name.Bytes, "Sig"))
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, offset);
            if (inactive && hasType && type is Reference)
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, offset);
            if (inactive && type is Name catalog && Matches(catalog.Bytes, "Catalog")
                && (TryGet(dictionary, "AcroForm", out var form) && form is not Null || TryGet(dictionary, "Perms", out var perms) && perms is not Null))
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, offset);
            var hasFieldType = TryGet(dictionary, "FT", out var ft) && ft is not Null;
            var signatureField = hasFieldType && ft is Name fieldName && Matches(fieldName.Bytes, "Sig");
            var hasValue = TryGet(dictionary, "V", out var fieldValue) && fieldValue is not Null;
            if (hasValue && (signatureField || inactive && (fieldValue is Reference || ft is Reference
                || !hasFieldType && fieldValue is Dictionary)))
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, offset);
            if (inactive && signatureField && TryGet(dictionary, "Kids", out var kids) && kids is not Null and not Array { Items.Count: 0 })
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, offset);
            foreach (var pair in dictionary.Items)
            { budget.Work(1, offset); InspectRecoverySignatureSyntax(pair.Value, inactive, offset, depth + 1); }
        }
        else if (value is Array array)
            foreach (var item in array.Items)
            { budget.Work(1, offset); InspectRecoverySignatureSyntax(item, inactive, offset, depth + 1); }
        }
        finally { budget.ReleaseStorage(128); }
    }
}

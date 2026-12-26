namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Borrowed bootstrap values live in the binary coordinator, not decoder cursors.
    private sealed class AsyncXrefFilterSetup
    {
        internal Dictionary? Header;
        internal AsyncContentStage Stage;
        internal TiffPrediction? Prediction;
        internal Array? Filters, GeneralParameters;
        internal Array? ObjectParameterFilters, ObjectParameterSlots;
        internal int Natives, PredictionIndex = -1;
        internal bool ParameterChain;
    }
    private AsyncXrefBody? activeXrefBody;

    internal async ValueTask ClearAsyncParsingAsync(Exception? primary = null)
    {
        try
        {
            if (activeObjectBody is { } objectBody)
            {
                activeObjectBody = null;
                try { await objectBody.CloseAsync(true, primary).ConfigureAwait(false); }
                finally { objectBody = null!; }
            }
            if (activeXrefBody is { } body)
            {
                activeXrefBody = null;
                try { await body.CloseAsync(true, primary).ConfigureAwait(false); }
                finally { body = null!; }
            }
        }
        finally
        {
            try { ClearAsyncParsing(); }
            finally { ReturnSyntaxRentals(); }
        }
    }

    private byte ReadAsyncXrefKind(Name name, long origin, bool objectStream = false)
    {
        if (Matches(name.Bytes, "ASCIIHexDecode")) return 0;
        if (Matches(name.Bytes, "ASCII85Decode")) return 2;
        if (Matches(name.Bytes, "FlateDecode")) return 1;
        if (Matches(name.Bytes, "RunLengthDecode")) return 3;
        if (Matches(name.Bytes, "LZWDecode")) return 4;
        if (!objectStream && Matches(name.Bytes, "Crypt")) throw budget.Malformed(origin);
        throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
    }

    private AsyncXrefFilterSetup ReadAsyncXrefSetup(Dictionary dictionary, long origin, bool objectStream = false, bool revisionSection = false)
    {
        if (!objectStream)
        {
            if (revisionSection) AllowedAsyncPrimaryHeader(dictionary, stream: true);
            else Allowed(dictionary, "Type", "Size", "Root", "Info", "ID", "Encrypt", "W", "Length", "Index", "Filter", "DecodeParms");
            if (TryGet(dictionary, "ID", out var identifier)) ValidateRevisionIdentifier(identifier);
            RequireName(dictionary, "Type", "XRef");
            if (!revisionSection)
            {
                _ = RequiredReference(dictionary, "Root");
                if (TryGet(dictionary, "Info", out var info) && info is not Null and not Reference) throw budget.Malformed(origin);
            }
        }
        var setup = new AsyncXrefFilterSetup { Header = dictionary, Stage = AsyncContentStage.Raw };
        if (HasManagedFilters(dictionary, origin))
        {
            setup.Header = ManagedFilterHeader(dictionary, origin);
            setup.Filters = (Array)Required(setup.Header, "Filter");
            setup.Stage = AsyncContentStage.AsciiChain;
            return setup;
        }
        Array? filters = null;
        Name? scalar = null;
        if (TryGet(dictionary, "Filter", out var filter) && filter is not Null)
        {
            if (filter is Array ordered)
            {
                filters = ordered;
                if (ordered.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
                for (var i = 0; i < ordered.Items.Count; i++)
                {
                    budget.Work(1, origin);
                    if (ordered.Items[i] is not Name name) throw budget.Malformed(origin);
                    if (ReadAsyncXrefKind(name, origin, objectStream) == 1) setup.Natives++;
                }
                if (ordered.Items.Count == 1) scalar = (Name)ordered.Items[0];
            }
            else
            {
                scalar = filter as Name ?? throw budget.Malformed(origin);
                if (ReadAsyncXrefKind(scalar, origin, objectStream) == 1) setup.Natives = 1;
            }
        }
        TryGet(dictionary, "DecodeParms", out var parameters);
        Array? slots = null;
        Dictionary? scalarParameters = null;
        if (parameters is not null and not Null)
        {
            if (filters is not null)
            {
                slots = parameters as Array ?? throw budget.Malformed(origin);
                if (slots.Items.Count != filters.Items.Count) throw budget.Malformed(origin);
                for (var i = 0; i < slots.Items.Count; i++)
                {
                    budget.Work(1, origin);
                    if (slots.Items[i] is not Null and not Dictionary) throw budget.Malformed(origin);
                    if (slots.Items[i] is not Dictionary predictionParameters) continue;
                    if (objectStream) continue; // I09 chain parameter semantics follow Extends/Length/framing.
                    var kind = ReadAsyncXrefKind((Name)filters.Items[i], origin, objectStream);
                    if (kind != 1) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                    _ = ReadAsyncTiffPrediction(predictionParameters, origin, allowPng: true);
                }
                if (filters.Items.Count == 1 && !objectStream) scalarParameters = slots.Items[0] as Dictionary;
                if (objectStream) { setup.ObjectParameterFilters = filters; setup.ObjectParameterSlots = slots; }
            }
            else
            {
                scalarParameters = parameters as Dictionary ?? throw budget.Malformed(origin);
                if (scalar is null) throw budget.Unsupported(origin);
                if (ReadAsyncXrefKind(scalar, origin, objectStream) != 1)
                    throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
            }
        }
        if (filters is { Items.Count: >= 2 })
        {
            setup.Stage = AsyncContentStage.AsciiChain; setup.Filters = filters;
            if (slots is not null && setup.Natives >= 2) setup.GeneralParameters = slots;
            else if (slots is not null && setup.Natives == 1)
            {
                for (var i = 0; i < filters.Items.Count; i++)
                {
                    budget.Work(1, origin);
                    if (slots.Items[i] is not Dictionary predictionParameters) continue;
                    setup.ParameterChain = true; setup.PredictionIndex = i;
                    if (!objectStream) setup.Prediction = ReadAsyncTiffPrediction(predictionParameters, origin, allowPng: true);
                }
            }
        }
        else if (scalar is not null)
        {
            setup.Stage = ReadAsyncXrefKind(scalar, origin, objectStream) switch
            { 0 => AsyncContentStage.Hex, 2 => AsyncContentStage.Base85, _ => AsyncContentStage.Flate };
            if (scalarParameters is not null)
                setup.Prediction = ReadAsyncTiffPrediction(scalarParameters, origin, allowPng: true);
        }
        return setup;
    }

    // One admitted coordinator (2048) and completion-policy inventory (128).
    private sealed class AsyncXrefBody(BlankPageParser parser, long expected)
    {
        private BlankPageParser? owner = parser;
        internal AsyncRawVectorLease? Lease;
        private long consumed;
        private bool closed;
        internal async ValueTask<int> ReadByteAsync(bool completion = false)
        {
            var current = owner!; var lease = Lease!;
            AsyncFlate? flate = null; AsyncAsciiHex? hex = null;
            AsyncAscii85? base85 = null; AsyncAsciiChain? chain = null;
            current.budget.Storage(512);
            try
            {
                if (!completion && consumed >= expected) throw current.budget.Malformed(lease.Start);
                int value;
                flate = lease.Flate; hex = lease.Hex; base85 = lease.Base85; chain = lease.Chain;
                if (flate is not null) value = await flate.ReadByteAsync(completion: completion).ConfigureAwait(false);
                else if (hex is not null) value = await hex.ReadByteAsync(completion).ConfigureAwait(false);
                else if (base85 is not null) value = await base85.ReadByteAsync(completion).ConfigureAwait(false);
                else if (chain is not null) value = await chain.ReadByteAsync(completion).ConfigureAwait(false);
                else
                {
                    if (completion) return -1; // Raw C == D was checked before admission.
                    value = await current.asyncLexer!.AtAsync(lease.Start + consumed).ConfigureAwait(false);
                    if (value < 0) throw current.budget.Malformed(lease.Start + consumed);
                    current.budget.Work(1, lease.Start + consumed); current.budget.Check(lease.Start + consumed);
                    if (current.budget.LifetimeContentBytes >= current.budget.Limits.MaxLifetimeContentBytes)
                        throw current.budget.Limit("MaxLifetimeContentBytes", lease.Start + consumed);
                    current.budget.AcceptDecoded(1, lease.Start + consumed);
                    current.budget.LifetimeContentBytes++;
                }
                if (completion)
                {
                    if (value >= 0) throw current.budget.Malformed(lease.Start);
                    return value;
                }
                if (value < 0) throw current.budget.Malformed(lease.Start);
                consumed++; return value;
            }
            finally
            {
                flate = null; hex = null; base85 = null; chain = null; lease = null!;
                current.budget.ReleaseStorage(512); current = null!;
            }
        }
        internal async ValueTask FinishDecodersAsync()
        {
            var lease = Lease!;
            try
            {
                if (lease.Flate is { } flate)
                {
                    lease.Flate = null;
                    try { await flate.CloseAsync(false).ConfigureAwait(false); }
                    finally { flate = null!; }
                }
                if (lease.Chain is { } chain)
                {
                    lease.Chain = null;
                    try { await chain.CloseAsync(false).ConfigureAwait(false); }
                    finally { chain = null!; }
                }
                lease.CompleteDecoder();
            }
            finally { lease = null!; }
        }
        internal async ValueTask CloseAsync(bool abandoning, Exception? primary = null)
        {
            if (closed) return;
            closed = true;
            var current = owner!; owner = null;
            var lease = Lease; Lease = null;
            try { if (lease is not null) await lease.CloseAsync(abandoning, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                lease = null;
                current.budget.ReleaseStorage(128); current.budget.ReleaseStorage(2048); current = null!;
            }
        }
    }

    private async ValueTask<AsyncPhysicalSection> ReadXrefStreamAsync(
        Dictionary dictionary, long objectNumber, int generation, long origin, long tail, SortedDictionary<long, Entry>? physical = null, long rowsBefore = 0, bool permitPointers = false, bool requireDense = true, long? ordinaryTargetBound = null)
    {
        encounteredModernIndex = true; RequireEdition(5, origin);
        budget.Storage(512, origin);
        var coordinatorReserved = false; var policyReserved = false;
        AsyncXrefBody? body = null; AsyncXrefFilterSetup? setup = null;
        Exception? primary = null;
        try
        {
            var sink = physical ?? index;
            budget.Storage(2048, origin); coordinatorReserved = true;
            setup = ReadAsyncXrefSetup(dictionary, origin, revisionSection: permitPointers);
            var size = RequiredInteger(dictionary, "Size");
            if (size <= 0) throw budget.Malformed(origin);
            Array? ranges = null;
            if (TryGet(dictionary, "Index", out var rangeValue) && rangeValue is not Null)
            {
                ranges = rangeValue as Array ?? throw budget.Malformed(origin);
                if (ranges.Items.Count % 2 != 0) throw budget.Malformed(origin);
            }
            long entries = 0, lastEnd = 0, highest = -1;
            var rangeCount = ranges is null ? 1 : ranges.Items.Count / 2;
            for (var range = 0; range < rangeCount; range++)
            {
                budget.Work(1, origin);
                var first = ranges is null ? 0 : RangeInteger(range * 2);
                var count = ranges is null ? size : RangeInteger(range * 2 + 1);
                if (first < lastEnd || first > size || count > size - first) throw budget.Malformed(origin);
                if (count > budget.Limits.MaxIndirectObjects - rowsBefore - entries) throw budget.Limit("MaxIndirectObjects", origin);
                entries += count; lastEnd = first + count;
                if (count > 0) highest = lastEnd - 1;
            }
            if (Required(dictionary, "W") is not Array { Items.Count: 3 } widths) throw budget.Malformed(origin);
            long row = 0;
            for (var i = 0; i < 3; i++)
            {
                budget.Work(1, origin);
                if (widths.Items[i] is not Number { Integer: >= 0 } number) throw budget.Malformed(origin);
                if (number.Integer.Value > budget.Limits.MaxContentBytesPerStream - row)
                    throw budget.Limit("MaxContentBytesPerStream", origin);
                row += number.Integer.Value;
            }
            var typeWidth = ((Number)widths.Items[0]).Integer!.Value;
            var offsetWidth = ((Number)widths.Items[1]).Integer!.Value;
            var generationWidth = ((Number)widths.Items[2]).Integer!.Value;
            if (offsetWidth == 0 || row == 0) throw budget.Unsupported(origin);
            if (entries > budget.Limits.MaxContentBytesPerStream / row) throw budget.Limit("MaxContentBytesPerStream", origin);
            var decoded = entries * row;
            if (decoded > budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes)
                throw budget.Limit("MaxLifetimeContentBytes", origin);
            if (Required(dictionary, "Length") is Reference) throw budget.Unsupported(origin);
            var length = RequiredInteger(dictionary, "Length");
            if (length < 0 || setup.Stage == AsyncContentStage.Raw && length != decoded) throw budget.Malformed(origin);
            budget.Storage(128, origin); policyReserved = true;
            body = new AsyncXrefBody(this, decoded); activeXrefBody = body;
            coordinatorReserved = policyReserved = false; // Transferred to body, including construction failures below.
            try
            {
                body.Lease = await OpenAsyncVectorLease(null, true, true, true, true, true, true, true, true,
                    true, true, true, true, true, true, true, setup, origin, tail).ConfigureAwait(false);
            }
            finally
            {
                setup.Header = null; setup.Filters = null; setup.GeneralParameters = null; setup = null;
            }
            for (var range = 0; range < rangeCount; range++)
            {
                budget.Work(1, origin);
                var first = ranges is null ? 0 : RangeInteger(range * 2);
                var count = ranges is null ? size : RangeInteger(range * 2 + 1);
                for (long at = 0; at < count; at++)
                {
                    budget.Work(1, origin); var number = first + at;
                    var kind = typeWidth == 0 ? 1 : 0;
                    for (long i = 0; i < typeWidth; i++)
                    {
                        var next = await body.ReadByteAsync().ConfigureAwait(false);
                        kind = kind != 0 || next > 2 ? 3 : next;
                    }
                    long target = 0, entryGeneration = 0, member = 0;
                    EntryKind entryKind;
                    if (kind == 2)
                    {
                        if (generationWidth == 0) throw budget.Unsupported(origin);
                        target = await FieldAsync(offsetWidth, long.MaxValue).ConfigureAwait(false);
                        member = await FieldAsync(generationWidth, long.MaxValue).ConfigureAwait(false);
                        if (target == 0 || number == objectNumber) throw budget.Malformed(origin);
                        entryKind = EntryKind.Compressed;
                    }
                    else if (kind == 3)
                    {
                        for (long i = 0; i < offsetWidth; i++) await body.ReadByteAsync().ConfigureAwait(false);
                        for (long i = 0; i < generationWidth; i++) await body.ReadByteAsync().ConfigureAwait(false);
                        if (number == objectNumber) throw budget.Malformed(origin);
                        entryKind = EntryKind.Null;
                    }
                    else
                    {
                        if (kind == 0 && generationWidth == 0) throw budget.Unsupported(origin);
                        target = await FieldAsync(offsetWidth, kind == 0 ? size - 1 : (ordinaryTargetBound ?? tail) - 1).ConfigureAwait(false);
                        entryGeneration = XrefStreamGeneration(number, kind, generationWidth,
                            await FieldAsync(generationWidth, 65535).ConfigureAwait(false));
                        if (kind == 1 && target <= 0) throw budget.Malformed(origin);
                        if (number == objectNumber && (kind != 1 || target != origin || entryGeneration != generation))
                            throw budget.Malformed(origin);
                        entryKind = kind == 1 ? EntryKind.Ordinary : EntryKind.Free;
                    }
                    if (sink.ContainsKey(number)) throw budget.Malformed(origin);
                    budget.Storage(160, origin);
                    sink.Add(number, new(target, (int)entryGeneration, entryKind, member));
                }
            }
            await body.ReadByteAsync(completion: true).ConfigureAwait(false);
            await body.FinishDecodersAsync().ConfigureAwait(false);
            budget.Work(1, origin);
            if (requireDense && (highest == long.MaxValue || size != highest + 1)
                || !sink.TryGetValue(objectNumber, out var self) || self.Kind != EntryKind.Ordinary
                || self.Offset != origin || self.Generation != generation
                || sink.TryGetValue(0, out var zero) && (zero.Kind != EntryKind.Free || zero.Generation != 65535))
                throw budget.Malformed(origin);
            var bodyEnd = await body.Lease!.SealAsync(tail).ConfigureAwait(false);
            body.Lease = null;
            return new(dictionary, highest, entries, bodyEnd, true);

            long RangeInteger(int at)
            {
                if (ranges!.Items[at] is not Number { Integer: >= 0 } number) throw budget.Malformed(origin);
                return number.Integer.Value;
            }
            async ValueTask<long> FieldAsync(long width, long maximum)
            {
                long result = 0;
                for (long i = 0; i < width; i++)
                {
                    var next = await body.ReadByteAsync().ConfigureAwait(false);
                    if (result > maximum / 256 || result == maximum / 256 && next > maximum % 256)
                        throw budget.Malformed(origin);
                    result = result * 256 + next;
                }
                return result;
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (body is not null) await body.CloseAsync(primary is not null, primary).ConfigureAwait(false); }
            finally
            {
                activeXrefBody = null; body = null;
                if (setup is not null) { setup.Header = null; setup.Filters = null; setup.GeneralParameters = null; setup = null; }
                if (policyReserved) budget.ReleaseStorage(128);
                if (coordinatorReserved) budget.ReleaseStorage(2048);
                budget.ReleaseStorage(512);
            }
        }
    }
}

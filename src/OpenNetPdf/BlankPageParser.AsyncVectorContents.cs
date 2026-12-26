namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private enum AsyncContentStage { Raw, Hex, Base85, Flate, AsciiChain }
    private async ValueTask ReadVectorContentsAsync(Value contents)
    {
        budget.Storage(512);
        AsyncRawVectorCursor? cursor = null;
        var stateReserved = false;
        var arrayReserved = false;
        Exception? primary = null;
        try
        {
            contents = await ReadContentsRootAsync(contents).ConfigureAwait(false);
            budget.Work(1);
            if (contents is not Reference and not Array) throw budget.Malformed();
            budget.Storage(2048); stateReserved = true;
            if (contents is Array) { budget.Storage(512); arrayReserved = true; }
            cursor = new AsyncRawVectorCursor(this, contents);
            await ValidateAsyncVectorContents(cursor).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (cursor is not null) await cursor.AbandonAsync(primary).ConfigureAwait(false);
            }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                cursor = null; contents = null!;
                if (arrayReserved) budget.ReleaseStorage(512);
                if (stateReserved) budget.ReleaseStorage(2048);
                budget.ReleaseStorage(512);
            }
        }
    }
    private static void MarkAsyncDecoderCleanupFailed(Exception primary)
    {
        try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
        catch (Exception) { /* Diagnostics cannot replace the primary. */ }
    }

    private AsyncRawVectorLease RentRawVectorLease(long? position = null, long? end = null)
    {
        if (!RecycleAsyncSyntax || asyncLeaseRentals >= MaxRentedVectorLeases)
            return new AsyncRawVectorLease(this, position, end);

        // Keep closed leases unavailable until this parser has dropped all
        // aliases, including callers that still observe IsClosed.
        var lease = AsyncRawVectorLease.Rent(this, position, end);
        TrackSyntaxRental(lease);
        asyncLeaseRentals++;
        return lease;
    }

    private sealed class AsyncRawVectorLease
    {
        private static readonly AsyncRawVectorLease?[] available = new AsyncRawVectorLease?[MaxRentedVectorLeases];
        private BlankPageParser? owner;
        private long savedPosition, savedEnd;
        internal long Start, Length, Consumed, FrameEnd;
        internal long PhysicalPayloadEnd;
        internal PdfSecurityStreamWindow? SecurityWindow;
        internal AsyncAsciiHex? Hex;
        internal AsyncAscii85? Base85;
        internal AsyncFlate? Flate;
        internal AsyncAsciiChain? Chain;
        internal byte[]? ChainKinds;
        internal Dictionary? ReplayHeader;
        internal TextFormDefinition? PreparedForm;
        internal bool PreparedFormReserved;
        internal Reference? HeaderReference;
        internal long HeaderEnd, HeaderOrigin, HeaderBound;
        internal bool IsImage;
        internal long ChainStorage;
        internal bool DemandReserved;
        internal bool FlateReserved;
        internal bool SecondFlateReserved;
        internal bool ThirdFlateReserved;
        internal bool SecondDemandReserved;
        internal bool ThirdDemandReserved;
        internal bool DualDriverReserved;
        internal long RowStorage;
        internal bool DecoderReserved;
        private bool closed;
        internal bool IsClosed => closed;
        internal AsyncRawVectorLease(BlankPageParser owner, long? positionOverride = null, long? endOverride = null)
            => Initialize(owner, positionOverride, endOverride);

        internal static AsyncRawVectorLease Rent(BlankPageParser owner, long? position, long? end)
        {
            for (var i = 0; i < available.Length; i++)
            {
                if (Interlocked.Exchange(ref available[i], null) is not { } lease) continue;
                lease.Initialize(owner, position, end);
                return lease;
            }
            return new AsyncRawVectorLease(owner, position, end);
        }

        private void Initialize(BlankPageParser owner, long? positionOverride, long? endOverride)
        {
            this.owner = owner;
            savedPosition = positionOverride ?? owner.asyncLexer!.Position;
            savedEnd = endOverride ?? owner.asyncLexer!.End;
            closed = IsImage = false;
            Start = Length = Consumed = FrameEnd = PhysicalPayloadEnd = HeaderEnd = HeaderOrigin = HeaderBound = 0;
        }

        internal void Recycle()
        {
            if (!closed || owner is not null || SecurityWindow is not null || Flate is not null
                || Hex is not null || Base85 is not null || Chain is not null || ChainKinds is not null
                || ReplayHeader is not null || PreparedForm is not null || HeaderReference is not null
                || PreparedFormReserved || DecoderReserved || ChainStorage != 0 || RowStorage != 0
                || DemandReserved || SecondDemandReserved || ThirdDemandReserved || DualDriverReserved
                || FlateReserved || SecondFlateReserved || ThirdFlateReserved)
                return;
            for (var i = 0; i < available.Length; i++)
                if (Interlocked.CompareExchange(ref available[i], this, null) is null) break;
        }
        internal async ValueTask<long> SealAsync(long? framingEnd = null)
        {
            var current = owner!;
            var helperReserved = false;
            Exception? primary = null;
            try
            {
                current.budget.Storage(512); helperReserved = true;
                if (Flate is { } decoder)
                {
                    Flate = null;
                    try { await decoder.CloseAsync(false).ConfigureAwait(false); }
                    finally { decoder = null!; }
                }
                if (Chain is { } chain)
                {
                    Chain = null;
                    try { await chain.CloseAsync(false).ConfigureAwait(false); }
                    finally { chain = null!; }
                }
                var input = current.asyncLexer!;
                input.End = framingEnd ?? FrameEnd;
                input.Position = PhysicalPayloadEnd == 0 ? checked(Start + Length) : PhysicalPayloadEnd;
                var value = await input.AtAsync(input.Position).ConfigureAwait(false);
                if (value == 10) input.Position++;
                else if (value == 13)
                {
                    input.Position++;
                    if (await input.AtAsync(input.Position).ConfigureAwait(false) == 10) input.Position++;
                }
                if (input.Position > input.End || input.End - input.Position < 9) throw current.budget.Malformed(input.Position);
                for (var i = 0; i < 9; i++)
                    if (await input.AtAsync(input.Position + i).ConfigureAwait(false) != "endstream"[i]) throw current.budget.Malformed(input.Position);
                await current.ExpectAsync("endstream").ConfigureAwait(false);
                await current.ExpectAsync("endobj").ConfigureAwait(false);
                return input.Position;
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                try { await CloseAsync(primary is not null, primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                finally { if (helperReserved) current.budget.ReleaseStorage(512); current = null!; }
            }
        }
        internal async ValueTask CloseAsync(bool abandoning, Exception? primary = null)
        {
            var current = owner;
            try
            {
                if (Flate is { } decoder)
                {
                    Flate = null;
                    try { await decoder.CloseAsync(abandoning).ConfigureAwait(false); }
                    finally { decoder = null!; }
                }
                if (Chain is { } chain)
                {
                    Chain = null;
                    try { await chain.CloseAsync(abandoning, primary).ConfigureAwait(false); }
                    finally { chain = null!; }
                }
            }
            finally
            {
                ChainKinds = null;
                try { Close(); }
                finally
                {
                    if (ChainStorage != 0) { current!.budget.ReleaseStorage(ChainStorage); ChainStorage = 0; }
                    if (DemandReserved) { DemandReserved = false; current!.budget.ReleaseStorage(4096); }
                    if (SecondDemandReserved) { SecondDemandReserved = false; current!.budget.ReleaseStorage(4096); }
                    if (ThirdDemandReserved) { ThirdDemandReserved = false; current!.budget.ReleaseStorage(4096); }
                    if (DualDriverReserved) { DualDriverReserved = false; current!.budget.ReleaseStorage(2048); }
                    if (RowStorage != 0) { current!.budget.ReleaseStorage(RowStorage); RowStorage = 0; }
                    if (FlateReserved) { FlateReserved = false; current!.budget.ReleaseStorage(65536); }
                    if (SecondFlateReserved) { SecondFlateReserved = false; current!.budget.ReleaseStorage(65536); }
                    if (ThirdFlateReserved) { ThirdFlateReserved = false; current!.budget.ReleaseStorage(65536); }
                    current = null;
                }
            }
        }
        internal void Close()
        {
            if (closed) return;
            closed = true;
            ReplayHeader = null;
            PreparedForm = null;
            HeaderReference = null;
            var current = owner!; owner = null;
            try { CompleteDecoder(); }
            finally
            {
                try
                {
                    current.CloseSecurityStream(SecurityWindow, true); SecurityWindow = null;
                    current.asyncLexer!.End = savedEnd; current.asyncLexer.Position = savedPosition;
                }
                finally
                {
                    if (DecoderReserved) { DecoderReserved = false; current.budget.ReleaseStorage(96); }
                    if (PreparedFormReserved) { PreparedFormReserved = false; current.budget.ReleaseStorage(256); }
                    current.budget.ReleaseStorage(16640);
                }
            }
        }
        internal void CompleteDecoder()
        {
            try { Hex?.Close(); }
            finally
            {
                Hex = null;
                try { Base85?.Close(); }
                finally { Base85 = null; try { Chain?.Close(); } finally { Chain = null; } }
            }
        }
    }

    private async ValueTask<AsyncRawVectorLease> OpenAsyncVectorLease(Reference? reference, bool allowAsciiHex = false, bool allowAscii85 = false, bool allowFlate = false, bool allowPrediction = false, bool allowPng = false, bool allowChain = false, bool allowNativeChain = false, bool allowUpstreamNative = false, bool allowTwoNative = false, bool allowTwoUpstream = false, bool allowThreeNative = false, bool allowThreeUpstream = false, bool allowActualNativeCount = false, bool allowChainPrediction = false, bool allowChainPng = false, AsyncXrefFilterSetup? xrefSetup = null, long xrefOrigin = 0, long xrefTail = 0, long? resolvedBodyLength = null, bool rawFullLength = false, long? objectFirst = null, bool captureReplayHeader = false, bool formContext = false, AsyncRawVectorLease? preparedLease = null, bool imageContext = false, bool opaqueImport = false, bool patternResource = false, bool terminalImagePayload = false, bool imageCodecGlobals = false)
    {
        budget.Storage(512);
        AsyncRawVectorLease? lease = preparedLease;
        var leaseReserved = false;
        var objectSavedPosition = asyncLexer!.Position;
        var objectSavedEnd = asyncLexer.End;
        Exception? primary = null;
        try
        {
            if (preparedLease is null) budget.Work(2);
            var input = asyncLexer!;
            long entryOffset;
            Dictionary dictionary;
            if (preparedLease is not null)
            {
                dictionary = preparedLease.ReplayHeader ?? throw budget.Malformed();
                if (imageContext ? !preparedLease.IsImage : preparedLease.IsImage || !formContext) throw budget.Malformed(preparedLease.HeaderOrigin);
                entryOffset = preparedLease.HeaderOrigin;
                input.End = preparedLease.HeaderBound; input.Position = preparedLease.HeaderEnd;
                if (!imageContext)
                {
                    lease!.PreparedForm = await ReadAsyncFormDefinition(dictionary, entryOffset, commonValidated: true, identity: reference).ConfigureAwait(false);
                    lease.PreparedFormReserved = true;
                }
                input.End = preparedLease.HeaderBound; input.Position = preparedLease.HeaderEnd;
            }
            else if (xrefSetup is null)
            {
                if (reference is null || !TryAsyncEntry(reference.Object, out var entry) || !entry.InUse || entry.Generation != reference.Generation)
                    throw budget.Malformed();
                entryOffset = entry.Offset;
                budget.Storage(16640, entryOffset); leaseReserved = true;
                lease = RentRawVectorLease();
                input.End = AsyncObjectEnd(reference.Object); input.Position = entryOffset;
                if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                    || Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Generation) throw budget.Malformed(entryOffset);
                await ExpectAsync("obj").ConfigureAwait(false);
                dictionary = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
                if (captureReplayHeader) lease.ReplayHeader = dictionary;
                if (formContext)
                {
                    var headerEnd = input.Position;
                    var streamToken = await input.NextAsync().ConfigureAwait(false);
                    input.Position = headerEnd;
                    if (streamToken.Text != "stream") throw budget.Malformed(entryOffset);
                    lease.PreparedForm = await ReadAsyncFormDefinition(dictionary, entryOffset, identity: reference).ConfigureAwait(false);
                    lease.PreparedFormReserved = true;
                    input.End = AsyncObjectEnd(reference.Object); input.Position = headerEnd;
                }
            }
            else
            {
                entryOffset = xrefOrigin;
                budget.Storage(16640, entryOffset); leaseReserved = true;
                if (!rawFullLength) lease = RentRawVectorLease();
                dictionary = xrefSetup.Header!;
            }
            AsyncContentStage stage;
            bool? securityDecrypt=null;
            if (xrefSetup is null || objectFirst is not null)
            {
                dictionary=await ValidateSecurityStreamFilters(dictionary, true,reference is not null&&IsSecurityEmbeddedFile(reference)).ConfigureAwait(false);
                securityDecrypt=SecurityStreamDecrypts(dictionary);
            }
            if (opaqueImport || patternResource)
            {
                // Font programs/maps share ordinary decoding, with Length1 retained only in the copied graph.
                if (opaqueImport) Allowed(dictionary, "Length", "Length1", "Subtype", "Filter", "DecodeParms");
                if (opaqueImport && TryGet(dictionary, "Subtype", out var subtype) &&
                    (await ResolveAsyncResourceValue(subtype).ConfigureAwait(false) is not Name name || !Matches(name.Bytes, "OpenType"))) throw UnsupportedAsyncText();
                var headerPosition = input.Position; var headerEnd = input.End;
                budget.Storage(checked(128 + 96L * dictionary.Items.Count), entryOffset);
                var items = new SortedDictionary<byte[], Value>(dictionary.Comparer);
                foreach (var pair in dictionary.Items)
                {
                    budget.Work(1, entryOffset);
                    if (imageCodecGlobals && IsEmptyUnfilteredImageParameterEntry(dictionary, pair)) continue;
                    if (patternResource ? !Matches(pair.Key, "Length") && !Matches(pair.Key, "Filter") && !Matches(pair.Key, "DecodeParms") : Matches(pair.Key, "Length1") || Matches(pair.Key, "Subtype")) continue;
                    items.Add(pair.Key, await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false));
                }
                dictionary = new Dictionary(items);
                if (terminalImagePayload || imageCodecGlobals)
                {
                    Action<long> reserve = amount => budget.Storage(amount, entryOffset);
                    dictionary = await ResolveImageCodecPayloadHeaderAsync(dictionary, reserve).ConfigureAwait(false);
                    if (terminalImagePayload) dictionary = StripImageCodecTerminal(dictionary, reserve);
                }
                input.End = headerEnd; input.Position = headerPosition;
            }
            TiffPrediction? prediction;
            Array? chainFilters, generalParameters;
            int actualNativeCount, predictionIndex;
            bool parameterChain, twoParameterChain;
            var managedChain = HasManagedFilters(dictionary, entryOffset);
            if (managedChain)
            {
                if (xrefSetup is null)
                    foreach (var pair in dictionary.Items)
                    {
                        budget.Work(1, entryOffset);
                        if (pair.Value is Null || Matches(pair.Key, "Length") || Matches(pair.Key, "Filter")
                            || Matches(pair.Key, "DecodeParms") || formContext && AsyncFormMetadataKey(pair.Key)
                            || imageContext && ImageMetadataKey(pair.Key)) continue;
                        throw UnsupportedContent(entryOffset);
                    }
                dictionary = ManagedFilterHeader(dictionary, entryOffset);
                chainFilters = (Array)Required(dictionary, "Filter");
                TryGet(dictionary, "DecodeParms", out var managedParameters);
                generalParameters = managedParameters as Array;
                stage = AsyncContentStage.AsciiChain;
                prediction = null; actualNativeCount = 0; predictionIndex = -1;
                parameterChain = twoParameterChain = false;
            }
            else if (xrefSetup is null)
                stage = SelectAsyncContentHeader(dictionary, entryOffset, allowAsciiHex, allowAscii85, allowFlate, allowPrediction, allowPng, allowChain, allowNativeChain, allowUpstreamNative, allowTwoNative, allowTwoUpstream, allowThreeNative, allowThreeUpstream, allowActualNativeCount, allowChainPrediction, allowChainPng, out prediction, out chainFilters, out actualNativeCount, out parameterChain, out twoParameterChain, out predictionIndex, out generalParameters, formContext, imageContext);
            else
            {
                stage = xrefSetup.Stage; prediction = xrefSetup.Prediction; chainFilters = xrefSetup.Filters;
                actualNativeCount = xrefSetup.Natives; parameterChain = xrefSetup.ParameterChain;
                twoParameterChain = false; predictionIndex = xrefSetup.PredictionIndex;
                generalParameters = xrefSetup.GeneralParameters;
            }
            var length = resolvedBodyLength ?? 0;
            if (resolvedBodyLength is null)
            {
            var lengthValue = Required(dictionary, "Length");
            if (lengthValue is Reference lengthReference)
            {
                if (xrefSetup is not null) throw budget.Unsupported(entryOffset);
                lengthValue = await ResolveAsync(lengthReference, 1, lengthValue: true).ConfigureAwait(false);
            }
            if (lengthValue is not Number { Integer: not null } number || number.Integer < 0) throw budget.Malformed(entryOffset);
            length = number.Integer.Value;
            }
            await ExpectAsync("stream").ConfigureAwait(false);
            var start = input.Position;
            var first = await input.AtAsync(start).ConfigureAwait(false);
            if (first == 10) start++;
            else if (first == 13 && await input.AtAsync(start + 1).ConfigureAwait(false) == 10) start += 2;
            else throw budget.Malformed(start);
            var bodyBound = xrefSetup is null ? AsyncObjectEnd(reference!.Object) : xrefTail;
            if (start > bodyBound || length > bodyBound - start) throw budget.Malformed(start);
            lease ??= RentRawVectorLease(objectSavedPosition, objectSavedEnd);
            lease.PhysicalPayloadEnd = checked(start + length);
            if (xrefSetup is null || objectFirst is not null)
            {
                lease.SecurityWindow = await OpenSecurityStreamAsync(start, length,securityDecrypt).ConfigureAwait(false);
                if (lease.SecurityWindow is not null) length = lease.SecurityWindow.Length;
            }
            if (stage == AsyncContentStage.Raw && xrefSetup is null)
            {
                if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", entryOffset);
                if (length > budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes)
                    throw budget.Limit("MaxLifetimeContentBytes", entryOffset);
                budget.AcceptDecoded(length, entryOffset); budget.LifetimeContentBytes += length;
            }
            if (xrefSetup?.ObjectParameterSlots is { } objectSlots)
            {
                var objectFilters = xrefSetup.ObjectParameterFilters!;
                for (var slot = 0; slot < objectSlots.Items.Count; slot++)
                {
                    budget.Work(1, start);
                    if (objectSlots.Items[slot] is not Dictionary parameters) continue;
                    if (ReadAsyncXrefKind((Name)objectFilters.Items[slot], start, objectStream: true) != 1)
                        throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: start);
                    var rowPrediction = ReadAsyncTiffPrediction(parameters, start, allowPng: true);
                    if (objectFilters.Items.Count == 1 || actualNativeCount == 1) prediction = rowPrediction;
                }
                objectFilters = null!; objectSlots = null!;
            }
            if (rawFullLength && stage == AsyncContentStage.Raw)
            {
                if (objectFirst is { } firstDecoded && firstDecoded > length) throw budget.Malformed(start);
                if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", start);
                if (length > budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes)
                    throw budget.Limit("MaxLifetimeContentBytes", start);
                budget.AcceptDecoded(length, start);
                budget.LifetimeContentBytes += length;
            }
            lease ??= RentRawVectorLease(objectSavedPosition, objectSavedEnd);
            lease.Start = start; lease.Length = length; lease.FrameEnd = bodyBound;
            input.Position = start; input.End = start + length;
            if (stage == AsyncContentStage.Flate)
            {
                if (length < 2) throw budget.Malformed(start);
                var cmf = await input.AtAsync(start).ConfigureAwait(false);
                var flags = await input.AtAsync(start + 1).ConfigureAwait(false);
                budget.Work(2, start);
                if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0) throw budget.Malformed(start);
                if ((flags & 32) != 0) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: start);
                AsyncFlate.CheckHost(budget, start);
                budget.Storage(65536, start); lease.FlateReserved = true;
                if (prediction is { } setup)
                {
                    var rowStorage = 64L + setup.RowBytes * 2L;
                    budget.Check(start); budget.Storage(rowStorage, start); lease.RowStorage = rowStorage;
                }
                lease.Flate = AsyncFlate.Rent(budget, input, start, length, prediction);
            }
            else if (stage == AsyncContentStage.AsciiChain)
            {
                var count = chainFilters!.Items.Count;
                if (managedChain)
                {
                    // Descriptors/edges belong to this lease; decoder tables,
                    // rows and all native overlap belong to the flat driver.
                    var descriptorStorage = checked(64L + 65L * count + AsyncAsciiChain.Storage(count));
                    budget.Storage(descriptorStorage, start); lease.ChainStorage = descriptorStorage;
                    lease.ChainKinds = new byte[count];
                    var configurations = new TiffPrediction?[count];
                    FillChainSetup(chainFilters, generalParameters, start, lease.ChainKinds, configurations,
                        out var managedNatives, out _);
                    lease.Chain = new AsyncAsciiChain(budget, input, start, length, lease.ChainKinds,
                        actualNativeCount: managedNatives, managedPredictions: configurations);
                    configurations = null!;
                    chainFilters = null; generalParameters = null;
                }
                else
                {
                var kindsStorage = 32L + count;
                var general = actualNativeCount >= 4;
                var generalPrediction = generalParameters is not null;
                if (generalPrediction)
                    kindsStorage = GeneralPredictionStorage(chainFilters, generalParameters!, actualNativeCount, start);
                else if (general)
                {
                    var inventoryStorage = GeneralNativeDriver.InventoryStorage(count, actualNativeCount, budget, start);
                    kindsStorage = checked(kindsStorage + AsyncAsciiChain.Storage(count) + inventoryStorage);
                    budget.Check(start);
                }
                budget.Storage(kindsStorage, start); lease.ChainStorage = kindsStorage;
                if (general || generalPrediction) budget.Work(count, start);
                lease.ChainKinds = new byte[count];
                var nativeIndex = -1;
                var twoNative = false;
                var threeNative = false;
                for (var i = 0; i < count; i++)
                {
                    budget.Work(1, start);
                    lease.ChainKinds[i] = ReadAsyncAsciiChainKind((Name)chainFilters.Items[i], start, allowUpstreamNative || allowNativeChain && i == 0);
                    if (lease.ChainKinds[i] == 1)
                    {
                        if (general || generalPrediction) continue;
                        if (nativeIndex >= 0)
                        {
                            if (twoNative)
                            {
                                if (threeNative || (nativeIndex == 0 ? !allowThreeNative : !allowThreeUpstream))
                                    throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: start);
                                threeNative = true;
                            }
                            else
                            {
                                if (nativeIndex == 0 ? !allowTwoNative : !allowTwoUpstream)
                                    throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: start);
                                twoNative = true;
                            }
                        }
                        else nativeIndex = i;
                    }
                }
                if (generalPrediction)
                    lease.Chain = new AsyncAsciiChain(budget, input, start, length, lease.ChainKinds,
                        actualNativeCount: actualNativeCount, setupOwner: this, parameterSlots: generalParameters);
                else if (general)
                    lease.Chain = new AsyncAsciiChain(budget, input, start, length, lease.ChainKinds, actualNativeCount: actualNativeCount);
                else
                {
                    var chainStorage = AsyncAsciiChain.Storage(count);
                    budget.Check(start); budget.Storage(chainStorage, start); lease.ChainStorage += chainStorage;
                    if (nativeIndex >= 0)
                    {
                        if (nativeIndex == 0)
                        {
                            if (length < 2) throw budget.Malformed(start);
                            var cmf = await input.AtAsync(start).ConfigureAwait(false);
                            var flags = await input.AtAsync(start + 1).ConfigureAwait(false);
                            budget.Work(2, start);
                            if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0) throw budget.Malformed(start);
                            if ((flags & 32) != 0) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: start);
                            AsyncFlate.CheckHost(budget, start);
                        }
                        budget.Storage(65536, start); lease.FlateReserved = true;
                        if (parameterChain)
                        {
                            var parameterMapStorage = twoParameterChain ? 88L : 80L;
                            budget.Storage(parameterMapStorage, start); lease.ChainStorage += parameterMapStorage;
                            budget.Storage(2048, start); lease.DualDriverReserved = true;
                            if (prediction is { } rowSetup)
                            {
                                var rowStorage = 64L + 2L * rowSetup.RowBytes;
                                budget.Storage(rowStorage, start); lease.RowStorage = rowStorage;
                            }
                        }
                        if (twoNative)
                        {
                            budget.Storage(65536, start); lease.SecondFlateReserved = true;
                            if (threeNative) { budget.Storage(65536, start); lease.ThirdFlateReserved = true; }
                            if (!twoParameterChain)
                            {
                                var mapStorage = threeNative ? 64L : nativeIndex == 0 ? 48L : 56L;
                                budget.Storage(mapStorage, start); lease.ChainStorage += mapStorage;
                            }
                        }
                        if (nativeIndex > 0 || twoNative) { budget.Storage(4096, start); lease.DemandReserved = true; }
                        if (twoNative && nativeIndex > 0 || threeNative)
                        {
                            budget.Storage(4096, start); lease.SecondDemandReserved = true;
                            if (threeNative && nativeIndex > 0) { budget.Storage(4096, start); lease.ThirdDemandReserved = true; }
                            budget.Storage(2048, start); lease.DualDriverReserved = true;
                        }
                    }
                    lease.Chain = new AsyncAsciiChain(budget, input, start, length, lease.ChainKinds, twoNative, twoNative && nativeIndex > 0 && !threeNative, threeNative && nativeIndex == 0, threeNative && nativeIndex > 0, parameterChain: parameterChain, prediction: prediction, predictionIndex: predictionIndex, twoParameterChain: twoParameterChain);
                }
                chainFilters = null;
                generalParameters = null;
                }
            }
            else if (stage != AsyncContentStage.Raw)
            {
                budget.Storage(96, start); lease.DecoderReserved = true;
                if (stage == AsyncContentStage.Hex) lease.Hex = new AsyncAsciiHex(budget, input, start, length);
                else lease.Base85 = new AsyncAscii85(budget, input, start, length);
            }
            var result = lease; lease = null; leaseReserved = false;
            return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (lease is not null)
                {
                    try { await lease.CloseAsync(true, primary).ConfigureAwait(false); }
                    finally { leaseReserved = false; }
                }
            }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                if (leaseReserved)
                {
                    if (rawFullLength)
                    {
                        asyncLexer!.End = objectSavedEnd; asyncLexer.Position = objectSavedPosition;
                    }
                    budget.ReleaseStorage(16640);
                }
                reference = null!; lease = null; budget.ReleaseStorage(512);
            }
        }
    }

    private AsyncContentStage SelectAsyncContentHeader(Dictionary dictionary, long origin, bool allowAsciiHex, bool allowAscii85, bool allowFlate, bool allowPrediction, bool allowPng, bool allowChain, bool allowNativeChain, bool allowUpstreamNative, bool allowTwoNative, bool allowTwoUpstream, bool allowThreeNative, bool allowThreeUpstream, bool allowActualNativeCount, bool allowChainPrediction, bool allowChainPng, out TiffPrediction? prediction, out Array? chainFilters, out int actualNativeCount, out bool parameterChain, out bool twoParameterChain, out int predictionIndex, out Array? generalParameters, bool formContext = false, bool imageContext = false)
    {
        prediction = null;
        chainFilters = null;
        actualNativeCount = 0;
        parameterChain = false;
        twoParameterChain = false;
        predictionIndex = -1;
        generalParameters = null;
        var stage = AsyncContentStage.Raw;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if (pair.Value is Null || Matches(pair.Key, "Length")) continue;
            if (formContext && AsyncFormMetadataKey(pair.Key)) continue;
            if (imageContext && ImageMetadataKey(pair.Key)) continue;
            if (Matches(pair.Key, "Filter"))
            {
                if (pair.Value is Array filters)
                {
                    budget.Work(1, origin);
                    if (filters.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
                    foreach (var item in filters.Items) { budget.Work(1, origin); if (item is not Name) throw budget.Malformed(origin); }
                    if (filters.Items.Count == 0) { stage = AsyncContentStage.Raw; continue; }
                    if (allowChain && filters.Items.Count >= 2)
                    {
                        var natives = 0;
                        var firstNative = -1;
                        for (var i = 0; i < filters.Items.Count; i++)
                        {
                            budget.Work(1, origin);
                            if (ReadAsyncAsciiChainKind((Name)filters.Items[i], origin, allowUpstreamNative || allowNativeChain && i == 0) == 1)
                            {
                                if (natives == 0) firstNative = i;
                                natives++;
                                if (natives > 2)
                                {
                                    if (!(allowActualNativeCount && natives >= 4)
                                        && (natives != 3 || (firstNative == 0 ? !allowThreeNative : !allowThreeUpstream)))
                                        throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                                }
                                else if (natives > 1 && (firstNative == 0 ? !allowTwoNative : !allowTwoUpstream))
                                    throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                            }
                        }
                        actualNativeCount = natives; chainFilters = filters; stage = AsyncContentStage.AsciiChain; continue;
                    }
                    if (allowAsciiHex && filters.Items.Count == 1 && Matches(((Name)filters.Items[0]).Bytes, "ASCIIHexDecode"))
                    { stage = AsyncContentStage.Hex; continue; }
                    if (allowAscii85 && filters.Items.Count == 1 && Matches(((Name)filters.Items[0]).Bytes, "ASCII85Decode"))
                    { stage = AsyncContentStage.Base85; continue; }
                    if (allowFlate && filters.Items.Count == 1 && Matches(((Name)filters.Items[0]).Bytes, "FlateDecode"))
                    { stage = AsyncContentStage.Flate; continue; }
                }
                else if (pair.Value is not Name) throw budget.Malformed(origin);
                else if (allowAsciiHex && Matches(((Name)pair.Value).Bytes, "ASCIIHexDecode")) { stage = AsyncContentStage.Hex; continue; }
                else if (allowAscii85 && Matches(((Name)pair.Value).Bytes, "ASCII85Decode")) { stage = AsyncContentStage.Base85; continue; }
                else if (allowFlate && Matches(((Name)pair.Value).Bytes, "FlateDecode")) { stage = AsyncContentStage.Flate; continue; }
                throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
            }
            if (Matches(pair.Key, "DecodeParms"))
            {
                if (imageContext && HasEmptyUnfilteredImageParameters(dictionary, pair.Value)) continue;
                if (pair.Value is not Dictionary and not Array) throw budget.Malformed(origin);
                if (pair.Value is Array parameterArray)
                    foreach (var item in parameterArray.Items)
                    { budget.Work(1, origin); if (item is not Null and not Dictionary) throw budget.Malformed(origin); }
                if (!allowAsciiHex && !allowAscii85 && !allowFlate) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                var profile = ProbeAsyncAsciiHexProfile(dictionary, origin, allowAscii85, allowFlate);
                Array? predictedFilters = null;
                var nativeSlot = -1;
                var predictedChain = profile == 0 && allowChainPrediction
                    && ProbeAsyncTiffChain(dictionary, origin, out predictedFilters, out nativeSlot);
                if (!predictedChain && profile == 0 && allowChainPrediction)
                {
                    predictedChain = ProbeAsyncTwoFlatePrediction(dictionary, origin, out predictedFilters, out nativeSlot);
                    twoParameterChain = predictedChain;
                }
                if (predictedChain)
                {
                    if (pair.Value is not Array aligned || aligned.Items.Count != predictedFilters!.Items.Count)
                        throw budget.Malformed(origin);
                    Dictionary? parameters = null;
                    var completeProfile = true;
                    for (var i = 0; i < aligned.Items.Count; i++)
                    {
                        budget.Work(1, origin);
                        if (i == nativeSlot)
                        {
                            parameters = aligned.Items[i] as Dictionary;
                            if (parameters is null) completeProfile = false;
                        }
                        else if (aligned.Items[i] is not Null)
                            completeProfile = false;
                    }
                    if (completeProfile)
                    {
                        prediction = ReadAsyncTiffPrediction(parameters!, origin, allowPng: twoParameterChain || allowChainPng);
                        parameterChain = true;
                        predictionIndex = nativeSlot;
                        continue;
                    }
                    twoParameterChain = false;
                }
                if (profile == 0 && allowChainPrediction && ProbeAsyncGeneralPrediction(dictionary, origin, out var generalFilters))
                {
                    if (pair.Value is not Array aligned || aligned.Items.Count != generalFilters!.Items.Count)
                        throw budget.Malformed(origin);
                    for (var i = 0; i < aligned.Items.Count; i++)
                    {
                        budget.Work(1, origin);
                        var kind = ReadAsyncAsciiChainKind((Name)generalFilters.Items[i], origin, true);
                        if (kind != 1 && aligned.Items[i] is not Null)
                            throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                        if (kind == 1 && aligned.Items[i] is Dictionary parameters)
                            _ = ReadAsyncTiffPrediction(parameters, origin, allowPng: true);
                    }
                    generalParameters = aligned;
                    continue;
                }
                if (profile == 0 && allowChain && ProbeAsyncAlignedNullChain(dictionary, origin, out var plainFilters))
                {
                    if (pair.Value is not Array aligned || aligned.Items.Count != plainFilters!.Items.Count)
                        throw budget.Malformed(origin);
                    for (var i = 0; i < aligned.Items.Count; i++)
                    {
                        budget.Work(1, origin);
                        if (aligned.Items[i] is not Null)
                            throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                    }
                    continue;
                }
                if (allowPrediction && profile is 5 or 6)
                {
                    Dictionary parameters;
                    if (profile == 5)
                    {
                        if (pair.Value is Dictionary directParameters) parameters = directParameters;
                        else if (pair.Value is Array { Items.Count: 1 } directNameParameterArray)
                        {
                            budget.Work(1, origin);
                            parameters = directNameParameterArray.Items[0] as Dictionary
                                ?? throw budget.Malformed(origin);
                            if (parameters.Items.Count != 1
                                || !TryGet(parameters, "Predictor", out var rawDirectNamePredictor)
                                || rawDirectNamePredictor is not Number { Integer: 1 })
                                throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                        }
                        else throw budget.Malformed(origin);
                    }
                    else
                    {
                        if (pair.Value is not Array aligned || aligned.Items.Count != 1) throw budget.Malformed(origin);
                        budget.Work(1, origin);
                        if (aligned.Items[0] is Null) { prediction = null; continue; }
                        parameters = aligned.Items[0] as Dictionary ?? throw budget.Malformed(origin);
                    }
                    prediction = ReadAsyncTiffPrediction(parameters, origin, allowPng);
                    continue;
                }
                if (profile == 0 && ProbeAsyncEmptyFilter(dictionary, origin))
                {
                    if (pair.Value is not Array { Items.Count: 0 }) throw budget.Malformed(origin);
                    continue;
                }
                if (profile is 0 or 5 or 6) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                if (profile is 1 or 3)
                {
                    if (pair.Value is not Dictionary) throw budget.Malformed(origin);
                    throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                }
                if (pair.Value is not Array slots || slots.Items.Count != 1) throw budget.Malformed(origin);
                budget.Work(1, origin);
                if (slots.Items[0] is not Null) throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                continue;
            }
            throw UnsupportedContent(origin);
        }
        return stage;
    }
    private bool ProbeAsyncEmptyFilter(Dictionary dictionary, long origin)
    {
        budget.Work(1, origin);
        if (dictionary.AsyncFilterKey is not { } key) return false;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return false;
        budget.Work(1, origin);
        return value is Array { Items.Count: 0 };
    }
    private bool ProbeAsyncAlignedNullChain(Dictionary dictionary, long origin, out Array? filters)
    {
        filters = null;
        budget.Work(1, origin);
        if (dictionary.AsyncFilterKey is not { } key) return false;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return false;
        budget.Work(1, origin);
        if (value is not Array array || array.Items.Count < 2 || array.Items.Count > budget.Limits.MaxFilterChainLength)
            return false;
        var natives = 0;
        for (var i = 0; i < array.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (array.Items[i] is not Name name) return false;
            if (Matches(name.Bytes, "ASCIIHexDecode")) continue;
            if (Matches(name.Bytes, "ASCII85Decode")) continue;
            if (!Matches(name.Bytes, "FlateDecode") || ++natives > 1) return false;
        }
        filters = array; return true;
    }
    private byte ReadAsyncAsciiChainKind(Name name, long origin, bool allowFlateFirst = false)
    {
        if (Matches(name.Bytes, "ASCIIHexDecode")) return 0;
        if (Matches(name.Bytes, "ASCII85Decode")) return 2;
        if (allowFlateFirst && Matches(name.Bytes, "FlateDecode")) return 1;
        throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
    }
    private TiffPrediction? ReadAsyncTiffPrediction(Dictionary parameters, long origin, bool allowPng)
    {
        long predictor = 1, colors = 1, bits = 8, columns = 1;
        var hasPredictionKeys = false;
        foreach (var pair in parameters.Items)
        {
            budget.Work(1, origin);
            if (pair.Value is Null) continue;
            if (Matches(pair.Key, "Predictor")) predictor = Positive(pair.Value);
            else if (Matches(pair.Key, "Colors")) { colors = Positive(pair.Value); hasPredictionKeys = true; }
            else if (Matches(pair.Key, "BitsPerComponent")) { bits = Positive(pair.Value); hasPredictionKeys = true; }
            else if (Matches(pair.Key, "Columns")) { columns = Positive(pair.Value); hasPredictionKeys = true; }
            else throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
        }
        if (predictor == 1 && hasPredictionKeys || predictor is not (1 or 2) && !(allowPng && predictor is >= 10 and <= 15))
            throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
        if (predictor == 1) return null;
        if (bits is not (1 or 2 or 4 or 8 or 16)) throw budget.Malformed(origin);
        if (bits == 16) { encounteredPredictor16 = true; RequireEdition(5, origin); }
        var maxBits = (long)budget.Limits.MaxPredictorRowBytes * 8;
        if (colors > maxBits / bits || columns > maxBits / bits / colors) throw budget.Limit("MaxPredictorRowBytes", origin);
        var samples = checked(colors * columns); var rowBits = checked(samples * bits);
        var pixelBits = checked(colors * bits);
        return new((int)bits, colors, samples, (int)(rowBits / 8 + (rowBits % 8 == 0 ? 0 : 1)),
            (int)predictor, (int)(pixelBits / 8 + (pixelBits % 8 == 0 ? 0 : 1)));
        long Positive(Value item)
        {
            if (item is not Number { Integer: > 0 } number) throw budget.Malformed(origin);
            return number.Integer.Value;
        }
    }

    // Information-only probe: do not surface later Filter/Foo errors before DecodeParms.
    private int ProbeAsyncAsciiHexProfile(Dictionary dictionary, long origin, bool allowAscii85, bool allowFlate)
    {
        budget.Work(1, origin);
        if (dictionary.AsyncFilterKey is not { } key) return 0;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return 0;
        budget.Work(1, origin);
        if (value is Name name)
        {
            if (Matches(name.Bytes, "ASCIIHexDecode")) return 1;
            if (allowAscii85 && Matches(name.Bytes, "ASCII85Decode")) return 3;
            return allowFlate && Matches(name.Bytes, "FlateDecode") ? 5 : 0;
        }
        if (value is Array array && array.Items.Count == 1)
        {
            budget.Work(1, origin);
            if (array.Items[0] is not Name item) return 0;
            if (Matches(item.Bytes, "ASCIIHexDecode")) return 2;
            if (allowAscii85 && Matches(item.Bytes, "ASCII85Decode")) return 4;
            return allowFlate && Matches(item.Bytes, "FlateDecode") ? 6 : 0;
        }
        return 0;
    }

    private sealed class AsyncRawVectorCursor
    {
        private BlankPageParser? owner;
        private Value? contents;
        private int member;
        private AsyncRawVectorLease? lease;
        private int peeked = -2;
        private long peekedOffset;
        internal long LastOffset { get; private set; }
        private readonly bool single;
        private bool decoded;
        internal bool HasSourceOffsets => single && !decoded && lease?.SecurityWindow is null;
        internal AsyncRawVectorCursor(BlankPageParser owner, Value contents)
        { this.owner = owner; this.contents = contents; single = contents is Reference; }
        internal async ValueTask AbandonAsync(Exception? primary = null)
        {
            try { if (lease is not null) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
            finally { lease = null; contents = null; owner = null; peeked = -2; }
        }

        internal ValueTask<int> PeekAsync()
        {
            if (peeked != -2) return ValueTask.FromResult(peeked);
            owner!.budget.Storage(512);
            return FillPeekAsync();
        }
        private async ValueTask<int> FillPeekAsync()
        {
            var current = owner!;
            try { peeked = await ReadAsync().ConfigureAwait(false); peekedOffset = LastOffset; return peeked; }
            finally { current.budget.ReleaseStorage(512); current = null!; }
        }
        internal ValueTask<int> TakeAsync()
        {
            if (peeked == -2) return ReadAsync();
            var value = peeked; peeked = -2; LastOffset = peekedOffset;
            return ValueTask.FromResult(value);
        }
        private async ValueTask<int> ReadAsync()
        {
            var current = owner!;
            current.budget.Storage(512);
            try
            {
                while (true)
                {
                    if (lease is null)
                    {
                        Reference reference;
                        current.budget.Work(1);
                        if (contents is Array array)
                        {
                            if (member == array.Items.Count) return -1;
                            reference = array.Items[member++] as Reference ?? throw current.budget.Malformed();
                        }
                        else
                        {
                            if (member != 0) return -1;
                            member++; reference = (Reference)contents!;
                        }
                        // Each selected member is one stream; the outer array controls offsets, not filter eligibility.
                        lease = await current.OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true, allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true, allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true, allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true).ConfigureAwait(false);
                        decoded = lease.Hex is not null || lease.Base85 is not null || lease.Flate is not null || lease.Chain is not null;
                    }
                    if (lease.Chain is { } chain)
                    {
                        LastOffset = lease.Start;
                        int output;
                        try { output = await chain.ReadByteAsync().ConfigureAwait(false); }
                        finally { chain = null!; }
                        if (output >= 0) return output;
                        lease.CompleteDecoder();
                        try { await lease.SealAsync().ConfigureAwait(false); }
                        finally { lease = null; }
                        continue;
                    }
                    if (lease.Flate is { } flate)
                    {
                        LastOffset = lease.Start;
                        int output;
                        try { output = await flate.ReadByteAsync().ConfigureAwait(false); }
                        finally { flate = null!; }
                        if (output >= 0) return output;
                        try { await lease.SealAsync().ConfigureAwait(false); }
                        finally { lease = null; }
                        continue;
                    }
                    if (lease.Hex is { } hex)
                    {
                        LastOffset = lease.Start;
                        int output;
                        try { output = await hex.ReadByteAsync().ConfigureAwait(false); }
                        finally { hex = null!; }
                        if (output >= 0) return output;
                        lease.CompleteDecoder();
                        try { await lease.SealAsync().ConfigureAwait(false); }
                        finally { lease = null; }
                        continue;
                    }
                    if (lease.Base85 is { } base85)
                    {
                        LastOffset = lease.Start;
                        int output;
                        try { output = await base85.ReadByteAsync().ConfigureAwait(false); }
                        finally { base85 = null!; }
                        if (output >= 0) return output;
                        lease.CompleteDecoder();
                        try { await lease.SealAsync().ConfigureAwait(false); }
                        finally { lease = null; }
                        continue;
                    }
                    current.budget.Work(1, lease.Start);
                    if (lease.Consumed == lease.Length)
                    {
                        try { await lease.SealAsync().ConfigureAwait(false); }
                        finally { lease = null; }
                        continue;
                    }
                    var readOffset = lease.Start + lease.Consumed;
                    var value = await current.asyncLexer!.AtAsync(readOffset).ConfigureAwait(false);
                    LastOffset = lease.SecurityWindow is null ? readOffset : lease.Start;
                    lease.Consumed++;
                    return value;
                }
            }
            finally { current.budget.ReleaseStorage(512); current = null!; }
        }
    }

    private sealed class AsyncVectorTokenChunk(char[] characters)
    {
        internal readonly char[] Characters = characters;
        internal int Count;
        internal AsyncVectorTokenChunk? Next;
    }
    private AsyncVectorTokenChunk NewAsyncVectorChunk(int capacity, long offset)
    { budget.Check(offset); budget.Storage(64L + capacity * 2L, offset); return new(new char[capacity]); }

    private async ValueTask<PdfLexer.Token> NextAsyncVectorToken(AsyncRawVectorCursor cursor)
    {
        budget.Storage(512);
        AsyncVectorTokenChunk? firstChunk = null, current = null;
        try
        {
            while (true)
            {
                var next = await cursor.PeekAsync().ConfigureAwait(false);
                if (next < 0) return new("", cursor.LastOffset);
                if (AsyncContentWhite(next)) { await cursor.TakeAsync().ConfigureAwait(false); continue; }
                if (next != '%') break;
                while ((next = await cursor.PeekAsync().ConfigureAwait(false)) >= 0 && next is not (10 or 13))
                    await cursor.TakeAsync().ConfigureAwait(false);
            }
            var first = (char)await cursor.TakeAsync().ConfigureAwait(false);
            var offset = cursor.LastOffset;
            budget.Work(1, offset); budget.Storage(64, offset);
            if (first is '[' or ']' or '(' or ')') return new(first.ToString(), offset);
            if (first is '<' or '>')
            {
                if (await cursor.PeekAsync().ConfigureAwait(false) == first)
                { await cursor.TakeAsync().ConfigureAwait(false); return new(new string(first, 2), offset); }
                return new(first.ToString(), offset);
            }
            firstChunk = NewAsyncVectorChunk(Math.Min(32, budget.Limits.MaxTokenBytes), offset);
            current = firstChunk; budget.Work(1, offset); current.Characters[current.Count++] = first;
            var length = 1;
            while (true)
            {
                var next = await cursor.PeekAsync().ConfigureAwait(false);
                if (next < 0 || AsyncContentWhite(next) || AsyncContentDelimiter(next)) break;
                if (length >= budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", offset);
                if (current.Count == current.Characters.Length)
                { current.Next = NewAsyncVectorChunk(Math.Min(1024, budget.Limits.MaxTokenBytes - length), offset); current = current.Next; }
                var character = (char)await cursor.TakeAsync().ConfigureAwait(false);
                budget.Work(1, offset); current.Characters[current.Count++] = character; length++;
            }
            budget.Check(offset); budget.Storage(24L + length * 2L, offset);
            var text = string.Create(length, (Chunk: firstChunk, Budget: budget, Offset: offset), static (destination, state) =>
            {
                var written = 0;
                for (var part = state.Chunk; part is not null; part = part.Next)
                {
                    state.Budget.Work(part.Count, state.Offset);
                    part.Characters.AsSpan(0, part.Count).CopyTo(destination.Slice(written, part.Count));
                    written += part.Count; state.Budget.Check(state.Offset);
                }
            });
            return new(text, offset);
        }
        finally { cursor = null!; firstChunk = current = null; budget.ReleaseStorage(512); }
    }
    private static bool AsyncContentWhite(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool AsyncContentDelimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
}

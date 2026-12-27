namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfAsyncLexer? asyncLexer;
    private ByteComparer? syntaxComparer;
    private const int CompactDictionaryLimit = 16;
    internal void ClearAsyncParsing()
    {
        try
        {
            try
            {
                ClearSecurityPlainValues();
                ResetSourceOptionalContent();
                ClearImportCopy();
            }
            finally
            {
                try { ClearAsyncTextState(); }
                finally
                {
                    try { ClearUnicodeFontMetadata(); }
                    finally { ClearUnicodeTextMaps(); }
                }
            }
            ClearAsyncRevisionState();
            ClearRevisionEditingState();
            index?.Clear(); resolving.Clear(); resolved.Clear();
        }
        finally { asyncLexer?.Clear(); asyncLexer = null; }
    }
    private void ResetAsyncTextProgram(bool terminal = false)
    {
        if (textProgram is not { } program) return;
        if (!terminal) budget.Work(32);
        System.Array.Clear(program.Operands); System.Array.Clear(program.Sources);
        System.Array.Clear(program.SourceAnchors); System.Array.Clear(program.OperandTokens);
        for (var offset = 0; offset < program.Graphics.Length; offset += 1024)
        {
            var count = Math.Min(1024, program.Graphics.Length - offset);
            if (!terminal) budget.Work(count);
            System.Array.Clear(program.Graphics, offset, count);
        }
        program.Selected = null; program.Font = null;
        ClearSourceMarkerState(program);
        program.Compatibility.Dispose();
        if (!terminal) program.Compatibility = new CompatibilityTracking(budget);
        program.OperandCount = program.Operators = program.RenderingMode = program.GraphicsDepth = 0;
        program.Inside = program.HasPath = program.PendingClip = false;
        program.Size = program.CharacterSpacing = program.WordSpacing = program.Rise = program.Leading = 0;
        program.HorizontalScale = 1;
        program.Matrix = program.LineMatrix = program.CTM = TextMatrix.Identity;
        program.Transparency = SourceTransparency.Initial; program.PatternPaint = new(1, 1);
        program.UncoloredPattern = program.UncoloredMask = false;
    }
    private void ClearAsyncTextState()
    {
        try { ResetAsyncTextProgram(terminal: true); }
        finally
        {
            textProgram?.ReleaseOperandBuffers();
            textProgram = null;
            ClearTextOutputScratch();
        }
        textResources = rootTextResources = null; mappingConsumer = null; liveTextDecoder = null;
        ResetColorResources(); ResetPatternResources(); patternDecodedDataBytes = 0;
        admittedTransparency = null; transparencyResourceScopes = null; transparencyResourceNodes = currentTransparencyResource = null;
        admittedTransparencyStates = admittedTransparencyGroups = admittedSoftMasks = transparencyInvocations = maskTextDepth = 0;
        mappingEntries = textFormInvocations = 0; mappingCodeUnits = 0; extractCurrentPage = false;
    }

    internal async ValueTask<(PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage)> ParseAsync(bool revisionEnvelope = false)
    {
        try { return await ParseCoreAsync(revisionEnvelope).ConfigureAwait(false); }
        finally
        {
            ClearSourceMarkerState(textProgram);
            // Retain the admitted graph until the import copier has transferred it.
            if (!retainOptionalContentInventory && importCopier is null) ResetSourceOptionalContent();
        }
    }

    private async ValueTask<(PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage)> ParseCoreAsync(bool revisionEnvelope)
    {
        if (lexer is not null) throw new InvalidOperationException("Async parser requires an async cursor.");
        asyncLexer?.Clear();
        asyncLexer = new PdfAsyncLexer(budget);
        var input = asyncLexer;
        try
        {
            if (LazySource is { } source)
                return (await ReadSelectedPageAsync(source, true).ConfigureAwait(false), null, 0);
            await ReadEditionHeaderAsync().ConfigureAwait(false);
            eof = await input.FindBackwardAsync("%%EOF", budget.Length).ConfigureAwait(false);
            input.Position = eof + 5; input.End = budget.Length;
            if ((await input.NextAsync().ConfigureAwait(false)).Text.Length != 0) throw budget.Malformed(input.Position);
            var start = await input.FindBackwardAsync("startxref", eof).ConfigureAwait(false);
            input.Position = start; input.End = eof;
            await ExpectAsync("startxref").ConfigureAwait(false);
            var pointer = await input.NextAsync().ConfigureAwait(false); var declaredXref = Unsigned(pointer);
            var xref = RecoveryXref(pointer, declaredXref);
            if ((await input.NextAsync().ConfigureAwait(false)).Text.Length != 0) throw budget.Malformed(input.Position);
            if (xref >= start || xref < 0)
            {
                if (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes) throw new RecoverySeamException(pointer.Offset);
                throw budget.Malformed(pointer.Offset);
            }
            input.Position = xref;
            var representation = await input.NextAsync().ConfigureAwait(false);
            if (representation.Offset != xref)
            {
                if (RecoveryProbeCase == PdfRecoveryCase.StartXrefWithin64Bytes) throw new RecoverySeamException(pointer.Offset);
                throw budget.Malformed(xref);
            }
            AsyncPhysicalSection section;
            asyncStandaloneTail = start;
            if (representation.Text != "xref")
            {
                var header = await ReadXrefStreamHeaderAsync(representation).ConfigureAwait(false);
                var number = header.Number; var generation = header.Generation; var streamDictionary = header.Dictionary;
                section = await ReadXrefStreamAsync(streamDictionary, number, (int)generation,
                    representation.Offset, start, permitPointers: true, requireDense: false).ConfigureAwait(false);
            }
            else section = await ReadClassicAsync(xref, permitPointers: true).ConfigureAwait(false);
            var trailer = section.Trailer;
            revisionStream = section.Stream;
            revisionHybrid = TryGet(trailer, "XRefStm", out var editionSupplement) && editionSupplement is not Null;
            RecoveryTrailer(trailer, xref, section.Stream);
            var size = RequiredInteger(trailer, "Size");
            if (size <= 0) throw budget.Malformed(xref);
            var root = RequiredReference(trailer, "Root");
            var previous = PreviousSection(trailer, xref);
            var supplemental = section.Stream ? null : SupplementalSection(trailer, xref);
            if (previous is null && supplemental is null)
            {
                if (section.Highest == long.MaxValue || size != section.Highest + 1
                    || !section.Stream && (index.Count == 0 || !index.TryGetValue(0, out var zero)
                        || zero.Kind != EntryKind.Free || zero.Generation != 65535)) throw budget.Malformed(xref);
                if (section.Stream)
                    await ValidateAsyncStreamEnvelope(null, section.BodyEnd, xref, budget.Length, start).ConfigureAwait(false);
                else if (await ReadAsyncEnvelopeEnd(xref, budget.Length).ConfigureAwait(false) != start) throw budget.Malformed(xref);
            }
            else
            {
                if (!section.Stream && await ReadAsyncEnvelopeEnd(xref, budget.Length).ConfigureAwait(false) != start) throw budget.Malformed(xref);
                await BuildAsyncRevisionIndex(section, xref, start, budget.Length).ConfigureAwait(false);
                if (asyncRevisionState!.First!.Tail != start) throw budget.Malformed(xref);
            }
            if (!revisionEnvelope || budget.Security is not null||budget.SecurityOpening is not null)
                await BootstrapSecurity(trailer, true,xref).ConfigureAwait(false);
            if (retainNavigationInspection || sanitizationMetadataSelected)
                CaptureRevisionEnvelope(trailer, xref, section.Stream);
            if (revisionEnvelope)
            {
                RefuseUnkeyedSecurityEnvelope(trailer);
                CaptureRevisionEnvelope(trailer, xref, section.Stream);
                return ([], null, 0);
            }
            var catalog = RequireDictionary(await ResolveAsync(root, 0).ConfigureAwait(false));
            if (GeometryOnly)
            {
                RequireName(catalog, "Type", "Catalog");
                if (LazyPages)
                {
                    lazyCatalog = root;
                    var pageRoot = RequiredReference(catalog, "Pages");
                    StartLazyPages(pageRoot, await ResolveAsync(pageRoot, 1).ConfigureAwait(false));
                    return ([], null, 0);
                }
                return (await ReadPagesAsync(RequiredReference(catalog, "Pages"), root.Object).ConfigureAwait(false), null, 0);
            }
            AdmitEdition(catalog);
            RefuseUnknownExtensions(catalog);
        RequireRedactionCatalogProfile(catalog);
            await RefuseSourceAttachmentAssociationsAsync(catalog, AttachmentOwnerOrigin(root, xref, true), allowSanitizationCatalogAf: true).ConfigureAwait(false);
            if (sanitizationMetadataSelected)
            {
                CaptureSanitizationCatalogPieceInfo(catalog, AttachmentOwnerOrigin(root, xref, true));
                Allowed(catalog, "Type", "Pages", "Version", "Extensions", "OutputIntents", "Metadata", "Dests", "Names", "Outlines", "PageLabels", "OpenAction", "AA", "URI", "Collection", "AF", "AFRelationship", "OCProperties", "AcroForm", "Perms", "StructTreeRoot", "MarkInfo", "Lang", "PieceInfo");
            }
            else AllowPageReaderCatalog(catalog);
            RequireName(catalog, "Type", "Catalog");
            var intentOrigin = TryAsyncEntry(root.Object, out var intentRoot) ? intentRoot.Offset : 0;
            await ReadSourceOptionalContentCatalogAsync(catalog, AttachmentOwnerOrigin(root, xref, true)).ConfigureAwait(false);
            if (extractionPage >= 0 && extractionLimits.OptionalContentMode == PdfOptionalContentMode.VisibleOnly)
                _ = ExtractOptionalMembership(null, AttachmentOwnerOrigin(root, xref, true));
            if (!sanitizationMetadataSelected && !sanitizationAttachmentsSelected)
                await ValidateSourceCatalogXmpAsync(catalog, intentOrigin).ConfigureAwait(false);
            using var catalogIntents = TryGet(catalog, "OutputIntents", out var rawIntents) && rawIntents is not Null
                ? await ReadSourceOutputIntentsAsync(catalog, intentOrigin).ConfigureAwait(false) : null;
            sourceCatalogOutputIntents = catalogIntents;
            if (catalogIntents is { Items.Length: > 0 } && importCopier is not null && importLimits!.OutputIntents == PdfOutputIntentImportMode.PreserveCompatible)
            {
                if (importLimits.OutputIntentComparison is { } compare)
                    await CompareSourceOutputIntentsAsync(catalogIntents, compare, intentOrigin).ConfigureAwait(false);
                else importCopier.CaptureOutputIntents(catalogIntents);
            }
            var pagesRef = RequiredReference(catalog, "Pages");
            using var structureAcquisition = await BeginStructureAcquisition(catalog, intentOrigin, true).ConfigureAwait(false);
            if (pagesRef.Object == root.Object) throw budget.Malformed(TryAsyncEntry(root.Object, out var rootEntry) ? rootEntry.Offset : xref);
            var boxes = await ReadPagesAsync(pagesRef, root.Object).ConfigureAwait(false);
            await ValidateSourceCatalogForm(catalog, intentOrigin, true).ConfigureAwait(false);
            await ValidateSourceAttachmentInventory(catalog, AttachmentOwnerOrigin(root, xref, true), true).ConfigureAwait(false);
            try { await ValidateSourceCatalogNavigation(catalog, intentOrigin, true).ConfigureAwait(false); }
            catch (PdfException error) when (DeferStructureRefusalOnOpen(error)) { }
            FinishStructureAcquisition();
            if (!TryGet(trailer, "Info", out var value) || value is Null) return (boxes, null, compatibilityReportStorage);
            if (value is not Reference infoReference) throw budget.Malformed();
            if (asyncLookup is not null && (!TryAsyncEntry(infoReference.Object, out var availableInfo)
                || availableInfo.Kind is EntryKind.Free or EntryKind.Null || availableInfo.Generation != infoReference.Generation))
                return (boxes, null, compatibilityReportStorage);
            if (TryAsyncEntry(infoReference.Object, out var infoEntry) && infoEntry.Kind == EntryKind.Null)
                return (boxes, null, compatibilityReportStorage);
            var info = ReadInfo(RequireDictionary(await ResolveInfoReferenceAsync(infoReference).ConfigureAwait(false)), out var retained);
            return (boxes, info, checked(retained + compatibilityReportStorage));
        }
        finally { input = null!; }
    }

    private async ValueTask ExpectAsync(string expected, IAsyncValueTokens? tokens = null)
    {
        budget.Storage(512);
        try
        {
            var token = await (tokens ?? asyncLexer!).NextAsync().ConfigureAwait(false);
            if (token.Text != expected) throw budget.Malformed(token.Offset);
            if (expected == "obj" && tokens is null) { securityObjectPending = true; securityObjectOrigin = token.Offset; }
        }
        finally { budget.ReleaseStorage(512); }
    }

    private async ValueTask<AsyncPhysicalSection> ReadClassicAsync(long origin, SortedDictionary<long, Entry>? physical = null, long rowsBefore = 0, bool permitPointers = false, bool linearizedMain = false)
    {
        budget.Storage(512);
        byte[]? row = null;
        var rowReserved = false;
        try
        {
            budget.Storage(88, origin); rowReserved = true; row = new byte[20];
            var sink = physical ?? index;
            var input = asyncLexer!; long highest = -1, physicalRows = 0; var hasSubsection = false;
            var subsections = 0;
            while ((await input.PeekAsync().ConfigureAwait(false)).Text != "trailer")
            {
                hasSubsection = true;
                subsections++;
                var first = Unsigned(await input.NextAsync().ConfigureAwait(false));
                var count = Unsigned(await input.NextAsync().ConfigureAwait(false));
                if (count == 0 || first > long.MaxValue - (count - 1)) throw budget.Malformed(input.Position);
                if (count > budget.Limits.MaxIndirectObjects - rowsBefore - physicalRows) throw budget.Limit("MaxIndirectObjects", input.Position);
                physicalRows += count;
                await input.LineEndAsync().ConfigureAwait(false);
                for (long i = 0; i < count; i++)
                {
                    var number = first + i; var offset = input.Position;
                    await input.ReadAsync(row).ConfigureAwait(false);
                    if (RecoveryRow(row, offset, number)) input.Position = offset + 19;
                    if (row[10] != 32 || row[16] != 32 || row[17] is not (byte)'n' and not (byte)'f'
                        || !((row[18] == 32 && row[19] is 10 or 13) || (row[18] == 13 && row[19] == 10))) throw budget.Malformed(offset);
                    long target = 0; for (var digit = 0; digit < 10; digit++) target = target * 10 + Digit(row[digit], offset + digit);
                    var generation = 0; for (var digit = 11; digit < 16; digit++) generation = generation * 10 + Digit(row[digit], offset + digit);
                    if (generation > 65535 || sink.ContainsKey(number)) throw budget.Malformed(offset);
                    var inUse = row[17] == (byte)'n';
                    if (inUse && (target >= input.End || target <= 0)) throw budget.Malformed(offset);
                    budget.Work(1, offset); budget.Storage(96, offset);
                    sink.Add(number, new(target, generation, inUse ? EntryKind.Ordinary : EntryKind.Free)); highest = Math.Max(highest, number);
                }
            }
            if (!hasSubsection) throw budget.Malformed(origin);
            await ExpectAsync("trailer").ConfigureAwait(false);
            var trailer = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
            // Standalone whitelist refuses revision pointers without traversing them.
            if (permitPointers) AllowedAsyncPrimaryHeader(trailer, stream: false);
            else Allowed(trailer, "Size", "Root", "Info", "ID", "Encrypt");
            if (TryGet(trailer, "ID", out var identifier)) ValidateRevisionIdentifier(identifier);
            if (linearizedMain && subsections != 1) throw LinearizedIndexProfile(origin);
            if (!linearizedMain && LinearizedMainOffset(trailer, origin, input.End) is { } main)
            {
                var folded = await ReadLinearizedBaseAsync(sink, trailer, origin, main, subsections,
                    rowsBefore + physicalRows).ConfigureAwait(false);
                trailer = folded.Trailer; physicalRows += folded.PhysicalRows;
            }
            else ValidateClassicBackwardRows(sink, origin);
            return new(trailer, highest, physicalRows, -1, false);
        }
        finally { row = null; if (rowReserved) budget.ReleaseStorage(88); budget.ReleaseStorage(512); }
    }

    private async ValueTask<Value> ResolveAsync(Reference reference, int depth, bool lengthValue = false, bool envelopeLength = false, bool allowStreamHeader = false)
    {
        budget.Storage(512);
        try
        {
            budget.Work(2);
            if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
            if (!TryAsyncEntry(reference.Object, out var entry) || entry.Generation != reference.Generation) throw budget.Malformed();
            if (entry.Kind == EntryKind.Null) throw budget.Malformed();
            if (entry.Kind == EntryKind.Compressed)
            {
                if (lengthValue) throw budget.Malformed();
                return await ResolveCompressedAsync(reference, entry, depth).ConfigureAwait(false);
            }
            if (!entry.InUse) throw budget.Malformed();
            if (resolved.TryGetValue(reference.Object, out var cached)) return cached;
            budget.Storage(256, entry.Offset);
            if (!resolving.Add(reference.Object)) throw budget.Malformed(entry.Offset);
            var input = asyncLexer!; var saved = input.Position; var end = input.End;
            try
            {
                input.End = AsyncObjectEnd(reference.Object);
                input.Position = entry.Offset;
                if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                    || Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Generation) throw budget.Malformed(entry.Offset);
                await ExpectAsync("obj").ConfigureAwait(false);
                budget.Storage(64, entry.Offset);
                var value = await ReadValueAsync(0).ConfigureAwait(false);
                var ending = await input.NextAsync().ConfigureAwait(false);
                if (ending.Text == "stream")
                {
                    if (lengthValue || envelopeLength) throw budget.Malformed(ending.Offset);
                    if ((revisionGraphHeaders || allowStreamHeader) && value is Dictionary) return value;
                    throw budget.Unsupported(ending.Offset);
                }
                if (ending.Text != "endobj") throw budget.Malformed(ending.Offset);
                resolved.Add(reference.Object, value); return value;
            }
            finally { resolving.Remove(reference.Object); input.End = end; input.Position = saved; }
        }
        finally { budget.ReleaseStorage(512); }
    }

    private async ValueTask<Value> ReadValueAsync(int depth, IAsyncValueTokens? tokens = null)
    {
        budget.Storage(512);
        var decrypt = depth == 0 && securityObjectPending && tokens is null &&
            !securityBootstrap && !securitySyntaxOnly && budget.Security is not null;
        var origin = securityObjectOrigin;
        if (depth == 0) securityObjectPending = false;
        if (decrypt) securityOrdinaryValueDepth++;
        try
        {
            var value = await ReadValueAsyncCore(depth, tokens).ConfigureAwait(false);
            return decrypt ? DecryptSecurityValue(value, 0, origin) : value;
        }
        finally { if (decrypt) securityOrdinaryValueDepth--; budget.ReleaseStorage(512); }
    }

    // A caller supplying the first token already holds the core's reservation.
    private async ValueTask<Value> ReadValueAsyncCore(int depth, IAsyncValueTokens? tokens = null, PdfLexer.Token? firstToken = null)
    {
        if (firstToken is null) budget.Storage(512);
        try
        {
            var input = tokens ?? asyncLexer!;
            var token = firstToken ?? await input.NextAsync().ConfigureAwait(false);
            if (token.Text == "<<")
            {
                if (depth >= budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", token.Offset);
                budget.Storage(128, token.Offset);
                budget.Storage(8, token.Offset); // Retained key reference, before map allocation.
                var comparer = syntaxComparer ??= new ByteComparer(budget);
                var compact = RecycleAsyncSyntax ? CompactSyntaxMap.Rent(comparer) : new CompactSyntaxMap(comparer, pooled: false);
                if (RecycleAsyncSyntax) TrackSyntaxRental(compact);
                SortedDictionary<byte[], Value>? tree = null;
                HashSet<byte[]>? escapedKeys = null;
                byte[]? filterKey = null;
                while ((await input.PeekAsync().ConfigureAwait(false)).Text != ">>")
                {
                    if ((tree?.Count ?? compact.Count) >= budget.Limits.MaxCollectionEntries)
                        throw budget.Limit("MaxCollectionEntries", tokens?.Origin ?? input.Position);
                    var key = ReadNameBytes(await input.NextAsync().ConfigureAwait(false), tokens?.Origin, reuseKnownName: true);
                    int index = tree is null ? compact.Find(key.Bytes) : -1;
                    if (index >= 0 || tree?.ContainsKey(key.Bytes) == true) throw budget.Malformed(tokens?.Origin ?? input.Position);
                    if (key.Escaped)
                    {
                        if (escapedKeys is null) { budget.Storage(256, (tokens?.Origin ?? input.Position)); escapedKeys = new(); }
                        budget.Storage(128, (tokens?.Origin ?? input.Position)); budget.Work(1, (tokens?.Origin ?? input.Position)); escapedKeys.Add(key.Bytes);
                    }
                    budget.Storage(96, (tokens?.Origin ?? input.Position));
                    if (tree is null && compact.Count == CompactDictionaryLimit)
                    {
                        var origin = tokens?.Origin ?? input.Position;
                        // Keep unbounded insertion on the tree. Its initial
                        // nodes and the small field buffer coexist briefly.
                        const int temporaryStorage = 512;
                        budget.Storage(temporaryStorage, origin);
                        try
                        {
                            tree = new SortedDictionary<byte[], Value>(comparer);
                            foreach (var field in compact.Entries) { budget.Work(1, origin); tree.Add(field.Key, field.Value); }
                            compact.Retire();
                        }
                        finally { budget.ReleaseStorage(temporaryStorage); }
                    }
                    var child = securitySyntaxOnly && tokens is null && budget.SecurityDictionaryStart is null && Matches(key.Bytes, "Encrypt")
                        ? await ReadDirectSecurityValueAsync(depth + 1).ConfigureAwait(false)
                        : await ReadValueAsync(depth + 1, tokens).ConfigureAwait(false);
                    if (tree is null) compact.Insert(~index, key.Bytes, child, budget, tokens?.Origin ?? input.Position);
                    else tree.Add(key.Bytes, child);
                    budget.Work(1, (tokens?.Origin ?? input.Position));
                    if (Matches(key.Bytes, "Filter")) filterKey = key.Bytes;
                }
                await ExpectAsync(">>", tokens).ConfigureAwait(false);
                return new Dictionary((IReadOnlyDictionary<byte[], Value>?)tree ?? compact)
                    { EscapedKeys = escapedKeys, AsyncFilterKey = filterKey };
            }
            if (token.Text == "[")
            {
                if (depth >= budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", token.Offset);
                budget.Storage(128, token.Offset); var values = RentSyntaxList(0);
                while ((await input.PeekAsync().ConfigureAwait(false)).Text != "]")
                {
                    if (values.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", (tokens?.Origin ?? input.Position));
                    if (values.Count == values.Capacity)
                    {
                        var capacity = values.Capacity == 0 ? 4 : (int)Math.Min((long)values.Capacity * 2, budget.Limits.MaxCollectionEntries);
                        budget.Storage((capacity - values.Capacity) * 32L, (tokens?.Origin ?? input.Position));
                        var grown = RentSyntaxList(capacity);
                        for (var i = 0; i < values.Count; i++) { budget.Work(1, (tokens?.Origin ?? input.Position)); grown.Add(values[i]); }
                        values = grown;
                    }
                    values.Add(await ReadValueAsync(depth + 1, tokens).ConfigureAwait(false));
                }
                await ExpectAsync("]", tokens).ConfigureAwait(false); return new Array(values);
            }
            if (token.Text.StartsWith('/')) return ReadName(token, tokens?.Origin, reuseKnownName: true);
            if (token.Text == "null") { budget.Storage(32); return new Null(); }
            if (token.Text is "<" or "(")
            {
                var alreadyPlain = SecurityAlreadyPlainText;
                budget.Storage(alreadyPlain ? 128 : 64, token.Offset);
                var rawSecurity = budget.SecurityDictionaryStart is not null;
                if (rawSecurity) budget.Storage(64, token.Offset);
                var bytes = await input.ReadTextAsync(token.Offset, token.Text == "<").ConfigureAwait(false);
                TrackSignatureText(bytes);
                if (alreadyPlain) budget.OwnSecurityPlaintext(bytes);
                if (rawSecurity) rawSecurityText = new(bytes, rawSecurityText);
                return new Text(bytes) { Source = tokens is AsyncObjectTokens textTokens ? textTokens.TextProvenance() : null,
                    LexicalStart = tokens is null && asyncLexer!.SecurityWindow is null ? token.Offset : null,
                    LexicalEnd = tokens is null && asyncLexer!.SecurityWindow is null ? input.Position : null, LexicalHex = token.Text == "<" };
            }
            if (token.Text is "true" or "false") { budget.Storage(32, token.Offset); return new Boolean(token.Text == "true"); }
            var numeric = ReadNumber(token, tokens?.Origin);
            if (numeric.Integer is >= 0 && IsUnsignedInteger((await input.PeekAsync().ConfigureAwait(false)).Text))
            {
                var generation = await input.NextAsync().ConfigureAwait(false);
                var generationStamp = tokens is AsyncObjectTokens generationTokens ? generationTokens.TokenStamp : default;
                var ending = await input.NextAsync().ConfigureAwait(false);
                var endingStamp = tokens is AsyncObjectTokens endingTokens ? endingTokens.TokenStamp : default;
                if (ending.Text == "R")
                {
                    var value = Unsigned(generation, tokens is AsyncObjectTokens { HasContentProvenance: true }
                        ? generationStamp.Anchor : tokens?.Origin);
                    if (numeric.Integer == 0 || value > 65535) throw budget.Malformed(token.Offset);
                    budget.Storage(32, token.Offset); return new Reference(numeric.Integer.Value, (int)value);
                }
                if (tokens is AsyncObjectTokens pendingTokens)
                { pendingTokens.PushWithStamp(ending, endingStamp); pendingTokens.PushWithStamp(generation, generationStamp); }
                else { input.Push(ending); input.Push(generation); }
            }
            return numeric;
        }
        finally { if (firstToken is null) budget.ReleaseStorage(512); }
    }
}

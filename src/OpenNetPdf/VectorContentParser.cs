namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private long lifetimeContentBytes
    {
        get => budget.LifetimeContentBytes;
        set => budget.LifetimeContentBytes = value;
    }

    private PdfException UnsupportedContent(long? offset = null, string? operation = null)
        => new("UnsupportedFeature", operation ?? metadataOperation, featureId: "PDF-010", sourceOffset: offset);

    private void ReadContents(Value value)
    {
        value = ReadContentsRoot(value);
        budget.Work(1);
        if (value is Array orderedContents)
        {
            if (mappingConsumer is not null) throw budget.Malformed();
            ReadConcatenatedContents(orderedContents);
            return;
        }
        if (value is not Reference reference) throw budget.Malformed();
        budget.Work(2);
        if (!index.TryGetValue(reference.Object, out var entry) || entry.Generation != reference.Generation)
            throw budget.Malformed();
        if (entry.Kind == EntryKind.Compressed) throw budget.Malformed();
        if (!entry.InUse) throw budget.Malformed();
        var position = lexer.Position;
        var end = lexer.End;
        budget.Storage(16_384, entry.Offset);
        PdfSecurityStreamWindow? securityWindow = null;
        try
        {
            lexer.Position = entry.Offset;
            if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != reference.Generation)
                throw budget.Malformed(entry.Offset);
            Expect("obj");
            var dictionary = RequireDictionary(ReadValue(0));
            ReadContentSetup(dictionary, entry.Offset, out var flate, out var asciiHex, out var ascii85,
                out var filterChain, out var prediction, out var parameters);
            var length = RequiredInteger(dictionary, "Length");
            if (length < 0) throw budget.Malformed(entry.Offset);
            Expect("stream");
            var start = lexer.Position;
            if (lexer.At(start) == 10) start++;
            else if (lexer.At(start) == 13 && lexer.At(start + 1) == 10) start += 2;
            else throw budget.Malformed(start);
            if (start > eof || length > eof - start) throw budget.Malformed(start);
            var contentEnd = start + length;
            securityWindow = OpenSecurityStream(start, length,SecurityStreamDecrypts(dictionary));
            if (securityWindow is not null) length = securityWindow.Length;
            if (!flate && !asciiHex && !ascii85 && (filterChain is null || filterChain.Items.Count == 0))
            {
                if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", entry.Offset);
                if (length > budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes) throw budget.Limit("MaxLifetimeContentBytes", entry.Offset);
                budget.AcceptDecoded(length, entry.Offset); lifetimeContentBytes += length;
            }
            lexer.Position = start;
            lexer.End = start + length;
            if (filterChain is { Items.Count: > 0 })
            {
                var kindsStorage = 64L + filterChain.Items.Count * 65L;
                budget.Check(start); budget.Storage(kindsStorage, start);
                var kinds = new byte[filterChain.Items.Count];
                var predictions = new TiffPrediction?[filterChain.Items.Count];
                FillChainSetup(filterChain, parameters, start, kinds, predictions, out var nativeCount, out var rowStorage);
                if (nativeCount != 0) FlateContentCursor.CheckHost(budget, start);
                var storage = checked(FilterChainContentCursor.Storage(filterChain.Items.Count, nativeCount) + rowStorage);
                budget.Check(start); budget.Storage(storage, start);
                FilterChainContentCursor? cursor = null;
                Exception? primary = null;
                try
                {
                    cursor = new FilterChainContentCursor(budget, lexer, start, length,
                        budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, kinds, predictions);
                    ConsumeSelectedStream(cursor, reference, start);
                }
                catch (Exception failure) { primary = failure; throw; }
                finally
                {
                    try
                    {
                        if (cursor is not null)
                        {
                            lifetimeContentBytes += cursor.DebitAccepted();
                            try { cursor.Dispose(); }
                            catch when (primary is not null) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
                        }
                    }
                    finally { budget.ReleaseStorage(storage); budget.ReleaseStorage(kindsStorage); }
                }
            }
            else if (flate)
            {
                FlateContentCursor.CheckHost(budget, start);
                if (length < 2) throw budget.Malformed(start);
                var cmf = lexer.At(start); var flags = lexer.At(start + 1);
                if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0) throw budget.Malformed(start);
                if ((flags & 32) != 0) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: start);
                budget.Storage(61_440, start);
                var rowStorage = prediction is { } setup ? 64L + setup.RowBytes * 2L : 0;
                var rowsAdmitted = false;
                FlateContentCursor? cursor = null;
                Exception? primary = null;
                try
                {
                    if (rowStorage != 0) { budget.Check(start); budget.Storage(rowStorage, start); rowsAdmitted = true; }
                    cursor = new FlateContentCursor(budget, lexer, start, length, budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, prediction);
                    ConsumeSelectedStream(cursor, reference, start);
                }
                catch (Exception error) { primary = error; throw; }
                finally
                {
                    try
                    {
                        if (cursor is not null)
                        {
                            lifetimeContentBytes += cursor.DebitAccepted();
                            try { cursor.Dispose(); }
                            catch (Exception) when (primary is not null)
                            {
                                try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                            }
                        }
                    }
                    finally { if (rowsAdmitted) budget.ReleaseStorage(rowStorage); budget.ReleaseStorage(61_440); }
                }
            }
            else if (asciiHex)
            {
                budget.Check(start); budget.Storage(96, start);
                AsciiHexContentCursor? cursor = null;
                try
                {
                    cursor = new AsciiHexContentCursor(budget, lexer, start, length,
                        budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
                    ConsumeSelectedStream(cursor, reference, start);
                }
                finally
                {
                    if (cursor is not null) { lifetimeContentBytes += cursor.DebitAccepted(); cursor.Dispose(); }
                    budget.ReleaseStorage(96);
                }
            }
            else if (ascii85)
            {
                budget.Check(start); budget.Storage(96, start);
                Ascii85ContentCursor? cursor = null;
                try
                {
                    cursor = new Ascii85ContentCursor(budget, lexer, start, length,
                        budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
                    ConsumeSelectedStream(cursor, reference, start);
                }
                finally
                {
                    if (cursor is not null) { lifetimeContentBytes += cursor.DebitAccepted(); cursor.Dispose(); }
                    budget.ReleaseStorage(96);
                }
            }
            else ConsumeSelectedStream(lexer, reference, start);
            lexer.End = end;
            lexer.Position = contentEnd;
            if (lexer.At(lexer.Position) == 10) lexer.Position++;
            else if (lexer.At(lexer.Position) == 13)
            {
                lexer.Position++;
                if (lexer.At(lexer.Position) == 10) lexer.Position++;
            }
            // Exactly one optional delimiter EOL, not arbitrary trivia before endstream.
            for (var i = 0; i < 9; i++)
                if (lexer.At(lexer.Position + i) != "endstream"[i]) throw budget.Malformed(lexer.Position);
            Expect("endstream"); Expect("endobj");
        }
        finally { CloseSecurityStream(securityWindow, false); lexer.End = end; lexer.Position = position; budget.ReleaseStorage(16_384); }
    }

    private void ReadContentSetup(Dictionary dictionary, long origin, out bool flate, out bool asciiHex,
        out bool ascii85, out Array? filterChain, out TiffPrediction? prediction, out Value? parameters, bool form = false, bool image = false)
    {
    var securityFilters = ValidateSecurityStreamFilters(dictionary, false);
    if (!securityFilters.IsCompleted) throw new InvalidOperationException("Synchronous security filter admission suspended.");
    dictionary=securityFilters.GetAwaiter().GetResult();
    dictionary = ManagedFilterHeader(dictionary, origin);
    flate = false;
    asciiHex = false;
    ascii85 = false;
    filterChain = null;
    prediction = null;
    parameters = null;
    Name? managedScalar = null;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (image && ImageMetadataKey(pair.Key)) continue;
            if (form && (Matches(pair.Key,"Type") || Matches(pair.Key,"Subtype") || Matches(pair.Key,"FormType") || Matches(pair.Key,"StructParent") || Matches(pair.Key,"StructParents")
                || Matches(pair.Key,"BBox") || Matches(pair.Key,"Matrix") || Matches(pair.Key,"Resources") || Matches(pair.Key,"Group") || Matches(pair.Key,"OC")
                || Matches(pair.Key,"PatternType") || Matches(pair.Key,"PaintType") || Matches(pair.Key,"TilingType") || Matches(pair.Key,"XStep") || Matches(pair.Key,"YStep"))) continue;
            if (mappingConsumer is not null && Matches(pair.Key, "UseCMap")) throw UnsupportedText(origin);
            if (pair.Value is Null || Matches(pair.Key, "Length")) continue;
            if (mappingConsumer is not null && (Matches(pair.Key, "Type") || Matches(pair.Key, "CMapName")))
            {
                if (pair.Value is not Name metadata) throw budget.Malformed(origin);
                if (Matches(pair.Key, "Type") && !Matches(metadata.Bytes, "CMap")) throw UnsupportedText(origin);
                continue;
            }
        if (Matches(pair.Key, "Filter"))
        {
            if (pair.Value is Array ordered)
            {
                budget.Work(1, origin);
                if (ordered.Items.Count > budget.Limits.MaxFilterChainLength)
                    throw budget.Limit("MaxFilterChainLength", origin);
                foreach (var item in ordered.Items)
                {
                    budget.Work(1, origin);
                    if (item is not Name stageName) throw budget.Malformed(origin);
                    ReadContentFilterKind(stageName, origin);
                }
                filterChain = ordered;
                continue;
            }
            if (pair.Value is not Name name)
            {
                if (pair.Value is Array) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
                throw budget.Malformed(origin);
            }
            var kind = ReadContentFilterKind(name, origin);
            flate = kind == 1; asciiHex = kind == 0; ascii85 = kind == 2;
            if (kind >= 3) managedScalar = name;
        }
        else if (Matches(pair.Key, "DecodeParms"))
        {
            if (!image || !HasEmptyUnfilteredImageParameters(dictionary, pair.Value)) parameters = pair.Value;
        }
        else throw form ? UnsupportedText(origin) : UnsupportedContent(origin);
    }
    if (managedScalar is not null)
    {
        // One synthetic array/list/slot snapshot for the scalar descriptor. These
        // parser-owned setup values follow the existing ReadValue accounting lifetime.
        budget.Work(1, origin); budget.Storage(160, origin);
        filterChain = new Array(new List<Value>(1) { managedScalar });
        if (parameters is not null)
        {
            budget.Work(1, origin); budget.Storage(160, origin);
            parameters = new Array(new List<Value>(1) { parameters });
        }
    }
    if (parameters is not null)
    {
        if (filterChain is not null)
        {
            if (parameters is not Array slots || slots.Items.Count != filterChain.Items.Count) throw budget.Malformed(origin);
            foreach (var slot in slots.Items)
            {
                budget.Work(1, origin);
                if (slot is Null) continue;
                RequireDictionary(slot);
            }
        }
    }
        if (parameters is not null && filterChain is null)
    {
        if (asciiHex || ascii85)
        {
            RequireDictionary(parameters);
            throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
        }
            if (!flate) throw UnsupportedContent(origin);
            Dictionary parameterDictionary;
            if (parameters is Array { Items.Count: 1 } parameterArray)
            {
                budget.Work(1, origin);
                parameterDictionary = RequireDictionary(parameterArray.Items[0]);
                if (parameterDictionary.Items.Count != 1
                    || !TryGet(parameterDictionary, "Predictor", out var rawPredictor)
                    || rawPredictor is not Number { Integer: 1 })
                    throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
            }
            else parameterDictionary = RequireDictionary(parameters);
        prediction = ReadChainPrediction(parameterDictionary, origin, locateWork: false);
    }
    }

    private byte ReadFilterKind(Name name, long origin, bool xref = false)
    {
        if (Matches(name.Bytes, "ASCIIHexDecode")) return 0;
        if (Matches(name.Bytes, "FlateDecode")) return 1;
        if (Matches(name.Bytes, "ASCII85Decode")) return 2;
        if (Matches(name.Bytes, "RunLengthDecode")) return 3;
        if (Matches(name.Bytes, "LZWDecode")) return 4;
        if (xref && Matches(name.Bytes, "Crypt")) throw budget.Malformed(origin);
        throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
    }

    private byte ReadContentFilterKind(Name name, long origin)
        => TryReadManagedFilterParameters(name, null, origin, out var kind, out _)
            ? kind : ReadFilterKind(name, origin);

    private void FillChainSetup(Array filters, Value? parameters, long origin,
        byte[] kinds, TiffPrediction?[] predictions, out int natives, out long rows)
    {
        natives = 0; rows = 0;
        for (var i = 0; i < kinds.Length; i++)
        {
            budget.Work(1, origin);
            var name = (Name)filters.Items[i];
            var slot = parameters is Array values ? values.Items[i] : null;
            if (TryReadManagedFilterParameters(name, slot, origin, out var managedKind, out var managedPrediction))
            {
                kinds[i] = managedKind;
                predictions[i] = managedPrediction;
                // ManagedFilterState owns CPU and predictor-row reservations.
                continue;
            }
            kinds[i] = ReadFilterKind(name, origin);
            if (kinds[i] == 1) natives++;
            if (parameters is Array slots && slots.Items[i] is not Null)
            {
                if (kinds[i] != 1)
                    throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
                predictions[i] = ReadChainPrediction(RequireDictionary(slots.Items[i]), origin);
                if (predictions[i] is { } setup) rows = checked(rows + 64L + setup.RowBytes * 2L);
            }
        }
    }

    private TiffPrediction? ReadChainPrediction(Dictionary parameters, long origin, bool locateWork = true)
    {
        long predictor = 1, colors = 1, bits = 8, columns = 1;
        var hasPredictionKeys = false;
        foreach (var pair in parameters.Items)
        {
            budget.Work(1, locateWork ? origin : null);
            if (pair.Value is Null) continue;
            if (Matches(pair.Key, "Predictor")) predictor = Positive(pair.Value);
            else if (Matches(pair.Key, "Colors")) { colors = Positive(pair.Value); hasPredictionKeys = true; }
            else if (Matches(pair.Key, "BitsPerComponent")) { bits = Positive(pair.Value); hasPredictionKeys = true; }
            else if (Matches(pair.Key, "Columns")) { columns = Positive(pair.Value); hasPredictionKeys = true; }
            else throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
        }
        if (predictor == 1 && hasPredictionKeys || predictor is not (1 or 2 or >= 10 and <= 15))
            throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
        if (predictor == 1) return null;
        if (bits is not (1 or 2 or 4 or 8 or 16)) throw budget.Malformed(origin);
        if (bits == 16) { encounteredPredictor16 = true; RequireEdition(5, origin); }
        var maxBits = (long)budget.Limits.MaxPredictorRowBytes * 8;
        if (colors > maxBits / bits || columns > maxBits / bits / colors) throw budget.Limit("MaxPredictorRowBytes", origin);
        var samples = colors * columns; var rowBits = samples * bits; var pixelBits = colors * bits;
        return new((int)bits, colors, samples, (int)(rowBits / 8 + (rowBits % 8 == 0 ? 0 : 1)),
            (int)predictor, (int)(pixelBits / 8 + (pixelBits % 8 == 0 ? 0 : 1)));
        long Positive(Value item)
        {
            if (item is not Number { Integer: > 0 } number) throw budget.Malformed(origin);
            return number.Integer.Value;
        }
    }

    private void ValidateVectorStream(IVectorTokenCursor cursor)
    {
        var storage = VectorValidationStorage;
        budget.Storage(storage);
        try
        {
            budget.Work(6L + budget.Limits.MaxGraphicsStateDepth);
            var state = new VectorValidation(this);
            while (true)
            {
                var token = cursor.Next();
                if (token.Text.Length == 0) break;
                state.Consume(token, cursor.HasSourceOffsets);
            }
            state.Finish();
        }
        finally { budget.ReleaseStorage(storage); }
    }

    private void ValidateVectorNumber(PdfLexer.Token token, bool sourceOffsets, string? operation = null, bool annotationPathOperand = false, bool annotationDeviceColorOperand = false)
    {
        var text = token.Text;
        var first = text[0] is '+' or '-' ? 1 : 0;
        var point = false;
        var digits = 0;
        var fraction = 0;
        var nonGrid = false;
        long integral = 0;
        var outside = false;
        var nonzeroFraction = false;
        for (var i = first; i < text.Length; i++)
        {
            var offset = sourceOffsets ? token.Offset + i : token.Offset;
            budget.Work(1, offset);
            var character = text[i];
            if (character == '.' && !point) { point = true; continue; }
            if (character is not (>= '0' and <= '9')) throw budget.Malformed(offset);
            digits++;
            if (point)
            {
                fraction++;
                if (character != '0') { nonzeroFraction = true; if (fraction > 6) nonGrid = true; }
            }
            else if (!outside)
            {
                integral = integral * 10 + character - '0';
                outside = integral > 1_000_000;
            }
        }
        if (digits == 0) throw budget.Malformed(token.Offset);
        if (outside || (nonGrid && !((annotationPathOperand || annotationDeviceColorOperand) && annotationGeometryObserver is not null)) || (integral == 1_000_000 && nonzeroFraction)) throw UnsupportedContent(token.Offset, operation);
        if (annotationDeviceColorOperand && annotationGeometryObserver is not null)
        {
            var component = ReadMatrixCoefficient(token, sourceOffsets);
            if (component < 0 || component > 1) throw UnsupportedContent(token.Offset, operation);
        }
    }
}

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private Dictionary ReadXrefStream(Dictionary dictionary, long objectNumber, int generation,
        long origin, long tail, SortedDictionary<long, Entry> section, ref long physicalRows,
        out long highest, out Value? previous, bool retainEndObject = false)
    {
        encounteredModernIndex = true; RequireEdition(5, origin);
        AllowedXrefSection(dictionary, out previous,
            "Type", "Size", "Root", "Info", "ID", "Encrypt", "W", "Length", "Index", "Filter", "DecodeParms");
        if (TryGet(dictionary, "ID", out var identifier)) ValidateRevisionIdentifier(identifier);
        var flate = false;
        dictionary = ManagedFilterHeader(dictionary, origin);
        var hex = false;
        var ascii85 = false;
        Array? chain = null;
        if (TryGet(dictionary, "Filter", out var filter) && filter is not Null)
        {
            if (filter is Array ordered)
            {
                if (ordered.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
                foreach (var item in ordered.Items)
                {
                    budget.Work(1, origin);
                    if (item is not Name stageName) throw budget.Malformed(origin);
                    ReadFilterKind(stageName, origin, xref: true);
                }
                chain = ordered;
            }
            else
            {
            if (filter is not Name name) throw budget.Malformed(origin);
            var kind = ReadFilterKind(name, origin, xref: true);
            flate = kind == 1; hex = kind == 0; ascii85 = kind == 2;
            }
        }
        TiffPrediction? prediction = null;
        if (TryGet(dictionary, "DecodeParms", out var parameters) && parameters is not Null)
        {
            if (chain is not null)
            {
                if (parameters is not Array slots || slots.Items.Count != chain.Items.Count) throw budget.Malformed(origin);
                foreach (var slot in slots.Items)
                {
                    budget.Work(1, origin);
                    if (slot is not Null && slot is not Dictionary) throw budget.Malformed(origin);
                }
            }
            else
            {
            if (parameters is not Dictionary predictionParameters) throw budget.Malformed(origin);
            if (hex || ascii85) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
            if (!flate) throw budget.Unsupported(origin);
            prediction = ReadChainPrediction(predictionParameters, origin);
            }
        }
        var size = RequiredInteger(dictionary, "Size");
        if (size <= 0) throw budget.Malformed(origin);
        Array? ranges = null;
        if (TryGet(dictionary, "Index", out var rangeValue) && rangeValue is not Null)
        {
            ranges = rangeValue as Array ?? throw budget.Malformed(origin);
            if (ranges.Items.Count % 2 != 0) throw budget.Malformed(origin);
        }
        long entries = 0, lastEnd = 0, lastObject = -1;
        var rangeCount = ranges is null ? 1 : ranges.Items.Count / 2;
        for (var range = 0; range < rangeCount; range++)
        {
            budget.Work(1, origin);
            var first = ranges is null ? 0 : RangeInteger(range * 2);
            var count = ranges is null ? size : RangeInteger(range * 2 + 1);
            if (first < lastEnd || first > size || count > size - first) throw budget.Malformed(origin);
            if (count > budget.Limits.MaxIndirectObjects - physicalRows) throw budget.Limit("MaxIndirectObjects", origin);
            physicalRows += count;
            entries += count; lastEnd = first + count;
            if (count > 0) lastObject = lastEnd - 1;
        }
        if (Required(dictionary, "W") is not Array { Items.Count: 3 } widths) throw budget.Malformed(origin);
        long row = 0;
        foreach (var item in widths.Items)
        {
            budget.Work(1, origin);
            if (item is not Number { Integer: >= 0 } number) throw budget.Malformed(origin);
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
        if (decoded > budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes)
            throw budget.Limit("MaxLifetimeContentBytes", origin);
        if (Required(dictionary, "Length") is Reference) throw budget.Unsupported(origin);
        var length = RequiredInteger(dictionary, "Length");
        var chained = chain is { Items.Count: > 0 };
        if (length < 0 || !flate && !hex && !ascii85 && !chained && length != decoded) throw budget.Malformed(origin);
        var begin = lexer.Position;
        if (lexer.At(begin) == 10) begin++;
        else if (lexer.At(begin) == 13 && lexer.At(begin + 1) == 10) begin += 2;
        else throw budget.Malformed(begin);
        if (begin > tail || length > tail - begin) throw budget.Malformed(origin);
        var position = begin;
        var dataEnd = begin + length;
        FlateContentCursor? cursor = null;
        AsciiHexContentCursor? hexCursor = null;
        Ascii85ContentCursor? ascii85Cursor = null;
        FilterChainContentCursor? chainCursor = null;
        long chainStorage = 0;
        var codecStorage = 61_440L + (prediction is { } setup ? 64L + 2L * setup.RowBytes : 0);
        if (hex || ascii85) budget.Storage(96, begin);
        if (flate)
        {
            FlateContentCursor.CheckHost(budget, begin);
            if (length < 2) throw budget.Malformed(begin);
            var cmf = lexer.At(begin); var flags = lexer.At(begin + 1);
            if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0)
                throw budget.Malformed(begin);
            if ((flags & 32) != 0)
                throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: begin);
            budget.Storage(codecStorage, begin);
        }
        Exception? primary = null;
        try
        {
        if (chained)
        {
            var count = chain!.Items.Count;
            var kindsStorage = 64L + 65L * count;
            budget.Storage(kindsStorage, begin); chainStorage = kindsStorage;
            var kinds = new byte[count];
            var predictions = new TiffPrediction?[count];
            FillChainSetup(chain, parameters, begin, kinds, predictions, out var natives, out var rows);
            if (natives != 0) FlateContentCursor.CheckHost(budget, begin);
            var storage = checked(FilterChainContentCursor.Storage(count, natives) + rows);
            budget.Storage(storage, begin); chainStorage += storage;
            chainCursor = new FilterChainContentCursor(budget, lexer, begin, length,
                budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, kinds, predictions);
        }
        if (flate)
            cursor = new FlateContentCursor(budget, lexer, begin, length,
                budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes, prediction);
        if (hex)
            hexCursor = new AsciiHexContentCursor(budget, lexer, begin, length,
                budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
        if (ascii85)
            ascii85Cursor = new Ascii85ContentCursor(budget, lexer, begin, length,
                budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes);
        for (var range = 0; range < rangeCount; range++)
        {
        budget.Work(1, origin);
        var first = ranges is null ? 0 : RangeInteger(range * 2);
        var rangeEntries = ranges is null ? size : RangeInteger(range * 2 + 1);
        for (long at = 0; at < rangeEntries; at++)
        {
            var number = first + at;
            budget.Work(1, origin);
            var kind = typeWidth == 0 ? 1 : 0;
            for (long i = 0; i < typeWidth; i++)
            {
                var next = Byte();
                kind = kind != 0 || next > 2 ? 3 : next;
            }
            if (kind == 2)
            {
                if (generationWidth == 0) throw budget.Unsupported(origin);
                var streamObject = Field(offsetWidth, long.MaxValue, 0);
                var memberIndex = Field(generationWidth, long.MaxValue, 0);
                if (streamObject == 0 || number == objectNumber) throw budget.Malformed(origin);
                budget.Storage(160, origin);
                // This payload names an object stream, never a file position.
                section.Add(number, new(streamObject, 0, EntryKind.Compressed, memberIndex));
                continue;
            }
            if (kind == 3)
            {
                for (long i = 0; i < offsetWidth; i++) Byte();
                for (long i = 0; i < generationWidth; i++) Byte();
                if (number == objectNumber) throw budget.Malformed(origin);
                budget.Storage(160, origin);
                section.Add(number, new(0, 0, EntryKind.Null));
                continue;
            }
            if (kind == 0 && generationWidth == 0) throw budget.Unsupported(origin);
            var target = Field(offsetWidth, kind == 0 ? size - 1 : tail - 1, 0);
            var entryGeneration = XrefStreamGeneration(number, kind, generationWidth, Field(generationWidth, 65535, 0));
            if (kind == 1 && target <= 0) throw budget.Malformed(origin);
            if (number == objectNumber && (kind != 1 || target != origin || entryGeneration != generation))
                throw budget.Malformed(origin);
            budget.Storage(160, origin);
            section.Add(number, new(target, (int)entryGeneration, kind == 1 ? EntryKind.Ordinary : EntryKind.Free));
        }
        }
        if (cursor is not null)
        {
            if (prediction is null) cursor.RequirePlainExactEnd();
            else cursor.RequirePredictedExactEnd();
        }
        if (hexCursor is not null) hexCursor.RequireExactEnd();
        if (ascii85Cursor is not null) ascii85Cursor.RequireExactEnd();
        if (chainCursor is not null) chainCursor.RequireExactEnd();
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (cursor is not null)
                {
                    lifetimeContentBytes += cursor.Accepted;
                    try { cursor.Dispose(); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                    }
                }
                if (hexCursor is not null)
                {
                    lifetimeContentBytes += hexCursor.Accepted;
                    hexCursor.Dispose();
                }
                if (ascii85Cursor is not null)
                {
                    lifetimeContentBytes += ascii85Cursor.Accepted;
                    ascii85Cursor.Dispose();
                }
                if (chainCursor is not null)
                {
                    lifetimeContentBytes += chainCursor.Accepted;
                    try { chainCursor.Dispose(); }
                    catch (Exception) when (primary is not null)
                    {
                        try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { }
                    }
                }
            }
            finally
            {
                if (flate) budget.ReleaseStorage(codecStorage);
                if (hex || ascii85) budget.ReleaseStorage(96);
                if (chainStorage != 0) budget.ReleaseStorage(chainStorage);
            }
        }
        highest = lastObject;
        budget.Work(1, origin);
        if (!section.TryGetValue(objectNumber, out var self) || self.Kind != EntryKind.Ordinary
            || self.Offset != origin || self.Generation != generation) throw budget.Malformed(origin);
        lexer.Position = dataEnd;
        if (lexer.At(lexer.Position) == 10) lexer.Position++;
        else if (lexer.At(lexer.Position) == 13)
        {
            lexer.Position++;
            if (lexer.At(lexer.Position) == 10) lexer.Position++;
        }
        for (var i = 0; i < 9; i++)
            if (lexer.At(lexer.Position + i) != "endstream"[i]) throw budget.Malformed(origin);
        Expect("endstream"); Expect("endobj");
        if (!retainEndObject) lexer.Position = tail;
        return dictionary;

        long Field(long width, long maximum, long defaultValue)
        {
            long value = defaultValue;
            for (long i = 0; i < width; i++)
            {
                var next = Byte();
                if (value > maximum / 256 || value == maximum / 256 && next > maximum % 256)
                    throw budget.Malformed(origin);
                value = value * 256 + next;
            }
            return value;
        }

        int Byte()
        {
            budget.Work(1, origin);
            int next;
            if (cursor is not null) next = cursor.ReadByte();
            else if (hexCursor is not null) next = hexCursor.ReadByte();
            else if (ascii85Cursor is not null) next = ascii85Cursor.ReadByte();
            else if (chainCursor is not null) next = chainCursor.ReadByte();
            else
            {
                if (position >= dataEnd) throw budget.Malformed(origin);
                next = lexer.At(position);
                if (next < 0) throw budget.Malformed(position);
                budget.AcceptDecoded(1, position);
                lifetimeContentBytes++;
                position++;
            }
            if (next < 0) throw budget.Malformed(origin);
            return next;
        }

        long RangeInteger(int at)
        {
            budget.Work(1, origin);
            return ranges!.Items[at] is Number { Integer: >= 0 } number
                ? number.Integer.Value : throw budget.Malformed(origin);
        }
    }

    private static long XrefStreamGeneration(long number, int kind, long width, long generation)
        // MuPDF writes the free object-zero sentinel as 0xFF when the field is one byte wide.
        => number == 0 && kind == 0 && width == 1 && generation == byte.MaxValue ? ushort.MaxValue : generation;

    private void AllowedXrefSection(Dictionary dictionary, out Value? previous, params string[] keys)
    {
        previous = null;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            // Retain the existing standalone key order and work before adding Prev.
            if (keys.Any(key => Matches(pair.Key, key))) continue;
            if (Matches(pair.Key, "Prev")) { previous = pair.Value; continue; }
            if (Matches(pair.Key, "Metadata"))
                throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-022");
            throw budget.Unsupported();
        }
    }
}

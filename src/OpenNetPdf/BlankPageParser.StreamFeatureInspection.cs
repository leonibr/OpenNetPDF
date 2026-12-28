namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // A missing compressed header is different from malformed syntax. Only the
    // established compressed-object resolver's unsupported-codec/profile result
    // can enter this path; ordinary stream payloads are never decoded here.
    private sealed class FeatureHeaderUnavailable(long number) : Exception
    {
        internal long Number { get; } = number;
    }

    internal async ValueTask<PdfStreamFeatureInspection> InspectFeatures(
        PdfStreamFeatureInspectionOptions options, bool asynchronous)
    {
        if(budget.Security is not null)await InspectEdition(asynchronous).ConfigureAwait(false);
        budget.Storage(1024); // Coordinator, enumerators, unresolved-set header.
        var result = new FeatureResultBudget(budget, options.MaxResultBytes);
        result.Admit(256); // Live report-vector headers and result accounting state.
        var streams = new FeatureRecords<PdfStreamFeatureDeclaration>(result);
        var extensions = new FeatureRecords<PdfExtensionDeclaration>(result);
        var unresolved = new HashSet<long>();
        var filterComplete = true;
        var extensionComplete = true;
        try
        {
            // Iteration borrows the effective index; no dense /Size allocation.
            if (asynchronous && asyncLookup is not null)
            {
                foreach (var pair in asyncLookup)
                    await InspectObject(pair.Key, pair.Value.Value).ConfigureAwait(false);
            }
            else
            {
                foreach (var pair in index)
                    await InspectObject(pair.Key, pair.Value).ConfigureAwait(false);
            }

            var root = RequiredReference(revisionTrailer, "Root");
            try
            {
                var catalog = RequireDictionary(await FeatureValue(root, asynchronous).ConfigureAwait(false));
                RequireName(catalog, "Type", "Catalog");
                var catalogVersion = (HeaderVersion.Major, HeaderVersion.Minor);
                if (TryGet(catalog, "Version", out var version) && version is not Null)
                {
                    if (version is not Name name) throw FeatureMalformed("PDF-006");
                    catalogVersion = FeatureVersion(name.Bytes);
                }
                if (TryGet(catalog, "Extensions", out var declared) && declared is not Null)
                {
                    if (declared is not Dictionary table || table.Items.Count == 0)
                        throw FeatureMalformed("PDF-006");
                    FeatureType(table, "Extensions");
                    long? anchor = RevisionEntry(root.Object, asynchronous, out var rootEntry)
                        && rootEntry.Kind == EntryKind.Ordinary ? rootEntry.Offset : null;
                    foreach (var pair in table.Items)
                    {
                        budget.Work(1, anchor);
                        if (Matches(pair.Key, "Type")) continue;
                        if (pair.Key.Length == 0 || pair.Value is not Dictionary developer || developer.Items.Count == 0)
                            throw FeatureMalformed("PDF-006", anchor);
                        FeatureType(developer, "DeveloperExtensions");
                        foreach (var field in developer.Items)
                        {
                            budget.Work(1, anchor);
                            if (!Matches(field.Key, "Type") && !Matches(field.Key, "BaseVersion")
                                && !Matches(field.Key, "ExtensionLevel")) throw FeatureUnsupported("PDF-006", anchor);
                        }
                        if (!TryGet(developer, "BaseVersion", out var baseValue) || baseValue is not Name baseName
                            || !TryGet(developer, "ExtensionLevel", out var levelValue)
                            || levelValue is not Number { Integer: { } level }) throw FeatureMalformed("PDF-006", anchor);
                        var baseVersion = FeatureVersion(baseName.Bytes);
                        if (FeatureVersionAfter(baseVersion, (HeaderVersion.Major, HeaderVersion.Minor)) || FeatureVersionAfter(baseVersion, catalogVersion))
                            throw FeatureMalformed("PDF-006", anchor);
                        if (extensions.Count >= options.MaxExtensions) throw budget.Limit("MaxExtensions", anchor);
                        result.Admit(checked(128L + FeatureResultBudget.Bytes(pair.Key.Length)), anchor);
                        budget.Work(pair.Key.Length + 1L, anchor);
                        extensions.Add(new PdfExtensionDeclaration(pair.Key, baseVersion.Major,
                            baseVersion.Minor, level, anchor));
                    }
                    if (extensions.Count == 0) throw FeatureMalformed("PDF-006", anchor);
                }
                // First establish declaration consistency; an otherwise coherent
                // edition outside this profile is unsupported, not corruption.
                if (FeatureVersionAfter(catalogVersion, (1, 7))) throw FeatureUnsupported("PDF-006");
            }
            catch (FeatureHeaderUnavailable unavailable)
            {
                extensionComplete = false;
                MarkUnresolved(unavailable.Number);
            }

            if (options.RequireComplete && !filterComplete) throw FeatureUnsupported("PDF-002");
            if (options.RequireComplete && !extensionComplete) throw FeatureUnsupported("PDF-006");
            // Public constructors clone arrays. Admit both staging arrays and all
            // final snapshots/wrappers while parser/index storage is still live.
            result.Admit(checked(128L + FeatureResultBudget.References(streams.Count)
                + FeatureResultBudget.References(extensions.Count)));
            budget.Work(streams.Count + (long)extensions.Count + 1);
            return new PdfStreamFeatureInspection(streams.Span, extensions.Span,
                filterComplete, extensionComplete, unresolved.Count);
        }
        finally
        {
            streams.Clear(); extensions.Clear(); unresolved.Clear();
        }

        async ValueTask InspectObject(long number, Entry entry)
        {
            budget.Work(1);
            if (number == 0 || entry.Kind is EntryKind.Free or EntryKind.Null) return;
            // PDF object-stream members cannot themselves be streams. Their
            // dictionaries are resolved only for a requested Catalog/header field.
            if (entry.Kind == EntryKind.Compressed) return;
            budget.Storage(64, entry.Offset);
            var reference = new Reference(number, entry.Generation);
            var reportCheckpoint = result.Held;
            try
            {
                var header = await FeatureObject(reference, entry, asynchronous).ConfigureAwait(false);
                if (!header.Stream) return;
                if (streams.Count >= options.MaxStreams) throw budget.Limit("MaxStreams", entry.Offset);
                var dictionary = RequireDictionary(header.Value);
                Value? filters = null;
                if (TryGet(dictionary, "Filter", out var filterValue))
                    filters = await FeatureValue(filterValue, asynchronous).ConfigureAwait(false);
                Value? parameters = null;
                if (TryGet(dictionary, "DecodeParms", out var parameterValue))
                    parameters = await FeatureValue(parameterValue, asynchronous).ConfigureAwait(false);
                var count = filters switch { null or Null => 0, Name => 1, Array array => array.Items.Count,
                    _ => throw FeatureMalformed("PDF-002", entry.Offset) };
                if (count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", entry.Offset);
                if (filters is Array && parameters is not null and not Null
                    && (parameters is not Array alignedSlots || alignedSlots.Items.Count != count))
                    throw FeatureMalformed("PDF-002", entry.Offset);
                if (filters is not Array && parameters is Array) throw FeatureMalformed("PDF-002", entry.Offset);
                if (filters is null or Null && parameters is not null and not Null) throw FeatureMalformed("PDF-002", entry.Offset);
                // One temporary and one immutable array plus record/wrapper.
                var temporary = FeatureResultBudget.References(count);
                result.Admit(checked(128L + 2 * temporary), entry.Offset);
                budget.Work(count, entry.Offset);
                var stages = new PdfStreamFilterStage[count];
                try
                {
                    for (var i = 0; i < count; i++)
                    {
                        var value = filters is Array chain ? chain.Items[i] : filters!;
                        if (await FeatureValue(value, asynchronous).ConfigureAwait(false) is not Name name)
                            throw FeatureMalformed("PDF-002", entry.Offset);
                        var parameter = parameters is Array parameterSlots ? parameterSlots.Items[i] : parameters;
                        if (parameter is not null) parameter = await FeatureValue(parameter, asynchronous).ConfigureAwait(false);
                        // The inventory records presence, not parameter semantics.
                        result.Admit(checked(128L + FeatureResultBudget.Bytes(name.Bytes.Length)), entry.Offset);
                        budget.Work(name.Bytes.Length + 1L, entry.Offset);
                        stages[i] = new PdfStreamFilterStage(name.Bytes, parameter is not null and not Null,
                            FeatureCapability(name));
                    }
                    streams.Add(new PdfStreamFeatureDeclaration(number, entry.Generation, entry.Offset, stages));
                }
                finally { System.Array.Clear(stages); result.Release(temporary); }
            }
            catch (FeatureHeaderUnavailable)
            {
                // No record was published for this header; staged immutable
                // objects have been detached by the inner finally.
                result.Restore(reportCheckpoint);
                filterComplete = false;
                MarkUnresolved(number);
            }
        }

        void MarkUnresolved(long number)
        {
            budget.Work(1);
            if (unresolved.Contains(number)) return;
            budget.Storage(160);
            unresolved.Add(number);
        }
    }

    private async ValueTask<Value> FeatureValue(Value value, bool asynchronous)
    {
        if (value is not Reference reference) return value;
        budget.Work(1);
        if (!RevisionEntry(reference.Object, asynchronous, out var entry)
            || entry.Generation != reference.Generation || entry.Kind is EntryKind.Free or EntryKind.Null)
            throw FeatureMalformed("PDF-002");
        try { return await RevisionResolve(reference, 0, asynchronous).ConfigureAwait(false); }
        catch (PdfException error) when (entry.Kind == EntryKind.Compressed
            && error.FeatureId != "PDF-050" && error.Code == "UnsupportedFeature" && !error.Data.Contains("PdfLibrary.CleanupFailed"))
        { throw new FeatureHeaderUnavailable(reference.Object); }
    }

    private async ValueTask<(Value Value, bool Stream, long EndPosition)> FeatureObject(Reference reference, Entry entry, bool asynchronous)
    {
        budget.Storage(512, entry.Offset);
        if (asynchronous)
        {
            var input = asyncLexer!;
            var saved = input.Position; var end = input.End;
            try
            {
                input.Position = entry.Offset; input.End = AsyncObjectEnd(reference.Object);
                if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                    || Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Generation) throw budget.Malformed(entry.Offset);
                await ExpectAsync("obj").ConfigureAwait(false);
                var value = await ReadValueAsync(0).ConfigureAwait(false);
                var token = await input.NextAsync().ConfigureAwait(false);
                if (token.Text == "endobj") return (value, false, input.Position);
                if (token.Text != "stream" || value is not Dictionary dictionary) throw budget.Malformed(token.Offset);
                var length = await FeatureLength(dictionary, asynchronous).ConfigureAwait(false);
                var start = input.Position;
                var first = await input.AtAsync(start).ConfigureAwait(false);
                if (first == 10) start++;
                else if (first == 13 && await input.AtAsync(start + 1).ConfigureAwait(false) == 10) start += 2;
                else throw budget.Malformed(start);
                if (start > input.End || length > input.End - start) throw budget.Malformed(start);
                input.Position = start + length;
                first = await input.AtAsync(input.Position).ConfigureAwait(false);
                if (first == 10) input.Position++;
                else if (first == 13)
                { input.Position++; if (await input.AtAsync(input.Position).ConfigureAwait(false) == 10) input.Position++; }
                await ExpectAsync("endstream").ConfigureAwait(false); await ExpectAsync("endobj").ConfigureAwait(false);
                return (value, true, input.Position);
            }
            finally { input.Position = saved; input.End = end; budget.ReleaseStorage(512); }
        }
        else
        {
            var saved = lexer.Position; var end = lexer.End;
            try
            {
                lexer.Position = entry.Offset; lexer.End = historicalSections is null ? eof : HistoricalObjectEnd(reference.Object);
                if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != reference.Generation)
                    throw budget.Malformed(entry.Offset);
                Expect("obj"); var value = ReadValue(0); var token = lexer.Next();
                if (token.Text == "endobj") return (value, false, lexer.Position);
                if (token.Text != "stream" || value is not Dictionary dictionary) throw budget.Malformed(token.Offset);
                var length = await FeatureLength(dictionary, asynchronous).ConfigureAwait(false);
                var start = lexer.Position;
                if (lexer.At(start) == 10) start++;
                else if (lexer.At(start) == 13 && lexer.At(start + 1) == 10) start += 2;
                else throw budget.Malformed(start);
                if (start > lexer.End || length > lexer.End - start) throw budget.Malformed(start);
                lexer.Position = start + length;
                if (lexer.At(lexer.Position) == 10) lexer.Position++;
                else if (lexer.At(lexer.Position) == 13)
                { lexer.Position++; if (lexer.At(lexer.Position) == 10) lexer.Position++; }
                Expect("endstream"); Expect("endobj"); return (value, true, lexer.Position);
            }
            finally { lexer.Position = saved; lexer.End = end; budget.ReleaseStorage(512); }
        }
    }

    private async ValueTask<long> FeatureLength(Dictionary dictionary, bool asynchronous)
    {
        var value = await FeatureValue(Required(dictionary, "Length"), asynchronous).ConfigureAwait(false);
        return value is Number { Integer: >= 0 } number ? number.Integer.Value : throw FeatureMalformed("PDF-002");
    }

    private PdfStreamFilterCapability FeatureCapability(Name name)
    {
        if (Matches(name.Bytes, "ASCIIHexDecode") || Matches(name.Bytes, "ASCII85Decode")
            || Matches(name.Bytes, "FlateDecode") || Matches(name.Bytes, "RunLengthDecode")
            || Matches(name.Bytes, "LZWDecode")) return PdfStreamFilterCapability.GeneralDecoder;
        return Matches(name.Bytes, "DCTDecode") ? PdfStreamFilterCapability.StructuredImageOnly : PdfStreamFilterCapability.Undecoded;
    }

    private void FeatureType(Dictionary dictionary, string expected)
    {
        if (!TryGet(dictionary, "Type", out var value)) return;
        if (value is not Name name || !Matches(name.Bytes, expected)) throw FeatureMalformed("PDF-006");
    }

    private (int Major, int Minor) FeatureVersion(byte[] bytes)
    {
        var major = 0; var minor = 0; var dot = false; var digits = 0;
        foreach (var value in bytes)
        {
            budget.Work(1);
            if (value == '.' && !dot && digits > 0) { dot = true; digits = 0; continue; }
            if (value is < (byte)'0' or > (byte)'9') throw FeatureMalformed("PDF-006");
            var current = dot ? minor : major;
            if (current > (int.MaxValue - (value - '0')) / 10) throw FeatureMalformed("PDF-006");
            current = current * 10 + value - '0';
            if (dot) minor = current; else major = current;
            digits++;
        }
        if (!dot || digits == 0) throw FeatureMalformed("PDF-006");
        return (major, minor);
    }

    private static bool FeatureVersionAfter((int Major, int Minor) value, (int Major, int Minor) maximum)
        => value.Major > maximum.Major || value.Major == maximum.Major && value.Minor > maximum.Minor;

    private PdfException FeatureMalformed(string feature, long? offset = null)
        => new("MalformedInput", budget.OperationName, featureId: feature, sourceOffset: offset);
    private PdfException FeatureUnsupported(string feature, long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: feature, sourceOffset: offset);

    private sealed class FeatureResultBudget(ReaderBudget owner, long maximum)
    {
        private long held;
        internal long Held => held;
        internal void Admit(long bytes, long? offset = null)
        {
            owner.Check(offset);
            if (bytes > maximum - held) throw owner.Limit("MaxResultBytes", offset);
            owner.Storage(bytes, offset); held += bytes;
        }
        internal void Release(long bytes) { owner.ReleaseStorage(bytes); held -= bytes; }
        internal void Restore(long checkpoint) => Release(held - checkpoint);
        internal void Work(long amount) => owner.Work(amount);
        internal static long Bytes(int length) => checked((32L + length + 7) & ~7L);
        internal static long References(int count) => checked(32L + 8L * count);
    }

    private sealed class FeatureRecords<T>(FeatureResultBudget result) where T : class
    {
        private T[] items = [];
        internal int Count { get; private set; }
        internal ReadOnlySpan<T> Span => items.AsSpan(0, Count);
        internal void Add(T item)
        {
            if (Count == items.Length)
            {
                var capacity = (int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * items.Length));
                if (capacity <= Count) throw new InvalidOperationException("Inspection collection capacity exhausted.");
                var storage = FeatureResultBudget.References(capacity);
                result.Admit(storage); result.Work(capacity + (long)Count);
                var next = new T[capacity];
                for (var i = 0; i < Count; i++) next[i] = items[i];
                var oldStorage = items.Length == 0 ? 0 : FeatureResultBudget.References(items.Length);
                items = next;
                if (oldStorage != 0) result.Release(oldStorage);
            }
            items[Count++] = item;
        }
        internal void Clear() { System.Array.Clear(items); items = []; Count = 0; }
    }
}

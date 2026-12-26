namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool encounteredPredictor16, encounteredModernIndex;
    internal PdfVersion HeaderVersion { get; private set; }
    internal PdfVersionInfo? VersionInfo { get; private set; }

    private PdfException EditionMalformed(long? offset = null)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-006", sourceOffset: offset);
    private PdfException EditionUnsupported(long? offset = null)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-006", sourceOffset: offset);

    private void ReadEditionHeader()
    {
        var pending = ReadEditionHeaderCore(false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous header read suspended.");
        pending.GetAwaiter().GetResult();
    }
    private ValueTask ReadEditionHeaderAsync() => ReadEditionHeaderCore(true);
    private async ValueTask ReadEditionHeaderCore(bool asynchronous)
    {
        for (var i = 0; i < 5; i++)
            if (await At(i).ConfigureAwait(false) != "%PDF-"[i]) throw EditionMalformed(i);
        var position = 5L;
        var major = await Component().ConfigureAwait(false);
        if (await At(position++).ConfigureAwait(false) != '.') throw EditionMalformed(position - 1);
        var minor = await Component().ConfigureAwait(false);
        if (await At(position).ConfigureAwait(false) is not (10 or 13)) throw EditionMalformed(position);
        HeaderVersion = new(major, minor);
        if (Recovery is not null && HeaderVersion != new PdfVersion(1, 7))
            throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant, 5);

        ValueTask<int> At(long offset) => asynchronous ? asyncLexer!.AtAsync(offset) : ValueTask.FromResult(lexer.At(offset));
        async ValueTask<int> Component()
        {
            var number = 0; var digits = 0;
            while (await At(position).ConfigureAwait(false) is >= '0' and <= '9')
            {
                if (++digits > budget.Limits.MaxTokenBytes) throw budget.Limit("MaxTokenBytes", position);
                var digit = await At(position++).ConfigureAwait(false) - '0';
                if (number > (int.MaxValue - digit) / 10) throw EditionMalformed(position - 1);
                number = number * 10 + digit;
            }
            if (digits == 0) throw EditionMalformed(position);
            return number;
        }
    }

    private PdfVersionInfo CatalogEdition(Dictionary catalog)
    {
        PdfVersion? version = null;
        if (TryGet(catalog, "Version", out var value) && value is not Null)
        {
            if (value is not Name name) throw EditionMalformed();
            var parsed = FeatureVersion(name.Bytes); version = new(parsed.Major, parsed.Minor);
        }
        budget.Storage(128); budget.Work(1);
        return budget.SourceVersionInfo = VersionInfo = new(HeaderVersion, version, true,
            TryGet(catalog, "Extensions", out var extensions) && extensions is not Null);
    }

    private void AdmitEdition(Dictionary catalog)
    {
        var facts = CatalogEdition(catalog);
        if (!facts.EditionProfileImplemented) throw EditionUnsupported();
        if (facts.EffectiveVersion!.Value.Minor < 5)
        {
            if (revisionStream || revisionHybrid || encounteredModernIndex || encounteredPredictor16) throw EditionUnsupported();
            foreach (var pair in index)
            {
                budget.Work(1);
                if (pair.Value.Kind == EntryKind.Compressed) throw EditionUnsupported(pair.Value.Offset);
            }
        }
    }

    private void RequireEdition(int minor, long? offset = null)
    {
        if (VersionInfo?.EffectiveVersion is { Major: 1 } current && current.Minor < minor)
            throw EditionUnsupported(offset);
    }

    private sealed record EditionFrame(Value Value, int Depth, bool Prediction, EditionFrame? Next);
    private async ValueTask PreflightEditionResources(Value? resources, Value? contents, bool asynchronous)
    {
        if (VersionInfo?.EffectiveVersion is not { Major: 1, Minor: < 6 }) return;
        budget.Storage(256);
        var visited = new HashSet<(long Object, bool Prediction)>();
        EditionFrame? frames = null;
        try
        {
            if (resources is not null) Push(resources, 0, false);
            if (contents is not null) Push(contents, 0, false);
            while (frames is { } frame)
            {
                frames = frame.Next;
                try
                {
                    budget.Work(1);
                    var value = frame.Value; var depth = frame.Depth; var prediction = frame.Prediction;
                    if (value is Reference reference)
                    {
                        var identity = (reference.Object, prediction);
                        if (visited.Contains(identity)) continue;
                        budget.Storage(96); visited.Add(identity);
                        if (!RevisionEntry(reference.Object, asynchronous, out var entry) || entry.Generation != reference.Generation
                            || entry.Kind is EntryKind.Free or EntryKind.Null) throw budget.Malformed();
                        if (entry.Kind == EntryKind.Compressed)
                        {
                            RequireEdition(5);
                            // A compressed member is a value, not an ordinary obj
                            // header or stream. Use the existing bounded resolver.
                            Push(await RevisionResolve(reference, 0, asynchronous).ConfigureAwait(false), depth + 1, prediction);
                        }
                        else
                        {
                            var header = await FeatureObject(reference, entry, asynchronous).ConfigureAwait(false);
                            Push(header.Value, depth + 1, prediction);
                        }
                    }
                    else if (value is Dictionary dictionary)
                    {
                        foreach (var pair in dictionary.Items)
                        {
                            budget.Work(1);
                            if (Matches(pair.Key, "Subtype") && pair.Value is Name fontSubtype && Matches(fontSubtype.Bytes, "OpenType")) RequireEdition(6);
                            if (VersionInfo?.EffectiveVersion is { Minor: < 5 } && prediction && Matches(pair.Key, "BitsPerComponent"))
                            {
                                var bits = pair.Value is Reference bitsReference
                                    ? await RevisionResolve(bitsReference, 0, asynchronous).ConfigureAwait(false) : pair.Value;
                                if (bits is Number { Integer: 16 }) throw EditionUnsupported();
                            }
                            Push(pair.Value, depth + 1, prediction || Matches(pair.Key, "DecodeParms"));
                        }
                    }
                    else if (value is Array array)
                        foreach (var item in array.Items) Push(item, depth + 1, prediction);
                }
                finally { budget.ReleaseStorage(128); }
            }
        }
        finally
        {
            while (frames is not null) { frames = frames.Next; budget.ReleaseStorage(128); }
            visited.Clear();
        }
        void Push(Value value, int depth, bool prediction)
        {
            budget.Work(1);
            if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth");
            budget.Storage(128); frames = new(value, depth, prediction, frames);
        }
    }

    internal async ValueTask<PdfVersionInfo> InspectEdition(bool asynchronous)
    {
        if (HeaderVersion.Major is not (1 or 2) || HeaderVersion.Major == 1 && HeaderVersion.Minor > 7
            || HeaderVersion.Major == 2 && HeaderVersion.Minor != 0)
        {
            budget.Storage(128);
            return new(HeaderVersion, null, false, null);
        }
        var root = RequiredReference(revisionTrailer, "Root");
        var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
        RequireName(catalog, "Type", "Catalog");
        if(budget.Security is not null){AdmitEdition(catalog);RefuseUnknownExtensions(catalog);}
        return CatalogEdition(catalog);
    }

    internal async ValueTask<PdfDocumentInfoInspection> InspectInfo(bool asynchronous)
    {
        var version = await InspectEdition(asynchronous).ConfigureAwait(false);
        if (version.EffectiveVersion is not { } effective || !(version.EditionProfileImplemented || effective == new PdfVersion(2, 0)))
            throw EditionUnsupported();
        var catalog = RequireDictionary(await RevisionResolve(RequiredReference(revisionTrailer, "Root"), 0, asynchronous).ConfigureAwait(false));
        RefuseUnknownExtensions(catalog);
        Allowed(catalog, "Type", "Pages", "Version", "Extensions", "Metadata", "OutputIntents", "Dests", "Names", "Outlines", "PageLabels", "OpenAction", "AA", "URI", "Collection", "AF", "AFRelationship");
        RequiredReference(catalog, "Pages");
        var metadata = TryGet(catalog, "Metadata", out var metadataValue) && metadataValue is not Null;
        if (metadata)
        {
            if (metadataValue is not Reference metadataReference || !RevisionEntry(metadataReference.Object, asynchronous, out var metadataEntry)
                || metadataEntry.Kind != EntryKind.Ordinary || metadataEntry.Generation != metadataReference.Generation) throw EditionMalformed();
            var header = await FeatureObject(metadataReference, metadataEntry, asynchronous).ConfigureAwait(false);
            if (!header.Stream) throw EditionMalformed();
        }
        PdfDocumentInfo? info = null;
        if (TryGet(revisionTrailer, "Info", out var value) && value is not Null)
        {
            if (value is not Reference reference) throw EditionMalformed();
            if (RevisionEntry(reference.Object, asynchronous, out var entry) && entry.Generation == reference.Generation
                && entry.Kind is EntryKind.Ordinary or EntryKind.Compressed)
                info = ReadInfo(RequireDictionary(await ResolveInfoReferenceAsync(reference, asynchronous).ConfigureAwait(false)), out _);
        }
        budget.Storage(128); return new(version, info, metadata);
    }
    private int InfoScalar(byte[] bytes, ref int cursor, bool utf8)
    {
        int scalar;
        if (!utf8)
        {
            scalar = InfoUtf16Unit(bytes, ref cursor);
            if (scalar is >= 0xd800 and <= 0xdbff)
            {
                var second = InfoUtf16Unit(bytes, ref cursor);
                if (second is < 0xdc00 or > 0xdfff) throw EditionMalformed();
                scalar = 0x10000 + ((scalar - 0xd800) << 10) + second - 0xdc00;
            }
            else if (scalar is >= 0xdc00 and <= 0xdfff) throw EditionMalformed();
        }
        else
        {
            budget.Work(1);
            if (cursor >= bytes.Length) throw EditionMalformed();
            var first = bytes[cursor++];
            if (first < 0x80) scalar = first;
            else
            {
                int following, minimum;
                if (first is >= 0xc2 and <= 0xdf) { scalar = first & 31; following = 1; minimum = 0x80; }
                else if (first is >= 0xe0 and <= 0xef) { scalar = first & 15; following = 2; minimum = 0x800; }
                else if (first is >= 0xf0 and <= 0xf4) { scalar = first & 7; following = 3; minimum = 0x10000; }
                else throw EditionMalformed();
                for (var i = 0; i < following; i++)
                {
                    budget.Work(1);
                    if (cursor >= bytes.Length || (bytes[cursor] & 0xc0) != 0x80) throw EditionMalformed();
                    scalar = (scalar << 6) | (bytes[cursor++] & 63);
                }
                if (scalar < minimum || scalar > 0x10ffff || scalar is >= 0xd800 and <= 0xdfff) throw EditionMalformed();
            }
        }
        if (scalar == 0x1b) throw EditionUnsupported();
        return scalar;

    }

    private int InfoUtf16Unit(byte[] bytes, ref int cursor)
    {
        budget.Work(2);
        if (cursor > bytes.Length - 2) throw EditionMalformed();
        var unit = (bytes[cursor] << 8) | bytes[cursor + 1]; cursor += 2; return unit;
    }

    private Value ResolveInfoReference(Reference reference)
    {
        var saved = budget.InfoEncodedRemaining;
        budget.InfoEncodedRemaining = budget.Limits.MaxDocumentInfoBytes;
        try { return Resolve(reference, 0); }
        finally { budget.InfoEncodedRemaining = saved; }
    }
    private async ValueTask<Value> ResolveInfoReferenceAsync(Reference reference, bool asynchronous = true)
    {
        var saved = budget.InfoEncodedRemaining;
        budget.InfoEncodedRemaining = budget.Limits.MaxDocumentInfoBytes;
        try { return await RevisionResolve(reference, 0, asynchronous).ConfigureAwait(false); }
        finally { budget.InfoEncodedRemaining = saved; }
    }

}

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Inspect ordinary filter declarations without activating a decoder or
    // allocating embedded-file bytes. Imported dictionaries remain untouched.
    private async ValueTask ReadSourceAttachmentFilters(Dictionary dictionary, long origin, bool asynchronous)
    {
        const long scratch = 2048;
        budget.Storage(scratch, origin);
        Value? filter = null, parameters = null, slot = null;
        Array? filters = null, slots = null;
        Name? scalar = null, stage = null;
        try
        {
            budget.Work(1, origin);
            if (TryGet(dictionary, "Filter", out var rawFilter))
                filter = asynchronous ? await PatternResolveAsync(rawFilter).ConfigureAwait(false) : PatternResolve(rawFilter);
            if (TryGet(dictionary, "DecodeParms", out var rawParameters))
                parameters = asynchronous ? await PatternResolveAsync(rawParameters).ConfigureAwait(false) : PatternResolve(rawParameters);
            if (filter is null or Null)
            {
                if (parameters is not null and not Null and not Dictionary) throw AttachmentFilterMalformed(origin);
                if (parameters is not null and not Null) throw AttachmentFilterUnsupported(origin);
                return;
            }
            if (filter is Name name) scalar = name;
            else filters = filter as Array ?? throw AttachmentFilterMalformed(origin);
            var count = filters?.Items.Count ?? 1;
            if (count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
            if (parameters is not null and not Null)
            {
                if (filters is null)
                {
                    if (parameters is not Dictionary) throw AttachmentFilterMalformed(origin);
                }
                else
                {
                    slots = parameters as Array ?? throw AttachmentFilterMalformed(origin);
                    if (slots.Items.Count != count) throw AttachmentFilterMalformed(origin);
                }
            }
            for (var i = 0; i < count; i++)
            {
                budget.Work(1, origin);
                if (filters is not null)
                {
                    var resolved = asynchronous
                        ? await PatternResolveAsync(filters.Items[i]).ConfigureAwait(false) : PatternResolve(filters.Items[i]);
                    stage = resolved as Name ?? throw AttachmentFilterMalformed(origin);
                }
                else stage = scalar;
                bool flate = Matches(stage!.Bytes, "FlateDecode"), lzw = Matches(stage.Bytes, "LZWDecode");
                bool runLength = Matches(stage.Bytes, "RunLengthDecode");
                bool ascii = Matches(stage.Bytes, "ASCIIHexDecode") || Matches(stage.Bytes, "ASCII85Decode");
                if (!flate && !lzw && !runLength && !ascii) throw AttachmentFilterUnsupported(origin);
                slot = filters is null ? parameters : slots?.Items[i];
                if (slot is not null)
                    slot = asynchronous ? await PatternResolveAsync(slot).ConfigureAwait(false) : PatternResolve(slot);
                if (slot is null or Null) continue;
                if (slot is not Dictionary parameterDictionary) throw AttachmentFilterMalformed(origin);
                if (ascii) throw AttachmentFilterUnsupported(origin);
                await ReadSourceAttachmentFilterParameters(stage, parameterDictionary, origin, asynchronous, flate, runLength).ConfigureAwait(false);
                slot = null; stage = null;
            }
        }
        catch (PdfException error) when (error.FeatureId != "PDF-050" && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            // Ordinary descriptor helpers retain their PDF-002 diagnostics for
            // other roles. Attachment admission translates only this role.
            var mapped = new PdfException(error.Code, budget.OperationName, error.LimitName,
                "PDF-023", error.SourceOffset ?? origin);
            try { if (error.Data.Contains("PdfLibrary.CleanupFailed")) mapped.Data["PdfLibrary.CleanupFailed"] = true; }
            catch (Exception) { /* Optional context never replaces the primary failure. */ }
            throw mapped;
        }
        finally
        {
            dictionary = null!; filter = parameters = slot = null;
            filters = slots = null; scalar = stage = null;
            budget.ReleaseStorage(scratch);
        }
    }

    private async ValueTask ReadSourceAttachmentFilterParameters(Name filter, Dictionary parameters,
        long origin, bool asynchronous, bool flate, bool runLength)
    {
        // Only the five known scalar parameter keys can enter this private map;
        // unknown null values have the existing Flate/LZW absent semantics.
        const long scratch = 2048;
        budget.Storage(scratch, origin);
        SortedDictionary<byte[], Value>? items = null;
        Dictionary? snapshot = null;
        Value? value = null;
        try
        {
            budget.Work(1, origin);
            if (runLength)
            {
                _ = TryReadManagedFilterParameters(filter, parameters, origin, out _, out _);
                return;
            }
            items = new(parameters.Items.Comparer);
            foreach (var pair in parameters.Items)
            {
                budget.Work(1, origin);
                value = asynchronous ? await PatternResolveAsync(pair.Value).ConfigureAwait(false) : PatternResolve(pair.Value);
                if (value is Null) { value = null; continue; }
                if (!Matches(pair.Key, "Predictor") && !Matches(pair.Key, "Colors")
                    && !Matches(pair.Key, "BitsPerComponent") && !Matches(pair.Key, "Columns")
                    && (flate || !Matches(pair.Key, "EarlyChange"))) throw AttachmentFilterUnsupported(origin);
                budget.Work(128, origin); items.Add(pair.Key, value); value = null;
            }
            snapshot = new(items);
            if (flate) _ = ReadAsyncTiffPrediction(snapshot, origin, allowPng: true);
            else _ = TryReadManagedFilterParameters(filter, snapshot, origin, out _, out _);
        }
        finally
        {
            items?.Clear(); items = null; snapshot = null; value = null;
            filter = null!; parameters = null!;
            budget.ReleaseStorage(scratch);
        }
    }

    private PdfException AttachmentFilterMalformed(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
    private PdfException AttachmentFilterUnsupported(long origin)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
}

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void RefuseUnknownExtensions(Dictionary catalog)
    {
        if (budget.Security is not null)
        {
            int extensionLevel=budget.Security.Info.Revision==5?3:8;
            // ISO32000-1 7.12 requires this entire nested declaration to be
            // direct. Only the selected security extension is admitted here.
            if (HeaderVersion != new PdfVersion(1, 7) || VersionInfo?.EffectiveVersion != new PdfVersion(1, 7)
                || !TryGet(catalog, "Extensions", out var declaration) || declaration is not Dictionary extensions)
                throw EditionUnsupported();
            Dictionary? developer = null;
            foreach (var pair in extensions.Items)
            {
                budget.Work(1);
                if (Matches(pair.Key, "Type") && pair.Value is Name type && Matches(type.Bytes, "Extensions")) continue;
                if (Matches(pair.Key, "ADBE") && pair.Value is Dictionary adbe) { developer = adbe; continue; }
                throw EditionUnsupported();
            }
            if (developer is null) throw EditionUnsupported();
            foreach (var pair in developer.Items)
            {
                budget.Work(1);
                if (Matches(pair.Key, "Type") && pair.Value is Name type && Matches(type.Bytes, "DeveloperExtensions")) continue;
                if (Matches(pair.Key, "BaseVersion") && pair.Value is Name version && Matches(version.Bytes, "1.7")) continue;
                if (Matches(pair.Key, "ExtensionLevel") && pair.Value is Number { Integer: { } actualLevel }&&actualLevel==extensionLevel) continue;
                throw EditionUnsupported();
            }
            if (!TryGet(developer, "BaseVersion", out var basis) || basis is not Name basisName || !Matches(basisName.Bytes, "1.7")
                || !TryGet(developer, "ExtensionLevel", out var level) || level is not Number { Integer: { } selectedLevel }||selectedLevel!=extensionLevel) throw EditionUnsupported();
            return;
        }
        if (TryGet(catalog, "Extensions", out var value) && value is not Null)
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-006");
    }

    internal async ValueTask RefuseRevisionExtensions(bool asynchronous)
    {
        var root = RequiredReference(revisionTrailer!, "Root");
        var catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
        AdmitEdition(catalog);
        RefuseUnknownExtensions(catalog);
    }

    private bool HasManagedFilters(Dictionary dictionary, long origin)
    {
        if (!TryGet(dictionary, "Filter", out var value) || value is Null) return false;
        if (value is Name name) return IsManaged(name);
        if (value is not Array filters) return false;
        foreach (var item in filters.Items)
        {
            budget.Work(1, origin);
            if (item is Name stage && IsManaged(stage)) return true;
        }
        return false;
        bool IsManaged(Name name) => Matches(name.Bytes, "RunLengthDecode") || Matches(name.Bytes, "LZWDecode");
    }

    // Normalize only a private descriptor snapshot, never the retained/imported
    // stream dictionary. The encoded graph keeps its original typed syntax.
    private Dictionary ManagedFilterHeader(Dictionary dictionary, long origin)
    {
        if (!HasManagedFilters(dictionary, origin)) return dictionary;
        var filter = Required(dictionary, "Filter");
        TryGet(dictionary, "DecodeParms", out var parameters);
        if (filter is Name scalar)
        {
            var storage = checked(128L + 96L * dictionary.Items.Count + 160L
                + (parameters is not null and not Null and not Array ? 160L : 0));
            budget.Storage(storage, origin);
            var items = new SortedDictionary<byte[], Value>(dictionary.Items.Comparer);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                items.Add(pair.Key, Matches(pair.Key, "Filter")
                    ? new Array(new List<Value>(1) { scalar })
                    : Matches(pair.Key, "DecodeParms") && parameters is not null and not Null
                        ? (parameters is Array ? parameters : new Array(new List<Value>(1) { parameters }))
                        : pair.Value);
            }
            dictionary = new Dictionary(items);
            filter = Required(dictionary, "Filter");
            TryGet(dictionary, "DecodeParms", out parameters);
        }
        else if (filter is Array { Items.Count: 1 } && parameters is Dictionary directParameters)
        {
            var storage = checked(128L + 96L * dictionary.Items.Count + 160L);
            budget.Storage(storage, origin);
            var items = new SortedDictionary<byte[], Value>(dictionary.Items.Comparer);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                items.Add(pair.Key, Matches(pair.Key, "DecodeParms")
                    ? new Array(new List<Value>(1) { directParameters }) : pair.Value);
            }
            dictionary = new Dictionary(items);
            filter = Required(dictionary, "Filter");
            TryGet(dictionary, "DecodeParms", out parameters);
        }
        var filters = (Array)filter;
        if (filters.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
        if (parameters is not null and not Null
            && (parameters is not Array slots || slots.Items.Count != filters.Items.Count))
            throw ManagedFilterMalformed(origin);
        for (var i = 0; i < filters.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (filters.Items[i] is not Name name) throw ManagedFilterMalformed(origin);
            var slot = parameters is Array aligned ? aligned.Items[i] : null;
            if (slot is not null and not Null and not Dictionary) throw ManagedFilterMalformed(origin);
            _ = TryReadManagedFilterParameters(name, slot, origin, out _, out _);
        }
        return dictionary;
    }

    // Shared by later sync/async descriptor activation. This helper performs no
    // source I/O and does not change the existing Flate parameter profile.
    private bool TryReadManagedFilterParameters(Name name, Value? parameters, long origin,
        out byte kind, out TiffPrediction? prediction)
    {
        prediction = null;
        kind = Matches(name.Bytes, "RunLengthDecode") ? (byte)3
            : Matches(name.Bytes, "LZWDecode") ? (byte)4 : (byte)0;
        if (kind == 0) return false;
        budget.Work(1, origin);
        if (parameters is null or Null) return true;
        if (parameters is not Dictionary dictionary) throw ManagedFilterMalformed(origin);
        if (kind == 3)
        {
            // RunLength has no parameters, including entries with null values.
            if (dictionary.Items.Count != 0) throw ManagedFilterUnsupported(origin);
            return true;
        }

        long predictor = 1, colors = 1, bits = 8, columns = 1;
        var hasRowParameters = false;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if (pair.Value is Null) continue;
            if (Matches(pair.Key, "EarlyChange"))
            {
                if (pair.Value is not Number { Integer: 0 or 1 } early)
                    throw ManagedFilterMalformed(origin);
                kind = early.Integer == 0 ? (byte)5 : (byte)4;
            }
            else if (Matches(pair.Key, "Predictor")) predictor = Positive(pair.Value);
            else if (Matches(pair.Key, "Colors"))
            {
                colors = Positive(pair.Value); hasRowParameters = true;
            }
            else if (Matches(pair.Key, "BitsPerComponent"))
            {
                bits = Positive(pair.Value); hasRowParameters = true;
            }
            else if (Matches(pair.Key, "Columns"))
            {
                columns = Positive(pair.Value); hasRowParameters = true;
            }
            else throw ManagedFilterUnsupported(origin);
        }

        if (predictor == 1 && hasRowParameters || predictor is not (1 or 2 or >= 10 and <= 15))
            throw ManagedFilterUnsupported(origin);
        if (predictor == 1) return true;
        if (bits is not (1 or 2 or 4 or 8 or 16)) throw ManagedFilterMalformed(origin);
        if (bits == 16) { encounteredPredictor16 = true; RequireEdition(5, origin); }
        var maxBits = (long)budget.Limits.MaxPredictorRowBytes * 8;
        if (colors > maxBits / bits || columns > maxBits / bits / colors)
            throw budget.Limit("MaxPredictorRowBytes", origin);
        // The preceding divisions bound these products before multiplication.
        var samples = colors * columns;
        var rowBits = samples * bits;
        var pixelBits = colors * bits;
        prediction = new TiffPrediction((int)bits, colors, samples,
            (int)(rowBits / 8 + (rowBits % 8 == 0 ? 0 : 1)), (int)predictor,
            (int)(pixelBits / 8 + (pixelBits % 8 == 0 ? 0 : 1)));
        return true;

        long Positive(Value value)
        {
            if (value is not Number { Integer: > 0 } number) throw ManagedFilterMalformed(origin);
            return number.Integer.Value;
        }
    }

    private PdfException ManagedFilterMalformed(long origin)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-002", sourceOffset: origin);

    private PdfException ManagedFilterUnsupported(long origin)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-002", sourceOffset: origin);
}

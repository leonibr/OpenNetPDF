namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private int assetPage = -1;
    private bool assetCurrentPage;
    private PdfAssetExtractionOptions assetLimits = null!;
    private object assetOwner = null!;
    private AssetList<AssetResource> assetResources = null!;
    private AssetList<PdfAssetOccurrence> assetOccurrences = null!;
    private int assetMetadataNodes, assetSegments, assetFormInvocations;
    private long assetOrdinal;
    private AssetForm? assetForm;
    private AssetClip? assetClip;
    private AssetGroup? assetGroup;
    private AssetGraphics? assetGraphics;
    private AssetState? assetMaskState;
    private AssetCommand? assetFillCommands, assetColorCommands;
    private AssetCommand? assetStrokeCommands, assetLineCommands;
    private AssetList<PdfAssetMetadata> assetPath = null!;
    private bool assetPendingClip, assetEvenOdd;

    private sealed class AssetResource(Reference? reference, Dictionary? dictionary, long start, long length)
    {
        internal readonly Reference? Reference = reference;
        internal readonly Dictionary? Dictionary = dictionary;
        internal readonly long Start = start, Length = length;
        internal PdfAssetMetadata? Metadata;
        internal PdfAssetImageInfo? Image;
        internal PdfAssetFontInfo? Font;
        internal PdfAssetPathInfo? Path;
        internal Reference? FontPayload;
    }
    private sealed record AssetClip(PdfAssetMetadata Value, AssetClip? Previous, int Count);
    private sealed record AssetGroup(Reference? Reference, Value? Page, AssetGroup? Previous, int Count);
    private sealed record AssetState(Value Value, AssetState? Previous);
    private sealed record AssetCommand(string Operator, Value[] Operands, Dictionary? Resources,
        TextMatrix Matrix, AssetCommand? Previous, int Count);
    private sealed record AssetGraphics(AssetClip? Clip, AssetState? MaskState,
        AssetCommand? FillCommands, AssetCommand? ColorCommands, AssetCommand? StrokeCommands, AssetCommand? LineCommands, AssetGraphics? Previous);
    private sealed record AssetForm(long ParentOrdinal, AssetClip? Clip, AssetGroup? Group,
        AssetGraphics? Graphics, AssetState? MaskState, AssetCommand? FillCommands, AssetCommand? ColorCommands, AssetCommand? StrokeCommands, AssetCommand? LineCommands,
        AssetList<PdfAssetMetadata> Path,
        bool PendingClip, bool EvenOdd,
        bool Suppressed, AssetForm? Previous);

    internal void SelectAssetPage(int page, PdfAssetExtractionOptions limits, object owner)
    {
        assetPage = page; assetLimits = limits; assetOwner = owner;
        budget.Storage(4096); // Bounded scalar/params workspace for synchronous observer calls.
        assetResources = new(budget); assetOccurrences = new(budget); assetPath = new(budget);
        assetFontSelections = new(budget);
        // The ordinary parser retains its owner caps as well as these selected
        // form limits. No text extraction is selected or repeated.
        extractionLimits = new PdfTextExtractionOptions
        { MaxFormDepth = limits.MaxFormDepth, MaxFormInvocations = limits.MaxFormInvocations };
    }
    private void AssetBeginPage(int page, Value? group)
    {
        assetCurrentPage = page == assetPage;
        if (!assetCurrentPage) return;
        assetOrdinal = -1; assetForm = null; assetClip = null; assetGraphics = null; assetGroup = null; assetMaskState = null;
        assetFillCommands = assetColorCommands = null;
        assetStrokeCommands = assetLineCommands = null; assetPaintPending = null;
        assetPath.Clear(); assetPendingClip = assetEvenOdd = false;
        if (group is not null) { budget.Storage(96); assetGroup = new(null, group, null, 1); }
    }
    private bool AssetObserving => assetCurrentPage && currentTransparencyResource is null
        && maskTextDepth == 0 && assetForm is not { Suppressed: true };

    private void AssetCompatibilityOperator(TextProgram state, string name, long origin)
    {
        if (assetCurrentPage && !RecognizedContentOperator(name) && state.Compatibility.Depth > 0)
            throw EditionUnsupported();
        if (!AssetObserving) return;
        if (name is "BX" or "EX") { budget.Work(1, origin); assetOrdinal++; }
    }
    private void AssetOperator(TextProgram state, string name, int operandCount, Dictionary? resources, int depth, TextMatrix matrix,
        SourceTransparency transparency, long origin)
    {
        if (!AssetObserving) return;
        budget.Work(1, origin); assetOrdinal++;
        if (assetOrdinal > int.MaxValue) throw budget.Limit("MaxContentOperatorsPerPage", origin);
        switch (name)
        {
            case "q": budget.Storage(128); assetGraphics = new(assetClip, assetMaskState, assetFillCommands, assetColorCommands, assetStrokeCommands, assetLineCommands, assetGraphics); break;
            case "Q":
                if (assetGraphics is { } saved)
                {
                    assetClip = saved.Clip; assetMaskState = saved.MaskState;
                    assetFillCommands = saved.FillCommands; assetColorCommands = saved.ColorCommands;
                    assetStrokeCommands = saved.StrokeCommands; assetLineCommands = saved.LineCommands;
                    assetGraphics = saved.Previous;
                }
                break;
            case "cs": case "sc": case "scn": case "g": case "rg": case "k":
                assetFillCommands = AssetRecordCommand(name, state.Operands, operandCount, resources, matrix, assetFillCommands); break;
            case "CS": case "SC": case "SCN": case "G": case "RG": case "K":
                assetStrokeCommands = AssetRecordCommand(name, state.Operands, operandCount, resources, matrix, assetStrokeCommands); break;
            case "w": case "J": case "j": case "M": case "d":
                assetLineCommands = AssetRecordCommand(name, state.Operands, operandCount, resources, matrix, assetLineCommands); break;
            case "gs": case "ri":
                if (name == "gs") assetLineCommands = AssetRecordCommand(name, state.Operands, operandCount, resources, matrix, assetLineCommands);
                assetColorCommands = AssetRecordCommand(name, state.Operands, operandCount, resources, matrix, assetColorCommands); break;
            case "cm":
                if (operandCount == 6)
                    AdmitAssetMatrixArithmetic(new TextMatrix(N(0), N(1), N(2), N(3), N(4), N(5)).Then(matrix));
                break;
            case "m": case "l": Segment(name, matrix, N(0), N(1)); break;
            case "c": Segment(name, matrix, N(0), N(1), N(2), N(3), N(4), N(5)); break;
            case "v": case "y": case "re": Segment(name, matrix, N(0), N(1), N(2), N(3)); break;
            case "h": Segment(name, matrix); break;
            case "W": case "W*": assetPendingClip = true; assetEvenOdd = name == "W*"; break;
            case "n": case "S": case "s": case "f": case "F": case "f*": case "B": case "B*": case "b": case "b*":
                if (name != "n" && (assetLimits.Kinds & PdfAssetKinds.Path) != 0)
                { budget.Storage(64); assetPaintPending = new(CopyList(assetPath), assetClip); }
                if (assetPendingClip)
                {
                    var segments = AssetArray(CopyList(assetPath));
                    var clip = AssetDictionary(new("Kind", AssetName("Path")),
                        new("Winding", AssetName(assetEvenOdd ? "EvenOdd" : "Nonzero")), new("Segments", segments));
                    budget.Storage(64); assetClip = new(clip, assetClip, (assetClip?.Count ?? 0) + 1);
                }
                assetPath.Clear(); assetPendingClip = assetEvenOdd = false; break;
        }
        double N(int index) => state.Operands[index] is Number number ? number.Real : throw budget.Malformed(origin);
    }
    private void Segment(string name, TextMatrix matrix, params double[] coordinates)
    {
        AdmitAssetSegmentArithmetic(name, matrix, coordinates);
        if (assetSegments >= assetLimits.MaxPathSegments) throw budget.Limit("MaxPathSegments");
        assetSegments++; budget.Storage(128 + 8L * coordinates.Length);
        AddAssetList(assetPath, AssetDictionary(new("Operator", AssetName(name)),
            new("Coordinates", AssetNumbers(coordinates)), new("Matrix", AssetMatrix(matrix))));
    }
    private void AssetEnterForm(int depth, bool mask, Reference reference, TextFormDefinition definition,
        TextMatrix matrix, long origin)
    {
        if (!assetCurrentPage || currentTransparencyResource is not null) return;
        var suppressed = mask || assetForm is { Suppressed: true } || maskTextDepth > 0;
        budget.Work(1, origin); budget.Storage(288, origin);
        assetForm = new(assetOrdinal, assetClip, assetGroup, assetGraphics, assetMaskState, assetFillCommands, assetColorCommands, assetStrokeCommands, assetLineCommands, assetPath,
            assetPendingClip, assetEvenOdd, suppressed, assetForm);
        assetOrdinal = -1; assetGraphics = null;
        assetPath = new(budget); assetPendingClip = assetEvenOdd = false;
        if (suppressed) return;
        if (depth > assetLimits.MaxFormDepth) throw budget.Limit("MaxFormDepth", origin);
        if (assetFormInvocations >= assetLimits.MaxFormInvocations) throw budget.Limit("MaxFormInvocations", origin);
        assetFormInvocations++;
        var clip = AssetDictionary(new("Kind", AssetName("FormBBox")), new("Winding", AssetName("Nonzero")),
            new("BBox", AssetNumbers(definition.Left, definition.Bottom, definition.Right, definition.Top)), new("Matrix", AssetMatrix(matrix)));
        budget.Storage(64); assetClip = new(clip, assetClip, (assetClip?.Count ?? 0) + 1);
        if (definition.Transparency)
        { budget.Storage(96); assetGroup = new(reference, null, assetGroup, (assetGroup?.Count ?? 0) + 1); assetMaskState = null; }
    }
    private void AssetExitForm(int depth)
    {
        if (!assetCurrentPage || currentTransparencyResource is not null || assetForm is not { } frame) return;
        assetOrdinal = frame.ParentOrdinal; assetClip = frame.Clip; assetGroup = frame.Group;
        assetGraphics = frame.Graphics; assetMaskState = frame.MaskState; assetForm = frame.Previous;
        assetFillCommands = frame.FillCommands; assetColorCommands = frame.ColorCommands;
        assetStrokeCommands = frame.StrokeCommands; assetLineCommands = frame.LineCommands;
        assetPath = frame.Path; assetPendingClip = frame.PendingClip; assetEvenOdd = frame.EvenOdd;
    }
    private void AssetTransparencyState(Value raw, SourceTransparency transparency, long origin)
    {
        if (!AssetObserving) return;
        budget.Work(1, origin); budget.Storage(64, origin); assetMaskState = new(raw, assetMaskState);
    }
    private AssetCommand AssetRecordCommand(string name, Value?[] operands, int count,
        Dictionary? resources, TextMatrix matrix, AssetCommand? previous)
    {
        if ((previous?.Count ?? 0) >= assetLimits.MaxMetadataNodes) throw budget.Limit("MaxMetadataNodes");
        budget.Storage(256 + 8L * count); budget.Work(count);
        var copy = new Value[count];
        for (var i = 0; i < count; i++) { budget.Work(1); copy[i] = operands[i] ?? throw AssetMalformed(); }
        return new(name, copy, resources, matrix, previous, (previous?.Count ?? 0) + 1);
    }
    private void ObserveAssetImage(Reference reference, Dictionary? resources, TextMatrix matrix, SourceTransparency transparency, int depth, long origin)
    {
        var pending = ObserveAssetImageCore(reference, resources, matrix, transparency, depth, origin, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous asset observation suspended.");
        pending.GetAwaiter().GetResult();
    }
    private ValueTask ObserveAssetImageAsync(Reference reference, Dictionary? resources, TextMatrix matrix, SourceTransparency transparency, int depth, long origin)
        => ObserveAssetImageCore(reference, resources, matrix, transparency, depth, origin, true);

    private async ValueTask ObserveAssetImageCore(Reference reference, Dictionary? resources, TextMatrix matrix, SourceTransparency transparency,
        int depth, long origin, bool asynchronous)
    {
        if (!AssetObserving || (assetLimits.Kinds & PdfAssetKinds.Image) == 0) return;
        budget.Storage(2048, origin);
        try
        {
            if (assetOccurrences.Count >= assetLimits.MaxOccurrences) throw budget.Limit("MaxOccurrences", origin);
            int index = await AddAssetResource(reference, asynchronous).ConfigureAwait(false);
            var state = await AssetGraphicsState(resources, transparency, asynchronous).ConfigureAwait(false);
            await CompleteAssetResources(asynchronous, origin).ConfigureAwait(false);
            var root = assetResources[index];
            var deps = AssetDependencies(state, -1, root.Metadata);
            budget.Storage(128 + 4L * (depth + 1)); var path = new int[depth + 1];
            path[depth] = checked((int)assetOrdinal);
            var frame = assetForm;
            for (var at = depth - 1; at >= 0; at--)
            { budget.Work(1, origin); if (frame is null) throw AssetMalformed(); path[at] = checked((int)frame.ParentOrdinal); frame = frame.Previous; }
            budget.Storage(256);
            AddAssetList(assetOccurrences, new PdfAssetOccurrence(assetOccurrences.Count, index, path,
                new(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F), assetClip is not null,
                transparency.Fill != 1 || transparency.Stroke != 1 || transparency.Blend != PdfBlendMode.Normal
                    || transparency.MaskGroup is not null || assetGroup is not null, deps, state));
        }
        finally { budget.ReleaseStorage(2048); }
    }

    internal PdfPageAssets FinishAssets(PdfPageInfo info)
    {
        budget.Storage(320 + 8L * assetResources.Count + 8L * assetOccurrences.Count);
        var assets = new PdfAsset[assetResources.Count]; var occurrences = CopyList(assetOccurrences);
        for (var i = 0; i < assets.Length; i++)
        {
            budget.Work(1); var resource = assetResources[i];
            if (resource.Metadata is null) throw AssetMalformed();
            budget.Storage(352);
            var payload = resource.Font is null ? resource.Reference : resource.FontPayload;
            var binding = new PdfAssetBinding(assetOwner, payload?.Object ?? 0, payload?.Generation ?? 0, resource.Start, resource.Length);
            assets[i] = new(i, resource.Path is not null ? PdfAssetKind.Path : resource.Font is not null ? PdfAssetKind.Font : resource.Image is null ? PdfAssetKind.AuxiliaryStream : PdfAssetKind.Image,
                resource.Length < 0 ? null : resource.Length, resource.Reference?.Object, resource.Reference?.Generation, resource.Start < 0 ? null : resource.Start,
                resource.Metadata, resource.Image, binding, resource.Font, resource.Path);
        }
        return new(assetPage, info, assets, occurrences);
    }
    private async ValueTask<int> AddAssetResource(Reference reference, bool asynchronous)
    {
        for (var i = 0; i < assetResources.Count; i++)
        { budget.Work(1); if (assetResources[i].Reference == reference) return i; }
        if (assetResources.Count >= assetLimits.MaxAssets) throw budget.Limit("MaxAssets");
        var header = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
        if (!header.Stream || header.Value is not Dictionary dictionary) throw AssetMalformed();
        budget.Storage(128);
        int index = assetResources.Count; AddAssetList(assetResources, new(reference, dictionary, header.Start, header.Length)); return index;
    }
    private ValueTask<Value> AssetResolve(Value value, bool asynchronous)
        => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
    private async ValueTask<int> AssetInteger(Dictionary dictionary, string key, bool asynchronous)
    {
        if (!TryGet(dictionary, key, out var raw)
            || await AssetResolve(raw, asynchronous).ConfigureAwait(false) is not Number { Integer: > 0 and <= int.MaxValue } number)
            throw AssetMalformed();
        return (int)number.Integer!.Value;
    }
    private PdfException AssetMalformed() => new("MalformedInput", budget.OperationName, featureId: "PDF-032");
    private sealed class AssetList<T>(ReaderBudget owner)
    {
        internal T[] Items = [];
        internal int Count;
        internal T this[int index] => Items[index];
        internal void Clear()
        {
            for (var at = 0; at < Count; at += 1024)
            { int size = Math.Min(1024, Count - at); owner.Work(size); System.Array.Clear(Items, at, size); }
            Count = 0;
        }
    }
    private void AddAssetList<T>(AssetList<T> list, T value)
    {
        if (list.Count == list.Items.Length)
        {
            var capacity = checked((int)Math.Min(System.Array.MaxLength, Math.Max(4L, 2L * list.Items.Length)));
            if (capacity <= list.Items.Length) throw budget.Limit("MaxAccountedStorageBytes");
            budget.Storage(64 + 8L * capacity); budget.Work(capacity);
            var next = new T[capacity];
            for (var at = 0; at < list.Count; at += 1024)
            {
                int count = Math.Min(1024, list.Count - at); budget.Work(count);
                list.Items.AsSpan(at, count).CopyTo(next.AsSpan(at, count));
            }
            var oldLength = list.Items.Length; list.Items = next;
            if (oldLength != 0) budget.ReleaseStorage(64 + 8L * oldLength);
        }
        budget.Work(1); list.Items[list.Count++] = value;
    }
    private T[] CopyList<T>(AssetList<T> list)
    {
        budget.Storage(96 + 8L * list.Count); var values = new T[list.Count];
        for (var i = 0; i < values.Length; i++) { budget.Work(1); values[i] = list[i]; }
        return values;
    }
}

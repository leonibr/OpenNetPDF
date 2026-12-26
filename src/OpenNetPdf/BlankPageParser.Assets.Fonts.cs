namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record AssetFontSelection(Dictionary Selected, Value Identity);
    private AssetList<AssetFontSelection> assetFontSelections = null!;

    private void RecordAssetFontSelection(Dictionary selected, Value identity)
    {
        if (!AssetObserving || (assetLimits.Kinds & PdfAssetKinds.Font) == 0) return;
        for (var i = 0; i < assetFontSelections.Count; i++)
        { budget.Work(1); if (ReferenceEquals(assetFontSelections[i].Selected, selected)) return; }
        if (assetFontSelections.Count >= assetLimits.MaxMetadataNodes) throw budget.Limit("MaxMetadataNodes");
        budget.Storage(64); AddAssetList(assetFontSelections, new(selected, identity));
    }

    private void ObserveAssetFont(Dictionary selected, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin)
    {
        var pending = ObserveAssetFontCore(selected, resources, matrix, transparency, depth, origin, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous font asset observation suspended.");
        pending.GetAwaiter().GetResult();
    }
    private ValueTask ObserveAssetFontAsync(Dictionary selected, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin)
        => ObserveAssetFontCore(selected, resources, matrix, transparency, depth, origin, true);

    private async ValueTask ObserveAssetFontCore(Dictionary selected, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin, bool asynchronous)
    {
        if (!AssetObserving || (assetLimits.Kinds & PdfAssetKinds.Font) == 0) return;
        budget.Storage(4096, origin);
        try
        {
            if (assetOccurrences.Count >= assetLimits.MaxOccurrences) throw budget.Limit("MaxOccurrences", origin);
            Value? identity = null;
            for (var i = 0; i < assetFontSelections.Count; i++)
            {
                budget.Work(1, origin);
                if (ReferenceEquals(assetFontSelections[i].Selected, selected)) { identity = assetFontSelections[i].Identity; break; }
            }
            if (identity is null) throw AssetMalformed();
            int index = -1;
            for (var i = 0; i < assetResources.Count; i++)
            {
                budget.Work(1, origin); var resource = assetResources[i];
                if (resource.Font is not null && (identity is Reference reference ? resource.Reference == reference
                    : resource.Reference is null && ReferenceEquals(resource.Dictionary, identity))) { index = i; break; }
            }
            if (index < 0) index = await AddFontAsset(selected, identity as Reference, asynchronous).ConfigureAwait(false);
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
        finally { selected = null!; resources = null; budget.ReleaseStorage(4096); }
    }

    private async ValueTask<int> AddFontAsset(Dictionary font, Reference? identity, bool asynchronous)
    {
        if (assetResources.Count >= assetLimits.MaxAssets) throw budget.Limit("MaxAssets");
        var subtype = await FontName(font, "Subtype", required: true).ConfigureAwait(false);
        if (subtype is not ("Type0" or "TrueType" or "Type1")) throw Unsupported();
        Dictionary face = font; var faceSubtype = subtype;
        if (subtype == "Type0")
        {
            if (!TryGet(font, "DescendantFonts", out var raw) || await AssetResolve(raw, asynchronous).ConfigureAwait(false) is not Array { Items.Count: 1 } descendants
                || await AssetResolve(descendants.Items[0], asynchronous).ConfigureAwait(false) is not Dictionary descendant) throw AssetMalformed();
            var descendantSubtype = await FontName(descendant, "Subtype", required: true).ConfigureAwait(false);
            if (descendantSubtype is not ("CIDFontType0" or "CIDFontType2")) throw Unsupported();
            face = descendant; faceSubtype = descendantSubtype;
        }
        Reference? program = null; long start = -1, length = -1; string? programSubtype = null;
        var hasDescriptor = false;
        if (TryGet(face, "FontDescriptor", out var descriptorRaw)
            && await AssetResolve(descriptorRaw, asynchronous).ConfigureAwait(false) is not Null)
        {
            hasDescriptor = true;
            if (await AssetResolve(descriptorRaw, asynchronous).ConfigureAwait(false) is not Dictionary descriptor) throw AssetMalformed();
            foreach (var pair in descriptor.Items)
            {
                budget.Work(1);
                if (!Matches(pair.Key, "FontFile") && !Matches(pair.Key, "FontFile2") && !Matches(pair.Key, "FontFile3")) continue;
                if (pair.Value is Null) continue;
                if (pair.Value is not Reference reference) throw AssetMalformed();
                var source = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                if (!source.Stream && source.Value is Null) continue;
                if (!source.Stream || source.Value is not Dictionary stream || program is not null) throw AssetMalformed();
                foreach (var field in stream.Items)
                {
                    budget.Work(1);
                    if (Matches(field.Key, "Length") || Matches(field.Key, "Length1") || Matches(field.Key, "Filter") || Matches(field.Key, "DecodeParms")) continue;
                    if (Matches(pair.Key, "FontFile3") && Matches(field.Key, "Subtype")) continue;
                    if (Matches(pair.Key, "FontFile") && (Matches(field.Key, "Length2") || Matches(field.Key, "Length3"))) continue;
                    throw Unsupported();
                }
                program = reference; start = source.Start; length = source.Length;
                programSubtype = Matches(pair.Key, "FontFile3") ? await FontName(stream, "Subtype", required: true).ConfigureAwait(false)
                    : Matches(pair.Key, "FontFile2") ? "TrueType" : "Type1";
                if (programSubtype is not ("TrueType" or "Type1" or "OpenType" or "Type1C" or "CIDFontType0C")) throw Unsupported();
                var compatible = Matches(pair.Key, "FontFile") ? faceSubtype == "Type1"
                    : Matches(pair.Key, "FontFile2") ? faceSubtype is "TrueType" or "CIDFontType2"
                    : programSubtype == "OpenType" || programSubtype == "Type1C" && faceSubtype == "Type1"
                        || programSubtype == "CIDFontType0C" && faceSubtype == "CIDFontType0";
                if (!compatible) throw Unsupported();
            }
        }
        var baseFont = await FontName(font, "BaseFont", required: false).ConfigureAwait(false);
        if (!hasDescriptor && (subtype != "Type1" || baseFont is not ("Courier" or "Courier-Bold" or "Courier-Oblique" or "Courier-BoldOblique"
            or "Helvetica" or "Helvetica-Bold" or "Helvetica-Oblique" or "Helvetica-BoldOblique"
            or "Times-Roman" or "Times-Bold" or "Times-Italic" or "Times-BoldItalic" or "Symbol" or "ZapfDingbats")))
            throw AssetMalformed();
        budget.Storage(256);
        var resource = new AssetResource(identity, font, start, length) { FontPayload = program };
        // Reserve the font's position before projecting its program and other stream dependencies.
        int index = assetResources.Count; AddAssetList(assetResources, resource);
        resource.Metadata = await AssetProject(font, asynchronous).ConfigureAwait(false);
        var dependencies = AssetDependencies(resource.Metadata, index);
        budget.Storage(128); resource.Font = new(subtype!, baseFont, programSubtype, program is not null, dependencies);
        return index;

        async ValueTask<string?> FontName(Dictionary dictionary, string key, bool required)
        {
            budget.Work(1);
            if (!TryGet(dictionary, key, out var raw)) return required ? throw AssetMalformed() : null;
            var value = await AssetResolve(raw, asynchronous).ConfigureAwait(false);
            if (value is Null && !required) return null;
            return value is Name name ? AssetLatin1(name.Bytes) : throw AssetMalformed();
        }
        PdfException Unsupported() => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-032");
    }

    private async ValueTask CompleteAssetResources(bool asynchronous, long origin)
    {
        // Stream dependencies may refer forward or cycle; each admitted dictionary is projected once.
        for (var i = 0; i < assetResources.Count; i++)
        {
            budget.Work(1, origin); var resource = assetResources[i];
            if (resource.Metadata is not null) continue;
            var dictionary = resource.Dictionary ?? throw AssetMalformed();
            resource.Metadata = await AssetProject(dictionary, asynchronous).ConfigureAwait(false);
            if (TryGet(dictionary, "Subtype", out var subtype)
                && await AssetResolve(subtype, asynchronous).ConfigureAwait(false) is Name name && Matches(name.Bytes, "Image"))
            {
                var width = await AssetInteger(dictionary, "Width", asynchronous).ConfigureAwait(false);
                var height = await AssetInteger(dictionary, "Height", asynchronous).ConfigureAwait(false);
                int? bits = TryGet(dictionary, "BitsPerComponent", out _) ? await AssetInteger(dictionary, "BitsPerComponent", asynchronous).ConfigureAwait(false) : null;
                bool mask = TryGet(dictionary, "ImageMask", out var rawMask)
                    && await AssetResolve(rawMask, asynchronous).ConfigureAwait(false) is Boolean { IsTrue: true };
                var dependencies = AssetDependencies(resource.Metadata, i);
                budget.Storage(128); resource.Image = new(width, height, bits, mask, dependencies);
            }
        }
    }
}

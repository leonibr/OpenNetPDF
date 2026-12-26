namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<Value> PatternResolveAsync(Value value)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        budget.Work(1);
        return await ResolveAsyncResourceValue(value).ConfigureAwait(false);
    }

    private async ValueTask<double> PatternNumberAsync(Value value, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        value = await PatternResolveAsync(value).ConfigureAwait(false);
        return value is Number number && double.IsFinite(number.Real) ? number.Real : throw budget.Malformed(origin);
    }

    private async ValueTask<int> PatternIntegerAsync(Dictionary dictionary, string name, long origin, int? fallback = null)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        budget.Work(1, origin);
        if (!TryGet(dictionary, name, out var raw)) return fallback ?? throw budget.Malformed(origin);
        var value = await PatternResolveAsync(raw).ConfigureAwait(false);
        return value is Number { Integer: { } integer } && integer >= int.MinValue && integer <= int.MaxValue
            ? (int)integer : throw budget.Malformed(origin);
    }

    private async ValueTask<double[]> PatternNumbersAsync(Dictionary dictionary, string name, long origin,
        PatternSourceScratch scratch, bool required = false, int maximum = 8)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        budget.Work(1, origin);
        if (!TryGet(dictionary, name, out var raw))
        { if (required) throw budget.Malformed(origin); return []; }
        if (await PatternResolveAsync(raw).ConfigureAwait(false) is not Array values) throw budget.Malformed(origin);
        if (values.Items.Count == 0 && name != "Bounds") throw budget.Malformed(origin);
        if (values.Items.Count > maximum) throw UnsupportedTransparency(origin);
        var result = scratch.Numbers(values.Items.Count, origin);
        for (int i = 0; i < result.Length; i++) result[i] = await PatternNumberAsync(values.Items[i], origin).ConfigureAwait(false);
        return result;
    }

    private async ValueTask<int> ReadPatternColorSpaceAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        var value = await PatternResolveAsync(raw).ConfigureAwait(false);
        if (value is Name name && Matches(name.Bytes, "Pattern")) { RequireEdition(2, origin); return -1; }
        if (value is Array { Items.Count: > 0 } array && await PatternResolveAsync(array.Items[0]).ConfigureAwait(false) is Name head && Matches(head.Bytes, "Pattern"))
        {
            if (array.Items.Count != 2) throw budget.Malformed(origin);
            RequireEdition(2, origin);
            return ~(await ReadSourceColorSpaceAsync(array.Items[1], origin).ConfigureAwait(false)).Components;
        }
        return (await ReadSourceColorSpaceAsync(raw, origin).ConfigureAwait(false)).Components;
    }

    private async ValueTask ReadPatternResourcesAsync(Dictionary resources, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        budget.Check(); budget.Storage(1024, origin);
        try
        {
            foreach (var family in resources.Items)
            {
                budget.Work(1, origin);
                int kind = Matches(family.Key, "Pattern") ? 1 : Matches(family.Key, "Shading") ? 2 : 0;
                if (kind == 0 || family.Value is Null) continue;
                var collection = RequireDictionary(await PatternResolveAsync(family.Value).ConfigureAwait(false));
                Value collectionIdentity = family.Value is Reference ? family.Value : ResourcePatternOwner(resources);
                int slot = kind == 1 ? 0 : budget.Limits.MaxPatterns;
                foreach (var item in collection.Items)
                {
                    budget.Work(1, origin);
                    var identity = PatternSlotIdentity(item.Value, collectionIdentity, slot++, origin);
                    var node = PatternSourceNode(identity, kind, origin);
                    await AdmitPatternSourceAsync(node, item.Value, origin).ConfigureAwait(false);
                    if (kind == 2) await AdmitPatternColorDefaultsAsync(Required(node.Dictionary, "ColorSpace"), resources, origin).ConfigureAwait(false);
                    else if (node.Type == 2)
                    {
                        var shading = await ReadSourceShadingAsync(Required(node.Dictionary, "Shading"), origin).ConfigureAwait(false);
                        await AdmitPatternColorDefaultsAsync(Required(shading.Dictionary, "ColorSpace"), resources, origin).ConfigureAwait(false);
                    }
                    if (currentTransparencyResource is { } parent && !(kind == 1 && node.Type == 1))
                        parent.PatternTailDepth = Math.Max(parent.PatternTailDepth, checked(node.Depth + 1));
                    if (kind == 1 && node.Type == 1)
                        QueueTransparencyResource(node.Stream ?? throw budget.Malformed(origin), null, false, origin);
                    else if (kind == 1 && node.Type == 2 && TryGet(node.Dictionary, "ExtGState", out var state))
                        _ = await ReadPatternTransparencyAsync(state, origin).ConfigureAwait(false);
                }
            }
        }
        finally { resources = null!; budget.ReleaseStorage(1024); }
    }

    private async ValueTask<SourcePatternDefinition> ReadSourcePatternAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        var node = ExistingPatternSource(raw, 1, origin) ?? PatternSourceNode(raw, 1, origin);
        await AdmitPatternSourceAsync(node, raw, origin).ConfigureAwait(false);
        return node;
    }
    private async ValueTask<SourcePatternDefinition> ReadSourceShadingAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        var node = ExistingPatternSource(raw, 2, origin) ?? PatternSourceNode(raw, 2, origin);
        await AdmitPatternSourceAsync(node, raw, origin).ConfigureAwait(false);
        return node;
    }
    private async ValueTask<SourcePatternDefinition> ReadSourceFunctionAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        var node = ExistingPatternSource(raw, 3, origin) ?? PatternSourceNode(raw, 3, origin);
        await AdmitPatternSourceAsync(node, raw, origin).ConfigureAwait(false);
        return node;
    }

    private async ValueTask AdmitPatternSourceAsync(SourcePatternDefinition root, Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        budget.Check(); budget.Storage(1024, origin);
        SourcePatternFrame? frame = null;
        try
        {
            if (root.Complete) return;
            if (root.State == 1) throw budget.Malformed(origin);
            await PreparePatternSourceAsync(root, raw, origin).ConfigureAwait(false);
            Push(root, 1);
            while (frame is not null)
            {
                budget.Work(1, origin);
                if (frame.Pending is { } edge)
                {
                    frame.Pending = edge.Next;
                    if (edge.Node.State == 1) throw budget.Malformed(origin);
                    if (edge.Node.Complete) continue;
                    await PreparePatternSourceAsync(edge.Node, edge.Node.Raw!, origin).ConfigureAwait(false);
                    edge.Node.Raw = null;
                    Push(edge.Node, checked(frame.Depth + 1));
                    continue;
                }
                try { await ValidatePatternSourceAsync(frame.Node, origin).ConfigureAwait(false); }
                catch (PdfException error) when (error.FeatureId != "PDF-050" && error.SourceOffset is null && error.Code is "MalformedInput" or "UnsupportedFeature" or "ResourceLimitExceeded")
                { throw PatternSourceException(error, frame.Node.Origin); }
                var resourceDepth = 1;
                for (var childEdge = frame.Node.Children; childEdge is not null; childEdge = childEdge.Next)
                { budget.Work(1, origin); resourceDepth = Math.Max(resourceDepth, checked(childEdge.Node.Depth + 1)); }
                if (resourceDepth > budget.Limits.MaxPatternDepth) throw budget.Limit("MaxPatternDepth", origin);
                frame.Node.Depth = resourceDepth; sourcePatternMaximumDepth = Math.Max(sourcePatternMaximumDepth, resourceDepth);
                frame.Node.State = 2;
                if (importCurrentPage && frame.Node.Stream is { } payloadStream)
                    importCopier?.RecordPatternPayload(payloadStream, frame.Node.PayloadLength, frame.Node.MeshRecordCount);
                frame = frame.Parent; budget.ReleaseStorage(256);
            }
        }
        finally
        {
            while (frame is not null) { frame.Node.State = 0; frame = frame.Parent; budget.ReleaseStorage(256); }
            raw = null!; root = null!; budget.ReleaseStorage(1024);
        }

        void Push(SourcePatternDefinition node, int depth)
        {
            budget.Work(1, origin);
            if (depth > budget.Limits.MaxPatternDepth) throw budget.Limit("MaxPatternDepth", origin);
            if (depth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", origin);
            budget.Check(); budget.Storage(256, origin);
            frame = new(node, depth, frame); node.State = 1;
        }
    }

    private async ValueTask PreparePatternSourceAsync(SourcePatternDefinition node, Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        node.Origin = raw is Reference source ? PatternObjectOrigin(source, origin) : origin;
        origin = node.Origin;
        bool stream = false;
        if (raw is Reference reference)
        {
            var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            node.Dictionary = RequireDictionary(header.Value); stream = header.Stream;
            node.Stream = stream ? reference : null;
        }
        else node.Dictionary = RequireDictionary(await PatternResolveAsync(raw).ConfigureAwait(false));
        var dictionary = node.Dictionary;
        node.Type = await PatternIntegerAsync(dictionary, node.Kind == 1 ? "PatternType" : node.Kind == 2 ? "ShadingType" : "FunctionType", origin).ConfigureAwait(false);
        if (node.Kind == 1)
        {
            if (node.Type == 1)
            {
                if (!stream) throw budget.Malformed(origin);
                RequireEdition(2, origin);
                var header = await ReadPatternTilingHeaderAsync(dictionary, origin).ConfigureAwait(false);
                node.PaintType = header.Uncolored ? 2 : 1;
            }
            else if (node.Type == 2)
            {
                if (stream) throw budget.Malformed(origin);
                RequireEdition(3, origin);
                AddChild(Required(dictionary, "Shading"), 2, 0);
            }
            else throw UnsupportedTransparency(origin);
        }
        else if (node.Kind == 2)
        {
            RequireEdition(3, origin);
            if (node.Type is < 1 or > 7) throw UnsupportedTransparency(origin);
            if (stream != (node.Type >= 4)) throw budget.Malformed(origin);
            if (TryGet(dictionary, "Function", out var function))
            {
                var value = await PatternResolveAsync(function).ConfigureAwait(false);
                if (value is Array array)
                {
                    node.FunctionArray = true;
                    if (array.Items.Count is < 1 or > 16) throw budget.Malformed(origin);
                    // Prepend in reverse so child order remains source component order.
                    for (int i = array.Items.Count - 1; i >= 0; i--) { budget.Work(1, origin); AddChild(array.Items[i], 3, i); }
                }
                else AddChild(function, 3, 0);
            }
            else if (node.Type <= 3) throw budget.Malformed(origin);
        }
        else
        {
            if (node.Type is not (0 or 2 or 3 or 4)) throw UnsupportedTransparency(origin);
            RequireEdition(node.Type == 0 ? 2 : 3, origin);
            if (stream != (node.Type is 0 or 4)) throw budget.Malformed(origin);
            if (node.Type == 3)
            {
                if (await PatternResolveAsync(Required(dictionary, "Functions")).ConfigureAwait(false) is not Array functions) throw budget.Malformed(origin);
                if (functions.Items.Count == 0) throw budget.Malformed(origin);
                if (functions.Items.Count > budget.Limits.MaxGradientStops) throw budget.Limit("MaxGradientStops", origin);
                for (int i = functions.Items.Count - 1; i >= 0; i--) { budget.Work(1, origin); AddChild(functions.Items[i], 3, i); }
            }
        }

        void AddChild(Value value, int kind, int slot)
        {
            var child = PatternSourceNode(PatternSlotIdentity(value, node.Identity, slot, origin), kind, origin);
            if (!child.Complete) child.Raw ??= value;
            PatternSourceEdge(node, child, origin);
        }
    }

    private async ValueTask<(bool Uncolored, TextMatrix Matrix, Dictionary Resources)> ReadPatternTilingHeaderAsync(Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        using var scratch = new PatternSourceScratch(this, origin);
        PatternSourceKeys(dictionary, "Type|PatternType|PaintType|TilingType|BBox|XStep|YStep|Resources|Matrix|Length|Filter|DecodeParms", origin);
        if (TryGet(dictionary, "Type", out var type)
            && (await PatternResolveAsync(type).ConfigureAwait(false) is not Name name || !Matches(name.Bytes, "Pattern"))) throw budget.Malformed(origin);
        if (await PatternIntegerAsync(dictionary, "PatternType", origin).ConfigureAwait(false) != 1) throw budget.Malformed(origin);
        int paint = await PatternIntegerAsync(dictionary, "PaintType", origin).ConfigureAwait(false);
        if (paint is not (1 or 2)) throw budget.Malformed(origin);
        int tiling = await PatternIntegerAsync(dictionary, "TilingType", origin).ConfigureAwait(false);
        if (tiling is < 1 or > 3) throw budget.Malformed(origin);
        PatternBox(await PatternNumbersAsync(dictionary, "BBox", origin, scratch, true, 4).ConfigureAwait(false), origin);
        double x = await PatternNumberAsync(Required(dictionary, "XStep"), origin).ConfigureAwait(false);
        double y = await PatternNumberAsync(Required(dictionary, "YStep"), origin).ConfigureAwait(false);
        PatternGeometricNumber(x, origin); PatternGeometricNumber(y, origin);
        if (x == 0 || y == 0) throw budget.Malformed(origin);
        var values = await PatternNumbersAsync(dictionary, "Matrix", origin, scratch, maximum: 6).ConfigureAwait(false);
        var matrix = values.Length == 0 ? TextMatrix.Identity : PatternMatrix(values, origin);
        var resources = RequireDictionary(await PatternResolveAsync(Required(dictionary, "Resources")).ConfigureAwait(false));
        return (paint == 2, matrix, resources);
    }

    private async ValueTask ValidatePatternSourceAsync(SourcePatternDefinition node, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        origin = node.Origin;
        using var scratch = new PatternSourceScratch(this, origin);
        var dictionary = node.Dictionary;
        if (node.Kind == 1)
        {
            if (node.Type == 1)
            {
                byte[]? data = null;
                try { data = await ReadPatternPayloadAsync(node.Stream!, origin).ConfigureAwait(false); node.PayloadLength = data.LongLength; }
                finally { if (data is not null) { var length = data.Length; RetireSecurityPayload(data); data = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
                return;
            }
            PatternSourceKeys(dictionary, "Type|PatternType|Shading|Matrix|ExtGState", origin);
            if (TryGet(dictionary, "Type", out var type)
                && (await PatternResolveAsync(type).ConfigureAwait(false) is not Name name || !Matches(name.Bytes, "Pattern"))) throw budget.Malformed(origin);
            var values = await PatternNumbersAsync(dictionary, "Matrix", origin, scratch, maximum: 6).ConfigureAwait(false);
            if (values.Length != 0) _ = PatternMatrix(values, origin);
            if (TryGet(dictionary, "ExtGState", out var state))
                _ = await ReadPatternTransparencyAsync(state, origin).ConfigureAwait(false);
            return;
        }
        if (node.Kind == 3)
        {
            await ValidatePatternFunctionAsync(node, scratch, origin).ConfigureAwait(false);
            return;
        }
        await ValidatePatternShadingAsync(node, scratch, origin).ConfigureAwait(false);
    }

    private async ValueTask ValidatePatternFunctionAsync(SourcePatternDefinition node, PatternSourceScratch scratch, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        var d = node.Dictionary;
        var domain = await PatternNumbersAsync(d, "Domain", origin, scratch, true, 32).ConfigureAwait(false);
        var range = await PatternNumbersAsync(d, "Range", origin, scratch, node.Type is 0 or 4, 32).ConfigureAwait(false);
        var dataBudget = SourcePatternBudget(origin);
        if (node.Type == 2)
        {
            PatternSourceKeys(d, "FunctionType|Domain|Range|C0|C1|N", origin);
            var c0 = await PatternNumbersAsync(d, "C0", origin, scratch, maximum: 16).ConfigureAwait(false);
            var c1 = await PatternNumbersAsync(d, "C1", origin, scratch, maximum: 16).ConfigureAwait(false);
            var exponent = await PatternNumberAsync(Required(d, "N"), origin).ConfigureAwait(false);
            node.Shape = PatternFunctionData.ValidateExponential(domain, c0, c1, exponent, range, dataBudget);
        }
        else if (node.Type == 3)
        {
            PatternSourceKeys(d, "FunctionType|Domain|Range|Functions|Bounds|Encode", origin);
            var bounds = await PatternNumbersAsync(d, "Bounds", origin, scratch, true, budget.Limits.MaxGradientStops).ConfigureAwait(false);
            var encode = await PatternNumbersAsync(d, "Encode", origin, scratch, true, checked(2 * Math.Min(budget.Limits.MaxGradientStops, int.MaxValue / 2))).ConfigureAwait(false);
            var shapes = PatternChildShapes(node, scratch, origin);
            node.Shape = PatternFunctionData.ValidateStitching(domain, shapes, bounds, encode, range, budget.Limits.MaxGradientStops, dataBudget);
        }
        else
        {
            if (node.Type == 4)
            {
                PatternSourceKeys(d, "FunctionType|Domain|Range|Length|Filter|DecodeParms", origin);
                node.Shape = CalculatorShape(domain, range, origin);
                byte[]? program = null;
                try
                {
                    program = await ReadPatternPayloadAsync(node.Stream!, origin,
                        budget.Limits.MaxCalculatorProgramBytes, "MaxCalculatorProgramBytes").ConfigureAwait(false);
                    CompileCalculatorSource(node, program, origin);
                    node.PayloadLength = program.LongLength;
                }
                finally
                {
                    if (program is not null)
                    { var length = program.Length; RetireSecurityPayload(program); program = null; budget.ReleaseStorage(PatternPayloadStorage(length)); }
                }
                return;
            }
            PatternSourceKeys(d, "FunctionType|Domain|Range|Size|BitsPerSample|Order|Encode|Decode|Length|Filter|DecodeParms", origin);
            if (await PatternResolveAsync(Required(d, "Size")).ConfigureAwait(false) is not Array sizes) throw budget.Malformed(origin);
            if (sizes.Items.Count is < 1 or > 16) throw UnsupportedTransparency(origin);
            var size = scratch.Integers(sizes.Items.Count, origin);
            for (int i = 0; i < size.Length; i++)
            {
                budget.Work(1, origin);
                if (await PatternResolveAsync(sizes.Items[i]).ConfigureAwait(false) is not Number { Integer: > 0 and <= int.MaxValue } value) throw budget.Malformed(origin);
                size[i] = (int)value.Integer!.Value;
            }
            int bits = await PatternIntegerAsync(d, "BitsPerSample", origin).ConfigureAwait(false);
            int order = await PatternIntegerAsync(d, "Order", origin, 1).ConfigureAwait(false);
            var encode = await PatternNumbersAsync(d, "Encode", origin, scratch, maximum: 32).ConfigureAwait(false);
            var decode = await PatternNumbersAsync(d, "Decode", origin, scratch, maximum: 32).ConfigureAwait(false);
            byte[]? payload = null;
            try
            {
                payload = await ReadPatternPayloadAsync(node.Stream!, origin).ConfigureAwait(false);
                var facts = PatternFunctionData.ValidateSampled(domain, range, size, bits, order, encode, decode, payload, budget.Limits.MaxFunctionSamples, dataBudget);
                node.PayloadLength = payload.LongLength;
                node.Shape = new(facts.Inputs, facts.Outputs, domain[0], domain[1], facts.Inputs == 2 ? domain[2] : 0, facts.Inputs == 2 ? domain[3] : 0);
            }
            finally { if (payload is not null) { var length = payload.Length; RetireSecurityPayload(payload); payload = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
        }
    }

    private async ValueTask ValidatePatternShadingAsync(SourcePatternDefinition node, PatternSourceScratch scratch, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, 0);
        var d = node.Dictionary;
        PatternSourceKeys(d, node.Type switch {
            1 => "ShadingType|ColorSpace|Background|BBox|AntiAlias|Domain|Matrix|Function",
            2 or 3 => "ShadingType|ColorSpace|Background|BBox|AntiAlias|Coords|Domain|Extend|Function",
            _ => "ShadingType|ColorSpace|Background|BBox|AntiAlias|BitsPerCoordinate|BitsPerComponent|BitsPerFlag|VerticesPerRow|Decode|Function|Length|Filter|DecodeParms"
        }, origin);
        node.Components = await ReadPatternColorSpaceAsync(Required(d, "ColorSpace"), origin).ConfigureAwait(false);
        if (node.Components <= 0) throw budget.Malformed(origin);
        if ((await ReadSourceColorSpaceAsync(Required(d, "ColorSpace"), origin).ConfigureAwait(false)).Kind == SourceColorSpaceKind.Indexed) throw MalformedColor(origin);
        var background = await PatternNumbersAsync(d, "Background", origin, scratch, maximum: 16).ConfigureAwait(false);
        if (background.Length != 0 && background.Length != node.Components) throw budget.Malformed(origin);
        // PDF colors are clipped by the consumer; source out-of-range components
        // remain exact source values rather than authoring-policy rejections.
        var box = await PatternNumbersAsync(d, "BBox", origin, scratch, maximum: 4).ConfigureAwait(false);
        if (box.Length != 0) PatternBox(box, origin);
        if (TryGet(d, "AntiAlias", out var antialias) && await PatternResolveAsync(antialias).ConfigureAwait(false) is not Boolean) throw budget.Malformed(origin);
        var functions = PatternChildShapes(node, scratch, origin);
        if (node.Type <= 3)
        {
            int inputs = node.Type == 1 ? 2 : 1;
            var domain = await PatternNumbersAsync(d, "Domain", origin, scratch, maximum: inputs * 2).ConfigureAwait(false);
            if (domain.Length == 0)
            {
                domain = scratch.Numbers(inputs * 2, origin);
                for (int i = 0; i < inputs; i++) { budget.Work(1, origin); domain[2 * i + 1] = 1; }
            }
            _ = PatternFunctionData.Domain(domain, SourcePatternBudget(origin));
            ValidatePatternFunctionSelection(node, functions, inputs, domain, origin);
            if (node.Type == 1)
            {
                var matrix = await PatternNumbersAsync(d, "Matrix", origin, scratch, maximum: 6).ConfigureAwait(false);
                if (matrix.Length != 0) _ = PatternMatrix(matrix, origin);
                // Source Matrix defaults to identity under Table 78.
            }
            else
            {
                var coordinates = await PatternNumbersAsync(d, "Coords", origin, scratch, true, node.Type == 2 ? 4 : 6).ConfigureAwait(false);
                if (coordinates.Length != (node.Type == 2 ? 4 : 6)) throw budget.Malformed(origin);
                for (int i = 0; i < coordinates.Length; i++) PatternGeometricNumber(coordinates[i], origin);
                if (node.Type == 2 && coordinates[0] == coordinates[2] && coordinates[1] == coordinates[3]) throw UnsupportedTransparency(origin);
                if (node.Type == 3 && (coordinates[2] < 0 || coordinates[5] < 0)) throw budget.Malformed(origin);
                if (TryGet(d, "Extend", out var raw))
                {
                    if (await PatternResolveAsync(raw).ConfigureAwait(false) is not Array { Items.Count: 2 } extend) throw budget.Malformed(origin);
                    foreach (var value in extend.Items) { budget.Work(1, origin); if (await PatternResolveAsync(value).ConfigureAwait(false) is not Boolean) throw budget.Malformed(origin); }
                }
            }
            return;
        }
        int coordinateBits = await PatternIntegerAsync(d, "BitsPerCoordinate", origin).ConfigureAwait(false);
        int componentBits = await PatternIntegerAsync(d, "BitsPerComponent", origin).ConfigureAwait(false);
        int flagBits = node.Type == 5 ? 0 : await PatternIntegerAsync(d, "BitsPerFlag", origin).ConfigureAwait(false);
        int columns = node.Type == 5 ? await PatternIntegerAsync(d, "VerticesPerRow", origin).ConfigureAwait(false) : 0;
        var decode = await PatternNumbersAsync(d, "Decode", origin, scratch, true, 36).ConfigureAwait(false);
        node.MeshCoordinateBits=coordinateBits;node.MeshComponentBits=componentBits;node.MeshFlagBits=flagBits;node.MeshColumns=columns;
        PatternFunctionShape? function = null;
        if (functions.Length != 0)
        {
            if (decode.Length != 6) throw budget.Malformed(origin);
            var requested = scratch.Numbers(2, origin); requested[0] = Math.Min(decode[4], decode[5]); requested[1] = Math.Max(decode[4], decode[5]);
            // Equal decode endpoints are a legal constant input; domain containment
            // still applies, without creating a zero-width function domain.
            ValidatePatternFunctionSelection(node, functions, 1, requested, origin, constant: true);
            function = new(1, node.Components, functions[0].DomainStart, functions[0].DomainEnd);
        }
        byte[]? data = null;
        try
        {
            data = await ReadPatternPayloadAsync(node.Stream!, origin).ConfigureAwait(false);
            var meshFacts = PatternMeshData.Validate(node.Type, coordinateBits, componentBits, flagBits, columns, decode, node.Components, function, data, budget.Limits.MaxMeshRecords, SourcePatternBudget(origin));
            node.PayloadLength = data.LongLength; node.MeshRecordCount = meshFacts.Records;
            if(RenderingObserving){long retained=checked(patternDefinitionStorage+PatternPayloadStorage(data.Length));node.MeshPayload=data;patternDefinitionStorage=retained;data=null;}
        }
        finally { if (data is not null) { var length = data.Length; RetireSecurityPayload(data); data = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
    }
}

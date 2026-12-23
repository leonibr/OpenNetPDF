// The sync driver uses synchronous resolver and payload I/O; no async bridge.
namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private Value PatternResolve(Value value)
    {
        budget.Work(1);
        return ResolveTextValue(value);
    }

    private double PatternNumber(Value value, long origin)
    {
        value = PatternResolve(value);
        return value is Number number && double.IsFinite(number.Real) ? number.Real : throw budget.Malformed(origin);
    }

    private int PatternInteger(Dictionary dictionary, string name, long origin, int? fallback = null)
    {
        budget.Work(1, origin);
        if (!TryGet(dictionary, name, out var raw)) return fallback ?? throw budget.Malformed(origin);
        var value = PatternResolve(raw);
        return value is Number { Integer: { } integer } && integer >= int.MinValue && integer <= int.MaxValue
            ? (int)integer : throw budget.Malformed(origin);
    }

    private double[] PatternNumbers(Dictionary dictionary, string name, long origin,
        PatternSourceScratch scratch, bool required = false, int maximum = 8)
    {
        budget.Work(1, origin);
        if (!TryGet(dictionary, name, out var raw))
        { if (required) throw budget.Malformed(origin); return []; }
        if (PatternResolve(raw) is not Array values) throw budget.Malformed(origin);
        if (values.Items.Count == 0 && name != "Bounds") throw budget.Malformed(origin);
        if (values.Items.Count > maximum) throw UnsupportedTransparency(origin);
        var result = scratch.Numbers(values.Items.Count, origin);
        for (int i = 0; i < result.Length; i++) result[i] = PatternNumber(values.Items[i], origin);
        return result;
    }

    private int ReadPatternColorSpace(Value raw, long origin)
    {
        var value = PatternResolve(raw);
        if (value is Name name && Matches(name.Bytes, "Pattern")) { RequireEdition(2, origin); return -1; }
        if (value is Array { Items.Count: > 0 } array && PatternResolve(array.Items[0]) is Name head && Matches(head.Bytes, "Pattern"))
        {
            if (array.Items.Count != 2) throw budget.Malformed(origin);
            RequireEdition(2, origin);
            return ~ReadSourceColorSpace(array.Items[1], origin).Components;
        }
        return ReadSourceColorSpace(raw, origin).Components;
    }

    private void ReadPatternResources(Dictionary resources, long origin)
    {
        budget.Check(); budget.Storage(1024, origin);
        try
        {
            foreach (var family in resources.Items)
            {
                budget.Work(1, origin);
                int kind = Matches(family.Key, "Pattern") ? 1 : Matches(family.Key, "Shading") ? 2 : 0;
                if (kind == 0 || family.Value is Null) continue;
                var collection = RequireDictionary(PatternResolve(family.Value));
                Value collectionIdentity = family.Value is Reference ? family.Value : ResourcePatternOwner(resources);
                int slot = kind == 1 ? 0 : budget.Limits.MaxPatterns;
                foreach (var item in collection.Items)
                {
                    budget.Work(1, origin);
                    var identity = PatternSlotIdentity(item.Value, collectionIdentity, slot++, origin);
                    var node = PatternSourceNode(identity, kind, origin);
                    AdmitPatternSource(node, item.Value, origin);
                    if (kind == 2) AdmitPatternColorDefaults(Required(node.Dictionary, "ColorSpace"), resources, origin);
                    else if (node.Type == 2)
                    {
                        var shading = ReadSourceShading(Required(node.Dictionary, "Shading"), origin);
                        AdmitPatternColorDefaults(Required(shading.Dictionary, "ColorSpace"), resources, origin);
                    }
                    if (currentTransparencyResource is { } parent && !(kind == 1 && node.Type == 1))
                        parent.PatternTailDepth = Math.Max(parent.PatternTailDepth, checked(node.Depth + 1));
                    if (kind == 1 && node.Type == 1)
                        QueueTransparencyResource(node.Stream ?? throw budget.Malformed(origin), null, false, origin);
                    else if (kind == 1 && node.Type == 2 && TryGet(node.Dictionary, "ExtGState", out var state))
                        _ = ReadPatternTransparency(state, origin);
                }
            }
        }
        finally { resources = null!; budget.ReleaseStorage(1024); }
    }

    private SourcePatternDefinition ReadSourcePattern(Value raw, long origin)
    {
        var node = ExistingPatternSource(raw, 1, origin) ?? PatternSourceNode(raw, 1, origin);
        AdmitPatternSource(node, raw, origin);
        return node;
    }
    private SourcePatternDefinition ReadSourceShading(Value raw, long origin)
    {
        var node = ExistingPatternSource(raw, 2, origin) ?? PatternSourceNode(raw, 2, origin);
        AdmitPatternSource(node, raw, origin);
        return node;
    }
    private SourcePatternDefinition ReadSourceFunction(Value raw, long origin)
    {
        var node = ExistingPatternSource(raw, 3, origin) ?? PatternSourceNode(raw, 3, origin);
        AdmitPatternSource(node, raw, origin);
        return node;
    }

    private void AdmitPatternSource(SourcePatternDefinition root, Value raw, long origin)
    {
        budget.Check(); budget.Storage(1024, origin);
        SourcePatternFrame? frame = null;
        try
        {
            if (root.Complete) return;
            if (root.State == 1) throw budget.Malformed(origin);
            PreparePatternSource(root, raw, origin);
            Push(root, 1);
            while (frame is not null)
            {
                budget.Work(1, origin);
                if (frame.Pending is { } edge)
                {
                    frame.Pending = edge.Next;
                    if (edge.Node.State == 1) throw budget.Malformed(origin);
                    if (edge.Node.Complete) continue;
                    PreparePatternSource(edge.Node, edge.Node.Raw!, origin);
                    edge.Node.Raw = null;
                    Push(edge.Node, checked(frame.Depth + 1));
                    continue;
                }
                try { ValidatePatternSource(frame.Node, origin); }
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

    private void PreparePatternSource(SourcePatternDefinition node, Value raw, long origin)
    {
        node.Origin = raw is Reference source ? PatternObjectOrigin(source, origin) : origin;
        origin = node.Origin;
        bool stream = false;
        if (raw is Reference reference)
        {
            var header = ReadImportObject(reference);
            node.Dictionary = RequireDictionary(header.Value); stream = header.Stream;
            node.Stream = stream ? reference : null;
        }
        else node.Dictionary = RequireDictionary(PatternResolve(raw));
        var dictionary = node.Dictionary;
        node.Type = PatternInteger(dictionary, node.Kind == 1 ? "PatternType" : node.Kind == 2 ? "ShadingType" : "FunctionType", origin);
        if (node.Kind == 1)
        {
            if (node.Type == 1)
            {
                if (!stream) throw budget.Malformed(origin);
                RequireEdition(2, origin);
                var header = ReadPatternTilingHeader(dictionary, origin);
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
                var value = PatternResolve(function);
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
                if (PatternResolve(Required(dictionary, "Functions")) is not Array functions) throw budget.Malformed(origin);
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

    private (bool Uncolored, TextMatrix Matrix, Dictionary Resources) ReadPatternTilingHeader(Dictionary dictionary, long origin)
    {
        using var scratch = new PatternSourceScratch(this, origin);
        PatternSourceKeys(dictionary, "Type|PatternType|PaintType|TilingType|BBox|XStep|YStep|Resources|Matrix|Length|Filter|DecodeParms", origin);
        if (TryGet(dictionary, "Type", out var type)
            && (PatternResolve(type) is not Name name || !Matches(name.Bytes, "Pattern"))) throw budget.Malformed(origin);
        if (PatternInteger(dictionary, "PatternType", origin) != 1) throw budget.Malformed(origin);
        int paint = PatternInteger(dictionary, "PaintType", origin);
        if (paint is not (1 or 2)) throw budget.Malformed(origin);
        int tiling = PatternInteger(dictionary, "TilingType", origin);
        if (tiling is < 1 or > 3) throw budget.Malformed(origin);
        PatternBox(PatternNumbers(dictionary, "BBox", origin, scratch, true, 4), origin);
        double x = PatternNumber(Required(dictionary, "XStep"), origin);
        double y = PatternNumber(Required(dictionary, "YStep"), origin);
        PatternGeometricNumber(x, origin); PatternGeometricNumber(y, origin);
        if (x == 0 || y == 0) throw budget.Malformed(origin);
        var values = PatternNumbers(dictionary, "Matrix", origin, scratch, maximum: 6);
        var matrix = values.Length == 0 ? TextMatrix.Identity : PatternMatrix(values, origin);
        var resources = RequireDictionary(PatternResolve(Required(dictionary, "Resources")));
        return (paint == 2, matrix, resources);
    }

    private void ValidatePatternSource(SourcePatternDefinition node, long origin)
    {
        origin = node.Origin;
        using var scratch = new PatternSourceScratch(this, origin);
        var dictionary = node.Dictionary;
        if (node.Kind == 1)
        {
            if (node.Type == 1)
            {
                byte[]? data = null;
                try { data = ReadPatternPayload(node.Stream!, origin); node.PayloadLength = data.LongLength; }
                finally { if (data is not null) { var length = data.Length; RetireSecurityPayload(data); data = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
                return;
            }
            PatternSourceKeys(dictionary, "Type|PatternType|Shading|Matrix|ExtGState", origin);
            if (TryGet(dictionary, "Type", out var type)
                && (PatternResolve(type) is not Name name || !Matches(name.Bytes, "Pattern"))) throw budget.Malformed(origin);
            var values = PatternNumbers(dictionary, "Matrix", origin, scratch, maximum: 6);
            if (values.Length != 0) _ = PatternMatrix(values, origin);
            if (TryGet(dictionary, "ExtGState", out var state))
                _ = ReadPatternTransparency(state, origin);
            return;
        }
        if (node.Kind == 3)
        {
            ValidatePatternFunction(node, scratch, origin);
            return;
        }
        ValidatePatternShading(node, scratch, origin);
    }

    private void ValidatePatternFunction(SourcePatternDefinition node, PatternSourceScratch scratch, long origin)
    {
        var d = node.Dictionary;
        var domain = PatternNumbers(d, "Domain", origin, scratch, true, 32);
        var range = PatternNumbers(d, "Range", origin, scratch, node.Type is 0 or 4, 32);
        var dataBudget = SourcePatternBudget(origin);
        if (node.Type == 2)
        {
            PatternSourceKeys(d, "FunctionType|Domain|Range|C0|C1|N", origin);
            var c0 = PatternNumbers(d, "C0", origin, scratch, maximum: 16);
            var c1 = PatternNumbers(d, "C1", origin, scratch, maximum: 16);
            var exponent = PatternNumber(Required(d, "N"), origin);
            node.Shape = PatternFunctionData.ValidateExponential(domain, c0, c1, exponent, range, dataBudget);
        }
        else if (node.Type == 3)
        {
            PatternSourceKeys(d, "FunctionType|Domain|Range|Functions|Bounds|Encode", origin);
            var bounds = PatternNumbers(d, "Bounds", origin, scratch, true, budget.Limits.MaxGradientStops);
            var encode = PatternNumbers(d, "Encode", origin, scratch, true, checked(2 * Math.Min(budget.Limits.MaxGradientStops, int.MaxValue / 2)));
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
                    program = ReadPatternPayload(node.Stream!, origin, budget.Limits.MaxCalculatorProgramBytes, "MaxCalculatorProgramBytes");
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
            if (PatternResolve(Required(d, "Size")) is not Array sizes) throw budget.Malformed(origin);
            if (sizes.Items.Count is < 1 or > 16) throw UnsupportedTransparency(origin);
            var size = scratch.Integers(sizes.Items.Count, origin);
            for (int i = 0; i < size.Length; i++)
            {
                budget.Work(1, origin);
                if (PatternResolve(sizes.Items[i]) is not Number { Integer: > 0 and <= int.MaxValue } value) throw budget.Malformed(origin);
                size[i] = (int)value.Integer!.Value;
            }
            int bits = PatternInteger(d, "BitsPerSample", origin);
            int order = PatternInteger(d, "Order", origin, 1);
            var encode = PatternNumbers(d, "Encode", origin, scratch, maximum: 32);
            var decode = PatternNumbers(d, "Decode", origin, scratch, maximum: 32);
            byte[]? payload = null;
            try
            {
                payload = ReadPatternPayload(node.Stream!, origin);
                var facts = PatternFunctionData.ValidateSampled(domain, range, size, bits, order, encode, decode, payload, budget.Limits.MaxFunctionSamples, dataBudget);
                node.PayloadLength = payload.LongLength;
                node.Shape = new(facts.Inputs, facts.Outputs, domain[0], domain[1], facts.Inputs == 2 ? domain[2] : 0, facts.Inputs == 2 ? domain[3] : 0);
            }
            finally { if (payload is not null) { var length = payload.Length; RetireSecurityPayload(payload); payload = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
        }
    }

    private void ValidatePatternShading(SourcePatternDefinition node, PatternSourceScratch scratch, long origin)
    {
        var d = node.Dictionary;
        PatternSourceKeys(d, node.Type switch {
            1 => "ShadingType|ColorSpace|Background|BBox|AntiAlias|Domain|Matrix|Function",
            2 or 3 => "ShadingType|ColorSpace|Background|BBox|AntiAlias|Coords|Domain|Extend|Function",
            _ => "ShadingType|ColorSpace|Background|BBox|AntiAlias|BitsPerCoordinate|BitsPerComponent|BitsPerFlag|VerticesPerRow|Decode|Function|Length|Filter|DecodeParms"
        }, origin);
        node.Components = ReadPatternColorSpace(Required(d, "ColorSpace"), origin);
        if (node.Components <= 0) throw budget.Malformed(origin);
        if (ReadSourceColorSpace(Required(d, "ColorSpace"), origin).Kind == SourceColorSpaceKind.Indexed) throw MalformedColor(origin);
        var background = PatternNumbers(d, "Background", origin, scratch, maximum: 16);
        if (background.Length != 0 && background.Length != node.Components) throw budget.Malformed(origin);
        // PDF colors are clipped by the consumer; source out-of-range components
        // remain exact source values rather than authoring-policy rejections.
        var box = PatternNumbers(d, "BBox", origin, scratch, maximum: 4);
        if (box.Length != 0) PatternBox(box, origin);
        if (TryGet(d, "AntiAlias", out var antialias) && PatternResolve(antialias) is not Boolean) throw budget.Malformed(origin);
        var functions = PatternChildShapes(node, scratch, origin);
        if (node.Type <= 3)
        {
            int inputs = node.Type == 1 ? 2 : 1;
            var domain = PatternNumbers(d, "Domain", origin, scratch, maximum: inputs * 2);
            if (domain.Length == 0)
            {
                domain = scratch.Numbers(inputs * 2, origin);
                for (int i = 0; i < inputs; i++) { budget.Work(1, origin); domain[2 * i + 1] = 1; }
            }
            _ = PatternFunctionData.Domain(domain, SourcePatternBudget(origin));
            ValidatePatternFunctionSelection(node, functions, inputs, domain, origin);
            if (node.Type == 1)
            {
                var matrix = PatternNumbers(d, "Matrix", origin, scratch, maximum: 6);
                if (matrix.Length != 0) _ = PatternMatrix(matrix, origin);
                // Source Matrix defaults to identity under Table 78.
            }
            else
            {
                var coordinates = PatternNumbers(d, "Coords", origin, scratch, true, node.Type == 2 ? 4 : 6);
                if (coordinates.Length != (node.Type == 2 ? 4 : 6)) throw budget.Malformed(origin);
                for (int i = 0; i < coordinates.Length; i++) PatternGeometricNumber(coordinates[i], origin);
                if (node.Type == 2 && coordinates[0] == coordinates[2] && coordinates[1] == coordinates[3]) throw UnsupportedTransparency(origin);
                if (node.Type == 3 && (coordinates[2] < 0 || coordinates[5] < 0)) throw budget.Malformed(origin);
                if (TryGet(d, "Extend", out var raw))
                {
                    if (PatternResolve(raw) is not Array { Items.Count: 2 } extend) throw budget.Malformed(origin);
                    foreach (var value in extend.Items) { budget.Work(1, origin); if (PatternResolve(value) is not Boolean) throw budget.Malformed(origin); }
                }
            }
            return;
        }
        int coordinateBits = PatternInteger(d, "BitsPerCoordinate", origin);
        int componentBits = PatternInteger(d, "BitsPerComponent", origin);
        int flagBits = node.Type == 5 ? 0 : PatternInteger(d, "BitsPerFlag", origin);
        int columns = node.Type == 5 ? PatternInteger(d, "VerticesPerRow", origin) : 0;
        var decode = PatternNumbers(d, "Decode", origin, scratch, true, 36);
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
            data = ReadPatternPayload(node.Stream!, origin);
            var meshFacts = PatternMeshData.Validate(node.Type, coordinateBits, componentBits, flagBits, columns, decode, node.Components, function, data, budget.Limits.MaxMeshRecords, SourcePatternBudget(origin));
            node.PayloadLength = data.LongLength; node.MeshRecordCount = meshFacts.Records;
            if(RenderingObserving){long retained=checked(patternDefinitionStorage+PatternPayloadStorage(data.Length));node.MeshPayload=data;patternDefinitionStorage=retained;data=null;}
        }
        finally { if (data is not null) { var length = data.Length; RetireSecurityPayload(data); data = null; budget.ReleaseStorage(PatternPayloadStorage(length)); } }
    }
}

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record DirectPatternIdentity(Value Owner, int Slot) : Value;
    private sealed class SourcePatternDefinition(Value identity, int kind, SourcePatternDefinition? next)
    {
        internal readonly Value Identity = identity;
        internal readonly int Kind = kind;
        internal readonly SourcePatternDefinition? Next = next;
        internal Dictionary Dictionary = null!;
        internal Reference? Stream;
        internal Value? Raw;
        internal bool FunctionArray;
        internal int Type, PaintType, Components, MeshRecordCount, Depth = 1;
        internal long Origin;
        internal long PayloadLength;
        internal byte[]? MeshPayload;
        internal int MeshCoordinateBits,MeshComponentBits,MeshFlagBits,MeshColumns;
        internal byte State;
        internal bool Complete => State == 2;
        internal PatternFunctionShape Shape;
        internal PdfCalculatorProgram? Calculator;
        internal SourcePatternEdge? Children;
    }
    private sealed class SourcePatternEdge(SourcePatternDefinition node, SourcePatternEdge? next)
    {
        internal readonly SourcePatternDefinition Node = node;
        internal readonly SourcePatternEdge? Next = next;
    }
    private sealed class SourcePatternFrame(SourcePatternDefinition node, int depth, SourcePatternFrame? parent)
    {
        internal readonly SourcePatternDefinition Node = node;
        internal readonly int Depth = depth;
        internal readonly SourcePatternFrame? Parent = parent;
        internal SourcePatternEdge? Pending = node.Children;
    }
    private SourcePatternDefinition? sourcePatternDefinitions;
    private int sourcePatternCount, sourceShadingCount, sourceFunctionCount, sourcePatternInvocations;
    private long patternDefinitionStorage;
    private int patternTransparencyExtraDepth, sourcePatternMaximumDepth;

    private void PatternDefinitionStorage(long bytes, long origin)
    {
        budget.Check(); budget.Storage(bytes, origin); patternDefinitionStorage = checked(patternDefinitionStorage + bytes);
    }

    private void ResetPatternResources()
    {
        renderingFunctions=null;renderingFunctionCount=0;
        for (var node = sourcePatternDefinitions; node is not null; node = node.Next)
        {
            if (node.Calculator is { } calculator) System.Array.Clear(calculator.Instructions);
            node.Calculator = null;
            if(node.MeshPayload is { } mesh){RetireSecurityPayload(mesh);node.MeshPayload=null;}
        }
        sourcePatternDefinitions = null;
        sourcePatternCount = sourceShadingCount = sourceFunctionCount = sourcePatternInvocations = sourcePatternMaximumDepth = 0;
        long released = patternDefinitionStorage; patternDefinitionStorage = 0;
        budget.ReleaseStorage(released);
    }

    private Value ResourcePatternOwner(Dictionary resources)
    {
        for (var scope = transparencyResourceScopes; scope is not null; scope = scope.Next)
        { budget.Work(1); if (ReferenceEquals(scope.Dictionary, resources)) return scope.Owner; }
        return resources;
    }

    private SourcePatternDefinition? ExistingPatternSource(Value raw, int kind, long origin)
    {
        for (var node = sourcePatternDefinitions; node is not null; node = node.Next)
        {
            budget.Work(1, origin);
            if (node.Kind == kind && (SamePatternIdentity(node.Identity, raw) || ReferenceEquals(node.Dictionary, raw))) return node;
        }
        return null;
    }

    private SourcePatternDefinition PatternSourceNode(Value identity, int kind, long origin)
    {
        for (var item = sourcePatternDefinitions; item is not null; item = item.Next)
        {
            budget.Work(1, origin);
            bool same = SamePatternIdentity(identity, item.Identity);
            if (same && kind != item.Kind) throw budget.Malformed(origin);
            if (same) return item;
        }
        int count = kind == 1 ? sourcePatternCount : kind == 2 ? sourceShadingCount : sourceFunctionCount;
        int maximum = kind == 1 ? budget.Limits.MaxPatterns : kind == 2 ? budget.Limits.MaxShadings : budget.Limits.MaxFunctions;
        if (count >= maximum) throw budget.Limit(kind == 1 ? "MaxPatterns" : kind == 2 ? "MaxShadings" : "MaxFunctions", origin);
        PatternDefinitionStorage(512, origin); budget.Work(1, origin);
        var result = new SourcePatternDefinition(identity, kind, sourcePatternDefinitions);
        sourcePatternDefinitions = result;
        if (kind == 1) sourcePatternCount++; else if (kind == 2) sourceShadingCount++; else sourceFunctionCount++;
        return result;
    }

    private static bool SamePatternIdentity(Value left, Value right)
        => ReferenceEquals(left, right) || left is Reference a && right is Reference b && a == b
        || left is DirectPatternIdentity x && right is DirectPatternIdentity y && x.Slot == y.Slot
        && (ReferenceEquals(x.Owner, y.Owner) || x.Owner is Reference c && y.Owner is Reference d && c == d);

    private long PatternObjectOrigin(Reference identity, long fallback)
    {
        budget.Work(1, fallback);
        if (asyncLexer is not null)
            return TryAsyncEntry(identity.Object, out var asynchronous) && asynchronous.Generation == identity.Generation ? asynchronous.Offset : fallback;
        return index.TryGetValue(identity.Object, out var synchronous) && synchronous.Generation == identity.Generation ? synchronous.Offset : fallback;
    }

    private Value PatternSlotIdentity(Value raw, Value owner, int slot, long origin)
    {
        if (raw is Reference) return raw;
        for (var node = sourcePatternDefinitions; node is not null; node = node.Next)
        {
            budget.Work(1, origin);
            if (node.Identity is DirectPatternIdentity direct && direct.Slot == slot
                && (ReferenceEquals(owner, direct.Owner) || owner is Reference a && direct.Owner is Reference b && a == b)) return direct;
        }
        PatternDefinitionStorage(128, origin); budget.Work(1, origin);
        return new DirectPatternIdentity(owner, slot);
    }

    private void PatternSourceEdge(SourcePatternDefinition parent, SourcePatternDefinition child, long origin)
    {
        PatternDefinitionStorage(128, origin); budget.Work(1, origin);
        parent.Children = new(child, parent.Children);
    }

    private PatternDataBudget SourcePatternBudget(long origin)
        => new(steps => budget.Work(steps, origin), () => budget.Check(origin), budget.OperationName, source: true);

    private sealed class PatternAsyncContinuation : IDisposable
    {
        private BlankPageParser? owner;
        internal PatternAsyncContinuation(BlankPageParser owner, long origin)
        { owner.budget.Check(origin); owner.budget.Storage(1024, origin); this.owner = owner; }
        public void Dispose() { var parser = owner; owner = null; parser?.budget.ReleaseStorage(1024); }
    }

    private static PdfException PatternSourceException(PdfException error, long origin)
    {
        var result = new PdfException(error.Code, error.Operation, error.LimitName, error.FeatureId, origin, error.RecoveryFailureReason);
        if (error.Data.Contains("PdfLibrary.CleanupFailed")) result.Data["PdfLibrary.CleanupFailed"] = true;
        if (error.Data["PdfLibrary.CalculatorReason"] is string reason) result.Data["PdfLibrary.CalculatorReason"] = reason;
        return result;
    }

    private void PatternInvocation(long origin)
    {
        budget.Work(1, origin);
        if (sourcePatternInvocations >= budget.Limits.MaxPatternInvocations) throw budget.Limit("MaxPatternInvocations", origin);
        sourcePatternInvocations++;
    }

    private void PatternSourceKeys(Dictionary dictionary, string allowed, long origin)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin); bool found = false;
            int start = 0;
            for (int i = 0; i <= allowed.Length; i++)
            {
                budget.Work(1, origin);
                if (i != allowed.Length && allowed[i] != '|') continue;
                int length = i - start;
                if (length == pair.Key.Length)
                {
                    bool same = true;
                    for (int j = 0; j < length; j++) { budget.Work(1, origin); if (pair.Key[j] != allowed[start + j]) { same = false; break; } }
                    if (same) { found = true; break; }
                }
                start = i + 1;
            }
            if (!found) throw UnsupportedTransparency(origin);
        }
    }

    private static long PatternNumericStorage(int length) => checked(64L + 8L * length);
    private void PatternGeometricNumber(double value, long origin)
    {
        budget.Work(1, origin);
        if (!double.IsFinite(value)) throw budget.Malformed(origin);
        if (Math.Abs(value) > 1_000_000) throw UnsupportedTransparency(origin);
    }
    private TextMatrix PatternMatrix(double[] values, long origin)
    {
        if (values.Length != 6) throw budget.Malformed(origin);
        for (int i = 0; i < values.Length; i++) PatternGeometricNumber(values[i], origin);
        double determinant = values[0] * values[3] - values[1] * values[2];
        if (determinant == 0 || !double.IsFinite(determinant)) throw UnsupportedTransparency(origin);
        for (int i = 0; i < 4; i++) PatternGeometricNumber(values[i] / determinant, origin);
        PatternGeometricNumber((values[2] * values[5] - values[3] * values[4]) / determinant, origin);
        PatternGeometricNumber((values[1] * values[4] - values[0] * values[5]) / determinant, origin);
        return new(values[0], values[1], values[2], values[3], values[4], values[5]);
    }
    private void PatternBox(double[] values, long origin)
    {
        if (values.Length != 4) throw budget.Malformed(origin);
        for (int i = 0; i < values.Length; i++) PatternGeometricNumber(values[i], origin);
        if (values[0] >= values[2] || values[1] >= values[3]) throw budget.Malformed(origin);
    }

    private void ValidateRedactionPatternDefinition(SourcePatternDefinition node, long origin)
    {
        var operation = redactionOperation;
        if (operation is null) return;
        using var scratch = new PatternSourceScratch(this, origin);
        var dictionary = node.Dictionary;
        if (node.Kind != 1 || node.Type != 1 || node.PaintType != 1 || node.Stream is null
            || PatternInteger(dictionary, "PatternType", origin) != 1
            || PatternInteger(dictionary, "PaintType", origin) != 1
            || PatternInteger(dictionary, "TilingType", origin) != 1)
            throw operation.Unsupported("I64-image-pattern-closure");
        var box = PatternNumbers(dictionary, "BBox", origin, scratch, true, 4);
        if (box.Length != 4 || box[0] != 0 || box[1] != 0 || box[2] != 1 || box[3] != 1
            || PatternNumber(Required(dictionary, "XStep"), origin) != 1
            || PatternNumber(Required(dictionary, "YStep"), origin) != 1)
            throw operation.Unsupported("I64-image-pattern-closure");
        var matrix = PatternNumbers(dictionary, "Matrix", origin, scratch, maximum: 6);
        if (matrix.Length != 0 && (matrix.Length != 6 || matrix[0] != 1 || matrix[1] != 0
            || matrix[2] != 0 || matrix[3] != 1 || matrix[4] != 0 || matrix[5] != 0))
            throw operation.Unsupported("I64-image-pattern-closure");
        if (!TryGet(dictionary, "Resources", out var rawResources) || rawResources is not Reference
            || PatternResolve(rawResources) is not Dictionary)
            throw operation.Unsupported("I64-image-pattern-closure");
    }

    private sealed class PatternScratchItem(object value, long storage, PatternScratchItem? next)
    {
        internal object? Value = value;
        internal readonly long Storage = storage;
        internal PatternScratchItem? Next = next;
    }
    private sealed class PatternSourceScratch : IDisposable
    {
        private BlankPageParser? owner;
        private PatternScratchItem? items;
        internal PatternSourceScratch(BlankPageParser owner, long origin)
        { owner.budget.Check(); owner.budget.Storage(512, origin); this.owner = owner; }
        private void Reserve(long storage, long origin)
        { owner!.budget.Check(); owner.budget.Storage(checked(storage + 128), origin); }
        internal double[] Numbers(int length, long origin)
        {
            if ((uint)length > (uint)System.Array.MaxLength) throw owner!.budget.Limit("MaxAccountedStorageBytes", origin);
            long storage = PatternNumericStorage(length); Reserve(storage, origin);
            try
            {
                owner!.budget.Work(length, origin); var result = new double[length];
                items = new(result, storage + 128, items); return result;
            }
            catch { owner!.budget.ReleaseStorage(storage + 128); throw; }
        }
        internal int[] Integers(int length, long origin)
        {
            if ((uint)length > (uint)System.Array.MaxLength) throw owner!.budget.Limit("MaxAccountedStorageBytes", origin);
            long storage = checked(64L + 4L * length); Reserve(storage, origin);
            try
            {
                owner!.budget.Work(length, origin); var result = new int[length];
                items = new(result, storage + 128, items); return result;
            }
            catch { owner!.budget.ReleaseStorage(storage + 128); throw; }
        }
        internal PatternFunctionShape[] Shapes(int length, long origin)
        {
            if ((uint)length > (uint)System.Array.MaxLength) throw owner!.budget.Limit("MaxAccountedStorageBytes", origin);
            long storage = checked(64L + (long)System.Runtime.CompilerServices.Unsafe.SizeOf<PatternFunctionShape>() * length); Reserve(storage, origin);
            try
            {
                owner!.budget.Work(length, origin); var result = new PatternFunctionShape[length];
                items = new(result, storage + 128, items); return result;
            }
            catch { owner!.budget.ReleaseStorage(storage + 128); throw; }
        }
        public void Dispose()
        {
            var parser = owner; owner = null; if (parser is null) return;
            while (items is not null)
            { var item = items; items = item.Next; item.Next = null; item.Value = null; parser.budget.ReleaseStorage(item.Storage); }
            parser.budget.ReleaseStorage(512);
        }
    }

    private PatternFunctionShape[] PatternChildShapes(SourcePatternDefinition node, PatternSourceScratch scratch, long origin)
    {
        int count = 0;
        for (var child = node.Children; child is not null; child = child.Next) { budget.Work(1, origin); count = checked(count + 1); }
        var result = scratch.Shapes(count, origin); int index = 0;
        for (var child = node.Children; child is not null; child = child.Next)
        { budget.Work(1, origin); if (!child.Node.Complete) throw budget.Malformed(origin); result[index++] = child.Node.Shape; }
        return result;
    }

    private void ValidatePatternFunctionSelection(SourcePatternDefinition node, PatternFunctionShape[] functions,
        int inputs, double[] domain, long origin, bool constant = false)
    {
        if (domain.Length != 2 * inputs || functions.Length != (node.FunctionArray ? node.Components : 1)) throw budget.Malformed(origin);
        for (int i = 0; i < functions.Length; i++)
        {
            budget.Work(1, origin); var function = functions[i];
            if (function.Inputs != inputs || function.Outputs != (node.FunctionArray ? 1 : node.Components)) throw budget.Malformed(origin);
            if (domain[0] < function.DomainStart || domain[1] > function.DomainEnd
                || inputs == 2 && (domain[2] < function.SecondDomainStart || domain[3] > function.SecondDomainEnd)) throw UnsupportedTransparency(origin);
            if (!constant && (domain[0] >= domain[1] || inputs == 2 && domain[2] >= domain[3])) throw UnsupportedTransparency(origin);
        }
    }
}

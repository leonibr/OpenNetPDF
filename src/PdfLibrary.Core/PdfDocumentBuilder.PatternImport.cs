namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int copiedPatternCount, copiedShadingCount, copiedFunctionCount;
    private long copiedPatternDataBytes;
    private readonly record struct CopiedPatternCounts(int Patterns, int Shadings, int Functions, long Data);
    private sealed record CopiedPatternSeen(CopiedPdfValue Value, CopiedPatternSeen? Next);

    private CopiedPatternCounts CountCopiedPatterns(CopiedPdfObject[] objects, CopiedPdfValue[] scopes,
        Action<long> charge, Action<long> reserve, Action<long> release, bool admitting, string operation)
    {
        var storage = ImportArrayStorage(CopiedEmitFrameCapacity, 32); reserve(storage);
        CopiedTransparencyFrame[]? frames = null; CopiedPatternSeen? seen = null; long seenStorage = 0, data = 0;
        var patterns = 0; var shadings = 0; var functions = 0;
        try
        {
            charge(CopiedEmitFrameCapacity); frames = new CopiedTransparencyFrame[CopiedEmitFrameCapacity];
            foreach (var item in objects)
            {
                if (item.OptionalMetadata) { charge(1); continue; }
                charge(1); Visit(item.Value);
                data = checked(data + item.PatternDecodedBytes);
                if (admitting)
                {
                    RequireCapacity(options.MaxMeshRecords, item.PatternMeshRecords, "MaxMeshRecords", operation);
                    RequireCapacity(options.MaxPatternDataBytes - patternDataBytes - copiedPatternDataBytes, data, "MaxPatternDataBytes", operation);
                }
            }
            foreach (var scope in scopes) { charge(1); Visit(scope); }
            return new(patterns, shadings, functions, data);
        }
        finally { frames = null; seen = null; release(storage + seenStorage); }

        void Visit(CopiedPdfValue root)
        {
            var depth = 1; frames![0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                    if (frame.Next == 0 && value.Kind == CopiedPdfKind.Dictionary) Definition(value);
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw ImportLimit("MaxDirectNesting");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }

        void Definition(CopiedPdfValue value)
        {
            var kind = 0; CopiedPdfValue? functionType = null;
            foreach (var entry in value.Entries)
            {
                charge(1);
                if (CopiedKey(entry.Name, "PatternType", charge)) kind = 1;
                if (CopiedKey(entry.Name, "ShadingType", charge)) kind = 2;
                if (CopiedKey(entry.Name, "FunctionType", charge)) { kind = 3; functionType = CopiedDereference(entry.Value, charge); }
            }
            if (kind == 0) return;
            for (var item = seen; item is not null; item = item.Next) { charge(1); if (ReferenceEquals(item.Value, value)) return; }
            reserve(256); seenStorage += 256; charge(1); seen = new(value, seen);
            if (kind == 1) patterns++; else if (kind == 2) shadings++; else functions++;
            if (!admitting) return;
            RequireCapacity(options.MaxPatterns, (long)patternCount + copiedPatternCount + patterns, "MaxPatterns", operation);
            RequireCapacity(options.MaxShadings, (long)patternShadingCount + copiedShadingCount + shadings, "MaxShadings", operation);
            RequireCapacity(options.MaxFunctions, (long)patternFunctionCount + copiedFunctionCount + functions, "MaxFunctions", operation);
            if (kind != 3 || functionType?.Integer is not { } type) return;
            if (type == 3)
            {
                var children = Field(value, "Functions");
                RequireCapacity(options.MaxGradientStops, children.Items.Length, "MaxGradientStops", operation);
            }
            if (type == 0)
            {
                var size = Field(value, "Size"); var range = Field(value, "Range"); long samples = range.Items.Length / 2;
                foreach (var dimension in size.Items)
                {
                    charge(1); var integer = CopiedDereference(dimension, charge).Integer ?? throw new InvalidOperationException("Missing admitted sample dimension.");
                    if (integer <= 0 || samples > options.MaxFunctionSamples / integer) throw ContentLimit("MaxFunctionSamples", operation);
                    samples *= integer;
                }
                RequireCapacity(options.MaxFunctionSamples, samples, "MaxFunctionSamples", operation);
            }
        }
        CopiedPdfValue Field(CopiedPdfValue value, string key)
        {
            foreach (var entry in value.Entries) { charge(1); if (CopiedKey(entry.Name, key, charge)) return CopiedDereference(entry.Value, charge); }
            throw new InvalidOperationException("An admitted function field is missing.");
        }
    }

    private void AdmitCopiedPatterns(CopiedPdfBatch batch, CopiedPdfValue[] resources,
        Action<long> charge, Action<long> reserve, Action<long> release, string operation)
    {
        RequireCapacity(options.MaxPatternDepth, batch.PatternDepth, "MaxPatternDepth", operation);
        RequireCapacity(options.MaxPatternInvocations, batch.PatternInvocations, "MaxPatternInvocations", operation);
        var counts = CountCopiedPatterns(batch.Objects, resources, charge, reserve, release, true, operation);
        batch.Patterns = counts.Patterns; batch.Shadings = counts.Shadings; batch.Functions = counts.Functions; batch.PatternDataBytes = counts.Data;
    }
}

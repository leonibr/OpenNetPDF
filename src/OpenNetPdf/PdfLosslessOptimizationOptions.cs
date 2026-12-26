namespace OpenNetPdf;

/// <summary>Explicit physical save optimization. This does not erase source data.</summary>
public sealed class PdfLosslessOptimizationOptions
{
    public bool DeduplicateResources { get; init; }
    public bool RemoveUnusedResources { get; init; }
    public bool RecompressStreams { get; init; }
    public PdfOptimizationLimits Limits { get; init; } = new();
}

/// <summary>Additional finite ceilings; builder and save limits still apply.</summary>
public sealed class PdfOptimizationLimits
{
    public int MaxOptimizationObjects { get; init; } = 100000;
    public long MaxOptimizationEdges { get; init; } = 1000000;
    public int MaxOptimizationDepth { get; init; } = 64;
    public long MaxOptimizationComparedBytes { get; init; } = 67108864;
    public long MaxOptimizationDecodedBytes { get; init; } = 134217728;
    public long MaxOptimizationEncodedBytes { get; init; } = 134217728;
    public long MaxOptimizationStreamBytes { get; init; } = 33554432;
    public long MaxOptimizationAccountedStorageBytes { get; init; } = 33554432;
    public long MaxOptimizationWork { get; init; } = 10000000;
    public int MaxOptimizationDiagnostics { get; init; } = 128;
}

internal readonly record struct OptimizationSettings(bool Deduplicate,bool RemoveUnused,bool Recompress, int Objects,long Edges,int Depth,
    long Compared,long Decoded,long Encoded,long Stream,long Storage,long Work,int Diagnostics)
{
    internal static OptimizationSettings? Snapshot(PdfLosslessOptimizationOptions? value,string operation)
    {
        if(value is null)return null;
        var result=FromLimits(value.Limits??throw new ArgumentException("Optimization limits are required.","options"))
            with { Deduplicate=value.DeduplicateResources, RemoveUnused=value.RemoveUnusedResources, Recompress=value.RecompressStreams };
        return result.Deduplicate||result.RemoveUnused||result.Recompress?result:null;
    }
    internal static OptimizationSettings FromLimits(PdfOptimizationLimits limits)
    {
        var result=new OptimizationSettings(false,false,false,limits.MaxOptimizationObjects,
            limits.MaxOptimizationEdges,limits.MaxOptimizationDepth,limits.MaxOptimizationComparedBytes,
            limits.MaxOptimizationDecodedBytes,limits.MaxOptimizationEncodedBytes,limits.MaxOptimizationStreamBytes,
            limits.MaxOptimizationAccountedStorageBytes,limits.MaxOptimizationWork,limits.MaxOptimizationDiagnostics);
        if(result.Objects<=0||result.Edges<=0||result.Depth<=0||result.Compared<=0||result.Decoded<=0||result.Encoded<=0
            ||result.Stream<=0||result.Storage<=0||result.Work<=0||result.Diagnostics<=0)
            throw new ArgumentOutOfRangeException("options","Positive optimization limits are required.");
        return result;
    }
    internal static OptimizationSettings? Combine(OptimizationSettings? lossless,LossyImageSettings? lossy)
    {
        if(lossy is null)return lossless;
        if(lossless is not { } a)return lossy.Value.Limits;
        var b=lossy.Value.Limits;
        return new(a.Deduplicate,a.RemoveUnused,a.Recompress,Math.Min(a.Objects,b.Objects),Math.Min(a.Edges,b.Edges),Math.Min(a.Depth,b.Depth),
            Math.Min(a.Compared,b.Compared),Math.Min(a.Decoded,b.Decoded),Math.Min(a.Encoded,b.Encoded),Math.Min(a.Stream,b.Stream),
            Math.Min(a.Storage,b.Storage),Math.Min(a.Work,b.Work),Math.Min(a.Diagnostics,b.Diagnostics));
    }
}

namespace OpenNetPdf;

public enum PdfOptimizationReason
{
    IdentityPreserved,CyclicResourcePreserved,ExecutableResourcePreserved,
    TerminalCodecPreserved,UnsupportedFilterPreserved,RecompressionNotSmaller
}

public sealed class PdfOptimizationReportEntry
{
    public PdfOptimizationReason Reason{get;}
    public long OccurrenceCount{get;}
    internal PdfOptimizationReportEntry(PdfOptimizationReason reason,long count){Reason=reason;OccurrenceCount=count;}
}

/// <summary>Detached actual physical-plan facts, not size or performance promises.</summary>
public sealed class PdfOptimizationReport
{
    public bool DeduplicationRequested{get;}
    public bool UnusedResourcesRequested{get;}
    public bool RecompressionRequested{get;}
    public long BaselineIndirectObjects{get;}
    public long OutputIndirectObjects{get;}
    public long DeduplicatedObjects{get;}
    public long RemovedResourceBindings{get;}
    public long AdditionalUnreachableObjects{get;}
    public long RecompressedStreams{get;}
    public long? BaselineEncodedStreamBytes{get;}
    public long? OutputEncodedStreamBytes{get;}
    public IReadOnlyList<PdfOptimizationReportEntry> Entries{get;}
    internal PdfOptimizationReport(long baseline,long removed,PdfOptimizationReportEntry[] entries,bool deduplicate=true,bool removeUnused=false,long bindings=0,long unreachable=0,
        bool recompress=false,long recompressed=0,long? baselineBytes=null,long? outputBytes=null)
    {
        DeduplicationRequested=deduplicate;UnusedResourcesRequested=removeUnused;BaselineIndirectObjects=baseline;DeduplicatedObjects=removed;
        RemovedResourceBindings=bindings;AdditionalUnreachableObjects=unreachable;
        RecompressionRequested=recompress;RecompressedStreams=recompressed;BaselineEncodedStreamBytes=baselineBytes;OutputEncodedStreamBytes=outputBytes;
        OutputIndirectObjects=checked(baseline-removed-unreachable);Entries=Array.AsReadOnly(entries);
    }

    internal PdfOptimizationReport(PdfOptimizationReport source,long baselineObjects,long outputObjects,long baselineBytes,long outputBytes)
    {
        DeduplicationRequested=source.DeduplicationRequested;UnusedResourcesRequested=source.UnusedResourcesRequested;
        RecompressionRequested=source.RecompressionRequested;BaselineIndirectObjects=baselineObjects;OutputIndirectObjects=outputObjects;
        DeduplicatedObjects=source.DeduplicatedObjects;RemovedResourceBindings=source.RemovedResourceBindings;
        AdditionalUnreachableObjects=source.AdditionalUnreachableObjects;RecompressedStreams=source.RecompressedStreams;
        BaselineEncodedStreamBytes=baselineBytes;OutputEncodedStreamBytes=outputBytes;Entries=source.Entries;
    }
}

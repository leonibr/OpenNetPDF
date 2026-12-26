namespace OpenNetPdf;

/// <summary>Detached layout and staging facts; not interoperability or performance measurements.</summary>
public sealed class PdfLinearizationReport
{
    public string Profile => "PDF1.7-AnnexF-ClassicXref";
    public long FileLength { get; }
    public int FirstPageIndex => 0;
    public int FirstPageObjectNumber { get; }
    public long FirstPageEndOffset { get; }
    public long FirstPageXrefOffset { get; }
    public long MainXrefOffset { get; }
    public long MainXrefEntryOffset { get; }
    public long PrimaryHintOffset { get; }
    public long PrimaryHintLength { get; }
    public long HintDataBytes { get; }
    public IReadOnlyList<string> HintTables { get; }
    public int StagingPasses { get; }
    public int BaselineLayoutPasses { get; }
    public int DestinationWritePasses { get; }
    public long ScratchBytesWritten { get; }
    public long ScratchBytesRead { get; }
    public long ScratchSeekCount { get; }
    public long DestinationSeekCount => 0;
    public bool UsedExternalScratch { get; }

    internal PdfLinearizationReport(long fileLength, int firstPageObject, long firstPageEnd,
        long frontXref, long mainXref, long mainEntry, long hintOffset, long hintLength,
        long hintBytes, string[] ownedHintTables, int stagingPasses, int baselinePasses,
        int destinationPasses, long written, long read, long seeks, bool external)
    {
        FileLength = fileLength; FirstPageObjectNumber = firstPageObject;
        FirstPageEndOffset = firstPageEnd; FirstPageXrefOffset = frontXref;
        MainXrefOffset = mainXref; MainXrefEntryOffset = mainEntry;
        PrimaryHintOffset = hintOffset; PrimaryHintLength = hintLength; HintDataBytes = hintBytes;
        HintTables = Array.AsReadOnly(ownedHintTables);
        StagingPasses = stagingPasses; BaselineLayoutPasses = baselinePasses;
        DestinationWritePasses = destinationPasses; ScratchBytesWritten = written;
        ScratchBytesRead = read; ScratchSeekCount = seeks; UsedExternalScratch = external;
    }
}

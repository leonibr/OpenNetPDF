namespace OpenNetPdf.Samples.Web;

// Fixed public-API blank import recipes. Implemented — verification deferred.
internal static partial class PageImportSample
{
    internal const int SourceLimit = 65_536;
    internal const int OutputLimit = 262_144;
    internal enum Preset { Reorder, Duplicate, SplitFirst, SplitSecond, SplitThird }

    private static int[] Selection(Preset preset) => preset switch
    {
        Preset.Reorder => [2, 0, 1],
        Preset.Duplicate => [1, 1, 0],
        Preset.SplitFirst => [0],
        Preset.SplitSecond => [1],
        Preset.SplitThird => [2],
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static PdfBuildOptions BuildOptions() => new()
    {
        MaxPages = 3, MaxIndirectObjects = 32, MaxFonts = 1, MaxImages = 1,
        MaxContentCommandsPerPage = 1, MaxGraphicsStateDepth = 1,
        MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 196_608,
        MaxLifetimeImageDecodedBytes = 65_536, MaxTextCodeUnitsPerRun = 1,
        MaxLifetimeTextCodeUnits = 1, MaxDocumentInfoBytes = 1024,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 2_000_000,
        MaxLifetimeWork = 20_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = SourceLimit, MaxPages = 3,
        MaxIndirectObjects = 32, MaxDirectNesting = 16,
        MaxReferenceTraversalDepth = 16, MaxTokenBytes = 1024,
        MaxCollectionEntries = 64, MaxContentOperatorsPerPage = 1,
        MaxGraphicsStateDepth = 1, MaxContentBytesPerStream = SourceLimit,
        MaxLifetimeContentBytes = 196_608, MaxDocumentInfoBytes = 1024,
        MaxImageEncodedBytes = SourceLimit, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageMarkers = 64, MaxImageResources = 1,
        MaxImageMaskResources = 1, MaxImageDecodedBytes = 16_384,
        MaxFilterChainLength = 1, MaxPredictorRowBytes = 1024,
        MaxScratchBytes = SourceLimit, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfImportOptions ImportOptions(int maxPages = 3) => new()
    {
        MaxPagesPerImport = maxPages, MaxCopiedBytes = SourceLimit,
        MaxClosureObjects = 32, MaxReferenceDepth = 16,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfSaveOptions SaveOptions(int limit) => new()
    {
        LeaveOpen = true, MaxOutputBytes = limit,
        ContentCompression = PdfContentCompression.None,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static void WriteSource(Stream source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var builder = PdfDocumentBuilder.Create(BuildOptions());
        builder.AddPage(new PdfPageSize(612, 792));
        token.ThrowIfCancellationRequested();
        builder.AddPage(new PdfPageSize(420, 595));
        token.ThrowIfCancellationRequested();
        builder.AddPage(new PdfPageSize(300, 300));
        builder.Save(source, SaveOptions(SourceLimit), token);
        token.ThrowIfCancellationRequested();
    }

    internal static byte[] Download(Preset preset, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var destination = PdfDocumentBuilder.Create(BuildOptions());
        // This complete source/reader scope ends before destination Save.
        using (var source = new MemoryStream(new byte[SourceLimit], writable: true))
        {
            source.SetLength(0);
            WriteSource(source, token);
            source.Position = 0;
            using var document = PdfDocument.Open(source, OpenOptions(), token);
            destination.ImportPages(document, Selection(preset), ImportOptions(), token);
        }

        token.ThrowIfCancellationRequested();
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0);
        destination.Save(output, SaveOptions(OutputLimit), token);
        token.ThrowIfCancellationRequested();
        var bytes = output.ToArray();
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    internal static void PageQuota(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var destination = PdfDocumentBuilder.Create(BuildOptions());
        using var source = new MemoryStream(new byte[SourceLimit], writable: true);
        source.SetLength(0);
        WriteSource(source, token);
        source.Position = 0;
        using var document = PdfDocument.Open(source, OpenOptions(), token);
        // Count 3 exceeds the per-call cap 2, independently of destination cap 3.
        destination.ImportPages(document, new[] { 2, 0, 1 }, ImportOptions(2), token);
        throw new InvalidOperationException("The fixed import page quota unexpectedly admitted three pages.");
    }
}

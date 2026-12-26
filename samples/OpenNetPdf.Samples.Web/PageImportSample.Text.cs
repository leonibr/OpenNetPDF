namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    internal enum TextPreset { Full, Subset, FullSplit, SubsetSplit, Combine }
    private const int TextSourceLimit = 262_144, TextOutputLimit = 1_048_576;

    private static PdfBuildOptions TextBuildOptions() => new()
    {
        MaxPages = 4, MaxIndirectObjects = 128, MaxFonts = 4, MaxImages = 1,
        MaxContentCommandsPerPage = 128, MaxGraphicsStateDepth = 8,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxLifetimeImageDecodedBytes = 65_536, MaxTextCodeUnitsPerRun = 256,
        MaxLifetimeTextCodeUnits = 4096, MaxDocumentInfoBytes = 1024,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 32_000_000,
        MaxLifetimeWork = 128_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfOpenOptions TextOpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = TextSourceLimit, MaxPages = 4,
        MaxIndirectObjects = 128, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 32,
        MaxTokenBytes = 4096, MaxCollectionEntries = 512,
        MaxContentOperatorsPerPage = 512, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = 131_072, MaxLifetimeContentBytes = 4_194_304,
        MaxDocumentInfoBytes = 1024, MaxAccountedStorageBytes = 67_108_864,
        MaxWorkPerOperation = 32_000_000, MaxLifetimeWork = 128_000_000,
        MaxImageEncodedBytes = 65_536, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageMarkers = 64, MaxImageResources = 1, MaxImageMaskResources = 1,
        MaxImageDecodedBytes = 16_384, MaxFilterChainLength = 4,
        MaxPredictorRowBytes = 1024, MaxScratchBytes = TextSourceLimit,
        Deadline = TimeSpan.FromSeconds(30)
    };

    private static byte[] ImportFontBytes(CancellationToken token)
    {
        using var source = typeof(PageImportSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed sample font is missing.");
        var bytes = new byte[46_016]; var offset = 0;
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            var count = source.Read(bytes.AsSpan(offset, Math.Min(1024, bytes.Length - offset)));
            if (count == 0) throw new InvalidOperationException("The fixed sample font is truncated.");
            offset += count;
        }
        token.ThrowIfCancellationRequested();
        if (source.ReadByte() != -1) throw new InvalidOperationException("The fixed sample font has extra bytes.");
        return bytes;
    }

    private static void WriteTextSource(Stream destination, PdfFontEmbeddingMode mode,
        bool compressed, CancellationToken token)
    {
        using var fontSource = new MemoryStream(ImportFontBytes(token), writable: false);
        using var builder = PdfDocumentBuilder.Create(TextBuildOptions());
        var font = builder.EmbedTrueTypeFont(fontSource, new PdfFontOptions {
            LeaveOpen = true, EmbeddingMode = mode, MaxInputBytes = 65_536,
            MaxTables = 32, MaxGlyphs = 512, MaxSubsetBytes = 65_536,
            MaxSubsetDepth = 64, MaxSubsetEdges = 4096
        }, token);
        var first = builder.AddPage(new PdfPageSize(612, 792));
        first.DrawText(font, "H mixed vector and text", 40, 700, 18, token);
        DrawImportVector(first, token);
        DrawImportVector(builder.AddPage(new PdfPageSize(420, 595)), token);
        var third = builder.AddPage(new PdfPageSize(300, 300));
        third.DrawText(font, "H shared page font", 20, 250, 14, token);
        DrawImportVector(third, token);
        builder.Save(destination, new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = TextSourceLimit,
            ContentCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None,
            Deadline = TimeSpan.FromSeconds(30) }, token);
    }

    private static void DrawImportVector(PdfPageBuilder page, CancellationToken token)
    {
        page.SaveGraphicsState(token);
        page.Transform(1, 0, 0, 1, 10, 20, token);
        page.MoveTo(20, 20, token); page.LineTo(100, 20, token);
        page.LineTo(100, 80, token); page.LineTo(20, 80, token);
        page.ClosePath(token); page.Clip(PdfFillRule.Nonzero, token); page.EndPath(token);
        page.MoveTo(30, 30, token); page.CurveTo(45, 70, 65, 70, 90, 30, token);
        page.Stroke(token); page.RestoreGraphicsState(token);
    }

    private static void ImportTextSource(PdfDocumentBuilder destination, PdfFontEmbeddingMode mode,
        int[] selection, bool compressed, CancellationToken token)
    {
        using var source = new MemoryStream(new byte[TextSourceLimit], writable: true);
        source.SetLength(0); WriteTextSource(source, mode, compressed, token); source.Position = 0;
        using var document = PdfDocument.Open(source, TextOpenOptions(), token);
        destination.ImportPages(document, selection, new PdfImportOptions {
            MaxPagesPerImport = 3, MaxCopiedBytes = 1_048_576,
            MaxClosureObjects = 128, MaxReferenceDepth = 32,
            Deadline = TimeSpan.FromSeconds(30)
        }, token);
    }

    internal static async Task<byte[]> TextDownload(TextPreset preset, bool asyncSave,
        bool compressed, CancellationToken token)
    {
        using var destination = PdfDocumentBuilder.Create(TextBuildOptions());
        if (preset == TextPreset.Combine)
        {
            // Independent sources each use /F1; their scoped dictionaries are retained.
            ImportTextSource(destination, PdfFontEmbeddingMode.Subset, [2], compressed, token);
            ImportTextSource(destination, PdfFontEmbeddingMode.Full, [0], compressed, token);
            ImportTextSource(destination, PdfFontEmbeddingMode.Subset, [0], compressed, token);
        }
        else
        {
            var subset = preset is TextPreset.Subset or TextPreset.SubsetSplit;
            var split = preset is TextPreset.FullSplit or TextPreset.SubsetSplit;
            ImportTextSource(destination, subset ? PdfFontEmbeddingMode.Subset : PdfFontEmbeddingMode.Full,
                split ? [2] : [2, 0, 1], compressed, token);
        }
        // Every source/reader/font-source scope has ended before this Save.
        using var output = new MemoryStream(new byte[TextOutputLimit], writable: true);
        output.SetLength(0);
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = TextOutputLimit,
            ContentCompression = compressed ? PdfContentCompression.Flate : PdfContentCompression.None,
            Deadline = TimeSpan.FromSeconds(30) };
        if (asyncSave) await destination.SaveAsync(output, options, token);
        else destination.Save(output, options, token);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }
}

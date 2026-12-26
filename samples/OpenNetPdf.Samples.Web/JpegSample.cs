namespace OpenNetPdf.Samples.Web;

// Live fixed-input managed recipes: implemented — verification deferred.
internal static class JpegSample
{
    internal enum Preset { Gray, Rgb, Reuse }
    internal const int SourceLimit = 65536;
    internal const int OutputLimit = 262144;
    private sealed record Fixture(string Resource, int Bytes, string Interpretation);
    private static readonly Fixture Gray = new("sample-jpeg-gray.jpg", 1573, "Gray");
    private static readonly Fixture Rgb = new("sample-jpeg-rgb.jpg", 3584, "YCbCr");

    private static Fixture Select(Preset preset) => preset switch
    {
        Preset.Gray => Gray,
        Preset.Rgb or Preset.Reuse => Rgb,
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static byte[] FixtureBytes(Fixture fixture, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(JpegSample).Assembly.GetManifestResourceStream(fixture.Resource)
            ?? throw new InvalidOperationException("The fixed JPEG fixture is missing.");
        if (fixture.Bytes > SourceLimit) throw new InvalidOperationException("The fixed JPEG fixture exceeds its hosting bound.");
        var bytes = new byte[fixture.Bytes];
        var offset = 0;
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            var read = resource.Read(bytes, offset, Math.Min(1024, bytes.Length - offset));
            if (read == 0) throw new InvalidOperationException("The fixed JPEG fixture is truncated.");
            offset += read;
        }
        token.ThrowIfCancellationRequested();
        if (resource.ReadByte() != -1)
            throw new InvalidOperationException("The fixed JPEG fixture exceeds its exact expected extent.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static PdfJpegOptions ImageOptions(long pixels = 4096) => new()
    {
        LeaveOpen = true, MaxInputBytes = SourceLimit, MaxDimension = 64,
        MaxPixels = pixels, MaxMarkers = 1024
    };

    private static PdfBuildOptions BuildOptions() => new()
    {
        MaxImages = 1, MaxPages = 2, MaxContentCommandsPerPage = 8,
        MaxIndirectObjects = 32, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
        MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 131_072,
        Deadline = TimeSpan.FromSeconds(30)
    };

    internal static byte[] Download(Preset preset, CancellationToken token) => Generate(preset, token).Bytes;

    private sealed record Generated(byte[] Bytes, int PixelWidth, int PixelHeight);

    private static Generated Generate(Preset preset, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fixture = Select(preset);
        using var source = new MemoryStream(FixtureBytes(fixture, token), writable: false);
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0);
        var pixelWidth = 0;
        var pixelHeight = 0;
        using (var builder = PdfDocumentBuilder.Create(BuildOptions()))
        {
            var image = builder.AddJpeg(source, ImageOptions(), token);
            pixelWidth = image.PixelWidth;
            pixelHeight = image.PixelHeight;
            var pageCount = preset == Preset.Reuse ? 2 : 1;
            for (var index = 0; index < pageCount; index++)
            {
                token.ThrowIfCancellationRequested();
                var page = builder.AddPage(new PdfPageSize(612, 792));
                token.ThrowIfCancellationRequested();
                if (preset == Preset.Reuse)
                {
                    page.DrawImage(image, 40m, 400m, 128m, 128m, token);
                    page.DrawImage(image, 220m, 400m, 128m, 128m, token);
                }
                else page.DrawImage(image, 40m, 400m, 256m, 256m, token);
            }
            builder.Save(output, new PdfSaveOptions
                { ContentCompression = PdfContentCompression.None, MaxOutputBytes = OutputLimit,
                    LeaveOpen = true, Deadline = TimeSpan.FromSeconds(30) }, token);
        }
        token.ThrowIfCancellationRequested();
        // Hosting array overlap <= 3584 source + 262144 slab + 262144 detached copy
        // = 527872 bytes, separate from the builder's bounded internal storage.
        // The nonexpanding slab and source wrappers are disposed before returning.
        var bytes = output.ToArray();
        token.ThrowIfCancellationRequested();
        return new Generated(bytes, pixelWidth, pixelHeight);
    }

    internal sealed record PageDescription(int PageIndex, PdfPageBox MediaBox, string Text, int GlyphCount);
    internal sealed record Description(string Preset, int PixelWidth, int PixelHeight, int SourceEncodedBytes,
        string DeclaredSourceInterpretation, int PlannedPlacementCount, int OutputBytes, int PageCount,
        PageDescription[] Pages);

    internal static Description Describe(Preset preset, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fixture = Select(preset);
        var generated = Generate(preset, token);
        var bytes = generated.Bytes;
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        {
            LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 2,
            MaxImageEncodedBytes = SourceLimit, MaxImageDimension = 64,
            MaxImagePixels = 4096, MaxImageMarkers = 1024, MaxImageResources = 1,
            MaxIndirectObjects = 32, MaxContentOperatorsPerPage = 64,
            MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 131_072,
            MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 2_000_000,
            MaxLifetimeWork = 20_000_000, Deadline = TimeSpan.FromSeconds(30)
        }, token);
        var pages = new PageDescription[document.PageCount];
        for (var index = 0; index < pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var info = document.GetPageInfo(index, token);
            var text = document.GetPageText(index, new PdfTextExtractionOptions
                { MaxTextCodeUnits = 1024, MaxGlyphs = 1024 }, token);
            pages[index] = new PageDescription(info.PageIndex, info.MediaBox, text.Text, text.Glyphs.Count);
        }
        token.ThrowIfCancellationRequested();
        // Public reader geometry/text facts only; no guessed pass-through, pixels, OCR or image extraction.
        return new Description(preset.ToString(), generated.PixelWidth, generated.PixelHeight, fixture.Bytes, fixture.Interpretation,
            preset == Preset.Reuse ? 4 : 1, bytes.Length, pages.Length, pages);
    }

    internal static bool PixelLimitRefused(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var source = new MemoryStream(FixtureBytes(Rgb, token), writable: false);
        using var builder = PdfDocumentBuilder.Create(BuildOptions());
        try { builder.AddJpeg(source, ImageOptions(4095), token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.Operation == "AddJpeg" && error.LimitName == "MaxPixels")
        {
            token.ThrowIfCancellationRequested();
            return true;
        }
        throw new InvalidOperationException("The fixed JPEG pixel limit unexpectedly allowed the image.");
    }
}

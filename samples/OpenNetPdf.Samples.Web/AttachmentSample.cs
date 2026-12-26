namespace OpenNetPdf.Samples.Web;

internal static class AttachmentSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Controls = ["cycle", "unsorted", "external", "alternates", "decoded-collision"];
    private const int InputLimit = 65_536;
    internal sealed record Result(byte[] Pdf, object Description);
    private static Stream Fixture(string name) => typeof(AttachmentSample).Assembly
        .GetManifestResourceStream($"sample-attachment/{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original attachment fixture is missing.");
    private static PdfOpenOptions Options() => new()
    {
        LeaveOpen = true, MaxInputBytes = InputLimit, MaxPages = 2, MaxIndirectObjects = 64,
        MaxAttachments = 16, MaxAttachmentEncodedBytes = 65_536, MaxAttachmentAggregateEncodedBytes = 262_144,
        MaxAttachmentDecodedBytes = 131_072, MaxAttachmentAggregateBytes = 262_144,
        MaxLifetimeAttachmentDecodedBytes = 1_048_576, MaxAttachmentCompressionRatio = 32,
        MaxAttachmentTextBytes = 8192, MaxAttachmentTreeDepth = 8, MaxPortfolioFields = 4, MaxPortfolioValues = 16,
        MaxAccountedStorageBytes = 8_388_608, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 50_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(input, Options(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, Options(), token);
    private static async Task Close(PdfDocument source, bool asynchronous)
    { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
    private static async Task<IReadOnlyList<PdfAttachmentInfo>> Read(PdfDocument source,
        bool asynchronous, CancellationToken token)
        => asynchronous ? await source.GetAttachmentsAsync(token).ConfigureAwait(false) : source.GetAttachments(token);

    internal static async Task<Result> Inspect(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var original = Fixture("inventory-native");
        if (!original.CanSeek || original.Length > InputLimit)
            throw new InvalidOperationException("The fixed original attachment fixture exceeds its input envelope.");
        var pdf = new byte[checked((int)original.Length)];
        if (asynchronous) await original.ReadExactlyAsync(pdf, token).ConfigureAwait(false);
        else { token.ThrowIfCancellationRequested(); original.ReadExactly(pdf); }
        using var input = new MemoryStream(pdf, writable: false);
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        IReadOnlyList<PdfAttachmentInfo> first, repeated;
        try
        {
            first = await Read(source, asynchronous, token).ConfigureAwait(false);
            repeated = await Read(source, asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        input.Dispose(); original.Dispose();
        // The returned values are consumed only after both source owners close.
        return new(pdf, new
        {
            status = Status, recipe = "inspect", asynchronous, first, repeated,
            declaredFixture = new
            {
                keys = new[] { "alias-a", "alias-b", "reserved", "unicode-資料" },
                rawTreeEntryCount = 5, coalescedName = "alias-a",
                aliasedFilespecKeys = new[] { "alias-a", "alias-b" },
                originalPathLookingName = "../../pasta/relatório.txt", reservedSourceName = "CON.txt",
                unicodeSourceName = "日本語/資料.zip", expectedReservedSuggestion = "_CON.txt",
                creationDate = "D:20261018090000Z", includesEmptyPayload = true, includesInertZipPayload = true
            },
            limitation = "Metadata snapshots are observations when invoked; fixture fields above are independent authoring literals. Inventory does not extract or expand files, execute names, resolve external resources, or prove decoded size/checksum integrity. No comparisons or product verification were run. HTTP download uses the constant original-PDF filename, never a source attachment name."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = Fixture("inventory-" + control);
        PdfDocument? source = null;
        var expected = control is "external" or "alternates" or "decoded-collision" ? "UnsupportedFeature" : "MalformedInput";
        try
        {
            source = await Open(input, asynchronous, token).ConfigureAwait(false);
            await Read(source, asynchronous, token).ConfigureAwait(false);
        }
        catch (PdfException error) when (error.Code == expected && error.FeatureId == "PDF-023"
            && error.LimitName is null && error.Operation is "Open" or "OpenAsync" or "GetAttachments" or "GetAttachmentsAsync")
        {
            return new { status = Status, control, asynchronous, refused = true, error.Code,
                error.Operation, error.FeatureId, error.LimitName };
        }
        finally { if (source is not null) await Close(source, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("A fixed negative attachment control unexpectedly succeeded.");
    }
}

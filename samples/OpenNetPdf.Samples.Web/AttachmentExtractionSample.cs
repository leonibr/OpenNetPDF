namespace OpenNetPdf.Samples.Web;

internal static class AttachmentExtractionSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["text", "binary", "empty", "zip", "flate"];
    internal static readonly string[] Controls = ["size", "checksum", "ratio", "lifetime", "cancel"];
    private const int OutputLimit = 131_072;
    internal sealed record Result(byte[] Bytes, object Description);

    private static Stream Fixture(string recipe) => typeof(AttachmentExtractionSample).Assembly
        .GetManifestResourceStream($"sample-attachment/extraction-{recipe}.pdf")
        ?? throw new InvalidOperationException("The fixed original extraction fixture is missing.");

    private static PdfOpenOptions Options(bool ratioControl = false, bool lifetimeControl = false) => new()
    {
        LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 2, MaxIndirectObjects = 64,
        MaxAttachments = 16, MaxAttachmentEncodedBytes = 65_536,
        MaxAttachmentAggregateEncodedBytes = 262_144, MaxAttachmentDecodedBytes = OutputLimit,
        MaxAttachmentAggregateBytes = 262_144, MaxLifetimeAttachmentDecodedBytes = lifetimeControl ? 63 : 1_048_576,
        MaxAttachmentCompressionRatio = ratioControl ? 2 : 32,
        MaxAttachmentTextBytes = 8192, MaxAttachmentTreeDepth = 8,
        MaxPortfolioFields = 4, MaxPortfolioValues = 16,
        MaxAccountedStorageBytes = 8_388_608, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 50_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<PdfDocument> Open(Stream input, bool asynchronous,
        bool ratioControl, CancellationToken token, bool lifetimeControl = false)
        => asynchronous ? await PdfDocument.OpenAsync(input, Options(ratioControl, lifetimeControl), token).ConfigureAwait(false)
            : PdfDocument.Open(input, Options(ratioControl, lifetimeControl), token);

    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    private static async Task<PdfAttachmentCopyResult> Copy(PdfDocument document, Stream destination,
        bool asynchronous, CancellationToken token)
        => asynchronous ? await document.CopyAttachmentToAsync("file", destination, token).ConfigureAwait(false)
            : document.CopyAttachmentTo("file", destination, token);

    internal static async Task<Result> Extract(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = Fixture(recipe);
        using var output = new FixedOutput();
        var document = await Open(input, asynchronous, false, token).ConfigureAwait(false);
        PdfAttachmentCopyResult copy;
        try { copy = await Copy(document, output, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        var bytes = output.Snapshot();
        return new(bytes, new
        {
            status = Status, recipe, asynchronous, copy.BytesWritten,
            applicationBytes = bytes.Length, destinationStillWritable = output.CanWrite,
            decodedFileBytesBase64 = Convert.ToBase64String(bytes),
            declaredFixture = new
            {
                key = "file", binaryPattern = "binary uses each byte 0 through 255 once",
                text = "Attachment extraction — ação, 東京.\n", textBytes = 42,
                binaryBytes = 256, emptyBytes = 0, zipBytes = 130,
                zipPolicy = "return ZIP bytes unchanged; never unpack members",
                flatePolicy = "ordinary FlateDecode with declared Size and MD5 product metadata"
            },
            limitation = "Values are observations when invoked, without comparisons or verification claims. Source and document are closed before this report is consumed. The explicit nonseekable caller destination has a 128 KiB application bound; source names and media types do not select HTTP headers, files or handlers. Output is discarded on failure. Constant download name: attachment-payload.bin."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken requestToken)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(requestToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); var token = deadline.Token;
        using var input = Fixture(control is "cancel" or "lifetime" ? "text" : control);
        using var output = new FixedOutput();
        var document = await Open(input, asynchronous, control == "ratio", token, control == "lifetime").ConfigureAwait(false);
        try
        {
            if (control == "cancel")
            {
                using var canceled = new CancellationTokenSource(); canceled.Cancel();
                try { await Copy(document, output, asynchronous, canceled.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!requestToken.IsCancellationRequested && !token.IsCancellationRequested)
                {
                    return new { status = Status, control, asynchronous, refused = true,
                        boundary = "explicit pre-canceled copy", partialOutputDiscarded = true };
                }
            }
            else
            {
                if (control == "lifetime")
                {
                    // Same document and payload, distinct explicit destinations. The
                    // second attempt still consumes lifetime bytes, not a fresh budget.
                    using var first = new FixedOutput();
                    await Copy(document, first, asynchronous, token).ConfigureAwait(false);
                }
                try { await Copy(document, output, asynchronous, token).ConfigureAwait(false); }
                catch (PdfException error) when (
                    (error.Operation is "CopyAttachmentTo" or "CopyAttachmentToAsync")
                    && ((control is "size" or "checksum" && error.Code == "MalformedInput"
                            && error.FeatureId == "PDF-023" && error.LimitName is null)
                        || (control == "ratio" && error.Code == "ResourceLimitExceeded"
                            && error.FeatureId == "PDF-080" && error.LimitName == "MaxAttachmentCompressionRatio")
                        || (control == "lifetime" && error.Code == "ResourceLimitExceeded"
                            && error.FeatureId == "PDF-080" && error.LimitName == "MaxLifetimeAttachmentDecodedBytes")))
                {
                    return new { status = Status, control, asynchronous, refused = true,
                        error.Code, error.Operation, error.FeatureId, error.LimitName,
                        partialOutputDiscarded = true };
                }
            }
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("A fixed negative attachment extraction control unexpectedly succeeded.");
    }

    // Fixed capacity belongs to the sample, separately from the Core decoder budget.
    // This destination neither seeks nor owns a filesystem/HTTP resource.
    private sealed class FixedOutput : Stream
    {
        private readonly byte[] bytes = new byte[OutputLimit];
        private int count;
        private bool closed;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !closed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => ObjectDisposedException.ThrowIf(closed, this);
        public override Task FlushAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); Flush(); return Task.CompletedTask; }
        public override void Write(byte[] buffer, int offset, int length) => Write(buffer.AsSpan(offset, length));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (buffer.Length > bytes.Length - count)
                throw new InvalidOperationException("The sample attachment output limit was exceeded.");
            buffer.CopyTo(bytes.AsSpan(count)); count += buffer.Length;
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); Write(buffer.Span); return ValueTask.CompletedTask; }
        public override Task WriteAsync(byte[] buffer, int offset, int length, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Write(buffer, offset, length); return Task.CompletedTask; }
        internal byte[] Snapshot()
        { ObjectDisposedException.ThrowIf(closed, this); return bytes.AsSpan(0, count).ToArray(); }
        protected override void Dispose(bool disposing) { closed = true; base.Dispose(disposing); }
        public override int Read(byte[] buffer, int offset, int length) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

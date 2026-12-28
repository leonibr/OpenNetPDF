using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AttachmentAuthoringSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Controls = ["duplicate", "key-control", "traversal", "reserved"];
    private const int PdfLimit = 262_144;
    private const string Key = "notes-資料";
    private const string FileName = "relatório.txt";
    internal sealed record Result(byte[] Pdf, object Description);

    private static MemoryStream Slab(int limit)
    { var stream = new MemoryStream(new byte[limit], writable: true); stream.SetLength(0); return stream; }

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxIndirectObjects = 64, MaxAttachments = 8,
        MaxAttachmentEncodedBytes = 8192, MaxAttachmentAggregateEncodedBytes = 32_768,
        MaxAttachmentDecodedBytes = 8192, MaxAttachmentAggregateBytes = 32_768,
        MaxLifetimeAttachmentDecodedBytes = 65_536, MaxAttachmentCompressionRatio = 32,
        MaxAttachmentTextBytes = 8192, MaxAttachmentTreeDepth = 8,
        MaxPortfolioFields = 4, MaxPortfolioValues = 16, MaxAccountedStorageBytes = 8_388_608,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 50_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = PdfLimit, MaxPages = 2, MaxIndirectObjects = 64,
        MaxAttachments = 8, MaxAttachmentEncodedBytes = 8192,
        MaxAttachmentAggregateEncodedBytes = 32_768, MaxAttachmentDecodedBytes = 8192,
        MaxAttachmentAggregateBytes = 32_768, MaxLifetimeAttachmentDecodedBytes = 65_536,
        MaxAttachmentCompressionRatio = 32, MaxAttachmentTextBytes = 8192,
        MaxAttachmentTreeDepth = 8, MaxPortfolioFields = 4, MaxPortfolioValues = 16,
        MaxAccountedStorageBytes = 8_388_608, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 50_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfAttachmentOptions Metadata(string fileName = FileName) => new()
    {
        FileName = fileName, Description = "Original caller-created teaching text",
        MediaType = "text/plain", CreationDate = "D:20261018090000Z",
        ModificationDate = "D:20261018093000Z", LeaveOpen = false
    };

    private static async Task<PdfAttachmentInfo> Add(PdfDocumentBuilder builder, string name,
        Stream source, PdfAttachmentOptions options, bool asynchronous, CancellationToken token)
        => asynchronous ? await builder.AddAttachmentAsync(name, source, options, token).ConfigureAwait(false)
            : builder.AddAttachment(name, source, options, token);

    private static async Task Save(PdfDocumentBuilder builder, Stream destination,
        bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = PdfLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(destination, options, token).ConfigureAwait(false);
        else builder.Save(destination, options, token);
    }

    internal static async Task<Result> Create(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var builder = Builder(); builder.AddPage(new PdfPageSize(200, 100));
        // The prefix is before the caller's current position and is not a file byte.
        var callerBytes = Encoding.UTF8.GetBytes("skip:Owned attachment — ação, 東京.\n");
        using var firstInput = new NonseekableInput(callerBytes, 5);
        var added = await Add(builder, Key, firstInput, Metadata(), asynchronous, token).ConfigureAwait(false);
        bool inputClosedAfterAdd = !firstInput.CanRead;
        Array.Clear(callerBytes); // A successful Add must already own its bytes.
        using (var secondInput = new MemoryStream(Encoding.UTF8.GetBytes("Second distinct file.\n"), writable: false))
            await Add(builder, "notes-copy", secondInput, Metadata(), asynchronous, token).ConfigureAwait(false);
        using (var emptyInput = new MemoryStream([], writable: false))
            await Add(builder, "logical/path", emptyInput, Metadata("empty.txt"), asynchronous, token).ConfigureAwait(false);
        var beforeRemoval = builder.GetAttachments(token);
        builder.RemoveAttachment("notes-copy", token);
        var afterRemoval = builder.GetAttachments(token);
        using (var replacement = new MemoryStream(Encoding.UTF8.GetBytes("Explicit replacement after removal.\n"), writable: false))
            await Add(builder, "notes-copy", replacement, Metadata(), asynchronous, token).ConfigureAwait(false);
        var afterReplacement = builder.GetAttachments(token);
        using var builderBytes = Slab(8192);
        var builderCopy = asynchronous
            ? await builder.CopyAttachmentToAsync(Key, builderBytes, token).ConfigureAwait(false)
            : builder.CopyAttachmentTo(Key, builderBytes, token);
        using var firstPdf = Slab(PdfLimit); using var repeatedPdf = Slab(PdfLimit);
        await Save(builder, firstPdf, asynchronous, token).ConfigureAwait(false);
        await Save(builder, repeatedPdf, asynchronous, token).ConfigureAwait(false);
        var pdf = firstPdf.ToArray();
        using var source = new MemoryStream(pdf, writable: false);
        var document = asynchronous ? await PdfDocument.OpenAsync(source, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, OpenOptions(), token);
        IReadOnlyList<PdfAttachmentInfo> reopened;
        PdfAttachmentCopyResult reopenedCopy;
        using var readerBytes = Slab(8192);
        try
        {
            reopened = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
            reopenedCopy = asynchronous ? await document.CopyAttachmentToAsync(Key, readerBytes, token).ConfigureAwait(false)
                : document.CopyAttachmentTo(Key, readerBytes, token);
        }
        finally { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
        source.Dispose(); builder.Dispose();
        return new(pdf, new
        {
            status = Status, asynchronous, added, inputClosedAfterAdd,
            beforeRemoval, afterRemoval, afterReplacement, reopened,
            builderBytesWritten = builderCopy.BytesWritten, reopenedBytesWritten = reopenedCopy.BytesWritten,
            builderPayloadBase64 = Convert.ToBase64String(builderBytes.ToArray()),
            reopenedPayloadBase64 = Convert.ToBase64String(readerBytes.ToArray()),
            firstPdfBytes = firstPdf.Length, repeatedPdfBytes = repeatedPdf.Length,
            declaredInput = new { key = Key, fileName = FileName, payload = "Owned attachment — ação, 東京.\n",
                skippedPrefix = "skip:", distinctKeysShareOnlyDisplayName = true,
                emptyFileKey = "logical/path", includesEmptyFile = true },
            limitation = "Snapshots and bytes are observations when invoked, with no comparisons or verification claim. Original streams close before copy/save; caller bytes are cleared after Add. Builder/document/source close before report consumption. Removal changes current reachability and does not promise secure erasure. Downloads use a constant filename."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var builder = Builder(); builder.AddPage(new PdfPageSize(200, 100));
        using (var original = new MemoryStream(new byte[] { 65 }, writable: false))
            await Add(builder, Key, original, Metadata(), asynchronous, token).ConfigureAwait(false);
        var before = builder.GetAttachments(token);
        using var candidate = new MemoryStream(new byte[] { 66 }, writable: false);
        var fileName = control switch { "traversal" => "../blocked.txt", "reserved" => "CON.txt", _ => FileName };
        var name = control switch { "duplicate" => Key, "key-control" => "blocked\u0000key", _ => "candidate" };
        try { await Add(builder, name, candidate, Metadata(fileName), asynchronous, token).ConfigureAwait(false); }
        catch (ArgumentException error) when (error.ParamName == (control is "duplicate" or "key-control" ? "name" : "options"))
        {
            return new { status = Status, control, asynchronous, refused = true, error.ParamName,
                before, after = builder.GetAttachments(token), candidateStillReadable = candidate.CanRead,
                limitation = "Snapshots and stream state are reported without comparisons. Only the fixed intended argument diagnostic is accepted; unexpected success and unrelated failures propagate." };
        }
        throw new InvalidOperationException("A fixed negative attachment authoring control unexpectedly succeeded.");
    }

    private sealed class NonseekableInput(byte[] bytes, int start) : Stream
    {
        private readonly MemoryStream inner = new(bytes, writable: false) { Position = start };
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => inner.Read(buffer);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => inner.ReadAsync(buffer, token);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => inner.ReadAsync(buffer, offset, count, token);
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        public override ValueTask DisposeAsync() => inner.DisposeAsync();
        public override void Flush() => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

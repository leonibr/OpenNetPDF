namespace OpenNetPdf.Samples.Web;

// I23 consumer integrated against the settled contract; verification deferred.
internal static partial class RevisionSample
{
    internal const int OutputLimit = 1_048_576;
    private const int FixtureLimit = 65_536;
    internal static readonly string[] Presets = ["classic", "classic-repeat", "remove", "stream", "stream-remove", "hybrid", "hybrid-remove", "repeat", "hybrid-repeat",
        "signed", "historical-signed", "indeterminate"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal static bool IsWorkflow(string workflow) => workflow is "sync" or "async" or "scratch";
    private static bool IsPolicy(string preset) => preset is "signed" or "historical-signed" or "indeterminate";
    private static bool IsRepeated(string preset) => preset is "classic-repeat" or "hybrid-repeat" or "repeat";
    private static bool IsRemoval(string preset) => preset is "remove" or "stream-remove" or "hybrid-remove";
    private static bool HasIdentifier(string preset) => preset.StartsWith("stream", StringComparison.Ordinal)
        || preset.StartsWith("hybrid", StringComparison.Ordinal) || preset == "repeat";

    private static PdfOpenOptions OpenOptions(bool scratch = false) => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxScratchBytes = FixtureLimit,
        AsyncScratchFactory = scratch ? AsyncScratchSample.CreateImportFactory() : null,
        MaxPages = 8, MaxIndirectObjects = 128, MaxDirectNesting = 16,
        MaxReferenceTraversalDepth = 32, MaxTokenBytes = 4096, MaxCollectionEntries = 256,
        MaxDocumentInfoBytes = 4096, MaxContentBytesPerStream = 65_536,
        MaxLifetimeContentBytes = 262_144, MaxContentOperatorsPerPage = 256,
        MaxGraphicsStateDepth = 16, MaxFilterChainLength = 2, MaxPredictorRowBytes = 4096,
        MaxImageEncodedBytes = 4096, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDecodedBytes = 16_384,
        MaxImageMarkers = 64, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 4_000_000, MaxLifetimeWork = 16_000_000,
        Deadline = TimeSpan.FromSeconds(15)
    };
    private static PdfRevisionSaveOptions SaveOptions(string preset, bool second = false) => new()
    {
        LeaveOpen = true, MaxOutputBytes = OutputLimit, MaxChangedObjects = 64,
        MaxRevisions = 8, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 4_000_000, Deadline = TimeSpan.FromSeconds(15),
        // Fixed content/version identifiers belong to these exact synthetic recipes only.
        UpdatedFileIdentifier = HasIdentifier(preset)
            ? System.Text.Encoding.ASCII.GetBytes("AM-fixed-" + preset + (second ? "-rotate180-info-v2" : IsRemoval(preset) ? "-remove0-clear-info-v1" : "-rotate270-info-v1"))
            : default
    };
    private static PdfRevisionChanges Changes(string preset, bool second = false) => IsRemoval(preset)
        ? new() { RemovePages = new[] { 0 }, ReplaceDocumentInfo = true, DocumentInfo = null }
        : new() { PageRotations = new[] { new PdfPageRotationUpdate(0, second ? 180 : -450) },
            ReplaceDocumentInfo = true, DocumentInfo = new() { Title = second ? "Second appended revision" : "First appended revision",
                Author = "Ashley Marques", Subject = "Fixed synthetic incremental revision recipe" } };

    internal sealed record Snapshot(int PageCount, PdfPageInfo[] Pages, PdfDocumentInfo? Info);
    internal sealed record Description(string Status, string Preset, string Workflow, string Representation,
        PdfRevisionChanges[] Requests, Snapshot Before, Snapshot Latest, PdfRevisionSaveReport[] Reports, bool PrefixEqual,
        long CombinedBytes, string Limitation);
    internal sealed record Result(byte[] Pdf, Description Description);
    internal sealed record PolicyResult(string Status, string Preset, string Workflow,
        PdfRevisionSignatureImpactReport Inspection, string Code, string FeatureId, string Operation,
        long DestinationBytes, string Limitation);

    private static Snapshot Capture(PdfDocument document, CancellationToken token)
    {
        var pages = new PdfPageInfo[document.PageCount];
        for (var i = 0; i < pages.Length; i++) pages[i] = document.GetPageInfo(i, token);
        return new(pages.Length, pages, document.GetDocumentInfo(token));
    }
    private static async Task<Snapshot> SnapshotOf(Stream source, bool asynchronous, CancellationToken token)
    {
        source.Position = 0;
        if (asynchronous)
        {
            await using var input = new AsyncInput(source, leaveOpen: true);
            await using var document = await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false);
            // These accessors visit already detached metadata; they do not perform source I/O.
            return Capture(document, token);
        }
        using var opened = PdfDocument.Open(source, OpenOptions(), token);
        return Capture(opened, token);
    }
    private static async Task<PdfRevisionSaveReport> Append(Stream source, MemoryStream destination,
        string preset, string workflow, bool second, CancellationToken token)
    {
        source.Position = 0;
        if (workflow == "sync")
            return PdfRevisionWriter.Save(source, destination, Changes(preset, second), OpenOptions(), SaveOptions(preset, second), token);
        await using Stream input = workflow == "scratch" ? AsyncScratchSample.CreateImportInput(new AsyncInput(source, leaveOpen: true))
            : new AsyncInput(source, leaveOpen: true);
        await using var output = new AsyncOutput(destination);
        return await PdfRevisionWriter.SaveAsync(input, output, Changes(preset, second),
            OpenOptions(workflow == "scratch"), SaveOptions(preset, second), token).ConfigureAwait(false);
    }
    internal static async Task<Result> Run(string preset, string workflow, CancellationToken token)
    {
        if (!IsPreset(preset) || IsPolicy(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        token.ThrowIfCancellationRequested();
        await using var source = Fixture(preset);
        var before = await SnapshotOf(source, workflow != "sync", token).ConfigureAwait(false);
        await using var first = Slab(OutputLimit);
        var report = await Append(source, first, preset, workflow, false, token).ConfigureAwait(false);
        var prefix = PrefixEqual(source, first, token);
        PdfRevisionSaveReport[] reports;
        Snapshot latest;
        byte[] pdf;
        if (IsRepeated(preset))
        {
            // The current fixed fixture/revision must fit the explicit 64 KiB scratch provider.
            if (workflow == "scratch" && first.Length > FixtureLimit)
                throw new InvalidOperationException("The fixed repeated-revision scratch recipe exceeded its sample envelope.");
            await using var second = Slab(OutputLimit);
            var next = await Append(first, second, preset, workflow, true, token).ConfigureAwait(false);
            prefix &= PrefixEqual(first, second, token);
            latest = await SnapshotOf(second, workflow != "sync", token).ConfigureAwait(false);
            reports = [report, next]; pdf = second.ToArray();
        }
        else
        {
            latest = await SnapshotOf(first, workflow != "sync", token).ConfigureAwait(false);
            reports = [report]; pdf = first.ToArray();
        }
        token.ThrowIfCancellationRequested();
        var representation = preset.StartsWith("hybrid", StringComparison.Ordinal) ? "Hybrid primary table plus supplemental xref stream; compressed page/Info; direct two-string ID"
            : HasIdentifier(preset) ? "Pure xref stream; page 3 and Info 6 initially compressed in object stream 8; direct two-string ID"
            : "Classic xref table; nested two-page tree; indirect Info";
        return new(pdf, new("Implemented; verification deferred", preset, workflow,
            representation, IsRepeated(preset) ? [Changes(preset), Changes(preset, true)] : [Changes(preset)], before, latest, reports, prefix, pdf.LongLength,
            "Prefix comparison is demo behavior, not independent verification. Earlier page/Info bytes remain; deletion is not redaction or erasure."));
    }
    internal static async Task<PolicyResult> InspectAndRefuse(string preset, string workflow, CancellationToken token)
    {
        if (!IsPolicy(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        await using var source = Fixture(preset);
        PdfRevisionSignatureImpactReport inspection;
        if (workflow == "sync") inspection = PdfRevisionWriter.InspectSignatureImpact(source, OpenOptions(), token);
        else
        {
            await using Stream input = workflow == "scratch" ? AsyncScratchSample.CreateImportInput(new AsyncInput(source, true))
                : new AsyncInput(source, true);
            inspection = await PdfRevisionWriter.InspectSignatureImpactAsync(input, OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
        }
        var expectedImpact = preset == "indeterminate" ? PdfRevisionSignatureImpact.Indeterminate : PdfRevisionSignatureImpact.PolicyRequired;
        if (inspection.Impact != expectedImpact || (preset != "indeterminate" && inspection.DetectedSignatureCount < 1))
            throw new InvalidOperationException("The fixed source returned an unexpected structural signature impact.");
        await using var destination = Slab(OutputLimit);
        try { await Append(source, destination, preset, workflow, false, token).ConfigureAwait(false); }
        catch (PdfException error) when (error.Code == "SignatureImpactRequiresPolicy" && error.FeatureId == "PDF-004"
            && error.Operation == (workflow == "sync" ? "SaveRevision" : "SaveRevisionAsync"))
        {
            token.ThrowIfCancellationRequested();
            if (destination.Length != 0) throw new InvalidOperationException("Policy refusal occurred after a destination write.");
            return new("Implemented; verification deferred", preset, workflow, inspection,
                error.Code, error.FeatureId, error.Operation, destination.Length,
                "Structural inspection only; no CMS integrity, ByteRange validation, authorization or trust determination. No signed-change override exists.");
        }
        throw new InvalidOperationException("The fixed policy-required source unexpectedly saved.");
    }
    private static MemoryStream Slab(int capacity)
    {
        var stream = new MemoryStream(new byte[capacity], 0, capacity, writable: true, publiclyVisible: true);
        stream.SetLength(0); return stream;
    }
    private static bool PrefixEqual(MemoryStream source, MemoryStream output, CancellationToken token)
    {
        if (source.Length > OutputLimit || output.Length < source.Length) return false;
        var left = source.GetBuffer(); var right = output.GetBuffer();
        for (var offset = 0; offset < source.Length; offset += 1024)
        {
            token.ThrowIfCancellationRequested(); var length = (int)Math.Min(1024, source.Length - offset);
            if (!left.AsSpan(offset, length).SequenceEqual(right.AsSpan(offset, length))) return false;
        }
        return true;
    }

    // Async byte paths deliberately refuse synchronous fallbacks; Seek/Position metadata remains permitted.
    private sealed class AsyncInput(Stream source, bool leaveOpen) : Stream
    {
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => source.CanSeek;
        public override bool CanWrite => false;
        public override long Length => source.Length;
        public override long Position { get => source.Position; set => source.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
            => source.ReadAsync(buffer[..Math.Min(1024, buffer.Length)], token);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async input.");
        public override int Read(Span<byte> buffer) => throw new NotSupportedException("Use async input.");
        public override int ReadByte() => throw new NotSupportedException("Use async input.");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => source.ReadAsync(buffer, offset, Math.Min(1024, count), token);
        public override void Flush() => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing && !leaveOpen) source.Dispose(); base.Dispose(disposing); }
        public override ValueTask DisposeAsync() => leaveOpen ? ValueTask.CompletedTask : source.DisposeAsync();
    }
    private sealed class AsyncOutput(Stream destination) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => destination.CanSeek;
        public override bool CanWrite => true;
        public override long Length => destination.Length;
        public override long Position { get => destination.Position; set => destination.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => destination.Seek(offset, origin);
        public override void SetLength(long value) => destination.SetLength(value);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
            => destination.WriteAsync(buffer, token);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => destination.WriteAsync(buffer, offset, count, token);
        public override Task FlushAsync(CancellationToken token) => destination.FlushAsync(token);
        public override void Flush() => throw new NotSupportedException("Use async flush.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async output.");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException("Use async output.");
        public override void WriteByte(byte value) => throw new NotSupportedException("Use async output.");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        // The recipe retains the slab for detach/reopen; this wrapper owns no destination.
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class CalculatorRenderSample
{
    internal static readonly string[] Recipes = ["arithmetic", "piecewise-branch", "stack-copy", "stack-roll-index",
        "degree-trigonometry", "integer-rounding", "boolean-bitshift", "domain-range", "stitch-child",
        "softmask-transfer", "devicen-two-input", "elementary-math"];
    internal static readonly string[] Controls = ["unsupported-operator", "false-branch-operator", "malformed-conditional",
        "stack-underflow", "wrong-operand-type", "divide-by-zero", "wrong-output-shape", "numeric-profile",
        "bytes-limit", "instructions-limit", "stack-limit", "depth-limit", "pre-cancel"];
    private const string Status = "Implemented — verification deferred";

    internal static byte[] Source(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested(); byte[] bytes = Source(recipe);
        if (bytes.Length > 65536) throw new InvalidOperationException("The fixed source exceeded its sample bound.");
        token.ThrowIfCancellationRequested(); return bytes;
    }

    private static PdfOpenOptions OpenOptions(string? control = null) => new() {
        LeaveOpen = true, MaxInputBytes = 65536, MaxPages = 1, MaxIndirectObjects = 32,
        ScratchFactory = new CalculatorScratchFactory(), AsyncScratchFactory = new CalculatorScratchFactory(),
        MaxScratchBytes = 65536,
        MaxTokenBytes = 8192, MaxCollectionEntries = 256, MaxDirectNesting = 16, MaxReferenceTraversalDepth = 16,
        MaxContentOperatorsPerPage = 128, MaxContentBytesPerStream = 65536, MaxLifetimeContentBytes = 262144,
        MaxFunctions = 16, MaxFunctionSamples = 1024, MaxGradientStops = 16,
        MaxPatternDepth = 12, MaxPatternDataBytes = 65536, MaxPatternInvocations = 128,
        MaxCalculatorProgramBytes = control == "bytes-limit" ? 8 : 65536,
        MaxCalculatorInstructions = control == "instructions-limit" ? 1 : 65536,
        MaxCalculatorStack = control == "stack-limit" ? 2 : 256,
        MaxCalculatorDepth = control == "depth-limit" ? 1 : 64,
        MaxColorSpaces = 16, MaxColorComponents = 16, MaxColorSpaceDepth = 12, MaxColorDataBytes = 65536,
        MaxTransparencyStates = 8, MaxTransparencyGroups = 4, MaxSoftMasks = 4,
        MaxTransparencyDepth = 8, MaxTransparencyInvocations = 128, MaxGraphicsStateDepth = 16,
        MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
        MaxLifetimeWork = 200000000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions() => new() {
        Dpi = 36, Limits = new() {
            MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = 1048576, MaxWork = 100000000,
            MaxCommands = 1024, MaxPathSegments = 8192, MaxGlyphs = 1, MaxGlyphPoints = 1,
            MaxFontProgramBytes = 1, MaxResourceDepth = 16, MaxGroupDepth = 8,
            MaxResourceInvocations = 100000, MaxFunctionEvaluations = 1000000,
            MaxDiagnostics = 32, Deadline = TimeSpan.FromSeconds(30)
        }
    };

    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var input = new CalculatorInput(Source(recipe, token), asynchronous);
        PdfDocument? document = null; PdfRenderedPage? pixels = null; Exception? primary = null;
        try
        {
            try
            {
                document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
                pixels = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, RenderOptions(), token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, 0, RenderOptions(), token);
            }
            catch (Exception error) { primary = error; throw; }
            finally { await Close(document, input, asynchronous, primary).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            return new(pixels, new {
                status = Status, recipe, asynchronous, pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi,
                pixels.SourcePageIndex, pixels.EffectiveRegion, pixels.EffectiveRotation,
                format = pixels.Format.ToString(), pixels.Report, sourceClosed = input.Closed,
                asynchronousInputOnly = asynchronous,
                qualification = "Fixed original native PDF calculator functions reached through Separation/DeviceN tint or soft-mask transfer. Source and document close before owned raw-row access. No fonts, host resources, calculator preview service, base64 image or pixel oracle. Source construction, rendering and comparisons have not run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }

    private sealed record Refusal(string? Program, bool DuringOpen, string Code, string Feature,
        string? Limit = null, string? Reason = null);
    private static Refusal RefusalFor(string control) => control switch {
        "unsupported-operator" => new("{ min }", true, "UnsupportedFeature", "PDF-015", Reason: "I48-calculator-operator"),
        "false-branch-operator" => new("{ false { min } if dup dup }", true, "UnsupportedFeature", "PDF-015", Reason: "I48-calculator-operator"),
        "malformed-conditional" => new("{ true { 1 } }", true, "MalformedInput", "PDF-015"),
        "stack-underflow" => new("{ pop pop }", false, "MalformedInput", "PDF-015", Reason: "CalculatorStackUnderflow"),
        "wrong-operand-type" => new("{ true 1 add }", false, "MalformedInput", "PDF-015", Reason: "CalculatorOperandType"),
        "divide-by-zero" => new("{ 0 div dup dup }", false, "MalformedInput", "PDF-015", Reason: "CalculatorArithmeticDomain"),
        "wrong-output-shape" => new("{ dup }", false, "MalformedInput", "PDF-015", Reason: "CalculatorOutputStack"),
        "numeric-profile" => new("{ 2147483647. 2 mul cvi dup dup }", false, "UnsupportedFeature", "PDF-040", Reason: "I48-function-numeric-profile"),
        "bytes-limit" => new("{ dup dup }", true, "ResourceLimitExceeded", "PDF-080", "MaxCalculatorProgramBytes"),
        "instructions-limit" => new("{ dup dup }", true, "ResourceLimitExceeded", "PDF-080", "MaxCalculatorInstructions"),
        "stack-limit" => new("{ dup dup }", false, "ResourceLimitExceeded", "PDF-080", "MaxCalculatorStack"),
        "depth-limit" => new("{ true { dup } if dup }", true, "ResourceLimitExceeded", "PDF-080", "MaxCalculatorDepth"),
        "pre-cancel" => new(null, false, "", ""),
        _ => throw new ArgumentOutOfRangeException(nameof(control))
    };

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        var refusal = RefusalFor(control);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token; token.ThrowIfCancellationRequested();
        var input = new CalculatorInput(Source("arithmetic", refusal.Program), asynchronous);
        using var cancelled = new CancellationTokenSource();
        if (control == "pre-cancel") cancelled.Cancel();
        var attempt = control == "pre-cancel" ? cancelled.Token : token;
        string stage = refusal.DuringOpen ? (asynchronous ? "OpenAsync" : "Open") : (asynchronous ? "RenderAsync" : "Render");
        PdfDocument? document = null; Exception? primary = null; object? diagnostic = null;
        try
        {
            if (refusal.DuringOpen)
            {
                try
                {
                    document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(control), token).ConfigureAwait(false)
                        : PdfDocument.Open(input, OpenOptions(control), token);
                }
                catch (PdfException error) when (Expected(error)) { diagnostic = Diagnostic(error); }
            }
            else
            {
                // Runtime controls acquire their structurally valid source outside
                // the narrow rendering catch; unrelated source failures propagate.
                document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(control), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(control), token);
                try
                {
                    using var unexpected = asynchronous
                        ? await PdfRasterizer.RenderAsync(document, 0, RenderOptions(), attempt).ConfigureAwait(false)
                        : PdfRasterizer.Render(document, 0, RenderOptions(), attempt);
                }
                catch (PdfException error) when (control != "pre-cancel" && Expected(error)) { diagnostic = Diagnostic(error); }
                catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == attempt)
                { diagnostic = new { cancelled = true, operation = stage }; }
            }
            if (diagnostic is null) throw new InvalidOperationException("The calculator control unexpectedly succeeded.");
        }
        catch (Exception error) { primary = error; throw; }
        finally { await Close(document, input, asynchronous, primary).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new { status = Status, control, asynchronous, stage, diagnostic, sourceClosed = input.Closed,
            qualification = "Narrow expected source or runtime refusal only; both conditional arms require admission even when one is not executed. No source, control, pixel comparison or automated check has run." };

        bool Expected(PdfException error)
        {
            if (error.Code != refusal.Code || error.FeatureId != refusal.Feature || error.Operation != stage
                || error.LimitName != refusal.Limit) return false;
            if (refusal.Reason is null) return true;
            string key = refusal.DuringOpen ? "PdfLibrary.CalculatorReason" : "PdfLibrary.RenderReason";
            return error.Data[key] is string actual && actual == refusal.Reason;
        }
        static object Diagnostic(PdfException error) => new {
            error.Code, error.FeatureId, error.Operation, error.LimitName, error.SourceOffset,
            calculatorReason = error.Data["PdfLibrary.CalculatorReason"] as string,
            renderReason = error.Data["PdfLibrary.RenderReason"] as string
        };
    }

    private static async Task Close(PdfDocument? document, CalculatorInput input, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    // Private sample providers only. Each request gets one exclusive fixed
    // memory lease; neither factory can discover a host path or spill to disk.
    private sealed class CalculatorScratchFactory : IPdfScratchFactory, IPdfAsyncScratchFactory
    {
        private static int Capacity(PdfScratchRequest request, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(request); token.ThrowIfCancellationRequested();
            if (request.MaximumBytes is < 1 or > 65536)
                throw new InvalidOperationException("The fixed calculator scratch grant exceeds its capacity policy.");
            return (int)request.MaximumBytes;
        }
        public IPdfScratchLease Create(PdfScratchRequest request, CancellationToken cancellationToken)
            => new CalculatorScratchLease(Capacity(request, cancellationToken), false);
        public ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken cancellationToken)
            // Factory allocation is CPU-only. Actual scratch reads, writes,
            // flush and disposal below follow the selected I/O path.
            => ValueTask.FromResult<IPdfScratchLease>(new CalculatorScratchLease(Capacity(request, cancellationToken), true));
    }

    private sealed class CalculatorScratchLease : IPdfScratchLease
    {
        private CalculatorScratchStream? stream;
        internal CalculatorScratchLease(int capacity, bool asynchronousOnly)
        { MaximumBytes = capacity; stream = new(capacity, asynchronousOnly); }
        public long MaximumBytes { get; }
        public Stream Stream => stream ?? throw new ObjectDisposedException(nameof(CalculatorScratchLease));
        public void Dispose()
        {
            if (stream is not { } closing) return;
            closing.Dispose(); stream = null;
        }
        public async ValueTask DisposeAsync()
        {
            var closing = stream; stream = null;
            if (closing is not null) await closing.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed class CalculatorScratchStream : Stream
    {
        private MemoryStream? memory;
        private byte[]? owned;
        private readonly int capacity;
        private readonly bool asynchronousOnly;
        internal CalculatorScratchStream(int capacity, bool asynchronousOnly)
        {
            this.capacity = capacity; this.asynchronousOnly = asynchronousOnly;
            owned = new byte[capacity]; memory = new MemoryStream(owned, writable: true);
            memory.SetLength(0);
        }
        private MemoryStream Live => memory ?? throw new ObjectDisposedException(nameof(CalculatorScratchStream));
        public override bool CanRead => memory is not null;
        public override bool CanWrite => memory is not null;
        public override bool CanSeek => memory is not null;
        public override long Length => Live.Length;
        public override long Position { get => Live.Position; set { Bound(value); Live.Position = value; } }
        private void Bound(long position)
        { if (position < 0 || position > capacity) throw new IOException("The fixed calculator scratch capacity was exceeded."); }
        private void WriteBound(int count) => Bound(checked(Live.Position + count));
        private void Synchronous()
        { if (asynchronousOnly) throw new NotSupportedException("This scratch accepts asynchronous byte I/O and disposal only."); }
        public override long Seek(long offset, SeekOrigin origin)
        {
            long start = origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Live.Position,
                SeekOrigin.End => Live.Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
            long target = checked(start + offset); Bound(target); Live.Position = target; return target;
        }
        public override void SetLength(long value) { Bound(value); Live.SetLength(value); }
        public override int Read(byte[] buffer, int offset, int count)
        { Synchronous(); return Live.Read(buffer, offset, count); }
        public override int Read(Span<byte> buffer) { Synchronous(); return Live.Read(buffer); }
        public override int ReadByte() { Synchronous(); return Live.ReadByte(); }
        public override void Write(byte[] buffer, int offset, int count)
        { Synchronous(); WriteBound(count); Live.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer)
        { Synchronous(); WriteBound(buffer.Length); Live.Write(buffer); }
        public override void WriteByte(byte value) { Synchronous(); WriteBound(1); Live.WriteByte(value); }
        public override void Flush() { Synchronous(); Live.Flush(); }
        public override async Task FlushAsync(CancellationToken cancellationToken)
            => await Live.FlushAsync(cancellationToken).ConfigureAwait(false);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => await Live.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { WriteBound(buffer.Length); await Live.WriteAsync(buffer, cancellationToken).ConfigureAwait(false); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && memory is not null)
            {
                Synchronous();
                try { memory.Dispose(); }
                finally { memory = null; if (owned is { } bytes) Array.Clear(bytes); owned = null; }
            }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            if (memory is { } closing)
            {
                try { await closing.DisposeAsync().ConfigureAwait(false); }
                finally { memory = null; if (owned is { } bytes) Array.Clear(bytes); owned = null; }
            }
            GC.SuppressFinalize(this);
        }
    }

    private sealed class CalculatorInput(byte[] bytes, bool asynchronousOnly) : Stream
    {
        private MemoryStream? input = new(bytes, false);
        private byte[]? owned = bytes;
        internal bool Closed => input is null;
        private MemoryStream Live => input ?? throw new ObjectDisposedException(nameof(CalculatorInput));
        public override bool CanRead => !Closed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        { Synchronous(); return Live.Read(buffer, offset, Math.Min(count, 37)); }
        public override int Read(Span<byte> buffer)
        { Synchronous(); return Live.Read(buffer[..Math.Min(buffer.Length, 37)]); }
        public override int ReadByte() { Synchronous(); return Live.ReadByte(); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => await Live.ReadAsync(buffer[..Math.Min(buffer.Length, 37)], cancellationToken).ConfigureAwait(false);
        private void Synchronous()
        { if (asynchronousOnly) throw new NotSupportedException("This input accepts asynchronous reads and disposal only."); }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !Closed)
            {
                Synchronous(); input!.Dispose(); input = null;
                if (owned is { } data) Array.Clear(data); owned = null;
            }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            if (input is { } stream)
            {
                try { await stream.DisposeAsync().ConfigureAwait(false); }
                finally { input = null; if (owned is { } data) Array.Clear(data); owned = null; }
            }
            GC.SuppressFinalize(this);
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

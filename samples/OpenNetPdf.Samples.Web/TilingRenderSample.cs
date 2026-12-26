using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class TilingRenderSample
{
    internal static readonly string[] Recipes=["constant-spacing","no-distortion","faster-spacing",
        "uncolored-gray","uncolored-rgb","uncolored-stroke","uncolored-stencil",
        "skew","reflection","negative-x","negative-y","negative-both","overlap","bbox-clip",
        "caller-clip","caller-matrix","form-initial","nested-form","nested-image","nested-pattern",
        "cell-alpha","cell-soft-mask","cell-group","outer-alpha-blend"];
    internal static readonly string[] Controls=["resource-cap","work-cap","pre-cancel","tiny-step","uncolored-color","active-cycle"];
    private const int SourceLimit=65536;
    private const string Status="Implemented — verification deferred";
    internal static string StatusFor(string recipe)=>Status;

    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen=true,MaxInputBytes=SourceLimit,MaxScratchBytes=SourceLimit,
        ScratchFactory=new BoundedScratch(),AsyncScratchFactory=new BoundedScratch(),
        MaxPages=1,MaxIndirectObjects=64,MaxTokenBytes=8192,MaxCollectionEntries=256,
        MaxDirectNesting=16,MaxReferenceTraversalDepth=16,MaxContentOperatorsPerPage=512,
        MaxContentBytesPerStream=65536,MaxLifetimeContentBytes=1048576,
        MaxFunctions=32,MaxFunctionSamples=1024,MaxGradientStops=16,MaxPatterns=16,MaxShadings=16,
        MaxPatternDepth=16,MaxPatternDataBytes=65536,MaxPatternInvocations=16384,
        MaxColorSpaces=32,MaxColorComponents=16,MaxColorSpaceDepth=16,MaxColorDataBytes=65536,
        MaxTransparencyStates=16,MaxTransparencyGroups=16,MaxSoftMasks=8,
        MaxTransparencyDepth=12,MaxTransparencyInvocations=256,MaxGraphicsStateDepth=32,
        MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=100000000,
        MaxLifetimeWork=300000000,Deadline=TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(string? control=null) => new() {
        Dpi=18,Limits=new() {
            MaxWidth=512,MaxHeight=512,MaxPixels=262144,MaxOutputBytes=1048576,
            MaxAccountedStorageBytes=67108864,MaxDecodedBytes=1048576,
            MaxWork=control=="work-cap"?32:100000000,MaxCommands=65536,MaxPathSegments=65536,
            MaxGlyphs=1,MaxGlyphPoints=1,MaxFontProgramBytes=1,MaxResourceDepth=16,MaxGroupDepth=12,
            MaxResourceInvocations=control=="resource-cap"?1:1000000,
            MaxFunctionEvaluations=1000000,
            MaxDiagnostics=32,Deadline=TimeSpan.FromSeconds(30)
        }
    };

    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var input = new TilingInput(Source(recipe, token), asynchronous);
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
                status = StatusFor(recipe), recipe, asynchronous, pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi,
                pixels.SourcePageIndex, pixels.EffectiveRegion, pixels.EffectiveRotation,
                format = pixels.Format.ToString(), pixels.Report, sourceClosed = input.Closed,
                asynchronousInputOnly = asynchronous,
                qualification = "Fixed original native colored/uncolored tiling inputs, all three TilingType declarations, signed steps, matrices, overlap, lexical dependencies and transparency. Configured18 DPI/50x40 pixels and finite replay/work/storage caps are not measured costs. Source/render integration is connected; source and document close before owned row access. No construction, rendering or checks have run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(control is "uncolored-color" or "active-cycle")
            return await SourceControl(control,asynchronous,token).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;token.ThrowIfCancellationRequested();
        var input=new TilingInput(Source(control=="tiny-step"?"tiny-step":"constant-spacing",token),asynchronous);
        using var cancelled=new CancellationTokenSource();
        if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;
        string operation=asynchronous?"RenderAsync":"Render";
        string? limit=control switch {
            "resource-cap"=>"MaxResourceInvocations",
            "work-cap"=>"MaxWork","tiny-step"=>"MaxPatternInvocations",_=>null
        };
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        try
        {
            // A valid ordinary source is acquired outside the narrow render catch.
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                :PdfDocument.Open(input,OpenOptions(),token);
            try
            {
                using var unexpected=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(control),attempt).ConfigureAwait(false)
                    :PdfRasterizer.Render(document,0,RenderOptions(control),attempt);
            }
            catch(PdfException error) when(control!="pre-cancel"&&error.Operation==operation
                &&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.LimitName==limit)
            {diagnostic=new{error.Operation,error.Code,error.FeatureId,error.LimitName,error.SourceOffset};}
            catch(OperationCanceledException error) when(control=="pre-cancel"&&error.CancellationToken==attempt)
            {diagnostic=new{operation,cancelled=true};}
            if(diagnostic is null)throw new InvalidOperationException("The fixed tiling control unexpectedly succeeded.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=StatusFor(control),control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Fixed runtime quota or original-token cancellation consumer; unrelated Open failures propagate. No source construction, rendering or checks have run."};
    }

    private static async Task Close(PdfDocument? document, TilingInput input, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TilingInput(byte[] bytes, bool asynchronousOnly) : Stream
    {
        private MemoryStream? input = new(bytes, false);
        private byte[]? owned = bytes;
        internal bool Closed => input is null;
        private MemoryStream Live => input ?? throw new ObjectDisposedException(nameof(TilingInput));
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
    private sealed class BoundedScratch:IPdfScratchFactory,IPdfAsyncScratchFactory
    {
        public IPdfScratchLease Create(PdfScratchRequest request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(request.MaximumBytes is <=0 or >SourceLimit)throw new InvalidOperationException("The fixed scratch allowance is invalid.");
            return new ScratchLease((int)request.MaximumBytes);
        }
        public ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request,CancellationToken token)
            =>ValueTask.FromResult(Create(request,token));
    }
    private sealed class ScratchLease:IPdfScratchLease
    {
        private byte[]? bytes;
        private MemoryStream? stream;
        public long MaximumBytes{get;}
        public Stream Stream=>stream??throw new ObjectDisposedException(nameof(ScratchLease));
        internal ScratchLease(int maximum)
        {MaximumBytes=maximum;bytes=new byte[maximum];stream=new MemoryStream(bytes,true);stream.SetLength(0);}
        public void Dispose()
        {try{stream?.Dispose();}finally{stream=null;if(bytes is{} data)Array.Clear(data);bytes=null;}}
        public async ValueTask DisposeAsync()
        {try{if(stream is{} live)await live.DisposeAsync().ConfigureAwait(false);}finally{stream=null;if(bytes is{} data)Array.Clear(data);bytes=null;}}
    }

}

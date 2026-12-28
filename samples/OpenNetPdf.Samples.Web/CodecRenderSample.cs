using System.Runtime.ExceptionServices;

namespace OpenNetPdf.Samples.Web;

internal static partial class CodecRenderSample
{
    internal static readonly string[] Recipes=["fax-1d","fax-1d-inverted","fax-mixed","fax-group4","fax-group4-inverted",
        "jbig2-mmr","jbig2-generic-0","jbig2-generic-1","jbig2-generic-2","jbig2-generic-3",
        "jbig2-refinement-0","jbig2-refinement-1","jbig2-text-arithmetic","jbig2-text-huffman",
        "jbig2-text-retained-context","jbig2-halftone-grid","jbig2-halftone-skip",
        "jpeg-progressive-gray","jpeg-progressive-rgb","jp2-lossless-gray","jp2-lossless-rgb","jp2-lossless-gray16",
        "jp2-lossy-rgb","jp2-alpha","tiff-gray2-strips","tiff-rgb16-planar-rotated","tiff-rgba8-tile",
        "tiff-palette4-packbits","tiff-gray8-lzw-predictor","tiff-gray16-lzw-predictor",
        "tiff-fax-mh","tiff-fax-t4","tiff-fax-t6","tiff-pages-0","tiff-pages-1","tiff-pages-2",
        "inline-gray","inline-rgb","inline-gray2","inline-gray16","inline-indexed","inline-stencil",
        "inline-decode","inline-ei-bytes","inline-asciihex","inline-ascii85","inline-runlength",
        "inline-flate","inline-lzw","inline-named-color","inline-full-keys","inline-unknown-keys",
        "inline-jpeg-gray","inline-jpeg-rgb","inline-fax-1d","inline-fax-mixed","inline-fax-group4",
        "inline-crlf","inline-leading-lf"];
    internal static readonly string[] Controls=["decoded-cap","resource-cap","work-cap","pre-cancel",
        "inline-malformed-raw","inline-truncated-raw","inline-missing-ei","inline-undelimited-ei",
        "inline-invalid-id-separator","inline-alias-type","inline-missing-eod",
        "inline-forbidden-jpx","inline-forbidden-jbig2","inline-unknown-filter"];
    private const int SourceLimit=1048576;
    private const string Status="Implemented — verification deferred";
    internal static string StatusFor(string recipe)=>Status;

    private static PdfOpenOptions OpenOptions()=>new() {
        LeaveOpen=true,MaxInputBytes=SourceLimit,MaxScratchBytes=SourceLimit,
        ScratchFactory=new BoundedScratch(),AsyncScratchFactory=new BoundedScratch(),
        MaxPages=1,MaxIndirectObjects=64,MaxTokenBytes=8192,MaxCollectionEntries=256,
        MaxContentOperatorsPerPage=128,MaxContentBytesPerStream=65536,MaxLifetimeContentBytes=262144,
        MaxImageDimension=64,MaxImagePixels=4096,MaxImageEncodedBytes=65536,MaxImageDecodedBytes=65536,
        MaxLifetimeImageDecodedBytes=1048576,MaxImageRowBytes=1024,MaxImageCodecRecords=8192,
        MaxImageCodecDepth=32,MaxImageCodecScratchBytes=4194304,
        MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=100000000,MaxLifetimeWork=300000000,
        Deadline=TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions(string? control=null)=>new() {
        Dpi=36,Limits=new() {
            MaxWidth=512,MaxHeight=512,MaxPixels=262144,MaxOutputBytes=1048576,
            MaxAccountedStorageBytes=67108864,MaxDecodedBytes=control=="decoded-cap"?1:16777216,
            MaxWork=control=="work-cap"?32:100000000,MaxCommands=1024,MaxPathSegments=8192,
            MaxGlyphs=1,MaxGlyphPoints=1,MaxFontProgramBytes=1,MaxResourceDepth=16,MaxGroupDepth=8,
            MaxResourceInvocations=control=="resource-cap"?1:1024,
            MaxFunctionEvaluations=1024,MaxDiagnostics=32,Deadline=TimeSpan.FromSeconds(30)
        }
    };

    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var input = new CodecInput(await Source(recipe,asynchronous,token).ConfigureAwait(false),asynchronous);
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
                sourceRecipe=recipe.StartsWith("inline-",StringComparison.Ordinal)?"inline":Selection(recipe).Recipe,
                sourcePreset=recipe.StartsWith("inline-",StringComparison.Ordinal)?recipe:Selection(recipe).Preset,
                configuredSourceSaves=recipe.StartsWith("inline-",StringComparison.Ordinal)?0:1,configuredImageInvocations=2,
                configuredBlackIs1=recipe.StartsWith("fax-",StringComparison.Ordinal)?(bool?)recipe.EndsWith("-inverted",StringComparison.Ordinal):null,
                pixels.SourcePageIndex, pixels.EffectiveRegion, pixels.EffectiveRotation,
                format = pixels.Format.ToString(), pixels.Report, sourceClosed = input.Closed,
                asynchronousInputOnly = asynchronous,
                qualification = recipe.StartsWith("inline-",StringComparison.Ordinal)
                    ?"Fixed original native BI/ID/EI PDF with two inline invocations. Samples/filters remain native; JPEG/fax use the existing fixed embedded resources. ID CRLF is one separator; after ID SPACE, a following LF is the first sample byte. Runtime input is strictly nonseekable with37-byte reads and rejects synchronous I/O/disposal in async mode. Source/document close before owned pixel rows. No source construction, render, comparison or check has run."
                    :"Fixed existing fax/JBIG2, progressive JPEG, JP2 and TIFF resources registered through public Core APIs and saved once without DecodeImage or reimport. TIFF is normalized by its existing registration API; other selected compressed payloads remain native. The same image paints twice, including paired shared globals where supplied. Public async registration/save/read/render APIs are selected in async mode. Runtime input is strictly nonseekable with37-byte reads and closes before owned pixel rows. No construction, render, comparison or check has run."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(control.StartsWith("inline-",StringComparison.Ordinal))return await InlineControl(control,asynchronous,token).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;token.ThrowIfCancellationRequested();
        var input=new CodecInput(await Source("fax-1d",asynchronous,token).ConfigureAwait(false),asynchronous);
        using var cancelled=new CancellationTokenSource();
        if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;
        string operation=asynchronous?"RenderAsync":"Render";
        string? limit=control switch {
            "decoded-cap"=>"MaxDecodedBytes","resource-cap"=>"MaxResourceInvocations",
            "work-cap"=>"MaxWork",_=>null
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
            if(diagnostic is null)throw new InvalidOperationException("The fixed codec control unexpectedly succeeded.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=Status,control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Fixed runtime quota or original-token cancellation consumer; unrelated Open failures propagate. No source construction, rendering or checks have run."};
    }

    private static async Task Close(PdfDocument? document, CodecInput input, bool asynchronous, Exception? primary)
    {
        Exception? failure = primary;
        try { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); }
        catch (Exception error) { if (failure is null) failure = error; else failure.Data["PdfLibrary.CleanupFailed"] = true; }
        if (primary is null && failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class CodecInput(byte[] bytes, bool asynchronousOnly) : Stream
    {
        private MemoryStream? input = new(bytes, false);
        private byte[]? owned = bytes;
        internal bool Closed => input is null;
        private MemoryStream Live => input ?? throw new ObjectDisposedException(nameof(CodecInput));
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

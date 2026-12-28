namespace OpenNetPdf.Samples.Web;

internal static partial class SvgExportSample
{
    internal const string Status="Implemented — verification deferred";
    internal const string TextStatus="Implemented — verification deferred";
    internal static readonly string[] Recipes;
    static SvgExportSample()
    {
        Recipes=["fill-rules","stroke-styles","clip","curves","transforms",
        "nonzero-origin","rotation","transparent","thin-flat-fill","degenerate-strokes",
        "mixed-ctm","reflection","hairline","region","additional-rotation",
        ..RasterTextSample.Recipes.Select(recipe=>"text-"+recipe),..ImageRecipes,..RasterRecipes,
        ..FormRecipes,..LayerRecipes,..AppearanceRecipes,..SelectionRasterRecipes,..PaintServerRecipes];
        Controls=["output-cap","xml-cap","path-cap","pre-cancel",
        "unsupported-shading","font-rights","destination-failure-open","destination-failure-close",
        "glyph-cap","font-byte-cap","glyph-point-cap","unbound-font",
        "image-pixel-cap","image-decoded-cap","image-output-cap",
        "raster-width-cap","raster-height-cap","raster-pixel-cap","raster-output-cap","raster-pre-cancel",
        "raster-destination-open","raster-destination-close","raster-denied-extraction",..FormControls,..PaintServerControls];
    }
    internal static readonly string[] Controls;
    private const int SourceLimit=262144,OutputLimit=1048576;
    internal sealed class Result(byte[] bytes,int length,object description):IDisposable
    {
        private byte[]? owned=bytes;
        internal ReadOnlyMemory<byte> Bytes=>(owned??throw new ObjectDisposedException(nameof(Result))).AsMemory(0,length);
        internal object Description{get;}=description;
        public void Dispose(){if(owned is { } value){owned=null;Array.Clear(value);}}
    }
    private static PdfOpenOptions OpenOptions(string recipe)=>new(){LeaveOpen=false,MaxInputBytes=SelectionRecipe(recipe)?4194304:SourceLimit,MaxPages=8,
        Password=recipe=="raster-denied-extraction"?"sample-user".AsMemory():(ReadOnlyMemory<char>?)null,
        MaxIndirectObjects=SelectionRecipe(recipe)?8192:512,MaxContentOperatorsPerPage=65536,MaxContentBytesPerStream=SelectionRecipe(recipe)?4194304:SourceLimit,
        MaxAccountedStorageBytes=SelectionRecipe(recipe)?134217728:67108864,MaxWorkPerOperation=SelectionRecipe(recipe)?300000000:100000000,MaxLifetimeWork=SelectionRecipe(recipe)?1000000000:300000000,
        Deadline=TimeSpan.FromSeconds(SelectionRecipe(recipe)?60:30)};
    private static PdfSvgExportOptions Options(string recipe,string? control=null,PdfRenderFontBinding[]? bindings=null,PdfOptionalContentState? state=null)=>new(){
        LeaveOpen=control is "destination-failure-open" or "raster-destination-open",Dpi=recipe=="raster-ceil-edge"?37:IsRaster(recipe)?18:96,
        Mode=IsRaster(recipe)?PdfSvgExportMode.RasterizedPage:PdfSvgExportMode.Vector,
        Region=recipe=="raster-ceil-edge"?new PdfPageBox(40.1,30.2,180.4,130.7):recipe is "region" or "raster-region"?new PdfPageBox(40,30,180,130):null,
        AdditionalRotation=recipe is "additional-rotation" or "raster-additional-rotation" or "appearance-native-additional-rotation"?90:0,
        OptionalContentState=state,
        Appearances=SelectionName(recipe).StartsWith("appearance-native-content-only",StringComparison.Ordinal)?PdfSvgAppearanceMode.ContentOnly:PdfSvgAppearanceMode.Include,
        Background=recipe is "transparent" or "raster-transparent"?null:new PdfRgba32(255,255,255,255),
        FontBindings=bindings??[],
        Limits=new(){MaxOutputBytes=control is "output-cap" or "raster-output-cap"?16:control=="image-output-cap"?1024:PaintServerRecipe(recipe)?4194304:OutputLimit,
            MaxXmlElements=control=="xml-cap"?1:PaintServerRecipe(recipe)?262144:16384,MaxPathSegments=control=="path-cap"?1:PaintServerRecipe(recipe)?262144:65536,
            MaxAccountedStorageBytes=IsRaster(recipe)||SelectionRecipe(recipe)?134217728:67108864,MaxDecodedBytes=control=="image-decoded-cap"?1:16777216,MaxWork=SelectionRecipe(recipe)?300000000:IsRaster(recipe)?250000000:100000000,
            MaxCommands=IsRaster(recipe)||SelectionRecipe(recipe)?65536:8192,MaxGlyphs=control=="glyph-cap"?1:IsRaster(recipe)?16384:1024,
            MaxGlyphPoints=control=="glyph-point-cap"?1:IsRaster(recipe)?1000000:65536,MaxFontProgramBytes=control=="font-byte-cap"?1:4194304,
            MaxResources=PaintServerRecipe(recipe)?8192:128,MaxResourceDepth=24,MaxGroupDepth=12,MaxResourceInvocations=control=="tile-invocation-cap"?4:IsRaster(recipe)||SelectionRecipe(recipe)?1000000:512,
            MaxFunctionEvaluations=IsRaster(recipe)?1000000:65536,MaxImagePixels=control=="image-pixel-cap"?4:262144,MaxRasterPixels=control=="raster-pixel-cap"?1:262144,
            MaxRasterWidth=control=="raster-width-cap"?1:512,MaxRasterHeight=control=="raster-height-cap"?1:512,MaxDiagnostics=64,Deadline=TimeSpan.FromSeconds(SelectionRecipe(recipe)?60:30)}
    };
    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        byte[] source=await Source(recipe,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(source,asynchronous);
        var document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(recipe),token).ConfigureAwait(false)
            :PdfDocument.Open(input,OpenOptions(recipe),token);
        var destination=new Destination(asynchronous,capacity:PaintServerRecipe(recipe)?4194304:OutputLimit);
        Exception? primary=null;byte[]? boundProgram=null;PdfRenderFontBinding[] bindings=[];PdfOptionalContentState? selectedState=null;
        try
        {
            PdfSvgExportReport report;
            try
            {
                if(recipe is "text-explicit-binding" or "raster-text-explicit-binding")
                {
                    var acquired=await Bind(document,asynchronous,token).ConfigureAwait(false);
                    boundProgram=acquired.Program;bindings=acquired.Bindings;
                }
                selectedState=await SelectionState(document,recipe,asynchronous,token).ConfigureAwait(false);
                var options=Options(recipe,bindings:bindings,state:selectedState);
                report=asynchronous?await PdfSvgExporter.ExportAsync(document,SourcePage(recipe),destination,options,token).ConfigureAwait(false)
                    :PdfSvgExporter.Export(document,SourcePage(recipe),destination,options,token);
            }
            catch(Exception error){primary=error;throw;}
            finally
            {
                try{await Close(document,asynchronous,primary).ConfigureAwait(false);}
                finally{if(boundProgram is not null)Array.Clear(boundProgram);boundProgram=null;Array.Clear(bindings);bindings=[];}
            }
            token.ThrowIfCancellationRequested();
            var description=new{status=Status,textStatus=recipe.StartsWith("text-",StringComparison.Ordinal)?TextStatus:null,
                imageStatus=recipe.StartsWith("image-codec-inline-",StringComparison.Ordinal)?InlineImageStatus:recipe.StartsWith("image-",StringComparison.Ordinal)?ImageStatus:null,
                rasterStatus=IsRaster(recipe)?RasterStatus:null,formsStatus=SelectionRecipe(recipe)?FormsStatus:null,sourcePage=SourcePage(recipe),selectedMode=IsRaster(recipe)?"RasterizedPage":"Vector",
                paintServerStatus=PaintServerRecipe(recipe)?PaintServerStatus:null,
                recipe,asynchronous,report,sourceClosed=input.Closed,
                requestedAppearances=SelectionName(recipe).StartsWith("appearance-native-content-only",StringComparison.Ordinal)?"ContentOnly":"Include",
                selectedState=selectedState is null?null:new{selectedState.ConfigurationId,selectedState.Mode,selectedState.Event,selectedState.GroupStates},
                input.AsyncReads,inputAsyncDisposed=input.AsyncDisposed,destinationClosed=destination.Closed,destination.AsyncWrites,
                destinationAsyncDisposed=destination.AsyncDisposed,bytes=destination.Count,
                boundFontObject=recipe is "text-explicit-binding" or "raster-text-explicit-binding"?5:(int?)null,
                metricConstruction=recipe.StartsWith("text-metric-",StringComparison.Ordinal)?RasterTextSample.MetricConstruction(recipe[5..]):null,
                rasterQualification=IsRaster(recipe)
                    ?"Mode is explicitly RasterizedPage: the complete selected source page/region passes through the original-source renderer under the ExportSvg extraction guard. RasterReport contains actual renderer notices. The single page PNG is not native image inventory; ImageResourceCount/NormalizedImagePixels remain zero. The exact point viewport clips ceil padding from bitmap extent RasterWidth/Height*72/Dpi, without stretching. Existing authoring-backed transparency sources may also run their documented save/reopen/extraction source construction; that is not output verification. Strict source and destination async paths use actual awaited I/O. No raster/source/crypto/export or control execution has run."
                    :null,
                imageQualification=recipe.StartsWith("image-",StringComparison.Ordinal)
                    ?"Native image grids are normalized to straight sRGB RGBA8 and embedded as bounded PNG data resources, with no page screenshot. ImageResourceCount and NormalizedImagePixels are actual output facts. ImageMaskBaked/ImageMaskResampled report native mask handling; independent mask grids can lose sampling detail. Final channel quantization is at most half of one 8-bit step, not a source-color or viewer fidelity measurement. Interpolate supplies a viewer hint and ImageSamplingViewerDependent disclosure. Ordinary codec sources use public image registration and one source save; PNG/TIFF containers may be normalized by their existing importer. Inline sources are original bounded native BI/ID/EI inputs without a builder source save. These source constructors and exports have not run."
                    :null,
                selectionQualification=SelectionRecipe(recipe)?"Normal object alpha wraps completed fill/stroke or glyph objects. Ordinary Forms preserve caller paths/text/clips; isolated nonknockout output-RGB groups apply invocation alpha once. Explicit layer overrides are evaluated on this live document; null requests Initial/View. Hidden structural validation persists. Appearance streams, exact AS, flags, OC, matrix and order use the shared renderer; ContentOnly exclusions are actual report entries in both modes. Reused authored sources run their existing bounded save/reopen source construction, not output verification. No regeneration or viewer fallback artwork is invented.":null,
                qualification="Fixed original source; complete visual SVG staging precedes output. Source and document close before result bytes. Nonseekable destination uses awaited async writes/disposal. Preview is an inert image, never injected XML. Original GIDs/PDF widths/matrices feed outlines, not browser text or reshaping. Exact source asset 5/generation 0 is bound explicitly when requested; owned caller program bytes clear after export. Metric inputs are original AM geometry; licensed ABeeZee bytes are not modified. TextOutlined discloses loss of selectable/searchable/accessible text. Visual export excludes document semantics and is not redaction, secure erasure or signature preservation. DPI-dependent hairline/degenerate geometry and viewer antialiasing are disclosed by the exporter. No source generation, export, browser or verification has run."};
            return new(destination.Detach(),destination.Count,description);
        }
        finally
        {
            try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}
            finally{destination.Release();}
        }
    }
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(Array.IndexOf(PaintServerControls,control)>=0)return await PaintServerControl(control,asynchronous,token).ConfigureAwait(false);
        if(Array.IndexOf(FormControls,control)>=0)return await SelectionControl(control,asynchronous,token).ConfigureAwait(false);
        string recipe=control switch{
            "unsupported-shading" or "font-rights"=>control,
            "glyph-cap" or "font-byte-cap" or "glyph-point-cap"=>"text-fill",
            "unbound-font"=>"text-explicit-binding",
            "image-pixel-cap"=>"image-native-soft-mask-grid",
            "raster-denied-extraction"=>control,
            "raster-width-cap" or "raster-height-cap" or "raster-pixel-cap" or "raster-output-cap" or "raster-pre-cancel"
                or "raster-destination-open" or "raster-destination-close"=>"raster-ceil-edge",
            "image-decoded-cap" or "image-output-cap"=>"image-native-jpeg-rgb",_=>"curves"};
        byte[] source=await Source(recipe,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(source,asynchronous);
        var document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(recipe),token).ConfigureAwait(false)
            :PdfDocument.Open(input,OpenOptions(recipe),token);
        bool destinationFailure=control is "destination-failure-open" or "destination-failure-close" or "raster-destination-open" or "raster-destination-close";
        var destination=new Destination(asynchronous,destinationFailure?64:null);
        using var cancelled=new CancellationTokenSource();if(control is "pre-cancel" or "raster-pre-cancel")cancelled.Cancel();
        var attempt=control is "pre-cancel" or "raster-pre-cancel"?cancelled.Token:token;
        object? refusal=null;Exception? primary=null;
        try
        {
            try
            {
                try
                {
                    if(asynchronous)await PdfSvgExporter.ExportAsync(document,0,destination,Options(recipe,control),attempt).ConfigureAwait(false);
                    else PdfSvgExporter.Export(document,0,destination,Options(recipe,control),attempt);
                }
                catch(PdfException error) when(error.Operation==(asynchronous?"ExportSvgAsync":"ExportSvg")&&(
                    error.FeatureId=="PDF-080"&&error.Code=="ResourceLimitExceeded"&&error.LimitName==(control switch{
                        "output-cap"=>"MaxOutputBytes","xml-cap"=>"MaxXmlElements","path-cap"=>"MaxPathSegments",
                        "glyph-cap"=>"MaxGlyphs","font-byte-cap"=>"MaxFontProgramBytes","glyph-point-cap"=>"MaxGlyphPoints",
                        "image-pixel-cap"=>"MaxImagePixels","image-decoded-cap"=>"MaxDecodedBytes","image-output-cap"=>"MaxOutputBytes",
                        "raster-width-cap"=>"MaxRasterWidth","raster-height-cap"=>"MaxRasterHeight","raster-pixel-cap"=>"MaxRasterPixels",
                        "raster-output-cap"=>"MaxOutputBytes",_=>null})
                    ||error.FeatureId=="PDF-070"&&error.Code=="UnsupportedFeature"
                        &&(error.Data["PdfLibrary.SvgExportReason"] as string)==(control switch{
                            "unsupported-shading"=>"SvgPaintServerProfile","font-rights"=>"FontOutlineExportRights",
                            "unbound-font"=>"I47-unembedded-font",_=>null})
                        &&(control is "unsupported-shading" or "font-rights" or "unbound-font")))
                {refusal=new{error.Code,error.FeatureId,error.Operation,error.LimitName,reason=error.Data["PdfLibrary.SvgExportReason"] as string};}
                catch(PdfException error) when(control=="raster-denied-extraction"&&error.Operation==(asynchronous?"ExportSvgAsync":"ExportSvg")
                    &&error.FeatureId=="PDF-050"&&error.Code=="PermissionDenied"&&(error.Data["PdfLibrary.Permission"] as string)=="Extract")
                {refusal=new{error.Code,error.FeatureId,error.Operation,permission="Extract"};}
                catch(OperationCanceledException error) when((control is "pre-cancel" or "raster-pre-cancel")&&error.CancellationToken==attempt)
                {refusal=new{cancelled=true};}
                catch(IOException error) when(destinationFailure&&ReferenceEquals(error,destination.Failure))
                {refusal=new{destinationFailure=true};}
                if(refusal is null)throw new InvalidOperationException("The fixed SVG export control unexpectedly succeeded.");
            }
            catch(Exception error){primary=error;throw;}
            finally{await Close(document,asynchronous,primary).ConfigureAwait(false);}
            token.ThrowIfCancellationRequested();
            return new{status=Status,textStatus=control is "font-rights" or "glyph-cap" or "font-byte-cap" or "glyph-point-cap" or "unbound-font"?TextStatus:null,
                imageStatus=control.StartsWith("image-",StringComparison.Ordinal)?ImageStatus:null,
                rasterStatus=IsRaster(recipe)?RasterStatus:null,
                control,asynchronous,refusal,sourceClosed=input.Closed,
                destinationBytes=destination.Count,destinationUntouched=destination.Count==0,
                destinationClosed=destination.Closed,destination.AsyncWrites,destination.AsyncDisposed,
                leaveOpenRequested=control is "destination-failure-open" or "raster-destination-open",
                qualification="Valid source Open precedes the narrow export catch. Staging failures report actual untouched-output observations; destination failures may leave a prefix. No control or output comparison has run."};
        }
        finally
        {
            try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}
            finally{destination.Release();}
        }
    }
    private static async Task<(PdfRenderFontBinding[] Bindings,byte[] Program)> Bind(PdfDocument document,bool asynchronous,CancellationToken token)
    {
        var options=new PdfAssetExtractionOptions{
            Kinds=PdfAssetKinds.Font,MaxAssets=4,MaxOccurrences=16,MaxMetadataNodes=4096,
            MaxMetadataDepth=16,MaxFormDepth=4,MaxFormInvocations=16,MaxPathSegments=4096,
            MaxEncodedBytes=262144,MaxDecodedBytes=262144,MaxWork=10000000,
            MaxAccountedStorageBytes=16777216,Deadline=TimeSpan.FromSeconds(30)};
        var assets=asynchronous?await document.GetPageAssetsAsync(0,options,token).ConfigureAwait(false)
            :document.GetPageAssets(0,options,token);
        var font=assets.Assets.Single(asset=>asset.Kind==PdfAssetKind.Font&&asset.SourceObjectNumber==5&&asset.SourceGeneration==0);
        byte[] program=await RasterTextSample.FontProgram(asynchronous,token).ConfigureAwait(false);
        try{return([new PdfRenderFontBinding(font,program)],program);}
        catch{Array.Clear(program);throw;}
    }
    private static async ValueTask Close(PdfDocument document,bool asynchronous,Exception? primary)
    {
        try{await ContentInventorySample.Close(document,asynchronous).ConfigureAwait(false);}
        catch(Exception) when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
    }
    private sealed class Input(byte[] bytes,bool asynchronous):Stream
    {
        private readonly MemoryStream inner=new(bytes,false);
        internal bool Closed{get;private set;}internal int AsyncReads{get;private set;}internal bool AsyncDisposed{get;private set;}
        public override bool CanRead=>!Closed;public override bool CanSeek=>!Closed;public override bool CanWrite=>false;
        public override long Length=>inner.Length;public override long Position{get=>inner.Position;set=>inner.Position=value;}
        public override long Seek(long offset,SeekOrigin origin)=>inner.Seek(offset,origin);
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {if(asynchronous)throw new InvalidOperationException("Async source rejects synchronous reads.");return inner.Read(buffer[..Math.Min(buffer.Length,37)]);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();AsyncReads++;await Task.Yield();return await inner.ReadAsync(buffer[..Math.Min(buffer.Length,37)],token).ConfigureAwait(false);}
        protected override void Dispose(bool disposing)
        {if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async source rejects synchronous disposal.");Closed=true;inner.Dispose();Array.Clear(bytes);}base.Dispose(disposing);}
        public override async ValueTask DisposeAsync()
        {if(!Closed){Closed=true;AsyncDisposed=true;await inner.DisposeAsync().ConfigureAwait(false);Array.Clear(bytes);}GC.SuppressFinalize(this);}
        public override void Flush()=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
    private sealed class Destination(bool asynchronous,int? failAfter=null,int capacity=OutputLimit):Stream
    {
        private byte[]? bytes=new byte[capacity];
        internal int Count{get;private set;}internal bool Closed{get;private set;}internal int AsyncWrites{get;private set;}internal bool AsyncDisposed{get;private set;}
        internal IOException Failure{get;}=new("The fixed SVG destination refused a write.");
        internal byte[] Detach(){var value=bytes??throw new ObjectDisposedException(nameof(Destination));bytes=null;return value;}
        internal void Release(){if(bytes is { } value){bytes=null;Array.Clear(value);}}
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!Closed;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        private void Store(ReadOnlySpan<byte> value)
        {
            ObjectDisposedException.ThrowIf(Closed,this);
            if(value.Length>capacity-Count)throw new IOException("The fixed SVG destination exceeded its bound.");
            int accepted=failAfter is { } maximum?Math.Min(value.Length,Math.Max(0,maximum-Count)):value.Length;
            value[..accepted].CopyTo(bytes!.AsSpan(Count));Count+=accepted;
            if(accepted!=value.Length||failAfter is { } end&&Count>=end)throw Failure;
        }
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> value)
        {if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous writes.");Store(value);}
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> value,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();AsyncWrites++;await Task.Yield();token.ThrowIfCancellationRequested();Store(value.Span);}
        public override void Flush(){if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous flush.");}
        public override Task FlushAsync(CancellationToken token){token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        protected override void Dispose(bool disposing)
        {if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async destination rejects synchronous disposal.");Closed=true;}base.Dispose(disposing);}
        public override ValueTask DisposeAsync(){Closed=true;AsyncDisposed=true;GC.SuppressFinalize(this);return ValueTask.CompletedTask;}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
    }
}

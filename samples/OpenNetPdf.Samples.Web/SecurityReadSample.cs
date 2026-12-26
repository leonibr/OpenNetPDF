namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    private static readonly string[] R6Recipes=["user","owner","absent-empty-user","explicit-empty-user",
        "unicode-mapped","byte-truncation","source-close","object-stream","object-stream-owner","font-image",
        "direct-encrypt","indirect-filter-metadata",
        "mixed-identity-strings","mixed-identity-streams","mixed-identity-defaults",
        "mixed-crypt-identity","mixed-crypt-aes","mixed-crypt-default",
        "mixed-metadata-clear","mixed-metadata-encrypted","mixed-eff-identity",
        "mixed-eff-aes","mixed-efopen","mixed-content-array","mixed-incremental","mixed-inspections"];
    internal static readonly string[] Recipes=R6Recipes.Concat(R6Recipes.Where(recipe=>recipe!="mixed-efopen").Select(recipe=>"r5-"+recipe))
        .Append("r5-one-hash-round").ToArray();
    internal static readonly string[] Controls=["wrong-password","missing-password","bad-permissions","bad-padding","round-limit","pre-cancel",
        "r5-default-disabled","r5-wrong-password","r5-missing-password","r5-bad-permissions","r5-bad-padding","r5-pre-cancel","r5-named-filter","r5-efopen"];
    internal const string Status="Implemented — verification deferred";
    internal static string StatusFor(string recipe)=>Status;
    private static bool IsRevision5(string recipe)=>recipe.StartsWith("r5-",StringComparison.Ordinal);
    private static string BaseRecipe(string recipe)=>IsRevision5(recipe)?recipe[3..]:recipe;
    private static ReadOnlyMemory<char>? Credential(string recipe)=>BaseRecipe(recipe) switch {
        "owner" or "object-stream-owner"=>"sample-owner".AsMemory(),"absent-empty-user" or "missing-password"=>null,
        "explicit-empty-user"=>ReadOnlyMemory<char>.Empty,"unicode-mapped"=>"I\u00ADX".AsMemory(),
        "byte-truncation"=>(new string('A',126)+"é").AsMemory(),"wrong-password"=>"incorrect-fixed-input".AsMemory(),
        _=>"sample-user".AsMemory()
    };
    private static PdfOpenOptions Options(string recipe)=>new(){
        LeaveOpen=false,Password=Credential(recipe),AllowRevision5=IsRevision5(recipe)&&BaseRecipe(recipe)!="default-disabled",
        MaxInputBytes=131072,MaxPages=1,MaxIndirectObjects=64,
        MaxPasswordCodeUnits=4096,MaxEncryptionDictionaryBytes=4096,MaxCryptFilters=4,
        MaxPasswordHashRounds=recipe is "round-limit" or "r5-one-hash-round"?1:288,
        MaxDecryptedBytesPerOperation=1048576,MaxLifetimeDecryptedBytes=4194304,
        MaxContentBytesPerStream=65536,MaxLifetimeContentBytes=262144,
        MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=200000000,
        MaxLifetimeWork=500000000,Deadline=TimeSpan.FromSeconds(30)
    };
    private static PdfRenderOptions RenderOptions()=>new(){Dpi=36,Limits=new(){
        MaxWidth=512,MaxHeight=512,MaxPixels=262144,MaxOutputBytes=1048576,
        MaxAccountedStorageBytes=33554432,MaxDecodedBytes=1048576,MaxCommands=4096,
        MaxPathSegments=65536,MaxFontProgramBytes=65536,MaxWork=100000000,Deadline=TimeSpan.FromSeconds(30)
    }};
    internal static byte[] EncryptedSource(string recipe,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        return Source(recipe,token);
    }
    internal static async Task<RasterPathsSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        byte[] source=Source(recipe,token);
        await using var input=new Input(source,asynchronous);
        object? inspections=BaseRecipe(recipe)=="mixed-inspections"
            ?await ObserveInspections(source,recipe,asynchronous,token).ConfigureAwait(false):null;
        var document=asynchronous?await PdfDocument.OpenAsync(input,Options(recipe),token).ConfigureAwait(false)
            :PdfDocument.Open(input,Options(recipe),token);
        PdfRenderedPage? pixels=null;
        try
        {
            PdfSecurityInfo security;bool hasTitle;int pageCount;object? mixed=null;
            Exception? primary=null;
            try
            {
                security=asynchronous?await document.GetSecurityInfoAsync(token).ConfigureAwait(false):document.GetSecurityInfo(token);
                // Open[Async] already acquired and detached this metadata. The
                // getter returns that cache and performs no source I/O.
                hasTitle=document.GetDocumentInfo(token)?.Title is not null;pageCount=document.PageCount;
                if(BaseRecipe(recipe).StartsWith("mixed-",StringComparison.Ordinal))
                    mixed=await ObserveMixed(document,BaseRecipe(recipe),asynchronous,token).ConfigureAwait(false);
                pixels=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(),token).ConfigureAwait(false)
                    :PdfRasterizer.Render(document,0,RenderOptions(),token);
            }
            catch(Exception error){primary=error;throw;}
            finally
            {
                try{await ContentInventorySample.Close(document,asynchronous).ConfigureAwait(false);}
                catch(Exception) when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
            }
            token.ThrowIfCancellationRequested();
            return new(pixels,new{status=StatusFor(recipe),recipe,asynchronous,pageCount,hasTitle,security,mixed,inspections,
                sourceClosed=input.Closed,input.AsyncReads,input.AsyncDisposed,metadataFromOpenCache=true,
                pixels.Width,pixels.Height,pixels.Stride,pixels.Dpi,format=pixels.Format.ToString(),pixels.Report,
                qualification="Original deterministic R5/R6 teaching input uses fixed documented credentials, salts, keys and IVs; it is unsuitable for real data and is not a public encryption-writer API. R5 is historical compatibility, not recommended security; its source hashes once with SHA-256, while R6 uses its actual repeated protocol. Source authoring is CPU work even on async requests; reader source I/O rejects synchronous reads/disposal on the async path. No crypto, source generation, Open, render or check has run. Pixels and metadata presence do not authenticate document integrity. No clear PDF download is provided."});
        }
        catch{pixels?.Dispose();throw;}
    }
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        byte[] source=Source(control,token);
        string kind=BaseRecipe(control);
        await using var input=new Input(source,asynchronous);
        using var cancelled=new CancellationTokenSource();
        if(kind=="pre-cancel")cancelled.Cancel();
        CancellationToken attempt=kind=="pre-cancel"?cancelled.Token:token;
        PdfDocument? document=null;object? refusal=null;
        Exception? primary=null;
        try
        {
            document=asynchronous?await PdfDocument.OpenAsync(input,Options(control),attempt).ConfigureAwait(false)
                :PdfDocument.Open(input,Options(control),attempt);
            if(kind=="bad-padding")
            {
                using var pixels=asynchronous?await PdfRasterizer.RenderAsync(document,0,RenderOptions(),attempt).ConfigureAwait(false)
                    :PdfRasterizer.Render(document,0,RenderOptions(),attempt);
            }
        }
        catch(PdfException error) when(
            (error.Operation==(asynchronous?"OpenAsync":"Open")||kind=="bad-padding"&&error.Operation==(asynchronous?"RenderAsync":"Render"))&&(
            error.FeatureId=="PDF-050"&&((kind=="wrong-password"&&error.Code=="InvalidPassword")
                ||(kind=="missing-password"&&error.Code=="PasswordRequired")
                ||((kind is "bad-permissions" or "bad-padding")&&error.Code=="MalformedInput")
                ||IsRevision5(control)&&error.Code=="UnsupportedFeature"&&(kind is "default-disabled" or "named-filter" or "efopen")
                    &&(error.Data["PdfLibrary.SecurityReason"] as string)==(kind switch{
                        "default-disabled"=>"Revision5Disabled","named-filter"=>"SecurityCryptFilterProfile","efopen"=>"SecurityAuthenticationEventProfile",_=>null}))
            ||kind=="round-limit"&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.LimitName=="MaxPasswordHashRounds"))
        {refusal=new{error.Code,error.FeatureId,error.Operation,error.LimitName,reason=error.Data["PdfLibrary.SecurityReason"] as string};}
        catch(OperationCanceledException error) when(kind=="pre-cancel"&&error.CancellationToken==attempt)
        {refusal=new{cancelled=true};}
        catch(Exception error){primary=error;throw;}
        finally
        {
            try
            {
                if(document is not null)
                    try{await ContentInventorySample.Close(document,asynchronous).ConfigureAwait(false);}
                    catch(Exception error){if(primary is null){primary=error;throw;}primary.Data["PdfLibrary.CleanupFailed"]=true;}
            }
            finally
            {
                try{if(asynchronous)await input.DisposeAsync().ConfigureAwait(false);else input.Dispose();}
                catch(Exception) when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
            }
        }
        if(refusal is null)throw new InvalidOperationException("The encrypted-reader control unexpectedly succeeded.");
        token.ThrowIfCancellationRequested();
        return new{status=StatusFor(control),control,asynchronous,refusal,sourceClosed=input.Closed,
            qualification="Fixed source acquisition precedes the narrow refusal. No supplied credential, key, dictionary, decrypted value or provider message is included. No control has run."};
    }
    internal sealed class Input(byte[] bytes,bool asynchronous):Stream
    {
        private readonly MemoryStream inner=new(bytes,false);
        internal bool Closed{get;private set;}
        internal bool AsyncDisposed{get;private set;}
        internal int AsyncReads{get;private set;}
        public override bool CanRead=>!Closed;
        public override bool CanSeek=>!Closed;
        public override bool CanWrite=>false;
        public override long Length=>inner.Length;
        public override long Position{get=>inner.Position;set=>inner.Position=value;}
        public override long Seek(long offset,SeekOrigin origin)=>inner.Seek(offset,origin);
        public override int Read(byte[] buffer,int offset,int count)
        {if(asynchronous)throw new InvalidOperationException("Async-only source rejects sync reads.");return inner.Read(buffer,offset,Math.Min(count,31));}
        public override int Read(Span<byte> buffer)
        {if(asynchronous)throw new InvalidOperationException("Async-only source rejects sync reads.");return inner.Read(buffer[..Math.Min(buffer.Length,31)]);}
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();AsyncReads++;return inner.ReadAsync(buffer[..Math.Min(buffer.Length,31)],token);}
        protected override void Dispose(bool disposing)
        {
            if(disposing&&!Closed){if(asynchronous)throw new InvalidOperationException("Async-only source rejects sync disposal.");Closed=true;try{inner.Dispose();}finally{Array.Clear(bytes);}}
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {if(!Closed){Closed=true;AsyncDisposed=true;try{await inner.DisposeAsync().ConfigureAwait(false);}finally{Array.Clear(bytes);}}GC.SuppressFinalize(this);}
        public override void Flush()=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    internal const string Status="Implemented — verification deferred";
    private const int OutputLimit=4194304;
    internal static readonly string[] Recipes=["blank-generated-owner","authored-families","attachments-portfolio",
        "imported-typed-families","imported-attributes","imported-portfolio","known-owner","restricted-new-user",
        "empty-user","mapped-user","truncated-user","optimized-dedup","optimized-combined",
        "owner-origin-declarations","user-origin-unrestricted",
        "restricted-user-default","restricted-assembly","restricted-annotation","restricted-fill","restricted-replace",
        "restricted-last-import","restricted-mixed-user-owner","restricted-mixed-owner-user","restricted-subset",
        "restricted-normalized-fill","restricted-normalized-assembly","restricted-all-families",
        "permissions-print","permissions-modify","permissions-extract","permissions-annotate","permissions-fill",
        "permissions-accessibility","permissions-assemble","permissions-quality"];
    internal sealed class Result(byte[][] bytes,int[] lengths,object description):IDisposable
    {
        private byte[][]? owned=bytes;
        internal object Description{get;}=description;
        internal ReadOnlyMemory<byte> Bytes(string variant)
        {int index=variant=="first"?0:variant=="second"?1:throw new ArgumentOutOfRangeException(nameof(variant));return(owned??throw new ObjectDisposedException(nameof(Result)))[index].AsMemory(0,lengths[index]);}
        public void Dispose(){if(owned is { } value){owned=null;foreach(var item in value)Array.Clear(item);}}
    }
    // Fixed teaching values are documented on the page only. No credential or
    // generated Owner enters query parameters, report objects or output names.
    private sealed class Credentials:IDisposable
    {
        internal char[]? User;internal char[]? Owner;internal char[] ReopenUser;
        internal Credentials(string recipe)
        {
            string value=recipe switch{"empty-user" or "empty-user-refused"=>"","mapped-empty"=>"\u00ad",
                "mapped-user"=>"I\u00adX","truncated-user" or "equal-truncated"=>new string('A',126)+"é-first",
                "equal-prepared"=>"IX","prohibited"=>"\u0007",_=>"teaching-user"};
            User=recipe=="missing-user"?null:value.ToCharArray();
            ReopenUser=(recipe=="mapped-user"?"IX":recipe=="truncated-user"?new string('A',126)+"é-second":value).ToCharArray();
            if(recipe is "known-owner" or "restricted-new-user" or "mapped-user" or "truncated-user" or "restricted-known-owner")Owner="teaching-owner".ToCharArray();
            if(recipe=="empty-owner")Owner=[];
            if(recipe=="equal-raw")Owner="teaching-user".ToCharArray();
            if(recipe=="equal-prepared")Owner="I\u00adX".ToCharArray();
            if(recipe=="equal-truncated")Owner=(new string('A',126)+"é-second").ToCharArray();
        }
        public void Dispose(){if(User is not null)Array.Clear(User);if(Owner is not null)Array.Clear(Owner);Array.Clear(ReopenUser);User=Owner=null;ReopenUser=[];}
    }
    private static PdfDocumentBuilder Builder()=>PdfDocumentBuilder.Create(new(){MaxPages=12,MaxIndirectObjects=16384,
        MaxFonts=16,MaxImages=16,MaxAttachments=8,MaxAttachmentEncodedBytes=65536,MaxAttachmentDecodedBytes=65536,
        MaxAttachmentAggregateEncodedBytes=262144,MaxAttachmentAggregateBytes=262144,MaxLifetimeAttachmentDecodedBytes=1048576,
        MaxContentCommandsPerPage=65536,MaxContentBytesPerStream=OutputLimit,MaxLifetimeContentBytes=33554432,
        MaxStructureElements=256,MaxStructureNodes=65536,MaxStructureContentItems=2048,MaxStructureTextBytes=262144,
        MaxStructureParentTreeEntries=4096,MaxAnnotationNodes=131072,MaxAnnotationAppearanceBytes=OutputLimit,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=500000000,MaxLifetimeWork=4000000000,
        Deadline=TimeSpan.FromSeconds(90)});
    private static PdfOpenOptions OpenOptions(ReadOnlyMemory<char>? password=null)=>new(){LeaveOpen=false,Password=password,
        MaxInputBytes=OutputLimit,MaxPages=12,MaxIndirectObjects=16384,MaxTokenBytes=65536,MaxCollectionEntries=65536,
        MaxReferenceTraversalDepth=64,MaxDirectNesting=64,MaxContentOperatorsPerPage=65536,MaxContentBytesPerStream=OutputLimit,
        MaxLifetimeContentBytes=33554432,MaxAttachments=8,MaxAttachmentEncodedBytes=65536,MaxAttachmentDecodedBytes=65536,
        MaxAttachmentAggregateEncodedBytes=262144,MaxAttachmentAggregateBytes=262144,MaxLifetimeAttachmentDecodedBytes=1048576,
        MaxStructureElements=256,MaxStructureNodes=65536,MaxStructureContentItems=2048,MaxStructureTextBytes=262144,
        MaxStructureParentTreeEntries=4096,MaxAnnotationNodes=131072,MaxAnnotationAppearanceBytes=OutputLimit,
        MaxDecryptedBytesPerOperation=67108864,MaxLifetimeDecryptedBytes=268435456,MaxPasswordHashRounds=288,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=500000000,MaxLifetimeWork=4000000000,Deadline=TimeSpan.FromSeconds(90)};
    private static PdfSaveOptions Options(string recipe,Credentials credentials,string? control=null)=>new(){
        LeaveOpen=control is "destination-open",MaxOutputBytes=control=="output-cap"?16:OutputLimit,Deadline=TimeSpan.FromSeconds(90),
        CleartextOutput=control=="clear-policy-conflict"?PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin:PdfCleartextOutputPolicy.RefuseEncryptedOrigin,
        Encryption=new(){UserPassword=credentials.User is { } user?user.AsMemory():(ReadOnlyMemory<char>?)null,
            OwnerPassword=credentials.Owner is { } owner?owner.AsMemory():(ReadOnlyMemory<char>?)null,AllowEmptyUserPassword=recipe=="empty-user",
            Permissions=RequestedPermissions(recipe),
            Limits=new(){MaxPasswordCodeUnits=control=="password-cap"?1:4096,MaxPasswordHashRounds=control=="rounds-cap"?1:288,
                MaxEncryptedValues=control=="values-cap"?1:100000,MaxEncryptedStringBytes=control=="string-cap"?16:1048576,
                MaxEncryptedStreamBytes=control=="stream-cap"?16:OutputLimit,MaxEncryptedBytes=control=="encrypted-bytes-cap"?1:16777216,
                MaxRandomBytes=control=="random-cap"?1:1048576,MaxEncryptionAccountedStorageBytes=control=="encryption-storage-cap"?1:16777216,
                MaxEncryptionWork=control=="encryption-work-cap"?1:200000000}},
        Optimization=recipe.StartsWith("optimized-",StringComparison.Ordinal)?new(){DeduplicateResources=true,
            RemoveUnusedResources=recipe=="optimized-combined",Limits=new(){MaxOptimizationObjects=32768,MaxOptimizationEdges=131072,
                MaxOptimizationDepth=64,MaxOptimizationComparedBytes=33554432,MaxOptimizationDecodedBytes=33554432,
                MaxOptimizationEncodedBytes=33554432,MaxOptimizationStreamBytes=OutputLimit,MaxOptimizationWork=100000000,
                MaxOptimizationAccountedStorageBytes=67108864,MaxOptimizationDiagnostics=64}}:null
    };
    private static Task<PdfSaveReport> Save(PdfDocumentBuilder builder,Destination destination,PdfSaveOptions options,bool asynchronous,CancellationToken token)
        =>asynchronous?builder.SaveAsync(destination,options,token):Task.FromResult(builder.Save(destination,options,token));

    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        if(recipe.StartsWith("restricted-",StringComparison.Ordinal)&&recipe!="restricted-new-user"||recipe.StartsWith("permissions-",StringComparison.Ordinal))
            return await RunRestricted(recipe,asynchronous,token).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(600));token=deadline.Token;
        using var credentials=new Credentials(recipe);var first=new Destination(asynchronous);var second=new Destination(asynchronous);
        try
        {
            object setup;PdfSaveReport report1,report2;
            using(var builder=Builder())
            {
                setup=await Populate(builder,recipe,asynchronous,token).ConfigureAwait(false);
                report1=await Save(builder,first,Options(recipe,credentials),asynchronous,token).ConfigureAwait(false);
                report2=await Save(builder,second,Options(recipe,credentials),asynchronous,token).ConfigureAwait(false);
            }
            // Each Save made its own production CSPRNG descriptor. No ciphertext
            // equality test or home-made parser supplies the reopen observations.
            var userFirst=await Reopen(first.Buffer,first.Count,credentials.ReopenUser.AsMemory(),asynchronous,token).ConfigureAwait(false);
            var userSecond=await Reopen(second.Buffer,second.Count,credentials.ReopenUser.AsMemory(),asynchronous,token).ConfigureAwait(false);
            object? ownerFirst=null,ownerSecond=null;
            if(credentials.Owner is { } owner)
            {
                ownerFirst=await Reopen(first.Buffer,first.Count,owner.AsMemory(),asynchronous,token).ConfigureAwait(false);
                ownerSecond=await Reopen(second.Buffer,second.Count,owner.AsMemory(),asynchronous,token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();var description=new{status=Status,recipe,asynchronous,setup,
                first=new{report=report1,first.Count,first.Closed,first.AsyncWrites,first.AsyncDisposed},
                second=new{report=report2,second.Count,second.Closed,second.AsyncWrites,second.AsyncDisposed},
                userFirst,userSecond,ownerFirst,ownerSecond,builderClosedBeforeReopen=true,
                emptyUserDisclosure=recipe=="empty-user"?"Explicit empty User: ciphertext supplies no password confidentiality.":null,
                qualification="Actual modern R6 Save/SaveAsync twice, then actual reader authentication and typed inventories. Generated Owner is private, unavailable and never returned. No passwords, keys, salts or ciphertext comparisons enter reports. No integrity/DRM/conformance or independent cryptographic correctness claim. Source construction, crypto, saves, reopens and checks remain unexecuted."};
            return new([first.Detach(),second.Detach()],[first.Count,second.Count],description);
        }
        finally{try{await Close(first,asynchronous).ConfigureAwait(false);}finally{try{await Close(second,asynchronous).ConfigureAwait(false);}finally{first.Release();second.Release();}}}
    }
}

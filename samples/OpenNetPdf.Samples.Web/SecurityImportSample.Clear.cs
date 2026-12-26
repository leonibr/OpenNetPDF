namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    internal const string ClearStatus="Implemented — verification deferred";
    internal static readonly string[] ClearRecipes=["user-all","owner-declared-restricted","object-stream","font-image",
        "navigation","crypt-aes","crypt-identity","identity-streams","content-array","attachment-aes",
        "attachment-identity","r5-user","blank-after-removal","owner-fill","owner-annotation","owner-assembly"];

    private static PdfOpenOptions ClearOpenOptions()=>new(){LeaveOpen=false,MaxInputBytes=ClearOutputLimit,
        MaxPages=4,MaxIndirectObjects=512,MaxTokenBytes=8192,MaxCollectionEntries=1024,
        MaxDirectNesting=32,MaxReferenceTraversalDepth=32,MaxContentOperatorsPerPage=4096,MaxGraphicsStateDepth=16,
        MaxImageResources=8,MaxImageDimension=64,MaxImagePixels=4096,MaxImageEncodedBytes=65536,MaxImageDecodedBytes=16384,
        MaxAttachments=4,MaxAttachmentEncodedBytes=8192,MaxAttachmentDecodedBytes=8192,
        MaxAttachmentAggregateEncodedBytes=32768,MaxAttachmentAggregateBytes=32768,
        MaxContentBytesPerStream=131072,MaxLifetimeContentBytes=4194304,MaxAccountedStorageBytes=67108864,
        MaxWorkPerOperation=200000000,MaxLifetimeWork=500000000,Deadline=TimeSpan.FromSeconds(30)};

    internal static async Task<object> ClearRun(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(ClearRecipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();
        bool attachment=recipe.StartsWith("attachment-",StringComparison.Ordinal);
        bool authored=attachment||recipe is "blank-after-removal" or "owner-fill" or "owner-annotation";
        if(authored)builder.AddPage(new(200,160));
        if(recipe=="owner-fill")EditForm(builder,token);
        bool owner=recipe.StartsWith("owner-",StringComparison.Ordinal);
        string profile=recipe switch{"object-stream"=>"object-stream","font-image"=>"import-font-image",
            "navigation"=>"import-navigation","crypt-aes"=>"mixed-crypt-aes","crypt-identity"=>"mixed-crypt-identity",
            "identity-streams"=>"mixed-identity-streams","content-array"=>"mixed-content-array",
            "attachment-aes"=>"mixed-eff-aes","attachment-identity"=>"mixed-eff-identity","r5-user"=>"r5-user",_=>"user"};
        var source=await ImportOne(builder,profile,owner?-1036:-4,owner,
            attachment?Transfer.Attachments:recipe=="navigation"?Transfer.Navigation:Transfer.Pages,asynchronous,token);
        if(recipe=="blank-after-removal")builder.RemovePage(1,token);
        if(recipe=="owner-fill")builder.FillForm([new PdfFormCheckBoxUpdate("selection","Yes")],null,token);
        if(recipe=="owner-annotation")builder.AddAnnotation(0,EditAnnotation(),token);
        if(recipe=="owner-assembly")builder.SetPageRotation(0,90,token);
        var retained=builder.GetAuthorizationInfo(token);
        using var first=await SaveClear(builder,asynchronous,token);
        using var second=await SaveClear(builder,asynchronous,token);
        using var reimported=CreateBuilder();
        // The clear reader owns this exact, independently allocated saved input and wipes it at close.
        var input=new SecurityReadSample.Input(first.Bytes,asynchronous);
        PdfDocument? clear=null;Exception? primary=null;PdfSecurityInfo? clearSecurity=null;
        object? reopenedFacts=null;
        try
        {
            clear=asynchronous?await PdfDocument.OpenAsync(input,ClearOpenOptions(),token):PdfDocument.Open(input,ClearOpenOptions(),token);
            clearSecurity=asynchronous?await clear.GetSecurityInfoAsync(token):clear.GetSecurityInfo(token);
            var navigation=asynchronous?await clear.GetNavigationAsync(token):clear.GetNavigation(token);
            var attachments=asynchronous?await clear.GetAttachmentsAsync(token):clear.GetAttachments(token);
            try
            {
                reopenedFacts=new{pages=clear.PageCount,names=navigation.NamedDestinations.Count,
                    bookmarks=navigation.Bookmarks.Count,links=navigation.PageLinks.Sum(p=>p.Links.Count),attachments=attachments.Count};
                var selected=Enumerable.Range(0,clear.PageCount).ToArray();
                var limits=new PdfImportOptions{MaxPagesPerImport=4,MaxCopiedBytes=ClearOutputLimit,MaxClosureObjects=512,
                    MaxReferenceDepth=32,Deadline=TimeSpan.FromSeconds(30)};
                var nav=new PdfNavigationImportOptions{DestinationNamePrefix="clear-"};
                if(asynchronous)await reimported.ImportPagesWithNavigationAsync(clear,selected,nav,limits,token);
                else reimported.ImportPagesWithNavigation(clear,selected,nav,limits,token);
                if(attachments.Count!=0)
                {
                    var names=attachments.Select(a=>a.Name).ToArray();
                    if(asynchronous)await reimported.ImportAttachmentsAsync(clear,names,new(){NamePrefix="clear-"},token);
                    else reimported.ImportAttachments(clear,names,new(){NamePrefix="clear-"},token);
                }
            }
            finally{foreach(var item in attachments)if(item.OriginalFileNameBytes is { } name)Array.Clear(name);}
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(clear,input,asynchronous,primary);}
        using var third=await SaveClear(reimported,asynchronous,token);
        token.ThrowIfCancellationRequested();
        return new{status=ClearStatus,recipe,asynchronous,source,retained,
            first=new{first.Report,first.Destination},second=new{second.Report,second.Destination},
            reopened=new{security=clearSecurity,inventory=reopenedFacts,input.Closed,input.AsyncReads,input.AsyncDisposed},
            reimportedAuthorization=reimported.GetAuthorizationInfo(token),reimportedInventory=EditSnapshot(reimported,token),
            third=new{third.Report,third.Destination},
            qualification="Unencrypted copy — password protection removed. Two independent destinations use explicit consent on each original-builder save. The first output is actually opened without a password, its selected page/navigation/attachment closure is imported, and that reader closes before a third explicitly opted-in save. Clear input truthfully has no former encrypted origin/password role; the new builder need not authenticate that history. Reports omit plaintext payloads and secrets. This is a selected-model ordinary rewrite, not an archival clone or signature/content-integrity/secure-erasure/DRM guarantee. No source, crypto, save, reopen, import or check ran during implementation."};
    }
}

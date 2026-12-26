using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    internal const string Status="Implemented — verification deferred";
    internal static readonly string[] Recipes=["user-pages","owner-pages","object-stream-pages","font-image-pages",
        "navigation-pages","crypt-aes-pages","crypt-identity-pages","identity-stream-pages","content-array-pages",
        "attachment-aes","attachment-identity","attachment-user-no-assembly","mixed-user-owner","mixed-owner-user",
        "user-no-annotate","user-declared-no-fill","user-no-fill-or-annotate","r5-user-pages"];
    internal static readonly string[] Controls=["no-extract-pages","no-assembly-pages","no-extract-navigation",
        "no-assembly-navigation","no-extract-attachments","destination-no-modify-attachments",
        "pending-edit","pending-save","pending-owner-save","pre-cancel-import"];
    private enum Transfer { Pages, Navigation, Attachments }
    private sealed record SourceObservation(PdfSecurityInfo Security,bool SourceClosed,int AsyncReads,bool AsyncDisposed);
    private sealed record Imported(SourceObservation Source,object? Mapping);

    internal static async Task<object> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();
        var sources=new List<Imported>(2);int selectedPages=0;
        if(recipe is "mixed-user-owner" or "mixed-owner-user")
        {
            bool ownerFirst=recipe=="mixed-owner-user";
            sources.Add(await ImportOne(builder,"user",ownerFirst?-1036:-12,ownerFirst,Transfer.Pages,asynchronous,token));selectedPages++;
            sources.Add(await ImportOne(builder,"user",ownerFirst?-12:-1036,!ownerFirst,Transfer.Pages,asynchronous,token));selectedPages++;
        }
        else
        {
            var profile=recipe switch {
                "object-stream-pages"=>"object-stream","font-image-pages"=>"import-font-image","navigation-pages"=>"import-navigation",
                "crypt-aes-pages"=>"mixed-crypt-aes","crypt-identity-pages"=>"mixed-crypt-identity",
                "identity-stream-pages"=>"mixed-identity-streams","content-array-pages"=>"mixed-content-array",
                "attachment-aes" or "attachment-user-no-assembly"=>"mixed-eff-aes",
                "attachment-identity"=>"mixed-eff-identity","r5-user-pages"=>"r5-user",_=>"user"};
            int permissions=recipe switch {"owner-pages" or "attachment-user-no-assembly"=>-1036,
                "user-no-annotate"=>-36,"user-declared-no-fill"=>-260,"user-no-fill-or-annotate"=>-292,_=>-4};
            var transfer=recipe.StartsWith("attachment-",StringComparison.Ordinal)?Transfer.Attachments
                :recipe=="navigation-pages"?Transfer.Navigation:Transfer.Pages;
            sources.Add(await ImportOne(builder,profile,permissions,recipe=="owner-pages",transfer,asynchronous,token));
            if(transfer!=Transfer.Attachments)selectedPages++;
        }
        // All guarded source readers have closed and cleared their owned input arrays.
        var authorization=builder.GetAuthorizationInfo(token);
        var pages=new List<object>(selectedPages);
        for(int page=0;page<selectedPages;page++)
        {
            var content=builder.GetPageContent(page,token);
            pages.Add(new {page,elements=content.Elements.Count,text=content.Elements.Count(e=>e.Kind==PdfContentElementKind.Text),
                images=content.Elements.Count(e=>e.Kind==PdfContentElementKind.Image),paths=content.Elements.Count(e=>e.Kind==PdfContentElementKind.Path),
                annotations=builder.GetAnnotations(page,token).Items.Count});
        }
        var navigation=builder.GetNavigation(token);var attachments=builder.GetAttachments(token);
        long attachmentBytes=0;
        foreach(var item in attachments)
        {
            var bytes=new byte[8192];
            try
            {
                await using var destination=new Output(bytes,asynchronous);
                var report=asynchronous?await builder.CopyAttachmentToAsync(item.Name,destination,token)
                    :builder.CopyAttachmentTo(item.Name,destination,token);
                attachmentBytes=checked(attachmentBytes+report.BytesWritten);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
                if(item.OriginalFileNameBytes is { } name)CryptographicOperations.ZeroMemory(name);
            }
        }
        token.ThrowIfCancellationRequested();
        return new {status=Status,recipe,asynchronous,sources,authorization,pages,
            navigation=new{names=navigation.NamedDestinations.Count,bookmarks=navigation.Bookmarks.Count,links=navigation.PageLinks.Sum(p=>p.Links.Count)},
            attachmentCount=attachments.Count,attachmentBytes,
            formFields=builder.GetForm(token)?.Fields.Count??0,optionalGroups=builder.GetOptionalContent(token).Groups.Count,
            hasStructure=builder.GetStructure(token) is not null,hasPortfolio=builder.GetPortfolio(token) is not null,
            qualification="Actual fixed authenticated sources and supported component imports. Source readers close before builder payload snapshots/attachment writes. Reports omit text, attachment payloads and secrets. Declared and effective permissions differ: -260 leaves effective filling through Annotate; -292 clears both. Owner expands only its own source; a second Owner import cannot raise earlier User rights. Category-safe edits and explicit eligible clear-save journeys are separate. Restricted clear output always refuses. No PDF download. No source, crypto, import, export or check has run during implementation."};
    }

    private static async Task<Imported> ImportOne(PdfDocumentBuilder builder,string profile,int permissions,bool owner,
        Transfer transfer,bool asynchronous,CancellationToken token)
    {
        var opened=await Acquire(profile,permissions,owner,asynchronous,token);
        object? mapping=null;Exception? primary=null;
        try{mapping=await Apply(builder,opened.Document,transfer,asynchronous,token);}
        catch(Exception error){primary=error;throw;}
        finally{await opened.CloseOwned(primary);}
        return new(new(opened.Security,opened.Input.Closed,opened.Input.AsyncReads,opened.Input.AsyncDisposed),mapping);
    }

    private static async Task<object?> Apply(PdfDocumentBuilder builder,PdfDocument source,Transfer transfer,bool asynchronous,CancellationToken token)
    {
        if(transfer==Transfer.Attachments)
            return asynchronous?await builder.ImportAttachmentsAsync(source,["file"],new(){NamePrefix="import-"},token)
                :builder.ImportAttachments(source,["file"],new(){NamePrefix="import-"},token);
        var options=new PdfImportOptions{MaxPagesPerImport=2,MaxCopiedBytes=262144,MaxClosureObjects=256,MaxReferenceDepth=32,Deadline=TimeSpan.FromSeconds(30)};
        if(transfer==Transfer.Navigation)
            return asynchronous?await builder.ImportPagesWithNavigationAsync(source,[0],new(){DestinationNamePrefix="import-"},options,token)
                :builder.ImportPagesWithNavigation(source,[0],new(){DestinationNamePrefix="import-"},options,token);
        if(asynchronous)await builder.ImportPagesAsync(source,[0],options,token);else builder.ImportPages(source,[0],options,token);
        return null;
    }

    private sealed class Opened(PdfDocument document,SecurityReadSample.Input input,PdfSecurityInfo security,bool asynchronous):IAsyncDisposable
    {
        internal PdfDocument Document {get;}=document;
        internal SecurityReadSample.Input Input {get;}=input;
        internal PdfSecurityInfo Security {get;}=security;
        private bool closed;
        internal Task CloseOwned(Exception? primary)
        {
            if(closed)return Task.CompletedTask;
            closed=true;return Close(Document,Input,asynchronous,primary);
        }
        public ValueTask DisposeAsync()=>new(CloseOwned(null));
    }
    private static async Task<Opened> Acquire(string profile,int permissions,bool owner,bool asynchronous,CancellationToken token)
    {
        // Acquisition/authentication deliberately precede each narrow expected-operation catch.
        var bytes=SecurityReadSample.ImportSource(profile,permissions,token);
        SecurityReadSample.Input? input=null;PdfDocument? document=null;
        try
        {
            input=new SecurityReadSample.Input(bytes,asynchronous);
            var options=OpenOptions(profile,owner);
            document=asynchronous?await PdfDocument.OpenAsync(input,options,token):PdfDocument.Open(input,options,token);
            var security=asynchronous?await document.GetSecurityInfoAsync(token):document.GetSecurityInfo(token);
            return new(document,input,security,asynchronous);
        }
        catch(Exception primary)
        {
            if(input is not null)await Close(document,input,asynchronous,primary);
            else CryptographicOperations.ZeroMemory(bytes);
            throw;
        }
    }

    private static async Task Close(PdfDocument? document,SecurityReadSample.Input input,bool asynchronous,Exception? primary)
    {
        try
        {
            if(document is not null)try{await ContentInventorySample.Close(document,asynchronous);}
                catch(Exception error){if(primary is null){primary=error;throw;}primary.Data["PdfLibrary.CleanupFailed"]=true;}
        }
        finally
        {
            try{if(asynchronous)await input.DisposeAsync();else input.Dispose();}
            catch(Exception) when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
        }
    }
}

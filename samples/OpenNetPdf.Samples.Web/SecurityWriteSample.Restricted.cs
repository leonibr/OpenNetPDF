namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    internal const string RestrictedStatus="Implemented — verification deferred";

    private static PdfSecurityPermissions? RequestedPermissions(string recipe)=>recipe switch{
        "restricted-new-user"=>new(false,true,true,true,true,true,true,false),
        "restricted-subset"=>new(false,false,true,true,true,true,true,false),
        "restricted-widen"=>new(true,true,true,true,true,true,true,true),
        "restricted-normalized-widen"=>new(true,false,true,true,false,true,true,true),
        "permissions-print"=>new(false,true,true,true,true,true,true,true),
        "permissions-modify"=>new(true,false,true,true,true,true,true,true),
        "permissions-extract"=>new(true,true,false,true,true,true,true,true),
        "permissions-annotate"=>new(true,true,true,false,true,true,true,true),
        "permissions-fill"=>new(true,true,true,true,false,true,true,true),
        "permissions-accessibility"=>new(true,true,true,true,true,false,true,true),
        "permissions-assemble"=>new(true,true,true,true,true,true,false,true),
        "permissions-quality"=>new(true,true,true,true,true,true,true,false),_=>null};

    private static async Task<Result> RunRestricted(string recipe,bool asynchronous,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(600));token=deadline.Token;
        using var credentials=new Credentials(recipe);var first=new Destination(asynchronous);var second=new Destination(asynchronous);
        try
        {
            var sources=new List<object>();object before,after;PdfSaveReport report1,report2;
            using(var builder=Builder())
            {
                if(recipe=="restricted-all-families")
                {await Authored(builder,asynchronous,token).ConfigureAwait(false);await Color(builder,asynchronous,token).ConfigureAwait(false);await Attachments(builder,asynchronous,token).ConfigureAwait(false);}
                else builder.AddPage(new(200,160));
                int annotation=-1;
                if(recipe=="restricted-replace")annotation=builder.AddAnnotation(0,new PdfTextAnnotationDefinition(new(20,100,44,124)){Contents="Original owned note",Popup=new(new(50,40,170,120))},token);
                if(recipe=="restricted-fill")builder.SetForm(new([new PdfCheckBoxFieldDefinition("selection",
                    [new(new(0,new(20,20,40,40)),"Yes")]){Value="Off",DefaultValue="Off"}]),token);

                if(recipe is "restricted-mixed-user-owner" or "restricted-mixed-owner-user")
                {
                    bool ownerFirst=recipe=="restricted-mixed-owner-user";
                    sources.Add(await Origin(builder,ownerFirst?-1036:-12,ownerFirst,asynchronous,token).ConfigureAwait(false));
                    sources.Add(await Origin(builder,ownerFirst?-12:-1036,!ownerFirst,asynchronous,token).ConfigureAwait(false));
                }
                else
                {
                    int permissions=recipe=="restricted-normalized-fill"?-260:recipe=="restricted-normalized-assembly"?-1028:
                        recipe.StartsWith("permissions-",StringComparison.Ordinal)?-4:-12;
                    sources.Add(await Origin(builder,permissions,false,asynchronous,token).ConfigureAwait(false));
                }
                before=RestrictedFacts(builder,token);
                switch(recipe)
                {
                    case "restricted-assembly":builder.AddPage(new(200,160));builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,10,190,150),token);break;
                    case "restricted-annotation":builder.AddAnnotation(0,new PdfSquareAnnotationDefinition(new(20,30,70,80)){Contents="Allowed category note",Color=new([.8,.2,.1]),Border=new(2)},token);break;
                    case "restricted-fill":builder.FillForm([new PdfFormCheckBoxUpdate("selection","Yes")],null,token);break;
                    case "restricted-replace":builder.ReplaceAnnotation(0,annotation,new PdfTextAnnotationDefinition(new(25,95,49,119)){Contents="Replacement owned note",Popup=new(new(55,35,175,115))},token);break;
                    case "restricted-last-import":builder.RemovePage(1,token);break;
                }
                after=RestrictedFacts(builder,token);
                report1=await Save(builder,first,Options(recipe,credentials),asynchronous,token).ConfigureAwait(false);
                report2=await Save(builder,second,Options(recipe,credentials),asynchronous,token).ConfigureAwait(false);
            }
            var reopen1=await ReopenRestricted(first.Buffer,first.Count,credentials.ReopenUser.AsMemory(),asynchronous,token).ConfigureAwait(false);
            var reopen2=await ReopenRestricted(second.Buffer,second.Count,credentials.ReopenUser.AsMemory(),asynchronous,token).ConfigureAwait(false);
            object? allFamilies=recipe=="restricted-all-families"?await Reopen(first.Buffer,first.Count,credentials.ReopenUser.AsMemory(),asynchronous,token).ConfigureAwait(false):null;
            var description=new{status=RestrictedStatus,recipe,asynchronous,sources,before,after,
                first=new{report=report1,first.Count,first.Closed,first.AsyncWrites,first.AsyncDisposed},
                second=new{report=report2,second.Count,second.Closed,second.AsyncWrites,second.AsyncDisposed},reopen1,reopen2,allFamilies,
                builderClosedBeforeReopen=true,owner="Privately generated and unavailable; no Owner reopen is attempted.",
                qualification="Actual default declared rights, normalized subset requests, category edits and sticky origin facts. Each new User reopen attempts real page reimport where permitted and records exact permission refusal otherwise. No source/crypto/save/reopen/check execution or passing equivalence claim."};
            return new([first.Detach(),second.Detach()],[first.Count,second.Count],description);
        }
        finally{try{await Close(first,asynchronous).ConfigureAwait(false);}finally{try{await Close(second,asynchronous).ConfigureAwait(false);}finally{first.Release();second.Release();}}}
    }

    private static Task<object> Origin(PdfDocumentBuilder builder,int permissions,bool owner,bool asynchronous,CancellationToken token)
        =>Import(builder,SecurityReadSample.ImportSource("user",permissions,token),asynchronous,token,(owner?"sample-owner":"sample-user").AsMemory());

    private static object RestrictedFacts(PdfDocumentBuilder builder,CancellationToken token)=>new{
        authorization=builder.GetAuthorizationInfo(token),formFields=builder.GetForm(token)?.Fields.Count??0,
        firstPageAnnotations=builder.GetAnnotations(0,token).Items.Select(x=>new{x.Index,kind=x.GetType().Name,x.Appearance}).ToArray()};

    private static async Task<object> ReopenRestricted(byte[] bytes,int length,ReadOnlyMemory<char> password,bool asynchronous,CancellationToken token)
    {
        var input=new Input(bytes,length,asynchronous,false);PdfDocument? document=null;Exception? primary=null;
        using var retained=Builder();object? refusal=null;
        try
        {
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(password),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(password),token);
            var security=asynchronous?await document.GetSecurityInfoAsync(token).ConfigureAwait(false):document.GetSecurityInfo(token);
            int count=document.PageCount;var selection=Enumerable.Range(0,count).ToArray();
            string? denied=!security.EffectivePermissions.Extract?"Extract":!security.EffectivePermissions.Assemble&&!security.EffectivePermissions.Modify?"AssembleOrModify":null;
            try
            {
                var options=new PdfImportOptions{MaxPagesPerImport=12,MaxCopiedBytes=OutputLimit,MaxClosureObjects=16384,MaxReferenceDepth=64,Deadline=TimeSpan.FromSeconds(90)};
                if(asynchronous)await retained.ImportPagesAsync(document,selection,options,token).ConfigureAwait(false);else retained.ImportPages(document,selection,options,token);
            }
            catch(PdfException error)when(denied is not null&&error.Code=="PermissionDenied"&&error.FeatureId=="PDF-050"
                &&error.Operation==(asynchronous?"ImportPagesAsync":"ImportPages")&&(error.Data["PdfLibrary.Permission"] as string)==denied)
            {refusal=new{error.Code,error.Operation,error.FeatureId,permission=denied};}
            if(denied is not null&&refusal is null)throw new InvalidOperationException("The fixed source import restriction was not observed.");
            await Close(document,input,asynchronous,null).ConfigureAwait(false);document=null;
            return new{security,pageCount=count,reimported=denied is null,reimportRefusal=refusal,
                retainedAuthorization=retained.GetAuthorizationInfo(token),input.Closed,input.AsyncReads,input.AsyncDisposed,
                observation="Security facts and real import admission; no forbidden content/asset extraction is requested."};
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
    }
}

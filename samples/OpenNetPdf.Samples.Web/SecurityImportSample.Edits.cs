namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    internal const string EditStatus="Implemented — verification deferred";
    internal static readonly string[] EditRecipes=["assembly-add","assembly-rotate","assembly-crop",
        "assembly-remove-import","annotation-user","fill-user","general-user","general-owner",
        "old-page-owner","old-recorder-owner","mixed-user-owner-assembly","mixed-owner-user-assembly"];
    internal static readonly string[] EditControls=["no-modify","old-page","old-recorder","no-annotate",
        "no-fill","no-assembly","mixed-no-modify","remove-annotation","remove-widget","flatten"];

    private static void EditForm(PdfDocumentBuilder builder,CancellationToken token)
        =>builder.SetForm(new([new PdfCheckBoxFieldDefinition("selection",
            [new(new(0,new(20,20,40,40)),"Yes")]){Value="Off",DefaultValue="Off"}]),token);
    private static PdfSquareAnnotationDefinition EditAnnotation()=>new(new(20,20,60,60)){
        Name="fixed-permission-swatch",Color=new([.8,.2,.1]),Border=new(2)};
    private static object EditSnapshot(PdfDocumentBuilder builder,CancellationToken token)
    {
        // This sample's builder has MaxPages=4. Probe that entire finite range;
        // do not infer page geometry or a page count from the requested mutation.
        var pages=new List<object>(4);
        for(int pageIndex=0;pageIndex<4;pageIndex++)
        {
            PdfPageContentSnapshot content;
            try{content=builder.GetPageContent(pageIndex,token);}
            catch(ArgumentOutOfRangeException error) when(error.ParamName=="pageIndex"){continue;}
            pages.Add(new{pageIndex,elements=content.Elements.Count,
                annotations=builder.GetAnnotations(pageIndex,token).Items.Count});
        }
        return new{authorization=builder.GetAuthorizationInfo(token),observedPages=pages,
            observedPageCount=pages.Count,inspectedPageIndexLimit=4,
            form=FormInventorySample.Project(builder.GetForm(token))};
    }
    private static void Paint(PdfPageBuilder page,CancellationToken token){
        page.MoveTo(10,10,token);page.LineTo(80,10,token);page.LineTo(40,80,token);
        page.ClosePath(token);page.Fill(PdfFillRule.Nonzero,token);
    }

    internal static async Task<object> EditRun(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(EditRecipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();var oldPage=builder.AddPage(new(200,160));
        if(recipe=="fill-user")EditForm(builder,token);
        var recorder=recipe=="old-recorder-owner"?builder.BeginTransparencyGroup(new(),token):null;
        var sources=new List<Imported>(2);
        bool mixed=recipe.StartsWith("mixed-",StringComparison.Ordinal);
        if(mixed){
            bool ownerFirst=recipe=="mixed-owner-user-assembly";
            sources.Add(await ImportOne(builder,"user",ownerFirst?-1036:-12,ownerFirst,Transfer.Pages,asynchronous,token));
            sources.Add(await ImportOne(builder,"user",ownerFirst?-12:-1036,!ownerFirst,Transfer.Pages,asynchronous,token));
        }
        else{
            bool owner=recipe.EndsWith("owner",StringComparison.Ordinal);
            sources.Add(await ImportOne(builder,"user",owner?-1036:recipe=="general-user"?-4:-12,owner,Transfer.Pages,asynchronous,token));
        }
        var before=EditSnapshot(builder,token);
        switch(recipe){
            case "assembly-add":case "mixed-user-owner-assembly":case "mixed-owner-user-assembly":builder.AddPage(new(200,160));break;
            case "assembly-rotate":builder.SetPageRotation(0,90,token);break;
            case "assembly-crop":builder.SetPageCropBox(0,new(10,20,190,140),token);break;
            case "assembly-remove-import":builder.RemovePage(1,token);break;
            case "annotation-user":builder.AddAnnotation(0,EditAnnotation(),token);break;
            case "fill-user":builder.FillForm([new PdfFormCheckBoxUpdate("selection","Yes")],null,token);break;
            case "old-recorder-owner":recorder!.MoveTo(10,10,token);recorder.LineTo(40,40,token);recorder.EndPath(token);recorder.Complete(token);break;
            default:Paint(oldPage,token);break;
        }
        token.ThrowIfCancellationRequested();
        return new{status=EditStatus,recipe,asynchronous,sources,before,after=EditSnapshot(builder,token),
            operationReturned=true,requestedRotationDegrees=recipe=="assembly-rotate"?(int?)90:null,
            requestedCropBox=recipe=="assembly-crop"?new PdfPageBox(10,20,190,140):null,
            qualification="Actual edits after authenticated source closure. Page counts and content/annotation inventories are observed through the public APIs over the complete four-page sample bound. Rotation/crop values are requests: the builder exposes no public geometry getter, and operation return is not independent geometry verification. Restricted User inputs retain assembly, annotation or fill rights as selected; Owner expansion applies only to its source. Previously obtained page/recorder handles use the current aggregate. Removing the imported page does not refund authorization. No clear PDF is serialized; no source, edit or verification has run during implementation."};
    }

    internal static async Task<object> EditControl(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(EditControls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();var oldPage=builder.AddPage(new(200,160));
        if(control is "no-fill" or "remove-widget" or "flatten")EditForm(builder,token);
        if(control=="remove-annotation")builder.AddAnnotation(0,EditAnnotation(),token);
        var recorder=control=="old-recorder"?builder.BeginTransparencyGroup(new(),token):null;
        int permissions=control switch{"no-annotate" or "remove-annotation"=>-44,"no-fill"=>-300,"no-assembly"=>-1036,_=>-12};
        var sources=new List<Imported>(2){await ImportOne(builder,control=="no-assembly"?"mixed-eff-aes":"user",
            permissions,false,control=="no-assembly"?Transfer.Attachments:Transfer.Pages,asynchronous,token)};
        if(control=="mixed-no-modify")sources.Add(await ImportOne(builder,"user",-1036,true,Transfer.Pages,asynchronous,token));
        var before=EditSnapshot(builder,token);object? diagnostic=null;
        string permission=control switch{"no-assembly"=>"AssembleOrModify","no-annotate" or "remove-annotation"=>"AnnotateOrModify","no-fill"=>"FillFormsOrModify",_=>"Modify"};
        string operation=control switch{"old-page" or "old-recorder"=>"MoveTo","no-annotate"=>"AddAnnotation",
            "no-fill"=>"FillForm","no-assembly"=>"AddPage","remove-annotation" or "remove-widget"=>"RemovePage","flatten"=>"FlattenForm",_=>"SetDocumentInfo"};
        try{
            switch(control){
                case "old-page":oldPage.MoveTo(10,10,token);break;
                case "old-recorder":recorder!.MoveTo(10,10,token);break;
                case "no-annotate":builder.AddAnnotation(0,EditAnnotation(),token);break;
                case "no-fill":builder.FillForm([new PdfFormCheckBoxUpdate("selection","Yes")],null,token);break;
                case "no-assembly":builder.AddPage(new(200,160));break;
                case "remove-annotation":case "remove-widget":builder.RemovePage(0,token);break;
                case "flatten":builder.FlattenForm(cancellationToken:token);break;
                default:builder.SetDocumentInfo(new(){Title="Fixed permission edit"},token);break;
            }
        }
        catch(PdfException error) when(error.Code=="PermissionDenied"&&error.FeatureId=="PDF-050"&&error.Operation==operation
            &&error.Data["PdfLibrary.Permission"] is string actual&&actual==permission)
        {diagnostic=new{error.Code,error.FeatureId,error.Operation,permission};}
        if(diagnostic is null)throw new InvalidOperationException("The fixed edit permission refusal did not occur.");
        token.ThrowIfCancellationRequested();
        return new{status=EditStatus,control,asynchronous,sources,diagnostic,before,after=EditSnapshot(builder,token),
            qualification="Authored setup and authenticated imports precede the narrow edit catch. Permission words clear Modify as well as the named category so its OR-Modify rule cannot authorize the edit. Before/after are actual observations, not preclaimed atomicity evidence. Source/edit/check execution remains deferred."};
    }
}

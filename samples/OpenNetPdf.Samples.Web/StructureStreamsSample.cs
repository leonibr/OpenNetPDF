namespace OpenNetPdf.Samples.Web;

internal static partial class StructureStreamsSample
{
    internal static readonly string[] Recipes = ["authored-form", "nested-form", "page-wrapper", "native-form", "sparse-domains", "source-close", "repeated-import", "page-lifecycle", "revision-preserve", "generated-pattern-page-mcid-relocation"];
    internal static readonly string[] Controls = ["unplaced", "second-do", "wrong-page", "overlap", "unbalanced", "remove-page", "native-second-do", "inverse-owner", "missing-inverse", "orphan-inverse", "stream-owner-mismatch", "missing-inverse-array", "unobserved-mcr", "unassociated-mcid"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages=8, MaxIndirectObjects=4096, MaxStructureElements=128, MaxStructureNodes=16384,
        MaxStructureDepth=24, MaxStructureContentItems=256, MaxStructureTextBytes=65536,
        MaxStructureParentTreeEntries=512, MaxContentCommandsPerPage=16384, MaxContentBytesPerStream=1048576,
        MaxAccountedStorageBytes=67108864, MaxWorkPerOperation=100000000, MaxLifetimeWork=1000000000,
        Deadline=TimeSpan.FromSeconds(60)
    });
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen=true, MaxInputBytes=ContentInventorySample.OutputLimit, MaxPages=8, MaxIndirectObjects=4096,
        MaxStructureElements=128, MaxStructureNodes=16384, MaxStructureDepth=24, MaxStructureContentItems=256,
        MaxStructureTextBytes=65536, MaxStructureParentTreeEntries=512, MaxCollectionEntries=8192,
        MaxTokenBytes=16384, MaxDirectNesting=32, MaxReferenceTraversalDepth=64,
        MaxContentOperatorsPerPage=16384, MaxContentBytesPerStream=1048576,
        MaxAccountedStorageBytes=67108864, MaxWorkPerOperation=100000000, MaxLifetimeWork=1000000000,
        Deadline=TimeSpan.FromSeconds(60)
    };
    private static Task<PdfDocument> Open(Stream input,bool asynchronous,CancellationToken token) => asynchronous
        ? PdfDocument.OpenAsync(input,OpenOptions(),token) : Task.FromResult(PdfDocument.Open(input,OpenOptions(),token));
    private static async Task<object?> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=await Open(input,asynchronous,token).ConfigureAwait(false);
        try {return StructureFoundationSample.Project(asynchronous?await source.GetStructureAsync(token).ConfigureAwait(false):source.GetStructure(token));}
        finally {await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }
    private static Task Import(PdfDocumentBuilder builder,PdfDocument source,int[] pages,bool asynchronous,CancellationToken token)
    {
        var options=new PdfImportOptions {MaxPagesPerImport=8,MaxCopiedBytes=4194304,MaxClosureObjects=4096,MaxReferenceDepth=64,Deadline=TimeSpan.FromSeconds(60)};
        if(asynchronous)return builder.ImportPagesAsync(source,pages,options,token);
        builder.ImportPages(source,pages,options,token);return Task.CompletedTask;
    }
    private static (PdfPageBuilder Page,PdfTransparencyGroup Group,PdfStructureElement Element) Author(PdfDocumentBuilder builder,bool nested,bool wrapper,CancellationToken token,bool place=true)
    {
        var page=builder.AddPage(PdfPageSize.Letter);
        var root=builder.AddStructureElement(new("Document"){Language="en-GB",Title="Caller supplied stream structure"},null,token);
        var element=builder.AddStructureElement(new("Figure"){AlternateDescription="A fixed blue triangular marker"},root,token);
        var recording=builder.BeginTransparencyGroup(new(){Bounds=new(0,0,100,100)},token);
        if(!wrapper)recording.BeginStructure(element,0,token);
        recording.SetFillRgb(.1m,.35m,.8m,token);recording.MoveTo(10,10,token);recording.LineTo(90,10,token);
        recording.LineTo(50,90,token);recording.ClosePath(token);recording.Fill(PdfFillRule.Nonzero,token);
        if(!wrapper)recording.EndStructure(token);
        var group=recording.Complete(token);
        if(nested){var outer=builder.BeginTransparencyGroup(new(){Bounds=new(0,0,120,120)},token);outer.DrawTransparencyGroup(group,1,0,0,1,10,10,token);group=outer.Complete(token);}
        if(place)
        {
            if(wrapper)page.BeginStructure(element,token);
            page.DrawTransparencyGroup(group,1,0,0,1,50,500,token);
            if(wrapper){page.EndStructure(token);page.BeginStructure(element,token);page.DrawTransparencyGroup(group,1,0,0,1,200,500,token);page.EndStructure(token);}
        }
        return(page,group,element);
    }
    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        if(recipe=="generated-pattern-page-mcid-relocation")
            return await RunGeneratedPatternPageMcidRelocation(asynchronous,token).ConfigureAwait(false);
        using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();object? original=null,before,after;
        using(var builder=Builder())
        {
            if(recipe is "native-form" or "sparse-domains" or "source-close" or "repeated-import" or "page-lifecycle" or "revision-preserve")
            {
                using var input=ContentInventorySample.Slab();
                if(recipe=="source-close")using(var author=Builder()){Author(author,true,false,token);await ContentInventorySample.Save(author,input,asynchronous,token).ConfigureAwait(false);}
                else {var bytes=NativeInput(recipe=="sparse-domains"?"two-domains":"valid");if(asynchronous)await input.WriteAsync(bytes,token).ConfigureAwait(false);else input.Write(bytes);}
                input.Position=0;var source=await Open(input,asynchronous,token).ConfigureAwait(false);
                try
                {
                    original=StructureFoundationSample.Project(asynchronous?await source.GetStructureAsync(token).ConfigureAwait(false):source.GetStructure(token));
                    await Import(builder,source,recipe=="repeated-import"?[0,0]:[0],asynchronous,token).ConfigureAwait(false);
                }
                finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
                input.Dispose();
            }
            else Author(builder,recipe=="nested-form",recipe=="page-wrapper",token);
            before=StructureFoundationSample.Project(builder.GetStructure(token));
            if(recipe=="page-lifecycle")
            {
                builder.AddPage(PdfPageSize.Letter);builder.ReorderPages([1,0],token);builder.RemovePage(0,token);
                builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,770),token);
                builder.ResizePage(0,new(620,800),PdfPageResizeMode.BoxOnly,token);
                builder.ResizePage(0,new(640,820),PdfPageResizeMode.ScaleContent,token);
            }
            after=StructureFoundationSample.Project(builder.GetStructure(token));
            await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);var repeatedReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        object? revisionReport=null,revisionStructure=null;byte[] resultPdf=output.ToArray();
        if(recipe=="revision-preserve")
        {
            using var revised=ContentInventorySample.Slab();output.Position=0;
            var changes=new PdfRevisionChanges {PageRotations=[new(0,90)]};
            var options=new PdfRevisionSaveOptions {LeaveOpen=true,MaxOutputBytes=ContentInventorySample.OutputLimit,MaxChangedObjects=64,MaxRevisions=4,
                MaxAccountedStorageBytes=67108864,MaxWorkPerOperation=100000000,Deadline=TimeSpan.FromSeconds(60)};
            revisionReport=asynchronous?await PdfRevisionWriter.SaveAsync(output,revised,changes,OpenOptions(),options,token).ConfigureAwait(false)
                :PdfRevisionWriter.Save(output,revised,changes,OpenOptions(),options,token);
            revisionStructure=await Reopen(revised,asynchronous,token).ConfigureAwait(false);resultPdf=revised.ToArray();
        }
        return new(resultPdf,new{status="Implemented — verification deferred",recipe,asynchronous,original,before,after,reopened,repeatedReopened,revisionReport,revisionStructure,
            qualification="Detached observations after source and builder closure, without assertions or output checks. Internal Form structure requires one actual Do, including nested calls; repeated page wrappers use internally unstructured Forms. AP-owner stream semantics are a separate pending section. No accessibility or PDF/UA claim."});
    }
}

namespace OpenNetPdf.Samples.Web;

internal static class FormButtonFillSample
{
    internal static readonly string[] Recipes=["checkbox","checkbox-null","checkbox-off","radio","ordinalexports","unison","notoggle","native-reuse"];
    internal static readonly string[] Controls=["unknown-state","export-as-state","ordinal-range","notoggle-clear"];

    private static PdfFormDefinition Definition(string recipe)
    {
        bool check=recipe.StartsWith("checkbox",StringComparison.Ordinal)||recipe is "unknown-state" or "export-as-state";
        bool ordinal=recipe is "ordinalexports" or "export-as-state";
        bool unison=recipe=="unison",noToggle=recipe is "notoggle" or "notoggle-clear";
        var widgets=new PdfFormButtonWidgetDefinition[]
        {
            new(new(0,new(40,650,70,680)),ordinal?"0":"Yes",ordinal?"First export":null),
            new(new(1,new(40,650,70,680)),ordinal?"1":check||unison?"Yes":"Other",ordinal?"Second export":null)
        };
        return new([check?new PdfCheckBoxFieldDefinition("selection",widgets){Value=ordinal?"0":"Yes",DefaultValue="Off"}
            :new PdfRadioFieldDefinition("selection",widgets)
            {
                Value=noToggle||unison?"Yes":"Off",DefaultValue=noToggle||unison?"Yes":"Off",
                Flags=(noToggle?PdfFormFieldFlags.NoToggleToOff:0)|(unison?PdfFormFieldFlags.RadiosInUnison:0)
            }]);
    }

    private static async Task Acquire(PdfDocumentBuilder destination,string recipe,bool asynchronous,CancellationToken token)
    {
        using var bytes=ContentInventorySample.Slab();
        using(var sourceBuilder=FormAuthoringSample.Builder())
        {
            sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.SetForm(Definition(recipe),token);
            if(recipe=="native-reuse")sourceBuilder.FillForm([new PdfFormRadioUpdate("selection",0)],null,token);
            await ContentInventorySample.Save(sourceBuilder,bytes,asynchronous,token).ConfigureAwait(false);
        }
        bytes.Position=0;
        var source=asynchronous?await PdfDocument.OpenAsync(bytes,ContentInventorySample.OpenOptions(),token).ConfigureAwait(false)
            :PdfDocument.Open(bytes,ContentInventorySample.OpenOptions(),token);
        try
        {
            var options=new PdfImportOptions{MaxPagesPerImport=2,MaxCopiedBytes=262144,MaxClosureObjects=256,MaxReferenceDepth=32,Deadline=TimeSpan.FromSeconds(30)};
            if(asynchronous)await destination.ImportPagesAsync(source,[0,1],options,token).ConfigureAwait(false);
            else destination.ImportPages(source,[0,1],options,token);
        }
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }

    internal static async Task<FormFillSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var output=ContentInventorySample.Slab();using var repeated=ContentInventorySample.Slab();
        PdfForm? before,after;
        using(var builder=FormAuthoringSample.Builder())
        {
            await Acquire(builder,recipe,asynchronous,token).ConfigureAwait(false);before=builder.GetForm(token);
            PdfFormFieldUpdate update=recipe switch
            {
                "checkbox"=>new PdfFormCheckBoxUpdate("selection","Yes"),
                "checkbox-null"=>new PdfFormCheckBoxUpdate("selection",null),
                "checkbox-off"=>new PdfFormCheckBoxUpdate("selection","Off"),
                _=>new PdfFormRadioUpdate("selection",1)
            };
            builder.FillForm([update],null,token);after=builder.GetForm(token);
            await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder,repeated,asynchronous,token).ConfigureAwait(false);
        }
        output.Position=0;
        var reader=asynchronous?await PdfDocument.OpenAsync(output,ContentInventorySample.OpenOptions(),token).ConfigureAwait(false)
            :PdfDocument.Open(output,ContentInventorySample.OpenOptions(),token);
        PdfForm? roundtrip;
        try{roundtrip=asynchronous?await reader.GetFormAsync(token).ConfigureAwait(false):reader.GetForm(token);}
        finally{await ContentInventorySample.Close(reader,asynchronous).ConfigureAwait(false);}
        return new(output.ToArray(),new{recipe,asynchronous,status="Implemented — verification deferred",
            before=FormInventorySample.Project(before),after=FormInventorySample.Project(after),roundtrip=FormInventorySample.Project(roundtrip),repeatedSaveBytes=repeated.Length,
            note="Original two-page structural forms are saved, acquired and imported; the source closes before filling. Checkbox null differs from Off; radio selection uses widget ordinal, never export text. Vector marks use no font glyph. Snapshots and save lengths are observations, not executed assertions."});
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var builder=FormAuthoringSample.Builder();
        await Acquire(builder,control,asynchronous,token).ConfigureAwait(false);var before=builder.GetForm(token);
        PdfFormFieldUpdate update=control switch
        {
            "unknown-state"=>new PdfFormCheckBoxUpdate("selection","Missing"),
            "export-as-state"=>new PdfFormCheckBoxUpdate("selection","First export"),
            "ordinal-range"=>new PdfFormRadioUpdate("selection",2),
            "notoggle-clear"=>new PdfFormRadioUpdate("selection",null),
            _=>throw new ArgumentOutOfRangeException(nameof(control))
        };
        object? diagnostic=null;
        try{builder.FillForm([update],null,token);}
        catch(ArgumentException error)when(error.GetType()==typeof(ArgumentException)&&error.ParamName=="updates")
        {diagnostic=new{exception=error.GetType().Name,error.ParamName};}
        if(diagnostic is null)throw new InvalidOperationException("The button refusal unexpectedly succeeded.");
        return new{control,asynchronous,refused=true,diagnostic,before=FormInventorySample.Project(before),after=FormInventorySample.Project(builder.GetForm(token)),
            note="Valid setup and source-close import precede the narrow argument catch. Before/after snapshots are observations; no atomicity check was executed."};
    }
}

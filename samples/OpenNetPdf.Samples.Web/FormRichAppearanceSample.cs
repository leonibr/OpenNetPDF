namespace OpenNetPdf.Samples.Web;

internal static class FormRichAppearanceSample
{
    internal static readonly string[] Recipes=["rich-bold","rich-italic","rich-decoration","rich-baseline","push-captions","unsigned-visible","unsigned-zero","unsigned-widgetless","native-rich-redesign"];
    internal static readonly string[] Controls=["inconsistent-projection","missing-bold-italic","family-mismatch","rich-auto-size","native-rich-preserve"];
    private static PdfDocumentBuilder Builder()=>PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages=2,MaxFonts=4,MaxIndirectObjects=1024,MaxFormFields=16,MaxFormWidgets=16,MaxFormDepth=24,MaxFormOptions=256,
        MaxFormTextBytes=262144,MaxFormAppearanceBytes=262144,MaxFormNodes=16384,MaxContentBytesPerStream=1048576,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)
    });
    private static async Task<PdfFont> Face(PdfDocumentBuilder builder,string asset,bool asynchronous,CancellationToken token)
    {
        using var input=typeof(FormRichAppearanceSample).Assembly.GetManifestResourceStream(asset)??throw new InvalidOperationException("The fixed licensed face is missing.");
        var options=new PdfFontOptions{LeaveOpen=true,EmbeddingMode=PdfFontEmbeddingMode.Full,MaxInputBytes=4194304,MaxTables=64,MaxGlyphs=32768};
        return asynchronous?await builder.EmbedOpenTypeFontAsync(input,options,token).ConfigureAwait(false):builder.EmbedOpenTypeFont(input,options,token);
    }
    private static PdfFormRichText Rich(string recipe)
    {
        string content=recipe switch
        {
            "rich-bold"=>"<p>Normal <b>bold</b></p>",
            "rich-italic"=>"<p>Normal <i>slanted</i></p>",
            "rich-decoration"=>"<p style=\"text-align:center\"><span style=\"color:#205080;text-decoration:underline\">Underlined</span> <span style=\"text-decoration:line-through\">struck</span></p>",
            "rich-baseline"=>"<p>Base<span style=\"vertical-align:4pt;font-size:8pt\">up</span><span style=\"vertical-align:-3pt;font-size:8pt\">down</span></p><p>Next line</p>",
            "missing-bold-italic"=>"<p><b><i>Both faces required</i></b></p>",
            _=>"<p>Rich replacement</p>"
        };
        return new("<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\">"+content+"</body>","font:normal normal 12pt Demo;color:#102030");
    }
    private static string Projection(string recipe)=>recipe switch
    {
        "rich-bold"=>"Normal bold","rich-italic"=>"Normal slanted","rich-decoration"=>"Underlined struck",
        "rich-baseline"=>"Baseupdown\nNext line","missing-bold-italic"=>"Both faces required",_=>"Rich replacement"
    };
    private static PdfFormDefinition Definition(string recipe,PdfFont? font)
    {
        if(recipe=="push-captions")return new([new PdfPushButtonFieldDefinition("target")
        {Widgets=[new(0,new(30,640,330,700)){Caption="Normal",RolloverCaption="Rollover",DownCaption="Pressed"},new(1,new(30,640,330,700)){Caption="Normal"}]}]);
        if(recipe.StartsWith("unsigned",StringComparison.Ordinal))return new([new PdfUnsignedSignatureFieldDefinition("target")
        {
            Widgets=recipe=="unsigned-widgetless"?[]:recipe=="unsigned-zero"?[new(0,new(30,640,30,640)){Flags=PdfFormWidgetFlags.Hidden}]
                :[new(0,new(30,640,330,700)),new(1,new(30,640,330,700))]
        }]);
        ArgumentNullException.ThrowIfNull(font);
        return new([new PdfTextFieldDefinition("target",new(font,12)){Value=Projection(recipe),DefaultValue="Independent reset",RichText=Rich(recipe),
            Flags=PdfFormFieldFlags.Multiline,Widgets=[new(0,new(30,610,500,730)),new(1,new(30,610,500,730))]}]);
    }
    private static async Task ImportOriginal(PdfDocumentBuilder destination,bool asynchronous,CancellationToken token)
    {
        using var bytes=ContentInventorySample.Slab();
        using(var sourceBuilder=Builder())
        {
            var font=await FormFillSample.Font(sourceBuilder,asynchronous,token).ConfigureAwait(false);
            sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.SetForm(Definition("native-rich-redesign",font),token);
            await ContentInventorySample.Save(sourceBuilder,bytes,asynchronous,token).ConfigureAwait(false);
        }
        bytes.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(bytes,FormAppearanceSampleOptions.Open(),token).ConfigureAwait(false):PdfDocument.Open(bytes,FormAppearanceSampleOptions.Open(),token);
        try
        {
            var options=new PdfImportOptions{MaxPagesPerImport=2,MaxCopiedBytes=4194304,MaxClosureObjects=512,MaxReferenceDepth=32,Deadline=TimeSpan.FromSeconds(30)};
            if(asynchronous)await destination.ImportPagesAsync(source,[0,1],options,token).ConfigureAwait(false);else destination.ImportPages(source,[0,1],options,token);
        }
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }
    private static async Task<PdfFormAppearanceOptions> Styles(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe.StartsWith("unsigned",StringComparison.Ordinal))return new();
        bool italic=recipe=="rich-italic";
        var regular=italic?await FormFillSample.Font(builder,asynchronous,token).ConfigureAwait(false)
            :await Face(builder,"sample-form-sans-regular.otf",asynchronous,token).ConfigureAwait(false);
        PdfFont? bold=recipe is "rich-bold" or "missing-bold-italic"?await Face(builder,"sample-form-sans-bold.otf",asynchronous,token).ConfigureAwait(false):null;
        PdfFont? slant=italic?await Face(builder,"sample-form-text-italic.ttf",asynchronous,token).ConfigureAwait(false):null;
        return new(){ReplaceNativeAppearance=recipe=="native-rich-redesign",Styles=[new("target")
        {TextStyle=new(regular,recipe=="rich-auto-size"?0:12),RichTextFontFamily=recipe=="push-captions"?null:recipe=="family-mismatch"?"Other":"Demo",BoldFont=bold,ItalicFont=slant}]};
    }
    internal static async Task<FormFillSample.Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var output=ContentInventorySample.Slab();using var repeated=ContentInventorySample.Slab();PdfForm? before,after;
        using(var builder=Builder())
        {
            var style=await Styles(builder,recipe,asynchronous,token).ConfigureAwait(false);var font=style.Styles.Count==0?null:style.Styles[0].TextStyle!.Font;
            if(recipe=="native-rich-redesign")await ImportOriginal(builder,asynchronous,token).ConfigureAwait(false);
            else{builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);builder.SetForm(Definition(recipe,font),token);}
            before=builder.GetForm(token);
            if(recipe=="push-captions"||recipe.StartsWith("unsigned",StringComparison.Ordinal))builder.RegenerateFormAppearances(style,token);
            else builder.FillForm([new PdfFormTextUpdate("target",Projection(recipe),Rich(recipe))],style,token);
            after=builder.GetForm(token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder,repeated,asynchronous,token).ConfigureAwait(false);
        }
        output.Position=0;var reader=asynchronous?await PdfDocument.OpenAsync(output,FormAppearanceSampleOptions.Open(),token).ConfigureAwait(false):PdfDocument.Open(output,FormAppearanceSampleOptions.Open(),token);PdfForm? roundtrip;
        try{roundtrip=asynchronous?await reader.GetFormAsync(token).ConfigureAwait(false):reader.GetForm(token);}
        finally{await ContentInventorySample.Close(reader,asynchronous).ConfigureAwait(false);}
        return new(output.ToArray(),new{recipe,asynchronous,status="Implemented — verification deferred",before=FormInventorySample.Project(before),after=FormInventorySample.Project(after),roundtrip=FormInventorySample.Project(roundtrip),repeatedSaveBytes=repeated.Length,
            note="Literal inert rich styles use explicitly registered actual faces; no synthetic bold/italic or host lookup. Native rich source closes before deliberate redesign. Push captions include rollover/down; unsigned boxes have no signing meaning. Snapshots and repeated saves are observations, not output assertions."});
    }
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var builder=Builder();var style=await Styles(builder,control,asynchronous,token).ConfigureAwait(false);var font=style.Styles[0].TextStyle!.Font;
        if(control=="native-rich-preserve")await ImportOriginal(builder,asynchronous,token).ConfigureAwait(false);
        else{builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);builder.SetForm(Definition(control,font),token);}
        var before=builder.GetForm(token);object? diagnostic=null;
        try{builder.FillForm([new PdfFormTextUpdate("target",control=="inconsistent-projection"?"Wrong projection":Projection(control),Rich(control))],style,token);}
        catch(ArgumentException error)when(control=="inconsistent-projection"&&error.GetType()==typeof(ArgumentException)&&error.ParamName=="updates")
        {diagnostic=new{exception=error.GetType().Name,error.ParamName};}
        catch(PdfException error)when(control!="inconsistent-projection"&&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-041"&&error.Operation=="FillForm"&&error.LimitName is null)
        {diagnostic=new{error.Code,error.FeatureId,error.Operation};}
        if(diagnostic is null)throw new InvalidOperationException("The rich appearance refusal unexpectedly succeeded.");
        return new{control,asynchronous,diagnostic,before=FormInventorySample.Project(before),after=FormInventorySample.Project(builder.GetForm(token)),note="Valid setup precedes narrow catches. No assertion, request or rendered verification was executed."};
    }
}

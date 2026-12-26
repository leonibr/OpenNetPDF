using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    private static async Task<byte[]> Resource(string name,int maximum,bool asynchronous,CancellationToken token)
    {
        await using var stream=typeof(SecurityWriteSample).Assembly.GetManifestResourceStream(name)
            ??throw new InvalidOperationException("The fixed bundled resource is missing.");
        if(stream.Length<=0||stream.Length>maximum)throw new InvalidOperationException("The fixed resource exceeds its bound.");
        var bytes=new byte[(int)stream.Length];
        try{if(asynchronous)await stream.ReadExactlyAsync(bytes,token).ConfigureAwait(false);else{token.ThrowIfCancellationRequested();stream.ReadExactly(bytes);}return bytes;}
        catch{Array.Clear(bytes);throw;}
    }
    private static async Task<PdfFont> Font(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        var bytes=await Resource("sample-abeezee.ttf",65536,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(bytes,bytes.Length,asynchronous,true);
        var options=new PdfFontOptions{LeaveOpen=false,EmbeddingMode=PdfFontEmbeddingMode.Full,MaxInputBytes=65536,
            MaxTables=64,MaxGlyphs=1024,MaxSubsetBytes=65536,MaxSubsetDepth=32,MaxSubsetEdges=8192};
        return asynchronous?await builder.EmbedTrueTypeFontAsync(input,options,token).ConfigureAwait(false):builder.EmbedTrueTypeFont(input,options,token);
    }
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        var bytes=await Resource("sample-png/rgba.png",65536,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(bytes,bytes.Length,asynchronous,true);
        var options=new PdfPngOptions{LeaveOpen=false,MaxInputBytes=65536,MaxDimension=64,MaxPixels=4096,MaxChunks=64,MaxDecodedBytes=16384,MaxInflatedBytes=32768};
        return asynchronous?await builder.AddPngAsync(input,options,token).ConfigureAwait(false):builder.AddPng(input,options,token);
    }
    private static async Task Authored(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        var page=builder.AddPage(new(300,240));var font=await Font(builder,asynchronous,token).ConfigureAwait(false);
        var image=await Image(builder,asynchronous,token).ConfigureAwait(false);page.DrawImage(image,180,140,60,60,token);
        builder.SetDocumentInfo(new(){Title="Encrypted teaching title",Author="AM",Subject="Typed writer families",Keywords="fixed demonstration",Creator="Shared web sample"},token);
        byte[] xmp=Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:am=\"urn:am:teaching\" am:label=\"Owned metadata\"/></rdf:RDF></x:xmpmeta>");
        try{builder.SetXmpMetadata(xmp,token);}finally{Array.Clear(xmp);}
        builder.AddAnnotation(0,new PdfTextAnnotationDefinition(new(260,180,284,204)){Name="fixed-note",Contents="Independent note content",Popup=new(new(160,40,290,150)),Icon=PdfNoteIcon.Note},token);
        builder.SetNamedDestinations([new("chapter",new(0,PdfDestinationKind.Fit))],token);
        builder.SetBookmarks([new("Teaching bookmark",new PdfNamedDestinationTarget("chapter"),[])],token);
        builder.SetPageLinks(0,[new(new(20,20,100,40),new PdfNamedDestinationTarget("chapter"),"Inert local link")],token);
        builder.SetOptionalContent(new([new("a","Owned layer",["View"])],[],new("default"),[]),token);
        var group=builder.BeginTransparencyGroup(new(){Bounds=new(0,0,24,24),Isolated=true,BlendingColorSpace=PdfBlendingColorSpace.DeviceRgb},token);
        group.SetFillRgb(.1m,.6m,.8m,token);group.MoveTo(0,0,token);group.LineTo(24,0,token);group.LineTo(12,24,token);group.ClosePath(token);group.Fill(PdfFillRule.Nonzero,token);
        var completed=group.Complete(token);
        var cell=builder.BeginTilingPattern(new(){Bounds=new(0,0,30,30),XStep=32,YStep=32},token);
        cell.DrawTransparencyGroup(completed,1,0,0,1,2,2,token);var pattern=cell.Complete(token);
        page.BeginOptionalContent("a",token);page.SaveGraphicsState(token);page.SetFillPattern(pattern,default,token);
        page.MoveTo(20,60,token);page.LineTo(140,60,token);page.LineTo(140,120,token);page.LineTo(20,120,token);page.ClosePath(token);page.Fill(PdfFillRule.Nonzero,token);
        page.RestoreGraphicsState(token);page.EndOptionalContent(token);
        builder.SetForm(new([new PdfTextFieldDefinition("entry",new(font,10)){Value="Owned field value",DefaultValue="Reset value",Widgets=[new(0,new(20,130,160,165))]}]),token);
        builder.RegenerateFormAppearances(new(){Styles=[new("entry"){TextStyle=new(font,10)}]},token);
        var root=builder.AddStructureElement(new("Document"){Language="en",Title="Owned structure",ElementId=new byte[]{65,77,49}},null,token);
        var paragraph=builder.AddStructureElement(new("P"){Title="Typed element text",ActualText="Owned actual text",ElementId=new byte[]{65,77,50}},root,token);
        page.BeginStructure(paragraph,token);page.DrawText(font,"Encrypted content and CMap",20,210,12,token);page.EndStructure(token);
    }
    private static async Task Attachments(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        builder.AddPage(new(200,160));
        foreach(string name in new[]{"notes","empty"})
        {
            byte[] bytes=name=="empty"?[]:Encoding.UTF8.GetBytes("Owned embedded teaching bytes.\n");await using var input=new Input(bytes,bytes.Length,asynchronous,true);
            var options=new PdfAttachmentOptions{LeaveOpen=false,FileName=name+".txt",Description="Owned attachment description",MediaType="text/plain",CreationDate="D:20261019090000Z"};
            if(asynchronous)await builder.AddAttachmentAsync(name,input,options,token).ConfigureAwait(false);else builder.AddAttachment(name,input,options,token);
        }
        builder.SetPortfolio(new(PdfPortfolioView.Details,"notes",
            [new("Title","Member title",PdfPortfolioFieldKind.Text),new("Amount","Amount",PdfPortfolioFieldKind.Number)],
            [new("Title")],[new("notes",[new("Title",new PdfPortfolioTextValue("Owned member"),"Label: "),new("Amount",new PdfPortfolioNumberValue(12.5m))])]),token);
    }
    private static async Task Color(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        var bytes=await Resource("sample-color/cmyk-lut16.icc",8192,asynchronous,token).ConfigureAwait(false);
        await using var input=new Input(bytes,bytes.Length,asynchronous,true);var options=new PdfIccProfileOptions{LeaveOpen=false};
        var profile=asynchronous?await builder.RegisterIccProfileAsync(input,options,token).ConfigureAwait(false):builder.RegisterIccProfile(input,options,token);
        builder.AddOutputIntent(new(){Profile=profile,OutputConditionIdentifier="AM teaching condition",Info="Synthetic profile; no conformance claim",OutputCondition="Fixed descriptor"},token);
        var space=builder.AddIccBased(profile,builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk,token),cancellationToken:token);
        var page=builder.AddPage(new(200,160));page.SetFillColor(space,new decimal[]{.1m,.6m,.2m,.1m},token);
        page.MoveTo(20,20,token);page.LineTo(180,20,token);page.LineTo(180,140,token);page.ClosePath(token);page.Fill(PdfFillRule.Nonzero,token);
    }
    private static async Task<object> Import(PdfDocumentBuilder builder,byte[] bytes,bool asynchronous,CancellationToken token,
        ReadOnlyMemory<char>? password=null,bool attachments=false)
    {
        if(bytes.Length>OutputLimit){Array.Clear(bytes);throw new InvalidOperationException("The fixed source exceeds its bound.");}
        var input=new Input(bytes,bytes.Length,asynchronous,true);PdfDocument? document=null;Exception? primary=null;
        try
        {
            document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(password),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(password),token);
            var security=asynchronous?await document.GetSecurityInfoAsync(token).ConfigureAwait(false):document.GetSecurityInfo(token);
            int count=document.PageCount;int[] selection=Enumerable.Range(0,count).ToArray();
            var options=new PdfImportOptions{MaxPagesPerImport=12,MaxCopiedBytes=OutputLimit,MaxClosureObjects=16384,MaxReferenceDepth=64,
                Deadline=TimeSpan.FromSeconds(90)};
            var navigation=new PdfNavigationImportOptions{DestinationNamePrefix="copied-"};
            if(asynchronous)await builder.ImportPagesWithNavigationAsync(document,selection,navigation,options,token).ConfigureAwait(false);
            else builder.ImportPagesWithNavigation(document,selection,navigation,options,token);
            if(attachments)
            {
                var items=asynchronous?await document.GetAttachmentsAsync(token).ConfigureAwait(false):document.GetAttachments(token);
                try
                {
                    var transfer=new PdfAttachmentImportOptions{NamePrefix="imported-",IncludePortfolio=true};var names=items.Select(x=>x.Name).ToArray();
                    if(asynchronous)await builder.ImportAttachmentsAsync(document,names,transfer,token).ConfigureAwait(false);else builder.ImportAttachments(document,names,transfer,token);
                }
                finally{foreach(var item in items)if(item.OriginalFileNameBytes is { } name)Array.Clear(name);}
            }
            await Close(document,input,asynchronous,null).ConfigureAwait(false);document=null;
            return new{pages=count,security,input.Closed,input.AsyncReads,input.AsyncDisposed};
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
    }
    private static async Task<object> Populate(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token)
    {
        if(recipe=="authored-families")
        {await Authored(builder,asynchronous,token).ConfigureAwait(false);await Color(builder,asynchronous,token).ConfigureAwait(false);return new{path="Direct authored active font/image/content/CMap, pattern/group, form/AP, annotations/navigation/OC, structure/text/IDs, Info/XMP, ICC/output intent"};}
        if(recipe=="attachments-portfolio"){await Attachments(builder,asynchronous,token).ConfigureAwait(false);return new{path="Direct authored nonempty and empty embedded files, checksums/metadata and typed portfolio"};}
        if(recipe=="imported-portfolio")return await Import(builder,(await PortfolioSample.Run("create",asynchronous,token).ConfigureAwait(false)).Pdf,asynchronous,token,attachments:true).ConfigureAwait(false);
        if(recipe=="imported-attributes")return await Import(builder,(await StructureAttributesSample.Run("all-values",asynchronous,token).ConfigureAwait(false)).Pdf,asynchronous,token).ConfigureAwait(false);
        if(recipe=="imported-typed-families")
        {
            var sources=new List<object>(7);
            sources.Add(await Import(builder,await RasterTextSample.Source("fill",asynchronous,token).ConfigureAwait(false),asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,await RasterImagesSample.Source("soft-mask",asynchronous,token).ConfigureAwait(false),asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,TilingRenderSample.Source("nested-image",token),asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,await AppearanceRenderSample.Source("native-group-opacity",asynchronous,token).ConfigureAwait(false),asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,(await FormChoiceFillSample.Run("combo",asynchronous,token).ConfigureAwait(false)).Pdf,asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,LayerRenderSample.Source("default-on",token),asynchronous,token).ConfigureAwait(false));
            sources.Add(await Import(builder,await AppearanceRenderSample.Source("annotation-link",asynchronous,token).ConfigureAwait(false),asynchronous,token).ConfigureAwait(false));
            return new{path="Imported current typed producers after source closure",sources};
        }
        if(recipe is "user-origin-unrestricted" or "owner-origin-declarations" or "restricted-widen" or "restricted-normalized-widen" or "restricted-known-owner")
        {
            bool owner=recipe=="owner-origin-declarations";
            byte[] source=SecurityReadSample.ImportSource("user",owner?-1036:recipe=="restricted-normalized-widen"?-300:recipe is "restricted-widen" or "restricted-known-owner"?-12:-4,token);
            // Existing fixed read fixture only; the production Save encryption
            // backend and randomness never use this deterministic constructor.
            return await Import(builder,source,asynchronous,token,(owner?"sample-owner":"sample-user").AsMemory()).ConfigureAwait(false);
        }
        if(recipe.StartsWith("optimized-",StringComparison.Ordinal))
        {
            var a=await Image(builder,asynchronous,token).ConfigureAwait(false);var b=await Image(builder,asynchronous,token).ConfigureAwait(false);
            var page=builder.AddPage(new(200,160));page.DrawImage(a,20,30,60,60,token);page.DrawImage(b,100,30,60,60,token);
            object? imported=null;
            if(recipe=="optimized-combined")
            {using var source=await LosslessOptimizationSample.Run("unused-hidden-image",asynchronous,token).ConfigureAwait(false);imported=await Import(builder,source.Bytes("baseline").ToArray(),asynchronous,token).ConfigureAwait(false);}
            return new{path="Actual duplicate used PNG planes; physical encrypted stream census from delivered optimization",imported};
        }
        builder.AddPage(new(200,160));
        if(recipe!="blank-generated-owner")
        {
            builder.SetDocumentInfo(new(){Title="Fixed encrypted teaching metadata"},token);
            var font=await Font(builder,asynchronous,token).ConfigureAwait(false);builder.AddTextStamp(0,font,"Fixed teaching content",new(){X=20,Y=80,FontSize=12},token);
        }
        return new{path=recipe=="blank-generated-owner"?"Actual blank general encrypted-save branch":"Active owned text stream and Info string"};
    }
}

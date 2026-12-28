using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationHighlightsSample
{
    internal static readonly string[] Recipes=["highlight","oriented","multi-quad","opacity","transparent","popup","replace-remove","mixed-order","source-close","scale-content","native-producer-order","native-appearance"];
    internal static readonly string[] Controls=["clockwise","concave","outside-rectangle","degenerate","empty-quads","nonfinite","invalid-opacity","locked-remove","locked-replace","popup-direct","point-cap","native-malformed-quads","native-action","native-tag","scale-nozoom"];
    internal sealed record Result(byte[] Pdf,object Description);
    private static readonly PdfPageBox Rect=new(40,580,470,730);
    private static PdfAnnotationQuad Quad(double y=650)=>new(new(60,y),new(390,y),new(390,y+24),new(60,y+24));
    private static PdfDocumentBuilder Builder(bool pointCap=false)=>PdfDocumentBuilder.Create(new PdfBuildOptions{
        MaxPages=4,MaxFonts=4,MaxIndirectObjects=4096,MaxLinksPerPage=16,MaxFormFields=8,MaxFormWidgets=8,
        MaxAnnotationsPerPage=64,MaxAnnotationNodes=65536,MaxAnnotationPoints=pointCap?1:32768,MaxAnnotationTextBytes=262144,
        MaxAnnotationAppearanceBytes=2097152,MaxAnnotationDepth=32,MaxContentBytesPerStream=1048576,MaxContentCommandsPerPage=32768,
        MaxGraphicsStateDepth=64,MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)});
    private static PdfOpenOptions OpenOptions()=>new(){LeaveOpen=true,MaxPages=4,MaxIndirectObjects=4096,MaxAnnotationsPerPage=64,
        MaxAnnotationNodes=65536,MaxAnnotationPoints=32768,MaxAnnotationAppearanceBytes=2097152,MaxAnnotationTextBytes=262144,
        MaxAnnotationDepth=32,MaxContentBytesPerStream=1048576,MaxContentOperatorsPerPage=32768,MaxAccountedStorageBytes=268435456,
        MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)};
    private static PdfHighlightAnnotationDefinition Definition(string recipe="highlight")=>new(Rect,recipe switch{
        "oriented"=>[new(new(70,610),new(350,650),new(346,678),new(66,638))],
        "multi-quad"=>[Quad(),Quad(600)],_=>[Quad()]}){
        Name="fixed-highlight",Contents="Independent fixed comment\rSecond paragraph",Author="Sample author",Subject="Bounded highlight",
        CreationDate="D:20261019120000Z",ModifiedDate="Fixed inert modification text",Opacity=recipe=="opacity"?.35m:1,
        Color=recipe=="transparent"?new([]):null,Popup=recipe is "popup" or "replace-remove"?new(new(475,550,600,740)):null};

    internal static object Project(PdfPageAnnotations page)=>new{page.PageIndex,Items=page.Items.Select(item=>new{
        kind=item switch{PdfHighlightAnnotationInfo=>"Highlight",PdfTextAnnotationInfo=>"Text",PdfPopupAnnotationInfo=>"Popup",PdfLinkAnnotationInfo=>"Link",PdfWidgetAnnotationInfo=>"Widget",_=>throw new InvalidOperationException("Unknown admitted annotation kind.")},
        item.Index,item.Rectangle,item.Flags,item.Name,item.Contents,item.ModifiedDate,item.OptionalContentId,item.Appearance,item.BorderStyle,item.LegacyBorder,
        highlight=item is PdfHighlightAnnotationInfo h?new{h.Author,h.Subject,h.CreationDate,h.RichTextXml,h.DefaultStyle,h.Opacity,h.Color,h.Quads,h.PopupIndex,h.ReplyToIndex,h.ReplyType,h.Intent}:null,
        popup=item is PdfPopupAnnotationInfo p?new{p.ParentIndex,p.Open}:null}).ToArray()};
    private static object[] Snapshot(PdfDocumentBuilder builder,int pageCount,CancellationToken token)
    {var result=new object[pageCount];for(int i=0;i<result.Length;i++)result[i]=Project(builder.GetAnnotations(i,token));return result;}

    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();using var input=ContentInventorySample.Slab();
        object? original=null;object before,after;int pageCount=2;
        using(var builder=Builder())
        {
            if(recipe.StartsWith("native-",StringComparison.Ordinal)||recipe is "source-close" or "scale-content")
            {
                if(recipe.StartsWith("native-",StringComparison.Ordinal))input.Write(Native(recipe));
                else using(var sourceBuilder=Builder())
                {sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddAnnotation(0,Definition("multi-quad"),token);await ContentInventorySample.Save(sourceBuilder,input,asynchronous,token).ConfigureAwait(false);}
                input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                try
                {
                    original=Project(asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token));
                    int[] selection=recipe.StartsWith("native-",StringComparison.Ordinal)?[0,0]:[0,1,0];
                    pageCount=selection.Length;
                    var options=new PdfImportOptions{MaxPagesPerImport=3,MaxCopiedBytes=4194304,MaxClosureObjects=2048,MaxReferenceDepth=48,Deadline=TimeSpan.FromSeconds(60)};
                    if(asynchronous)await builder.ImportPagesAsync(source,selection,options,token).ConfigureAwait(false);else builder.ImportPages(source,selection,options,token);
                }
                finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            }
            else
            {
                builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);
                if(recipe=="mixed-order")builder.SetPageLinks(0,[new(new(50,500,300,525),new PdfUriTarget("https://example.org/inert"))],token);
                builder.AddAnnotation(0,Definition(recipe),token);
                if(recipe=="mixed-order")
                {
                    builder.AddAnnotation(0,new PdfTextAnnotationDefinition(new(500,680,524,704)){Contents="Separate fixed note"},token);
                    var font=await FormAuthoringSample.Font(builder,asynchronous,token,PdfFontEmbeddingMode.Full).ConfigureAwait(false);
                    builder.SetForm(new([new PdfTextFieldDefinition("fixed.field",new(font,12)){Value="Independent field",Widgets=[new(0,new(50,420,350,455))]}]),token);
                    builder.SetPageLinks(0,[new(new(50,500,300,525),new PdfUriTarget("https://example.org/replaced")),new(new(50,470,300,490),new PdfUriTarget("https://example.org/appended"))],token);
                }
            }
            before=Snapshot(builder,pageCount,token);
            if(recipe=="replace-remove")
            {builder.ReplaceAnnotation(0,0,new PdfHighlightAnnotationDefinition(Rect,[Quad(620)]){Name="replacement",Contents="Whole replacement",Color=new([.25,.7,.9])},token);builder.AddAnnotation(1,Definition("popup"),token);builder.RemoveAnnotation(1,0,token);}
            if(recipe=="scale-content")
            {builder.ReorderPages([2,1,0],token);builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,760),token);builder.ResizePage(0,new(306,594),PdfPageResizeMode.ScaleContent,token);builder.RemovePage(1,token);pageCount--;}
            after=Snapshot(builder,pageCount,token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        object reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false),secondReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        return new(output.ToArray(),new{status="Implemented — verification deferred",recipe,asynchronous,original,before,after,reopened,secondReopened,secondSaveBytes=second.Length,
            note="Canonical Highlight paints filled quad polygons with Multiply and requested opacity; empty color paints nothing. Comments and popup UI are independent. Native raw producer ordering and inactive AP states are preserved, without regenerating guessed artwork. Sources/builders close before detached reopened observations. Indices are snapshot-local. These are observations without assertions, rendering, output verification or secure-erasure claims."});
    }
    private static async Task<object[]> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
        try{var result=new object[source.PageCount];for(int i=0;i<result.Length;i++)result[i]=Project(asynchronous?await source.GetAnnotationsAsync(i,token).ConfigureAwait(false):source.GetAnnotations(i,token));return result;}
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }

    private static byte[] Native(string recipe)
    {
        string quad=recipe=="native-malformed-quads"?"60 674 390 674 60 650 390":"60 674 390 674 60 650 390 650";
        string extra=recipe=="native-action"?" /A << /S /Launch /F (never-opened) >>":recipe=="native-tag"?" /StructParent 7":"";
        bool appearance=recipe=="native-appearance";
        string normal="q /H gs 1 1 0 rg 60 650 m 390 650 l 390 674 l 60 674 l h f Q\n",inactive="q Q\n";
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>","<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Highlight /P 3 0 R /Rect [40 580 470 730] /F 4 /NM (fixed-native) /Contents (Native producer order) /T (Fixed native author) /CA .6 /C [1 1 0] /QuadPoints ["+quad+"]"+extra+
            (appearance?" /AP << /N << /On 6 0 R /Off 7 0 R >> /R 7 0 R /D 6 0 R >> /AS /Unmatched":"")+" >>"};
        if(appearance)
        {objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [40 580 470 730] /Resources << /ExtGState << /H << /Type /ExtGState /BM /Multiply /CA .6 /ca .6 >> >> >> /Length "+normal.Length+" >>\nstream\n"+normal+"endstream");objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [40 580 470 730] /Resources << >> /Length "+inactive.Length+" >>\nstream\n"+inactive+"endstream");}
        var pdf=new StringBuilder("%PDF-1.7\n");var offsets=new int[objects.Count+1];
        for(int i=0;i<objects.Count;i++){offsets[i+1]=pdf.Length;pdf.Append(i+1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");}
        int xref=pdf.Length;pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");for(int i=1;i<offsets.Length;i++)pdf.Append(offsets[i].ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Root 1 0 R /Size ").Append(offsets.Length).Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(control.StartsWith("native-",StringComparison.Ordinal))
        {
            using var input=new MemoryStream(Native(control),false);PdfDocument? source=null;object? diagnostic=null;string operation=asynchronous?"OpenAsync":"Open";
            try{source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                if(control=="native-tag"){operation=asynchronous?"GetAnnotationsAsync":"GetAnnotations";_=asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token);}}
            catch(PdfException error)when(error.FeatureId==(control=="native-tag"?"PDF-055":"PDF-043")&&error.Operation==operation&&error.LimitName is null&&error.Code==(control=="native-malformed-quads"?"MalformedInput":"UnsupportedFeature")&&(control!="native-tag"||error.Data["PdfLibrary.UnsupportedBoundary"] as string=="I46-structure-parent-without-root"))
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.LimitName};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native highlight refusal unexpectedly succeeded.");return new{control,asynchronous,refused=true,diagnostic};
        }
        using var builder=Builder(control=="point-cap");builder.AddPage(PdfPageSize.Letter);
        if(control is "locked-remove" or "locked-replace")builder.AddAnnotation(0,new PdfHighlightAnnotationDefinition(Rect,[Quad()]){Flags=PdfAnnotationFlags.Print|PdfAnnotationFlags.Locked},token);
        else if(control=="popup-direct")builder.AddAnnotation(0,Definition("popup"),token);
        else if(control=="scale-nozoom")builder.AddAnnotation(0,new PdfHighlightAnnotationDefinition(Rect,[Quad()]){Flags=PdfAnnotationFlags.Print|PdfAnnotationFlags.NoZoom},token);
        var before=Project(builder.GetAnnotations(0,token));object? refusal=null;
        try
        {
            if(control=="locked-remove")builder.RemoveAnnotation(0,0,token);
            else if(control=="locked-replace")builder.ReplaceAnnotation(0,0,Definition(),token);
            else if(control=="popup-direct")builder.RemoveAnnotation(0,1,token);
            else if(control=="scale-nozoom")builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);
            else builder.AddAnnotation(0,control switch{
                "clockwise"=>new PdfHighlightAnnotationDefinition(Rect,[new(new(60,650),new(60,674),new(390,674),new(390,650))]),
                "concave"=>new PdfHighlightAnnotationDefinition(Rect,[new(new(60,650),new(390,650),new(170,655),new(60,674))]),
                "outside-rectangle"=>new PdfHighlightAnnotationDefinition(Rect,[new(new(20,650),new(390,650),new(390,674),new(20,674))]),
                "degenerate"=>new PdfHighlightAnnotationDefinition(Rect,[new(new(60,650),new(390,650),new(390,650),new(60,650))]),
                "empty-quads"=>new PdfHighlightAnnotationDefinition(Rect,[]),
                "nonfinite"=>new PdfHighlightAnnotationDefinition(Rect,[new(new(double.NaN,650),new(390,650),new(390,674),new(60,674))]),
                "invalid-opacity"=>new PdfHighlightAnnotationDefinition(Rect,[Quad()]){Opacity=2},_=>Definition()},token);
        }
        catch(ArgumentException error)when(control is "clockwise" or "concave" or "outside-rectangle" or "degenerate" or "empty-quads" or "nonfinite" or "invalid-opacity"&&error.GetType()==typeof(ArgumentException)&&error.ParamName=="annotation")
        {refusal=new{exception=error.GetType().Name,error.ParamName};}
        catch(InvalidOperationException error)when(control is "locked-remove" or "locked-replace"&&error.GetType()==typeof(InvalidOperationException))
        {refusal=new{exception=error.GetType().Name};}
        catch(PdfException error)when(error.FeatureId=="PDF-043"&&error.Code=="UnsupportedFeature"&&error.LimitName is null&&(control=="popup-direct"&&error.Operation=="RemoveAnnotation"||control=="scale-nozoom"&&error.Operation=="ResizePage")
            ||control=="point-cap"&&error.FeatureId=="PDF-080"&&error.Code=="ResourceLimitExceeded"&&error.Operation=="AddAnnotation"&&error.LimitName=="MaxAnnotationPoints")
        {refusal=new{error.Code,error.FeatureId,error.Operation,error.LimitName};}
        if(refusal is null)throw new InvalidOperationException("The highlight refusal unexpectedly succeeded.");
        return new{control,asynchronous,refused=true,diagnostic=refusal,before,after=Project(builder.GetAnnotations(0,token)),note="Valid setup is outside the narrow mutation catch; observations are not rollback assertions. No rendering or runtime verification has run."};
    }
}

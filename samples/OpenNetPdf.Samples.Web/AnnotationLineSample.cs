using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationLineSample
{
    internal static readonly string[] Recipes=["line","dashed","oriented","endings","interior","transparent","opacity","popup","replace-remove","source-close","page-edits","native-metadata","native-fallback","native-unknown-ending"];
    internal static readonly string[] Controls=["coincident","nonfinite","outside","ending-outside","invalid-ending","invalid-opacity","locked-remove","popup-direct","point-cap","native-malformed-line","native-malformed-ending","native-degenerate","native-measure","native-exdata","native-cloudy","native-unknown-fallback","native-action","native-tag"];
    internal sealed record Result(byte[] Pdf,object Description);
    private static readonly PdfPageBox Rect=new(40,520,550,745);
    private static PdfDocumentBuilder Builder(bool cap=false)=>PdfDocumentBuilder.Create(new PdfBuildOptions{
        MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,MaxAnnotationNodes=131072,MaxAnnotationPoints=cap?1:65536,
        MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,
        MaxContentCommandsPerPage=65536,MaxGraphicsStateDepth=64,MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,
        MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)});
    private static PdfOpenOptions OpenOptions()=>new(){LeaveOpen=true,MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,
        MaxAnnotationNodes=131072,MaxAnnotationPoints=65536,MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,
        MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,MaxContentOperatorsPerPage=65536,MaxGraphicsStateDepth=64,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)};
    private static PdfLineAnnotationDefinition Definition(string recipe="line")=>new(Rect,new(100,610),recipe=="oriented"?new(470,690):new(470,610)){
        Name="fixed-line",Contents="Fixed independent comment\rNot a painted line caption",Author="Sample author",Subject="Bounded vector line",
        CreationDate="D:20261019120000Z",Border=new(3,recipe=="dashed"?PdfAnnotationBorderStyle.Dashed:PdfAnnotationBorderStyle.Solid),
        StartEnding=PdfLineEndingStyle.Circle,EndEnding=PdfLineEndingStyle.ClosedArrow,
        Color=recipe=="transparent"?new([]):null,InteriorColor=recipe=="interior"?new([.15,.65,.85]):null,
        Opacity=recipe=="opacity"?.35m:1,Popup=recipe is "popup" or "replace-remove"?new(new(310,300,540,500)):null};
    internal static object Project(PdfPageAnnotations page)=>new{page.PageIndex,Items=page.Items.Select(item=>new{
        kind=item switch{PdfLineAnnotationInfo=>"Line",PdfPopupAnnotationInfo=>"Popup",_=>item.GetType().Name},
        item.Index,item.Rectangle,item.Flags,item.Name,item.Contents,item.Appearance,item.BorderStyle,item.LegacyBorder,item.OptionalContentId,
        line=item is PdfLineAnnotationInfo l?new{l.Start,l.End,l.Author,l.Subject,l.CreationDate,l.RichTextXml,l.DefaultStyle,l.Opacity,l.Color,l.InteriorColor,
            l.StartEndingName,l.EndEndingName,l.StartEnding,l.EndEnding,l.LeaderLineLength,l.LeaderLineExtension,l.LeaderLineOffset,l.Caption,l.CaptionPosition,
            l.CaptionOffset,l.RectangleDifferences,l.Intent,l.PopupIndex,l.ReplyToIndex,l.ReplyType}:null,
        popup=item is PdfPopupAnnotationInfo p?new{p.ParentIndex,p.Open}:null}).ToArray()};
    private static object[] Snapshot(PdfDocumentBuilder builder,int pages,CancellationToken token)
    {var result=new object[pages];for(int i=0;i<pages;i++)result[i]=Project(builder.GetAnnotations(i,token));return result;}

    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var input=ContentInventorySample.Slab();using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();
        object? original=null;object before,after;int pages=2;
        using(var builder=Builder())
        {
            if(recipe.StartsWith("native-",StringComparison.Ordinal)||recipe is "source-close" or "page-edits")
            {
                bool native=recipe.StartsWith("native-",StringComparison.Ordinal);
                if(native)input.Write(Native(recipe));else using(var sourceBuilder=Builder())
                {sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddAnnotation(0,Definition("popup"),token);await ContentInventorySample.Save(sourceBuilder,input,asynchronous,token).ConfigureAwait(false);}
                input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                try
                {
                    original=Project(asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token));
                    int[] selection=native?[0,0]:[0,1,0];pages=selection.Length;
                    var options=new PdfImportOptions{MaxPagesPerImport=3,MaxCopiedBytes=8388608,MaxClosureObjects=4096,MaxReferenceDepth=64,Deadline=TimeSpan.FromSeconds(60)};
                    if(asynchronous)await builder.ImportPagesAsync(source,selection,options,token).ConfigureAwait(false);else builder.ImportPages(source,selection,options,token);
                }
                finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            }
            else
            {
                builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);
                if(recipe=="endings")
                {
                    var endings=Enum.GetValues<PdfLineEndingStyle>();for(int i=0;i<endings.Length;i++)
                    {int page=i/5;double y=125+125*(i%5);builder.AddAnnotation(page,new PdfLineAnnotationDefinition(new(40,y-35,550,y+35),new(100,y),new(470,y)){
                        Name="ending-"+endings[i],Contents="Fixed "+endings[i],Border=new(3),StartEnding=endings[i],EndEnding=endings[i],InteriorColor=new([.25,.7,.9])},token);}
                }
                else builder.AddAnnotation(0,Definition(recipe),token);
            }
            before=Snapshot(builder,pages,token);
            if(recipe=="replace-remove")
            {builder.ReplaceAnnotation(0,0,new PdfLineAnnotationDefinition(Rect,new(100,580),new(450,680)){Name="replacement",Border=new(4),StartEnding=PdfLineEndingStyle.Square,EndEnding=PdfLineEndingStyle.ReverseClosedArrow,InteriorColor=new([.8,.25,.3])},token);
                builder.AddAnnotation(1,Definition("popup"),token);builder.RemoveAnnotation(1,0,token);}
            if(recipe=="page-edits")
            {builder.ReorderPages([2,1,0],token);builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,760),token);builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);builder.RemovePage(1,token);pages--;}
            after=Snapshot(builder,pages,token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);var secondReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        return new(output.ToArray(),new{status="Implemented — verification deferred",recipe,asynchronous,original,before,after,reopened,secondReopened,secondSaveBytes=second.Length,
            note="Basic vector lines and all ten selected ending styles use real paths. Only nontransparent InteriorColor fills closed endings. Native leader/caption/RD/IT/LE facts and AP resources stay independent of comment Contents. Missing native facts remain absent. Sources close before edits; builders close before the two reopened observations. No rendering, output checks, assertions or secure-erasure claims."});
    }
    private static async Task<object[]> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
        try{var result=new object[source.PageCount];for(int i=0;i<result.Length;i++)result[i]=Project(asynchronous?await source.GetAnnotationsAsync(i,token).ConfigureAwait(false):source.GetAnnotations(i,token));return result;}
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }

    private static byte[] Native(string recipe)
    {
        string line=recipe=="native-malformed-line"?"100 610 470":"100 610 470 610";
        if(recipe=="native-degenerate")line="100 610 100 610";
        string endings=recipe=="native-malformed-ending"?"/Circle":"/Circle /ClosedArrow";
        if(recipe is "native-unknown-ending" or "native-unknown-fallback")endings="/ProducerEnding /None";
        string extra=recipe switch{"native-measure"=>" /Measure << /Type /Measure /Subtype /RL >>","native-exdata"=>" /ExData << /Type /ExData >>",
            "native-cloudy"=>" /BE << /S /C /I 1 >>","native-action"=>" /A << /S /Launch /F (never-opened) >>","native-tag"=>" /StructParent 7",_=>""};
        bool ap=recipe is not("native-fallback" or "native-unknown-fallback");
        string program="q /Lgs gs 0 G 2 w 0 J 2 j 100 610 m 470 610 l S Q\n";
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>","<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Line /P 3 0 R /Rect [40 520 550 745] /F 4 /NM (fixed-native-line) /Contents (Independent stored comment) /L ["+line+"] /LE ["+endings+"] /C [0] /IC [.2 .6 .8] /CA .6 /BS << /W 2 /S /S >>"+
                (recipe=="native-metadata"?" /LL -12 /LLE 4 /LLO 2 /Cap true /CP /Top /CO [2 -3] /IT /LineArrow /RD [1 2 3 4]":"")+extra+(ap?" /AP << /N 6 0 R /R 6 0 R /D 6 0 R >>":"")+" >>"};
        if(ap)objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [40 520 550 745] /Resources << /ExtGState << /Lgs << /Type /ExtGState /BM /Normal /CA .6 /ca .6 >> >> >> /Length "+program.Length+" >>\nstream\n"+program+"endstream");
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
            string code=control is "native-malformed-line" or "native-malformed-ending"?"MalformedInput":"UnsupportedFeature";
            string feature=control=="native-tag"?"PDF-055":"PDF-043";
            string? boundary=control switch{"native-measure"=>"I45-line-measure","native-exdata"=>"I45-line-exdata","native-cloudy"=>"I45-line-border-effect","native-unknown-fallback"=>"I45-line-ending-fallback","native-tag"=>"I46-structure-parent-without-root",_=>null};
            try{source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                if(control=="native-tag"){operation=asynchronous?"GetAnnotationsAsync":"GetAnnotations";_=asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token);}}
            catch(PdfException e)when(e.FeatureId==feature&&e.Operation==operation&&e.Code==code&&e.LimitName is null&&(boundary is null||e.Data["PdfLibrary.UnsupportedBoundary"] as string==boundary))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native line refusal unexpectedly succeeded.");return new{control,asynchronous,refused=true,diagnostic};
        }
        using var builder=Builder(control=="point-cap");builder.AddPage(PdfPageSize.Letter);
        if(control=="locked-remove")builder.AddAnnotation(0,new PdfLineAnnotationDefinition(Rect,new(100,610),new(470,610)){Flags=PdfAnnotationFlags.Print|PdfAnnotationFlags.Locked},token);
        if(control=="popup-direct")builder.AddAnnotation(0,Definition("popup"),token);
        var before=Project(builder.GetAnnotations(0,token));object? refusal=null;
        try
        {
            if(control=="locked-remove")builder.RemoveAnnotation(0,0,token);else if(control=="popup-direct")builder.RemoveAnnotation(0,1,token);
            else builder.AddAnnotation(0,control switch{
                "coincident"=>new PdfLineAnnotationDefinition(Rect,new(100,610),new(100,610)),
                "nonfinite"=>new PdfLineAnnotationDefinition(Rect,new(double.NaN,610),new(470,610)),
                "outside"=>new PdfLineAnnotationDefinition(Rect,new(10,610),new(470,610)),
                "ending-outside"=>new PdfLineAnnotationDefinition(Rect,new(41,610),new(470,610)){Border=new(8),StartEnding=PdfLineEndingStyle.Circle},
                "invalid-ending"=>new PdfLineAnnotationDefinition(Rect,new(100,610),new(470,610)){StartEnding=(PdfLineEndingStyle)999},
                "invalid-opacity"=>new PdfLineAnnotationDefinition(Rect,new(100,610),new(470,610)){Opacity=2},_=>Definition()},token);
        }
        catch(ArgumentException e)when(control is "coincident" or "nonfinite" or "outside" or "ending-outside" or "invalid-ending" or "invalid-opacity"&&e.GetType()==typeof(ArgumentException)&&e.ParamName=="annotation")
        {refusal=new{exception=e.GetType().Name,e.ParamName};}
        catch(InvalidOperationException e)when(control=="locked-remove"&&e.GetType()==typeof(InvalidOperationException)){refusal=new{exception=e.GetType().Name};}
        catch(PdfException e)when(control=="popup-direct"&&e.Code=="UnsupportedFeature"&&e.FeatureId=="PDF-043"&&e.Operation=="RemoveAnnotation"&&e.LimitName is null
            ||control=="point-cap"&&e.Code=="ResourceLimitExceeded"&&e.FeatureId=="PDF-080"&&e.Operation=="AddAnnotation"&&e.LimitName=="MaxAnnotationPoints")
        {refusal=new{e.Code,e.FeatureId,e.Operation,e.LimitName};}
        if(refusal is null)throw new InvalidOperationException("The line refusal unexpectedly succeeded.");
        return new{control,asynchronous,refused=true,diagnostic=refusal,before,after=Project(builder.GetAnnotations(0,token)),note="Valid baseline outside narrow catch; observations are not assertions. Implemented; verification deferred."};
    }
}

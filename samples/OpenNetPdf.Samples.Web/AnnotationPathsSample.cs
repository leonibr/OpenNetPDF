using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationPathsSample
{
    internal static readonly string[] Recipes=["canonical","dashed","filled","transparent","width-zero-fill","opacity","oriented","self-intersection","popup","replace-remove","source-close","page-edits","native-metadata","native-fallback","native-scale","native-fallback-scale","native-inert-metadata","endings"];
    internal static readonly string[] Controls=["too-few","nonfinite","outside","stroke-outside","invalid-opacity","invalid-ending","locked-remove","popup-direct","wrong-subtype","point-cap","native-odd","native-too-few","native-nonfinite","native-measure","native-exdata","native-cloudy","native-action","native-unknown-fallback","native-fallback-nonuniform","native-fallback-uniform"];
    internal sealed record Result(byte[] Pdf,object Description);
    private static readonly PdfPageBox Rect=new(40,520,550,745);
    internal static bool ValidKind(string kind)=>kind is "polygon" or "polyline";
    internal static bool ValidRecipe(string kind,string recipe)=>ValidKind(kind)&&Array.IndexOf(Recipes,recipe)>=0&&(recipe!="endings"||kind=="polyline")&&(recipe!="native-fallback-scale"||kind=="polygon");
    internal static bool ValidControl(string kind,string control)=>ValidKind(kind)&&Array.IndexOf(Controls,control)>=0&&(control is not("invalid-ending" or "native-unknown-fallback" or "native-fallback-uniform")||kind=="polyline");
    private static PdfDocumentBuilder Builder(bool cap=false)=>PdfDocumentBuilder.Create(new PdfBuildOptions{
        MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,MaxAnnotationNodes=131072,MaxAnnotationPoints=cap?1:65536,
        MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,
        MaxContentCommandsPerPage=65536,MaxGraphicsStateDepth=64,MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,
        MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)});
    private static PdfOpenOptions OpenOptions()=>new(){LeaveOpen=true,MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,
        MaxAnnotationNodes=131072,MaxAnnotationPoints=65536,MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,
        MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,MaxContentOperatorsPerPage=65536,MaxGraphicsStateDepth=64,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)};
    private static PdfMarkupAnnotationDefinition Definition(string kind,string recipe="canonical")
    {
        PdfAnnotationPoint[] vertices=recipe switch{
            "too-few"=>[new(100,600)],"nonfinite"=>[new(100,600),new(double.NaN,650),new(470,610)],
            "outside"=>[new(10,600),new(260,700),new(470,610)],"stroke-outside"=>[new(40,600),new(260,700),new(470,610)],
            "self-intersection"=>[new(100,600),new(460,700),new(100,700),new(460,600)],
            "oriented"=>[new(100,560),new(270,700),new(460,660),new(400,580)],
            _=>[new(100,600),new(260,700),new(470,610),new(360,570)]};
        var border=new PdfAnnotationBorder(recipe=="width-zero-fill"?0:3,recipe=="dashed"?PdfAnnotationBorderStyle.Dashed:PdfAnnotationBorderStyle.Solid);
        PdfAnnotationColor? color=recipe=="transparent"?new([]):null;
        PdfAnnotationColor? interior=recipe is "filled" or "self-intersection" or "width-zero-fill"?new([.2,.65,.85]):null;
        var popup=recipe is "popup" or "replace-remove"?new PdfAnnotationPopupDefinition(new(310,300,540,500)):null;
        var flags=PdfAnnotationFlags.Print|(recipe=="locked"?PdfAnnotationFlags.Locked:PdfAnnotationFlags.None);
        decimal opacity=recipe=="opacity"?.35m:recipe=="invalid-opacity"?2:1;
        return kind=="polygon"?new PdfPolygonAnnotationDefinition(Rect,vertices){Name="fixed-polygon",Contents="Independent polygon comment",Author="Sample author",Subject="Ordered nonzero path",Border=border,Color=color,InteriorColor=interior,Opacity=opacity,Popup=popup,Flags=flags}
            :new PdfPolyLineAnnotationDefinition(Rect,vertices){Name="fixed-polyline",Contents="Independent polyline comment",Author="Sample author",Subject="Open ordered path",Border=border,Color=color,InteriorColor=interior,Opacity=opacity,Popup=popup,Flags=flags,StartEnding=recipe=="invalid-ending"?(PdfLineEndingStyle)999:PdfLineEndingStyle.Circle,EndEnding=PdfLineEndingStyle.ClosedArrow};
    }
    internal static object Project(PdfPageAnnotations page)=>new{page.PageIndex,Items=page.Items.Select(item=>new{
        kind=item.GetType().Name,item.Index,item.Rectangle,item.Flags,item.Name,item.Contents,item.Appearance,item.BorderStyle,item.LegacyBorder,item.OptionalContentId,
        polygon=item is PdfPolygonAnnotationInfo p?new{p.Vertices,p.Author,p.Subject,p.CreationDate,p.RichTextXml,p.DefaultStyle,p.Opacity,p.Color,p.InteriorColor,p.StartEndingName,p.EndEndingName,p.HasBorderEffect,p.BorderEffectStyle,p.BorderEffectIntensity,p.Intent,p.PopupIndex,p.ReplyToIndex,p.ReplyType}:null,
        polyline=item is PdfPolyLineAnnotationInfo l?new{l.Vertices,l.Author,l.Subject,l.CreationDate,l.RichTextXml,l.DefaultStyle,l.Opacity,l.Color,l.InteriorColor,l.StartEndingName,l.EndEndingName,l.StartEnding,l.EndEnding,l.HasBorderEffect,l.BorderEffectStyle,l.BorderEffectIntensity,l.Intent,l.PopupIndex,l.ReplyToIndex,l.ReplyType}:null,
        popup=item is PdfPopupAnnotationInfo child?new{child.ParentIndex,child.Open}:null}).ToArray()};
    private static object[] Snapshot(PdfDocumentBuilder builder,int pages,CancellationToken token)
    {var result=new object[pages];for(int i=0;i<pages;i++)result[i]=Project(builder.GetAnnotations(i,token));return result;}
    internal static async Task<Result> Run(string kind,string recipe,bool asynchronous,CancellationToken token)
    {
        if(!ValidRecipe(kind,recipe))throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var input=ContentInventorySample.Slab();using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();
        object? original=null;object before,after;int pages=2;
        using(var builder=Builder())
        {
            if(recipe.StartsWith("native-",StringComparison.Ordinal)||recipe is "source-close" or "page-edits")
            {
                bool native=recipe.StartsWith("native-",StringComparison.Ordinal);
                if(native)input.Write(Native(kind,recipe));else using(var authored=Builder())
                {authored.AddPage(PdfPageSize.Letter);authored.AddPage(PdfPageSize.Letter);authored.AddAnnotation(0,Definition(kind,"popup"),token);await ContentInventorySample.Save(authored,input,asynchronous,token).ConfigureAwait(false);}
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
                    {double y=100+140*(i%5);builder.AddAnnotation(i/5,new PdfPolyLineAnnotationDefinition(new(40,y-40,550,y+60),[new(100,y),new(280,y+20),new(470,y)]){Name="ending-"+endings[i],Border=new(3),StartEnding=endings[i],EndEnding=endings[i],InteriorColor=new([.2,.65,.85])},token);}
                }
                else builder.AddAnnotation(0,Definition(kind,recipe),token);
            }
            before=Snapshot(builder,pages,token);
            if(recipe=="replace-remove")
            {builder.ReplaceAnnotation(0,0,Definition(kind,"oriented"),token);builder.AddAnnotation(1,Definition(kind,"popup"),token);builder.RemoveAnnotation(1,0,token);}
            if(recipe=="page-edits")
            {builder.ReorderPages([2,1,0],token);builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,760),token);builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);builder.RemovePage(1,token);pages--;}
            if(recipe is "native-scale" or "native-fallback-scale")builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);
            after=Snapshot(builder,pages,token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);var secondReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        return new(output.ToArray(),new{status="Implemented — verification deferred",kind,recipe,asynchronous,original,before,after,reopened,secondReopened,secondSaveBytes=second.Length,
            note="Ordered native vertices and stored style/ending facts remain separate from admitted AP artwork. Polygon closes and fills with nonzero winding, including self intersections; PolyLine stays open and only closed endings receive interior fills. Sources close before edits; builder closes before both reopened observations. No rendering, assertions, checks or secure-erasure claims."});
    }
    private static async Task<object[]> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
        try{var result=new object[source.PageCount];for(int i=0;i<result.Length;i++)result[i]=Project(asynchronous?await source.GetAnnotationsAsync(i,token).ConfigureAwait(false):source.GetAnnotations(i,token));return result;}
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }
    private static byte[] Native(string kind,string recipe)
    {
        bool polygon=kind=="polygon";string vertices="100 600 260 700 470 610 360 570";
        if(recipe=="native-odd")vertices="100 600 260 700 470";
        if(recipe=="native-too-few")vertices="100 600";
        if(recipe=="native-nonfinite")vertices="100 600 /NaN 700 470 610";
        bool ap=recipe is not("native-fallback" or "native-fallback-scale" or "native-unknown-fallback" or "native-fallback-nonuniform" or "native-fallback-uniform");
        string endings=recipe is "native-inert-metadata" or "native-unknown-fallback"?"/ProducerEnding /None":"/Circle /ClosedArrow";
        string extra=recipe switch{"native-measure"=>" /Measure << /Type /Measure /Subtype /RL >>","native-exdata"=>" /ExData << >>","native-cloudy"=>" /BE << /S /C /I 1 >>","native-action"=>" /A << /S /Launch /F (never-opened) >>",_=>" /BE << /S /S /I 1.5 >>"};
        string program="q 0 G 2 w 0 J 2 j 100 600 m 260 700 l 470 610 l 360 570 l "+(polygon?"h ":"")+"S Q\n";
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>","<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /"+(polygon?"Polygon":"PolyLine")+" /P 3 0 R /Rect [40 520 550 745] /F 4 /NM (fixed-native-path) /Contents (Independent stored comment) /Vertices ["+vertices+"] /LE ["+endings+"] /C [0] /IC [.2 .6 .8] /CA .6"+
                (recipe=="native-fallback-scale"?"":" /BS << /W 2 /S /S >>")+" /IT /"+(polygon?"PolygonDimension":"PolyLineDimension")+extra+(ap?" /AP << /N 6 0 R /R 6 0 R /D 6 0 R >>":"")+" >>"};
        if(ap)objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [40 520 550 745] /Resources << >> /Length "+program.Length+" >>\nstream\n"+program+"endstream");
        var pdf=new StringBuilder("%PDF-1.7\n");var offsets=new int[objects.Count+1];for(int i=0;i<objects.Count;i++){offsets[i+1]=pdf.Length;pdf.Append(i+1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");}
        int xref=pdf.Length;pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");for(int i=1;i<offsets.Length;i++)pdf.Append(offsets[i].ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Root 1 0 R /Size ").Append(offsets.Length).Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");return Encoding.ASCII.GetBytes(pdf.ToString());
    }
    internal static async Task<object> Control(string kind,string control,bool asynchronous,CancellationToken token)
    {
        if(!ValidControl(kind,control))throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        if(control.StartsWith("native-",StringComparison.Ordinal))
        {
            bool resize=control is "native-fallback-nonuniform" or "native-fallback-uniform";
            using var input=new MemoryStream(Native(kind,control),false);PdfDocument? source=null;object? diagnostic=null;
            string operation=resize?"ResizePage":asynchronous?"OpenAsync":"Open";
            string code=control is "native-odd" or "native-nonfinite"?"MalformedInput":"UnsupportedFeature";
            string? boundary=control switch{"native-measure"=>"I45-path-measure","native-exdata"=>"I45-path-exdata","native-cloudy"=>"I45-path-border-effect","native-unknown-fallback"=>"I45-path-ending-fallback",_=>resize?"I45-path-fallback-scaling":null};
            using var builder=Builder();
            if(resize)
            {
                source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                try{var options=new PdfImportOptions{MaxPagesPerImport=1,MaxCopiedBytes=8388608,MaxClosureObjects=4096,MaxReferenceDepth=64,Deadline=TimeSpan.FromSeconds(60)};if(asynchronous)await builder.ImportPagesAsync(source,[0],options,token).ConfigureAwait(false);else builder.ImportPages(source,[0],options,token);}
                finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);source=null;}
            }
            object? before=resize?Project(builder.GetAnnotations(0,token)):null;
            try
            {
                if(resize)builder.ResizePage(0,control=="native-fallback-uniform"?new(306,396):new(306,792),PdfPageResizeMode.ScaleContent,token);
                else source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
            }
            catch(PdfException e)when(e.FeatureId=="PDF-043"&&e.Operation==operation&&e.Code==code&&e.LimitName is null&&(boundary is null||e.Data["PdfLibrary.UnsupportedBoundary"] as string==boundary))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native path refusal unexpectedly succeeded.");return new{kind,control,asynchronous,refused=true,diagnostic,before,after=resize?Project(builder.GetAnnotations(0,token)):null};
        }
        using var authored=Builder(control=="point-cap");authored.AddPage(PdfPageSize.Letter);
        if(control is "locked-remove" or "popup-direct" or "wrong-subtype")authored.AddAnnotation(0,Definition(kind,control=="locked-remove"?"locked":"popup"),token);
        var initial=Project(authored.GetAnnotations(0,token));object? refusal=null;
        try
        {
            if(control=="locked-remove")authored.RemoveAnnotation(0,0,token);else if(control=="popup-direct")authored.RemoveAnnotation(0,1,token);
            else if(control=="wrong-subtype")authored.ReplaceAnnotation(0,0,Definition(kind=="polygon"?"polyline":"polygon"),token);
            else authored.AddAnnotation(0,Definition(kind,control),token);
        }
        catch(ArgumentException e)when(control is "too-few" or "nonfinite" or "outside" or "stroke-outside" or "invalid-opacity" or "invalid-ending" or "wrong-subtype"&&e.GetType()==typeof(ArgumentException)&&e.ParamName=="annotation"){refusal=new{exception=e.GetType().Name,e.ParamName};}
        catch(InvalidOperationException e)when(control=="locked-remove"&&e.GetType()==typeof(InvalidOperationException)){refusal=new{exception=e.GetType().Name};}
        catch(PdfException e)when(control=="popup-direct"&&e.Code=="UnsupportedFeature"&&e.FeatureId=="PDF-043"&&e.Operation=="RemoveAnnotation"&&e.LimitName is null||control=="point-cap"&&e.Code=="ResourceLimitExceeded"&&e.FeatureId=="PDF-080"&&e.Operation=="AddAnnotation"&&e.LimitName=="MaxAnnotationPoints"){refusal=new{e.Code,e.FeatureId,e.Operation,e.LimitName};}
        if(refusal is null)throw new InvalidOperationException("The path refusal unexpectedly succeeded.");return new{kind,control,asynchronous,refused=true,diagnostic=refusal,before=initial,after=Project(authored.GetAnnotations(0,token)),note="Valid setup outside narrow catch; observations are not assertions. Verification deferred."};
    }
}

using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationShapesSample
{
    internal static readonly string[] Shapes=["square","circle"];
    internal static readonly string[] Recipes=["shape","dashed","interior","opacity","transparent","zero-width","zero-width-filled","popup","replace-remove","source-close","page-edits","native-fallback","native-fallback-scale","native-rd","native-rd-fallback","native-rd-fallback-scale","native-rd-scale","native-solid-effect","native-empty-effect","native-ap"];
    internal static readonly string[] Controls=["empty-rectangle","nonfinite-rectangle","stroke-fit","invalid-opacity","locked-remove","popup-direct","point-cap","native-rd-shape","native-rd-negative","native-rd-zero","native-rd-inverted","native-cloudy","native-unknown-effect","native-effect-intensity","native-effect-type","native-effect-extra","native-measure","native-exdata","native-action","native-tag","nonuniform-fallback"];
    internal sealed record Result(byte[] Pdf,object Description);
    private static readonly PdfPageBox Rect=new(70,500,520,730);
    private static PdfDocumentBuilder Builder(bool cap=false)=>PdfDocumentBuilder.Create(new PdfBuildOptions{
        MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,MaxAnnotationNodes=131072,MaxAnnotationPoints=cap?1:65536,
        MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,
        MaxContentCommandsPerPage=65536,MaxGraphicsStateDepth=64,MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,
        MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)});
    private static PdfOpenOptions OpenOptions()=>new(){LeaveOpen=true,MaxPages=4,MaxIndirectObjects=8192,MaxAnnotationsPerPage=64,
        MaxAnnotationNodes=131072,MaxAnnotationPoints=65536,MaxAnnotationTextBytes=262144,MaxAnnotationAppearanceBytes=4194304,
        MaxAnnotationDepth=48,MaxContentBytesPerStream=2097152,MaxContentOperatorsPerPage=65536,MaxGraphicsStateDepth=64,
        MaxAccountedStorageBytes=268435456,MaxWorkPerOperation=300000000,MaxLifetimeWork=2000000000,Deadline=TimeSpan.FromSeconds(60)};

    private static PdfMarkupAnnotationDefinition Definition(string shape,string recipe="shape",PdfPageBox? rectangle=null,
        PdfAnnotationBorder? border=null,PdfAnnotationFlags flags=PdfAnnotationFlags.Print)
    {
        rectangle??=Rect;border??=new(recipe is "zero-width" or "zero-width-filled"?0:4,
            recipe=="dashed"?PdfAnnotationBorderStyle.Dashed:PdfAnnotationBorderStyle.Solid);
        var color=recipe=="transparent"?new PdfAnnotationColor([]):null;
        var interior=recipe is "interior" or "zero-width-filled"?new PdfAnnotationColor([.2,.65,.85]):null;
        var popup=recipe is "popup" or "replace-remove"?new PdfAnnotationPopupDefinition(new(300,250,540,470)):null;
        decimal opacity=recipe=="invalid-opacity"?2:recipe=="opacity"?.35m:1;
        return shape=="square"?new PdfSquareAnnotationDefinition(rectangle){Name="fixed-shape",Contents="Fixed independent comment\rSeparate paragraph",Author="Sample author",Subject="Bounded square",
            CreationDate="D:20261019120000Z",Border=border,Color=color,InteriorColor=interior,Popup=popup,Opacity=opacity,Flags=flags}
            :new PdfCircleAnnotationDefinition(rectangle){Name="fixed-shape",Contents="Fixed independent comment\rSeparate paragraph",Author="Sample author",Subject="Bounded ellipse",
                CreationDate="D:20261019120000Z",Border=border,Color=color,InteriorColor=interior,Popup=popup,Opacity=opacity,Flags=flags};
    }
    internal static object Project(PdfPageAnnotations page)=>new{page.PageIndex,Items=page.Items.Select(item=>new{
        kind=item switch{PdfSquareAnnotationInfo=>"Square",PdfCircleAnnotationInfo=>"Circle",PdfPopupAnnotationInfo=>"Popup",_=>item.GetType().Name},
        item.Index,item.Rectangle,item.Flags,item.Name,item.Contents,item.ModifiedDate,item.OptionalContentId,item.Appearance,item.BorderStyle,item.LegacyBorder,
        shape=ShapeFacts(item),popup=item is PdfPopupAnnotationInfo p?new{p.ParentIndex,p.Open}:null}).ToArray()};
    private static object? ShapeFacts(PdfAnnotationInfo item)=>item switch
    {
        PdfSquareAnnotationInfo s=>new{s.Author,s.Subject,s.CreationDate,s.RichTextXml,s.DefaultStyle,s.Opacity,s.Color,s.InteriorColor,s.RectangleDifferences,
            s.HasBorderEffect,s.BorderEffectStyle,s.BorderEffectIntensity,s.PopupIndex,s.ReplyToIndex,s.ReplyType,s.Intent},
        PdfCircleAnnotationInfo s=>new{s.Author,s.Subject,s.CreationDate,s.RichTextXml,s.DefaultStyle,s.Opacity,s.Color,s.InteriorColor,s.RectangleDifferences,
            s.HasBorderEffect,s.BorderEffectStyle,s.BorderEffectIntensity,s.PopupIndex,s.ReplyToIndex,s.ReplyType,s.Intent},_=>null
    };
    private static object[] Snapshot(PdfDocumentBuilder builder,int pages,CancellationToken token)
    {var result=new object[pages];for(int i=0;i<pages;i++)result[i]=Project(builder.GetAnnotations(i,token));return result;}

    internal static async Task<Result> Run(string shape,string recipe,bool asynchronous,CancellationToken token)
    {
        Valid(shape,recipe,Recipes,nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(180));token=deadline.Token;
        using var input=ContentInventorySample.Slab();using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();
        object? original=null;object before,after;int pages=2;
        using(var builder=Builder())
        {
            if(recipe.StartsWith("native-",StringComparison.Ordinal)||recipe is "source-close" or "page-edits")
            {
                bool native=recipe.StartsWith("native-",StringComparison.Ordinal);
                if(native)input.Write(Native(shape,recipe));else using(var sourceBuilder=Builder())
                {sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddPage(PdfPageSize.Letter);sourceBuilder.AddAnnotation(0,Definition(shape,"popup"),token);await ContentInventorySample.Save(sourceBuilder,input,asynchronous,token).ConfigureAwait(false);}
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
            else{builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);builder.AddAnnotation(0,Definition(shape,recipe),token);}
            before=Snapshot(builder,pages,token);
            if(recipe=="replace-remove")
            {
                builder.ReplaceAnnotation(0,0,Definition(shape,"interior",new(100,520,480,700),new(7)),token);
                builder.AddAnnotation(1,Definition(shape,"popup"),token);builder.RemoveAnnotation(1,0,token);
            }
            if(recipe=="page-edits")
            {builder.ReorderPages([2,1,0],token);builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,760),token);builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);builder.RemovePage(1,token);pages--;}
            if(recipe is "native-rd-scale" or "native-fallback-scale" or "native-rd-fallback-scale")
            {builder.ReorderPages([1,0],token);builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);builder.SetPageRotation(1,180,token);}
            after=Snapshot(builder,pages,token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);var secondReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        return new(output.ToArray(),new{status="Implemented — verification deferred",shape,recipe,asynchronous,original,before,after,reopened,secondReopened,secondSaveBytes=second.Length,
            note="Square paints an inset rectangle; Circle paints four cubic ellipse arcs even when Rect is not square. Border width0 paints no outline, rather than a hairline; interior fill can remain. Native AP/metadata are independent facts, not fidelity claims. HasBorderEffect distinguishes absent BE from empty BE; absent S/I/RD remain absent. Sources close before edits and builders close before reopening two saves. No assertions, rendering, output checks or secure-erasure claims."});
    }
    private static async Task<object[]> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
        try{var result=new object[source.PageCount];for(int i=0;i<result.Length;i++)result[i]=Project(asynchronous?await source.GetAnnotationsAsync(i,token).ConfigureAwait(false):source.GetAnnotations(i,token));return result;}
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }
    private static void Valid(string shape,string item,string[] items,string parameter)
    {if(Array.IndexOf(Shapes,shape)<0)throw new ArgumentOutOfRangeException(nameof(shape));if(Array.IndexOf(items,item)<0)throw new ArgumentOutOfRangeException(parameter);}

    private static byte[] Native(string shape,string recipe)
    {
        string subtype=shape=="square"?"Square":"Circle";
        string extra=recipe switch
        {
            "native-rd-shape"=>" /RD [1 2 3]","native-rd-negative"=>" /RD [-1 2 3 4]","native-rd-zero"=>" /RD [200 0 250 0]","native-rd-inverted"=>" /RD [300 0 300 0]",
            "native-rd" or "native-rd-scale" or "native-rd-fallback" or "native-rd-fallback-scale"=>" /RD [3 4 5 6]",
            "native-solid-effect"=>" /BE << /S /S /I 1.25 >>","native-empty-effect"=>" /BE << >>","native-cloudy"=>" /BE << /S /C /I 1 >>",
            "native-unknown-effect"=>" /BE << /S /ProducerEffect >>","native-effect-intensity"=>" /BE << /S /S /I 3 >>","native-effect-type"=>" /BE 2",
            "native-effect-extra"=>" /BE << /Type /BorderEffect >>","native-measure"=>" /Measure << /Subtype /RL >>","native-exdata"=>" /ExData << /Type /ExData /Subtype /Markup3D >>",
            "native-action"=>" /A << /S /Launch /F (never-opened) >>","native-tag"=>" /StructParent 7",_=>""
        };
        bool ap=recipe is not("native-fallback" or "native-fallback-scale" or "native-rd-fallback" or "native-rd-fallback-scale" or "nonuniform-fallback");
        string square="72 502 m 518 502 l 518 728 l 72 728 l h B\n";
        string ellipse="518 615 m 518 677.408 418.166 728 295 728 c 171.834 728 72 677.408 72 615 c 72 552.592 171.834 502 295 502 c 418.166 502 518 552.592 518 615 c h B\n";
        string program="q /Sgs gs 0 G .2 .65 .85 rg 4 w 0 J 0 j 10 M [] 0 d\n"+(shape=="square"?square:ellipse)+"Q\n",inactive="q Q\n";
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>","<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /"+subtype+" /P 3 0 R /Rect [70 500 520 730] /F 4 /NM (fixed-native-shape) /Contents (Independent stored comment)"+
                (ap?" /C [0] /IC [.2 .65 .85] /CA .6 /BS << /W 4 /S /S >>":"")+extra+
                (recipe=="native-ap"?" /AP << /N << /Chosen 6 0 R /Other 7 0 R >> /R 7 0 R /D 6 0 R >> /AS /Unmatched":ap?" /AP << /N 6 0 R /R 6 0 R /D 6 0 R >>":"")+" >>"};
        if(ap)
        {
            objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [70 500 520 730] /Resources << /ExtGState << /Sgs << /Type /ExtGState /BM /Normal /CA .6 /ca .6 >> >> >> /Length "+program.Length+" >>\nstream\n"+program+"endstream");
            if(recipe=="native-ap")objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [70 500 520 730] /Resources << >> /Length "+inactive.Length+" >>\nstream\n"+inactive+"endstream");
        }
        var pdf=new StringBuilder("%PDF-1.7\n");var offsets=new int[objects.Count+1];
        for(int i=0;i<objects.Count;i++){offsets[i+1]=pdf.Length;pdf.Append(i+1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");}
        int xref=pdf.Length;pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");for(int i=1;i<offsets.Length;i++)pdf.Append(offsets[i].ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Root 1 0 R /Size ").Append(offsets.Length).Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    internal static async Task<object> Control(string shape,string control,bool asynchronous,CancellationToken token)
    {
        Valid(shape,control,Controls,nameof(control));
        if(control.StartsWith("native-",StringComparison.Ordinal))
        {
            using var input=new MemoryStream(Native(shape,control),false);PdfDocument? source=null;object? diagnostic=null;
            string code=control is "native-rd-shape" or "native-rd-negative" or "native-effect-intensity" or "native-effect-type"?"MalformedInput":"UnsupportedFeature";
            string feature=control=="native-tag"?"PDF-055":"PDF-043",operation=asynchronous?"OpenAsync":"Open";
            try{source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                if(control=="native-tag"){operation=asynchronous?"GetAnnotationsAsync":"GetAnnotations";_=asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token);}}
            catch(PdfException e)when(e.FeatureId==feature&&e.Operation==operation&&e.Code==code&&e.LimitName is null
                &&(control!="native-tag"||Equals(e.Data["PdfLibrary.UnsupportedBoundary"],"I46-structure-parent-without-root")))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native shape refusal unexpectedly succeeded.");return new{shape,control,asynchronous,refused=true,diagnostic};
        }
        if(control=="nonuniform-fallback")
        {
            using var input=new MemoryStream(Native(shape,control),false);using var builder=Builder();
            var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
            try{if(asynchronous)await builder.ImportPagesAsync(source,[0],cancellationToken:token).ConfigureAwait(false);else builder.ImportPages(source,[0],cancellationToken:token);}
            finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            var before=Project(builder.GetAnnotations(0,token));object? diagnostic=null;
            try{builder.ResizePage(0,new(306,594),PdfPageResizeMode.ScaleContent,token);}
            catch(PdfException e)when(e.Code=="UnsupportedFeature"&&e.FeatureId=="PDF-043"&&e.Operation=="ResizePage"&&e.LimitName is null&&Equals(e.Data["PdfLibrary.UnsupportedBoundary"],"I45-shape-fallback-scaling"))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            if(diagnostic is null)throw new InvalidOperationException("The shape fallback refusal unexpectedly succeeded.");
            return new{shape,control,asynchronous,refused=true,diagnostic,before,after=Project(builder.GetAnnotations(0,token))};
        }
        using(var builder=Builder(control=="point-cap"))
        {
            builder.AddPage(PdfPageSize.Letter);
            if(control=="locked-remove")builder.AddAnnotation(0,Definition(shape,flags:PdfAnnotationFlags.Print|PdfAnnotationFlags.Locked),token);
            else if(control=="popup-direct")builder.AddAnnotation(0,Definition(shape,"popup"),token);
            var before=Project(builder.GetAnnotations(0,token));object? diagnostic=null;
            try
            {
                if(control=="locked-remove")builder.RemoveAnnotation(0,0,token);
                else if(control=="popup-direct")builder.RemoveAnnotation(0,1,token);
                else builder.AddAnnotation(0,control switch{
                    "empty-rectangle"=>Definition(shape,rectangle:new(70,500,70,730)),
                    "nonfinite-rectangle"=>Definition(shape,rectangle:new(double.NaN,500,520,730)),
                    "stroke-fit"=>Definition(shape,rectangle:new(10,10,11,11),border:new(4)),
                    "invalid-opacity"=>Definition(shape,"invalid-opacity"),_=>Definition(shape)},token);
            }
            catch(ArgumentException e)when(control is "empty-rectangle" or "nonfinite-rectangle" or "stroke-fit" or "invalid-opacity"&&e.GetType()==typeof(ArgumentException)&&e.ParamName=="annotation")
            {diagnostic=new{exception=e.GetType().Name,e.ParamName};}
            catch(InvalidOperationException e)when(control=="locked-remove"&&e.GetType()==typeof(InvalidOperationException)){diagnostic=new{exception=e.GetType().Name};}
            catch(PdfException e)when(control=="popup-direct"&&e.Code=="UnsupportedFeature"&&e.FeatureId=="PDF-043"&&e.Operation=="RemoveAnnotation"&&e.LimitName is null
                ||control=="point-cap"&&e.Code=="ResourceLimitExceeded"&&e.FeatureId=="PDF-080"&&e.Operation=="AddAnnotation"&&e.LimitName=="MaxAnnotationPoints")
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,e.LimitName};}
            if(diagnostic is null)throw new InvalidOperationException("The shape refusal unexpectedly succeeded.");
            return new{shape,control,asynchronous,refused=true,diagnostic,before,after=Project(builder.GetAnnotations(0,token)),note="Valid setup outside narrow catch; observations are not assertions. Verification deferred."};
        }
    }
}

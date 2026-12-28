using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AnnotationStampsSample
{
    internal static readonly string[] Recipes=["text","multiline","names","arabic","fallback-arabic","japanese","chinese","korean","image","image-empty-color","opacity","transparent-text","popup","replace-remove","form-clear-survival","image-page-removal","source-close","page-edits","native-fallback","native-unknown-name","native-ap","native-ap-scale"];
    internal static readonly string[] Controls=["foreign-paragraph","disposed-paragraph","foreign-image","text-overflow","line-height","invalid-name","invalid-opacity","locked-remove","popup-direct","point-cap","appearance-cap","font-cap","image-matrix","native-name-type","native-action","native-tag","native-fallback-scale","image-association-after-stamp"];
    internal sealed record Result(byte[] Pdf,object Description);
    private static readonly PdfPageBox Rect=new(80,500,520,700);
    private static PdfDocumentBuilder Builder(string? cap=null)=>PdfDocumentBuilder.Create(new PdfBuildOptions{
        MaxPages=4,MaxFonts=cap=="font-cap"?1:8,MaxImages=4,MaxIndirectObjects=8192,MaxFormFields=8,MaxFormWidgets=8,
        MaxAnnotationNodes=262144,MaxAnnotationsPerPage=64,MaxAnnotationPoints=cap=="point-cap"?1:131072,
        MaxAnnotationAppearanceBytes=cap=="appearance-cap"?1:8388608,MaxAnnotationTextBytes=1048576,MaxAnnotationDepth=64,
        MaxContentBytesPerStream=8388608,MaxContentCommandsPerPage=65536,MaxGraphicsStateDepth=64,MaxTextCodeUnitsPerRun=8192,
        MaxLifetimeTextCodeUnits=131072,MaxAccountedStorageBytes=536870912,MaxWorkPerOperation=500000000,MaxLifetimeWork=4000000000,
        Deadline=TimeSpan.FromSeconds(90)});
    private static PdfOpenOptions OpenOptions()=>new(){LeaveOpen=true,MaxPages=4,MaxIndirectObjects=8192,
        MaxAnnotationNodes=262144,MaxAnnotationsPerPage=64,MaxAnnotationPoints=131072,MaxAnnotationAppearanceBytes=8388608,
        MaxAnnotationTextBytes=1048576,MaxAnnotationDepth=64,MaxContentBytesPerStream=8388608,MaxContentOperatorsPerPage=65536,
        MaxGraphicsStateDepth=64,MaxTokenBytes=65536,MaxAccountedStorageBytes=536870912,MaxWorkPerOperation=500000000,
        MaxLifetimeWork=4000000000,Deadline=TimeSpan.FromSeconds(90)};
    private static PdfStampAnnotationDefinition Definition(PdfAnnotationStampContent content,string recipe="text",PdfPageBox? rect=null)=>new(rect??Rect,content){
        Name="fixed-stamp",StampName=PdfStampName.Draft,Contents="Independent fixed comment\rNot inferred artwork",Author="Sample author",Subject="Owned stamp recording",
        CreationDate="D:20261019120000Z",Opacity=recipe=="opacity"?.35m:recipe=="invalid-opacity"?2:1,
        Color=recipe is "transparent-text" or "image-empty-color"?new([]):null,Popup=recipe is "popup" or "replace-remove"?new(new(300,250,540,470)):null};
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        using var source=new MemoryStream(Png(),false);
        var options=new PdfPngOptions{LeaveOpen=true,MaxInputBytes=4096,MaxDimension=8,MaxPixels=64,MaxChunks=8,MaxDecodedBytes=4096,MaxInflatedBytes=4096};
        return asynchronous?await builder.AddPngAsync(source,options,token).ConfigureAwait(false):builder.AddPng(source,options,token);
    }
    // Explicit basic Full registration of the fixed licensed Latin derivative.
    // This is also an eligible basic DA handle for the form-clear journey.
    internal static async Task<PdfFont> LatinFont(PdfDocumentBuilder builder,bool asynchronous,CancellationToken token)
    {
        using var source=typeof(AnnotationStampsSample).Assembly.GetManifestResourceStream("sample-annotation-sans.ttf")
            ??throw new InvalidOperationException("The fixed licensed Latin stamp font is missing.");
        var options=new PdfFontOptions{LeaveOpen=true,EmbeddingMode=PdfFontEmbeddingMode.Full,
            MaxInputBytes=4194304,MaxTables=64,MaxGlyphs=32768};
        return asynchronous?await builder.EmbedTrueTypeFontAsync(source,options,token).ConfigureAwait(false)
            :builder.EmbedTrueTypeFont(source,options,token);
    }
    private static async Task<PdfShapedParagraph> Paragraph(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token,PdfFont? registered=null)
    {
        string text=recipe switch{"multiline"=>"First artwork\nSecond artwork","arabic" or "fallback-arabic"=>"بسم بسم","japanese"=>"日本語","chinese"=>"简体中文","korean"=>"한국어",_=>"Fixed supplied artwork"};
        string fontName=recipe switch{"arabic"=>"arabic","japanese"=>"japanese","chinese"=>"chinese","korean"=>"korean",_=>"latin"};
        var font=registered??(fontName=="latin"?await LatinFont(builder,asynchronous,token).ConfigureAwait(false)
            :fontName=="korean"?await FormTextLayoutSample.RegisterFont(builder,fontName,asynchronous,token).ConfigureAwait(false)
            :await TypographySample.RegisterFormFont(builder,fontName,asynchronous,token).ConfigureAwait(false));
        var fallbacks=recipe=="fallback-arabic"?new[]{await TypographySample.RegisterFormFont(builder,"arabic",asynchronous,token).ConfigureAwait(false)}:Array.Empty<PdfFont>();
        var profile=recipe switch{"arabic" or "fallback-arabic"=>PdfParagraphTextProfile.Arabic,"japanese"=>PdfParagraphTextProfile.Japanese,
            "chinese"=>PdfParagraphTextProfile.ChineseSimplified,"korean"=>PdfParagraphTextProfile.Korean,_=>PdfParagraphTextProfile.Latin};
        int[] ends=recipe=="multiline"?[text.IndexOf('\n')+1,text.Length]:[text.Length];
        return builder.ShapeParagraph(text,[new(){Utf16Start=0,Utf16Length=text.Length,Font=font,Profile=profile,FallbackFonts=fallbacks}],
            new(){BaseDirection=recipe is "arabic" or "fallback-arabic"?PdfParagraphBaseDirection.RightToLeft:PdfParagraphBaseDirection.LeftToRight,
                LineEnds=ends,MaxFontSpans=8,MaxLines=8,MaxRuns=64,MaxFontTrials=256,MaxOutputGlyphs=1024,
                MaxWork=10000000,MaxAccountedStorageBytes=16777216,Deadline=TimeSpan.FromSeconds(30)},token);
    }
    private static async Task<object> Populate(PdfDocumentBuilder builder,string recipe,bool asynchronous,CancellationToken token)
    {
        builder.AddPage(PdfPageSize.Letter);builder.AddPage(PdfPageSize.Letter);
        if(recipe is "image" or "image-empty-color" or "image-page-removal")
        {
            var image=await Image(builder,asynchronous,token).ConfigureAwait(false);
            builder.AddAnnotation(0,Definition(new PdfAnnotationStampImage(image),recipe),token);
            if(recipe=="image-page-removal")builder.AddPage(PdfPageSize.Letter).DrawImage(image,30,30,120,80,token);
            return new{content="image",image.PixelWidth,image.PixelHeight,sourceStreamClosed=true};
        }
        var registered=recipe=="form-clear-survival"?await LatinFont(builder,asynchronous,token).ConfigureAwait(false):null;
        if(registered is not null)builder.SetForm(new([new PdfTextFieldDefinition("independent.form",new(registered,12)){Value="Independent",Widgets=[new(1,new(50,400,300,440))]}]),token);
        using var paragraph=await Paragraph(builder,recipe,asynchronous,token,registered).ConfigureAwait(false);
        var observation=new{content="text",logicalTextEscaped=TypographySample.Display(paragraph.LogicalText),glyphs=paragraph.Glyphs.Count,lines=paragraph.Lines.ToArray(),
            chosenFaces=paragraph.Runs.Select(r=>new{r.FontCandidateIndex,r.SelectionReason,r.Profile,r.LineIndex}).ToArray()};
        if(recipe=="names")
        {
            var names=Enum.GetValues<PdfStampName>();
            for(int i=0;i<names.Length;i++)builder.AddAnnotation(i/7,new PdfStampAnnotationDefinition(new(60,40+95*(i%7),550,120+95*(i%7)),new PdfAnnotationStampText(paragraph,12,30)){
                Name="name-"+names[i],StampName=names[i],Contents="Fixed independent "+names[i]+" metadata"},token);
        }
        else builder.AddAnnotation(0,Definition(new PdfAnnotationStampText(paragraph,18,36),recipe),token);
        return observation; // Paragraph disposal precedes every later edit and save.
    }
    internal static object Project(PdfPageAnnotations page)=>new{page.PageIndex,Items=page.Items.Select(item=>new{
        kind=item switch{PdfStampAnnotationInfo=>"Stamp",PdfPopupAnnotationInfo=>"Popup",_=>item.GetType().Name},item.Index,item.Rectangle,item.Flags,item.Name,item.Contents,
        item.ModifiedDate,item.OptionalContentId,item.Appearance,item.BorderStyle,item.LegacyBorder,
        stamp=item is PdfStampAnnotationInfo s?new{s.Author,s.Subject,s.CreationDate,s.RichTextXml,s.DefaultStyle,s.Opacity,s.Color,s.StampName,s.RecognizedStampName,s.PopupIndex,s.ReplyToIndex,s.ReplyType,s.Intent}:null,
        popup=item is PdfPopupAnnotationInfo p?new{p.ParentIndex,p.Open}:null}).ToArray()};
    private static object[] Snapshot(PdfDocumentBuilder builder,int pages,CancellationToken token)
    {var result=new object[pages];for(int p=0;p<pages;p++)result[p]=Project(builder.GetAnnotations(p,token));return result;}

    internal static async Task<Result> Run(string recipe,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Recipes,recipe)<0)throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(240));token=deadline.Token;
        using var input=ContentInventorySample.Slab();using var output=ContentInventorySample.Slab();using var second=ContentInventorySample.Slab();
        object? original=null,artwork=null;object before,after;int pages=2;
        using(var builder=Builder())
        {
            if(recipe.StartsWith("native-",StringComparison.Ordinal)||recipe is "source-close" or "page-edits")
            {
                bool native=recipe.StartsWith("native-",StringComparison.Ordinal);
                if(native)input.Write(Native(recipe));else using(var sourceBuilder=Builder())
                {artwork=await Populate(sourceBuilder,"multiline",asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(sourceBuilder,input,asynchronous,token).ConfigureAwait(false);}
                input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                try
                {
                    original=Project(asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token));
                    int[] selected=native?[0,0]:[0,1,0];pages=selected.Length;
                    var options=new PdfImportOptions{MaxPagesPerImport=3,MaxCopiedBytes=16777216,MaxClosureObjects=4096,MaxReferenceDepth=64,Deadline=TimeSpan.FromSeconds(90)};
                    if(asynchronous)await builder.ImportPagesAsync(source,selected,options,token).ConfigureAwait(false);else builder.ImportPages(source,selected,options,token);
                }
                finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            }
            else{artwork=await Populate(builder,recipe,asynchronous,token).ConfigureAwait(false);if(recipe=="image-page-removal")pages=3;}
            before=Snapshot(builder,pages,token);
            if(recipe=="replace-remove")
            {
                var image=await Image(builder,asynchronous,token).ConfigureAwait(false);builder.ReplaceAnnotation(0,0,Definition(new PdfAnnotationStampImage(image),"image"),token);
                builder.AddAnnotation(1,Definition(new PdfAnnotationStampImage(image),"popup"),token);builder.RemoveAnnotation(1,0,token);
            }
            if(recipe=="form-clear-survival")builder.SetForm(null,token);
            if(recipe=="image-page-removal"){builder.RemovePage(2,token);pages--;}
            if(recipe=="page-edits")
            {builder.ReorderPages([2,1,0],token);builder.SetPageRotation(0,90,token);builder.SetPageCropBox(0,new(10,20,590,760),token);builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);builder.RemovePage(1,token);pages--;}
            if(recipe=="native-ap-scale")builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);
            after=Snapshot(builder,pages,token);await ContentInventorySample.Save(builder,output,asynchronous,token).ConfigureAwait(false);await ContentInventorySample.Save(builder,second,asynchronous,token).ConfigureAwait(false);
        }
        var reopened=await Reopen(output,asynchronous,token).ConfigureAwait(false);var secondReopened=await Reopen(second,asynchronous,token).ConfigureAwait(false);
        return new(output.ToArray(),new{status="Implemented — verification deferred",recipe,asynchronous,artwork,original,before,after,reopened,secondReopened,secondSaveBytes=second.Length,
            note="Supplied actual I29 glyphs are privately recorded before paragraph disposal. Text has2ptpadding and measured centering, no wrap/autofit. Image pixels/mask/color/OC keep one uniform contain scale in the fullRect; image C metadata does not recolor/suppress pixels. Opacity controls artwork. StampName makes no authenticity/approval claim; comments never reconstruct native captions. Form removal and ordinary image-page removal exercise independent AP resource retention. Sources/builders close before reopened observations; no checks, rendering or erasure claims."});
    }
    private static async Task<object[]> Reopen(Stream input,bool asynchronous,CancellationToken token)
    {
        input.Position=0;var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
        try{var result=new object[source.PageCount];for(int p=0;p<result.Length;p++)result[p]=Project(asynchronous?await source.GetAnnotationsAsync(p,token).ConfigureAwait(false):source.GetAnnotations(p,token));return result;}
        finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
    }
    private static byte[] Png()
    {
        using var output=new MemoryStream();output.Write(new byte[]{137,80,78,71,13,10,26,10});
        var header=new byte[13];BinaryPrimitives.WriteUInt32BigEndian(header,3);BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4),2);header[8]=8;header[9]=6;Chunk("IHDR",header);
        byte[] rows=[0,255,0,0,255,0,255,0,180,0,0,255,255,0,255,255,0,255,255,0,255,100,0,255,255,0];
        using var payload=new MemoryStream();using(var zlib=new ZLibStream(payload,CompressionLevel.SmallestSize,true))zlib.Write(rows);
        Chunk("IDAT",payload.ToArray());Chunk("IEND",[]);return output.ToArray();
        void Chunk(string name,byte[] data)
        {
            Span<byte> number=stackalloc byte[4];BinaryPrimitives.WriteUInt32BigEndian(number,(uint)data.Length);output.Write(number);
            byte[] tag=Encoding.ASCII.GetBytes(name);output.Write(tag);output.Write(data);uint crc=uint.MaxValue;
            foreach(byte b in tag)Step(b);foreach(byte b in data)Step(b);
            BinaryPrimitives.WriteUInt32BigEndian(number,~crc);output.Write(number);
            void Step(byte b){crc^=b;for(int bit=0;bit<8;bit++)crc=(crc&1)!=0?(crc>>1)^0xedb88320u:crc>>1;}
        }
    }
    private static byte[] Native(string recipe)
    {
        string name=recipe=="native-name-type"?" /Name 42":recipe=="native-unknown-name"?" /Name /ProducerStamp":recipe=="native-fallback"||recipe=="native-fallback-scale"?"":" /Name /Approved";
        string extra=recipe=="native-action"?" /A << /S /Launch /F (never-opened) >>":recipe=="native-tag"?" /StructParent 7":"";
        bool ap=recipe is not("native-fallback" or "native-unknown-name" or "native-fallback-scale");
        string program="q /Sgs gs .15 .6 .85 rg 0 0 m 100 0 l 50 50 l h f Q\n";
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R] >>","<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Stamp /P 3 0 R /Rect [80 500 520 700] /F 4 /Contents (Independent native comment)"+name+extra+(ap?" /CA .6 /AP << /N 6 0 R /R 6 0 R /D 6 0 R >>":"")+" >>"};
        if(ap)objects.Add("<< /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 100 50] /Resources << /ExtGState << /Sgs << /Type /ExtGState /BM /Normal /CA .6 /ca .6 >> >> >> /Length "+program.Length+" >>\nstream\n"+program+"endstream");
        var pdf=new StringBuilder("%PDF-1.7\n");var offsets=new int[objects.Count+1];
        for(int i=0;i<objects.Count;i++){offsets[i+1]=pdf.Length;pdf.Append(i+1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");}
        int xref=pdf.Length;pdf.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");for(int i=1;i<offsets.Length;i++)pdf.Append(offsets[i].ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Root 1 0 R /Size ").Append(offsets.Length).Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        if(control.StartsWith("native-",StringComparison.Ordinal)&&control!="native-fallback-scale")
        {
            using var input=new MemoryStream(Native(control),false);PdfDocument? source=null;object? diagnostic=null;
            string code=control=="native-name-type"?"MalformedInput":"UnsupportedFeature",feature=control=="native-tag"?"PDF-055":"PDF-043",operation=asynchronous?"OpenAsync":"Open";
            try{source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
                if(control=="native-tag"){operation=asynchronous?"GetAnnotationsAsync":"GetAnnotations";_=asynchronous?await source.GetAnnotationsAsync(0,token).ConfigureAwait(false):source.GetAnnotations(0,token);}}
            catch(PdfException e)when(e.FeatureId==feature&&e.Code==code&&e.Operation==operation&&e.LimitName is null
                &&(control!="native-tag"||Equals(e.Data["PdfLibrary.UnsupportedBoundary"],"I46-structure-parent-without-root")))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            finally{if(source is not null)await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            if(diagnostic is null)throw new InvalidOperationException("The native stamp refusal unexpectedly succeeded.");
            return new{control,asynchronous,refused=true,diagnostic};
        }
        if(control=="native-fallback-scale")
        {
            using var input=new MemoryStream(Native(control),false);using var builder=Builder();
            var source=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(),token);
            try{if(asynchronous)await builder.ImportPagesAsync(source,[0],cancellationToken:token).ConfigureAwait(false);else builder.ImportPages(source,[0],cancellationToken:token);}
            finally{await ContentInventorySample.Close(source,asynchronous).ConfigureAwait(false);}
            var before=Project(builder.GetAnnotations(0,token));object? diagnostic=null;
            try{builder.ResizePage(0,new(306,396),PdfPageResizeMode.ScaleContent,token);}
            catch(PdfException e)when(e.FeatureId=="PDF-043"&&e.Code=="UnsupportedFeature"&&e.Operation=="ResizePage"&&e.LimitName is null
                &&Equals(e.Data["PdfLibrary.UnsupportedBoundary"],"I45-markup-fallback-scaling"))
            {diagnostic=new{e.Code,e.FeatureId,e.Operation,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
            if(diagnostic is null)throw new InvalidOperationException("The native stamp scaling refusal unexpectedly succeeded.");
            return new{control,asynchronous,refused=true,diagnostic,before,after=Project(builder.GetAnnotations(0,token))};
        }
        using(var builder=Builder(control))
        using(var foreign=Builder())
        {
            builder.AddPage(PdfPageSize.Letter);object? diagnostic=null;PdfAnnotationStampContent content;PdfShapedParagraph? paragraph=null;
            try
            {
                if(control is "foreign-image" or "image-matrix" or "image-association-after-stamp")
                    content=new PdfAnnotationStampImage(await Image(control=="foreign-image"?foreign:builder,asynchronous,token).ConfigureAwait(false));
                else
                {
                    var owner=control=="foreign-paragraph"?foreign:builder;PdfFont? font=null;
                    if(control=="font-cap")
                    {
                        font=await LatinFont(builder,asynchronous,token).ConfigureAwait(false);
                        builder.SetForm(new([new PdfTextFieldDefinition("font.floor",new(font,12)){Value="Before",Widgets=[new(0,new(40,300,300,340))]}]),token);
                    }
                    paragraph=await Paragraph(owner,"text",asynchronous,token,font).ConfigureAwait(false);
                    content=new PdfAnnotationStampText(paragraph,control=="text-overflow"?200:18,control=="text-overflow"?300:control=="line-height"?1:36);
                    if(control=="disposed-paragraph")paragraph.Dispose();
                }
                if(control=="locked-remove")builder.AddAnnotation(0,new PdfStampAnnotationDefinition(Rect,content){Flags=PdfAnnotationFlags.Print|PdfAnnotationFlags.Locked},token);
                else if(control=="popup-direct")builder.AddAnnotation(0,Definition(content,"popup"),token);
                PdfStructureElement? figure=null;
                if(control=="image-association-after-stamp")
                {
                    builder.AddAnnotation(0,Definition(content,"image"),token);
                    figure=builder.AddStructureElement(new("Figure"){Language="en",AlternateDescription="Caller supplied colored sample image"},cancellationToken:token);
                }
                var before=Project(builder.GetAnnotations(0,token));
                try
                {
                    if(control=="locked-remove")builder.RemoveAnnotation(0,0,token);
                    else if(control=="popup-direct")builder.RemoveAnnotation(0,1,token);
                    else if(control=="image-association-after-stamp")
                        builder.AssociateStructureImage(figure!,((PdfAnnotationStampImage)content).Image,[0],token);
                    else builder.AddAnnotation(0,control=="invalid-name"?new PdfStampAnnotationDefinition(Rect,content){StampName=(PdfStampName)999}
                        :Definition(content,control,control=="image-matrix"?new(10,10,10.00000001,10.00000001):null),token);
                }
                catch(ObjectDisposedException e)when(control=="disposed-paragraph"&&e.GetType()==typeof(ObjectDisposedException)&&e.ObjectName==nameof(PdfShapedParagraph))
                {diagnostic=new{exception=e.GetType().Name,e.ObjectName};}
                catch(ArgumentOutOfRangeException e)when(control=="invalid-name"&&e.ParamName=="annotation")
                {diagnostic=new{exception=e.GetType().Name,e.ParamName};}
                catch(ArgumentException e)when(control is "foreign-paragraph" or "foreign-image" or "text-overflow" or "line-height" or "invalid-opacity"&&e.GetType()==typeof(ArgumentException)&&e.ParamName=="annotation")
                {diagnostic=new{exception=e.GetType().Name,e.ParamName};}
                catch(InvalidOperationException e)when(control=="locked-remove"&&e.GetType()==typeof(InvalidOperationException)){diagnostic=new{exception=e.GetType().Name};}
                catch(PdfException e)when(
                    control=="popup-direct"&&e.FeatureId=="PDF-043"&&e.Code=="UnsupportedFeature"&&e.Operation=="RemoveAnnotation"&&e.LimitName is null
                    ||control=="image-matrix"&&e.FeatureId=="PDF-043"&&e.Code=="UnsupportedFeature"&&e.Operation=="AddAnnotation"&&e.LimitName is null
                    ||control=="image-association-after-stamp"&&e.FeatureId=="PDF-055"&&e.Code=="UnsupportedFeature"&&e.Operation=="AssociateStructureImage"&&e.LimitName is null&&Equals(e.Data["PdfLibrary.UnsupportedBoundary"],"I46-object-rendering-domain")
                    ||e.FeatureId=="PDF-080"&&e.Code=="ResourceLimitExceeded"&&e.Operation=="AddAnnotation"&&e.LimitName==(control switch{"point-cap"=>"MaxAnnotationPoints","appearance-cap"=>"MaxAnnotationAppearanceBytes","font-cap"=>"MaxFonts",_=>""}))
                {diagnostic=new{e.Code,e.FeatureId,e.Operation,e.LimitName,Boundary=e.Data["PdfLibrary.UnsupportedBoundary"]};}
                if(diagnostic is null)throw new InvalidOperationException("The stamp refusal unexpectedly succeeded.");
                return new{control,asynchronous,refused=true,diagnostic,before,after=Project(builder.GetAnnotations(0,token)),note="Valid baseline outside exact mutation catch; snapshots are observations without rollback assertions. Verification deferred."};
            }
            finally{paragraph?.Dispose();}
        }
    }
}

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private (OwnedAnnotation Owner,CopiedPdfValue Body,CopiedPdfValue? Output) ResizePaintedMarkupAnnotation(AnnotationCandidate c,
        OwnedAnnotation owned,PdfAnnotationInfo source,IReadOnlyList<PdfAnnotationQuad>? sourceQuads,PageScale scale,int index)
    {
        if(!double.IsFinite(scale.X)||!double.IsFinite(scale.Y)||scale.X<=0||scale.Y<=0
            ||!double.IsFinite(scale.TranslateX)||!double.IsFinite(scale.TranslateY))throw c.Unsupported();
        bool shape=source is PdfSquareAnnotationInfo or PdfCircleAnnotationInfo;
        bool polygon=source is PdfPolygonAnnotationInfo,polyline=source is PdfPolyLineAnnotationInfo;
        bool usableNormal=UsableNormal();
        // Native shape fallback has known uniform Rect/RD and scalar border semantics.
        if(!scale.IsIdentity&&!usableNormal)
        {
            if(polyline||polygon&&scale.X!=scale.Y)throw Boundary("I45-path-fallback-scaling");
            if(shape){if(scale.X!=scale.Y)throw Boundary("I45-shape-fallback-scaling");}
            else if(!polygon&&source is not PdfHighlightAnnotationInfo)throw Boundary("I45-markup-fallback-scaling");
        }
        if(!scale.IsIdentity&&source is PdfLineAnnotationInfo {RectangleDifferences:not null})throw Boundary("I45-line-rectangle-differences");
        var old=source.Rectangle;c.Point(4);c.Reserve(128);
        var box=new PdfPageBox(X(old.Left),Y(old.Bottom),X(old.Right),Y(old.Top));
        if(box.Left>=box.Right||box.Bottom>=box.Top)throw c.Unsupported();
        IReadOnlyList<PdfAnnotationPoint>? pathVertices=null;
        PdfAnnotationQuad[]? quads=null;IReadOnlyList<PdfAnnotationPoint>[]? strokes=null;
        PdfAnnotationPoint? lineStart=null,lineEnd=null,captionOffset=null;
        double? leaderLength=null,leaderExtension=null,leaderOffset=null;double[]? lineDifferences=null;
        double[]? shapeDifferences=null;
        CopiedPdfValue? value=null;string? geometryKey=null;
        if(sourceQuads is not null)
        {
            if(sourceQuads.Count>Array.MaxLength/8)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
            var raw=c.Array<double>(sourceQuads.Count*8,sizeof(double));
            for(int i=0;i<sourceQuads.Count;i++)
            {
                c.Work();var quad=sourceQuads[i];int at=i*8;
                raw[at]=X(quad.P1.X);raw[at+1]=Y(quad.P1.Y);raw[at+2]=X(quad.P2.X);raw[at+3]=Y(quad.P2.Y);
                raw[at+4]=X(quad.P3.X);raw[at+5]=Y(quad.P3.Y);raw[at+6]=X(quad.P4.X);raw[at+7]=Y(quad.P4.Y);
            }
            quads=AnnotationMarkupQuadGeometry.CaptureNative(raw,c.Reserve,c.Release,c.Work,c.Point,c.Unsupported,c.Unsupported);
            var numbers=c.Array<CopiedPdfValue>(raw.Length,IntPtr.Size);for(int i=0;i<numbers.Length;i++){c.Work();numbers[i]=c.Number(raw[i]);}
            value=c.Values(numbers);geometryKey="QuadPoints";
        }
        else if(source is PdfInkAnnotationInfo inkSource)
        {
            strokes=c.Array<IReadOnlyList<PdfAnnotationPoint>>(inkSource.Strokes.Count,IntPtr.Size);
            var paths=c.Array<CopiedPdfValue>(strokes.Length,IntPtr.Size);
            for(int i=0;i<paths.Length;i++)
            {
                c.Work();var path=inkSource.Strokes[i];if(path.Count<2)throw c.Unsupported();
                if(path.Count>Array.MaxLength/2)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
                c.Point(path.Count);var points=c.Array<PdfAnnotationPoint>(path.Count,IntPtr.Size);
                var numbers=c.Array<CopiedPdfValue>(2*path.Count,IntPtr.Size);
                for(int j=0;j<points.Length;j++)
                {
                    c.Work();double x=X(path[j].X),y=Y(path[j].Y);c.Reserve(64);points[j]=new(x,y);
                    numbers[2*j]=c.Number(x);numbers[2*j+1]=c.Number(y);
                }
                c.Reserve(64);strokes[i]=Array.AsReadOnly(points);paths[i]=c.Values(numbers);
            }
            value=c.Values(paths);geometryKey="InkList";
        }
        else if(source is PdfLineAnnotationInfo lineSource)
        {
            c.Point(2);c.Reserve(128);lineStart=new(X(lineSource.Start.X),Y(lineSource.Start.Y));lineEnd=new(X(lineSource.End.X),Y(lineSource.End.Y));
            if(lineStart.X==lineEnd.X&&lineStart.Y==lineEnd.Y)throw c.Unsupported();
            var numbers=c.Array<CopiedPdfValue>(4,IntPtr.Size);numbers[0]=c.Number(lineStart.X);numbers[1]=c.Number(lineStart.Y);numbers[2]=c.Number(lineEnd.X);numbers[3]=c.Number(lineEnd.Y);
            value=c.Values(numbers);geometryKey="L";
            if(scale.X!=scale.Y&&(Nonzero(lineSource.LeaderLineLength)||Nonzero(lineSource.LeaderLineExtension)||Nonzero(lineSource.LeaderLineOffset)
                ||lineSource.CaptionOffset is { } offset&&(offset.X!=0||offset.Y!=0)))throw Boundary("I45-line-leader-caption-scaling");
            if(lineSource.RectangleDifferences is { } differences){lineDifferences=c.Array<double>(differences.Count,sizeof(double));c.Point(differences.Count);for(int i=0;i<lineDifferences.Length;i++){c.Work();lineDifferences[i]=differences[i];}}
            leaderLength=Scaled(lineSource.LeaderLineLength);leaderExtension=Scaled(lineSource.LeaderLineExtension);leaderOffset=Scaled(lineSource.LeaderLineOffset);
            if(lineSource.CaptionOffset is { } co){c.Point(1);c.Reserve(64);captionOffset=new(Finite(co.X*scale.X),Finite(co.Y*scale.Y));}
        }
        else if(polygon||polyline)
        {
            var sourceVertices=source is PdfPolygonAnnotationInfo pg?pg.Vertices:((PdfPolyLineAnnotationInfo)source).Vertices;
            if(sourceVertices.Count>Array.MaxLength/2)throw ContentLimit("MaxAccountedStorageBytes",c.Operation.Name);
            var raw=c.Array<double>(2*sourceVertices.Count,sizeof(double));
            for(int i=0;i<sourceVertices.Count;i++){c.Work();raw[2*i]=X(sourceVertices[i].X);raw[2*i+1]=Y(sourceVertices[i].Y);}
            pathVertices=AnnotationPathGeometry.CaptureNative(raw,polygon,c.Reserve,c.Work,c.Point,c.Unsupported,c.Unsupported);
            var values=c.Array<CopiedPdfValue>(raw.Length,IntPtr.Size);for(int i=0;i<raw.Length;i++){c.Work();values[i]=c.Number(raw[i]);}
            value=c.Values(values);geometryKey="Vertices";
        }
        else if(source is PdfStampAnnotationInfo)
        { /* The admitted AP is framed once by the changed Rect; native Name is metadata. */ }
        else if(shape)
        {
            var storedDifferences=source switch{PdfSquareAnnotationInfo square=>square.RectangleDifferences,PdfCircleAnnotationInfo circle=>circle.RectangleDifferences,_=>null};
            if(storedDifferences is { } differences)
            {
                shapeDifferences=c.Array<double>(4,sizeof(double));c.Point(4);
                shapeDifferences[0]=Finite(differences[0]*scale.X);shapeDifferences[1]=Finite(differences[1]*scale.Y);
                shapeDifferences[2]=Finite(differences[2]*scale.X);shapeDifferences[3]=Finite(differences[3]*scale.Y);
                AnnotationShapeGeometry.ValidateNativeDifferences(box,shapeDifferences,c.Reserve,c.Release,c.Work,c.Unsupported,()=>Boundary("I45-shape-inner-rectangle"));
                var numbers=c.Array<CopiedPdfValue>(4,IntPtr.Size);for(int i=0;i<4;i++){c.Work();numbers[i]=c.Number(shapeDifferences[i]);}
                value=c.Values(numbers);geometryKey="RD";
            }
        }
        else throw c.Unsupported();
        var rectangle=c.Rectangle(box);
        var body=AnnotationReplaceEntry(c,owned.Native.Value,"Rect",rectangle);
        var output=owned.Native.FormOutputValue is { } existing?AnnotationReplaceEntry(c,existing,"Rect",rectangle):null;
        if(geometryKey is not null&&value is not null)
        {body=AnnotationReplaceEntry(c,body,geometryKey,value);if(output is not null)output=AnnotationReplaceEntry(c,output,geometryKey,value);}
        c.Reserve(1280);var common=AnnotationCommon(source,index) with{Rectangle=box};
        if(scale.X!=1||scale.Y!=1)Styles();
        if(source is PdfLineAnnotationInfo)
        {
            if(leaderLength is { } ll)Set("LL",c.Number(ll));if(leaderExtension is { } lle)Set("LLE",c.Number(lle));if(leaderOffset is { } llo)Set("LLO",c.Number(llo));
            if(captionOffset is { } co){var values=c.Array<CopiedPdfValue>(2,IntPtr.Size);values[0]=c.Number(co.X);values[1]=c.Number(co.Y);Set("CO",c.Values(values));}
        }
        PdfAnnotationInfo info=source switch {
            PdfHighlightAnnotationInfo highlight=>highlight.WithGeometry(common,quads!),
            PdfUnderlineAnnotationInfo line=>line.WithGeometry(common,quads!),
            PdfStrikeOutAnnotationInfo line=>line.WithGeometry(common,quads!),
            PdfSquigglyAnnotationInfo line=>line.WithGeometry(common,quads!),
            PdfInkAnnotationInfo ink=>ink.WithGeometry(common,strokes!),
            PdfStampAnnotationInfo stamp=>stamp.WithCommon(common),
            PdfPolygonAnnotationInfo pg=>pg.WithGeometry(common,pathVertices!),
            PdfPolyLineAnnotationInfo pl=>pl.WithGeometry(common,pathVertices!),
            PdfSquareAnnotationInfo square=>square.WithGeometry(common,shapeDifferences),
            PdfCircleAnnotationInfo circle=>circle.WithGeometry(common,shapeDifferences),
            PdfLineAnnotationInfo line=>line.WithGeometry(common,lineStart!,lineEnd!,leaderLength,leaderExtension,leaderOffset,captionOffset,lineDifferences),
            _=>throw c.Unsupported()
        };
        c.Reserve(256);return(new(owned.Batch,owned.Native,info,owned.Optional,owned.InertOptionalContent),body,output);

        static bool Nonzero(double? n)=>n is { } v&&v!=0;
        double? Scaled(double? n)=>n is { } v?Finite(v*scale.X):null;
        double Finite(double n){c.Work();if(!double.IsFinite(n))throw c.Unsupported();return n;}
        Exception Boundary(string name){var e=c.Unsupported();e.Data["PdfLibrary.UnsupportedBoundary"]=name;return e;}
        double X(double x)=>Coordinate(scale.X*x+scale.TranslateX);
        double Y(double y)=>Coordinate(scale.Y*y+scale.TranslateY);
        bool UsableNormal()
        {
            c.Work();var appearance=source.Appearance;if(!appearance.HasNormal)return false;
            if(!appearance.NormalIsStateDictionary)return true;
            if(appearance.AppearanceState is not { } selected)return false;
            foreach(string name in appearance.NormalStates){c.Work(checked(1L+name.Length+selected.Length));if(name==selected)return true;}
            return false;
        }
        double Coordinate(double n){c.Work();if(!double.IsFinite(n)||n is < -1_000_000 or >1_000_000)throw c.Unsupported();return n;}
        CopiedPdfValue? Resolve(CopiedPdfValue? n)
        {int depth=0;while(n?.Kind==CopiedPdfKind.Reference){c.Work();if(++depth>options.MaxAnnotationDepth)throw ContentLimit("MaxAnnotationDepth",c.Operation.Name);n=n.Target?.Value??throw c.Unsupported();}return n?.Kind==CopiedPdfKind.Null?null:n;}
        double Number(CopiedPdfValue n)
        {var value=Resolve(n);if(value?.Kind!=CopiedPdfKind.Number)throw c.Unsupported();double result=value.Integer is { } integer?integer:value.Real;if(!double.IsFinite(result)||result<0)throw c.Unsupported();return result;}
        void Set(string key,CopiedPdfValue changed)
        {body=AnnotationReplaceEntry(c,body,key,changed);if(output is not null)output=AnnotationReplaceEntry(c,output,key,changed);}
        void Styles()
        {
            bool uniform=scale.X==scale.Y;
            if((shape||polygon)&&!usableNormal&&Resolve(FormEntry(body,"BS")) is null&&Resolve(FormEntry(body,"Border")) is null)
            {
                double width=scale.X;if(!uniform||!double.IsFinite(width)||width is <0 or >1000)throw c.Unsupported();
                var entries=c.Array<CopiedPdfEntry>(3,24);entries[0]=c.Entry("Type",c.Name("Border"));entries[1]=c.Entry("S",c.Name("S"));entries[2]=c.Entry("W",c.Number(width));
                Set("BS",c.Dict(entries));c.Reserve(256);common=common with{BorderStyle=new PdfAnnotationBorder((decimal)width,PdfAnnotationBorderStyle.Solid,(decimal[]?)null)};
                // This newly materialized width is already scaled; legacy and stored BS paths are absent.
                return;
            }
            if(Resolve(FormEntry(body,"BS")) is { } bs)
            {
                if(bs.Kind!=CopiedPdfKind.Dictionary)throw c.Unsupported();var sourceWidth=FormEntry(bs,"W");double width=sourceWidth is null?1:Number(sourceWidth);
                var dash=Resolve(FormEntry(bs,"D"));var style=Resolve(FormEntry(bs,"S"));bool dashed=style?.Kind==CopiedPdfKind.Name&&style.Bytes.AsSpan().SequenceEqual("D"u8);
                if(!uniform&&(width!=0||dash is null&&dashed))throw c.Unsupported();
                double scaled=width*(uniform?scale.X:1);if(!double.IsFinite(scaled)||scaled is <0 or >1000)throw c.Unsupported();
                var next=AnnotationReplaceEntry(c,bs,"W",c.Number(scaled));decimal[]? publicDash=null;
                if(dash is not null||dashed)
                {
                    if(dash is not null&&dash.Kind!=CopiedPdfKind.Array)throw c.Unsupported();int count=dash?.Items.Length??1;
                    var items=c.Array<CopiedPdfValue>(count,IntPtr.Size);publicDash=c.Array<decimal>(count,sizeof(decimal));
                    for(int i=0;i<count;i++)
                    {
                        c.Work();double original=dash is null?3:Number(dash.Items[i]);if(!uniform&&original!=0)throw c.Unsupported();
                        double component=original*(uniform?scale.X:1);if(!double.IsFinite(component)||component is <0 or >1000)throw c.Unsupported();
                        items[i]=c.Number(component);publicDash[i]=(decimal)component;
                    }
                    c.Point(count);next=AnnotationReplaceEntry(c,next,"D",c.Values(items));
                }
                Set("BS",next);c.Reserve(256);
                common=common with{BorderStyle=new PdfAnnotationBorder((decimal)scaled,source.BorderStyle?.Style??PdfAnnotationBorderStyle.Solid,publicDash)};
            }
            if(Resolve(FormEntry(body,"Border")) is { } border)
            {
                if(border.Kind!=CopiedPdfKind.Array||border.Items.Length is <3 or >4)throw c.Unsupported();
                var items=c.Array<CopiedPdfValue>(border.Items.Length,IntPtr.Size);
                double horizontal=Coordinate(Number(border.Items[0])*scale.X),vertical=Coordinate(Number(border.Items[1])*scale.Y),width=Number(border.Items[2]);
                if(!uniform&&width!=0)throw c.Unsupported();width=Coordinate(width*(uniform?scale.X:1));
                items[0]=c.Number(horizontal);items[1]=c.Number(vertical);items[2]=c.Number(width);double[]? publicDash=null;
                if(items.Length==4)
                {
                    var dash=Resolve(border.Items[3]);if(dash?.Kind!=CopiedPdfKind.Array)throw c.Unsupported();
                    var values=c.Array<CopiedPdfValue>(dash.Items.Length,IntPtr.Size);publicDash=c.Array<double>(values.Length,sizeof(double));
                    for(int i=0;i<values.Length;i++)
                    {c.Work();double n=Number(dash.Items[i]);if(!uniform&&n!=0)throw c.Unsupported();publicDash[i]=Coordinate(n*(uniform?scale.X:1));values[i]=c.Number(publicDash[i]);}
                    c.Point(values.Length);items[3]=c.Values(values);
                }
                Set("Border",c.Values(items));c.Reserve(256);common=common with{LegacyBorder=new PdfAnnotationLegacyBorderInfo(horizontal,vertical,width,publicDash)};
            }
        }
    }
}

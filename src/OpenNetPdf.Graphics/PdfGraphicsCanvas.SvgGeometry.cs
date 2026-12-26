namespace OpenNetPdf;

internal delegate void PdfRenderPolygonSink(ReadOnlySpan<PdfRenderPoint> points,PdfRenderMatrix transform);
internal delegate void PdfRenderCoverageSink(int pixel,ushort samples,bool fullPixel);

internal sealed partial class PdfGraphicsCanvas
{
    private PdfRenderPolygonSink? svgPolygonSink;

    // This consumer reuses construction/flattening, stroke outlines and the
    // existing clipped boundary walk. It owns no output/compositor/clip pixels.
    private PdfGraphicsCanvas(int width,int height,PdfRenderMatrix pageToDevice,IPdfRenderBudget budget)
    {
        this.width=width;this.height=height;this.pageToDevice=pageToDevice;this.budget=budget;output=[];
        budget.Reserve(HeaderStorage);
        try
        {
            ValidateMatrix(pageToDevice);
            path=new(budget,32);edges=new(budget,32);boundaries=new(budget,48);
            pointFills=new(budget,16);boundaryHits=new(budget,16);
        }
        catch {Dispose();throw;}
    }

    internal static void EmitSvgStroke(ReadOnlySpan<PdfRenderPathSegment> retainedPageSegments,
        PdfRenderMatrix paintToPage,PdfRenderMatrix pageToDevice,PdfRenderStrokeStyle strokeStyle,
        IPdfRenderBudget budget,PdfRenderSource source,PdfRenderPolygonSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        using var geometry=new PdfGraphicsCanvas(1,1,pageToDevice,budget);
        geometry.source=source;geometry.matrix=paintToPage;geometry.svgPolygonSink=sink;
        geometry.LineStyle(strokeStyle,source);
        foreach(var segment in retainedPageSegments)
        {
            budget.Work(16);
            geometry.AddSegment(geometry.path!,segment,pageToDevice,ref geometry.current,
                ref geometry.contourStart,ref geometry.hasCurrent,ref geometry.afterClose);
        }
        geometry.StrokeVertices(geometry.path!.Span);
        geometry.svgPolygonSink=null;
    }

    internal static bool EmitSvgDegenerateFill(ReadOnlySpan<PdfRenderPathSegment> retainedPageSegments,
        PdfRenderMatrix pageToDevice,int width,int height,bool evenOdd,IPdfRenderBudget budget,
        PdfRenderSource source,PdfRenderCoverageSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        using var geometry=new PdfGraphicsCanvas(width,height,pageToDevice,budget);
        geometry.source=source;
        foreach(var segment in retainedPageSegments)
        {
            budget.Work(16);
            geometry.AddSegment(geometry.path!,segment,pageToDevice,ref geometry.current,
                ref geometry.contourStart,ref geometry.hasCurrent,ref geometry.afterClose);
        }
        geometry.BuildFillEdges(geometry.path!.Span);
        bool required=geometry.pointFills!.Count!=0;
        foreach(var boundary in geometry.boundaries!.Span){budget.Work(1);required|=boundary.Flat;}
        if(!required)return false;
        if(width<=0||height<=0||(long)width*height>int.MaxValue)
            throw budget.Unsupported("SvgBoundaryGridProfile",source);
        foreach(var point in geometry.pointFills!.Span)
        {
            budget.Work(8);
            if(point.X>=0&&point.Y>=0&&point.X<width&&point.Y<height)
                geometry.boundaryHits!.Add(new((int)Math.Floor(point.Y)*width+(int)Math.Floor(point.X),ushort.MaxValue,true));
        }
        foreach(var boundary in geometry.boundaries!.Span)
        {budget.Work(1);if(boundary.Flat)geometry.WalkBoundary(boundary,evenOdd);}
        geometry.SortBoundaryHits();
        int count=geometry.boundaryHits!.Count;
        for(int at=0;at<count;)
        {
            int pixel=geometry.boundaryHits[at].Pixel;ushort samples=0;bool full=false;
            do
            {budget.Work(2);var hit=geometry.boundaryHits[at++];samples|=hit.Samples;full|=hit.FullPixel;}
            while(at<count&&geometry.boundaryHits[at].Pixel==pixel);
            sink(pixel,samples,full);
        }
        return count!=0;
    }
}

namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas
{
    public void Image(PdfRenderImagePlane image, PdfRenderMatrix imageToPage, PdfRenderSource source)
    {
        Active(source);new PdfRenderImageSampler(budget,colorConverter!,source).Validate(image);
        if(image.IsStencil)
        {
            PrepareColors(true,false);
            if(fillColor.Mesh is not null)budget.ResourceInvocation(0);
        }
        ValidateMatrix(imageToPage);
        var effective = imageToPage.Then(pageToDevice); ValidateMatrix(effective);
        budget.Work(24); double determinant = Finite(effective.A * effective.D - effective.B * effective.C);
        if (determinant == 0) throw budget.Unsupported("SingularRenderImageTransform", source);
        // Keep translation separate to avoid needless products of large origins
        // while inverting. This matrix maps device offsets into the unit square.
        var inverse = new PdfRenderMatrix(effective.D / determinant, -effective.B / determinant,
            -effective.C / determinant, effective.A / determinant, 0, 0); ValidateMatrix(inverse);
        using var quad = new RenderBuffer<Vertex>(budget, 32);
        AddVertex(quad, new(Checked(effective.Point(0, 0)), Move: true));
        AddVertex(quad, new(Checked(effective.Point(1, 0))));
        AddVertex(quad, new(Checked(effective.Point(1, 1))));
        AddVertex(quad, new(Checked(effective.Point(0, 1))));
        AddVertex(quad, new(Checked(effective.Point(0, 0)), Close: true));
        BuildFillEdges(quad.Span);
        RasterizeImage(image, effective, inverse);
        // The PDF current path, pending clip and text clipping accumulator are
        // independent of the temporary image footprint.
        edges!.Clear(); boundaries!.Clear(); pointFills!.Clear(); boundaryHits!.Clear();
    }

    private void RasterizeImage(PdfRenderImagePlane image, PdfRenderMatrix effective, PdfRenderMatrix inverse)
    {
        if(image.IsStencil&&fillColor.Tiling is not null)
        {RasterizeTilingStencil(image,effective,inverse);return;}
        // Same funded4x4 edge/clip coverage as ordinary fills, including finite
        // thin boundary contacts. Only color evaluation differs from Rasterize.
        CollectBoundaryCoverage(false);
        if (edges!.Count == 0 && boundaryHits!.Count == 0) return;
        double minimum = height, maximum = 0;
        foreach (var edge in edges.Span)
        {
            budget.Work(4); minimum = Math.Min(minimum, Math.Min(edge.From.Y, edge.To.Y));
            maximum = Math.Max(maximum, Math.Max(edge.From.Y, edge.To.Y));
        }
        if (boundaryHits!.Count != 0)
        {
            minimum = Math.Min(minimum, boundaryHits[0].Pixel / width);
            maximum = Math.Max(maximum, boundaryHits[boundaryHits.Count - 1].Pixel / width + 1);
        }
        int firstRow = (int)Math.Clamp(Math.Floor(minimum), 0, height);
        int endRow = (int)Math.Clamp(Math.Ceiling(maximum), 0, height), hit = 0;
        for (int y = firstRow; y < endRow; y++)
        {
            budget.Check(); ClearRow();
            for (int sampleY = 0; sampleY < 4; sampleY++)
            {
                double scan = y + (sampleY + .5) / 4;
                crossings!.Clear();
                foreach (var edge in edges.Span)
                {
                    budget.Work(16);
                    double low = Math.Min(edge.From.Y, edge.To.Y), high = Math.Max(edge.From.Y, edge.To.Y);
                    if (scan < low || scan >= high) continue;
                    double fraction = Finite((scan - edge.From.Y) / Finite(edge.To.Y - edge.From.Y));
                    double x = Finite(edge.From.X * (1 - fraction) + edge.To.X * fraction);
                    crossings.Add(new(x, edge.To.Y > edge.From.Y ? 1 : -1));
                }
                SortCrossings(); int winding = 0; double left = 0;
                for (int i = 0; i < crossings.Count;)
                {
                    budget.Work(2); double x = crossings[i].X;
                    if (winding != 0) CoverSpan(left, x, sampleY);
                    do { budget.Work(1); winding += crossings[i++].Delta; }
                    while (i < crossings.Count && crossings[i].X == x);
                    left = x;
                }
            }
            int row = y * width;
            while (hit < boundaryHits.Count && boundaryHits[hit].Pixel < row + width)
            {
                budget.Work(2); int pixel = boundaryHits[hit].Pixel; ushort samples = 0; bool full = false;
                do
                {
                    budget.Work(2); var boundary = boundaryHits[hit++]; samples |= boundary.Samples; full |= boundary.FullPixel;
                }
                while (hit < boundaryHits.Count && boundaryHits[hit].Pixel == pixel);
                int x = pixel - row;
                if (full) rowMask[x] = ushort.MaxValue; else if (rowMask[x] == 0) rowMask[x] = samples;
            }
            for (int x = 0; x < width; x++)
            {
                budget.Work(2); ushort samples = rowMask[x];
                if (clip is not null) samples &= clip.Samples[row + x];
                if (samples == 0) continue;
                budget.Work(16);
                var unit = Checked(inverse.Point(Finite(x + .5 - effective.E), Finite(y + .5 - effective.F)));
                var color = SampleImage(image, unit.X, unit.Y,row+x);
                double coverage = System.Numerics.BitOperations.PopCount((uint)samples) / 16d;
                CompositePaintPixel(row+x,ref color,coverage,false,samples);
                if(image.IsStencil&&color.Shading is null&&color.SourceSpace is null&&!color.NoPaint)
                {color.Shape=1;color.Alpha=1;fillColor=color;}
            }
        }
    }

    private NativePaint SampleImage(PdfRenderImagePlane plane, double u, double v,int pixel)
    {
        var matte = plane.Mask is { } candidate && !candidate.Matte.IsEmpty ? candidate : null;
        var color = SamplePlane(plane, u, v, matte);
        if (plane.IsStencil)
        {
            var stencil=fillColor;stencil.Shape*=1-Math.Clamp(color.First,0,1);return stencil;
        }
        if (color.Opacity == 0) return default;
        double shape=color.Opacity,opacity=1;
        if (plane.Mask is { } mask)
        {
            var sample = SamplePlane(mask, u, v);
            double alpha = Math.Clamp(sample.First, 0, 1);
            if (mask.IsStencil) alpha = 1 - alpha;
            if(mask.IsStencil)shape*=alpha;else opacity=alpha;
        }
        var space=plane.ColorSpace??throw budget.Unsupported("I47-image-color-space",plane.Source);
        if(space.Kind==PdfRenderColorSpaceKind.Indexed)space=space.Base!;
        if(space.Components is <1 or >16)throw budget.Unsupported("I47-image-color-space",plane.Source);
        Span<double> components=stackalloc double[16];
        for(int i=0;i<space.Components;i++){budget.Work(1);components[i]=color.Values[i];}
        var converted=ConvertPaint(space,components[..space.Components],plane.RenderingIntent??colorIntent,plane.Source,skipColor:opacity==0||compositeState.Fill==0||MaskValue(compositeState.Mask,pixel)==0);
        converted.Alpha*=opacity;converted.Shape*=shape;return converted;
    }

    private PdfRenderImageSampler.ImageSample SamplePlane(PdfRenderImagePlane plane,double u,double v,PdfRenderImagePlane? matteMask=null)
        =>new PdfRenderImageSampler(budget,colorConverter!,source).SamplePlane(plane,u,v,matteMask);

}

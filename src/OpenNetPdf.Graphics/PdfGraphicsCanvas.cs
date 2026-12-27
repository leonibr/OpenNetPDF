namespace OpenNetPdf;

internal sealed partial class PdfGraphicsCanvas : IPdfRenderCanvas
{
    private readonly int width, height;
    private readonly byte[] output;
    private readonly PdfRenderMatrix pageToDevice;
    private readonly IPdfRenderBudget budget;
    private PdfRenderColorConverter? colorConverter;
    private PdfRenderColorSelection? nativeFill,nativeStroke;
    private PdfRenderingIntent colorIntent=PdfRenderingIntent.RelativeColorimetric;
    private float[] pixels = [];
    private ushort[] rowMask = [];
    private long pixelStorage, rowStorage;
    private RenderBuffer<Vertex>? path;
    private RenderBuffer<Edge>? edges;
    private RenderBuffer<BoundarySegment>? boundaries;
    private RenderBuffer<PdfRenderPoint>? pointFills;
    private RenderBuffer<CoverageHit>? boundaryHits;
    private RenderBuffer<Crossing>? crossings;
    private RenderBuffer<SavedState>? states;
    private PdfRenderMatrix matrix = PdfRenderMatrix.Identity;
    private NativePaint fillColor = new(){Alpha=1,Shape=1}, strokeColor = new(){Alpha=1,Shape=1};
    private PdfRenderStrokeStyle style = new(1, 0, 0, 10, ReadOnlyMemory<double>.Empty, 0);
    private double[] dash = [];
    private long dashStorage;
    private ClipPlane? clip;
    private ClipPlane? textClip;
    private bool insideText;
    private PdfRenderPoint current, contourStart;
    private bool hasCurrent, afterClose, pendingClip, pendingEvenOdd, disposed, finished;
    private PdfRenderSource source;
    private const long HeaderStorage = 8_192;

    private readonly record struct Vertex(PdfRenderPoint Point, bool Move = false, bool Close = false);
    private readonly record struct Edge(PdfRenderPoint From, PdfRenderPoint To);
    private readonly record struct Crossing(double X, int Delta);
    private readonly record struct BoundarySegment(Edge Edge, bool Flat);
    private readonly record struct CoverageHit(int Pixel, ushort Samples, bool FullPixel = false);
    private readonly record struct SavedState(PdfRenderMatrix Matrix, NativePaint Fill,
        NativePaint Stroke, PdfRenderStrokeStyle Style, double[] Dash, long DashStorage, ClipPlane? Clip, PdfRenderColorSelection? NativeFill, PdfRenderColorSelection? NativeStroke, PdfRenderingIntent Intent,PdfRenderCompositeState Composite);

    internal PdfGraphicsCanvas(int width, int height, byte[] output, PdfRenderMatrix pageToDevice,
        PdfRenderColor background, IPdfRenderBudget budget, Action<PdfRenderColorNotice,PdfRenderSource> colorNotice)
    {
        this.width = width; this.height = height; this.output = output;
        this.pageToDevice = pageToDevice; this.budget = budget;
        if (width <= 0 || height <= 0 || (long)width * height * 4 != output.LongLength)
            throw new ArgumentException("Pixel buffer dimensions do not match.", nameof(output));
        budget.Check(); budget.Reserve(HeaderStorage);
        try
        {
            colorConverter=new(budget,colorNotice);
            ValidateMatrix(pageToDevice); ValidateColor(background);
            var count = checked((long)width * height * 4);
            if (count > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            var nextPixelStorage = checked(64 + count * sizeof(float)); budget.Work(count); budget.Reserve(nextPixelStorage);
            pixelStorage = nextPixelStorage;
            try { pixels = new float[(int)count]; }
            catch { budget.Release(pixelStorage); pixelStorage = 0; throw; }
            var nextRowStorage = checked(64L + width * 2L); budget.Work(width); budget.Reserve(nextRowStorage);
            rowStorage = nextRowStorage;
            try { rowMask = new ushort[width]; }
            catch { budget.Release(rowStorage); rowStorage = 0; throw; }
            path = new(budget, 32); edges = new(budget, 32);
            boundaries = new(budget, 48); pointFills = new(budget, 16); boundaryHits = new(budget, 16);
            // Saved native paints now include two bounded shading maps.
            crossings = new(budget, 16); states = new(budget, 1536);
            for (var at = 0; at < pixels.Length; at += 4)
            {
                budget.Work(8);
                pixels[at] = (float)(background.R * background.A);
                pixels[at + 1] = (float)(background.G * background.A);
                pixels[at + 2] = (float)(background.B * background.A);
                pixels[at + 3] = (float)background.A;
            }
        }
        catch { Dispose(); throw; }
    }

    private void Active(PdfRenderSource origin = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (finished) throw new InvalidOperationException("The raster has been finished.");
        source = origin; budget.Check();
    }
    private double Finite(double value)
    {
        if (!double.IsFinite(value)) throw budget.Unsupported("NonFiniteRenderGeometry", source);
        return value;
    }
    private PdfRenderPoint Checked(PdfRenderPoint point)
    { Finite(point.X); Finite(point.Y); return point; }
    private void ValidateMatrix(PdfRenderMatrix value)
    { Finite(value.A); Finite(value.B); Finite(value.C); Finite(value.D); Finite(value.E); Finite(value.F); }
    private void ValidateColor(PdfRenderColor value)
    {
        if (!double.IsFinite(value.R) || !double.IsFinite(value.G) || !double.IsFinite(value.B)
            || !double.IsFinite(value.A) || value.R < 0 || value.R > 1 || value.G < 0 || value.G > 1
            || value.B < 0 || value.B > 1 || value.A < 0 || value.A > 1)
            throw budget.Unsupported("InvalidRenderColor", source);
    }
    public void Matrix(PdfRenderMatrix effective, PdfRenderSource source)
    { Active(source); budget.Work(12); ValidateMatrix(effective); matrix = effective; }
    public void FillColor(PdfRenderColorSelection color)
    { Active(color.Source);budget.Work(1);nativeFill=color; }
    public void StrokeColor(PdfRenderColorSelection color)
    { Active(color.Source);budget.Work(1);nativeStroke=color; }
    public void RenderingIntent(PdfRenderingIntent intent)
    { Active();budget.Work(1);colorIntent=intent; }
    private void PrepareColors(bool fill,bool stroke)
    {
        if(fill&&nativeFill is { } f)fillColor=ConvertPaint(f,colorIntent);
        if(stroke&&nativeStroke is { } s)strokeColor=ConvertPaint(s,colorIntent);
    }

    public void Save(PdfRenderSource source)
    {
        Active(source);
        if (states!.Count >= budget.MaxResourceDepth) throw budget.Limit("MaxResourceDepth");
        var copy = CopyDash(dash, out var bytes);
        var retainedClip = clip;
        retainedClip?.Retain();
        try { states.Add(new(matrix, fillColor, strokeColor, style, copy, bytes, retainedClip,nativeFill,nativeStroke,colorIntent,compositeState)); }
        catch
        {
            retainedClip?.Dispose(); Array.Clear(copy);
            if (bytes != 0) budget.Release(bytes);
            throw;
        }
    }
    public void Restore(PdfRenderSource source)
    {
        Active(source);
        if (states!.Count == 0) throw budget.Unsupported("UnbalancedRenderGraphicsState", source);
        var saved = states[states.Count - 1];
        ReleaseDash(); clip?.Dispose();
        // Remove only the last slot without reallocating or retaining its references.
        states.RemoveLast();
        nativeFill=saved.NativeFill;nativeStroke=saved.NativeStroke;colorIntent=saved.Intent;compositeState=saved.Composite;
        matrix = saved.Matrix; fillColor = saved.Fill; strokeColor = saved.Stroke;
        style = saved.Style; dash = saved.Dash; dashStorage = saved.DashStorage; clip = saved.Clip;
    }
    private double[] CopyDash(ReadOnlySpan<double> values, out long bytes)
    {
        bytes = values.Length == 0 ? 0 : checked(64L + values.Length * 8L);
        if (bytes == 0) return [];
        budget.Work(values.Length); budget.Reserve(bytes);
        double[]? candidate = null;
        try
        {
            candidate = new double[values.Length];
            for (var i = 0; i < values.Length; i++) { budget.Work(1); candidate[i] = values[i]; }
            return candidate;
        }
        catch { if (candidate is not null) Array.Clear(candidate); budget.Release(bytes); throw; }
    }
    public void LineStyle(PdfRenderStrokeStyle value, PdfRenderSource source)
    {
        Active(source); budget.Work(12);
        if (!double.IsFinite(value.Width) || value.Width < 0 || value.Cap is < 0 or > 2
            || value.Join is < 0 or > 2 || !double.IsFinite(value.MiterLimit) || value.MiterLimit < 1
            || !double.IsFinite(value.DashPhase))
            throw budget.Unsupported("InvalidRenderStrokeStyle", source);
        var total = 0d;
        foreach (var item in value.Dash.Span)
        {
            budget.Work(2);
            if (!double.IsFinite(item) || item < 0) throw budget.Unsupported("InvalidRenderDash", source);
            total = Finite(total + item);
        }
        if (value.Dash.Length != 0 && total == 0) throw budget.Unsupported("InvalidRenderDash", source);
        var copy = CopyDash(value.Dash.Span, out var bytes);
        try { ReleaseDash(); }
        catch { Array.Clear(copy); if (bytes != 0) budget.Release(bytes); throw; }
        dash = copy; dashStorage = bytes;
        style = value with { Dash = ReadOnlyMemory<double>.Empty };
    }
    private void ReleaseDash(bool cleanup = false)
    {
        if (cleanup) Array.Clear(dash);
        else for (var offset = 0; offset < dash.Length;)
        {
            var count = Math.Min(512, dash.Length - offset); budget.Work(count);
            Array.Clear(dash, offset, count); offset += count;
        }
        dash = [];
        if (dashStorage != 0) { var release = dashStorage; dashStorage = 0; budget.Release(release); }
    }

    public void Path(PdfRenderPathSegment segment, PdfRenderSource source)
    {
        Active(source); budget.Work(16);
        AddSegment(path!, segment, matrix.Then(pageToDevice), ref current, ref contourStart,
            ref hasCurrent, ref afterClose);
    }
    public void Clip(bool evenOdd, PdfRenderSource source)
    { Active(source); pendingClip = true; pendingEvenOdd = evenOdd; }
    public void Paint(bool fill, bool stroke, bool evenOdd, bool close, PdfRenderSource source)
    {
        Active(source);
        bool combined=fill&&stroke;if(combined)BeginComposite(Frame.Space,false,true,PdfRenderCompositeState.Initial,null,source);
        PrepareColors(fill,stroke);
        if (close && hasCurrent && !afterClose) Close(path!, ref current, contourStart, ref afterClose);
        if (fill)
        {
            BuildFillEdges(path!.Span); Rasterize(fillColor, evenOdd, null);
        }
        if (stroke) StrokePath();
        if(combined)EndComposite();
        if (pendingClip) ApplyClip();
        path!.Clear(); edges!.Clear(); boundaries!.Clear(); pointFills!.Clear(); boundaryHits!.Clear();
        hasCurrent = afterClose = pendingClip = false;
    }
    public void BeginText(PdfRenderSource source)
    {
        Active(source);if(insideText)throw budget.Unsupported("NestedRenderTextObject",source);
        insideText=true;
        textKnockoutGroup=compositeState.TextKnockout;
        if(textKnockoutGroup)BeginComposite(Frame.Space,false,true,PdfRenderCompositeState.Initial,null,source,textGroup:true);
    }
    public void EndText(PdfRenderSource source)
    {
        Active(source);if(!insideText)throw budget.Unsupported("UnbalancedRenderTextObject",source);
        if(textKnockoutGroup){EndComposite();textKnockoutGroup=false;}
        if(textClip is { } candidate)
        {
            if(clip is { } previous)
                for(int at=0;at<candidate.Samples.Length;at++){budget.Work(2);candidate.Samples[at]&=previous.Samples[at];}
            var retired=clip;clip=candidate;textClip=null;retired?.Dispose();
        }
        insideText=false;
    }
    public void GlyphOutline(ReadOnlySpan<PdfRenderPathSegment> outline,
        PdfRenderMatrix glyphToPage,int renderingMode, PdfRenderSource source)
    {
        Active(source); ValidateMatrix(glyphToPage);
        bool combined=renderingMode is 2 or 6;
        if(combined)BeginComposite(Frame.Space,false,true,PdfRenderCompositeState.Initial,null,source);
        PrepareColors(renderingMode is 0 or 2 or 4 or 6,renderingMode is 1 or 2 or 5 or 6);
        using var glyph = new RenderBuffer<Vertex>(budget, 32);
        var transform = glyphToPage.Then(pageToDevice); ValidateMatrix(transform);
        PdfRenderPoint at = default, start = default; bool has = false, closed = false;
        foreach (var segment in outline)
        {
            budget.Work(16);
            AddSegment(glyph, segment, transform, ref at, ref start, ref has, ref closed);
        }
        if(!insideText||renderingMode is <0 or >7)throw budget.Unsupported("InvalidRenderGlyphMode",source);
        BuildFillEdges(glyph.Span, retainBoundaries: false);
        if(renderingMode is 0 or 2 or 4 or 6)Rasterize(fillColor,false,null);
        if(renderingMode>=4)
        {
            textClip??=new ClipPlane(checked(width*height),budget);
            Rasterize(default,false,textClip,unionClip:true,ignoreCurrentClip:true);
        }
        if(glyph.Count!=0&&(renderingMode is 1 or 2 or 5 or 6))StrokeVertices(glyph.Span);
        if(combined)EndComposite();
        edges!.Clear();boundaries!.Clear();pointFills!.Clear();boundaryHits!.Clear();
    }
    public void Finish()
    {
        Active();
        if (states!.Count != 0 || pendingClip || path!.Count != 0 || insideText || formScopes is not null || composite?.Parent is not null)
            throw budget.Unsupported("UnterminatedRenderState");
        for (var y = 0; y < height; y++)
        {
            budget.Check();
            for (var x = 0; x < width; x++)
            {
                budget.Work(16); var at = (y * width + x) * 4; var alpha = pixels[at + 3];
                if (alpha <= 0) { output[at] = output[at + 1] = output[at + 2] = output[at + 3] = 0; continue; }
                output[at] = Channel(pixels[at] / alpha);
                output[at + 1] = Channel(pixels[at + 1] / alpha);
                output[at + 2] = Channel(pixels[at + 2] / alpha);
                output[at + 3] = Channel(alpha);
            }
        }
        budget.Check(); finished = true;
    }
    private static byte Channel(double value) => (byte)Math.Floor(Math.Clamp(value, 0, 1) * 255 + .5);

    public void Dispose()
    {
        if (disposed) return; disposed = true;
        if (states is not null)
        {
            foreach (var saved in states.Span)
            {
                Array.Clear(saved.Dash);
                if (saved.DashStorage != 0) budget.Release(saved.DashStorage);
                saved.Clip?.Dispose();
            }
        }
        DisposeTransparency();DisposeMeshes();colorConverter?.Dispose();colorConverter=null;nativeFill=nativeStroke=null;
        fillColor=strokeColor=default;
        clip?.Dispose(); clip = null;textClip?.Dispose();textClip=null; ReleaseDash(cleanup: true);
        path?.Dispose(); path = null; edges?.Dispose(); edges = null;
        boundaries?.Dispose(); boundaries = null; pointFills?.Dispose(); pointFills = null;
        rowEdges?.Dispose(); rowEdges = null;
        boundaryHits?.Dispose(); boundaryHits = null;
        crossings?.Dispose(); crossings = null; states?.Dispose(); states = null;
        Array.Clear(pixels); pixels = []; Array.Clear(rowMask); rowMask = [];
        if (pixelStorage != 0) { var release = pixelStorage; pixelStorage = 0; budget.Release(release); }
        if (rowStorage != 0) { var release = rowStorage; rowStorage = 0; budget.Release(release); }
        budget.Release(HeaderStorage);
        // Rendering owns output and clears failed/abandoned candidates.
    }

    private sealed class ClipPlane : IDisposable
    {
        private readonly IPdfRenderBudget budget;
        private readonly long storage;
        private int references = 1;
        internal ushort[] Samples { get; private set; }
        internal ClipPlane(int count, IPdfRenderBudget budget)
        {
            this.budget = budget; storage = checked(96L + count * 2L);
            budget.Work(count); budget.Reserve(storage);
            try { Samples = new ushort[count]; }
            catch { budget.Release(storage); throw; }
        }
        internal void Retain() { references = checked(references + 1); }
        public void Dispose()
        {
            if (--references != 0) return;
            Array.Clear(Samples); Samples = []; budget.Release(storage);
        }
    }
}

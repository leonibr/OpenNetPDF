namespace PdfLibrary;

// Concrete consumer seam for the optional managed renderer. Programs and
// descriptors are borrowed only during the guarded source execution call.
internal readonly record struct PdfRenderPoint(double X,double Y);
internal readonly record struct PdfRenderMatrix(double A,double B,double C,double D,double E,double F)
{
    internal static PdfRenderMatrix Identity=>new(1,0,0,1,0,0);
    internal PdfRenderPoint Point(double x,double y)=>new(A*x+C*y+E,B*x+D*y+F);
    internal PdfRenderMatrix Then(PdfRenderMatrix outer)=>new(outer.A*A+outer.C*B,outer.B*A+outer.D*B,
        outer.A*C+outer.C*D,outer.B*C+outer.D*D,outer.A*E+outer.C*F+outer.E,outer.B*E+outer.D*F+outer.F);
}
internal readonly record struct PdfRenderSource(long? ObjectNumber=null,int? Generation=null,long? Offset=null);
internal readonly record struct PdfRenderColor(double R,double G,double B,double A=1,bool NoPaint=false);
internal enum PdfRenderPathVerb { Move,Line,Quadratic,Cubic,CubicFromCurrent,Close }
internal readonly record struct PdfRenderPathSegment(PdfRenderPathVerb Verb,PdfRenderPoint End,
    PdfRenderPoint Control1=default,PdfRenderPoint Control2=default);
internal readonly record struct PdfRenderStrokeStyle(double Width,int Cap,int Join,double MiterLimit,
    ReadOnlyMemory<double> Dash,double DashPhase);
internal readonly record struct PdfRenderGlyph(ushort GlyphId,PdfRenderMatrix GlyphToPage,int RenderingMode,
    double DeclaredWidth);

// Only Core creates this descriptor after its existing font-program validation.
// The array is parser-owned and must not be retained by optional algorithms.
internal sealed record PdfRenderTrueTypeProgram(ReadOnlyMemory<byte> Bytes,int UnitsPerEm,int GlyphCount,
    int GlyfOffset,int GlyfLength,int LocaOffset,int LocaLength,bool LongLoca,PdfRenderSource Source=default)
{
    internal PdfRenderFontMetricView? MetricView { get; init; }
    internal Func<PdfRenderFontMetricView>? AcquireVerticalMetrics { get; init; }
    // Export-only admission, evaluated while the original validated bytes and
    // source budget remain guarded. Ordinary rendering never consumes it.
    internal Func<int>? AcquireOutlineExportRights { get; init; }
}

internal sealed class PdfRenderGlyphOutline(PdfRenderPathSegment[] ownedSegments,long storage,IPdfRenderBudget budget):IDisposable
{
    private PdfRenderPathSegment[]? segments=ownedSegments;
    internal ReadOnlySpan<PdfRenderPathSegment> Segments=>segments??throw new ObjectDisposedException(nameof(PdfRenderGlyphOutline));
    public void Dispose()
    {
        if(segments is null)return;
        Array.Clear(segments);segments=null;budget.Release(storage);
    }
}

internal interface IPdfRenderBudget
{
    void Check();
    void Work(long amount);
    void Reserve(long bytes);
    void Release(long bytes);
    void Decoded(long bytes);
    void PathSegments(long count);
    void Glyphs(long count);
    void GlyphPoints(long count);
    void FontProgram(long bytes);
    void FunctionEvaluation();
    void Command();
    void ResourceInvocation(int depth);
    int MaxResourceDepth { get; }
    int MaxGroupDepth { get; }
    long RemainingFontProgramBytes { get; }
    PdfException Limit(string name);
    PdfException Unsupported(string reason,PdfRenderSource source=default);
}

internal readonly record struct PdfRenderFontProgramBinding(PdfAsset SourceFont,ReadOnlyMemory<byte> Program);

internal interface IPdfRenderPathSink
{
    void Save(PdfRenderSource source);
    void Restore(PdfRenderSource source);
    void Matrix(PdfRenderMatrix effective,PdfRenderSource source);
    void LineStyle(PdfRenderStrokeStyle style,PdfRenderSource source);
    void FillColor(PdfRenderColorSelection color);
    void StrokeColor(PdfRenderColorSelection color);
    void RenderingIntent(PdfRenderingIntent intent);
    void Transparency(PdfRenderCompositeState state);
    void Shading(PdfRenderShadingPaint shading, PdfRenderSource source);
    void BeginForm(PdfRenderGroup group,PdfRenderSoftMask? mask,PdfRenderCompositeState invocation);
    void EndForm();
    void Path(PdfRenderPathSegment segment,PdfRenderSource source);
    void Clip(bool evenOdd,PdfRenderSource source);
    void Paint(bool fill,bool stroke,bool evenOdd,bool close,PdfRenderSource source);
}

internal interface IPdfRenderCanvas:IPdfRenderPathSink,IDisposable
{
    // Glyph paths are isolated from the PDF current path and use the current
    // fill color/clip. The supplied matrix maps font design units to page space.
    void GlyphOutline(ReadOnlySpan<PdfRenderPathSegment> outline,PdfRenderMatrix glyphToPage,int renderingMode,PdfRenderSource source);
    void BeginText(PdfRenderSource source);
    void EndText(PdfRenderSource source);
    void Image(PdfRenderImagePlane image,PdfRenderMatrix imageToPage,PdfRenderSource source);
    void Finish();
}

internal interface IPdfPageExecutionSink:IPdfRenderPathSink
{
    void BeginPage(PdfPageInfo page);
    void Glyph(PdfRenderTrueTypeProgram program,PdfRenderGlyph glyph,PdfRenderSource source);
    void BeginText(PdfRenderSource source);
    void EndText(PdfRenderSource source);
    void FontMetricFallback(PdfRenderSource source);
    void FontSubstitution(PdfRenderSource source);
    void Image(PdfRenderImagePlane image,PdfRenderMatrix imageToPage,PdfRenderSource source);
    void CompletePage();
}

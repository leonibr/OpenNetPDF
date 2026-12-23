namespace PdfLibrary;

public enum PdfPatternColorSpace { DeviceGray, DeviceRgb, DeviceCmyk }
public enum PdfTilingPaintType { Colored = 1, Uncolored = 2 }
public enum PdfTilingType
{ ConstantSpacing = 1, NoDistortion = 2, ConstantSpacingFaster = 3 }
public enum PdfMeshShadingType
{ FreeFormGouraud = 4, LatticeGouraud = 5, CoonsPatch = 6, TensorProductPatch = 7 }

public sealed class PdfTilingPatternOptions
{
    public PdfTilingPaintType PaintType { get; init; } = PdfTilingPaintType.Colored;
    public PdfTilingType TilingType { get; init; } = PdfTilingType.ConstantSpacing;
    public PdfPageBox Bounds { get; init; } = new(0, 0, 16, 16);
    public decimal XStep { get; init; } = 16m;
    public decimal YStep { get; init; } = 16m;
    public ReadOnlyMemory<decimal> Matrix { get; init; } = new decimal[] { 1,0,0,1,0,0 };
}
public sealed class PdfShadingOptions
{
    public PdfColorSpace? ColorSpaceHandle { get; init; }
    public PdfPatternColorSpace ColorSpace { get; init; } = PdfPatternColorSpace.DeviceRgb;
    public PdfPageBox Bounds { get; init; } = new(0, 0, 100, 100);
    public ReadOnlyMemory<decimal> Background { get; init; }
    public bool AntiAlias { get; init; } = false;
}
public sealed class PdfGradientOptions
{
    public decimal DomainStart { get; init; } = 0m;
    public decimal DomainEnd { get; init; } = 1m;
    public bool ExtendStart { get; init; } = false;
    public bool ExtendEnd { get; init; } = false;
}
public readonly record struct PdfGradientStop(decimal Position, ReadOnlyMemory<decimal> Color);
public sealed class PdfSampledFunctionOptions
{
    public ReadOnlyMemory<decimal> Domain { get; init; } = new decimal[] { 0,1 };
    public ReadOnlyMemory<decimal> Range { get; init; } = new decimal[] { 0,1 };
    public ReadOnlyMemory<int> Size { get; init; } = new int[] { 2 };
    public int BitsPerSample { get; init; } = 8;
    public int Order { get; init; } = 1;
    public ReadOnlyMemory<decimal> Encode { get; init; }
    public ReadOnlyMemory<decimal> Decode { get; init; }
}
public sealed class PdfExponentialFunctionOptions
{
    public ReadOnlyMemory<decimal> Domain { get; init; } = new decimal[] { 0,1 };
    public ReadOnlyMemory<decimal> C0 { get; init; } = new decimal[] { 0 };
    public ReadOnlyMemory<decimal> C1 { get; init; } = new decimal[] { 1 };
    public decimal Exponent { get; init; } = 1m;
    public ReadOnlyMemory<decimal> Range { get; init; }
}
public sealed class PdfStitchingFunctionOptions
{
    public ReadOnlyMemory<decimal> Domain { get; init; } = new decimal[] { 0,1 };
    public ReadOnlyMemory<PdfFunction> Functions { get; init; }
    public ReadOnlyMemory<decimal> Bounds { get; init; }
    public ReadOnlyMemory<decimal> Encode { get; init; }
    public ReadOnlyMemory<decimal> Range { get; init; }
}
public sealed class PdfMeshShadingOptions
{
    public PdfMeshShadingType Type { get; init; } = PdfMeshShadingType.FreeFormGouraud;
    public int BitsPerCoordinate { get; init; } = 16;
    public int BitsPerComponent { get; init; } = 8;
    public int BitsPerFlag { get; init; } = 2;
    public int VerticesPerRow { get; init; } = 0;
    public ReadOnlyMemory<decimal> Decode { get; init; }
    public PdfFunction? Function { get; init; }
}

public sealed class PdfPattern
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfPattern(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
}

public sealed class PdfShading
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfShading(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
}

public sealed class PdfFunction
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfFunction(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
}

public sealed partial class PdfPageBuilder
{
    public void SetFillPattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, true, cancellationToken);
    public void PaintShading(PdfShading shading, CancellationToken cancellationToken = default)
        => owner.AppendShading(identity, shading, cancellationToken);
}

public sealed partial class PdfTransparencyGroupBuilder
{
    public void SetFillPattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, true, cancellationToken);
    public void PaintShading(PdfShading shading, CancellationToken cancellationToken = default)
        => owner.AppendShading(identity, shading, cancellationToken);
}

public sealed partial class PdfTilingPatternBuilder
{
    private readonly PdfDocumentBuilder owner;
    private readonly object identity;
    internal PdfTilingPatternBuilder(PdfDocumentBuilder owner, object identity) { this.owner = owner; this.identity = identity; }
    public PdfPattern Complete(CancellationToken cancellationToken = default)
        => owner.CompleteTilingPattern(identity, cancellationToken);
    public void MoveTo(decimal x, decimal y, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Move, x, y, default, cancellationToken);
    public void LineTo(decimal x, decimal y, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Line, x, y, default, cancellationToken);
    public void CurveTo(decimal x1, decimal y1, decimal x2, decimal y2, decimal x3, decimal y3, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Curve, x1, y1, default, cancellationToken, x2, y2, x3, y3);
    public void ClosePath(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Close, 0, 0, default, cancellationToken);
    public void Fill(PdfFillRule rule, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Fill, 0, 0, rule, cancellationToken);
    public void Stroke(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Stroke, 0, 0, default, cancellationToken);
    public void EndPath(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.End, 0, 0, default, cancellationToken);
    public void Clip(PdfFillRule rule, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Clip, 0, 0, rule, cancellationToken);
    public void SaveGraphicsState(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.SaveState, 0, 0, default, cancellationToken);
    public void RestoreGraphicsState(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.RestoreState, 0, 0, default, cancellationToken);
    public void Transform(decimal a, decimal b, decimal c, decimal d, decimal e, decimal f, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Transform, a, b, default, cancellationToken, c, d, e, f);
    public void DrawText(PdfFont font, string text, decimal x, decimal y, decimal fontSize, CancellationToken cancellationToken = default) => owner.AppendText(identity, font, text, x, y, fontSize, cancellationToken);
    public void DrawShapedText(PdfShapedTextRun run, decimal x, decimal y, decimal fontSize, CancellationToken cancellationToken = default) => owner.AppendShapedText(identity, run, x, y, fontSize, cancellationToken);
    public void DrawShapedParagraph(PdfShapedParagraph paragraph, decimal x, decimal y, decimal fontSize, decimal lineHeight, CancellationToken cancellationToken = default) => owner.AppendShapedParagraph(identity, paragraph, x, y, fontSize, lineHeight, cancellationToken);
    public void DrawImage(PdfImage image, decimal x, decimal y, decimal width, decimal height, CancellationToken cancellationToken = default) => owner.AppendImage(identity, image, x, y, width, height, cancellationToken);
    public void SetTransparency(PdfTransparencyOptions? options = null, CancellationToken cancellationToken = default) => owner.AppendTransparency(identity, options, cancellationToken);
    public void SetFillGray(decimal gray, CancellationToken cancellationToken = default) => owner.AppendColor(identity, VectorOperator.FillGray, gray, 0, 0, cancellationToken);
    public void SetStrokeGray(decimal gray, CancellationToken cancellationToken = default) => owner.AppendColor(identity, VectorOperator.StrokeGray, gray, 0, 0, cancellationToken);
    public void SetFillRgb(decimal red, decimal green, decimal blue, CancellationToken cancellationToken = default) => owner.AppendColor(identity, VectorOperator.FillRgb, red, green, blue, cancellationToken);
    public void SetStrokeRgb(decimal red, decimal green, decimal blue, CancellationToken cancellationToken = default) => owner.AppendColor(identity, VectorOperator.StrokeRgb, red, green, blue, cancellationToken);
    public void DrawTransparencyGroup(PdfTransparencyGroup group, decimal a, decimal b, decimal c, decimal d, decimal e, decimal f, CancellationToken cancellationToken = default) => owner.AppendTransparencyGroup(identity, group, a, b, c, d, e, f, cancellationToken);
    public void SetFillPattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, ReadOnlyMemory<decimal> components = default, CancellationToken cancellationToken = default)
        => owner.AppendPattern(identity, pattern, components, true, cancellationToken);
    public void PaintShading(PdfShading shading, CancellationToken cancellationToken = default)
        => owner.AppendShading(identity, shading, cancellationToken);
}

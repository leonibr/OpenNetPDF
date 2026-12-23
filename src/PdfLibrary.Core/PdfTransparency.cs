namespace PdfLibrary;

public enum PdfBlendMode
{
    Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn,
    HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color, Luminosity
}
public enum PdfBlendingColorSpace { DeviceGray, DeviceRgb, DeviceCmyk }
public enum PdfSoftMaskKind { Alpha, Luminosity }

public sealed class PdfTransparencyOptions
{
    public decimal StrokingAlpha { get; init; } = 1m;
    public decimal NonstrokingAlpha { get; init; } = 1m;
    public PdfBlendMode BlendMode { get; init; } = PdfBlendMode.Normal;
    public bool AlphaIsShape { get; init; }
    public bool TextKnockout { get; init; } = true;
    public PdfSoftMask? SoftMask { get; init; }
}

public sealed class PdfTransparencyGroupOptions
{
    public string? OptionalContentMembershipId { get; init; }
    public PdfPageBox Bounds { get; init; } = new(0, 0, 100, 100);
    public bool Isolated { get; init; } = true;
    public bool Knockout { get; init; }
    public PdfBlendingColorSpace? BlendingColorSpace { get; init; } = PdfBlendingColorSpace.DeviceRgb;
    /// <summary>When supplied, selects the blending space instead of BlendingColorSpace.</summary>
    public PdfColorSpace? ColorSpaceHandle { get; init; }
}

public sealed class PdfSoftMaskOptions
{
    public PdfSoftMaskKind Kind { get; init; } = PdfSoftMaskKind.Alpha;
    public decimal BackdropGray { get; init; }
    public decimal BackdropRed { get; init; }
    public decimal BackdropGreen { get; init; }
    public decimal BackdropBlue { get; init; }
    public ReadOnlyMemory<decimal> BackdropComponents { get; init; }
}

public sealed class PdfTransparencyGroup
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfTransparencyGroup(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
}

public sealed class PdfSoftMask
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfSoftMask(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
}

public sealed partial class PdfPageBuilder
{
    public void SetTransparency(PdfTransparencyOptions? options = null, CancellationToken cancellationToken = default)
        => owner.AppendTransparency(identity, options, cancellationToken);
    public void SetBlendingColorSpace(PdfBlendingColorSpace colorSpace, CancellationToken cancellationToken = default)
        => owner.SetPageBlendingColorSpace(identity, colorSpace, cancellationToken);
    public void SetBlendingColorSpace(PdfColorSpace space, CancellationToken cancellationToken = default)
        => owner.SetPageBlendingColorSpace(identity, space, cancellationToken);
    public void SetFillGray(decimal gray, CancellationToken cancellationToken = default)
        => owner.AppendColor(identity, VectorOperator.FillGray, gray, 0, 0, cancellationToken);
    public void SetStrokeGray(decimal gray, CancellationToken cancellationToken = default)
        => owner.AppendColor(identity, VectorOperator.StrokeGray, gray, 0, 0, cancellationToken);
    public void SetFillRgb(decimal red, decimal green, decimal blue, CancellationToken cancellationToken = default)
        => owner.AppendColor(identity, VectorOperator.FillRgb, red, green, blue, cancellationToken);
    public void SetStrokeRgb(decimal red, decimal green, decimal blue, CancellationToken cancellationToken = default)
        => owner.AppendColor(identity, VectorOperator.StrokeRgb, red, green, blue, cancellationToken);
    public void DrawTransparencyGroup(PdfTransparencyGroup group, decimal a, decimal b, decimal c, decimal d,
        decimal e, decimal f, CancellationToken cancellationToken = default)
        => owner.AppendTransparencyGroup(identity, group, a, b, c, d, e, f, cancellationToken);
}

public sealed partial class PdfTransparencyGroupBuilder
{
    private readonly PdfDocumentBuilder owner;
    private readonly object identity;
    internal PdfTransparencyGroupBuilder(PdfDocumentBuilder owner, object identity) { this.owner = owner; this.identity = identity; }
    public PdfTransparencyGroup Complete(CancellationToken cancellationToken = default)
        => owner.CompleteTransparencyGroup(identity, cancellationToken);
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
}

namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    private readonly PdfDocumentBuilder owner;
    private readonly object identity;
    internal PdfPageBuilder(PdfDocumentBuilder owner, object identity) { this.owner = owner; this.identity = identity; }
    public void DrawImage(PdfImage image, decimal x, decimal y, decimal width, decimal height, CancellationToken cancellationToken = default)
        => owner.AppendImage(identity, image, x, y, width, height, cancellationToken);
    public void DrawText(PdfFont font, string text, decimal x, decimal y, decimal fontSize, CancellationToken cancellationToken = default)
        => owner.AppendText(identity, font, text, x, y, fontSize, cancellationToken);
    public void MoveTo(decimal x, decimal y, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Move, x, y, default, cancellationToken);
    public void LineTo(decimal x, decimal y, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Line, x, y, default, cancellationToken);
    public void ClosePath(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Close, 0, 0, default, cancellationToken);
    public void Fill(PdfFillRule rule, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Fill, 0, 0, rule, cancellationToken);
    public void CurveTo(decimal x1, decimal y1, decimal x2, decimal y2, decimal x3, decimal y3, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Curve, x1, y1, default, cancellationToken, x2, y2, x3, y3);
    public void Stroke(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Stroke, 0, 0, default, cancellationToken);
    /// <summary>Sets the width of subsequent strokes in user-space units.</summary>
    public void SetLineWidth(decimal width, CancellationToken cancellationToken = default)
        => owner.AppendContent(identity, VectorOperator.SvgWidth, width, 0, default, cancellationToken);
    /// <summary>Sets the ending shape of a stroke or dash.</summary>
    public void SetLineCap(PdfLineCap cap, CancellationToken cancellationToken = default)
        => owner.AppendContent(identity, VectorOperator.SvgCap, (decimal)cap, 0, default, cancellationToken);
    /// <summary>Sets the shape where stroked segments meet.</summary>
    public void SetLineJoin(PdfLineJoin join, CancellationToken cancellationToken = default)
        => owner.AppendContent(identity, VectorOperator.SvgJoin, (decimal)join, 0, default, cancellationToken);
    /// <summary>Sets up to eight alternating dash and gap lengths and a phase in user-space units. An empty pattern restores a solid stroke.</summary>
    public void SetLineDash(ReadOnlySpan<decimal> pattern, decimal phase = 0, CancellationToken cancellationToken = default)
        => owner.AppendContent(identity, VectorOperator.SvgDash, phase, 0, default, cancellationToken, dash: pattern);
    public void SaveGraphicsState(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.SaveState, 0, 0, default, cancellationToken);
    public void RestoreGraphicsState(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.RestoreState, 0, 0, default, cancellationToken);
    public void Transform(decimal a, decimal b, decimal c, decimal d, decimal e, decimal f, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Transform, a, b, default, cancellationToken, c, d, e, f);
    public void Clip(PdfFillRule rule, CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.Clip, 0, 0, rule, cancellationToken);
    public void EndPath(CancellationToken cancellationToken = default) => owner.AppendContent(identity, VectorOperator.End, 0, 0, default, cancellationToken);
}

public enum PdfFillRule { Nonzero = 0, EvenOdd = 1 }
public enum PdfLineCap { Butt = 0, Round = 1, Square = 2 }
public enum PdfLineJoin { Miter = 0, Round = 1, Bevel = 2 }

public sealed record PdfPageSize(double Width, double Height)
{
    /// <summary>US Letter portrait, 612 by 792 PDF points.</summary>
    public static PdfPageSize Letter { get; } = new(612, 792);

    /// <summary>US Legal portrait, 612 by 1008 PDF points.</summary>
    public static PdfPageSize Legal { get; } = new(612, 1008);

    /// <summary>US Tabloid portrait, 792 by 1224 PDF points.</summary>
    public static PdfPageSize Tabloid { get; } = new(792, 1224);

    /// <summary>US Ledger landscape, 1224 by 792 PDF points.</summary>
    public static PdfPageSize Ledger { get; } = new(1224, 792);

    /// <summary>ISO A0 portrait, 2384 by 3370 PDF points.</summary>
    public static PdfPageSize A0 { get; } = new(2384, 3370);

    /// <summary>ISO A1 portrait, 1684 by 2384 PDF points.</summary>
    public static PdfPageSize A1 { get; } = new(1684, 2384);

    /// <summary>ISO A2 portrait, 1191 by 1684 PDF points.</summary>
    public static PdfPageSize A2 { get; } = new(1191, 1684);

    /// <summary>ISO A3 portrait, 842 by 1191 PDF points.</summary>
    public static PdfPageSize A3 { get; } = new(842, 1191);

    /// <summary>ISO A4 portrait, rounded to 595 by 842 whole PDF points.</summary>
    public static PdfPageSize A4 { get; } = new(595, 842);

    /// <summary>ISO A5 portrait, 420 by 595 PDF points.</summary>
    public static PdfPageSize A5 { get; } = new(420, 595);

    /// <summary>ISO A6 portrait, 298 by 420 PDF points.</summary>
    public static PdfPageSize A6 { get; } = new(298, 420);
}

public sealed record PdfSaveReport(long BytesWritten, int PageCount, bool CleanupFailed)
{
    private PdfCleartextSaveInfo? security;
    private PdfEncryptedSaveInfo? encryptedSecurity;
    /// <summary>Actual clear-output facts; absent for encrypted output and legacy caller-constructed reports.</summary>
    public PdfCleartextSaveInfo? Security
    {
        get => security;
        internal init
        {
            if (value is not null && encryptedSecurity is not null)
                throw new InvalidOperationException("Clear and encrypted output reports are mutually exclusive.");
            security = value;
        }
    }
    /// <summary>Actual encrypted-output facts; absent for clear output and legacy caller-constructed reports.</summary>
    public PdfEncryptedSaveInfo? EncryptedSecurity
    {
        get => encryptedSecurity;
        internal init
        {
            if (value is not null && security is not null)
                throw new InvalidOperationException("Clear and encrypted output reports are mutually exclusive.");
            encryptedSecurity = value;
        }
    }
    /// <summary>Null only when neither output report exists, as with the legacy public constructor.</summary>
    public bool? OutputIsEncrypted => encryptedSecurity is not null ? true : security is not null ? false : null;
    public PdfOptimizationReport? Optimization { get; internal init; }
    public PdfLossyImageOptimizationReport? LossyImages { get; internal init; }
    public PdfLinearizationReport? Linearization { get; internal init; }
}

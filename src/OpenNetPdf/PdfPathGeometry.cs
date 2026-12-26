namespace OpenNetPdf;

/// <summary>Replacement segments in local user space immediately before the selected paint operator.</summary>
/// <remarks>
/// Construction snapshots the collection. The consuming edit validates supported
/// segments, ordering, coordinate ranges and resource limits before publication.
/// Geometry does not replace the selected occurrence's paint style.
/// Supplied Close segments determine explicit closure; the original paint operator
/// retains its implicit closing semantics. Original explicit closes are replaced.
/// </remarks>
public sealed class PdfPathGeometry
{
    public IReadOnlyList<PdfPathSegment> Segments { get; }

    public PdfPathGeometry(IReadOnlyList<PdfPathSegment> Segments)
    {
        ArgumentNullException.ThrowIfNull(Segments);
        int count = Segments.Count;
        if (count < 0 || count > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(Segments));
        var snapshot = new PdfPathSegment[count];
        for (int i = 0; i < count; i++) snapshot[i] = Segments[i];
        this.Segments = Array.AsReadOnly(snapshot);
    }
}

/// <summary>A declarative path segment; consuming edits accept only the selected sealed variants.</summary>
public abstract record PdfPathSegment;

public sealed record PdfPathMoveTo(decimal X, decimal Y) : PdfPathSegment;
public sealed record PdfPathLineTo(decimal X, decimal Y) : PdfPathSegment;
public sealed record PdfPathCurveTo(decimal X1, decimal Y1, decimal X2, decimal Y2,
    decimal X3, decimal Y3) : PdfPathSegment;
public sealed record PdfPathClose() : PdfPathSegment;

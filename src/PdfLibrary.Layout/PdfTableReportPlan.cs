using System.Collections;

namespace PdfLibrary.Layout;

/// <summary>Immutable owner-bound report. Disposal releases references, never the caller's resources.</summary>
public sealed class PdfTableReportPlan : IDisposable
{
    private PdfDocumentBuilder? destination;
    private readonly PdfTableRowPlacement[] rows;
    private readonly PdfTableCellPlacement[] cells;
    private readonly PdfTableLinePlacement[] lines;
    private readonly PdfTableImagePlacement[] images;
    private readonly PdfReportBandPlacement[] bands;
    private readonly PdfReportPageNumberPlacement[] numbers;
    private readonly int pageCount;
    internal PdfTableReportOptions Options { get; }
    internal PdfDocumentBuilder Destination { get { Alive(); return destination!; } }
    public int PageCount { get { Alive(); return pageCount; } }
    public IReadOnlyList<PdfTableRowPlacement> Rows { get; }
    public IReadOnlyList<PdfTableCellPlacement> Cells { get; }
    public IReadOnlyList<PdfTableLinePlacement> Lines { get; }
    public IReadOnlyList<PdfTableImagePlacement> Images { get; }
    public IReadOnlyList<PdfReportBandPlacement> Bands { get; }
    public IReadOnlyList<PdfReportPageNumberPlacement> PageNumbers { get; }

    internal PdfTableReportPlan(PdfDocumentBuilder destination, PdfTableReportOptions options, int pageCount,
        PdfTableRowPlacement[] rows, PdfTableCellPlacement[] cells, PdfTableLinePlacement[] lines,
        PdfTableImagePlacement[] images, PdfReportBandPlacement[] bands, PdfReportPageNumberPlacement[] numbers)
    {
        this.destination = destination; Options = options; this.pageCount = pageCount;
        this.rows = rows; this.cells = cells; this.lines = lines; this.images = images; this.bands = bands; this.numbers = numbers;
        Rows = new View<PdfTableRowPlacement>(this, rows); Cells = new View<PdfTableCellPlacement>(this, cells);
        Lines = new View<PdfTableLinePlacement>(this, lines); Images = new View<PdfTableImagePlacement>(this, images);
        Bands = new View<PdfReportBandPlacement>(this, bands); PageNumbers = new View<PdfReportPageNumberPlacement>(this, numbers);
    }
    private void Alive() => ObjectDisposedException.ThrowIf(destination is null, this);
    public void Dispose()
    {
        Array.Clear(rows); Array.Clear(cells); Array.Clear(lines); Array.Clear(images); Array.Clear(bands); Array.Clear(numbers);
        destination = null;
    }
    private sealed class View<T>(PdfTableReportPlan owner, T[] values) : IReadOnlyList<T>
    {
        public int Count { get { owner.Alive(); return values.Length; } }
        public T this[int index] { get { owner.Alive(); return values[index]; } }
        public IEnumerator<T> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

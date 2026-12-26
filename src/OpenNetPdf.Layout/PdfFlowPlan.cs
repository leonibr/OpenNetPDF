using System.Collections;

namespace OpenNetPdf.Layout;

public sealed class PdfFlowPlan : IDisposable
{
    private PdfDocumentBuilder? destination;
    private PdfShapedParagraph? guard;
    private readonly PdfShapedParagraph[] shapes;
    private readonly int passes;
    private readonly PdfFlowPagePlacement[] pages;
    private readonly View<PdfFlowPagePlacement> pageView;
    private readonly View<PdfFlowTextPlacement> textView;
    private readonly View<PdfFlowImagePlacement> imageView;
    private readonly View<PdfFlowAnchorPlacement> anchorView;
    private readonly View<PdfFlowFootnotePlacement> footnoteView;
    private readonly View<PdfFlowDiagnostic> diagnosticView;
    internal PdfFlowLayoutOptions Options { get; }
    internal FlowDraw[] Commands { get; }
    internal PdfDocumentBuilder Destination { get { Alive(); return destination!; } }
    public int PageCount { get { Alive(); return pages.Length; } }
    public int LayoutPassCount { get { Alive(); return passes; } }
    public IReadOnlyList<PdfFlowPagePlacement> Pages { get { Alive(); return pageView; } }
    public IReadOnlyList<PdfFlowTextPlacement> Text { get { Alive(); return textView; } }
    public IReadOnlyList<PdfFlowImagePlacement> Images { get { Alive(); return imageView; } }
    public IReadOnlyList<PdfFlowAnchorPlacement> Anchors { get { Alive(); return anchorView; } }
    public IReadOnlyList<PdfFlowFootnotePlacement> Footnotes { get { Alive(); return footnoteView; } }
    public IReadOnlyList<PdfFlowDiagnostic> Diagnostics { get { Alive(); return diagnosticView; } }
    internal PdfFlowPlan(PdfDocumentBuilder destination, PdfFlowLayoutOptions options, int passes,
        PdfShapedParagraph guard, PdfShapedParagraph[] shapes, FlowDraw[] commands,
        PdfFlowPagePlacement[] pages, PdfFlowTextPlacement[] text, PdfFlowImagePlacement[] images,
        PdfFlowAnchorPlacement[] anchors, PdfFlowFootnotePlacement[] footnotes, PdfFlowDiagnostic[] diagnostics)
    {
        this.destination = destination; Options = options; this.passes = passes;
        this.guard = guard; this.shapes = shapes; Commands = commands; this.pages = pages;
        pageView = new(this, pages); textView = new(this, text); imageView = new(this, images);
        anchorView = new(this, anchors); footnoteView = new(this, footnotes); diagnosticView = new(this, diagnostics);
    }
    private void Alive()
    {
        ObjectDisposedException.ThrowIf(destination is null, this);
        _ = guard!.LogicalText; // Existing Core result lifetime also guards destination disposal.
    }
    public void Dispose()
    {
        if (destination is null) return;
        foreach (var shape in shapes) shape.Dispose();
        guard?.Dispose(); guard = null; destination = null;
        Array.Clear(shapes); Array.Clear(Commands); Array.Clear(pages);
        textView.Clear(); imageView.Clear(); anchorView.Clear(); footnoteView.Clear(); diagnosticView.Clear();
    }
    private sealed class View<T>(PdfFlowPlan owner, T[] data) : IReadOnlyList<T>
    {
        public int Count { get { owner.Alive(); return data.Length; } }
        public T this[int index] { get { owner.Alive(); return data[index]; } }
        internal void Clear() => Array.Clear(data);
        public IEnumerator<T> GetEnumerator() { owner.Alive(); return new Cursor(owner, data); }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        private sealed class Cursor(PdfFlowPlan owner, T[] values) : IEnumerator<T>
        {
            private int index = -1;
            public T Current
            { get { owner.Alive(); if ((uint)index >= (uint)values.Length) throw new InvalidOperationException(); return values[index]; } }
            object? IEnumerator.Current => Current;
            public bool MoveNext() { owner.Alive(); if (index < values.Length) index++; return index < values.Length; }
            public void Reset() { owner.Alive(); index = -1; }
            public void Dispose() { }
        }
    }
}

internal readonly record struct FlowDraw(PdfShapedParagraph Paragraph, int Line, int Page,
    decimal X, decimal Y, decimal Size, decimal Height);

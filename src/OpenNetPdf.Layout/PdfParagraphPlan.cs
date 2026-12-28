using System.Collections;

namespace OpenNetPdf.Layout;

/// <summary>Owned immutable layout. Dispose drops retained text, fonts and destination references.</summary>
public sealed class PdfParagraphPlan : IDisposable
{
    private PdfDocumentBuilder? destination;
    private PdfParagraphLine?[]? lines;
    private string[]? normalized;
    private readonly int lineCount, pageCount;
    private readonly LineView lineView;
    private readonly TextView textView;
    internal PdfParagraphLayoutOptions Options { get; }
    internal PdfParagraphPlan(PdfDocumentBuilder destination, PdfParagraphLayoutOptions options,
        PdfParagraphLine?[] lines, int lineCount, string[] normalized, int pageCount)
    {
        this.destination = destination; Options = options; this.lines = lines; this.lineCount = lineCount;
        this.normalized = normalized; this.pageCount = pageCount; lineView = new(this); textView = new(this);
    }
    internal PdfDocumentBuilder Destination { get { Alive(); return destination!; } }
    public int PageCount { get { Alive(); return pageCount; } }
    public IReadOnlyList<PdfParagraphLine> Lines { get { Alive(); return lineView; } }
    public IReadOnlyList<string> NormalizedParagraphs { get { Alive(); return textView; } }
    private void Alive() => ObjectDisposedException.ThrowIf(destination is null, this);
    public void Dispose()
    {
        if (lines is not null) Array.Clear(lines);
        if (normalized is not null) Array.Clear(normalized);
        lines = null; normalized = null; destination = null;
    }
    private sealed class LineView(PdfParagraphPlan plan) : IReadOnlyList<PdfParagraphLine>
    {
        public int Count { get { plan.Alive(); return plan.lineCount; } }
        public PdfParagraphLine this[int index] { get { plan.Alive(); if ((uint)index >= (uint)plan.lineCount) throw new ArgumentOutOfRangeException(nameof(index)); return plan.lines![index]!; } }
        public IEnumerator<PdfParagraphLine> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    private sealed class TextView(PdfParagraphPlan plan) : IReadOnlyList<string>
    {
        public int Count { get { plan.Alive(); return plan.normalized!.Length; } }
        public string this[int index] { get { plan.Alive(); return plan.normalized![index]; } }
        public IEnumerator<string> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

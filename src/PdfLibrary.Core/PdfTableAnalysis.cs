namespace PdfLibrary;

public enum PdfTableIssueKind
{
    MissingGeometry = 0, UnsupportedOrientation = 1, AmbiguousColumn = 2,
    MissingCell = 3, OverlappingCells = 4, IrregularRows = 5, PossibleSpanningCell = 6
}

public sealed class PdfTableAnalysisOptions
{
    public double BaselineAngleToleranceDegrees { get; init; } = 5;
    public double CellGapRatio { get; init; } = 1;
    public double ColumnAlignmentRatio { get; init; } = 0.5;
    public double RowGapRatio { get; init; } = 3;
    public int MinRows { get; init; } = 2;
    public int MinColumns { get; init; } = 2;
    public int MaxTables { get; init; } = 1_000;
    public int MaxRows { get; init; } = 10_000;
    public int MaxColumns { get; init; } = 256;
    public int MaxCells { get; init; } = 100_000;
    public int MaxIssues { get; init; } = 10_000;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 33_554_432;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>Metric-alignment candidates, with explicit ambiguity; not recovered table semantics.</summary>
public sealed class PdfTableAnalysis
{
    public PdfTextLayout Source { get; }
    public string AlgorithmVersion => "table-candidates-v1";
    public bool IsHeuristic => true;
    public IReadOnlyList<PdfTableCandidate> Tables { get; }
    public IReadOnlyList<PdfTableIssue> Issues { get; }
    public IReadOnlyList<int> UnassignedFragmentIndices { get; }
    internal PdfTableAnalysis(PdfTextLayout source, PdfTableCandidate[] tables, PdfTableIssue[] issues, int[] unassigned)
        => (Source, Tables, Issues, UnassignedFragmentIndices)
            = (source, Array.AsReadOnly(tables), Array.AsReadOnly(issues), Array.AsReadOnly(unassigned));
}

public sealed class PdfTableCandidate
{
    public int Index { get; }
    public int RowCount { get; }
    public int ColumnCount { get; }
    public IReadOnlyList<int> LineIndices { get; }
    public IReadOnlyList<double> ColumnAnchors { get; }
    public IReadOnlyList<PdfTableCell> Cells { get; }
    public PdfPageBox Bounds { get; }
    internal PdfTableCandidate(int index, int rows, int columns, int[] lines, double[] anchors, PdfTableCell[] cells, PdfPageBox bounds)
        => (Index, RowCount, ColumnCount, LineIndices, ColumnAnchors, Cells, Bounds)
            = (index, rows, columns, Array.AsReadOnly(lines), Array.AsReadOnly(anchors), Array.AsReadOnly(cells), bounds);
}

public sealed class PdfTableCell
{
    public int RowIndex { get; }
    public int ColumnIndex { get; }
    public string Text { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    public IReadOnlyList<PdfTextSourceSpan> SourceSpans { get; }
    public IReadOnlyList<int> GlyphIndices { get; }
    public PdfPageBox? Bounds { get; }
    internal PdfTableCell(int row, int column, string text, int[] fragments, PdfTextSourceSpan[] spans, int[] glyphs, PdfPageBox? bounds)
        => (RowIndex, ColumnIndex, Text, FragmentIndices, SourceSpans, GlyphIndices, Bounds)
            = (row, column, text, Array.AsReadOnly(fragments), Array.AsReadOnly(spans), Array.AsReadOnly(glyphs), bounds);
}

public sealed class PdfTableIssue
{
    public PdfTableIssueKind Kind { get; }
    public int? TableIndex { get; }
    public IReadOnlyList<int> FragmentIndices { get; }
    internal PdfTableIssue(PdfTableIssueKind kind, int? table, int[] fragments)
        => (Kind, TableIndex, FragmentIndices) = (kind, table, Array.AsReadOnly(fragments));
}

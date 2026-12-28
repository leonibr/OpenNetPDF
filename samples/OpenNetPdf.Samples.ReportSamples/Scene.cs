namespace OpenNetPdf.Samples.Reporting;

/// <summary>A portable native drawing scene for a report.</summary>
public sealed record ReportScene(string Title, string Author, string Subject, List<ScenePage> Pages)
{
    public Dictionary<string, string> Images { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string>? ImageNames { get; init; }
    public Dictionary<string, string> Stories { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<SceneTextStyle>> StoryStyles { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, SceneTable> Tables { get; init; } = new(StringComparer.Ordinal);
    public List<SceneFont> Fonts { get; init; } = [];
    public List<SceneMaster> Masters { get; init; } = [];
    public List<SceneGraphic> Graphics { get; init; } = [];
    public List<SceneParagraphStyle> ParagraphStyles { get; init; } = [];
    public int FirstPageNumber { get; init; } = 1;
    public string? ReadingLanguage { get; init; }
    public Dictionary<string, string>? ColorOverrides { get; init; }
}

public sealed record ScenePage(string Name, int Width, int Height, List<SceneItem> Items)
{
    public string? MasterId { get; init; }
    public string? Id { get; init; }
    public int? Bookmark { get; init; }
    public ScenePageLayout? Layout { get; init; }
    public string? BackgroundColor { get; init; }
    public List<SceneAlignmentGuide>? Guides { get; init; }
}

public sealed record SceneInsets(decimal Top, decimal Right, decimal Bottom, decimal Left)
{
    public static SceneInsets Zero { get; } = new(0, 0, 0, 0);
}

public sealed record ScenePageLayout(SceneInsets? Margins, SceneInsets? Bleed, bool CropMarks);

public sealed record SceneMaster(string Id, string Name, int Width, int Height, List<SceneItem> Items)
{
    public List<SceneAlignmentGuide>? Guides { get; init; }
}

public sealed record SceneGraphic(string Id, string Name, int Width, int Height, List<SceneItem> Items)
{
    public List<SceneAlignmentGuide>? Guides { get; init; }
}

public sealed record SceneAlignmentGuide(Guid Id, string Axis, decimal Position);

public sealed record ScenePageField(string Kind, string Alignment, string Prefix, string Suffix);

public sealed record SceneItem(string Id, string Kind, string Name, List<DrawCommand> Commands)
{
    public decimal X { get; set; }
    public decimal Y { get; set; }
    public decimal ScaleX { get; set; } = 1;
    public decimal ScaleY { get; set; } = 1;
    public decimal Rotation { get; set; }
    public bool Hidden { get; set; }
    public bool Locked { get; set; }
    public SceneTextBlock? TextBlock { get; set; }
    public SceneChart? Chart { get; set; }
    public SceneReserveStudy? ReserveStudy { get; init; }
    public SceneLeafSpecimen? LeafSpecimen { get; init; }
    public SceneFigure? Figure { get; set; }
    public SceneTableFrame? TableFrame { get; set; }
    public SceneCrop? Crop { get; set; }
    public SceneTextWrap? TextWrap { get; init; }
    public SceneVector? Vector { get; set; }
    public ScenePageField? PageField { get; set; }
    public string? MasterLayer { get; set; }
    public SceneLink? Link { get; init; }
    public string? GraphicId { get; init; }
    public int? SourceHeight { get; init; }
    public Guid? DispatchTotalSource { get; init; }
    public SceneShadow? Shadow { get; init; }
    public SceneShadowRaster? ShadowRaster { get; init; }
    public List<SceneItem>? Children { get; set; }
    public decimal[]? Basis { get; set; }
    public SceneReadingTag? Reading { get; init; }
    public List<List<SceneReadingCell>>? TableReading { get; init; }
}

public sealed record SceneReadingTag(int Order, string Role, string? Alt);
public sealed record SceneReadingCell(List<int> Commands, string? Scope, string? Label, int? Span, string? SourceLayer);

public sealed record SceneShadow(decimal X, decimal Y, decimal Blur, decimal Opacity, string Color);

public sealed record SceneShadowRaster(decimal X, decimal Y, decimal Width, decimal Height, string Data);

public sealed record SceneLink(decimal X, decimal Y, decimal Width, decimal Height, string? Target);

public sealed record DrawCommand(string Op, decimal[] Values, string? Text = null);


public sealed record SceneTextBlock(string Text, decimal X, decimal Baseline, decimal Width, decimal Size,
    decimal Leading, int Font, int Color)
{
    public decimal? Height { get; set; }
    public SceneTextColumns? Columns { get; init; }
    public bool? FixedLeading { get; init; }
    public bool? GlyphFallback { get; init; }
    public string? Alignment { get; set; }
    public string? Thread { get; set; }
    public int Order { get; set; }
    public int Overflow { get; set; }
    public string? Binding { get; set; }
    public Guid? DispatchSource { get; set; }
    public Guid? ReserveSource { get; set; }
    public Guid? SpecimenSource { get; set; }
    public Guid? LeafTrialId { get; init; }
    public List<SceneTextStyle>? Styles { get; init; }
    public SceneDataText? DataText { get; init; }
    public string? ParagraphStyleId { get; init; }
    public SceneParagraphOverrides? StyleOverrides { get; init; }
}

public sealed record SceneDataText(string Source, List<SceneDataField> Fields, List<SceneTextStyle>? Styles);
public sealed record SceneDataField(int Id, string TableId, string? LabelColumn, string ValueColumn,
    string? RowLabel, string Kind, string? OtherRow)
{
    public string? SubtractColumn { get; init; }
    public SceneDataComparison? Comparison { get; init; }
    public SceneDataExtreme? Extreme { get; init; }
}
public sealed record SceneDataComparison(string Against, string Less, string Equal, string Greater);
public sealed record SceneDataExtreme(string ByColumn, string Direction, string? TieText, SceneDataSecondRank? Also);
public sealed record SceneDataSecondRank(string ByColumn, string Direction, string OtherwiseText);
public sealed record SceneTextColumns(int Count, decimal Gutter, bool Balance);

public sealed record SceneParagraphStyle(string Id, string Name, int Font, decimal Size, decimal Leading,
    string Alignment, int Color);

public sealed record SceneParagraphOverrides(int? Font, decimal? Size, decimal? Leading, string? Alignment, int? Color);

public sealed record SceneTextStyle(int Start, int End, int? Font, int? Color, decimal? Scale);

public sealed record SceneReserveStudy(Guid? Id, Guid? DispatchSource, string[] Labels, int[] Shortfalls,
    SceneReserveOption[] Options, int TrialIndex)
{
    public SceneReserveTerms? Terms { get; init; }
    public SceneReserveBinding? TableBinding { get; init; }
}

public sealed record SceneReserveTerms(int CalmEvenings, int ShortfallCharge, int ReviewThreshold, int Days, string Starts);
public sealed record SceneReserveBinding(string TableId, string Category, List<SceneChartSeries> Series,
    int First, int Limit, string Unit);

public sealed record SceneLeafSpecimen(int Bay, decimal LengthCm, decimal Scorches, Guid? ResultsSource)
{
    public bool ScorchLinked { get; init; } = true;
    public SceneSpecimenOrigin? Origin { get; init; }
    public string? Label { get; init; }
    public string? Color { get; init; }
    public SceneSpecimenBinding? TableBinding { get; init; }
}

public sealed record SceneSpecimenOrigin(decimal X, decimal Y);
public sealed record SceneSpecimenBinding(string TableId, string LabelColumn, string LengthColumn,
    string ScorchColumn, string RowLabel);

public sealed record SceneReserveOption(int Power, int Energy, int Lease);

public sealed record SceneChart(string Title, string Style, decimal X, decimal Y, decimal Width, decimal Height,
    string Accent, List<SceneChartRow> Rows)
{
    public string? Axis { get; init; }
    public string? Unit { get; init; }
    public SceneChartBinding? Binding { get; init; }
    public SceneChartSnapshot? Snapshot { get; init; }
    public SceneMarkStyle? Marks { get; init; }
    public SceneMarkTable? MarkTable { get; init; }
    public SceneLineStyle? LineStyle { get; init; }
    public Guid? DispatchSource { get; init; }
}

public sealed record SceneLineStyle(string? Background, string? Ink, bool? EndLabels, int? GridIntervals,
    SceneLineHighlight? Highlight, SceneLineBand? Band)
{
    public string? GridColor { get; init; }
    public string? Marker { get; init; }
    public decimal? MarkerSize { get; init; }
    public decimal? LineWidth { get; init; }
    public SceneLineLabels? Labels { get; init; }
}
public sealed record SceneLineLabels(string? AxisFont, decimal? AxisSize, decimal? ValueGap, string? EndFont,
    decimal? EndSize, decimal? EndGap, decimal? EndBaseline, decimal? ReadingSize);

public sealed record SceneLineHighlight(string From, string To, string Label, string Color, decimal Opacity, bool Values)
{
    public string? Edges { get; init; }
    public decimal? Padding { get; init; }
    public decimal? ExtendTop { get; init; }
    public string? CaptionPosition { get; init; }
    public List<SceneReadingLabel>? Readings { get; init; }
}
public sealed record SceneReadingLabel(string Series, string Position, decimal? Distance, string? Color);
public sealed record SceneLineBand(string First, string Second, string Color, decimal Opacity);

public sealed record SceneMarkStyle(decimal Pitch, decimal Thickness, decimal Gap,
    string Ink, bool Aside, string Note, string? TotalSuffix)
{
    public decimal? ValuePerMark { get; init; }
    public string? Background { get; init; }
    public SceneMarkPlot? Plot { get; init; }
    public SceneTotalPrint? TotalPrint { get; init; }
}

public sealed record SceneMarkPlot(bool FixedSpacing, string Guides, decimal? LeftInset, decimal? RightInset);
public sealed record SceneTotalPrint(decimal? NumberSize, decimal? CaptionSize, decimal? CaptionGap);

public sealed record SceneMarkTable(bool Heading, List<SceneMarkTableRow> Rows, SceneMarkPeak? Peak, SceneMarkTablePrint? Print);
public sealed record SceneMarkTableRow(string Column, string? SubtractColumn, string Label, string Color, bool? Bold);
public sealed record SceneMarkPeak(string Column, string Suffix, decimal? Size);
public sealed record SceneMarkTablePrint(string? ColumnHeading, decimal? CategorySize, decimal? LabelSize, decimal? ValueSize,
    decimal? RowLeading, decimal? RuleWidth, string? RuleColor, decimal? FooterGap, string? Ink);

public sealed record SceneChartBinding(string TableId, string Category, List<SceneChartSeries> Series, int First, int Limit);
public sealed record SceneChartSeries(string Column, string Color)
{
    public string? Label { get; init; }
    public string? SubtractColumn { get; init; }
    public decimal? Multiplier { get; init; }
    public bool? FloorAtZero { get; init; }
}
public sealed record SceneChartSnapshot(List<string> Labels, List<SceneChartSnapshotSeries> Series)
{
    public List<SceneChartSnapshotSeries>? TableRows { get; init; }
    public int? MarkPeakSeries { get; init; }
}
public sealed record SceneChartSnapshotSeries(string Name, string Color, List<decimal?> Values);

public sealed record SceneChartRow(string Label, decimal Value);


public sealed record SceneFigure(string Type, string[] Labels, string[] Columns, decimal[][] Data)
{
    public bool Linked { get; init; }
    public Guid? DispatchId { get; init; }
    public Guid? LeafResultsId { get; init; }
    public Guid? LeafTrialId { get; init; }
}


public sealed record SceneTextWrap(string Mode, decimal Gap);

public sealed record SceneCrop(decimal[] Frame, decimal Aspect, string Fit, decimal Zoom,
    decimal FocusX, decimal FocusY, string Mask, List<DrawCommand> Outline)
{
    public decimal[]? Placement { get; init; }
}


public sealed record SceneTable(string Name, List<SceneTableColumn> Columns, List<List<string>> Rows,
    decimal FontSize, decimal Padding, decimal RowHeight, string HeaderFill, string HeaderText, bool Stripe);

public sealed record SceneTableColumn(string Label, decimal Weight, string Align)
{
    public string? Id { get; init; }
    public SceneColumnCalculation? Calculation { get; init; }
}

public sealed record SceneColumnCalculation(string Kind)
{
    public string? Numerator { get; init; }
    public string? Denominator { get; init; }
    public decimal? Factor { get; init; }
    public int? Precision { get; init; }
    public string? TableId { get; init; }
    public string? LabelColumn { get; init; }
    public string? KeyColumn { get; init; }
    public string? ValueColumn { get; init; }
}

public sealed record SceneTableFrame(string TableId, decimal X, decimal Y, decimal Width, decimal Height)
{
    public int Order { get; set; }
    public int First { get; set; }
    public int End { get; set; }
    public int Overflow { get; set; }
}


public sealed record SceneFont(string Id, string Name, string Data);


public sealed record SceneVector(List<SceneAnchor> Points, bool Closed, string Color)
{
    public decimal? Opacity { get; init; }
    public SceneGradient? Gradient { get; init; }
    public SceneStackedFade? Fade { get; init; }
    public SceneStroke? Stroke { get; init; }
    public bool? NoFill { get; init; }
}

public sealed record SceneStroke(string Color, decimal Width, decimal Opacity, string Pattern, string Cap, string Join)
{
    public decimal? EndWidth { get; init; }
}
public sealed record SceneGradient(decimal Angle, List<SceneGradientStop> Stops);
public sealed record SceneGradientStop(decimal Offset, string Color);
public sealed record SceneStackedFade(decimal Angle, decimal Extent, int Layers, decimal Opacity, string Darkest);
public sealed record SceneAnchor(decimal X, decimal Y, ScenePoint? Incoming, ScenePoint? Outgoing);
public sealed record ScenePoint(decimal X, decimal Y);

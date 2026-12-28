namespace OpenNetPdf.Layout;

public static class PdfParagraphLayout
{
    public static PdfParagraphPlan Plan(PdfDocumentBuilder destination, IReadOnlyList<PdfParagraph> paragraphs,
        PdfParagraphLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(paragraphs);
        var o = Snapshot(options ?? new());
        var budget = new LayoutBudget(o, cancellationToken, "PlanParagraphs");
        budget.Storage(2048);
        var count = paragraphs.Count;
        budget.Cap(count, o.MaxParagraphs, "MaxParagraphs");
        budget.Storage(checked(64L + 16L * count));
        var input = new PdfParagraph[count];
        var normalized = new string[count];
        PdfParagraphLine?[]? lines = null;
        try
        {
            long units = 0;
            for (var p = 0; p < count; p++)
            {
                budget.Work();
                var paragraph = paragraphs[p] ?? throw new ArgumentException("Null paragraph.", nameof(paragraphs));
                ArgumentNullException.ThrowIfNull(paragraph.Text); ArgumentNullException.ThrowIfNull(paragraph.Style);
                var s = paragraph.Style;
                ArgumentNullException.ThrowIfNull(s.Font);
                Scalar(s.FontSize, nameof(s.FontSize), true); Scalar(s.LineHeight, nameof(s.LineHeight), true);
                Scalar(s.SpaceBefore, nameof(s.SpaceBefore)); Scalar(s.SpaceAfter, nameof(s.SpaceAfter));
                if (s.FontSize > 1_000_000m) throw new ArgumentOutOfRangeException(nameof(s.FontSize));
                units = checked(units + paragraph.Text.Length);
                budget.Cap(units, o.MaxInputCodeUnits, "MaxInputCodeUnits");
                budget.Storage(checked(256L + 2L * paragraph.Text.Length));
                var chars = new char[paragraph.Text.Length];
                for (var i = 0; i < chars.Length; i++) { budget.Work(); chars[i] = paragraph.Text[i]; }
                budget.Storage(checked(32L + 2L * chars.Length));
                input[p] = new(new string(chars), new() { Font = s.Font, FontSize = s.FontSize,
                    LineHeight = s.LineHeight, SpaceBefore = s.SpaceBefore, SpaceAfter = s.SpaceAfter });
            }
            var capacity = (int)Math.Min(o.MaxLines, Math.Min(int.MaxValue, checked(units + count)));
            budget.Storage(checked(32L + 8L * capacity));
            lines = new PdfParagraphLine?[capacity];
            var lineCount = 0; var pageCount = 0; var attempts = 0;
            var pageWidth = (decimal)o.PageSize.Width; var pageHeight = (decimal)o.PageSize.Height;
            if (o.MarginLeft >= pageWidth || o.MarginRight >= pageWidth - o.MarginLeft ||
                o.MarginTop >= pageHeight || o.MarginBottom >= pageHeight - o.MarginTop)
                throw new PdfParagraphLayoutException("InvalidContentArea");
            var width = pageWidth - o.MarginLeft - o.MarginRight;
            var height = pageHeight - o.MarginTop - o.MarginBottom;
            decimal used = 0;
            for (var p = 0; p < count; p++)
            {
                budget.Work(); var paragraph = input[p]; var text = paragraph.Text; var style = paragraph.Style;
                budget.Storage(256);
                var vertical = destination.MeasureText(style.Font, "", style.FontSize, cancellationToken);
                if (style.LineHeight < vertical.Ascent - vertical.Descent || style.LineHeight > height)
                    throw new PdfParagraphLayoutException("LineTooTall", p, 0);
                decimal space = 0; var spaceMeasured = false;
                budget.Storage(checked(64L + 4L * text.Length));
                var painted = new char[text.Length]; var logical = new char[text.Length];
                var logicalLength = 0; var hardIndex = 0; var wordIndex = 0;
                var hardStart = 0; var firstLine = true;
                while (true)
                {
                    var end = hardStart;
                    while (end < text.Length && text[end] is not '\r' and not '\n') { budget.Work(); end++; }
                    var at = hardStart; var paintedLength = 0; decimal advance = 0;
                    var rangeStart = hardStart; var rangeEnd = hardStart; var hasWord = false; var hardHasWord = false;
                    while (at < end)
                    {
                        budget.Work();
                        if (text[at] == ' ') { at++; continue; }
                        var wordStart = at;
                        while (at < end && text[at] != ' ') { budget.Work(); at++; }
                        var length = at - wordStart;
                        budget.Storage(checked(32L + 2L * length));
                        var word = text.Substring(wordStart, length);
                        budget.Work(length);
                        PdfTextMeasurement measured;
                        budget.Storage(256);
                        try { measured = destination.MeasureText(style.Font, word, style.FontSize, cancellationToken); }
                        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.Operation == "MeasureText" && error.LimitName == "MaxTextCodeUnitsPerRun")
                        {
                            decimal sum = 0;
                            for (var c = 0; c < word.Length; c++)
                            {
                                budget.Work(); budget.Storage(288);
                                sum = checked(sum + destination.MeasureText(style.Font, word[c].ToString(), style.FontSize, cancellationToken).Advance);
                            }
                            measured = new(sum, vertical.Ascent, vertical.Descent);
                        }
                        if (measured.Advance > width) throw new PdfParagraphLayoutException("WordTooWide", p, wordStart, wordIndex);
                        if (hasWord && !spaceMeasured)
                        {
                            budget.Work(); budget.Storage(256);
                            space = destination.MeasureText(style.Font, " ", style.FontSize, cancellationToken).Advance;
                            spaceMeasured = true;
                        }
                        if (hasWord && checked(advance + space + measured.Advance) > width)
                        { Place(); paintedLength = 0; advance = 0; hasWord = false; }
                        if (hasWord) { painted[paintedLength++] = ' '; advance = checked(advance + space); }
                        else rangeStart = wordStart;
                        if (hardHasWord) logical[logicalLength++] = ' ';
                        for (var c = 0; c < word.Length; c++) { budget.Work(); painted[paintedLength++] = word[c]; logical[logicalLength++] = word[c]; }
                        advance = checked(advance + measured.Advance); rangeEnd = at;
                        hasWord = hardHasWord = true; wordIndex++;
                    }
                    Place();
                    if (end == text.Length) break;
                    budget.Work(); logical[logicalLength++] = '\n';
                    hardStart = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
                    hardIndex++;

                    void Place()
                    {
                        Attempt();
                        if (pageCount == 0) NewPage();
                        var before = firstLine && used != 0 ? style.SpaceBefore : 0;
                        if (style.LineHeight > height - used || before > height - used - style.LineHeight)
                        { NewPage(); Attempt(); before = 0; }
                        used = checked(used + before);
                        budget.Cap((long)lineCount + 1, o.MaxLines, "MaxLines");
                        budget.Storage(checked(256L + 2L * paintedLength)); budget.Work(paintedLength);
                        var rendered = new string(painted, 0, paintedLength);
                        var baseline = decimal.Round((decimal)o.PageSize.Height - o.MarginTop - used - vertical.Ascent, 6, MidpointRounding.ToEven);
                        lines[lineCount++] = new(p, hardIndex, pageCount - 1, rangeStart, rangeEnd - rangeStart,
                            rendered, o.MarginLeft, baseline, advance, style.LineHeight, style);
                        used = checked(used + style.LineHeight); firstLine = false;
                    }
                }
                used += Math.Min(style.SpaceAfter, height - used);
                budget.Storage(checked(32L + 2L * logicalLength)); budget.Work(logicalLength);
                normalized[p] = new string(logical, 0, logicalLength);
            }
            budget.Work(); budget.Storage(512);
            var result = new PdfParagraphPlan(destination, o, lines, lineCount, normalized, pageCount);
            lines = null; normalized = []; return result;

            void Attempt() { budget.Work(); budget.Cap((long)attempts + 1, o.MaxLayoutAttempts, "MaxLayoutAttempts"); attempts++; }
            void NewPage() { budget.Work(); budget.Cap((long)pageCount + 1, o.MaxPages, "MaxPages"); budget.Storage(64); pageCount++; used = 0; }
        }
        finally { Array.Clear(input); if (lines is not null) Array.Clear(lines); Array.Clear(normalized); }
    }

    public static void Emit(PdfParagraphPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var destination = plan.Destination;
        var o = plan.Options; var budget = new LayoutBudget(o, cancellationToken, "EmitParagraphs");
        budget.Storage(2048);
        var lines = plan.Lines; var currentPage = -1; PdfPageBuilder? page = null;
        foreach (var line in lines)
        {
            budget.Work();
            // Also checks affinity and liveness for empty lines, without a Core mutation.
            budget.Storage(256); destination.MeasureText(line.Style.Font, "", line.Style.FontSize, cancellationToken);
            if (line.PageIndex != currentPage)
            { budget.Work(); page = destination.AddPage(o.PageSize); currentPage = line.PageIndex; }
            if (line.Text.Length != 0)
            { budget.Work(line.Text.Length); page!.DrawText(line.Style.Font, line.Text, line.X, line.BaselineY, line.Style.FontSize, cancellationToken); }
        }
        budget.Check();
    }

    private static void Scalar(decimal value, string name, bool positive = false)
    { if (value < 0 || positive && value == 0 || decimal.Round(value, 6) != value) throw new ArgumentOutOfRangeException(name); }
    private static PdfParagraphLayoutOptions Snapshot(PdfParagraphLayoutOptions o)
    {
        ArgumentNullException.ThrowIfNull(o.PageSize);
        if (!double.IsFinite(o.PageSize.Width) || !double.IsFinite(o.PageSize.Height) || o.PageSize.Width is < 1 or > 14400 || o.PageSize.Height is < 1 or > 14400 ||
            o.PageSize.Width != Math.Truncate(o.PageSize.Width) || o.PageSize.Height != Math.Truncate(o.PageSize.Height)) throw new ArgumentOutOfRangeException(nameof(o.PageSize));
        Scalar(o.MarginLeft, nameof(o.MarginLeft)); Scalar(o.MarginRight, nameof(o.MarginRight)); Scalar(o.MarginTop, nameof(o.MarginTop)); Scalar(o.MarginBottom, nameof(o.MarginBottom));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxInputCodeUnits); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxParagraphs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxLines); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxPages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxLayoutAttempts); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxWork);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxAccountedStorageBytes);
        if (o.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(o.Deadline));
        return new() { PageSize = new(o.PageSize.Width, o.PageSize.Height), MarginLeft = o.MarginLeft, MarginRight = o.MarginRight,
            MarginTop = o.MarginTop, MarginBottom = o.MarginBottom, MaxInputCodeUnits = o.MaxInputCodeUnits, MaxParagraphs = o.MaxParagraphs,
            MaxLines = o.MaxLines, MaxPages = o.MaxPages, MaxLayoutAttempts = o.MaxLayoutAttempts, MaxWork = o.MaxWork,
            MaxAccountedStorageBytes = o.MaxAccountedStorageBytes, Deadline = o.Deadline };
    }
}

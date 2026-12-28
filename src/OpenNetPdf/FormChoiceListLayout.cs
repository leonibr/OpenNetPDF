namespace OpenNetPdf;

internal readonly record struct FormChoiceRowPlacement(int OptionIndex, decimal Top, decimal Bottom,
    decimal Baseline, bool Selected, bool Partial);

internal sealed class FormChoiceListLayoutResult : IDisposable
{
    private ParagraphShapingResult? shaped;
    private FormChoiceRowPlacement[]? rows;
    private FormTextGlyphPlacement[]? glyphs;
    private FormTextLayoutBudget? budget;
    private readonly long storage;
    internal readonly decimal FontSize, RowHeight;
    internal readonly bool OffscreenSelection;
    internal ParagraphShapingResult Shaped => shaped ?? throw new ObjectDisposedException(nameof(FormChoiceListLayoutResult));
    internal ReadOnlySpan<FormChoiceRowPlacement> Rows => rows ?? throw new ObjectDisposedException(nameof(FormChoiceListLayoutResult));
    internal ReadOnlySpan<FormTextGlyphPlacement> Glyphs => glyphs ?? throw new ObjectDisposedException(nameof(FormChoiceListLayoutResult));
    internal FormChoiceListLayoutResult(ParagraphShapingResult shaped, FormChoiceRowPlacement[] rows,
        FormTextGlyphPlacement[] glyphs, decimal size, decimal rowHeight, bool offscreen, FormTextLayoutBudget budget, long storage)
    { this.shaped = shaped; this.rows = rows; this.glyphs = glyphs; FontSize = size; RowHeight = rowHeight; OffscreenSelection = offscreen; this.budget = budget; this.storage = storage; }
    public void Dispose()
    {
        if (shaped is null) return;
        try { shaped.Dispose(); }
        finally { shaped = null; rows = null; glyphs = null; budget!.Release(storage); budget = null; }
    }
}

internal static class FormChoiceListLayout
{
    // Text is the complete, unchanged Opt.DisplayText sequence joined with LF.
    // The caller has validated labels and owns the font/style/span snapshots.
    // Positions are in the positive inner box. Publication must add padding/MK
    // and native inverse mapping, paint row backgrounds, and clip partial rows.
    internal static FormChoiceListLayoutResult Plan(string text, int optionCount, int[] selected, int topIndex,
        ParagraphShapingFont[] fonts, ParagraphShapingStyle[] styles, ParagraphShapingSettings settings,
        decimal width, decimal height, decimal size, PdfFormQuadding quadding, FormTextLayoutBudget budget,
        Func<Exception> unsupported, Func<FormTextInkBox, bool>? additionalInkFit = null)
    {
        ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(selected); ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(styles); ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(unsupported);
        if (width <= 0 || height <= 0 || size is <= 0 or > 1000) throw unsupported();
        if (optionCount < 0 || topIndex < 0 || optionCount == 0 && topIndex != 0 || optionCount != 0 && topIndex >= optionCount)
            throw new ArgumentOutOfRangeException(nameof(topIndex));
        if (quadding is < PdfFormQuadding.Left or > PdfFormQuadding.Right) throw new ArgumentOutOfRangeException(nameof(quadding));
        int separators = 0, previous = -1;
        foreach (char ch in text)
        {
            budget.Work(1); if (ch == '\n') separators++;
            else if (ch is '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029') throw unsupported();
        }
        if (optionCount == 0 ? text.Length != 0 : separators != optionCount - 1) throw new ArgumentException("Label text must match the option sequence.", nameof(text));
        foreach (int index in selected)
        { budget.Work(1); if (index <= previous || index < 0 || index >= optionCount) throw new ArgumentException("Selection must be ascending and unique.", nameof(selected)); previous = index; }
        budget.Check(); budget.Reserve(512); long storage = 512;
        ParagraphShapingResult? shaped = null;
        try
        {
            // No wrapping: mandatory LF boundaries preserve exactly one option
            // per line, including empty and terminal-empty option labels.
            var previousTrial = settings.ObserveFontTrial;
            var observed = settings with { ObserveFontTrial = () => { previousTrial?.Invoke(); budget.FontTrial(); } };
            shaped = ParagraphShaping.Compose(text, fonts, styles, [], observed,
                budget.Work, budget.Reserve, budget.Release, budget.Check);
            budget.Observe(shaped);
            if (shaped.Lines.Length != Math.Max(1, optionCount)) throw unsupported();
            decimal rowHeight = 0;
            for (int i = 0; i < optionCount; i++)
            { Metrics(i, out decimal a, out decimal d); if (a <= d) throw unsupported(); rowHeight = Math.Max(rowHeight, (a - d) * size / 1000m * 1.2m); }
            if (optionCount != 0 && rowHeight <= 0) throw unsupported();
            int visible = optionCount == 0 ? 0 : (int)Math.Min(optionCount - topIndex, decimal.Ceiling(height / rowHeight));
            int visibleGlyphs = 0;
            foreach (var run in shaped.Runs)
            { budget.Work(1); if (run.LineIndex >= topIndex && run.LineIndex < topIndex + visible) visibleGlyphs = checked(visibleGlyphs + run.GlyphCount); }
            long arrays = 192L + 80L * visible + 48L * visibleGlyphs;
            budget.Reserve(arrays); storage += arrays; budget.Work((long)visible + visibleGlyphs);
            var rows = new FormChoiceRowPlacement[visible]; var placements = new FormTextGlyphPlacement[visibleGlyphs];
            bool offscreen = false;
            foreach (int index in selected) { budget.Work(1); if (index < topIndex || index >= topIndex + visible) offscreen = true; }
            for (int i = 0; i < visible; i++)
            {
                int index = topIndex + i; Metrics(index, out decimal a, out decimal d);
                decimal top = Round(height - i * rowHeight), bottom = Round(height - (i + 1) * rowHeight);
                decimal baseline = Round(bottom + (rowHeight - (a - d) * size / 1000m) / 2 - d * size / 1000m);
                bool chosen = false; foreach (int selection in selected) { budget.Work(1); if (selection == index) chosen = true; }
                rows[i] = new(index, top, bottom, baseline, chosen, bottom < 0);
            }
            int at = 0;
            foreach (var run in shaped.Runs)
            {
                budget.Work(1); int lineIndex = run.LineIndex; var line = shaped.Lines[lineIndex];
                decimal advance = line.Advance * size / 1000m;
                if (advance < 0 || advance > width) throw unsupported();
                decimal origin = Round(quadding == PdfFormQuadding.Center ? (width - advance) / 2 : quadding == PdfFormQuadding.Right ? width - advance : 0);
                Metrics(lineIndex, out decimal a, out decimal d);
                decimal localBaseline = (rowHeight - (a - d) * size / 1000m) / 2 - d * size / 1000m;
                bool shown = lineIndex >= topIndex && lineIndex < topIndex + visible;
                for (int i = run.FirstGlyph; i < run.FirstGlyph + run.GlyphCount; i++)
                {
                    budget.Work(1); var glyph = shaped.Glyphs[i];
                    decimal x = Round(origin + glyph.X * size / 1000m), localY = Round(localBaseline + glyph.Y * size / 1000m);
                    var ink = FormTextGlyphInk.Read(fonts[glyph.FontIndex], glyph.GlyphId, budget, unsupported);
                    if (!ink.Empty)
                    {
                        budget.Work(8);
                        decimal left = x + ink.Box.Left * size / 1000m, right = x + ink.Box.Right * size / 1000m;
                        if (left < 0 || right > width || localY + ink.Box.Bottom * size / 1000m < 0 || localY + ink.Box.Top * size / 1000m > rowHeight) throw unsupported();
                        if (shown)
                        {
                            decimal y = Round(rows[lineIndex - topIndex].Baseline + glyph.Y * size / 1000m);
                            var row = rows[lineIndex - topIndex];
                            decimal rawBottom = y + ink.Box.Bottom * size / 1000m, rawTop = y + ink.Box.Top * size / 1000m;
                            if (rawTop > row.Top || rawBottom < row.Bottom || rawTop > height || !row.Partial && rawBottom < 0) throw unsupported();
                            decimal bottom = Math.Max(0, rawBottom), top = Math.Min(height, rawTop);
                            if (top > bottom && additionalInkFit is not null && !additionalInkFit(new(left, bottom, right, top))) throw unsupported();
                        }
                    }
                    if (shown) placements[at++] = new(i, lineIndex, x, Round(rows[lineIndex - topIndex].Baseline + glyph.Y * size / 1000m));
                }
            }
            if (at != placements.Length) throw new InvalidOperationException("Choice glyph placement count differs from its shaped runs.");
            budget.Check(); var result = new FormChoiceListLayoutResult(shaped, rows, placements, size, rowHeight, offscreen, budget, storage);
            shaped = null; storage = 0; return result;

            void Metrics(int lineIndex, out decimal ascent, out decimal descent)
            {
                budget.Work(1); var line = shaped!.Lines[lineIndex]; ascent = line.Ascent; descent = line.Descent;
                if (line.RunCount != 0) return;
                if (fonts.Length == 0) throw unsupported(); int style = styles.Length - 1;
                for (int i = 0; i < styles.Length; i++) { budget.Work(1); if (line.Utf16Start < styles[i].Utf16Start + styles[i].Utf16Length) { style = i; break; } }
                int font = style < 0 ? 0 : styles[style].FontDescriptorIndex;
                ascent = fonts[font].Ascent * 1000m / fonts[font].UnitsPerEm; descent = fonts[font].Descent * 1000m / fonts[font].UnitsPerEm;
            }
        }
        catch (PdfException error) when (error.Code is "UnsupportedFeature" or "ResourceLimitExceeded")
        {
            Exception translated = error.Code == "ResourceLimitExceeded" ? budget.Limit(error.LimitName ?? "MaxWork") : unsupported();
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            throw translated;
        }
        catch (OverflowException) { throw unsupported(); }
        finally { try { shaped?.Dispose(); } finally { if (storage != 0) budget.Release(storage); } }
    }
    private static decimal Round(decimal value) => decimal.Round(value, 6, MidpointRounding.AwayFromZero);
}

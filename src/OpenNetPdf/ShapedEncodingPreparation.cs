namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record ShapedCodes(TextRun Run, ushort[] Codes, ShapedCodes? Next);
    private sealed record ShapedEncoding(FontUse Use, ShapedFontEncodingPlan Plan, ShapedEncoding? Next,
        UnicodeTrueTypeValidationResult? Admission = null, FontMetrics? Metrics = null);
    private sealed record ParagraphCodes(ParagraphPaint Paint, ushort[] Codes, ParagraphCodes? Next);
    private ParagraphCodes? saveParagraphCodes;
    private ShapedCodes? saveShapedCodes;
    private ShapedEncoding? saveShapedEncodings;
    private long shapedEncodingStorage;
    private bool shapedEncodingPrepared;

    private void PrepareShapedEncodings(CancellationToken token, long started, TimeSpan deadline, ref long work, string operation)
    {
        if (shapedEncodingPrepared) return;
        var operationWork = work;
        try
        {
            for (var use = usedFonts; use is not null; use = use.Next)
            {
                Charge(1); if ((!use.Shaped && use.Font.Unicode is null) || use.Id == 0) continue;
                if (!use.Shaped)
                {
                    var unicode = use.Font.Unicode!;
                    var mapLength = CmapStart.Length + 95 * 14 + CmapEnd.Length;
                    var fixedStorage = 512 + ArrayStorage(254) + ArrayStorage(mapLength) + ArrayStorage(127, 2) + ArrayStorage(127, 16);
                    Reserve(fixedStorage + 128);
                    var fixedMap = new byte[254]; var fixedGlyphs = new ushort[127]; var fixedWidths = new decimal[127]; var unicodeBytes = new byte[mapLength];
                    var output = 0;
                    Write(CmapStart);
                    for (var code = 0; code < 127; code++)
                    {
                        Charge(1); var gid = code >= 32 ? use.Font.Metrics!.Glyphs[code - 32] : (ushort)0;
                        fixedGlyphs[code] = gid; fixedMap[2 * code] = (byte)(gid >> 8); fixedMap[2 * code + 1] = (byte)gid;
                        fixedWidths[code] = unicode.AdvanceUnits(gid) * 1000m / unicode.Facts.UnitsPerEm;
                        if (code >= 32) Write("<" + code.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + "> <" + code.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + ">\n");
                    }
                    Write(CmapEnd);
                    saveShapedEncodings = new(use, new(fixedMap, unicodeBytes, fixedGlyphs, fixedWidths, fixedStorage, Release), saveShapedEncodings);
                    continue;
                    void Write(string value) { foreach (var c in value) { Charge(1); unicodeBytes[output++] = (byte)c; } }
                }
                UnicodeTrueTypeValidationResult? admission = null;
                try
                {
                var unicodeFont = use.Font.Unicode ?? (admission = UnicodeTrueTypeValidation.Validate(use.Font.ProgramBytes,
                    use.Font.Length, use.Font.Options, operation, Charge, Reserve, Release, Check));
                using var builder = ShapedFontEncodingBuilder.Create(unicodeFont, options.MaxTextCodeUnitsPerRun,
                    int.MaxValue, options.MaxContentBytesPerStream, operation, Charge, Reserve, Release, Check);
                // Pages precede reusable groups in deterministic serialization order.
                for (var page = 0; page < pageCount; page++)
                {
                    AddContent(pages[page].Content);
                    for (var stamp = pages[page].Stamps; stamp is not null; stamp = stamp.Next)
                    { Charge(1); AddRun(stamp.ShapedRun); if (stamp.Paragraph is { } paragraph) AddParagraph(paragraph); }
                }
                for (var group = transparencyGroups; group is not null; group = group.Next)
                { Charge(1); if (group.Used) AddContent(group.Content); }
            for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { Charge(1); if (pattern.Used) AddContent(pattern.Content); }
                foreach (var appearance in FormParagraphAppearances(Charge))
                    AddParagraph(((FormParagraphAppearance)appearance.FormParagraphRecipe!).Paint);
                Reserve(128 + (use.Font.Unicode is null ? 256 : 0));
                Charge(256);
                var unicodeMetrics = use.Font.Unicode is not null ? use.Font.Metrics! : ShapedFontMetrics(use.Font, unicodeFont.Facts);
                var plan = builder.Freeze(operation, Charge, Check);
                try { saveShapedEncodings = new(use, plan, saveShapedEncodings, admission, unicodeMetrics); admission = null; }
                catch { plan.Dispose(); throw; }

                void AddContent(PageContent? content)
                {
                    for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
                    for (var i = 0; i < chunk.Count; i++)
                    {
                        Charge(1); AddRun(chunk.Commands[i].Text);
                        if (chunk.Commands[i].Paragraph is { } paragraph) AddParagraph(paragraph);
                    }
                }
                void AddRun(TextRun? run)
                {
                        if (run?.Shaped is not { } paint || !ReferenceEquals(run.Use, use)) return;
                        Reserve(128 + ArrayStorage(run.Codes.Length, 2));
                        var codes = new ushort[run.Codes.Length];
                        var clusterStorage = 2 * ArrayStorage(paint.LogicalText.Length + 1, 4);
                        Reserve(clusterStorage);
                        try
                        {
                        var difference = new int[paint.LogicalText.Length + 1];
                        var overlaps = new int[paint.LogicalText.Length + 1];
                        foreach (var glyph in paint.Glyphs)
                        {
                            Charge(1); difference[glyph.Utf16Start]++; difference[glyph.Utf16Start + glyph.Utf16Length]--;
                        }
                        var active = 0;
                        for (var unit = 0; unit < paint.LogicalText.Length; unit++)
                        { Charge(1); active += difference[unit]; overlaps[unit + 1] = overlaps[unit] + (active > 1 ? 1 : 0); }
                        for (var g = 0; g < codes.Length; g++)
                        {
                            Charge(1); var glyph = paint.Glyphs[g];
                            var single = overlaps[glyph.Utf16Start + glyph.Utf16Length] == overlaps[glyph.Utf16Start];
                            string? sequence = null; long temporary = 0;
                            try
                            {
                                if (single && glyph.Utf16Length > 0)
                                {
                                    temporary = ArrayStorage(glyph.Utf16Length + 1, 2); Reserve(temporary);
                                    Charge(glyph.Utf16Length); sequence = new string(paint.LogicalText.AsSpan(glyph.Utf16Start, glyph.Utf16Length));
                                }
                                codes[g] = builder.Add(glyph.GlyphId, sequence, operation, Charge, Check);
                            }
                            finally { if (temporary != 0) Release(temporary); }
                        }
                        Check(); saveShapedCodes = new(run, codes, saveShapedCodes);
                        }
                        finally { Release(clusterStorage); }
                }
                void AddParagraph(ParagraphPaint paint)
                {
                    ushort[]? codes = null;
                    for (var item = saveParagraphCodes; item is not null; item = item.Next)
                    { Charge(1); if (ReferenceEquals(item.Paint, paint)) { codes = item.Codes; break; } }
                    if (codes is null)
                    {
                        Reserve(128 + ArrayStorage(paint.Glyphs.Length, 2)); codes = new ushort[paint.Glyphs.Length];
                        saveParagraphCodes = new(paint, codes, saveParagraphCodes);
                    }
                    EncodeParagraphGlyphs(paint, use, builder, codes, operation, Charge, Reserve, Release, Check);
                }
                }
                finally { admission?.Dispose(); }
            }
            PrepareFormParagraphStreams(Charge, Reserve, Check);
            shapedEncodingPrepared = true;
        }
        finally { work = operationWork; }
        void Check() => CheckBoundary(token, started, deadline, operation);
        void Charge(long amount)
        {
            while (amount > 0) { Check(); var step = Math.Min(1024, amount); ChargeContentWork(step, ref operationWork, operation); amount -= step; }
        }
        void Reserve(long amount)
        {
            Check(); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation);
            liveStorage += amount; shapedEncodingStorage += amount;
        }
        void Release(long amount) { liveStorage -= amount; shapedEncodingStorage -= amount; }
    }

    private ShapedFontEncodingPlan ShapedEncodingFor(FontUse use, Action<long> charge)
    {
        for (var item = saveShapedEncodings; item is not null; item = item.Next)
        { charge(1); if (ReferenceEquals(item.Use, use)) return item.Plan; }
        throw new InvalidOperationException("A shaped font requires a frozen encoding plan.");
    }

    private UnicodeTrueTypeValidationResult ShapedAdmissionFor(FontUse use, Action<long> charge)
    {
        if (use.Font.Unicode is { } registered) return registered;
        for (var item = saveShapedEncodings; item is not null; item = item.Next)
        { charge(1); if (ReferenceEquals(item.Use, use) && item.Admission is { } admission) return admission; }
        throw new InvalidOperationException("A shaped legacy font requires Save-local Unicode admission.");
    }

    private static FontMetrics ShapedFontMetrics(PdfFont font, UnicodeTrueTypeFontFacts facts)
    {
        var original = font.Metrics!; var units = facts.UnitsPerEm;
        return new(facts.Name, original.Glyphs, original.Widths, facts.DescriptorFlags,
            facts.XMin * 1000m / units, facts.YMin * 1000m / units, facts.XMax * 1000m / units, facts.YMax * 1000m / units,
            facts.Ascent * 1000m / units, facts.Descent * 1000m / units, facts.CapHeight!.Value * 1000m / units,
            facts.ItalicAngle, facts.EstimatedStemV!.Value);
    }

    private FontMetrics ShapedMetricsFor(FontUse use, Action<long> charge)
    {
        if (use.Font.Unicode is not null) return use.Font.Metrics!;
        for (var item = saveShapedEncodings; item is not null; item = item.Next)
        { charge(1); if (ReferenceEquals(item.Use, use) && item.Metrics is { } metrics) return metrics; }
        throw new InvalidOperationException("A shaped legacy font requires frozen Unicode metrics.");
    }

    private ushort[] ShapedCodesFor(TextRun run, Action<long> charge)
    {
        for (var item = saveShapedCodes; item is not null; item = item.Next)
        { charge(1); if (ReferenceEquals(item.Run, run)) return item.Codes; }
        throw new InvalidOperationException("A shaped command requires a frozen encoding plan.");
    }

    private void ReleaseShapedEncodings()
    {
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects) obj.FormSaveStream = null;
        // Plan disposal releases through its owning Save reservation callbacks.
        for (var item = saveShapedEncodings; item is not null; item = item.Next) { item.Plan.Dispose(); item.Admission?.Dispose(); }
        saveShapedEncodings = null; saveShapedCodes = null; saveParagraphCodes = null;
        shapedEncodingPrepared = false;
        liveStorage -= shapedEncodingStorage; shapedEncodingStorage = 0;
    }

    private ushort[] ParagraphCodesFor(ParagraphPaint paint, Action<long> charge)
    {
        for (var item = saveParagraphCodes; item is not null; item = item.Next)
        { charge(1); if (ReferenceEquals(item.Paint, paint)) return item.Codes; }
        throw new InvalidOperationException("A paragraph requires a frozen encoding plan.");
    }
}

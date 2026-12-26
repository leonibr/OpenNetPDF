namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void EncodeParagraphGlyphs(ParagraphPaint paint, FontUse use, ShapedFontEncodingBuilder builder, ushort[] codes,
        string operation, Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        long storage = 2 * ArrayStorage(paint.LogicalText.Length + 1, 4); reserve(storage);
        try
        {
            var difference = new int[paint.LogicalText.Length + 1]; var overlaps = new int[paint.LogicalText.Length + 1];
            foreach (var glyph in paint.Glyphs) { work(1); difference[glyph.Utf16Start]++; difference[glyph.Utf16Start + glyph.Utf16Length]--; }
            int active = 0;
            for (int unit = 0; unit < paint.LogicalText.Length; unit++) { work(1); active += difference[unit]; overlaps[unit + 1] = overlaps[unit] + (active > 1 ? 1 : 0); }
            for (int i = 0; i < paint.Glyphs.Length; i++)
            {
                work(1); var glyph = paint.Glyphs[i]; if (!ReferenceEquals(glyph.Use, use)) continue;
                bool truthful = glyph.Utf16Length > 0 && overlaps[glyph.Utf16Start] == overlaps[glyph.Utf16Start + glyph.Utf16Length];
                long temporary = truthful ? ArrayStorage(glyph.Utf16Length + 1, 2) : 0;
                if (temporary != 0) reserve(temporary);
                try
                {
                    string? sequence = null;
                    if (truthful) { work(glyph.Utf16Length); sequence = new string(paint.LogicalText.AsSpan(glyph.Utf16Start, glyph.Utf16Length)); }
                    codes[i] = builder.Add(glyph.GlyphId, sequence, operation, work, checkpoint);
                }
                finally { if (temporary != 0) release(temporary); }
            }
        }
        finally { release(storage); }
    }

    private void PreflightFormEncodings(FormAppearanceCandidate c, FormTypographyContext typography, FontUse[] uses, List<CopiedPdfObject> reachable)
    {
        foreach (var use in uses)
        {
            c.Work(); if (!use.Shaped)
            {
                if (use.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Full)
                    RequireCapacity(options.MaxContentBytesPerStream, use.Font.Length, "MaxContentBytesPerStream", c.Operation.Name);
                continue;
            }
            var metadata = typography.Metadata(use.Font);
            using var builder = ShapedFontEncodingBuilder.Create(metadata, options.MaxTextCodeUnitsPerRun, int.MaxValue,
                options.MaxContentBytesPerStream, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
            for (int p = 0; p < pageCount; p++)
            {
                Content(pages[p].Content);
                for (var stamp = pages[p].Stamps; stamp is not null; stamp = stamp.Next)
                { c.Work(); Run(stamp.ShapedRun); if (stamp.Paragraph is { } paint) Paragraph(paint); }
            }
            for (var group = transparencyGroups; group is not null; group = group.Next) { c.Work(); if (group.Used) Content(group.Content); }
            for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { c.Work(); if (pattern.Used) Content(pattern.Content); }
            foreach (var obj in reachable) { c.Work(); if (obj.FormParagraphRecipe is FormParagraphAppearance recipe) Paragraph(recipe.Paint); }
            using var frozen = builder.Freeze(c.Operation.Name, c.Work, c.Operation.Check);
            if (use.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Full)
                RequireCapacity(options.MaxContentBytesPerStream, use.Font.Length, "MaxContentBytesPerStream", c.Operation.Name);
            if (use.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Subset)
            {
                var selected = c.Array<byte>(metadata.Facts.GlyphCount, 1); selected[0] = 1;
                try
                {
                    for (int cid = 1; cid <= frozen.CharacterCodeCount; cid++) { c.Work(); selected[frozen.Glyph((ushort)cid)] = 1; }
                    // Registered Unicode fonts share their Save subset across
                    // basic and shaped uses. Include actual retained ASCII
                    // commands too, exactly as PrepareUnicodeSubset does.
                    if (use.Font.Unicode is not null)
                    {
                        for (int page = 0; page < pageCount; page++)
                        {
                            BasicContent(pages[page].Content);
                            for (var stamp = pages[page].Stamps; stamp is not null; stamp = stamp.Next)
                            { c.Work(); BasicRun(stamp.ShapedRun); if (stamp.Paragraph is null && stamp.ShapedRun is null && stamp.Font is { } font && ReferenceEquals(font.Use.Font, use.Font)) BasicCodes(stamp.Codes); }
                        }
                        for (var group = transparencyGroups; group is not null; group = group.Next) { c.Work(); if (group.Used) BasicContent(group.Content); }
                        for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { c.Work(); if (pattern.Used) BasicContent(pattern.Content); }
                    }
                    int count = 0; foreach (byte yes in selected) { c.Work(); if (yes != 0) count++; }
                    var glyphs = c.Array<ushort>(count, sizeof(ushort));
                    try
                    {
                        for (int i = 0, at = 0; i < selected.Length; i++) { c.Work(); if (selected[i] != 0) glyphs[at++] = (ushort)i; }
                        using var subset = UnicodeTrueTypeSubsetEngine.Build(use.Font.ProgramBytes, use.Font.Length, glyphs, metadata.Facts,
                            use.Font.Options, "AAAAAA", c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
                        RequireCapacity(options.MaxContentBytesPerStream, subset.Program.Length, "MaxContentBytesPerStream", c.Operation.Name);
                    }
                    finally { c.Release(ImportArrayStorage(glyphs.Length, sizeof(ushort))); }
                    void BasicCodes(ushort[] codes) { foreach (ushort code in codes) { c.Work(); selected[use.Font.Metrics!.Glyphs[code - 32]] = 1; } }
                    void BasicRun(TextRun? run) { c.Work(); if (run is not null && run.Shaped is null && ReferenceEquals(run.Use.Font, use.Font)) BasicCodes(run.Codes); }
                    void BasicContent(PageContent? content)
                    {
                        for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
                            for (int i = 0; i < chunk.Count; i++) { c.Work(); BasicRun(chunk.Commands[i].Text); }
                    }
                }
                finally { c.Release(ImportArrayStorage(selected.Length, 1)); }
            }
            void Content(PageContent? content)
            {
                for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
                    for (int i = 0; i < chunk.Count; i++) { c.Work(); Run(chunk.Commands[i].Text); if (chunk.Commands[i].Paragraph is { } paint) Paragraph(paint); }
            }
            void Run(TextRun? run)
            {
                if (run?.Shaped is not { } shaped || !ReferenceEquals(run.Use, use)) return;
                var glyphs = c.Array<ParagraphGlyphPaint>(shaped.Glyphs.Length, 80); c.Reserve(512);
                try
                {
                    for (int i = 0; i < glyphs.Length; i++) { c.Work(); var g = shaped.Glyphs[i]; glyphs[i] = new(use, null, g.GlyphId, g.Utf16Start, g.Utf16Length, 0, 0); }
                    Paragraph(new(shaped.LogicalText, glyphs, [], run.Size, 0));
                }
                finally { c.Release(512 + ImportArrayStorage(glyphs.Length, 80)); }
            }
            void Paragraph(ParagraphPaint paint)
            {
                var codes = c.Array<ushort>(paint.Glyphs.Length, sizeof(ushort));
                try { EncodeParagraphGlyphs(paint, use, builder, codes, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check); }
                finally { c.Release(ImportArrayStorage(codes.Length, sizeof(ushort))); }
            }
        }
    }
}

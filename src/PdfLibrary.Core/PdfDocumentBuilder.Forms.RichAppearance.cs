namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record FormRichTypographyPlan(FormTypographyPlan Fonts, FormRichStylePlan Style, bool Basic);

    private PdfFormRichText? SnapshotFormFillRichText(FormAppearanceCandidate c, PdfFormRichText? supplied, string? value, bool regenerate)
    {
        if (supplied is null) return null;
        if (value is null) throw Invalid();
        c.Reserve(256); var rich = new PdfFormRichText(CopyFormFillText(c, supplied.Xml), CopyFormFillText(c, supplied.DefaultStyle));
        if (!regenerate) FormRichTextValidation.Validate(rich, options.MaxFormTextBytes, options.MaxFormDepth, 7,
            c.Reserve, c.Work, () => c.Node(), c.Unsupported, c.Malformed, name => ContentLimit(name, c.Operation.Name));
        int cursor = 0;
        FormRichTextProjection.Visit(rich.Xml, options.MaxFormTextBytes, options.MaxFormDepth, c.Reserve, c.Work, () => c.Node(), chunk =>
        {
            c.Work(chunk.Length); if (chunk.Length > value.Length - cursor || !value.AsSpan(cursor, chunk.Length).SequenceEqual(chunk.AsSpan())) throw Invalid(); cursor += chunk.Length;
        }, c.Unsupported, name => ContentLimit(name, c.Operation.Name));
        if (cursor != value.Length) throw Invalid(); return rich;
        Exception Invalid() => regenerate ? c.Unsupported() : new ArgumentException("Rich Value must equal its exact plain projection.", "updates");
    }

    private static PdfFormAppearanceStyle EffectiveFormAppearance(FormAppearanceCandidate c, PdfFormAppearanceStyle? supplied,
        PdfFormTextStyle text, string name, bool omitSpans = false)
    {
        if (supplied?.TextStyle is not null && !omitSpans) return supplied;
        c.Reserve(256); return new(name) { TextStyle = text, WidgetIndex = supplied?.WidgetIndex,
            BaseDirection = supplied?.BaseDirection ?? PdfParagraphBaseDirection.FirstStrong,
            Profile = supplied?.Profile ?? PdfParagraphTextProfile.Latin, FallbackFonts = supplied?.FallbackFonts ?? [],
            FontSpans = omitSpans ? null : supplied?.FontSpans, BoldFont = supplied?.BoldFont,
            ItalicFont = supplied?.ItalicFont, BoldItalicFont = supplied?.BoldItalicFont, RichTextFontFamily = supplied?.RichTextFontFamily };
    }

    private FormRichTypographyPlan PrepareFormRichTypography(FormAppearanceCandidate c, FormTypographyContext context,
        FormRichStylePlan style, PdfFormAppearanceStyle appearance, Func<PdfFont, bool, (FontUse Use, CopiedPdfValue Reference)> bind)
    {
        var text = appearance.TextStyle ?? throw c.Unsupported();
        var literal = style.Runs; var explicitSpans = appearance.FontSpans;
        if (explicitSpans is not null)
        {
            if (appearance.Profile != PdfParagraphTextProfile.Latin || appearance.FallbackFonts.Count != 0)
                throw new ArgumentException("Explicit rich spans conflict with the single-style profile.", "options");
            var refined = new List<FormRichStyleRun>(); c.Reserve(128); int cursor = 0, richIndex = 0;
            foreach (var span in explicitSpans)
            {
                c.Work(); if (span.Utf16Start != cursor || span.Utf16Length <= 0 || span.Utf16Length > style.Text.Length - cursor)
                    throw new ArgumentException("Rich spans must partition the projection.", "options");
                int end = cursor + span.Utf16Length;
                while (cursor < end)
                {
                    c.Work(); while (richIndex < literal.Length && cursor >= literal[richIndex].Utf16Start + literal[richIndex].Utf16Length) richIndex++;
                    if (richIndex == literal.Length || !ReferenceEquals(span.Font, literal[richIndex].Font))
                        throw new ArgumentException("Rich spans must agree with the XML-resolved face.", "options");
                    int length = Math.Min(end, literal[richIndex].Utf16Start + literal[richIndex].Utf16Length) - cursor;
                    if (refined.Count == refined.Capacity) { int capacity = checked(Math.Max(4, refined.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, 128)); refined.Capacity = capacity; }
                    refined.Add(literal[richIndex] with { Utf16Start = cursor, Utf16Length = length }); cursor += length;
                }
            }
            if (cursor != style.Text.Length) throw new ArgumentException("Rich spans must cover the projection.", "options");
            literal = c.Array<FormRichStyleRun>(refined.Count, 128); for (int i = 0; i < literal.Length; i++) { c.Work(); literal[i] = refined[i]; }
            c.Reserve(128); style = new(style.Text, literal);
        }
        bool basic = appearance.Profile == PdfParagraphTextProfile.Latin && appearance.FallbackFonts.Count == 0
            && appearance.BaseDirection != PdfParagraphBaseDirection.RightToLeft;
        foreach (char ch in style.Text) { c.Work(); if (ch is not ('\r' or '\n') && (ch is < ' ' or > '~')) basic = false; }
        foreach (var run in literal) { c.Work(); if (run.Font.Unicode is not null || run.Font.Options.EmbeddingMode != PdfFontEmbeddingMode.Full) basic = false; }
        if (explicitSpans is not null) foreach (var span in explicitSpans) { c.Work(); if (span.Profile != PdfParagraphTextProfile.Latin || span.FallbackFonts.Count != 0) basic = false; }
        var declared = new List<PdfFont>(); c.Reserve(128);
        int Index(PdfFont font)
        {
            for (int i = 0; i < declared.Count; i++) { c.Work(); if (ReferenceEquals(font, declared[i])) return i; }
            if (declared.Count == declared.Capacity) { int capacity = checked(Math.Max(4, declared.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, IntPtr.Size)); declared.Capacity = capacity; }
            declared.Add(font); return declared.Count - 1;
        }
        Index(text.Font); foreach (var run in literal) Index(run.Font);
        foreach (var face in new[] { appearance.BoldFont, appearance.ItalicFont, appearance.BoldItalicFont }) if (face is not null) Index(face);
        var spans = c.Array<ParagraphShapingStyle>(literal.Length, 32);
        for (int i = 0; i < spans.Length; i++)
        {
            c.Work(); var run = literal[i]; PdfParagraphFontSpan? supplied = null;
            if (explicitSpans is not null) foreach (var span in explicitSpans)
            { c.Work(); if (run.Utf16Start >= span.Utf16Start && run.Utf16Start < span.Utf16Start + span.Utf16Length) { supplied = span; break; } }
            var fallbacks = supplied?.FallbackFonts ?? appearance.FallbackFonts;
            var indices = c.Array<int>(fallbacks.Count, sizeof(int));
            for (int f = 0; f < indices.Length; f++)
            {
                c.Work(); if (ReferenceEquals(fallbacks[f], run.Font)) throw new ArgumentException("Rich candidates must be distinct.", "options");
                for (int j = 0; j < f; j++) { c.Work(); if (ReferenceEquals(fallbacks[f], fallbacks[j])) throw new ArgumentException("Rich candidates must be distinct.", "options"); }
                indices[f] = Index(fallbacks[f]);
            }
            spans[i] = new(run.Utf16Start, run.Utf16Length, Index(run.Font), (ParagraphShapingProfile)(supplied?.Profile ?? appearance.Profile), indices);
        }
        foreach (var font in appearance.FallbackFonts) Index(font);
        var fonts = c.Array<PdfFont>(declared.Count, IntPtr.Size); var descriptors = c.Array<ParagraphShapingFont>(declared.Count, 64);
        var uses = c.Array<FontUse>(declared.Count, IntPtr.Size); var references = c.Array<CopiedPdfValue>(declared.Count, IntPtr.Size);
        for (int i = 0; i < fonts.Length; i++)
        {
            c.Work(); fonts[i] = declared[i];
            if (basic)
            {
                if (fonts[i].Unicode is not null || fonts[i].Options.EmbeddingMode != PdfFontEmbeddingMode.Full || fonts[i].Metrics is not { } metrics
                    || metrics.Glyphs.Length != 95 || metrics.Widths.Length != 95) throw c.Unsupported();
                descriptors[i] = new(i, fonts[i].ProgramBytes, 1000, SerializedMetric(metrics.Ascent), SerializedMetric(metrics.Descent));
            }
            else { var facts = context.Metadata(fonts[i]).Facts; descriptors[i] = new(i, fonts[i].ProgramBytes, facts.UnitsPerEm, facts.Ascent, facts.Descent); }
            (uses[i], references[i]) = bind(fonts[i], !basic);
        }
        c.Reserve(512); return new(new(appearance, text, fonts, descriptors, spans, uses, references), style, basic);
    }

    private FormPlainTextAppearancePlan PlanFormRichAppearance(FormAppearanceCandidate c, FormTypographyContext context,
        FormRichTypographyPlan plan, OwnedFormWidget binding, CopiedPdfObject? native, bool replace, CancellationToken token)
    {
        decimal width = FormAppearanceDimension(binding.Info.Rectangle.Right - binding.Info.Rectangle.Left, c), height = FormAppearanceDimension(binding.Info.Rectangle.Top - binding.Info.Rectangle.Bottom, c);
        decimal innerWidth = (binding.Info.Rotation is 90 or 270 ? height : width) - 6, innerHeight = (binding.Info.Rotation is 90 or 270 ? width : height) - 6;
        var fonts = plan.Fonts; var settings = context.Settings with { Direction = (ParagraphBidiDirection)fonts.Appearance.BaseDirection };
        using var layout = PlanFormRichLayout(c, plan.Style, fonts.Descriptors, fonts.Spans, settings, context.Budget, innerWidth, innerHeight, Ink,
            FormWidgetNativeFit(c, binding.Info, native, replace), plan.Basic ? (ends, count) => ComposeFormBasicRichShape(c, plan.Style, fonts.Descriptors, fonts.Spans, settings, context.Budget, ends, count) : null);
        var resources = FormTypographyResources(c, fonts, native, replace);
        var glyphs = c.Array<ParagraphGlyphPaint>(layout.Glyphs.Length, 80); var sizes = c.Array<decimal>(glyphs.Length, 16);
        for (int i = 0; i < glyphs.Length; i++)
        {
            c.Work(); var placement = layout.Glyphs[i]; var glyph = layout.Shaped.Glyphs[placement.GlyphIndex]; var literal = layout.Style.Runs[placement.StyleIndex];
            glyphs[i] = new(fonts.Uses[glyph.FontIndex], resources.Keys[glyph.FontIndex], glyph.GlyphId, glyph.Utf16Start, glyph.Utf16Length, placement.X, placement.Y); sizes[i] = literal.Size;
        }
        c.Reserve(512); var paint = new ParagraphPaint(plan.Style.Text, glyphs, fonts.Uses, fonts.Text.FontSize,
            512L + ImportArrayStorage(glyphs.Length, 80) + ImportArrayStorage(sizes.Length, 16), sizes);
        return MaterializeFormGlyphAppearance(c, binding.Page, binding.Info, paint, resources.Resources, native, replace, token, emit =>
        {
            // Basic ASCII paints one mapped character per glyph. Its complete
            // ToUnicode map supplies the text; ActualText would require the
            // Unicode CID reader profile even for a basic CFF font.
            if (!plan.Basic) FormActualText(c, plan.Style.Text, emit);
            foreach (string fragment in EmitFormRichLayout(c, layout, placement => plan.Basic ? BasicGlyph(placement) : ParagraphCommandFragments(paint, c.Work, true, false, placement.GlyphIndex, 1))) emit(fragment);
            if (!plan.Basic) emit("EMC\n");
        }, !plan.Basic);
        IEnumerable<string> BasicGlyph(FormRichGlyphPlacement placement)
        {
            int index = placement.GlyphIndex; var glyph = paint.Glyphs[index];
            if (glyph.Utf16Length != 1 || paint.LogicalText[glyph.Utf16Start] is < ' ' or > '~') throw c.Unsupported();
            const int recording = 256 + 8192 + 512; c.Reserve(recording);
            var codes = c.Array<ushort>(1, sizeof(ushort));
            try
            {
                codes[0] = paint.LogicalText[glyph.Utf16Start];
                var run = new TextRun(glyph.Use, codes, paint.GlyphSizes![index], glyph.ResourceKey);
                var chunk = new CommandChunk(); chunk.Commands[0] = new(VectorOperator.Text, glyph.X, glyph.Y, default, 0, 0, 0, 0, run); chunk.Count = 1;
                var content = new PageContent { First = chunk, Last = chunk, Count = 1 };
                foreach (string fragment in PatternScopeAuthoredFragments(content, c.Work)) yield return fragment;
            }
            finally { c.Release(recording + ImportArrayStorage(1, sizeof(ushort))); }
        }
        FormTextGlyphBounds Ink(int fontIndex, ushort gid)
        {
            var font = fonts.Fonts[fontIndex];
            if (font.Metrics!.IsCff)
            {
                var bounds = FormCffInkBounds(c, font, token);
                for (int i = 0; i < font.Metrics.Glyphs.Length; i++) { c.Work(); if (font.Metrics.Glyphs[i] == gid) return bounds[i]; }
                throw c.Unsupported();
            }
            return FormTextGlyphInk.Read(font.ProgramBytes, plan.Basic ? 0 : fonts.Descriptors[fontIndex].UnitsPerEm, gid, c.ReferenceDepthLimit,
                context.Budget.Work, context.Budget.Reserve, context.Budget.Release, c.Unsupported, name => ContentLimit(name, c.Operation.Name));
        }
    }
}

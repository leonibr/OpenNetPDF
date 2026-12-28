using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private FormPlainTextAppearancePlan PlanFormListAppearance(FormAppearanceCandidate c, FormTypographyContext context,
        FormTypographyPlan plan, OwnedFormWidget binding, PdfListBoxFieldInfo field, FormChoiceValuePlan value,
        CopiedPdfObject? native, bool replace, CancellationToken token)
    {
        decimal width = FormAppearanceDimension(binding.Info.Rectangle.Right - binding.Info.Rectangle.Left, c);
        decimal height = FormAppearanceDimension(binding.Info.Rectangle.Top - binding.Info.Rectangle.Bottom, c);
        decimal innerWidth = (binding.Info.Rotation is 90 or 270 ? height : width) - 6, innerHeight = (binding.Info.Rotation is 90 or 270 ? width : height) - 6;
        var settings = context.Settings with { Direction = (ParagraphBidiDirection)plan.Appearance.BaseDirection };
        using var layout = FormChoiceListLayout.Plan(PrepareFormChoiceLabels(c, field.Options), field.Options.Count, value.SelectedIndexes, value.TopIndex,
            plan.Descriptors, plan.Spans, settings, innerWidth, innerHeight, SerializedMetric(plan.Text.FontSize), field.Quadding,
            context.Budget, c.Unsupported, FormWidgetNativeFit(c, binding.Info, native, replace));
        var resources = FormTypographyResources(c, plan, native, replace);
        var glyphs = c.Array<ParagraphGlyphPaint>(layout.Glyphs.Length, 80);
        var rowFirst = c.Array<int>(layout.Rows.Length, sizeof(int)); var rowCount = c.Array<int>(layout.Rows.Length, sizeof(int)); int at = 0;
        for (int r = 0; r < layout.Rows.Length; r++)
        {
            c.Work(); rowFirst[r] = at; var row = layout.Rows[r];
            foreach (int visual in layout.Shaped.VisualRunIndices)
            {
                c.Work(); var run = layout.Shaped.Runs[visual]; if (run.LineIndex != row.OptionIndex) continue;
                for (int g = run.FirstGlyph; g < run.FirstGlyph + run.GlyphCount; g++)
                {
                    c.Work(); var glyph = layout.Shaped.Glyphs[g]; bool found = false;
                    foreach (var position in layout.Glyphs)
                    {
                        c.Work(); if (position.GlyphIndex != g) continue;
                        glyphs[at++] = new(plan.Uses[glyph.FontIndex], resources.Keys[glyph.FontIndex], glyph.GlyphId,
                            glyph.Utf16Start, glyph.Utf16Length, SerializedMetric(position.X), SerializedMetric(position.Baseline)); found = true; break;
                    }
                    if (!found) throw new InvalidOperationException("A visible choice glyph lost its placement.");
                }
            }
            rowCount[r] = at - rowFirst[r];
        }
        if (at != glyphs.Length) throw new InvalidOperationException("Choice glyph order differs.");
        c.Reserve(512); var paint = new ParagraphPaint(PrepareFormChoiceLabels(c, field.Options), glyphs, plan.Uses, SerializedMetric(layout.FontSize),
            512L + ImportArrayStorage(glyphs.Length, 80));
        return MaterializeFormGlyphAppearance(c, binding.Page, binding.Info, paint, resources.Resources, native, replace, token, emit =>
        {
            int rowIndex = 0;
            FormChoiceListAppearance.Write(layout, innerWidth, innerHeight, plan.Text.Red, plan.Text.Green, plan.Text.Blue, context.Budget, emit, row =>
            {
                int r = rowIndex++; FormActualText(c, field.Options[row.OptionIndex].DisplayText, emit);
                foreach (string fragment in ParagraphCommandFragments(paint, c.Work, true, false, rowFirst[r], rowCount[r])) emit(fragment);
                emit("EMC\n");
            });
        });
    }

    private static void FormActualText(FormAppearanceCandidate c, string text, Action<string> emit)
    {
        emit("/Span << /ActualText <FEFF");
        foreach (char unit in text) { c.Work(4); emit(((ushort)unit).ToString("X4", CultureInfo.InvariantCulture)); }
        emit("> >> BDC\n");
    }
}

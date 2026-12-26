namespace OpenNetPdf.Samples.Web;

internal static partial class PatternSample
{
    private static PdfPattern ColoredCell(PdfDocumentBuilder builder, PdfFont font, PdfImage image,
        PdfTilingType type, CancellationToken token)
    {
        var maskGroup = builder.BeginTransparencyGroup(new()
        { Bounds = new PdfPageBox(0, 0, 24, 24), BlendingColorSpace = PdfBlendingColorSpace.DeviceGray }, token);
        maskGroup.SetFillGray(.65m, token);
        maskGroup.MoveTo(0, 0, token); maskGroup.LineTo(24, 0, token); maskGroup.LineTo(24, 24, token);
        maskGroup.ClosePath(token); maskGroup.Fill(PdfFillRule.Nonzero, token);
        var mask = builder.AddSoftMask(maskGroup.Complete(token), new() { Kind = PdfSoftMaskKind.Luminosity }, token);
        var group = builder.BeginTransparencyGroup(new() { Bounds = new PdfPageBox(0, 0, 24, 24) }, token);
        group.SetFillRgb(.15m, .6m, .9m, token);
        group.MoveTo(0, 0, token); group.LineTo(24, 0, token); group.LineTo(24, 24, token);
        group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
        var decoration = group.Complete(token);
        var cell = builder.BeginTilingPattern(new()
        {
            TilingType = type, Bounds = new PdfPageBox(2, 2, 24, 24),
            XStep = type == PdfTilingType.NoDistortion ? -30 : 30, YStep = 28,
            Matrix = new decimal[] { 1, .1m, 0, 1, 8, 4 }
        }, token);
        cell.DrawTransparencyGroup(decoration, 1, 0, 0, 1, 0, 0, token);
        cell.SetTransparency(new() { SoftMask = mask, NonstrokingAlpha = .8m }, token);
        cell.SetFillRgb(.95m, .2m, .15m, token); Box(cell, 6, 6, 18, 18, token);
        cell.SetTransparency(null, token);
        cell.DrawImage(image, 3, 3, 10, 10, token);
        cell.SetFillGray(0, token); cell.DrawText(font, "CELL", 3, 17, 5, token);
        return cell.Complete(token);
    }
    private static void Tiling(PdfDocumentBuilder builder, PdfFont font, PdfImage image, CancellationToken token)
    {
        var page = Page(builder, font, "Colored tiling: three spacing policies", token);
        PdfTilingType[] types = [PdfTilingType.ConstantSpacing, PdfTilingType.NoDistortion, PdfTilingType.ConstantSpacingFaster];
        for (var i = 0; i < types.Length; i++)
        {
            var pattern = ColoredCell(builder, font, image, types[i], token);
            var y = 520 - 210 * i;
            page.SetFillGray(0, token); page.DrawText(font, types[i].ToString(), 28, y + 160, 12, token);
            page.SaveGraphicsState(token); page.SetFillPattern(pattern, default, token);
            Box(page, 32, y, 330, 145, token);
            // Pattern anchoring remains parent-initial-space despite this later CTM.
            page.Transform(1, 0, 0, 1, 365, y, token);
            page.SetStrokePattern(pattern, default, token);
            page.MoveTo(5, 5, token); page.LineTo(160, 130, token); page.Stroke(token);
            page.DrawText(font, "Page pattern text", 0, 65, 12, token);
            page.RestoreGraphicsState(token);
            page.DrawText(font, "Solid restored; CELL stays decorative", 370, y + 15, 9, token);
        }
    }
    private static PdfPattern UncoloredCell(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var group = builder.BeginTransparencyGroup(new()
        { Bounds = new PdfPageBox(0, 0, 16, 16), Isolated = false, BlendingColorSpace = null }, token);
        group.MoveTo(0, 0, token); group.LineTo(14, 0, token); group.LineTo(7, 14, token);
        group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
        var shape = group.Complete(token);
        var cell = builder.BeginTilingPattern(new() { PaintType = PdfTilingPaintType.Uncolored,
            Bounds = new PdfPageBox(0, 0, 24, 24), XStep = 28, YStep = 28 }, token);
        cell.DrawTransparencyGroup(shape, 1, 0, 0, 1, 2, 2, token);
        cell.DrawText(font, "CELL", 1, 18, 5, token);
        return cell.Complete(token);
    }
    private static void Uncolored(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var pattern = UncoloredCell(builder, font, token);
        var page = Page(builder, font, "One color-free cell: Gray and RGB selections", token);
        page.SetFillPattern(pattern, new decimal[] { .3m }, token); Box(page, 32, 500, 245, 175, token);
        page.SetFillPattern(pattern, new decimal[] { .1m, .55m, .9m }, token); Box(page, 320, 500, 245, 175, token);
        page.SetStrokePattern(pattern, new decimal[] { .8m, .15m, .25m }, token);
        page.MoveTo(32, 460, token); page.LineTo(565, 390, token); page.Stroke(token);
        page.DrawText(font, "Pattern-painted page text", 32, 340, 24, token);
        page.SetFillGray(0, token);
        page.DrawText(font, "Color-free group and cell text; no ordinary image is a stencil.", 32, 270, 12, token);
        page.DrawText(font, "Use the fixed control for a color-setting refusal before append.", 32, 245, 12, token);
    }
    internal static ControlResult UncoloredColorControl(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var builder = Builder();
        var cell = builder.BeginTilingPattern(new() { PaintType = PdfTilingPaintType.Uncolored }, token);
        try { cell.SetFillRgb(1, 0, 0, token); }
        catch (InvalidOperationException)
        {
            token.ThrowIfCancellationRequested();
            return new(new { status = Status, control = "uncolored-color", outcome = "Expected color-setting recording refusal",
                note = "Only the single forbidden SetFillRgb call is caught. No output was substituted and no execution evidence is claimed in advance." }, true);
        }
        throw new InvalidOperationException("The fixed uncolored color-setting control unexpectedly succeeded.");
    }
    internal static ControlResult UncoloredDependencyControl(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); using var builder = Builder();
        var colored = builder.BeginTransparencyGroup(new() { Bounds = new PdfPageBox(0, 0, 16, 16) }, token);
        colored.SetFillRgb(1, 0, 0, token);
        colored.MoveTo(0, 0, token); colored.LineTo(16, 0, token); colored.LineTo(8, 16, token);
        colored.ClosePath(token); colored.Fill(PdfFillRule.Nonzero, token);
        var dependency = colored.Complete(token);
        var cell = builder.BeginTilingPattern(new() { PaintType = PdfTilingPaintType.Uncolored }, token);
        try { cell.DrawTransparencyGroup(dependency, 1, 0, 0, 1, 0, 0, token); }
        catch (ArgumentException)
        {
            token.ThrowIfCancellationRequested();
            return new(new { status = Status, control = "uncolored-dependency", outcome = "Expected transitive colored-dependency refusal",
                note = "Only the single forbidden DrawTransparencyGroup call is caught. The completed colored handle is not rewritten into a color-free dependency." }, true);
        }
        throw new InvalidOperationException("The fixed uncolored colored-dependency control unexpectedly succeeded.");
    }
}

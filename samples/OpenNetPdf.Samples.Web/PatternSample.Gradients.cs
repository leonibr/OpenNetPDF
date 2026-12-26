namespace OpenNetPdf.Samples.Web;

internal static partial class PatternSample
{
    private static void GradientPair(PdfDocumentBuilder builder, PdfPageBuilder page, PdfFont font,
        PdfShading shading, decimal y, string label, CancellationToken token)
    {
        page.SetFillGray(0, token); page.DrawText(font, label, 28, y + 175, 11, token);
        page.SaveGraphicsState(token);
        page.Transform(1, 0, 0, 1, 32, y, token);
        page.MoveTo(0, 0, token); page.LineTo(240, 0, token); page.LineTo(180, 160, token);
        page.ClosePath(token); page.Clip(PdfFillRule.Nonzero, token); page.EndPath(token);
        page.PaintShading(shading, token); // current CTM; Background does not paint for direct sh
        page.RestoreGraphicsState(token);
        var pattern = builder.AddShadingPattern(shading, new decimal[] { 1, 0, 0, 1, 320, y },
            new() { NonstrokingAlpha = .8m, BlendMode = PdfBlendMode.Multiply }, token);
        page.SaveGraphicsState(token); page.SetFillPattern(pattern, default, token);
        Box(page, 320, y, 240, 160, token);
        page.RestoreGraphicsState(token);
    }
    private static void Axial(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Axial: clipped direct sh versus shading pattern", token);
        var function = Ramp(builder, token);
        for (var i = 0; i < 3; i++)
        {
            var extendStart = i != 0; var extendEnd = i == 2;
            var shading = builder.AddAxialShading(RgbBounds(), new decimal[] { 60, 80, 180, 80 }, function,
                new() { ExtendStart = extendStart, ExtendEnd = extendEnd }, token);
            GradientPair(builder, page, font, shading, 510 - i * 215,
                $"Left: direct clip; right: pattern Background; Extend {extendStart}/{extendEnd}", token);
        }
        var domains = Page(builder, font, "Two endpoint colors with nonunit native domains", token);
        PdfGradientStop[] endpoints = [new(0, new decimal[] { .1m, .2m, .8m }),
            new(1, new decimal[] { .9m, .15m, .1m })];
        var positive = builder.AddAxialGradient(RgbBounds(), new decimal[] { 20, 80, 220, 80 }, endpoints,
            new() { DomainStart = 2, DomainEnd = 5, ExtendStart = true, ExtendEnd = true }, token);
        GradientPair(builder, domains, font, positive, 490, "Two stops: Domain [2,5], child Encode [0,1]", token);
        var negative = builder.AddAxialGradient(RgbBounds(), new decimal[] { 20, 80, 220, 80 }, endpoints,
            new() { DomainStart = -2, DomainEnd = 3, ExtendEnd = true }, token);
        GradientPair(builder, domains, font, negative, 220, "Two stops: Domain [-2,3], child Encode [0,1]", token);
    }
    private static void Radial(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var function = Ramp(builder, token);
        decimal[][] circles = [[80, 80, 0, 140, 80, 75], [120, 80, 75, 120, 80, 15],
            [45, 45, 20, 170, 110, 50], [80, 80, 0, 160, 80, 0]];
        string[] titles = ["Expanding with moving center", "Concentric contracting circles", "Moving nonconcentric circles", "Both radii zero: paints nothing"];
        for (var sheet = 0; sheet < 2; sheet++)
        {
            var page = Page(builder, font, "Radial: full circle geometry, native extensions", token);
            for (var row = 0; row < 2; row++)
            {
                var index = sheet * 2 + row;
                var shading = builder.AddRadialShading(RgbBounds(), circles[index], function,
                    new() { ExtendStart = index != 0, ExtendEnd = index != 2 }, token);
                GradientPair(builder, page, font, shading, 490 - 270 * row, titles[index], token);
            }
            var transformed = builder.AddRadialShading(RgbBounds(100, 100), new decimal[] { 50, 50, 0, 50, 50, 50 },
                function, new() { ExtendEnd = true }, token);
            var pattern = builder.AddShadingPattern(transformed, new decimal[] { 1.2m, .2m, -.3m, .8m, 385, 75 }, null, token);
            page.SetFillPattern(pattern, default, token); Box(page, 350, 65, 180, 120, token);
            page.SetFillGray(0, token); page.DrawText(font, "Independent outer affine Matrix", 32, 115, 12, token);
        }
    }
    private static void Stops(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Native multistop and shared stitching functions", token);
        PdfGradientStop[] stops = [new(0, new decimal[] { .1m, .2m, .8m }),
            new(.35m, new decimal[] { .1m, .8m, .5m }), new(.7m, new decimal[] { .95m, .8m, .1m }),
            new(1, new decimal[] { .9m, .15m, .1m })];
        var axial = builder.AddAxialGradient(RgbBounds(), new decimal[] { 20, 80, 220, 80 }, stops,
            new() { DomainStart = 2, DomainEnd = 5, ExtendStart = true }, token);
        GradientPair(builder, page, font, axial, 500, "Four normalized stops mapped into Domain [2,5]", token);
        var first = Ramp(builder, token);
        var second = builder.AddExponentialFunction(new() { C0 = new decimal[] { 1, .8m, .1m },
            C1 = new decimal[] { .1m, .8m, .3m }, Exponent = 2 }, token);
        // The first child is referenced twice. Reversed Encode is legal native mapping.
        var stitch = builder.AddStitchingFunction(new() { Functions = new[] { first, second, first },
            Bounds = new decimal[] { .3m, .75m }, Encode = new decimal[] { 0, 1, 1, 0, 0, 1 } }, token);
        var radial = builder.AddRadialShading(RgbBounds(), new decimal[] { 120, 80, 0, 120, 80, 100 }, stitch,
            new() { ExtendEnd = true }, token);
        GradientPair(builder, page, font, radial, 260, "Shared child function; middle Encode [1,0]", token);
        page.DrawText(font, "Source component-function arrays are a reader/copy profile; no array authoring API.", 28, 180, 11, token);
        page.DrawText(font, "No local interpolation, sampling, color conversion or calculator evaluator.", 28, 155, 11, token);
    }
}

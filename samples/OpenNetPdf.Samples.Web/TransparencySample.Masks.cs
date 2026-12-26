namespace OpenNetPdf.Samples.Web;

internal static partial class TransparencySample
{
    private static PdfTransparencyGroup MaskSource(PdfDocumentBuilder builder, PdfFont font,
        PdfBlendingColorSpace space, CancellationToken token)
    {
        var recording = builder.BeginTransparencyGroup(new()
        { Bounds = new(0, 0, 100, 100), Isolated = true, BlendingColorSpace = space }, token);
        recording.SetFillGray(.25m, token); Box(recording, 0, 0, 50, 100, token);
        recording.SetTransparency(new() { NonstrokingAlpha = .4m }, token);
        if (space == PdfBlendingColorSpace.DeviceGray) recording.SetFillGray(.9m, token);
        else recording.SetFillRgb(.9m, .2m, .6m, token);
        Box(recording, 50, 0, 50, 100, token);
        recording.SetTransparency(null, token); recording.SetFillGray(1, token);
        recording.DrawText(font, "MASK ONLY", 5, 45, 12, token);
        return recording.Complete(token);
    }
    private static void Masks(PdfDocumentBuilder builder, PdfFont font, PdfImage image,
        bool luminosity, CancellationToken token)
    {
        foreach (var space in new[] { PdfBlendingColorSpace.DeviceGray, PdfBlendingColorSpace.DeviceRgb })
        {
            var page = Page(builder, font, $"{(luminosity ? "Luminosity" : "Alpha")} masks: {space}", space, token);
            var source = MaskSource(builder, font, space, token);
            var black = builder.AddSoftMask(source, new()
            { Kind = luminosity ? PdfSoftMaskKind.Luminosity : PdfSoftMaskKind.Alpha }, token);
            var nonblack = luminosity ? builder.AddSoftMask(source, new()
            {
                Kind = PdfSoftMaskKind.Luminosity,
                BackdropGray = space == PdfBlendingColorSpace.DeviceGray ? .65m : 0,
                BackdropRed = space == PdfBlendingColorSpace.DeviceRgb ? .8m : 0,
                BackdropGreen = space == PdfBlendingColorSpace.DeviceRgb ? .45m : 0,
                BackdropBlue = space == PdfBlendingColorSpace.DeviceRgb ? .2m : 0
            }, token) : black;
            for (var i = 0; i < 2; i++)
            {
                var x = 60 + 275 * i;
                page.SetTransparency(null, token); page.SetFillGray(0, token);
                page.DrawText(font, i == 0 ? "Black BC / AIS false" : luminosity ? "Nonblack BC / AIS true" : "AIS true", x - 20, 700, 11, token);
                page.SaveGraphicsState(token);
                page.Transform(1, 0, 0, 1, x, 545, token);
                page.SetTransparency(new() { SoftMask = i == 0 ? black : nonblack, AlphaIsShape = i == 1 }, token);
                // This post-gs transform moves painting, not the established mask coordinate system.
                page.Transform(1, 0, 0, 1, 20, 0, token);
                page.SetFillRgb(.8m, .15m, .2m, token); Box(page, -30, -20, 160, 140, token);
                page.RestoreGraphicsState(token);
            }
            page.SetFillGray(0, token);
            page.DrawText(font, "CTM captured at gs; painting crosses the 100x100 mask BBox", 35, 510, 12, token);
            var pair = builder.BeginTransparencyGroup(new()
            { Bounds = new(0, 0, 110, 110), Isolated = true, BlendingColorSpace = space }, token);
            pair.SetFillRgb(.1m, .5m, .9m, token); Box(pair, 0, 0, 75, 90, token);
            pair.SetFillRgb(.9m, .2m, .1m, token); Box(pair, 35, 20, 75, 90, token);
            var swatch = pair.Complete(token);
            var visible = Swatch(builder, font, true, false, space, token);
            for (var i = 0; i < 2; i++)
            {
                var x = 60 + 275 * i;
                page.DrawText(font, i == 0 ? "Mask each overlapping object" : "Mask combined group once", x - 20, 455, 11, token);
                page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, x, 315, token);
                page.SetTransparency(new() { SoftMask = black }, token);
                if (i == 0)
                {
                    page.SetFillRgb(.1m, .5m, .9m, token); Box(page, 0, 0, 75, 90, token);
                    page.SetFillRgb(.9m, .2m, .1m, token); Box(page, 35, 20, 75, 90, token);
                }
                else page.DrawTransparencyGroup(swatch, 1, 0, 0, 1, 0, 0, token);
                page.RestoreGraphicsState(token);
            }
            page.DrawText(font, "PNG owns SMask: it overrides current mask; constant alpha still applies", 30, 280, 11, token);
            page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 60, 140, token);
            page.SetTransparency(new() { SoftMask = black, NonstrokingAlpha = .6m }, token);
            page.DrawImage(image, 140, 0, 100, 80, token); // wholly outside mask BBox
            page.SetTransparency(null, token); // explicit /SMask /None
            page.SetFillGray(.25m, token); Box(page, 0, 0, 100, 30, token);
            page.RestoreGraphicsState(token);
            page.SetTransparency(null, token); page.SetFillGray(0, token);
            page.DrawText(font, "Mask-only text must be suppressed; normal Group text remains extractable.", 28, 105, 11, token);
            page.DrawTransparencyGroup(visible, .3m, 0, 0, .3m, 490, 135, token);
            page.DrawText(font, luminosity ? "Outside BBox: BC luminosity; no forced zero clipping." : "Outside BBox: Alpha is zero. No raster buffer is created.", 28, 80, 11, token);
            page.DrawText(font, "Source structural recipes; pixel appearance and extraction checks are deferred.", 28, 55, 11, token);
        }
    }

    private static void JourneySource(PdfDocumentBuilder builder, PdfFont font, PdfImage image, CancellationToken token)
    {
        var page = Page(builder, font, "Transparent graph for copy, stamps and revisions", PdfBlendingColorSpace.DeviceRgb, token);
        var source = MaskSource(builder, font, PdfBlendingColorSpace.DeviceRgb, token);
        var alpha = builder.AddSoftMask(source, new() { Kind = PdfSoftMaskKind.Alpha }, token);
        var nestedMaskSource = builder.BeginTransparencyGroup(new()
        { Bounds = new(0, 0, 100, 100), BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb }, token);
        nestedMaskSource.SetTransparency(new() { SoftMask = alpha }, token);
        nestedMaskSource.DrawTransparencyGroup(source, 1, 0, 0, 1, 0, 0, token);
        var luminosity = builder.AddSoftMask(nestedMaskSource.Complete(token), new() { Kind = PdfSoftMaskKind.Luminosity,
            BackdropRed = .6m, BackdropGreen = .2m, BackdropBlue = .8m }, token);
        var group = Swatch(builder, font, true, true, PdfBlendingColorSpace.DeviceRgb, token);
        var nestedRecording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 250, 180) }, token);
        nestedRecording.DrawTransparencyGroup(group, 1, 0, 0, 1, 0, 0, token);
        nestedRecording.SetTransparency(new() { SoftMask = alpha, BlendMode = PdfBlendMode.Hue }, token);
        nestedRecording.DrawTransparencyGroup(group, 1, 0, 0, 1, 100, 40, token);
        nestedRecording.DrawImage(image, 150, 10, 60, 60, token);
        var nested = nestedRecording.Complete(token);
        page.DrawTransparencyGroup(nested, 1, 0, 0, 1, 40, 470, token);
        page.DrawTransparencyGroup(nested, .8m, 0, 0, .8m, 300, 470, token);
        page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 70, 260, token);
        page.SetTransparency(new() { SoftMask = luminosity, NonstrokingAlpha = .5m, BlendMode = PdfBlendMode.Color }, token);
        page.DrawTransparencyGroup(group, 1, 0, 0, 1, 0, 0, token);
        page.RestoreGraphicsState(token);
        page.SetTransparency(null, token); page.DrawText(font, "Visible source text", 40, 180, 16, token);
        // Deliberately leave painting state hostile to stamps; import must retain it and stamps reset it.
        page.SetTransparency(new() { NonstrokingAlpha = 0, StrokingAlpha = 0, SoftMask = alpha,
            BlendMode = PdfBlendMode.Multiply, AlphaIsShape = true, TextKnockout = false }, token);
    }
}

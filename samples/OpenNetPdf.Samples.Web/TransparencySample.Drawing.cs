namespace OpenNetPdf.Samples.Web;

internal static partial class TransparencySample
{
    private static void Alpha(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Alpha: constants, AIS, TK and q/Q", PdfBlendingColorSpace.DeviceRgb, token);
        decimal[] alphas = [0m, .5m, 1m];
        for (var i = 0; i < alphas.Length; i++)
        {
            var x = 36 + 180 * i;
            page.DrawText(font, $"Stroke {alphas[i]} / fill {1 - alphas[i]}", x, 695, 11, token);
            page.SetFillRgb(.1m, .35m, .9m, token); Box(page, x, 560, 130, 100, token);
            page.SaveGraphicsState(token);
            page.SetTransparency(new() { StrokingAlpha = alphas[i], NonstrokingAlpha = 1 - alphas[i] }, token);
            page.SetFillRgb(.95m, .2m, .15m, token); Box(page, x + 25, 585, 110, 95, token);
            page.SetStrokeGray(0, token); page.MoveTo(x, 570, token); page.LineTo(x + 130, 650, token); page.Stroke(token);
            page.RestoreGraphicsState(token);
            Box(page, x, 535, 130, 10, token); // restored opaque blue fill
        }
        for (var i = 0; i < 4; i++)
        {
            var shape = i >= 2; var knockout = (i & 1) == 0;
            var y = 470 - i * 75;
            page.SetTransparency(null, token);
            page.SetFillGray(0, token);
            page.DrawText(font, $"AIS={shape}, TK={knockout}; repeated text", 36, y + 22, 11, token);
            page.SetTransparency(new() { NonstrokingAlpha = .5m, AlphaIsShape = shape, TextKnockout = knockout }, token);
            page.SetFillRgb(.8m, .1m, .2m, token);
            page.DrawText(font, "Overlap", 70, y, 28, token);
            page.DrawText(font, "Overlap", 88, y, 28, token);
        }
        page.SetTransparency(null, token); page.SetFillGray(0, token);
        page.DrawText(font, "Complete reset: alpha 1, Normal, AIS false, TK true, SMask None", 36, 110, 11, token);
        builder.AddTextStamp(0, font, "Opaque overlay (explicit stamp-state reset)", new()
        { X = 36, Y = 70, FontSize = 12, Layer = PdfStampLayer.Overlay }, token);
        // A final nondefault state must not leak into the overlay stamp.
        page.SetTransparency(new() { NonstrokingAlpha = 0m, BlendMode = PdfBlendMode.Multiply }, token);
    }

    private static readonly PdfBlendMode[] BlendModes = [PdfBlendMode.Normal, PdfBlendMode.Multiply,
        PdfBlendMode.Screen, PdfBlendMode.Overlay, PdfBlendMode.Darken, PdfBlendMode.Lighten,
        PdfBlendMode.ColorDodge, PdfBlendMode.ColorBurn, PdfBlendMode.HardLight, PdfBlendMode.SoftLight,
        PdfBlendMode.Difference, PdfBlendMode.Exclusion, PdfBlendMode.Hue, PdfBlendMode.Saturation,
        PdfBlendMode.Color, PdfBlendMode.Luminosity];
    private static void Blends(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        foreach (var space in new[] { PdfBlendingColorSpace.DeviceRgb, PdfBlendingColorSpace.DeviceGray })
        {
            var page = Page(builder, font, $"All 16 blends: {space}", space, token);
            for (var i = 0; i < BlendModes.Length; i++)
            {
                var x = 32 + (i % 4) * 145; var y = 580 - (i / 4) * 155;
                page.SetTransparency(null, token); page.SetFillGray(0, token);
                page.DrawText(font, BlendModes[i].ToString(), x, y + 115, 11, token);
                if (space == PdfBlendingColorSpace.DeviceGray) page.SetFillGray(.35m, token);
                else page.SetFillRgb(.15m, .4m, .85m, token);
                Box(page, x, y, 90, 95, token);
                page.SetTransparency(new() { BlendMode = BlendModes[i], NonstrokingAlpha = .75m }, token);
                if (space == PdfBlendingColorSpace.DeviceGray) page.SetFillGray(.7m, token);
                else page.SetFillRgb(.9m, .25m, .15m, token);
                Box(page, x + 30, y + 25, 90, 95, token);
            }
            page.SetTransparency(null, token); page.SetFillGray(0, token);
            page.DrawText(font, "Device samples only. PDF consumer performs compositing; no calibrated color claim.", 28, 48, 10, token);
        }
    }

    private static PdfTransparencyGroup Swatch(PdfDocumentBuilder builder, PdfFont font,
        bool isolated, bool knockout, PdfBlendingColorSpace space, CancellationToken token)
    {
        var recording = builder.BeginTransparencyGroup(new()
        {
            Bounds = new PdfPageBox(10, 10, 120, 120), Isolated = isolated, Knockout = knockout,
            BlendingColorSpace = isolated ? space : null
        }, token);
        recording.SetFillRgb(.1m, .55m, .9m, token); Box(recording, 0, 0, 100, 100, token);
        recording.SetTransparency(new() { NonstrokingAlpha = .55m, BlendMode = PdfBlendMode.Multiply }, token);
        recording.SetFillRgb(.9m, .2m, .15m, token); Box(recording, 45, 45, 100, 100, token);
        recording.SetTransparency(null, token); recording.SetFillGray(0, token);
        recording.DrawText(font, "Group text", 16, 30, 12, token);
        return recording.Complete(token);
    }
    private static void Groups(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Groups: all I/K, clipping, reuse and nesting", PdfBlendingColorSpace.DeviceRgb, token);
        for (var i = 0; i < 4; i++)
        {
            var isolated = (i & 2) == 0; var knockout = (i & 1) != 0;
            var group = Swatch(builder, font, isolated, knockout, PdfBlendingColorSpace.DeviceRgb, token);
            var x = 35 + (i % 2) * 285; var y = 430 - (i / 2) * 230;
            page.DrawText(font, $"I={isolated} K={knockout}", x, y + 160, 12, token);
            page.SetFillRgb(.8m, .8m, .25m, token); Box(page, x, y, 240, 145, token);
            page.SetTransparency(new() { NonstrokingAlpha = .6m, BlendMode = PdfBlendMode.Screen }, token);
            page.DrawTransparencyGroup(group, 1, 0, 0, 1, x, y, token);
            page.SetTransparency(null, token);
            page.DrawTransparencyGroup(group, .7m, .15m, -.15m, .7m, x + 135, y + 15, token);
            var outer = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 160, 160) }, token);
            outer.DrawTransparencyGroup(group, 1, 0, 0, 1, 10, 10, token);
            outer.SetTransparency(new() { NonstrokingAlpha = .5m }, token);
            outer.DrawTransparencyGroup(group, .5m, 0, 0, .5m, 60, 60, token);
            var nested = outer.Complete(token);
            page.DrawTransparencyGroup(nested, .45m, 0, 0, .45m, x + 155, y + 85, token);
        }
        page.SetTransparency(null, token); page.SetFillGray(0, token);
        page.DrawText(font, "Bounds (10,10)-(120,120) clip members; placement does not auto-scale Bounds.", 28, 120, 11, token);
        page.DrawText(font, "I resets group compositing; K is group knockout. TK is an independent text flag.", 28, 95, 11, token);
    }
}

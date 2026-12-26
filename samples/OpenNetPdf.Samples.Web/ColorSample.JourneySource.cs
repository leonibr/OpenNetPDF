namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task JourneySource(PdfDocumentBuilder builder, PdfFont font,
        bool asynchronous, CancellationToken token)
    {
        var cmyk = await Space(builder, "cmyk", "process", asynchronous, token).ConfigureAwait(false);
        var gray = await Space(builder, "calibrated", "gray", asynchronous, token).ConfigureAwait(false);
        var cal = await Space(builder, "calibrated", "rgb", asynchronous, token).ConfigureAwait(false);
        var otherCal = await Space(builder, "calibrated", "rgb", asynchronous, token).ConfigureAwait(false);
        var lab = await Space(builder, "lab", "chromatic", asynchronous, token).ConfigureAwait(false);
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/v4-rgb.icc")
            ?? throw new InvalidOperationException("The fixed original RGB descriptor is missing.");
        var profileOptions = new PdfIccProfileOptions { LeaveOpen = true };
        var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, profileOptions, token).ConfigureAwait(false)
            : builder.RegisterIccProfile(input, profileOptions, token);
        var rgb = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
        var canonical = builder.AddIccBased(profile, cancellationToken: token);
        var deviceAlternate = builder.AddIccBased(profile, rgb, cancellationToken: token);
        var calAlternate = builder.AddIccBased(profile, cal.Space, cancellationToken: token);
        var reusedAlternate = builder.AddIccBased(profile, cal.Space, cancellationToken: token);
        var distinctAlternate = builder.AddIccBased(profile, otherCal.Space, cancellationToken: token);
        var indexed = builder.AddIndexed(canonical, 3,
            new byte[] { 0, 0, 0, 255, 64, 32, 32, 255, 64, 64, 32, 255 }, token);
        var spot = InkSpace(builder, "spot", "custom", token);
        var deviceN = InkSpace(builder, "devicen", "two-spots", token);
        var nchannel = NChannelSpace(builder, "cmyk-process", token);
        await OutputIntentSpace(builder, "pdfx", asynchronous, token).ConfigureAwait(false);
        var image = builder.AddSampledImage(new byte[] { 0x1B, 0xE4 },
            new() { Width = 4, Height = 2, BitsPerComponent = 2, ColorSpace = indexed }, token);
        var group = PrepareComposition(builder, "group-cmyk", cmyk.Space, cmyk.Components, token);
        var pattern = PrepareComposition(builder, "pattern-spot", spot.Space, spot.Components, token);
        (string Name, PdfColorSpace Space, decimal[] Components)[] swatches =
        [
            ("CMYK", cmyk.Space, cmyk.Components), ("CalGray", gray.Space, gray.Components),
            ("CalRGB", cal.Space, cal.Components), ("Lab", lab.Space, lab.Components),
            ("ICC omitted alternate", canonical, [.2m, .6m, .8m]),
            ("ICC device alternate", deviceAlternate, [.2m, .6m, .8m]),
            ("ICC CalRGB alternate", calAlternate, [.2m, .6m, .8m]),
            ("ICC reused alternate", reusedAlternate, [.2m, .6m, .8m]),
            ("ICC distinct alternate", distinctAlternate, [.2m, .6m, .8m]),
            ("Indexed ICC", indexed, [2m]), ("Separation", spot.Space, spot.Components),
            ("DeviceN", deviceN.Space, deviceN.Components), ("NChannel", nchannel.Space, nchannel.Components)
        ];
        for (var pageIndex = 0; pageIndex < 2; pageIndex++)
        {
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.SetDefaultColorSpaces(new() { Rgb = pageIndex == 0 ? cal.Space : canonical }, token);
            page.SetBlendingColorSpace(cmyk.Space, token);
            page.DrawText(font, $"Color journey: lexical default {pageIndex}", 28, 752, 14, token);
            for (var i = 0; i < swatches.Length; i++)
            {
                var swatch = swatches[i]; var x = i % 2 == 0 ? 28 : 320; var y = 690 - i / 2 * 48;
                page.SaveGraphicsState(token); page.SetFillColor(swatch.Space, swatch.Components, token);
                JourneySwatch(page, x, y, token); page.DrawText(font, swatch.Name, x + 52, y + 8, 10, token);
                page.RestoreGraphicsState(token);
            }
            // Reuse one image object in both lexical page scopes.
            page.DrawImage(image, 28, 290, 160, 60, token);
            PaintComposition(page, group, cmyk.Space, cmyk.Components, token);
            page.SaveGraphicsState(token);
            page.SetFillPattern(pattern.Tile!, spot.Space, spot.Components, token);
            JourneySwatch(page, 240, 300, token);
            page.RestoreGraphicsState(token);
            page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 300, 210, token);
            page.PaintShading(pattern.Shading!, token); page.RestoreGraphicsState(token);
            // Deliberately leave a native spot, overprint and transparency state for opaque stamp isolation.
            page.SetFillColor(spot.Space, spot.Components, token);
            page.SetOverprint(new() { Stroking = true, Nonstroking = true, Mode = 1 }, token);
            page.SetRenderingIntent(PdfRenderingIntent.Saturation, token);
            page.SetTransparency(new() { NonstrokingAlpha = 0, BlendMode = PdfBlendMode.Multiply }, token);
        }
    }

    private static void JourneySwatch(PdfPageBuilder page, decimal x, decimal y, CancellationToken token)
    {
        page.MoveTo(x, y, token); page.LineTo(x + 42, y, token); page.LineTo(x + 42, y + 28, token);
        page.LineTo(x, y + 28, token); page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
    }
}

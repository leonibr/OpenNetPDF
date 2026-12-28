namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private sealed record ColorComposition(PdfTransparencyGroup? Group, PdfSoftMask? Mask,
        PdfPattern? Tile, PdfShading? Shading, PdfShading? Mesh);

    private static async Task<(PdfColorSpace Space, decimal[] Components)> CompositionSpace(
        PdfDocumentBuilder builder, string preset, bool asynchronous, CancellationToken token)
        => preset switch
        {
            "group-cal-gray" => await Space(builder, "calibrated", "gray", asynchronous, token).ConfigureAwait(false),
            "group-cal-rgb" => await Space(builder, "calibrated", "rgb", asynchronous, token).ConfigureAwait(false),
            "group-icc-rgb" => await Space(builder, "icc-v4", "rgb", asynchronous, token).ConfigureAwait(false),
            "group-icc-cmyk" => await Space(builder, "icc-lut", "cmyk-lut16", asynchronous, token).ConfigureAwait(false),
            "pattern-lab" => await Space(builder, "lab", "chromatic", asynchronous, token).ConfigureAwait(false),
            "pattern-spot" => InkSpace(builder, "spot", "custom", token),
            "pattern-devicen" => InkSpace(builder, "devicen", "two-spots", token),
            _ => await Space(builder, "cmyk", "process", asynchronous, token).ConfigureAwait(false)
        };

    private static ColorComposition PrepareComposition(PdfDocumentBuilder builder, string preset,
        PdfColorSpace space, decimal[] components, CancellationToken token)
    {
        if (preset.StartsWith("group-", StringComparison.Ordinal))
        {
            var group = builder.BeginTransparencyGroup(new PdfTransparencyGroupOptions
            {
                Bounds = new(0, 0, 100, 100), Isolated = true,
                BlendingColorSpace = PdfBlendingColorSpace.DeviceGray, ColorSpaceHandle = space
            }, token);
            group.SetFillColor(space, components, token);
            group.MoveTo(0, 0, token); group.LineTo(100, 0, token); group.LineTo(100, 100, token);
            group.ClosePath(token); group.Fill(PdfFillRule.Nonzero, token);
            var completed = group.Complete(token);
            var backdrop = new decimal[components.Length]; Array.Fill(backdrop, .2m);
            var mask = builder.AddSoftMask(completed, new PdfSoftMaskOptions
            { Kind = PdfSoftMaskKind.Luminosity, BackdropComponents = backdrop }, token);
            return new(completed, mask, null, null, null);
        }
        var cell = builder.BeginTilingPattern(new PdfTilingPatternOptions
        { PaintType = PdfTilingPaintType.Uncolored, Bounds = new(0, 0, 12, 12), XStep = 16, YStep = 16 }, token);
        cell.MoveTo(0, 0, token); cell.LineTo(12, 0, token); cell.LineTo(6, 12, token);
        cell.ClosePath(token); cell.Fill(PdfFillRule.Nonzero, token);
        var tile = cell.Complete(token);
        var shadingOptions = new PdfShadingOptions
        {
            ColorSpace = PdfPatternColorSpace.DeviceGray, ColorSpaceHandle = space,
            Bounds = new(0, 0, 160, 100), Background = components
        };
        var shading = builder.AddAxialGradient(shadingOptions, new decimal[] { 0, 50, 160, 50 },
            new PdfGradientStop[] { new(0, new decimal[components.Length]), new(1, components) },
            new PdfGradientOptions { DomainStart = -2, DomainEnd = 3, ExtendStart = true, ExtendEnd = true }, token);
        var decode = new decimal[4 + components.Length * 2]; decode[1] = 160; decode[3] = 100;
        for (var axis = 0; axis < components.Length; axis++)
        {
            decode[5 + axis * 2] = preset == "pattern-lab" ? axis == 0 ? 100 : axis == 1 ? 80 : 90 : 1;
            if (preset == "pattern-lab" && axis != 0) decode[4 + axis * 2] = -decode[5 + axis * 2];
        }
        // Three complete flag-0 vertices, with8-bit x/y and actual color arity.
        var payload = new byte[3 * (3 + components.Length)];
        payload[3 + components.Length + 1] = 255; payload[2 * (3 + components.Length) + 2] = 255;
        for (var vertex = 0; vertex < 3; vertex++)
        for (var axis = 0; axis < components.Length; axis++)
            payload[vertex * (3 + components.Length) + 3 + axis] = (byte)(vertex == axis % 3 ? 255 : 0);
        var mesh = builder.AddMeshShading(shadingOptions, new PdfMeshShadingOptions
        {
            Type = PdfMeshShadingType.FreeFormGouraud, BitsPerCoordinate = 8,
            BitsPerComponent = 8, BitsPerFlag = 8, Decode = decode
        }, payload, token);
        return new(null, null, tile, shading, mesh);
    }

    private static void PaintComposition(PdfPageBuilder page, ColorComposition composition,
        PdfColorSpace space, decimal[] components, CancellationToken token)
    {
        if (composition.Group is { } group)
        {
            page.DrawTransparencyGroup(group, 1, 0, 0, 1, 450, 160, token);
            page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 40, 140, token);
            page.SetTransparency(new PdfTransparencyOptions { SoftMask = composition.Mask, NonstrokingAlpha = .8m }, token);
            page.SetFillColor(space, components, token); Box(page, 0, 0, token);
            page.RestoreGraphicsState(token); return;
        }
        page.SaveGraphicsState(token);
        page.SetFillPattern(composition.Tile!, space, components, token); Box(page, 40, 145, token);
        page.SetStrokePattern(composition.Tile!, space, components, token);
        page.MoveTo(40, 125, token); page.LineTo(430, 125, token); page.Stroke(token);
        page.RestoreGraphicsState(token);
        page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 40, 220, token);
        page.PaintShading(composition.Shading!, token); page.RestoreGraphicsState(token);
        page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 240, 220, token);
        page.PaintShading(composition.Mesh!, token); page.RestoreGraphicsState(token);
    }
}

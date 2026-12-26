namespace OpenNetPdf.Samples.Web;

internal static partial class PatternSample
{
    private static void Functions(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = Page(builder, font, "Sampled functions: packed data and separate matrices", token);
        for (var i = 0; i < 2; i++)
        {
            var order = i == 0 ? 1 : 3;
            // Four Gray samples 0,5,10,15 at four bits each; MSB-first, no sample padding.
            var gray = builder.AddSampledFunction(new()
            {
                Size = new[] { 4 }, BitsPerSample = 4, Order = order,
                Encode = new decimal[] { 3, 0 }, Decode = new decimal[] { 0, 1 }
            }, new byte[] { 0x05, 0xaf }, token);
            var grayShading = builder.AddAxialShading(new()
            { ColorSpace = PdfPatternColorSpace.DeviceGray, Bounds = new PdfPageBox(0, 0, 240, 100) },
                new decimal[] { 0, 0, 240, 0 }, gray, new() { ExtendEnd = true }, token);
            page.SaveGraphicsState(token); page.Transform(1, 0, 0, 1, 32, 570 - i * 180, token);
            page.PaintShading(grayShading, token); page.RestoreGraphicsState(token);
            page.SetFillGray(0, token); page.DrawText(font, $"Order {order}; four-bit Gray, reversed Encode", 32, 685 - i * 180, 11, token);

            // 2x2 RGB, x changes fastest: red, green, blue, white. Order 3 with Size 2 uses normative fallback.
            var twoInput = builder.AddSampledFunction(new()
            {
                Domain = new decimal[] { 0, 1, 0, 1 }, Range = new decimal[] { 0, 1, 0, 1, 0, 1 },
                Size = new[] { 2, 2 }, BitsPerSample = 8, Order = order,
                Encode = new decimal[] { 0, 1, 0, 1 }, Decode = new decimal[] { 0, 1, 0, 1, 0, 1 }
            }, new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }, token);
            var shade = builder.AddFunctionShading(RgbBounds(180, 140), twoInput,
                new decimal[] { 0, 1, 0, 1 }, new decimal[] { 180, 0, 0, 140, 0, 0 }, token);
            var pattern = builder.AddShadingPattern(shade, new decimal[] { 1, .1m, 0, 1, 350, 550 - i * 180 }, null, token);
            page.SetFillPattern(pattern, default, token); Box(page, 330, 540 - i * 180, 240, 160, token);
            page.SetFillGray(0, token); page.DrawText(font, $"Type 1 shading; sampled function Order {order}", 320, 715 - i * 180, 10, token);
        }
        page.DrawText(font, "Inner shading Matrix [180 0 0 140 0 0] is distinct from outer pattern Matrix.", 28, 290, 11, token);
        page.DrawText(font, "Samples and native Order are preserved; Core never evaluates these functions.", 28, 265, 11, token);
        page.DrawText(font, "Function type 4 and higher dimensions remain unsupported extensions.", 28, 240, 11, token);
    }
}

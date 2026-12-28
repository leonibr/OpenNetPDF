namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static (PdfColorSpace Space, decimal[] Components) InkSpace(PdfDocumentBuilder builder,
        string recipe, string preset, CancellationToken token)
    {
        var alternate = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token);
        if (recipe == "spot")
        {
            var name = preset switch { "all" => "All", "none" => "None", "process-cyan" => "Cyan", _ => "AM Rose" };
            decimal[] full = preset == "process-cyan" ? [1, 0, 0, 0]
                : preset == "all" ? [1, 1, 1, 1] : preset == "none" ? [0, 0, 0, 0] : [0, 1, .3m, 0];
            var tint = builder.AddExponentialFunction(new() { C0 = new decimal[] { 0, 0, 0, 0 }, C1 = full,
                Range = new decimal[] { 0, 1, 0, 1, 0, 1, 0, 1 }, Exponent = 1 }, token);
            return (builder.AddSeparation(name, alternate, tint, token), [.65m]);
        }
        string[] names = preset switch
        {
            "process-subset" => ["Magenta", "Cyan"],
            "repeated-none" => ["None", "AM Rose", "None"],
            "sixteen-inks" => ["AM Ink01", "AM Ink02", "AM Ink03", "AM Ink04", "AM Ink05", "AM Ink06", "AM Ink07", "AM Ink08",
                "AM Ink09", "AM Ink10", "AM Ink11", "AM Ink12", "AM Ink13", "AM Ink14", "AM Ink15", "AM Ink16"],
            _ => ["AM Rose", "AM Blue"]
        };
        var count = names.Length; var constant = count == 16;
        var domain = new decimal[count * 2]; var size = new int[count]; var values = new decimal[count];
        for (var i = 0; i < count; i++) { domain[2 * i + 1] = 1; size[i] = constant ? 1 : 2; values[i] = .5m; }
        // Type0's first input varies fastest. The16-input demonstration has
        // a single constant knot, avoiding an unnecessary 2^16 sample grid.
        var points = constant ? 1 : 1 << count; var samples = new byte[points * 4];
        for (var point = 0; point < points; point++)
        {
            token.ThrowIfCancellationRequested();
            if (constant) { samples[point * 4 + 1] = 128; samples[point * 4 + 2] = 255; }
            else if (preset == "repeated-none") samples[point * 4 + 1] = (byte)(((point >> 1) & 1) * 255);
            else
            {
                samples[point * 4] = (byte)(((point >> 1) & 1) * 255);
                samples[point * 4 + 1] = (byte)((point & 1) * 255);
            }
        }
        var function = builder.AddSampledFunction(new() { Domain = domain, Size = size,
            Range = new decimal[] { 0, 1, 0, 1, 0, 1, 0, 1 }, BitsPerSample = 8 }, samples, token);
        return (builder.AddDeviceN(names, alternate, function, cancellationToken: token), values);
    }

    private static PdfImage AddInkImage(PdfDocumentBuilder builder, PdfColorSpace space, CancellationToken token,
        PdfRenderingIntent? intent = null)
    {
        byte[] samples = space.ComponentCount switch
        {
            1 => [0, 85, 170, 255, 255, 170, 85, 0],
            2 => [0, 0, 85, 0, 0, 170, 255, 255, 255, 0, 0, 255, 128, 64, 64, 128],
            3 => [0, 0, 0, 85, 0, 0, 0, 170, 0, 255, 255, 255, 255, 0, 0, 0, 255, 0, 128, 64, 32, 64, 128, 192],
            4 => [0, 0, 0, 0, 85, 0, 0, 0, 0, 170, 0, 0, 255, 255, 255, 255,
                255, 0, 0, 0, 0, 255, 0, 0, 128, 64, 32, 16, 64, 128, 192, 255],
            16 => new byte[128],
            _ => throw new InvalidOperationException("The fixed ink preset has an unexpected arity.")
        };
        return builder.AddSampledImage(samples, new PdfSampledImageOptions
        { Width = 4, Height = 2, BitsPerComponent = 8, ColorSpace = space, Intent = intent }, token);
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterImagesSample
{
    internal static readonly string[] Recipes = ["raw-gray", "raw-rgb", "gray-2", "gray-16", "decode-invert",
        "flate-rgb", "interpolate", "rotated", "clipped", "stencil", "stencil-invert", "color-key",
        "explicit-mask", "soft-mask", "soft-mask-grid", "soft-mask-matte", "matte-interpolate",
        "smask-overrides-mask", "jpeg-gray", "jpeg-rgb", "png-rgba", "png-gray-alpha", "png-color-key",
        "matte-parent-interpolate", "matte-mask-interpolate", "soft-mask-invert", "matte-small-alpha", "matte-positive-alpha",
        "soft-mask-1", "soft-mask-2", "soft-mask-4", "soft-mask-16"];
    private const int SourceLimit = 262144;

    internal static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0 && recipe != "singular") throw new ArgumentOutOfRangeException(nameof(recipe));
        if (recipe.StartsWith("png-", StringComparison.Ordinal)) return await PngSource(recipe, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        bool gray = recipe is "raw-gray" or "gray-2" or "gray-16" or "decode-invert" or "jpeg-gray";
        bool stencil = recipe is "stencil" or "stencil-invert";
        bool matte = recipe is "soft-mask-matte" or "matte-interpolate" or "matte-parent-interpolate"
            or "matte-mask-interpolate" or "matte-small-alpha" or "matte-positive-alpha";
        bool soft = matte || recipe is "soft-mask" or "soft-mask-grid" or "soft-mask-invert" or "smask-overrides-mask"
            or "soft-mask-1" or "soft-mask-2" or "soft-mask-4" or "soft-mask-16";
        bool explicitMask = recipe == "explicit-mask";
        int precision = stencil ? 1 : recipe == "gray-2" ? 2 : recipe == "gray-16" ? 16 : 8;
        int width = 2, height = 2;
        byte[] samples = gray ? [0, 85, 170, 255] : [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];
        if (stencil) samples = [0x40, 0x80];
        if (recipe == "gray-2") samples = [0x10, 0xb0];
        if (recipe == "gray-16") samples = [0, 0, 0x55, 0x55, 0xaa, 0xaa, 255, 255];
        if (matte) samples = [255, 255, 255, 170, 255, 170, 85, 85, 255, 255, 255, 255];
        byte[] maskSamples = [0, 85, 170, 255];
        int maskPrecision = recipe switch { "soft-mask-1" => 1, "soft-mask-2" => 2, "soft-mask-4" => 4, "soft-mask-16" => 16, _ => 8 };
        if (maskPrecision == 1) maskSamples = [0x40, 0x80];
        if (maskPrecision == 2) maskSamples = [0x10, 0xb0];
        if (maskPrecision == 4) maskSamples = [0x05, 0xaf];
        if (maskPrecision == 16) maskSamples = [0, 0, 0x55, 0x55, 0xaa, 0xaa, 255, 255];
        if (recipe == "matte-small-alpha") {
            maskSamples = [1, 2, 4, 255];
            samples = [255, 254, 254, 253, 255, 253, 251, 251, 255, 255, 255, 255];
        }
        if (recipe == "matte-positive-alpha") {
            maskSamples = [64, 192, 128, 255];
            samples = [255, 191, 191, 63, 255, 63, 127, 127, 255, 255, 255, 255];
        }
        string filter = "";
        if (recipe.StartsWith("jpeg-", StringComparison.Ordinal)) {
            using var image = typeof(RasterImagesSample).Assembly.GetManifestResourceStream(gray ? "sample-jpeg-gray.jpg" : "sample-jpeg-rgb.jpg")
                ?? throw new InvalidOperationException("The fixed JPEG source is missing.");
            if (image.Length is < 1 or > 65536) throw new InvalidOperationException("The JPEG exceeds its fixed sample allowance.");
            samples = new byte[checked((int)image.Length)];
            if (asynchronous) await image.ReadExactlyAsync(samples, token).ConfigureAwait(false);
            else { token.ThrowIfCancellationRequested(); image.ReadExactly(samples); }
            width = height = 64; filter = " /Filter /DCTDecode";
        }
        if (recipe == "flate-rgb") {
            using var compressed = new MemoryStream(new byte[1024], true); compressed.SetLength(0);
            using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, true)) zlib.Write(samples);
            samples = compressed.ToArray(); filter = " /Filter /FlateDecode";
        }
        string dictionary = "/Width " + Number(width) + " /Height " + Number(height) + " /BitsPerComponent " + Number(precision) + filter;
        dictionary += stencil ? " /ImageMask true" : gray ? " /ColorSpace /DeviceGray" : " /ColorSpace /DeviceRGB";
        if (recipe is "decode-invert" or "stencil-invert") dictionary += " /Decode [1 0]";
        if (recipe is "interpolate" or "matte-interpolate" or "matte-parent-interpolate" or "matte-positive-alpha") dictionary += " /Interpolate true";
        if (recipe == "color-key") dictionary += " /Mask [255 255 0 0 0 0]";
        if (explicitMask) dictionary += " /Mask 6 0 R";
        if (soft) dictionary += " /SMask 6 0 R";
        if (recipe == "smask-overrides-mask") dictionary += " /Mask 7 0 R";
        string transform = recipe == "singular" ? "0 0 0 140 20 20 cm"
            : recipe == "rotated" ? "0 140 -180 0 210 20 cm" : "200 0 0 140 20 20 cm";
        string paint = ".2 .25 .3 rg 0 0 240 180 re f q\n" + (recipe == "clipped" ? "30 30 90 100 re W n\n" : "") +
            ".9 .45 .1 rg " + transform + " /Im1 Do Q\n";
        using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
        var offsets = new List<long> { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>");
        StreamObject("", Encoding.ASCII.GetBytes(paint));
        StreamObject("/Type /XObject /Subtype /Image " + dictionary, samples);
        if (explicitMask) StreamObject("/Type /XObject /Subtype /Image /Width 4 /Height 1 /BitsPerComponent 1 /ImageMask true", [0x50]);
        if (soft) {
            string mask = "/Type /XObject /Subtype /Image /ColorSpace /DeviceGray /BitsPerComponent " + Number(maskPrecision) + " " +
                (recipe == "soft-mask-grid" ? "/Width 4 /Height 1 /Interpolate true" : "/Width 2 /Height 2");
            if (matte) mask += " /Matte [1 1 1]";
            if (recipe is "matte-interpolate" or "matte-mask-interpolate" or "matte-positive-alpha") mask += " /Interpolate true";
            if (recipe == "soft-mask-invert") mask += " /Decode [1 0]";
            StreamObject(mask, maskSamples);
        }
        if (recipe == "smask-overrides-mask") StreamObject("/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 1 /ImageMask true", [0xff, 0xff]);
        long xref = output.Position; Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
        token.ThrowIfCancellationRequested(); return output.ToArray();

        void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(Number(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void StreamObject(string entries, byte[] bytes) {
            Begin(); Write("<< " + entries + " /Length " + Number(bytes.Length) + " >>\nstream\n");
            output.Write(bytes); Write("\nendstream\nendobj\n");
        }
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));
    }

    private static async Task<byte[]> PngSource(string recipe, bool asynchronous, CancellationToken token)
    {
        string fixture = recipe == "png-gray-alpha" ? "gray-alpha" : recipe == "png-color-key" ? "rgb-trns" : "rgba";
        using var input = typeof(RasterImagesSample).Assembly.GetManifestResourceStream("sample-png/" + fixture + ".png")
            ?? throw new InvalidOperationException("The fixed PNG source is missing.");
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions {
            MaxImages = 1, MaxPages = 1, MaxIndirectObjects = 64, MaxContentCommandsPerPage = 16,
            MaxAccountedStorageBytes = 16777216, MaxWorkPerOperation = 10000000,
            MaxLifetimeWork = 50000000, MaxLifetimeImageDecodedBytes = 131072, Deadline = TimeSpan.FromSeconds(30)
        });
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxDimension = 64,
            MaxPixels = 4096, MaxChunks = 64, MaxDecodedBytes = 16384, MaxInflatedBytes = 32768 };
        var image = asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false) : builder.AddPng(input, options, token);
        var page = builder.AddPage(new(240, 180));
        page.SetFillRgb(.2m, .25m, .3m, token);
        page.MoveTo(0, 0, token); page.LineTo(240, 0, token); page.LineTo(240, 180, token); page.LineTo(0, 180, token);
        page.ClosePath(token); page.Fill(PdfFillRule.EvenOdd, token);
        page.DrawImage(image, 20, 20, 200, 140, token);
        using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
        var save = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = SourceLimit,
            ImageCompression = PdfContentCompression.Flate, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, save, token).ConfigureAwait(false); else builder.Save(output, save, token);
        return output.ToArray();
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}

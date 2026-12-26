using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterIccSample
{
    internal static readonly string[] Recipes = ["v2-gray", "v4-gray", "v2-rgb", "v4-rgb",
        "v2-rgb-forward", "v4-rgb-forward", "rgb-lut16", "cmyk-lut16", "gray-mab", "rgb-mab", "cmyk-mab",
        "rgb-perceptual", "rgb-saturation", "rgb-absolute", "default-rgb", "default-cmyk", "indexed-icc",
        "spot-function2", "spot-function3", "devicen-function0", "spot-all", "spot-none",
        "devicen-none-slot", "devicen-all-none", "nchannel-rgb", "devicen-cubic", "devicen-cubic-small-axis", "devicen-packed-reverse",
        "indexed-rgb-matte-nearest", "indexed-rgb-matte-smooth", "indexed-icc-matte-nearest", "indexed-icc-matte-smooth", "gray-lut8-compatibility"];
    internal static readonly string[] Controls = ["function-cap"];
    internal static byte[] Source(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        bool spot = recipe.StartsWith("spot-", StringComparison.Ordinal),
            deviceN = recipe.StartsWith("devicen-", StringComparison.Ordinal) || recipe == "nchannel-rgb";
        bool indexed = recipe.StartsWith("indexed-", StringComparison.Ordinal);
        bool matte = recipe.Contains("-matte-", StringComparison.Ordinal);
        string? profileName = recipe switch {
            "rgb-perceptual" or "rgb-saturation" or "rgb-absolute" or "default-rgb" or "indexed-icc" => "v4-rgb",
            "default-cmyk" => "cmyk-lut16", "gray-lut8-compatibility" => "gray-lut8",
            "indexed-rgb-matte-nearest" or "indexed-rgb-matte-smooth" => null,
            "indexed-icc-matte-nearest" or "indexed-icc-matte-smooth" => "v4-rgb",
            _ => spot || deviceN ? null : recipe
        };
        int components = profileName?.Contains("cmyk", StringComparison.Ordinal) == true ? 4
            : profileName?.Contains("gray", StringComparison.Ordinal) == true ? 1 : 3;
        byte[]? profile = null;
        if (profileName is not null) {
            using var input = typeof(RasterIccSample).Assembly.GetManifestResourceStream("sample-color/" + profileName + ".icc")
                ?? throw new InvalidOperationException("The original ICC sample asset is missing.");
            if (input.Length > 8192) throw new InvalidOperationException("The original ICC sample exceeds its allowance.");
            profile = new byte[checked((int)input.Length)]; input.ReadExactly(profile); token.ThrowIfCancellationRequested();
        }
        string color = "[/ICCBased 5 0 R]";
        if (recipe == "indexed-icc") color = "[/Indexed " + color + " 3 <FF000000FF000000FFFFFFFF>]";
        if (matte) color = "[/Indexed " + (profile is null ? "/DeviceRGB" : color) + " 3 <FFBFBF 7FFF7F 3F3FFF FFFFFF>]";
        string function2 = "<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [.1 .2 .8] /N 1 >>";
        if (spot) {
            string function = recipe == "spot-function3"
                ? "<< /FunctionType 3 /Domain [0 1] /Functions [" + function2 + " " + function2 + "] /Bounds [.5] /Encode [0 1 1 0] >>"
                : function2;
            string name = recipe == "spot-all" ? "All" : recipe == "spot-none" ? "None" : "AMSpot";
            color = "[/Separation /" + name + " /DeviceRGB " + function + "]"; components = 1;
        }
        if (deviceN) {
            string names = recipe switch {
                "devicen-none-slot" => "/AMInkA /None", "devicen-all-none" => "/None /None",
                "nchannel-rgb" => "/AMR /AMG /AMB", _ => "/AMInkA /AMInkB"
            };
            string attributes = recipe == "nchannel-rgb"
                ? " << /Subtype /NChannel /Process << /ColorSpace /DeviceRGB /Components [/AMR /AMG /AMB] >> >>" : "";
            color = "[/DeviceN [" + names + "] /DeviceRGB 5 0 R" + attributes + "]";
            components = recipe == "nchannel-rgb" ? 3 : 2;
        }
        string intent = recipe switch {
            "rgb-perceptual" => "Perceptual", "rgb-saturation" => "Saturation",
            "rgb-absolute" => "AbsoluteColorimetric", _ => "RelativeColorimetric"
        };
        string defaults = recipe == "default-rgb" ? "/DefaultRGB [/ICCBased 5 0 R] "
            : recipe == "default-cmyk" ? "/DefaultCMYK [/ICCBased 5 0 R] " : "";
        string setColor = recipe == "default-rgb" ? "rg" : recipe == "default-cmyk" ? "k" : spot || deviceN ? "scn" : "sc";
        string[] values = indexed ? ["0", "1", "2"] : components switch {
            1 => [".15", ".5", ".85"], 2 => ["0 0", ".5 .5", "1 1"],
            4 => [".1 .2 .4 .1", ".4 .1 .2 .3", ".2 .4 .1 .5"], _ => [".8 .2 .1", ".1 .8 .2", ".2 .1 .8"]
        };
        var content = new StringBuilder("/" + intent + " ri\n");
        if (recipe is "spot-none" or "devicen-all-none")
            content.Append("/DeviceRGB cs .8 .2 .1 sc 0 0 240 180 re f\n");
        if (defaults.Length == 0) content.Append("/C cs\n");
        for (int i = 0; i < values.Length; i++) {
            token.ThrowIfCancellationRequested();
            content.Append(values[i]).Append(' ').Append(setColor).Append('\n')
                .Append((15 + i * 75).ToString(CultureInfo.InvariantCulture)).Append(" 105 60 55 re f\n");
        }
        bool image = !spot && !deviceN;
        if (image) content.Append("q 200 0 0 65 20 20 cm /Image Do Q\n");
        using var output = new MemoryStream(new byte[65536], true); output.SetLength(0);
        var offsets = new List<long>(7) { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /ColorSpace << /C " + color + " " + defaults + ">> "
            + (image ? "/XObject << /Image 6 0 R >> " : "") + ">> /Contents 4 0 R >>");
        Stream("", Encoding.ASCII.GetBytes(content.ToString()));
        if (profile is not null) Stream("/N " + components.ToString(CultureInfo.InvariantCulture), profile);
        else if (matte) Object("null"); // Keep the fixed image/mask references at6/7.
        if (deviceN) {
            if (recipe == "nchannel-rgb") {
                var samples = new byte[24];
                for (int point = 0; point < 8; point++) {
                    token.ThrowIfCancellationRequested();
                    samples[point * 3] = (byte)((point & 1) * 255);
                    samples[point * 3 + 1] = (byte)(((point >> 1) & 1) * 255);
                    samples[point * 3 + 2] = (byte)(((point >> 2) & 1) * 255);
                }
                Stream("/FunctionType 0 /Domain [0 1 0 1 0 1] /Range [0 1 0 1 0 1] /Size [2 2 2] /BitsPerSample 8 /Order 1", samples);
            }
            else if (recipe is "devicen-cubic" or "devicen-cubic-small-axis") {
                int rows = recipe == "devicen-cubic" ? 4 : 2;
                var samples = new byte[4 * rows * 3];
                for (int row = 0; row < rows; row++) for (int col = 0; col < 4; col++) {
                    token.ThrowIfCancellationRequested(); int at = (row * 4 + col) * 3;
                    samples[at] = (byte)(col % 2 == 0 ? 24 : 232);
                    samples[at + 1] = (byte)(row * 255 / (rows - 1));
                    samples[at + 2] = (byte)(255 - col * 64);
                }
                Stream("/FunctionType 0 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] /Size [4 " + N(rows) + "] /BitsPerSample 8 /Order 3", samples);
            }
            else if (recipe == "devicen-packed-reverse")
                Stream("/FunctionType 0 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] /Size [2 2] /BitsPerSample 2 /Order 3 /Encode [1 0 1 0] /Decode [1 0 0 1 1 0]", [0xFC, 0x39, 0xC0]);
            else Stream("/FunctionType 0 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] /Size [2 2] /BitsPerSample 8 /Order 1", [255, 255, 255, 32, 80, 200, 200, 64, 32, 32, 32, 32]);
        }
        if (image) {
            byte[] samples = indexed ? [0, 1, 2, 3] : components switch {
                1 => [0, 85, 170, 255], 4 => [0, 64, 128, 0, 128, 0, 64, 64, 64, 128, 0, 128, 0, 0, 0, 255],
                _ => [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255]
            };
            string imageColor = recipe == "default-rgb" ? "/DeviceRGB" : recipe == "default-cmyk" ? "/DeviceCMYK" : color;
            Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /Interpolate "
                + (recipe.EndsWith("-nearest", StringComparison.Ordinal) ? "false" : "true") + " /ColorSpace " + imageColor
                + (indexed ? " /Decode [0 255]" : "") + (matte ? " /SMask 7 0 R" : ""), samples);
            if (matte) Stream("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Interpolate false /Matte [1 1 1]", [64, 128, 192, 255]);
        }
        long xref = output.Position;
        Write("xref\n0 " + N(offsets.Count) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + N(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + N(xref) + "\n%%EOF\n");
        token.ThrowIfCancellationRequested(); return output.ToArray();

        void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void Stream(string entries, byte[] bytes) {
            Begin(); Write("<< " + entries + " /Length " + N(bytes.Length) + " >>\nstream\n");
            for (int i = 0; i < bytes.Length; i += 1024) {
                token.ThrowIfCancellationRequested(); output.Write(bytes, i, Math.Min(1024, bytes.Length - i));
            }
            Write("\nendstream\nendobj\n");
        }
        void Write(string text) { token.ThrowIfCancellationRequested(); output.Write(Encoding.ASCII.GetBytes(text)); }
    }
    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
}

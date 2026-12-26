using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterColorSample
{
    internal static readonly string[] Recipes = ["calgray-linear", "calgray-gamma", "calgray-blackpoint",
        "calrgb-identity", "calrgb-columns", "calrgb-gamma", "lab-range", "lab-clamp",
        "relative-white", "absolute-white", "perceptual", "saturation", "default-gray", "default-rgb",
        "indexed-string", "indexed-stream", "indexed-lab", "indexed-image",
        "calgray-image", "calrgb-image", "lab-image", "default-rgb-image", "calibrated-stencil",
        "calgray-matte", "calrgb-matte", "default-rgb-matte"];
    internal static readonly string[] InputControls = ["cmyk-no-profile", "calibrated-degenerate"];
    private const int ColorInputLimit = 262144;
    private const string ColorD50 = ".9642 1 .8249";
    private const string ColorColumns = ".4361 .2225 .0139 .3851 .7169 .0971 .1431 .0606 .7141";

    internal static byte[] Source(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        return ColorInput(recipe, token);
    }

    internal static string Construction(string recipe) => recipe switch {
        "calgray-linear" => "CalGray with explicit white point and default gamma; three native fill and stroke levels.",
        "calgray-gamma" => "CalGray gamma 2.2, contrasting with the linear recipe at the same operands.",
        "calgray-blackpoint" => "CalGray nonzero diffuse BlackPoint [.02 .02 .02] and gamma 1.8.",
        "calrgb-identity" => "CalRGB default identity matrix and unit gammas; XYZ columns are not inferred from RGB primaries.",
        "calrgb-columns" => "CalRGB explicit D50 white and nine column-ordered XYZ matrix values.",
        "calrgb-gamma" => "CalRGB explicit columns with distinct component gammas [.8 1.8 2.4].",
        "lab-range" => "Lab declared a/b ranges [-40 60 -30 50], using actual L/a/b operands.",
        "lab-clamp" => "Lab finite operands beyond declared L/a/b domains exercise component clamping.",
        "relative-white" => "D50 CalRGB under RelativeColorimetric; diffuse white adapts to screen white.",
        "absolute-white" => "The same D50 CalRGB operands under AbsoluteColorimetric retain the source white cast.",
        "perceptual" => "CalRGB Perceptual uses the selected relative mapping and reports CalibratedIntentRelativeMapping.",
        "saturation" => "CalRGB Saturation uses the selected relative mapping and reports CalibratedIntentRelativeMapping.",
        "default-gray" => "DeviceGray g/G operands pass unchanged through the resource DefaultGray CalGray gamma 2.2.",
        "default-rgb" => "DeviceRGB rg/RG operands pass unchanged through resource DefaultRGB calibrated columns/gammas.",
        "indexed-string" => "Indexed RGB lookup stored as an exact hex byte string; fractional indices round and clamp.",
        "indexed-stream" => "The same Indexed RGB lookup is an original unfiltered indirect stream.",
        "indexed-lab" => "Indexed Lab lookup bytes expand to L [0,100], a [-40,60], b [-30,50] before conversion.",
        "indexed-image" => "Two enlarged 2x2 Indexed images compare nearest and bilinear expanded palette colors.",
        "calgray-image" => "Native CalGray 8-bit samples compare nearest and bilinear filtering before gamma/color conversion.",
        "calrgb-image" => "Native CalRGB image samples preserve calibrated matrix columns and component gamma after filtering.",
        "lab-image" => "Native Lab image Decode maps bytes into L [0,100], a [-40,60], b [-30,50] before filtering/conversion.",
        "default-rgb-image" => "DeviceRGB image samples consume the actual resource DefaultRGB calibrated replacement.",
        "calibrated-stencil" => "One-bit stencil coverage paints the current calibrated nonstroking color, comparing interpolation flags.",
        "calgray-matte" => "CalGray image samples preblend with white using alpha bytes64/128/192/255, then native recovery precedes gamma conversion.",
        "calrgb-matte" => "CalRGB white-Matte preblends restore native components before calibrated gamma/matrix conversion.",
        "default-rgb-matte" => "A DeviceRGB image with white Matte consumes DefaultRGB calibrated replacement after native recovery.",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    internal static byte[] ControlSource(string control, CancellationToken token)
    {
        if (Array.IndexOf(InputControls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        return ColorInput(control, token);
    }

    internal static string ControlReason(string control) => control switch {
        "cmyk-no-profile" => "I47-cmyk-profile-required",
        "calibrated-degenerate" => "CalibratedMappingDegenerate",
        _ => throw new ArgumentOutOfRangeException(nameof(control))
    };

    private static byte[] ColorInput(string recipe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string cal = "[/CalRGB << /WhitePoint [" + ColorD50 + "] /Matrix [" + ColorColumns + "] >>]";
        string definition = recipe switch {
            "calgray-linear" => "[/CalGray << /WhitePoint [1 1 1] >>]",
            "calgray-gamma" or "default-gray" or "calgray-image" or "calgray-matte" => "[/CalGray << /WhitePoint [1 1 1] /Gamma 2.2 >>]",
            "calgray-blackpoint" => "[/CalGray << /WhitePoint [1 1 1] /BlackPoint [.02 .02 .02] /Gamma 1.8 >>]",
            "calibrated-degenerate" => "[/CalGray << /WhitePoint [1 1 1] /BlackPoint [1 0 0] >>]",
            "calrgb-identity" => "[/CalRGB << /WhitePoint [1 1 1] >>]",
            "calrgb-gamma" or "default-rgb" or "calrgb-image" or "default-rgb-image" or "calibrated-stencil" or "calrgb-matte" or "default-rgb-matte" => "[/CalRGB << /WhitePoint [" + ColorD50 + "] /Gamma [.8 1.8 2.4] /Matrix [" + ColorColumns + "] >>]",
            "lab-range" or "lab-clamp" or "lab-image" => "[/Lab << /WhitePoint [" + ColorD50 + "] /Range [-40 60 -30 50] >>]",
            "indexed-string" or "indexed-image" => "[/Indexed /DeviceRGB 3 <E0202040D0303040E0F0D020>]",
            "indexed-stream" => "[/Indexed /DeviceRGB 3 5 0 R]",
            "indexed-lab" => "[/Indexed [/Lab << /WhitePoint [" + ColorD50 + "] /Range [-40 60 -30 50] >>] 3 <30000080FF008000FFF08080>]",
            "cmyk-no-profile" => "/DeviceCMYK",
            _ => cal
        };
        bool gray = recipe.StartsWith("calgray-", StringComparison.Ordinal) || recipe is "default-gray" or "calibrated-degenerate";
        bool indexed = recipe.StartsWith("indexed-", StringComparison.Ordinal);
        string[] values = gray ? [".15", ".5", ".9"] : indexed ? [".4", "1.6", "9"]
            : recipe is "lab-range" or "lab-image" ? ["30 -30 -20", "60 45 35", "90 0 0"]
            : recipe == "lab-clamp" ? ["-10 -90 -70", "55 120 90", "120 0 0"]
            : recipe == "cmyk-no-profile" ? ["0 .8 .6 0", ".7 0 .5 .1", ".5 .4 0 .2"]
            : [".8 .2 .15", ".2 .7 .3", "1 1 1"];
        string intent = recipe switch {
            "absolute-white" => "AbsoluteColorimetric", "perceptual" => "Perceptual",
            "saturation" => "Saturation", _ => "RelativeColorimetric"
        };
        string resources = "/ColorSpace << /C " + definition;
        if (recipe == "default-gray") resources += " /DefaultGray " + definition;
        if (recipe is "default-rgb" or "default-rgb-image" or "default-rgb-matte") resources += " /DefaultRGB " + definition;
        resources += " >>";
        bool matteImage = recipe is "calgray-matte" or "calrgb-matte" or "default-rgb-matte";
        bool image = matteImage || recipe is "indexed-image" or "calgray-image" or "calrgb-image" or "lab-image" or "default-rgb-image" or "calibrated-stencil";
        if (image) resources += " /XObject << /Near 5 0 R /Smooth 6 0 R >>";
        var content = new StringBuilder("/" + intent + " ri\n3 w\n");
        for (int i = 0; i < 3; i++) {
            token.ThrowIfCancellationRequested();
            content.Append("q\n");
            if (recipe == "default-gray") content.Append(values[i]).Append(" g ").Append(values[2 - i]).Append(" G\n");
            else if (recipe is "default-rgb" or "default-rgb-image" or "default-rgb-matte") content.Append(values[i]).Append(" rg ").Append(values[2 - i]).Append(" RG\n");
            else content.Append("/C cs /C CS\n").Append(values[i]).Append(" sc ").Append(values[2 - i]).Append(" SC\n");
            int x = 15 + 75 * i;
            content.Append(Number(x)).Append(" 110 60 50 re B\n")
                .Append(Number(x)).Append(" 95 m ").Append(Number(x + 60)).Append(" 95 l S\nQ\n");
        }
        if (recipe == "calibrated-stencil") content.Append("/C cs .8 .2 .15 sc\n");
        if (image) content.Append("q 95 0 0 65 15 15 cm /Near Do Q\nq 95 0 0 65 130 15 cm /Smooth Do Q\n");
        using var output = new MemoryStream(new byte[ColorInputLimit], true);
        output.SetLength(0);
        var offsets = new List<long>(7) { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << " + resources + " >> /Contents 4 0 R >>");
        StreamObject("", Encoding.ASCII.GetBytes(content.ToString()));
        if (recipe == "indexed-stream") StreamObject("", [224, 32, 32, 64, 208, 48, 48, 64, 224, 240, 208, 32]);
        if (image) {
            string entries = "/Type /XObject /Subtype /Image /Width 2 /Height 2 ";
            byte[] samples;
            if (recipe == "calibrated-stencil") { entries += "/ImageMask true /BitsPerComponent 1"; samples = [0x40, 0x80]; }
            else {
                entries += "/ColorSpace " + (recipe is "default-rgb-image" or "default-rgb-matte" ? "/DeviceRGB" : definition) + " /BitsPerComponent 8";
                if (recipe == "indexed-image") { entries += " /Decode [0 255]"; samples = [0, 1, 2, 3]; }
                else if (recipe == "calgray-image") { entries += " /Decode [0 1]"; samples = [0, 85, 170, 255]; }
                else if (recipe == "lab-image") { entries += " /Decode [0 100 -40 60 -30 50]"; samples = [64, 0, 0, 128, 255, 0, 128, 0, 255, 255, 128, 128]; }
                else samples = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];
                if (matteImage) {
                    entries += " /SMask 7 0 R";
                    samples = recipe == "calgray-matte" ? [191, 255, 63, 255]
                        : [255, 191, 191, 127, 255, 127, 63, 63, 255, 255, 255, 255];
                }
            }
            StreamObject(entries + " /Interpolate false", samples);
            StreamObject(entries + " /Interpolate true", samples);
            if (matteImage) StreamObject("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte " +
                (recipe == "calgray-matte" ? "[1]" : "[1 1 1]"), [64, 128, 192, 255]);
        }
        long xref = output.Position;
        Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
        token.ThrowIfCancellationRequested();
        return output.ToArray();

        void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(Number(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void StreamObject(string entries, byte[] bytes) {
            Begin(); Write("<< " + entries + " /Length " + Number(bytes.Length) + " >>\nstream\n");
            for (int at = 0; at < bytes.Length; at += 1024) {
                token.ThrowIfCancellationRequested(); output.Write(bytes, at, Math.Min(1024, bytes.Length - at));
            }
            Write("\nendstream\nendobj\n");
        }
        void Write(string text) {
            token.ThrowIfCancellationRequested();
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            if (bytes.Length > ColorInputLimit - output.Position) throw new InvalidOperationException("The fixed color input exceeds its allowance.");
            output.Write(bytes);
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}

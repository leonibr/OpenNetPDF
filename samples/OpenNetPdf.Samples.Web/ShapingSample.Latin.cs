namespace OpenNetPdf.Samples.Web;

internal static partial class ShapingSample
{
    private static string Text(string preset) => preset switch
    {
        "latin-mark" => "a\u0301",
        "latin-stacked-marks" => "a\u0301\u0323",
        "unsupported" => "\u03a9",
        "glyph-quota" => "office fi ffi",
        "latin-ligatures" or "latin-stamps" => "office fi ffi",
        _ => ArabicText(preset)
    };
}

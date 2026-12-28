namespace OpenNetPdf.Samples.Web;

internal static partial class ShapingSample
{
    private static string ArabicText(string preset) => preset switch
    {
        "arabic-joined" or "arabic-stamps" => "\u0633\u0644\u0627\u0645",
        "arabic-lam-alef" => "\u0644\u0627",
        "arabic-vocalized" => "\u0628\u0650\u0633\u0652\u0645\u0650",
        "arabic-zwj" => "\u0628\u200d\u0628",
        "arabic-zwnj" => "\u0628\u200c\u0628",
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };
}

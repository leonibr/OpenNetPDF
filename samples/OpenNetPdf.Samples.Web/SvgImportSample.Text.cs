namespace OpenNetPdf.Samples.Web;

internal static partial class SvgImportSample
{
    // Fixed teaching inputs only: source characters remain intact for the native shaping plan.
    // Position/rotation lists use separate Latin letters rather than splitting a shaped cluster.
    private static string TextSource(string recipe) => Wrap(recipe switch
    {
        "text-basic" => "<text x='20' y='85' font-family='ABeeZee' font-size='30' fill='navy'>Native SVG text</text>",
        "text-tspan-style" => "<text x='20' y='85' font-family='ABeeZee' font-size='24' fill='navy'>One <tspan fill='teal' font-size='32'>styled</tspan> line</text>",
        "text-positions" => "<text x='25 80 140 205' y='55 80 105 80' dx='0 3 0 -3' dy='0 0 3 0' font-family='ABeeZee' font-size='30' fill='teal'>ABCD</text>",
        "text-anchor" => "<path d='M150 15 V145' stroke='silver'/><g font-family='ABeeZee' font-size='23' fill='navy'><text x='150' y='45' text-anchor='start'>Start</text><text x='150' y='90' text-anchor='middle'>Middle</text><text x='150' y='135' text-anchor='end'>End</text></g>",
        "text-bidi" => "<text x='275' y='90' direction='rtl' unicode-bidi='embed' xml:lang='ar' font-family='Amiri' font-size='32' fill='navy'>مرحبا بالعالم</text>",
        "text-rotate" => "<text x='30 80 130 180 230' y='90' rotate='-20 -10 0 10 20' font-family='ABeeZee' font-size='32' fill='teal'>ABCDE</text>",
        "text-space" => "<g font-family='ABeeZee' font-size='22' fill='navy'><text x='20' y='55'>A   B   C</text><text x='20' y='110' xml:space='preserve'>A   B   C</text></g>",
        "text-spacing" => "<g font-family='ABeeZee' font-size='22' fill='teal'><text x='20' y='55'>Wide words</text><text x='20' y='110' letter-spacing='2' word-spacing='9'>Wide words</text></g>",
        "text-length-spacing" => "<g font-family='ABeeZee' font-size='24' fill='navy'><text x='25' y='55'>Spacing</text><text x='25' y='115' textLength='245' lengthAdjust='spacing'>Spacing</text></g>",
        "text-length-glyphs" => "<g font-family='ABeeZee' font-size='24' fill='teal'><text x='25' y='55'>Glyph scale</text><text x='25' y='115' textLength='245' lengthAdjust='spacingAndGlyphs'>Glyph scale</text></g>",
        "text-path" => "<defs><path id='baseline' d='M20 110 C90 25 210 25 280 110'/></defs><text font-family='ABeeZee' font-size='22' fill='navy'><textPath href='#baseline'>Along a curve</textPath></text>",
        "text-path-offset" => "<defs><path id='baseline' d='M20 110 C90 25 210 25 280 110'/></defs><text font-family='ABeeZee' font-size='22' fill='teal'><textPath href='#baseline' startOffset='25%'>Offset text</textPath></text>",
        "text-path-closed" => "<defs><path id='loop' d='M40 120 L40 35 L260 35 L260 120 Z'/></defs><text font-family='ABeeZee' font-size='20' fill='navy'><textPath href='#loop' startOffset='95'>A closed path</textPath></text>",
        "text-path-decoration" => "<defs><path id='decorated' d='M20 110 C90 30 210 30 280 110'/></defs><text font-family='AMSerif' font-size='24' fill='navy' text-decoration='underline line-through'><textPath href='#decorated'>Curved decoration</textPath></text>",
        "text-decoration" => "<g font-family='AMSerif' font-size='27' fill='navy'><text x='20' y='55' text-decoration='underline'>Underline</text><text x='20' y='115' text-decoration='line-through'>Strike through</text></g>",
        "text-stroke" => "<text x='20' y='100' font-family='ABeeZee' font-size='48' fill='none' stroke='navy' stroke-width='1.2' stroke-linejoin='round'>Outline</text>",
        "text-gradient" => "<defs><linearGradient id='letters' x1='0%' y1='0%' x2='100%' y2='0%'><stop offset='0' stop-color='navy'/><stop offset='1' stop-color='teal'/></linearGradient></defs><text x='20' y='100' font-family='ABeeZee' font-size='42' fill='url(#letters)'>Gradient</text>",
        "text-opacity" => "<rect x='15' y='25' width='270' height='110' fill='gold'/><g opacity='.55' font-family='ABeeZee' font-size='38'><text x='25' y='80' fill='navy'>Overlap</text><text x='65' y='105' fill='purple'>Overlap</text></g>",
        "text-composite" => "<text x='20' y='100' font-family='AMSerif' font-size='40' fill='navy'>Á é Å ñ ö</text>",
        "text-japanese" => "<text x='20' y='95' font-family='AMJapanese' font-size='30' xml:lang='ja' fill='navy'>日本語の文字</text>",
        "text-chinese" => "<text x='20' y='95' font-family='AMChinese' font-size='34' xml:lang='zh-Hans' fill='teal'>简体中文</text>",
        "text-korean" => "<text x='20' y='95' font-family='AMKorean' font-size='32' xml:lang='ko' fill='navy'>한글 문자</text>",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    });

    // Registration labels exactly match the authored family attributes; no host-font lookup.
    private static (string Family, string Resource, int MaxInputBytes)[] TextFonts(string recipe) => recipe switch
    {
        "text-bidi" => [("Amiri", "sample-i28-amiri.ttf", 4194304)],
        "text-decoration" or "text-composite" or "text-path-decoration" => [("AMSerif", "sample-i28-amserif.ttf", 4194304)],
        "text-japanese" => [("AMJapanese", "sample-i29-amjapanese.ttf", 4194304)],
        "text-chinese" => [("AMChinese", "sample-i29-amchinese.ttf", 33554432)],
        "text-korean" => [("AMKorean", "sample-i29-amkorean.ttf", 4194304)],
        "text-basic" or "text-tspan-style" or "text-positions" or "text-anchor" or "text-rotate"
            or "text-space" or "text-spacing" or "text-length-spacing" or "text-length-glyphs"
            or "text-path" or "text-path-offset" or "text-path-closed" or "text-stroke"
            or "text-gradient" or "text-opacity" => [("ABeeZee", "sample-abeezee.ttf", 65536)],
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };
}

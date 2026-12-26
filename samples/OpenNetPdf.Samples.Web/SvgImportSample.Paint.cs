namespace OpenNetPdf.Samples.Web;

internal static partial class SvgImportSample
{
    private static string PaintSource(string recipe) => recipe switch {
        "paint-linear" => Gradient("linearGradient", "", Stops),
        "paint-linear-alpha" => Gradient("linearGradient", "", "<stop offset='0' stop-color='red' stop-opacity='0'/><stop offset='1' stop-color='navy' stop-opacity='.8'/>"),
        "paint-hard-stops" => Gradient("linearGradient", "", "<stop offset='0' stop-color='navy'/><stop offset='.5' stop-color='navy'/><stop offset='.5' stop-color='orange'/><stop offset='1' stop-color='orange'/>"),
        "paint-repeat" => Gradient("linearGradient", "x2='.2' spreadMethod='repeat'", Stops),
        "paint-reflect" => Gradient("linearGradient", "x2='.2' spreadMethod='reflect'", Stops),
        "paint-linear-rgb" => Gradient("linearGradient", "color-interpolation='linearRGB'", "<stop offset='0' stop-color='black'/><stop offset='1' stop-color='white'/>"),
        "paint-radial" => Gradient("radialGradient", "", Stops),
        "paint-radial-focus" => Gradient("radialGradient", "fx='.3' fy='.35' r='.3' spreadMethod='reflect'", Stops),
        "paint-radial-boundary-repeat" => Gradient("radialGradient", "cx='.5' cy='.5' r='.25' fx='.75' fy='.5' spreadMethod='repeat'", Stops),
        "paint-inherit" => Wrap("<defs><linearGradient id='base'>" + Stops + "</linearGradient><linearGradient id='g' href='#base' x1='0' y1='1' x2='1' y2='0'/></defs>" + GradientShape),
        "paint-transform" => Gradient("linearGradient", "gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='100' y2='0' gradientTransform='translate(50 20) rotate(25)'", Stops),
        "paint-stroke" => Wrap("<defs><linearGradient id='g'>" + Stops + "</linearGradient></defs><path d='M20 120 Q150 -40 280 120' fill='none' stroke='url(#g)' stroke-width='16' stroke-linecap='round'/>"),
        "paint-pattern-userspace" => Pattern("patternUnits='userSpaceOnUse' width='24' height='24' patternTransform='rotate(15)'", "<rect width='24' height='24' fill='white'/><circle cx='12' cy='12' r='7' fill='teal'/>"),
        "paint-pattern-bbox" => Pattern("width='.2' height='.25' patternContentUnits='objectBoundingBox'", "<rect width='.2' height='.25' fill='white'/><path d='M0 0 L.2 .25 M.2 0 L0 .25' fill='none' stroke='purple' stroke-width='.015'/>"),
        "paint-markers" => Wrap("<defs><marker id='arrow' markerWidth='7' markerHeight='7' refX='6' refY='3.5' orient='auto' markerUnits='strokeWidth' viewBox='0 0 7 7'><path d='M0 0 L7 3.5 L0 7 Z' fill='purple'/></marker></defs><path d='M25 120 L110 35 L190 110 L270 40' fill='none' stroke='teal' stroke-width='5' marker-start='url(#arrow)' marker-mid='url(#arrow)' marker-end='url(#arrow)'/>"),
        "paint-clip-union" => Wrap("<defs><clipPath id='clip'><circle cx='100' cy='80' r='55'/><rect x='100' y='35' width='150' height='90'/></clipPath></defs><rect x='10' y='10' width='280' height='140' fill='teal' clip-path='url(#clip)'/>"),
        "paint-clip-evenodd" => Wrap("<defs><clipPath id='clip'><path clip-rule='evenodd' d='M20 20 H280 V140 H20 Z M80 50 H220 V110 H80 Z'/><circle cx='150' cy='80' r='20'/></clipPath></defs><rect width='300' height='160' fill='purple' clip-path='url(#clip)'/>"),
        "paint-mask" => Wrap("<defs><linearGradient id='fade'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='lime'/></linearGradient><mask id='mask' maskUnits='userSpaceOnUse' x='0' y='0' width='300' height='160' color-interpolation='sRGB'><rect width='300' height='160' fill='url(#fade)'/><circle cx='80' cy='80' r='35' fill='white'/></mask></defs><g opacity='.7' mask='url(#mask)'><rect x='10' y='10' width='180' height='140' fill='teal'/><rect x='110' y='30' width='180' height='100' fill='purple'/></g>"),
        "paint-mask-linear-rgb" => Wrap("<defs><mask id='mask' maskUnits='userSpaceOnUse' x='0' y='0' width='300' height='160' color-interpolation='linearRGB'><g color-interpolation='sRGB'><rect x='10' y='10' width='180' height='140' fill='red' fill-opacity='.5'/><rect x='110' y='30' width='180' height='100' fill='lime' fill-opacity='.5'/></g></mask></defs><rect width='300' height='160' fill='navy' mask='url(#mask)'/>"),
        "paint-marker-degenerate" => Wrap("<defs><marker id='arrow' markerWidth='7' markerHeight='7' refX='6' refY='3.5' orient='auto' viewBox='0 0 7 7'><path d='M0 0 L7 3.5 L0 7 Z' fill='purple'/></marker></defs><path d='M25 80 L25 80 C25 80 70 20 100 80 L25 80 Z M170 100 L170 100 L250 40 L170 100' fill='none' stroke='teal' stroke-width='3' marker-start='url(#arrow)' marker-mid='url(#arrow)' marker-end='url(#arrow)'/>"),
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };
    private const string Stops = "<stop offset='0' stop-color='navy'/><stop offset='.5' stop-color='teal'/><stop offset='1' stop-color='orange'/>";
    private const string GradientShape = "<rect x='15' y='15' width='270' height='130' rx='18' fill='url(#g)'/>";
    private static string Gradient(string kind, string attributes, string stops)
        => Wrap("<defs><" + kind + " id='g' " + attributes + ">" + stops + "</" + kind + "></defs>" + GradientShape);
    private static string Pattern(string attributes, string body)
        => Wrap("<defs><pattern id='p' " + attributes + ">" + body + "</pattern></defs><rect x='15' y='15' width='270' height='130' fill='url(#p)'/>");
}

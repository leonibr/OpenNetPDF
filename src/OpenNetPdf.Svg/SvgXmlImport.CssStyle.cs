using System.Globalization;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private static decimal Alpha(string text,SvgImportBudget b)
    {
        b.Work(text.Length+8);
        if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n))throw b.Malformed("SvgOpacity");
        return b.Number(Math.Clamp(n,0,1));
    }

    private static Dictionary<string,string> InitialValues(Dictionary<string,string> values,SvgImportBudget b)
    {
        foreach(string key in values.Keys)
        {
            b.Work(4);if(!SvgCssCascade.Property(key))continue;
            b.Work(values[key].Length);b.Reserve(64L+2L*values[key].Length);values[key]=values[key].Trim();
            if(values[key].Equals("inherit",StringComparison.OrdinalIgnoreCase)){values[key]="inherit";continue;}
            if(!values[key].Equals("initial",StringComparison.OrdinalIgnoreCase))
            {
                if(key is "stroke-dasharray" or "overflow" or "font-style" or "font-weight" or "font-variant")
                {b.Work(values[key].Length);b.Reserve(64L+2L*values[key].Length);values[key]=values[key].ToLowerInvariant();}
                continue;
            }
            values[key]=key switch {
                "color"=>"black","fill"=>"black","stroke" or "clip-path" or "mask" or "marker-start" or "marker-mid" or "marker-end"=>"none","fill-rule" or "clip-rule"=>"nonzero",
                "stroke-width"=>"1","stroke-linecap"=>"butt","stroke-linejoin"=>"miter","stroke-miterlimit"=>"4",
                "stroke-dasharray"=>"none","stroke-dashoffset"=>"0","opacity" or "fill-opacity" or "stroke-opacity" or "stop-opacity"=>"1",
                "display"=>"inline","visibility"=>"visible","overflow"=>"visible","font-family"=>"serif",
                "font-size"=>"16","font-weight" or "font-style" or "font-variant" or "line-height"=>"normal","stop-color"=>"black",
                "text-anchor"=>"start","letter-spacing" or "word-spacing"=>"normal","text-decoration"=>"none",
                "direction"=>"ltr","unicode-bidi"=>"normal","dominant-baseline" or "alignment-baseline"=>"auto",
                "baseline-shift"=>"baseline","clip"=>"auto","enable-background"=>"accumulate",
                "color-interpolation"=>"sRGB","color-rendering" or "shape-rendering" or "text-rendering" or "image-rendering"=>"auto",
                "font-stretch"=>"normal","font-size-adjust"=>"none","glyph-orientation-horizontal"=>"0",
                "glyph-orientation-vertical"=>"auto","writing-mode"=>"lr-tb","kerning"=>"auto",_=>throw b.Unsupported("SvgCssInitialProperty")};
        }
        return values;
    }

    private static void PaintDependencies(Dictionary<string,string> values,SvgImportBudget b)
    {
        foreach(var pair in values)
        {
            b.Work(pair.Key.Length+pair.Value.Length+1L);string value=pair.Value.Trim();
            if(value.Equals("inherit",StringComparison.OrdinalIgnoreCase))continue;
            if(pair.Key=="enable-background"&&!value.Equals("accumulate",StringComparison.OrdinalIgnoreCase))throw b.Unsupported("I50-enable-background-required");
        }
    }

    private static Paint RgbColor(string text,SvgImportBudget b)
    {
        if(!text.EndsWith(')'))throw b.Malformed("SvgColor");
        b.Reserve(128L+8L*text.Length);string[] pieces=text[4..^1].Split(',');
        if(pieces.Length!=3)throw b.Malformed("SvgColor");
        bool percent=pieces[0].Trim().EndsWith('%');Span<decimal> values=stackalloc decimal[3];
        for(int i=0;i<3;i++)
        {
            string part=pieces[i].Trim();bool p=part.EndsWith('%');if(p!=percent)throw b.Malformed("SvgColor");
            if(p)part=part[..^1];b.Work(part.Length+8);
            if(!double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||!double.IsFinite(n))throw b.Malformed("SvgColor");
            values[i]=b.Number(Math.Clamp(n/(p?100:255),0,1));
        }
        return new(true,values[0],values[1],values[2]);
    }

    // Fixed SVG 1.1 color vocabulary. Linear lookup has a fixed upper bound and
    // avoids a process-wide mutable cache or unaccounted dictionary allocation.
    private const string NamedColors=
        "aliceblue:F0F8FF antiquewhite:FAEBD7 aquamarine:7FFFD4 azure:F0FFFF beige:F5F5DC bisque:FFE4C4 blanchedalmond:FFEBCD blueviolet:8A2BE2 brown:A52A2A burlywood:DEB887 cadetblue:5F9EA0 chartreuse:7FFF00 chocolate:D2691E coral:FF7F50 cornflowerblue:6495ED cornsilk:FFF8DC crimson:DC143C darkblue:00008B darkcyan:008B8B darkgoldenrod:B8860B darkgray:A9A9A9 darkgrey:A9A9A9 darkgreen:006400 darkkhaki:BDB76B darkmagenta:8B008B darkolivegreen:556B2F darkorange:FF8C00 darkorchid:9932CC darkred:8B0000 darksalmon:E9967A darkseagreen:8FBC8F darkslateblue:483D8B darkslategray:2F4F4F darkslategrey:2F4F4F darkturquoise:00CED1 darkviolet:9400D3 deeppink:FF1493 deepskyblue:00BFFF dimgray:696969 dimgrey:696969 dodgerblue:1E90FF firebrick:B22222 floralwhite:FFFAF0 forestgreen:228B22 gainsboro:DCDCDC ghostwhite:F8F8FF gold:FFD700 goldenrod:DAA520 greenyellow:ADFF2F honeydew:F0FFF0 hotpink:FF69B4 indianred:CD5C5C indigo:4B0082 ivory:FFFFF0 khaki:F0E68C lavender:E6E6FA lavenderblush:FFF0F5 lawnGreen:7CFC00 lemonchiffon:FFFACD lightblue:ADD8E6 lightcoral:F08080 lightcyan:E0FFFF lightgoldenrodyellow:FAFAD2 lightgray:D3D3D3 lightgrey:D3D3D3 lightgreen:90EE90 lightpink:FFB6C1 lightsalmon:FFA07A lightseagreen:20B2AA lightskyblue:87CEFA lightslategray:778899 lightslategrey:778899 lightsteelblue:B0C4DE lightyellow:FFFFE0 limegreen:32CD32 linen:FAF0E6 mediumaquamarine:66CDAA mediumblue:0000CD mediumorchid:BA55D3 mediumpurple:9370DB mediumseagreen:3CB371 mediumslateblue:7B68EE mediumspringgreen:00FA9A mediumturquoise:48D1CC mediumvioletred:C71585 midnightblue:191970 mintcream:F5FFFA mistyrose:FFE4E1 moccasin:FFE4B5 navajowhite:FFDEAD oldlace:FDF5E6 olivedrab:6B8E23 orange:FFA500 orangered:FF4500 orchid:DA70D6 palegoldenrod:EEE8AA palegreen:98FB98 paleturquoise:AFEEEE palevioletred:DB7093 papayawhip:FFEFD5 peachpuff:FFDAB9 peru:CD853F pink:FFC0CB plum:DDA0DD powderblue:B0E0E6 rosybrown:BC8F8F royalblue:4169E1 saddlebrown:8B4513 salmon:FA8072 sandybrown:F4A460 seagreen:2E8B57 seashell:FFF5EE sienna:A0522D skyblue:87CEEB slateblue:6A5ACD slategray:708090 slategrey:708090 snow:FFFAFA springgreen:00FF7F steelblue:4682B4 tan:D2B48C thistle:D8BFD8 tomato:FF6347 turquoise:40E0D0 violet:EE82EE wheat:F5DEB3 whitesmoke:F5F5F5 yellowgreen:9ACD32";
    private static Paint NamedColor(string text,SvgImportBudget b)
    {
        ReadOnlySpan<char> source=NamedColors;
        while(!source.IsEmpty)
        {
            int end=source.IndexOf(' ');if(end<0)end=source.Length;var entry=source[..end];int colon=entry.IndexOf(':');
            b.Work(entry.Length+text.Length+1);
            if(entry[..colon].Equals(text,StringComparison.OrdinalIgnoreCase))
            {
                int color=int.Parse(entry[(colon+1)..],NumberStyles.HexNumber,CultureInfo.InvariantCulture);
                return new(true,b.Number((color>>16)/255d),b.Number(((color>>8)&255)/255d),b.Number((color&255)/255d));
            }
            source=end==source.Length?default:source[(end+1)..];
        }
        throw b.Unsupported(text.StartsWith("url(",StringComparison.OrdinalIgnoreCase)?"I50-paint-server-required":"SvgCssColor");
    }
}

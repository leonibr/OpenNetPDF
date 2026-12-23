using System.Globalization;
using System.Xml;

namespace PdfLibrary;

internal sealed record SvgParsedDrawing(decimal Width,decimal Height,int Elements,List<SvgNativeCommand> Commands)
{
    internal SvgRect Bounds {get;init;}=SvgRect.None;
    internal int ExpandedInstances {get;init;}
    internal int Resources {get;init;}
    internal long ResourceBytes {get;init;}
    internal long ImagePixels {get;init;}
    internal long ImageDecodedBytes {get;init;}
}

internal static partial class SvgXmlImport
{
    private const string SvgNamespace="http://www.w3.org/2000/svg";
    private readonly record struct Paint(bool Enabled,decimal R=0,decimal G=0,decimal B=0,bool Current=false,string? Url=null,string? Fallback=null);
    private sealed record Style(Paint Fill,Paint Stroke,decimal Width=1,decimal Cap=0,decimal Join=0,decimal Miter=4,
        PdfFillRule Rule=PdfFillRule.Nonzero,decimal[]? Dash=null,decimal Phase=0,double FontSize=16,string[]? Families=null,
        int Weight=400,bool Italic=false,string Overflow="visible",Paint Color=default,
        decimal Opacity=1,decimal FillOpacity=1,decimal StrokeOpacity=1,bool Display=true,bool Visible=true,string LineHeight="normal",Paint StopColor=default,decimal StopOpacity=1,
        PdfFillRule ClipRule=PdfFillRule.Nonzero,string Interpolation="sRGB",string? ClipPath=null,string? Mask=null,
        string? MarkerStart=null,string? MarkerMid=null,string? MarkerEnd=null,string? Clip=null,
        string Anchor="start",string Direction="ltr",string Bidi="normal",string DominantBaseline="auto",string AlignmentBaseline="auto",
        string BaselineShift="baseline",string LetterSpacing="normal",string WordSpacing="normal",string Decoration="none",string Language="",string Space="default",string Kerning="auto",string WritingMode="lr-tb",
        string FontStretch="normal",string FontSizeAdjust="none",string GlyphOrientation="0",string ImageRendering="auto");
    private readonly record struct Linear(double A,double B,double C,double D)
    {
        internal Linear Concat(SvgNativeCommand m)=>new(A*(double)m.X+C*(double)m.Y,B*(double)m.X+D*(double)m.Y,
            A*(double)m.X2+C*(double)m.Y2,B*(double)m.X2+D*(double)m.Y2);
        internal double Bound=>Math.Sqrt(Math.Max(Math.Abs(A)+Math.Abs(B),Math.Abs(C)+Math.Abs(D))
            *Math.Max(Math.Abs(A)+Math.Abs(C),Math.Abs(B)+Math.Abs(D)));
    }
    internal static async ValueTask<SvgParsedDrawing> Parse(byte[] bytes,int length,SvgImportBudget budget,PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings,bool asynchronous,long readerEnvelope)
    {
        SvgDocument document;try{document=ReadDocument(bytes,length,budget);}finally{budget.Release(readerEnvelope);}
        budget.Reserve(4096);var preparation=new ResourcePreparation(budget,builder,asynchronous);
        await preparation.Prepare(document).ConfigureAwait(false);
        return Layout(document.Root,preparation.Ids,preparation.Elements,budget,builder,bindings,document.Css) with
        {Resources=preparation.ResourceCount,ResourceBytes=preparation.ResourceBytes,ImagePixels=preparation.ImagePixels,ImageDecodedBytes=preparation.ImageBytes};
    }

    private static void ValidateAttributes(string element,Dictionary<string,string> attributes,SvgImportBudget b)
    {
        string shape=element switch {"svg"=>"x|y|width|height|version|viewBox|preserveAspectRatio|overflow","symbol"=>"viewBox|preserveAspectRatio|overflow",
            "linearGradient"=>"x1|y1|x2|y2|gradientUnits|gradientTransform|spreadMethod|href",
            "radialGradient"=>"cx|cy|r|fx|fy|gradientUnits|gradientTransform|spreadMethod|href","stop"=>"offset",
            "pattern"=>"x|y|width|height|patternUnits|patternContentUnits|patternTransform|viewBox|preserveAspectRatio|href",
            "clipPath"=>"clipPathUnits","mask"=>"x|y|width|height|maskUnits|maskContentUnits",
            "marker"=>"markerUnits|markerWidth|markerHeight|refX|refY|orient|viewBox|preserveAspectRatio",
            "text" or "tspan"=>"x|y|dx|dy|rotate|textLength|lengthAdjust|xml:space|xml:lang",
            "textPath"=>"href|startOffset|method|spacing|textLength|lengthAdjust|xml:space|xml:lang",
            "style"=>"type|media","image"=>"x|y|width|height|href|preserveAspectRatio","use"=>"x|y|width|height|href","path"=>"d|pathLength","rect"=>"x|y|width|height|rx|ry",
            "circle"=>"cx|cy|r","ellipse"=>"cx|cy|rx|ry","line"=>"x1|y1|x2|y2","polyline" or "polygon"=>"points",_=>""};
        foreach(string key in attributes.Keys)
        {
            b.Work(key.Length+64);
            if(SvgCssCascade.Property(key)||key is "xml:space" or "xml:lang")continue;
            if(key is "class" or "style" or "color" or "display" or "visibility" or "opacity" or "fill-opacity" or "stroke-opacity" or "clip-rule" or "stop-color" or "stop-opacity" or "id" or "transform" or "fill" or "stroke" or "fill-rule" or "stroke-width" or "stroke-linecap"
                or "stroke-linejoin" or "stroke-miterlimit" or "stroke-dasharray" or "stroke-dashoffset"
                or "font-size" or "font-family" or "font-weight" or "font-style" or "overflow")continue;
            bool allowed=false;foreach(string name in shape.Split('|')){b.Work(1);if(key==name){allowed=true;break;}}
            if(!allowed)throw b.Unsupported("I50-attribute-"+key);
        }
    }

    private static Style ReadStyle(Dictionary<string,string> a,Style inherited,SvgImportBudget b)
    {
        b.Reserve(512);var s=inherited with{Opacity=1,Display=true,StopColor=new(true),StopOpacity=1,ClipPath=null,Mask=null,Clip=null,Bidi="normal",AlignmentBaseline="auto",BaselineShift="baseline"};
        foreach(var pair in a)
        {
            b.Work(16);string value=pair.Value.Trim();
            if(pair.Key is "display" or "visibility" or "fill-rule" or "clip-rule" or "stroke-linecap" or "stroke-linejoin"
                or "text-anchor" or "direction" or "unicode-bidi" or "dominant-baseline" or "alignment-baseline" or "baseline-shift" or "text-decoration" or "writing-mode")value=value.ToLowerInvariant();
            if(value.Equals("inherit",StringComparison.OrdinalIgnoreCase))
            {
                if(pair.Key=="opacity")s=s with{Opacity=inherited.Opacity};
                if(pair.Key=="display")s=s with{Display=inherited.Display};
                if(pair.Key=="stop-color")s=s with{StopColor=inherited.StopColor};
                if(pair.Key=="stop-opacity")s=s with{StopOpacity=inherited.StopOpacity};
                if(pair.Key=="clip-path")s=s with{ClipPath=inherited.ClipPath};
                if(pair.Key=="mask")s=s with{Mask=inherited.Mask};
                if(pair.Key=="clip")s=s with{Clip=inherited.Clip};
                if(pair.Key=="unicode-bidi")s=s with{Bidi=inherited.Bidi};
                if(pair.Key=="alignment-baseline")s=s with{AlignmentBaseline=inherited.AlignmentBaseline};
                if(pair.Key=="baseline-shift")s=s with{BaselineShift=inherited.BaselineShift};
                continue;
            }
            s=pair.Key switch {
                "color"=>s with{Color=value.Equals("currentColor",StringComparison.OrdinalIgnoreCase)?inherited.Color:value.Equals("none",StringComparison.OrdinalIgnoreCase)?throw b.Malformed("SvgColor"):Color(value,b)},
                "opacity"=>s with{Opacity=Alpha(value,b)},"fill-opacity"=>s with{FillOpacity=Alpha(value,b)},
                "stroke-opacity"=>s with{StrokeOpacity=Alpha(value,b)},
                "display"=>s with{Display=value=="none"?false:value is "inline" or "block" or "list-item" or "run-in" or "compact" or "marker" or "table" or "inline-table" or "table-row-group" or "table-header-group" or "table-footer-group" or "table-row" or "table-column-group" or "table-column" or "table-cell" or "table-caption"?true:throw b.Malformed("SvgDisplay")},
                "visibility"=>s with{Visible=value=="visible"?true:value is "hidden" or "collapse"?false:throw b.Malformed("SvgVisibility")},
                "stop-color"=>s with{StopColor=Color(value,b)},"stop-opacity"=>s with{StopOpacity=Alpha(value,b)},
                "clip-rule"=>s with{ClipRule=value=="nonzero"?PdfFillRule.Nonzero:value=="evenodd"?PdfFillRule.EvenOdd:throw b.Malformed("SvgClipRule")},
                "color-interpolation"=>s with{Interpolation=value.Equals("linearRGB",StringComparison.OrdinalIgnoreCase)?"linearRGB":value.Equals("sRGB",StringComparison.OrdinalIgnoreCase)||value.Equals("auto",StringComparison.OrdinalIgnoreCase)?"sRGB":throw b.Malformed("SvgColorInterpolation")},
                "clip-path"=>s with{ClipPath=Reference(value,b)},"mask"=>s with{Mask=Reference(value,b)},
                "marker-start"=>s with{MarkerStart=Reference(value,b)},"marker-mid"=>s with{MarkerMid=Reference(value,b)},"marker-end"=>s with{MarkerEnd=Reference(value,b)},
                "clip"=>s with{Clip=value.Equals("auto",StringComparison.OrdinalIgnoreCase)?null:value},
                "text-anchor"=>s with{Anchor=value is "start" or "middle" or "end"?value:throw b.Malformed("SvgTextAnchor")},
                "direction"=>s with{Direction=value is "ltr" or "rtl"?value:throw b.Malformed("SvgTextDirection")},
                "unicode-bidi"=>s with{Bidi=value is "normal" or "embed" or "bidi-override"?value:throw b.Unsupported("SvgTextBidi")},
                "dominant-baseline"=>s with{DominantBaseline=value is "no-change" or "reset-size"?inherited.DominantBaseline:value},"alignment-baseline"=>s with{AlignmentBaseline=value},
                "baseline-shift"=>s with{BaselineShift=value},"letter-spacing"=>s with{LetterSpacing=value},"word-spacing"=>s with{WordSpacing=value},
                "kerning"=>s with{Kerning=value},
                "text-decoration"=>s with{Decoration=value},"xml:lang"=>s with{Language=value},
                "xml:space"=>s with{Space=value is "default" or "preserve"?value:throw b.Malformed("SvgXmlSpace")},
                "writing-mode"=>s with{WritingMode=value},
                "font-stretch"=>s with{FontStretch=value},"font-size-adjust"=>s with{FontSizeAdjust=value},
                "glyph-orientation-horizontal"=>s with{GlyphOrientation=value},
                "image-rendering"=>s with{ImageRendering=value is "auto" or "optimizeSpeed" or "optimizeQuality"?value:throw b.Malformed("SvgImageRendering")},
                "fill"=>s with{Fill=Color(value,b)},"stroke"=>s with{Stroke=Color(value,b)},
                "fill-rule"=>s with{Rule=value=="nonzero"?PdfFillRule.Nonzero:value=="evenodd"?PdfFillRule.EvenOdd:throw b.Malformed("SvgFillRule")},
                "stroke-width"=>s with{Width=Length(a,pair.Key,b,1)},
                "stroke-linecap"=>s with{Cap=value switch{"butt"=>0,"round"=>1,"square"=>2,_=>throw b.Malformed("SvgLineCap")}},
                "stroke-linejoin"=>s with{Join=value switch{"miter"=>0,"round"=>1,"bevel"=>2,_=>throw b.Malformed("SvgLineJoin")}},
                "stroke-miterlimit"=>s with{Miter=Scalar(value,b,1)},
                "stroke-dashoffset"=>s with{Phase=Length(a,pair.Key,b,0)},
                "stroke-dasharray"=>s with{Dash=Dashes(value,b)},_=>s};
        }
        if(s.Width<0||s.Miter<1)throw b.Malformed("SvgStrokeStyle");return s;
    }
    private static decimal[] Dashes(string text,SvgImportBudget b)
    {
        if(text.Equals("none",StringComparison.OrdinalIgnoreCase))return [];
        b.Work(text.Length+8L);b.Reserve(128L+128L*text.Length);string[] pieces=text.Replace(',',' ').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(pieces.Length==0)throw b.Malformed("SvgDashArray");int count=checked(pieces.Length*(pieces.Length%2==0?1:2));
        b.Reserve(64+16L*count);var dash=new decimal[count];bool positive=false;
        for(int i=0;i<count;i++){b.Work(1);dash[i]=Scalar(pieces[i%pieces.Length],b,0);positive|=dash[i]>0;}
        return positive?dash:[];
    }
    private static decimal Scalar(string text,SvgImportBudget b,double minimum=double.NegativeInfinity)
    {
        b.Work(text.Length+8);
        if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<minimum)throw b.Malformed("SvgNumber");
        return b.Number(value);
    }
    private static decimal Length(IReadOnlyDictionary<string,string> a,string name,SvgImportBudget b,decimal? fallback)
    {
        if(!a.TryGetValue(name,out string? text))return fallback??throw b.Unsupported("MissingSvgViewport");
        text=text.Trim();double scale=1;
        if(text.EndsWith("px",StringComparison.Ordinal))text=text[..^2];
        else if(text.Length>=2&&char.IsLetter(text[^1]))
        {
            scale=text[^2..] switch{"in"=>96,"pt"=>96d/72,"pc"=>16,"cm"=>96/2.54,"mm"=>96/25.4,_=>throw b.Unsupported("I50-relative-unit-required")};text=text[..^2];
        }
        if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))throw b.Malformed("SvgLength");
        if(name is "width" or "height" or "stroke-width" && value<0)throw b.Malformed("SvgLength");
        b.Work(text.Length+8);return b.Number(value*scale);
    }
    private static Paint Color(string text,SvgImportBudget b)
    {
        b.Work(4L*text.Length+32);b.Reserve(128L+8L*text.Length);if(text.Equals("none",StringComparison.OrdinalIgnoreCase))return new(false);if(text.Equals("currentColor",StringComparison.OrdinalIgnoreCase))return new(true,Current:true);
        if(text.StartsWith("url(",StringComparison.OrdinalIgnoreCase))return UrlPaint(text,b);
        if(text.StartsWith("rgb(",StringComparison.OrdinalIgnoreCase))return RgbColor(text,b);
        if(text.StartsWith('#'))
        {
            string hex=text[1..];if(hex.Length==3)hex=string.Concat(hex[0],hex[0],hex[1],hex[1],hex[2],hex[2]);
            if(hex.Length!=6||!int.TryParse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int color))throw b.Malformed("SvgColor");
            return P((color>>16)/255d,((color>>8)&255)/255d,(color&255)/255d);
        }
        return text.ToLowerInvariant() switch {
            "black"=>new(true),"white"=>new(true,1,1,1),"red"=>new(true,1,0,0),"green"=>P(0,128/255d,0),
            "blue"=>new(true,0,0,1),"yellow"=>new(true,1,1,0),"cyan" or "aqua"=>new(true,0,1,1),
            "magenta" or "fuchsia"=>new(true,1,0,1),"gray" or "grey"=>P(128/255d,128/255d,128/255d),
            "silver"=>P(192/255d,192/255d,192/255d),"lime"=>new(true,0,1,0),"navy"=>P(0,0,128/255d),
            "teal"=>P(0,128/255d,128/255d),"purple"=>P(128/255d,0,128/255d),
            "maroon"=>P(128/255d,0,0),"olive"=>P(128/255d,128/255d,0),
            _=>NamedColor(text,b)};
        Paint P(double r,double g,double blue)=>new(true,b.Number(r),b.Number(g),b.Number(blue));
    }
}

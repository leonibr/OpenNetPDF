using System.Globalization;

namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private enum Axis { X,Y,Diagonal,Font }
    private readonly record struct Viewport(double Width,double Height);
    private static double ResolveLength(string text,Axis axis,Viewport viewport,Style style,SvgImportBudget b,
        PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings)
    {
        b.Work(text.Length+16);text=text.Trim();string unit="";
        if(text.EndsWith('%')){unit="%";text=text[..^1];}
        else if(text.Length>=2&&char.IsLetter(text[^1])){unit=text[^2..];text=text[..^2];}
        if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double number)||!double.IsFinite(number))throw b.Malformed("SvgLength");
        double factor=unit switch {
            "" or "px"=>1,"in"=>96,"pt"=>96d/72,"pc"=>16,"cm"=>96/2.54,"mm"=>96/25.4,
            "em"=>style.FontSize,"ex"=>XHeight(),"%"=>axis switch{
                Axis.X=>viewport.Width/100,Axis.Y=>viewport.Height/100,Axis.Font=>style.FontSize/100,
                _=>Math.Sqrt(viewport.Width*viewport.Width+viewport.Height*viewport.Height)/Math.Sqrt(2)/100},
            _=>throw b.Unsupported("SvgLengthUnits")};
        double result=number*factor;if(!double.IsFinite(result)||Math.Abs(result)>1000000)throw b.Unsupported("SvgCoordinateRange");return result;
        double XHeight()
        {
            for(int familyIndex=0;familyIndex<(style.Families?.Length??1);familyIndex++)
            foreach(var binding in bindings)
            {
                b.Work(4+binding.Family.Length);
                if(!binding.Family.Equals(style.Families is null?"serif":style.Families[familyIndex],StringComparison.OrdinalIgnoreCase)||binding.Weight!=style.Weight||binding.Italic!=style.Italic)continue;
                var facts=builder.SvgFontMetrics(binding.Font,b.Work,b.Check);
                if(facts.XHeight is not >0)throw b.Unsupported("SvgFontXHeightRequired");
                return style.FontSize*facts.XHeight.Value/facts.UnitsPerEm;
            }
            throw b.Unsupported("SvgFontBindingRequired");
        }
    }
    private static double GetLength(IReadOnlyDictionary<string,string> a,string name,Axis axis,Viewport viewport,Style style,
        SvgImportBudget b,PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings,double fallback=0)
        =>a.TryGetValue(name,out string? value)?ResolveLength(value,axis,viewport,style,b,builder,bindings):fallback;

    private static Dictionary<string,string> NormalizeLengths(Dictionary<string,string> input,Viewport viewport,Style style,
        SvgImportBudget b,PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings,bool textPosition=false)
    {
        b.Reserve(128L+128L*input.Count);var result=new Dictionary<string,string>(input.Count,StringComparer.Ordinal);
        foreach(var entry in input)
        {
            b.Work(8);Axis? axis=entry.Key switch {
                "x" when textPosition=>null,"y" when textPosition=>null,
                "x" or "x1" or "x2" or "cx" or "width" or "rx"=>Axis.X,
                "y" or "y1" or "y2" or "cy" or "height" or "ry"=>Axis.Y,
                "r" or "stroke-width" or "stroke-dashoffset"=>Axis.Diagonal,_=>null};
            string value=entry.Value;
            if(axis is { } dimension&&value!="inherit")
            {
                double number=ResolveLength(value,dimension,viewport,style,b,builder,bindings);
                if(entry.Key is "r" or "rx" or "ry" or "width" or "height" or "stroke-width"&&number<0)throw b.Malformed("SvgNegativeGeometrySize");
                b.Reserve(128);value=number.ToString("R",CultureInfo.InvariantCulture);
            }
            if(entry.Key=="stroke-dasharray"&&value is not("none" or "inherit"))
            {
                b.Reserve(128L+128L*value.Length);string[] pieces=value.Replace(',',' ').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
                for(int i=0;i<pieces.Length;i++)
                {
                    double n=ResolveLength(pieces[i],Axis.Diagonal,viewport,style,b,builder,bindings);
                    if(n<0)throw b.Malformed("SvgDashArray");pieces[i]=n.ToString("R",CultureInfo.InvariantCulture);
                }
                value=string.Join(" ",pieces);
            }
            result.Add(entry.Key,value);
        }
        return result;
    }
    private static Style FontStyle(Dictionary<string,string> attributes,Style inherited,Viewport viewport,SvgImportBudget b,
        PdfDocumentBuilder builder,PdfSvgFontBinding[] bindings)
    {
        var result=inherited;
        if(attributes.TryGetValue("font-family",out string? family)&&family!="inherit")
        {
            result=result with{Families=FontFamilies(family,b)};
        }
        if(attributes.TryGetValue("font-weight",out string? weight)&&weight!="inherit")
        {
            int value=weight switch{"normal"=>400,"bold"=>700,"bolder"=>inherited.Weight<=300?400:inherited.Weight<=500?700:900,
                "lighter"=>inherited.Weight<=500?100:inherited.Weight<=700?400:700,
                _=>int.TryParse(weight,NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:0};
            if(value is <100 or >900||value%100!=0)throw b.Malformed("SvgFontWeight");result=result with{Weight=value};
        }
        if(attributes.TryGetValue("font-style",out string? slant)&&slant!="inherit")
            result=result with{Italic=slant is "italic" or "oblique"?true:slant=="normal"?false:throw b.Malformed("SvgFontStyle")};
        if(attributes.TryGetValue("font-size",out string? size)&&size!="inherit")
        {
            double? keyword=FontKeyword(size,inherited.FontSize,b);
            double resolved=keyword??ResolveLength(size,Axis.Font,viewport,inherited,b,builder,bindings);
            if(resolved<0)throw b.Malformed("SvgFontSize");b.Number(resolved);result=result with{FontSize=resolved};
        }
        if(attributes.TryGetValue("font-variant",out var variant)&&variant is not("inherit" or "normal"))throw b.Unsupported("SvgFontVariant");
        if(attributes.TryGetValue("line-height",out var lineHeight)&&lineHeight!="inherit")
        {
            lineHeight=lineHeight.Trim();
            if(lineHeight.Equals("normal",StringComparison.OrdinalIgnoreCase))result=result with{LineHeight="normal"};
            else if(double.TryParse(lineHeight,NumberStyles.Float,CultureInfo.InvariantCulture,out double factor))
            {if(!double.IsFinite(factor)||factor<0)throw b.Malformed("SvgLineHeight");b.Reserve(128);result=result with{LineHeight=b.Number(factor).ToString(CultureInfo.InvariantCulture)};}
            else
            {double length=ResolveLength(lineHeight,Axis.Font,viewport,result,b,builder,bindings);if(length<0)throw b.Malformed("SvgLineHeight");b.Reserve(128);result=result with{LineHeight=b.Number(length).ToString(CultureInfo.InvariantCulture)+"px"};}
        }
        return result;
    }
}

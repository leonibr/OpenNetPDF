using System.Xml;
using System.Globalization;

namespace PdfLibrary;

// Shared inert XHTML/CSS admission; callers own text copying, version and quotas.
internal static class FormRichTextValidation
{
    internal static void Validate(PdfFormRichText rich,long maxTextBytes,int maxDepth,int effectiveMinorVersion,
        Action<long> reserve,Action<long> work,Action node,Func<Exception> unsupported,
        Func<Exception> malformed,Func<string,Exception> limit)
    {
        reserve(16_384L+2L*rich.Xml.Length);work((long)rich.Xml.Length+rich.DefaultStyle.Length);
        if(rich.Xml.Contains("<!DOCTYPE",StringComparison.Ordinal)||rich.Xml.Contains("<!ENTITY",StringComparison.Ordinal))throw unsupported();
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=maxTextBytes,MaxCharactersFromEntities=1,IgnoreComments=false };
        try
        {
            using var input=new StringReader(rich.Xml);using var xml=XmlReader.Create(input,settings);bool body=false;
            while(xml.Read())
            {
                node();if(xml.Depth+1>maxDepth)throw limit("MaxFormDepth");
                switch(xml.NodeType)
                {
                    case XmlNodeType.Element:
                        if(xml.NamespaceURI!="http://www.w3.org/1999/xhtml" || xml.LocalName is not ("body" or "p" or "span" or "b" or "i"))throw unsupported();
                        bool root=xml.Depth==0;
                        if(root)
                        {
                            if(xml.LocalName!="body"||body)throw unsupported();body=true;
                            const string xfa="http://www.xfa.org/schema/xfa-data/1.0";
                            if(xml.GetAttribute("xmlns")!="http://www.w3.org/1999/xhtml"||xml.GetAttribute("xmlns:xfa")!=xfa||xml.GetAttribute("contentType",xfa)!="text/html")throw unsupported();
                            var api=xml.GetAttribute("APIVersion",xfa);var spec=xml.GetAttribute("spec",xfa);
                            string expected=effectiveMinorVersion switch{5=>"XFA 2.0",6=>"XFA 2.2",_=>"XFA 2.4"};
                            if(spec!=expected||!Api(api))throw unsupported();
                        }
                        if(xml.MoveToFirstAttribute())do
                        {
                            node();work(xml.Value.Length);
                            if(root && (xml.Name is "xmlns" or "xmlns:xfa" or "xfa:contentType" or "xfa:APIVersion" or "xfa:spec"))continue;
                            if(xml.Name=="style" && xml.LocalName is "style")ValidateStyle(xml.Value,reserve,work,unsupported);
                            else throw unsupported();
                        }while(xml.MoveToNextAttribute());
                        xml.MoveToElement();break;
                    case XmlNodeType.XmlDeclaration:case XmlNodeType.Text:case XmlNodeType.Whitespace:case XmlNodeType.SignificantWhitespace:case XmlNodeType.EndElement:break;
                    default:throw unsupported();
                }
            }
            if(!body)throw malformed();ValidateStyle(rich.DefaultStyle,reserve,work,unsupported);
        }
        catch(XmlException){throw malformed();}
        bool Api(string? value)
        {
            if(value is null)return false;work(value.Length);int colon=value.IndexOf(':');if(colon<=0||colon==value.Length-1)return false;
            for(int i=0;i<colon;i++)if(char.IsWhiteSpace(value[i])||char.IsControl(value[i]))return false;
            bool digit=false;
            for(int i=colon+1;i<value.Length;i++){char ch=value[i];if(ch is >= '0' and <= '9'){digit=true;continue;}if(ch!='.'||!digit)return false;digit=false;}return digit;
        }
    }
    internal static void ValidateStyle(string style,Action<long> reserve,Action<long> work,Func<Exception> unsupported)
    {
        // Literal formatting only; rgb has three bounded numeric components.
        int start=0;
        for(int i=0;i<=style.Length;i++)
        {
            work(1);if(i<style.Length && style[i]!=';')continue;
            var item=style.AsSpan(start,i-start).Trim();start=i+1;if(item.Length==0)continue;
            int colon=item.IndexOf(':');if(colon<=0)throw unsupported();
            var key=item[..colon].Trim();var value=item[(colon+1)..].Trim();
            if(value.Length==0 || value.Length>256)throw unsupported();
            reserve(128L+2L*(key.Length+value.Length));string property=key.ToString(),literal=value.ToString();
            bool valid=property switch
            {
                "text-align"=>literal is "left" or "right" or "center",
                "font-style"=>literal is "normal" or "italic",
                "font-weight"=>Weight(literal),
                "font-stretch"=>literal is "ultra-condensed" or "extra-condensed" or "condensed" or "semi-condensed" or "normal" or "semi-expanded" or "expanded" or "extra-expanded" or "ultra-expanded",
                "text-decoration"=>literal is "underline" or "line-through",
                "font-size"=>Points(value,false),"vertical-align"=>Points(value,true),
                "font-family"=>Family(value),"font"=>Font(value),"color"=>Color(value),_=>false
            };
            work(value.Length);if(!valid)throw unsupported();
        }
        static bool Weight(string value)=>value is "normal" or "bold" or "100" or "200" or "300" or "400" or "500" or "600" or "700" or "800" or "900";
        static bool Points(ReadOnlySpan<char> value,bool signed)=>value.EndsWith("pt",StringComparison.Ordinal)&&decimal.TryParse(value[..^2],NumberStyles.AllowDecimalPoint|(signed?NumberStyles.AllowLeadingSign:NumberStyles.None),CultureInfo.InvariantCulture,out var number)&&(signed?number is >=-1000 and <=1000:number is >=0 and <=1000);
        static bool Family(ReadOnlySpan<char> value)
        {
            bool content=false;char quote='\0';
            foreach(char ch in value)
            {
                if(ch is '\'' or '"'){if(quote=='\0')quote=ch;else if(quote==ch)quote='\0';else return false;continue;}
                if(ch==','&&quote=='\0'){if(!content)return false;content=false;continue;}
                if(char.IsLetterOrDigit(ch)||ch is '-' or '_' or '.'){content=true;continue;}
                if(ch==' ')continue;return false;
            }
            return quote=='\0'&&content;
        }
        static bool Font(ReadOnlySpan<char> value)
        {
            int first=value.IndexOf(' ');if(first<=0)return false;var style=value[..first];if(!style.SequenceEqual("normal")&&!style.SequenceEqual("italic"))return false;
            value=value[(first+1)..].TrimStart();int second=value.IndexOf(' ');if(second<=0)return false;
            var weight=value[..second];if(!(weight.SequenceEqual("normal")||weight.SequenceEqual("bold")||weight.Length==3&&weight[0] is >= '1' and <= '9'&&weight[1]=='0'&&weight[2]=='0'))return false;
            value=value[(second+1)..].TrimStart();int third=value.IndexOf(' ');return third>0&&Points(value[..third],false)&&Family(value[(third+1)..].Trim());
        }
        static bool Color(ReadOnlySpan<char> value)
        {
            if(value.Length==7&&value[0]=='#'){for(int i=1;i<7;i++)if(!char.IsAsciiHexDigit(value[i]))return false;return true;}
            if(!value.StartsWith("rgb(",StringComparison.Ordinal)||!value.EndsWith(")",StringComparison.Ordinal))return false;
            value=value[4..^1];for(int i=0;i<3;i++)
            {int comma=value.IndexOf(',');if(i<2&&comma<0||i==2&&comma>=0)return false;var part=(comma<0?value:value[..comma]).Trim();if(!decimal.TryParse(part,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||number is <0 or >255)return false;if(comma>=0)value=value[(comma+1)..];}return true;
        }
    }
}

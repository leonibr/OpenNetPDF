using System.Globalization;
using System.Text;

namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private static double? FontKeyword(string name,double inherited,SvgImportBudget b)
    {
        b.Work(name.Length+16);b.Reserve(64L+2L*name.Length);name=name.ToLowerInvariant();
        double absolute=name switch{"xx-small"=>9,"x-small"=>10,"small"=>13,"medium"=>16,"large"=>18,"x-large"=>24,"xx-large"=>32,_=>-1};
        if(absolute>=0)return absolute;
        ReadOnlySpan<double> ladder=[9,10,13,16,18,24,32];
        if(name=="larger")
        {foreach(double n in ladder){b.Work(1);if(n>inherited)return n;}return inherited*1.2;}
        if(name=="smaller")
        {for(int i=ladder.Length-1;i>=0;i--){b.Work(1);if(ladder[i]<inherited)return ladder[i];}return inherited/1.2;}
        return null;
    }

    private static string[] FontFamilies(string source,SvgImportBudget b)
    {
        b.Work(source.Length+1L);b.Reserve(256L+160L*source.Length);
        var names=new List<string>();int position=0;
        while(position<source.Length)
        {
            Space();if(position==source.Length)throw b.Malformed("SvgFontFamily");
            var name=new StringBuilder();char quote=source[position] is '\'' or '"'?source[position++]: '\0';bool closed=quote=='\0';bool pendingSpace=false;
            while(position<source.Length)
            {
                b.Work(1);char c=source[position++];
                if(quote!='\0'&&c==quote){closed=true;break;}
                if(quote=='\0'&&c==','){position--;break;}
                if(c=='\\')
                {
                    int scalar=Escape(quote!='\0');if(scalar<0)continue;
                    if(pendingSpace){name.Append(' ');pendingSpace=false;}
                    if(scalar>0xFFFF)name.Append(char.ConvertFromUtf32(scalar));else name.Append((char)scalar);
                    continue;
                }
                else if(quote=='\0'&&char.IsWhiteSpace(c)){pendingSpace=name.Length>0;continue;}
                else if(quote=='\0'&&(c is '\'' or '"' or '(' or ')' or '/' or ';'))throw b.Malformed("SvgFontFamily");
                if(pendingSpace){name.Append(' ');pendingSpace=false;}name.Append(c);
            }
            if(!closed||name.Length==0)throw b.Malformed("SvgFontFamily");names.Add(name.ToString());Space();
            if(position==source.Length)break;if(source[position++]!=',')throw b.Malformed("SvgFontFamily");
            if(position==source.Length)throw b.Malformed("SvgFontFamily");
        }
        if(names.Count==0)throw b.Malformed("SvgFontFamily");return names.ToArray();
        void Space(){while(position<source.Length&&char.IsWhiteSpace(source[position])){b.Work(1);position++;}}
        int Escape(bool quoted)
        {
            if(position==source.Length)throw b.Malformed("SvgFontFamily");char c=source[position++];b.Work(1);
            if(c is '\r' or '\n' or '\f'){if(!quoted)throw b.Malformed("SvgFontFamily");if(c=='\r'&&position<source.Length&&source[position]=='\n')position++;return -1;}
            if(!Uri.IsHexDigit(c))return c;int scalar=int.Parse(c.ToString(),NumberStyles.HexNumber,CultureInfo.InvariantCulture),digits=1;
            while(position<source.Length&&digits<6&&Uri.IsHexDigit(source[position]))
            {b.Work(1);scalar=scalar*16+int.Parse(source[position++].ToString(),NumberStyles.HexNumber,CultureInfo.InvariantCulture);digits++;}
            if(position<source.Length&&char.IsWhiteSpace(source[position])){char ws=source[position++];if(ws=='\r'&&position<source.Length&&source[position]=='\n')position++;}
            return scalar is 0 or >0x10FFFF or >=0xD800 and <=0xDFFF?0xFFFD:scalar;
        }
    }
}

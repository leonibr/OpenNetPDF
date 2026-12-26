using System.Globalization;
using System.Xml;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormRichStyleRun(int Utf16Start,int Utf16Length,PdfFont Font,decimal Size,
        decimal Red,decimal Green,decimal Blue,PdfFormQuadding Quadding,decimal Baseline,bool Underline,bool LineThrough);
    private sealed record FormRichStylePlan(string Text,FormRichStyleRun[] Runs);
    private readonly record struct FormRichLiteralStyle(decimal Size,decimal Red,decimal Green,decimal Blue,
        PdfFormQuadding Quadding,decimal Baseline,bool Bold,bool Italic,bool Underline,bool LineThrough);

    private void RequireFormRichAppearanceDesign(FormAppearanceCandidate c,OwnedFormWidget binding,bool ownedAuthored,bool replace)
    {
        if(replace)return;
        var ap=FormEntry(binding.Native.Value,"AP");if(ap is not null)ap=FormAppearanceResolve(c,ap);
        if(ap is null||ap.Kind==CopiedPdfKind.Null){if(ownedAuthored)return;throw c.Unsupported();}
        if(ap.Kind!=CopiedPdfKind.Dictionary)throw c.Malformed();bool normal=false;
        foreach(var entry in ap.Entries)
        {
            c.Node();bool n=entry.Name.AsSpan().SequenceEqual("N"u8);normal|=n;
            if(!n&&!entry.Name.AsSpan().SequenceEqual("R"u8)&&!entry.Name.AsSpan().SequenceEqual("D"u8))throw c.Malformed();
            if(entry.Value.Kind!=CopiedPdfKind.Reference||entry.Value.Target is not {Stream:not null} target||!target.FormAppearanceCanonical)throw c.Unsupported();
        }
        if(!normal)throw c.Unsupported();
    }

    private FormRichStylePlan PrepareFormRichStylePlan(FormAppearanceCandidate c,PdfFormRichText rich,string? value,
        PdfFormAppearanceStyle appearance,bool regeneration=false,bool alreadyAdmitted=false,PdfFormQuadding defaultQuadding=PdfFormQuadding.Left)
    {
        if(value is null)throw Inconsistent();
        var textStyle=appearance.TextStyle??throw c.Unsupported();
        if(textStyle.FontSize==0)throw c.Unsupported(); // Explicit rich runs have no admitted auto-size predicate.
        if(string.IsNullOrEmpty(appearance.RichTextFontFamily))throw c.Unsupported();
        // Imported RV has already passed edition-specific I42 admission. Its
        // original namespace/version metadata is retained exactly, not rewritten
        // or reinterpreted as newly supplied PDF 1.7 markup.
        if(!alreadyAdmitted)FormRichTextValidation.Validate(rich,options.MaxFormTextBytes,options.MaxFormDepth,7,c.Reserve,c.Work,()=>c.Node(),c.Unsupported,c.Malformed,
            name=>ContentLimit(name,c.Operation.Name));
        if(defaultQuadding is <PdfFormQuadding.Left or >PdfFormQuadding.Right)throw c.Malformed();
        var initial=new FormRichLiteralStyle(textStyle.FontSize,textStyle.Red,textStyle.Green,textStyle.Blue,defaultQuadding,0,false,false,false,false);
        initial=Apply(initial,rich.DefaultStyle);
        var stack=c.Array<FormRichLiteralStyle>(options.MaxFormDepth,96);
        var output=c.Array<char>(rich.Xml.Length,sizeof(char));int length=0;
        c.Reserve(128);var runs=new List<FormRichStyleRun>();bool paragraph=false;
        c.Reserve(16384L+2L*rich.Xml.Length);
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=options.MaxFormTextBytes,MaxCharactersFromEntities=1};
        try
        {
            using var input=new StringReader(rich.Xml);using var reader=XmlReader.Create(input,settings);
            while(reader.Read())
            {
                c.Node();if(reader.Depth>=stack.Length)throw ContentLimit("MaxFormDepth",c.Operation.Name);
                if(reader.NodeType==XmlNodeType.Element)
                {
                    var inherited=reader.Depth==0?initial:stack[reader.Depth-1];
                    if(reader.LocalName=="b")inherited=inherited with{Bold=true};
                    if(reader.LocalName=="i")inherited=inherited with{Italic=true};
                    if(reader.GetAttribute("style") is { } literal)inherited=Apply(inherited,literal);
                    stack[reader.Depth]=inherited;
                    if(reader.LocalName=="p"){if(paragraph)Append("\n",inherited);paragraph=true;}
                }
                else if(reader.Depth>0&&reader.NodeType is XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                    Append(reader.Value,stack[reader.Depth-1]);
            }
        }
        catch(XmlException){throw c.Malformed();}
        c.Reserve(24L+2L*length);c.Work(length);string text=new(output,0,length);
        int cursor=0;
        FormRichTextProjection.Visit(rich.Xml,options.MaxFormTextBytes,options.MaxFormDepth,c.Reserve,c.Work,()=>c.Node(),chunk=>
        {
            c.Work(chunk.Length);if(chunk.Length>text.Length-cursor||!text.AsSpan(cursor,chunk.Length).SequenceEqual(chunk.AsSpan()))throw c.Unsupported();cursor+=chunk.Length;
        },c.Unsupported,name=>ContentLimit(name,c.Operation.Name));
        c.Work(text.Length+value.Length);if(cursor!=text.Length||!string.Equals(value,text,StringComparison.Ordinal))throw Inconsistent();
        var owned=c.Array<FormRichStyleRun>(runs.Count,128);for(int i=0;i<owned.Length;i++){c.Work();owned[i]=runs[i];}
        c.Reserve(128);return new(text,owned);

        Exception Inconsistent()=>regeneration?c.Unsupported():new ArgumentException("Rich Value must equal its exact plain projection.","updates");
        void Append(string chunk,FormRichLiteralStyle literal)
        {
            if(chunk.Length==0)return;c.Work(chunk.Length);c.Text(2L*chunk.Length);
            if(chunk.Length>output.Length-length)throw c.Unsupported();
            PdfFont font=literal.Bold&&literal.Italic?appearance.BoldItalicFont??throw c.Unsupported()
                :literal.Bold?appearance.BoldFont??throw c.Unsupported():literal.Italic?appearance.ItalicFont??throw c.Unsupported():textStyle.Font;
            bool found=false;foreach(var registered in fonts){c.Work();if(ReferenceEquals(registered,font)){found=true;break;}}
            if(!found||!ReferenceEquals(font.Owner,this))throw new ArgumentException("A live registered face is required.","options");_ =font.Program;
            chunk.AsSpan().CopyTo(output.AsSpan(length));
            // Funds List capacity overlap as well as the immutable final array.
            c.Node();c.Reserve(384);runs.Add(new(length,chunk.Length,font,literal.Size,literal.Red,literal.Green,literal.Blue,literal.Quadding,literal.Baseline,literal.Underline,literal.LineThrough));
            length+=chunk.Length;
        }
        FormRichLiteralStyle Apply(FormRichLiteralStyle current,string declarations)
        {
            c.Work(declarations.Length);c.Reserve(256L+8L*declarations.Length);
            foreach(string declaration in declarations.Split(';'))
            {
                var item=declaration.AsSpan().Trim();if(item.IsEmpty)continue;int colon=item.IndexOf(':');if(colon<=0)throw c.Unsupported();
                string key=item[..colon].Trim().ToString();var literal=item[(colon+1)..].Trim();c.Work(item.Length);
                switch(key)
                {
                    case "font-family":Family(literal);break;
                    case "font-size":current=current with{Size=Points(literal,false)};break;
                    case "vertical-align":current=current with{Baseline=Points(literal,true)};break;
                    case "font-style":current=current with{Italic=literal.SequenceEqual("italic")};break;
                    case "font-weight":current=current with{Bold=Weight(literal)};break;
                    case "font-stretch":if(!literal.SequenceEqual("normal"))throw c.Unsupported();break;
                    case "text-align":current=current with{Quadding=literal.SequenceEqual("left")?PdfFormQuadding.Left:literal.SequenceEqual("center")?PdfFormQuadding.Center:PdfFormQuadding.Right};break;
                    case "text-decoration":current=current with{Underline=current.Underline||literal.SequenceEqual("underline"),LineThrough=current.LineThrough||literal.SequenceEqual("line-through")};break;
                    case "color":
                        var color=Color(literal);current=current with{Red=color.R,Green=color.G,Blue=color.B};break;
                    case "font":
                        int first=literal.IndexOf(' ');var slant=literal[..first];literal=literal[(first+1)..].TrimStart();
                        int second=literal.IndexOf(' ');bool bold=Weight(literal[..second]);literal=literal[(second+1)..].TrimStart();
                        int third=literal.IndexOf(' ');decimal size=Points(literal[..third],false);Family(literal[(third+1)..].Trim());
                        current=current with{Italic=slant.SequenceEqual("italic"),Bold=bold,Size=size};break;
                    default:throw c.Unsupported();
                }
            }
            current=current with{Size=SerializedMetric(current.Size),Baseline=SerializedMetric(current.Baseline),
                Red=SerializedMetric(current.Red),Green=SerializedMetric(current.Green),Blue=SerializedMetric(current.Blue)};
            if(current.Size<=0||current.Size>1000)throw c.Unsupported();return current;
        }
        void Family(ReadOnlySpan<char> family)
        {
            if(family.Length>=2&&(family[0] is '\'' or '"')&&family[^1]==family[0])family=family[1..^1];
            if(family.IndexOf(',')>=0||!family.SequenceEqual(appearance.RichTextFontFamily.AsSpan()))throw c.Unsupported();
        }
        bool Weight(ReadOnlySpan<char> weight)=>weight.SequenceEqual("bold")||weight.SequenceEqual("700")?true:
            weight.SequenceEqual("normal")||weight.SequenceEqual("400")?false:throw c.Unsupported();
        decimal Points(ReadOnlySpan<char> literal,bool signed)
        {
            if(!literal.EndsWith("pt",StringComparison.Ordinal)||!decimal.TryParse(literal[..^2],NumberStyles.AllowDecimalPoint|(signed?NumberStyles.AllowLeadingSign:NumberStyles.None),CultureInfo.InvariantCulture,out var number))throw c.Unsupported();return number;
        }
        (decimal R,decimal G,decimal B) Color(ReadOnlySpan<char> literal)
        {
            if(literal[0]=='#')return(Hex(literal.Slice(1,2))/255m,Hex(literal.Slice(3,2))/255m,Hex(literal.Slice(5,2))/255m);
            literal=literal[4..^1];int comma=literal.IndexOf(',');decimal r=Component(literal[..comma]);literal=literal[(comma+1)..];comma=literal.IndexOf(',');
            return(r/255m,Component(literal[..comma])/255m,Component(literal[(comma+1)..])/255m);
        }
        static int Hex(ReadOnlySpan<char> digits)=>int.Parse(digits,NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        static decimal Component(ReadOnlySpan<char> number)=>decimal.Parse(number.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture);
    }
}

using System.Text;
using System.Xml;

namespace OpenNetPdf;

internal sealed partial class XfdfFormDataReader
{
    private const string Xfdf="http://ns.adobe.com/xfdf/",Html="http://www.w3.org/1999/xhtml",
        Xfa="http://www.xfa.org/schema/xfa-data/1.0",Xml="http://www.w3.org/XML/1998/namespace",Xmlns="http://www.w3.org/2000/xmlns/";
    private readonly XmlReader reader;
    private readonly Input input;
    private readonly FormDataImportBudget budget;
    private readonly bool asynchronous;
    private readonly char[] chunk;
    private XfdfFormDataReader(XmlReader reader,Input input,FormDataImportBudget budget,bool asynchronous)
    {this.reader=reader;this.input=input;this.budget=budget;this.asynchronous=asynchronous;chunk=budget.Array<char>(256,sizeof(char));}

    internal static async ValueTask<FormDataTransport> Read(Stream source,FormDataImportBudget budget,bool asynchronous)
    {
        budget.Reserve(65536);
        var input=new Input(source,budget,asynchronous);await input.Initialize().ConfigureAwait(false);
        Encoding encoding=input.Encoding switch
        {WireEncoding.Utf16Be=>new UnicodeEncoding(true,true,true),WireEncoding.Utf16Le=>new UnicodeEncoding(false,true,true),_=>new UTF8Encoding(true,true)};
        // Encoding is selected only by the bounded signature policy. A TextReader
        // prevents an XML declaration from selecting an ambient code page.
        var decoded=new StreamReader(input,encoding,false,128,true);
        Exception? primary=null;
        try
        {
            var text=new TextInput(decoded,budget,asynchronous);
            var settings=new XmlReaderSettings
            {
                Async=asynchronous,CheckCharacters=true,CloseInput=false,ConformanceLevel=ConformanceLevel.Document,
                DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,ValidationType=ValidationType.None,
                IgnoreComments=false,IgnoreWhitespace=false,IgnoreProcessingInstructions=false,
                MaxCharactersInDocument=budget.MaxInputBytes,MaxCharactersFromEntities=budget.MaxInputBytes,
                NameTable=new Names(budget)
            };
            using var xml=XmlReader.Create(text,settings);
            var parser=new XfdfFormDataReader(xml,input,budget,asynchronous);
            var result=await parser.Document(input.Encoding).ConfigureAwait(false);
            budget.Reserve(64);return new FormDataTransport(result,input.BytesRead);
        }
        catch(XmlException){primary=budget.Malformed();throw primary;}
        catch(DecoderFallbackException){primary=budget.Malformed();throw primary;}
        catch(Exception error){primary=error;throw;}
        finally
        {
            try{decoded.Dispose();}
            catch(Exception)when(primary is not null)
            {try{primary.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){/* Preserve the primary error. */}}
        }
    }

    private async ValueTask<bool> Next()
    {
        budget.Check();bool next=asynchronous?await reader.ReadAsync().ConfigureAwait(false):reader.Read();
        budget.Check();if(!next)return false;
        if(reader.NodeType==XmlNodeType.Element)input.EndHeader();
        budget.Node();budget.Depth(reader.NodeType is XmlNodeType.Element or XmlNodeType.EndElement?reader.Depth+1:reader.Depth);
        if(reader.LocalName.Length!=0)Name();
        if(reader.NodeType==XmlNodeType.Element&&XfaNamespace(reader.NamespaceURI))throw XfaUnsupported();
        return true;
    }

    private void Name()
    {
        long n=Utf8(reader.LocalName,budget);
        if(reader.Prefix.Length!=0)n+=1+Utf8(reader.Prefix,budget);
        budget.Lexical(n);budget.Text(n);
    }

    private async ValueTask<string> Content(bool token=false)
    {
        var text=new Pieces(budget);long bytes=0,accounted=0;char high='\0';
        while(true)
        {
            budget.Check();int n=asynchronous?await reader.ReadValueChunkAsync(chunk,0,chunk.Length).ConfigureAwait(false):reader.ReadValueChunk(chunk,0,chunk.Length);
            if(n==0)break;
            for(int i=0;i<n;i++)
            {
                budget.Work();char ch=chunk[i];
                if(high!='\0'){if(!char.IsLowSurrogate(ch))throw budget.Malformed();bytes+=4;high='\0';}
                else if(char.IsHighSurrogate(ch))high=ch;
                else if(char.IsLowSurrogate(ch))throw budget.Malformed();
                else bytes+=ch<128?1:ch<2048?2:3;
            }
            if(token)budget.Lexical(bytes);
            budget.Text(bytes-accounted);accounted=bytes;
            text.Append(chunk.AsSpan(0,n));
        }
        if(high!='\0')throw budget.Malformed();return text.Finish();
    }

    private async ValueTask Declaration(WireEncoding selected)
    {
        // The XML parser validates ordering and syntax; inspect the semantic
        // encoding before accepting any domain data.
        string? version=reader.GetAttribute("version"),encoding=reader.GetAttribute("encoding");
        budget.Node(reader.AttributeCount);
        if(version is not null){budget.Text(Utf8(version,budget));if(version!="1.0")throw budget.Unsupported();}
        if(encoding is not null)
        {
            budget.Text(Utf8(encoding,budget));budget.Lexical(Utf8(encoding,budget));
            bool utf8=encoding.Equals("UTF-8",StringComparison.OrdinalIgnoreCase),utf16=encoding.Equals("UTF-16",StringComparison.OrdinalIgnoreCase),
                le=encoding.Equals("UTF-16LE",StringComparison.OrdinalIgnoreCase),be=encoding.Equals("UTF-16BE",StringComparison.OrdinalIgnoreCase);
            if(!utf8&&!utf16&&!le&&!be)throw budget.Unsupported();
            if(selected==WireEncoding.Utf8?!utf8:selected==WireEncoding.Utf16Be?!(utf16||be):!(utf16||le))throw budget.Malformed();
        }
        string? standalone=reader.GetAttribute("standalone");
        if(standalone is not null)budget.Text(Utf8(standalone,budget));
        // Declaration values are parser-owned and bounded by the refill envelope.
        input.EndHeader();await ValueTask.CompletedTask;
    }

    private static bool KnownNamespace(string value)=>value is Xfdf or Html or Xfa or Xml or "";

    private bool XfaNamespace(string value)
    {
        budget.Work(value.Length);
        return value.StartsWith("http://www.xfa.org/schema/",StringComparison.Ordinal)
            ||value=="http://ns.adobe.com/xdp/";
    }

    private PdfException XfaUnsupported()
    {
        var failure=budget.Unsupported();failure.Data["PdfLibrary.UnsupportedBoundary"]="XFA";return failure;
    }

    // Attributes are read in chunks even though XmlReader exposes a convenient
    // Value property: the former keeps async-only sources genuinely asynchronous.
    private async ValueTask<string?> OuterAttributes(bool field)
    {
        string? name=null;
        for(int i=0;i<reader.AttributeCount;i++)
        {
            reader.MoveToAttribute(i);budget.Node();Name();
            string local=reader.LocalName,ns=reader.NamespaceURI;string value=await Content(true).ConfigureAwait(false);
            if(ns==Xmlns){if(!KnownNamespace(value))throw budget.Unsupported();}
            else if(XfaNamespace(ns))throw XfaUnsupported();
            else if(ns==Xml&&local=="space"){if(value!="preserve")throw budget.Unsupported();}
            else if(field&&ns.Length==0&&local=="name")name=value;
            else throw budget.Unsupported();
        }
        reader.MoveToElement();if(field&&name is null)throw budget.Malformed();return name;
    }

    private sealed class Pieces
    {
        private readonly FormDataImportBudget budget;
        private readonly List<string> pieces;private int length;
        internal Pieces(FormDataImportBudget budget)
        {this.budget=budget;budget.Reserve(96);pieces=new();}
        internal void Append(ReadOnlySpan<char> value)
        {
            if(value.IsEmpty)return;if(value.Length>System.Array.MaxLength/sizeof(char)-length)throw budget.Limit("MaxAccountedStorageBytes");
            budget.Reserve(64L+2L*value.Length);budget.Work(value.Length);budget.Add(pieces,new string(value));length+=value.Length;
        }
        internal void Escape(string value,bool attribute=false)
        {
            int start=0;
            for(int i=0;i<value.Length;i++)
            {
                budget.Work();string? replacement=value[i] switch{'&'=>"&amp;",'<'=>"&lt;",'>'=>"&gt;",'"' when attribute=>"&quot;",'\r'=>"&#13;",'\n' when attribute=>"&#10;",'\t' when attribute=>"&#9;",_=>null};
                if(replacement is null)continue;Append(value.AsSpan(start,i-start));Append(replacement);start=i+1;
            }
            Append(value.AsSpan(start));
        }
        internal string Finish()
        {
            budget.Reserve(64L+2L*length);
            return string.Create(length,(pieces,budget),static(destination,state)=>
            {
                int at=0;foreach(string item in state.pieces)
                {for(int start=0;start<item.Length;start+=1024){int n=Math.Min(1024,item.Length-start);state.budget.Work(n);item.AsSpan(start,n).CopyTo(destination.Slice(at,n));at+=n;}}
            });
        }
    }
}

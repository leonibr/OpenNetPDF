using System.Xml;

namespace OpenNetPdf;

internal sealed partial class XfdfFormDataReader
{
    private async ValueTask<string> RichValue()
    {
        if(reader.IsEmptyElement)throw budget.Malformed();
        int wrapper=reader.Depth;bool body=false,done=false;var output=new Pieces(budget);
        while(await Next().ConfigureAwait(false))
        {
            if(reader.NodeType==XmlNodeType.EndElement&&reader.Depth==wrapper)
            {
                if(!body||!done)throw budget.Malformed();string rich=output.Finish();budget.Text(Utf8(rich,budget));return rich;
            }
            bool inside=body&&!done;
            switch(reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    bool root=reader.Depth==wrapper+1;
                    if(reader.NamespaceURI!=Html||reader.LocalName is not ("body" or "p" or "span" or "b" or "i"))throw budget.Unsupported();
                    if(root)
                    {if(body||reader.LocalName!="body")throw budget.Malformed();body=true;}
                    else if(!inside||reader.LocalName=="body")throw budget.Unsupported();
                    string local=reader.LocalName;bool empty=reader.IsEmptyElement;
                    output.Append("<");output.Append(local);
                    if(root){output.Append(" xmlns=\"");output.Append(Html);output.Append("\" xmlns:xfa=\"");output.Append(Xfa);output.Append("\"");}
                    await RichAttributes(output,root).ConfigureAwait(false);output.Append(">");
                    if(empty){output.Append("</");output.Append(local);output.Append(">");if(root)done=true;}
                    break;
                }
                case XmlNodeType.EndElement:
                    if(!inside||reader.NamespaceURI!=Html)throw budget.Malformed();
                    output.Append("</");output.Append(reader.LocalName);output.Append(">");if(reader.Depth==wrapper+1)done=true;break;
                case XmlNodeType.Text:case XmlNodeType.Whitespace:case XmlNodeType.SignificantWhitespace:
                {
                    string text=await Content().ConfigureAwait(false);
                    if(inside)output.Escape(text);else if(!Whitespace(text))throw budget.Malformed();break;
                }
                case XmlNodeType.Comment:
                    if(inside)throw budget.Unsupported();await Content().ConfigureAwait(false);break;
                default:throw budget.Unsupported();
            }
        }
        throw budget.Malformed();
    }

    private async ValueTask RichAttributes(Pieces output,bool root)
    {
        for(int i=0;i<reader.AttributeCount;i++)
        {
            reader.MoveToAttribute(i);budget.Node();string local=reader.LocalName,ns=reader.NamespaceURI;
            Name();string value=await Content(true).ConfigureAwait(false);
            if(ns==Xmlns)
            {
                // Namespace alias spelling is not rich-text meaning. Re-emit a
                // fixed closed binding so the existing I42 admission sees the
                // same expanded names without accepting arbitrary XML roles.
                if(!KnownNamespace(value))throw budget.Unsupported();continue;
            }
            if(ns.Length==0&&local=="style")output.Append(" style=\"");
            else if(root&&ns==Xfa&&local is "contentType" or "APIVersion" or "spec")
            {output.Append(" xfa:");output.Append(local);output.Append("=\"");}
            else throw budget.Unsupported();
            output.Escape(value,true);output.Append("\"");
        }
        reader.MoveToElement();
    }
}

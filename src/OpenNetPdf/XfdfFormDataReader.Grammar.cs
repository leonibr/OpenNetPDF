using System.Xml;

namespace OpenNetPdf;

internal sealed partial class XfdfFormDataReader
{
    private sealed class NameNode(string segment)
    {
        internal readonly string Segment=segment;
        internal readonly List<NameNode> Children=new();
        internal bool Declared,Terminal;
    }
    private sealed class FieldFrame(string fullName,NameNode node,int depth)
    {
        internal readonly string FullName=fullName;
        internal readonly NameNode Node=node;
        internal readonly int Depth=depth;
        internal readonly List<string> Values=new();
        internal bool Children;
        internal string? Rich;
    }

    private async ValueTask<FormDataRecord[]> Document(WireEncoding encoding)
    {
        budget.Reserve(256);var records=new List<FormDataRecord>();var stack=new List<FieldFrame>();
        budget.Reserve(128);var names=new NameNode("");
        bool root=false,closed=false,fields=false,inFields=false;
        while(await Next().ConfigureAwait(false))
        {
            switch(reader.NodeType)
            {
                case XmlNodeType.XmlDeclaration:await Declaration(encoding).ConfigureAwait(false);break;
                case XmlNodeType.Element:
                {
                    if(reader.NamespaceURI!=Xfdf)throw budget.Unsupported();
                    string local=reader.LocalName;
                    if(local=="xfdf"&&reader.Depth==0&&!root)
                    {
                        root=true;await OuterAttributes(false).ConfigureAwait(false);
                        if(reader.IsEmptyElement)throw budget.Malformed();break;
                    }
                    if(!root||closed)throw budget.Malformed();
                    if(local=="fields"&&reader.Depth==1&&fields)throw budget.Malformed();
                    if(local=="fields"&&reader.Depth==1&&!fields)
                    {
                        fields=true;await OuterAttributes(false).ConfigureAwait(false);inFields=!reader.IsEmptyElement;break;
                    }
                    if(!inFields)throw budget.Unsupported();
                    if(local=="field"&&reader.Depth==2+stack.Count)
                    {
                        budget.Field();string partial=(await OuterAttributes(true).ConfigureAwait(false))!;
                        FieldFrame? parent=stack.Count==0?null:stack[^1];
                        if(parent is not null)
                        {
                            if(parent.Values.Count!=0||parent.Rich is not null)throw budget.Malformed();parent.Children=true;
                            for(int i=0;i<partial.Length;i++){budget.Work();if(partial[i]=='.')throw budget.Malformed();}
                        }
                        string full=partial;
                        if(parent is not null)
                        {
                            long size=(long)parent.FullName.Length+1+partial.Length;
                            if(size>System.Array.MaxLength/sizeof(char))throw budget.Limit("MaxAccountedStorageBytes");
                            budget.Reserve(64+2*size);budget.Work(size);full=string.Concat(parent.FullName,".",partial);budget.Text(Utf8(full,budget));
                        }
                        NameNode node=Declare(names,full);budget.Reserve(128);
                        var frame=new FieldFrame(full,node,reader.Depth);
                        if(reader.IsEmptyElement)Complete(frame,records);else budget.Add(stack,frame);break;
                    }
                    if(stack.Count!=0&&reader.Depth==stack[^1].Depth+1&&local is "value" or "value-richtext")
                    {
                        var current=stack[^1];if(current.Children)throw budget.Malformed();budget.Value();
                        await OuterAttributes(false).ConfigureAwait(false);
                        if(local=="value")budget.Add(current.Values,await PlainValue().ConfigureAwait(false));
                        else
                        {
                            if(current.Rich is not null)throw budget.Malformed();
                            current.Rich=await RichValue().ConfigureAwait(false);
                        }
                        break;
                    }
                    throw budget.Unsupported();
                }
                case XmlNodeType.EndElement:
                    if(reader.NamespaceURI!=Xfdf)throw budget.Unsupported();
                    if(reader.LocalName=="field"&&stack.Count!=0&&reader.Depth==stack[^1].Depth)
                    {var frame=stack[^1];stack.RemoveAt(stack.Count-1);Complete(frame,records);}
                    else if(reader.LocalName=="fields"&&reader.Depth==1&&inFields&&stack.Count==0)inFields=false;
                    else if(reader.LocalName=="xfdf"&&reader.Depth==0&&root&&fields&&!inFields&&stack.Count==0)closed=true;
                    else throw budget.Malformed();
                    break;
                case XmlNodeType.Text:case XmlNodeType.CDATA:case XmlNodeType.Whitespace:case XmlNodeType.SignificantWhitespace:
                    if(!Whitespace(await Content().ConfigureAwait(false)))throw budget.Unsupported();break;
                case XmlNodeType.Comment:await Content().ConfigureAwait(false);break;
                default:throw budget.Unsupported();
            }
        }
        if(!root||!closed||!fields||inFields||stack.Count!=0)throw budget.Malformed();
        return budget.Finish(records);
    }

    private bool Whitespace(string value)
    {foreach(char ch in value){budget.Work();if(!White(ch))return false;}return true;}

    private NameNode Declare(NameNode root,string full)
    {
        NameNode node=root;int start=0,depth=0;
        for(int at=0;at<=full.Length;at++)
        {
            budget.Work();if(at<full.Length&&full[at]!='.')continue;
            if(at==start||node.Terminal)throw budget.Malformed();budget.Depth(++depth);
            NameNode? found=null;
            foreach(var child in node.Children)
            {
                budget.Work();if(child.Segment.Length!=at-start)continue;bool equal=true;
                for(int k=0;k<child.Segment.Length;k++){budget.Work();if(child.Segment[k]!=full[start+k]){equal=false;break;}}
                if(equal){found=child;break;}
            }
            if(found is null)
            {
                budget.Reserve(128L+2L*(at-start));budget.Node();
                found=new NameNode(full.Substring(start,at-start));budget.Add(node.Children,found);
            }
            node=found;start=at+1;
        }
        if(node.Declared)throw budget.Malformed();node.Declared=true;return node;
    }

    private void Complete(FieldFrame frame,List<FormDataRecord> records)
    {
        budget.Node();if(frame.Children)return;
        if(frame.Node.Children.Count!=0||frame.Node.Terminal)throw budget.Malformed();frame.Node.Terminal=true;
        var values=budget.Finish(frame.Values,IntPtr.Size);budget.Reserve(96);
        var kind=values.Length==0?FormDataValueKind.Missing:values.Length==1?FormDataValueKind.Text:FormDataValueKind.TextArray;
        budget.Add(records,new FormDataRecord(frame.FullName,kind,values,frame.Rich,null));
    }

    private async ValueTask<string> PlainValue()
    {
        if(reader.IsEmptyElement)return string.Empty;
        int depth=reader.Depth;var value=new Pieces(budget);
        while(await Next().ConfigureAwait(false))
        {
            if(reader.NodeType==XmlNodeType.EndElement&&reader.Depth==depth)return value.Finish();
            if(reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
                value.Append(await Content().ConfigureAwait(false));
            else throw budget.Unsupported();
        }
        throw budget.Malformed();
    }
}

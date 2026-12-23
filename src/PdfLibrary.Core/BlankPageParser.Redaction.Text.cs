namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record RedactionFont(Dictionary Dictionary, int Id, byte[] Name, PdfRedactionSourceIdentity? Source);
    private readonly List<RedactionFont> redactionFonts = [];
    private PdfRedactionText? redactionText;
    private readonly HashSet<byte[]> redactionByteOwners=new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<TextFont> redactionFontData=[];
    private void OwnRedactionFontData(TextFont font)
    {
        if(redactionOperation is not {} operation||redactionFontData.Contains(font))return;
        operation.Reserve(128);redactionFontData.Add(font);
        foreach(var value in font.Map.Values){operation.Work(1);OwnRedactionBytes(value);}
    }
    private void OwnRedactionBytes(byte[] bytes)
    {
        if(redactionOperation is not {} operation||redactionByteOwners.Contains(bytes))return;
        try{operation.Reserve(128);operation.Work(bytes.Length);redactionByteOwners.Add(bytes);}
        catch{System.Array.Clear(bytes);throw;}
    }
    internal void ReleaseRedactionObservation()
    {
        foreach(var bytes in redactionByteOwners)System.Array.Clear(bytes);
        foreach(var font in redactionFonts)System.Array.Clear(font.Name);
        foreach(var samples in redactionImageSamples.Values)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
        foreach(var samples in redactionImageIntrinsicAlphaSamples.Values)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
        foreach(var decode in redactionImageDecodePairs.Values)System.Array.Clear(decode);
        foreach(var mask in redactionImageSoftMasks.Values){System.Security.Cryptography.CryptographicOperations.ZeroMemory(mask.Samples);System.Array.Clear(mask.DecodePairs);}
        foreach(var mask in redactionImageHardMasks.Values){System.Security.Cryptography.CryptographicOperations.ZeroMemory(mask.Samples);System.Array.Clear(mask.DecodePairs);}
        redactionByteOwners.Clear();redactionFonts.Clear();redactionFontData.Clear();redactionText=null;
            redactionImageAcquisitions.Clear();redactionImageSamples.Clear();redactionImageBlackHighMasks.Clear();redactionImageDecodePairs.Clear();redactionImageDecodeWasIgnored.Clear();redactionImageStencil.Clear();redactionImageColorKeyMasksBlack.Clear();
        redactionImageIntrinsicAlphaSamples.Clear();
        redactionImageSoftMasks.Clear();
        redactionImageHardMasks.Clear();
        redactionFormInvocation = null;
    }

    private void RecordRedactionFontSelection(Dictionary selected, Value identity, byte[] name)
    {
        if (redactionOperation is not { } operation) return;
        operation.Reserve(256L+name.Length); operation.Work(2L*name.Length);
        PdfRedactionSourceIdentity? source=identity is Reference r?new(r.Object,r.Generation):null;
        int id=redactionFonts.Count+1;
        foreach(var previous in redactionFonts)
        {operation.Work(1);if(ReferenceEquals(previous.Dictionary,selected)||source is not null&&previous.Source==source){id=previous.Id;break;}}
        redactionFonts.Add(new(selected,id,name.ToArray(),source));
    }

    private bool ObserveRedactionTextOperator(string name, Value?[] operands, int count, TextMatrix ctm,
        Reference reference, long origin)
    {
        if (name is not ("BT" or "ET" or "Tf" or "Tm" or "Tr" or "Tc" or "Tw" or "Tz" or "Ts" or "TL"
            or "Td" or "TD" or "T*" or "Tj" or "TJ" or "'" or "\"" or "BDC" or "EMC"))
        { redactionText=null; return false; }
        var operation=redactionOperation!;
        if (name=="Tr" && count==1 && operands[0] is Number {Integer:>=4})
            throw operation.Unsupported("I63-clip-dependency");
        operation.Reserve(256);
        var text=new PdfRedactionText { Show=name is "Tj" or "TJ" or "'" or "\"",
            Position=name is "Tm" or "Td" or "TD" or "T*",FontSelection=name=="Tf", ActualEnd=name=="EMC",Quote=name is "'" or "\"" };
        try
        {
        if(name=="\""&&count==3&&operands[0] is Number word&&operands[1] is Number character)
        {operation.Reserve(80);text.Spacing=[word.Real,character.Real];}
        if(name=="TD"&&count==2&&operands[1] is Number vertical)text.Leading=-vertical.Real;
        if(name=="BDC")
        {
            if(count!=2||operands[0] is not Name tag||!Matches(tag.Bytes,"Span")
                ||operands[1] is not Dictionary {Items.Count:1} properties
                ||!TryGet(properties,"ActualText",out var replacement)||replacement is not Text actual)
                throw operation.Unsupported("I63-semantic-closure");
            OwnRedactionBytes(actual.Bytes);text.ActualStart=true; text.Decoded=CopyRedactionUnicode(actual.Bytes,2);
        }
        long length=0;
        Emit(fragment=> { operation.Work(fragment.Length); length=checked(length+fragment.Length); });
        if(length>System.Array.MaxLength)throw operation.Limit("MaxRewrittenBytes");
        operation.Reserve(64L+length);operation.Work(2L*length);text.Syntax=new byte[(int)length];int at=0;
        Emit(fragment=> { operation.Work(fragment.Length);foreach(char c in fragment)text.Syntax[at++]=checked((byte)c); });
        redactionText=text;
        redactionObserver!(new(redactionPage,reference.Object,reference.Generation,origin,name,[], -1,null,
            new(ctm.A,ctm.B,ctm.C,ctm.D,ctm.E,ctm.F)){Text=text});
        return true;
        }
        catch
        {
            System.Array.Clear(text.Syntax);System.Array.Clear(text.Decoded);System.Array.Clear(text.Pending);System.Array.Clear(text.Spacing);
            throw;
        }

        void Emit(PdfRedactionTextFragment output)
        {
            if(text.Quote)
            {if(count<1||operands[count-1] is not Text)throw operation.Unsupported("I63-content-profile");ValueSyntax(operands[count-1]!,output,0);output(" Tj\n");return;}
            for(int i=0;i<count;i++){ValueSyntax(operands[i]!,output,0);output(" ");}
            output(name);output("\n");
        }
        void ValueSyntax(Value value,PdfRedactionTextFragment output,int depth)
        {
            operation.Work(1);if(depth>operation.MaximumDepth)throw operation.Limit("MaxDepth");
            switch(value)
            {
                case Number number: PdfDocumentBuilder.EmitRedactionNumber(number.Real,output,operation.Work);break;
                case Text shown: output("<");Hex(shown.Bytes,output);output(">");break;
                case Name key: output("/");Span<char> escape=stackalloc char[3];foreach(byte b in key.Bytes)
                    { operation.Work(1);escape[0]='#';escape[1]="0123456789ABCDEF"[b>>4];escape[2]="0123456789ABCDEF"[b&15];output(escape); }escape.Clear();break;
                case Array array: output("[");foreach(var item in array.Items){ValueSyntax(item,output,depth+1);output(" ");}output("]");break;
                case Dictionary dictionary when text.ActualStart:
                    output("<< /ActualText ");ValueSyntax(dictionary.Items.Values.First(),output,depth+1);output(" >>");break;
                default:throw operation.Unsupported("I63-content-profile");
            }
        }
        void Hex(byte[] bytes,PdfRedactionTextFragment output)
        { Span<char> pair=stackalloc char[2];foreach(byte b in bytes){operation.Work(1);pair[0]="0123456789ABCDEF"[b>>4];pair[1]="0123456789ABCDEF"[b&15];output(pair);}pair.Clear(); }
    }

    private char[] CopyRedactionUnicode(byte[] bytes,int skip=0)
    {
        var operation=redactionOperation!;
        if(bytes.Length<skip||(bytes.Length-skip)%2!=0||skip==2&&(bytes[0]!=254||bytes[1]!=255))
            throw operation.Unsupported("I63-content-profile");
        int count=(bytes.Length-skip)/2;
        if(operation is IPdfTextRedactionOperation textBudget)textBudget.TextCodeUnits(count);
        operation.Reserve(64L+2L*count);operation.Work(2L*count);var result=new char[count];
        for(int i=0;i<count;i++)result[i]=(char)((bytes[skip+2*i]<<8)|bytes[skip+2*i+1]);
        try
        {
            for(int i=0;i<count;i++)
            {operation.Work(1);if(char.IsHighSurrogate(result[i])){if(++i>=count||!char.IsLowSurrogate(result[i]))throw operation.Unsupported("I63-content-profile");}else if(char.IsLowSurrogate(result[i]))throw operation.Unsupported("I63-content-profile");}
        }
        catch{System.Array.Clear(result);throw;}
        return result;
    }

    private void ObserveRedactionGlyph(Dictionary selected, byte[] unicode, TextMatrix matrix)
    {
        if(redactionOperation is not { } operation||redactionText is not {Show:true} text)return;
        if(operation is IPdfTextRedactionOperation textBudget)textBudget.Glyph();
        if(text.Quote&&text.PendingCount==0)text.Before=new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        if(unicode.Length==0)throw operation.Unsupported("I63-content-profile");
        OwnRedactionBytes(unicode);
        var characters=CopyRedactionUnicode(unicode);
        try
        {
            if(characters.Length>System.Array.MaxLength-text.PendingCount)throw operation.Limit("MaxTextCodeUnits");
            int needed=text.PendingCount+characters.Length;
            if(needed>text.Pending.Length)
            {
                int capacity=(int)Math.Min(System.Array.MaxLength,Math.Max(needed,Math.Max(16L,2L*text.Pending.Length)));
                operation.Reserve(64L+2L*capacity);operation.Work(2L*capacity+text.PendingCount);
                var next=new char[capacity];text.Pending.CopyTo(next,0);System.Array.Clear(text.Pending);text.Pending=next;
            }
            characters.CopyTo(text.Pending,text.PendingCount);text.PendingCount=needed;
        }
        finally{System.Array.Clear(characters);}
    }

    private void CompleteRedactionTextOperator(Dictionary? selected, TextMatrix before, TextMatrix after)
    {
        if(redactionOperation is not { } operation||redactionText is not { } text)return;
        if(text.Show&&text.Before==default)text.Before=new(before.A,before.B,before.C,before.D,before.E,before.F);
        text.After=new(after.A,after.B,after.C,after.D,after.E,after.F);
        if(selected is not null&&(text.Show||text.FontSelection))
        {
            for(int at=redactionFonts.Count-1;at>=0;at--)
            {
                var font=redactionFonts[at];
                operation.Work(1);if(!ReferenceEquals(font.Dictionary,selected))continue;
                operation.Reserve(64L+font.Name.Length);operation.Work(2L*font.Name.Length);
                text.Font=font.Id;text.FontName=font.Name.ToArray();text.FontSource=font.Source;break;
            }
            if(text.Font==0)throw operation.Unsupported("I63-font-closure");
        }
        if(text.Show)
        {
            operation.Reserve(64L+2L*text.PendingCount);operation.Work(2L*text.PendingCount);
            text.Decoded=text.Pending.AsSpan(0,text.PendingCount).ToArray();System.Array.Clear(text.Pending);text.Pending=[];
        }
        redactionText=null;
    }
}

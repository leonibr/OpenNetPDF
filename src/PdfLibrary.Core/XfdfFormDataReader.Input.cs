using System.Text;
using System.Xml;

namespace PdfLibrary;

internal sealed partial class XfdfFormDataReader
{
    private enum WireEncoding { Utf8,Utf16Be,Utf16Le }

    // A forward-only replay of at most four already-funded prefix bytes. It
    // never owns the source and never changes the caller's position explicitly.
    private sealed class Input(Stream source,FormDataImportBudget budget,bool asynchronous) : Stream
    {
        private readonly byte[] prefix=budget.Array<byte>(4,1);
        private int length,cursor;private bool header=true;
        internal void EndHeader()=>header=false;
        internal long BytesRead {get;private set;}
        internal WireEncoding Encoding {get;private set;}
        internal async ValueTask Initialize()
        {
            while(length<prefix.Length)
            {
                int read=await Source(prefix.AsMemory(length,prefix.Length-length)).ConfigureAwait(false);
                if(read==0)break;length+=read;
            }
            if(length>=4&&(prefix[0]==0&&prefix[1]==0&&prefix[2]==254&&prefix[3]==255
                ||prefix[0]==255&&prefix[1]==254&&prefix[2]==0&&prefix[3]==0
                ||prefix[0]==0&&prefix[1]==0&&prefix[2]==0&&Opening(prefix[3])
                ||Opening(prefix[0])&&prefix[1]==0&&prefix[2]==0&&prefix[3]==0))throw budget.Unsupported();
            if(length>=2&&prefix[0]==254&&prefix[1]==255)Encoding=WireEncoding.Utf16Be;
            else if(length>=2&&prefix[0]==255&&prefix[1]==254)Encoding=WireEncoding.Utf16Le;
            else if(length>=2&&(prefix[0]==0&&Opening(prefix[1])||Opening(prefix[0])&&prefix[1]==0))throw budget.Unsupported();
        }
        private async ValueTask<int> Source(Memory<byte> output)
        {
            budget.Check();if(output.Length==0)return 0;
            int wanted=(int)Math.Min(header?1:256,Math.Min(output.Length,budget.MaxInputBytes-BytesRead));
            if(wanted==0)wanted=1;
            int read=asynchronous?await source.ReadAsync(output[..wanted],budget.Token).ConfigureAwait(false):source.Read(output.Span[..wanted]);
            budget.Check();BytesRead+=read;if(BytesRead>budget.MaxInputBytes)throw budget.Limit("MaxInputBytes");budget.Work(read);return read;
        }
        private int Prefix(Span<byte> output)
        {int n=Math.Min(output.Length,length-cursor);prefix.AsSpan(cursor,n).CopyTo(output);cursor+=n;budget.Work(n);return n;}
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {
            if(asynchronous)throw new InvalidOperationException("Synchronous XFDF source read in async mode.");
            budget.Check();int n=Prefix(buffer);if(n!=0||buffer.IsEmpty)return n;
            int wanted=(int)Math.Min(header?1:256,Math.Min(buffer.Length,budget.MaxInputBytes-BytesRead));if(wanted==0)wanted=1;
            n=source.Read(buffer[..wanted]);budget.Check();BytesRead+=n;if(BytesRead>budget.MaxInputBytes)throw budget.Limit("MaxInputBytes");budget.Work(n);return n;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {cancellationToken.ThrowIfCancellationRequested();budget.Check();int n=Prefix(buffer.Span);return n!=0||buffer.IsEmpty?n:await Source(buffer).ConfigureAwait(false);}
        public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken cancellationToken)=>ReadAsync(buffer.AsMemory(offset,count),cancellationToken).AsTask();
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush()=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        private static bool Opening(byte value)=>value is 60 or 32 or 9 or 10 or 13;
    }

    private sealed class TextInput(TextReader source,FormDataImportBudget budget,bool asynchronous) : TextReader
    {
        private enum Mode { Text,Probe,Tag,Comment,Cdata,Pi }
        private Mode mode;private char quote;private readonly char[] probe=budget.Array<char>(9,sizeof(char));
        private int used,tail,piTarget,declState,versionAt;private char versionQuote;private bool targetXml=true,version11=true;
        public override int Read(char[] buffer,int index,int count)=>Read(buffer.AsSpan(index,count));
        public override int Read(Span<char> buffer)
        {
            if(asynchronous)throw new InvalidOperationException("Synchronous XFDF text read in async mode.");
            budget.Check();int n=source.Read(buffer[..Math.Min(256,buffer.Length)]);Observe(buffer[..n]);return n;
        }
        public override async ValueTask<int> ReadAsync(Memory<char> buffer,CancellationToken cancellationToken=default)
        {
            cancellationToken.ThrowIfCancellationRequested();budget.Check();
            int n=await source.ReadAsync(buffer[..Math.Min(256,buffer.Length)],budget.Token).ConfigureAwait(false);Observe(buffer.Span[..n]);return n;
        }
        public override Task<int> ReadAsync(char[] buffer,int index,int count)=>ReadAsync(buffer.AsMemory(index,count),budget.Token).AsTask();
        private void Observe(ReadOnlySpan<char> text)
        {
            budget.Work(text.Length);
            long markup=0;foreach(char ch in text)if(ch is '<' or '=')markup++;
            // This funds XmlReader's growing values, NodeData, namespace and
            // duplicate-attribute tables before the reader sees those characters.
            // It mirrors the existing XMP conservative parser envelope, streamed.
            budget.Reserve(checked(32L*text.Length+512L*markup));
            foreach(char ch in text)
            {
                budget.Work();
                switch(mode)
                {
                    case Mode.Text:if(ch=='<'){mode=Mode.Probe;probe[0]='<';used=1;}break;
                    case Mode.Probe:
                        probe[used++]=ch;var current=probe.AsSpan(0,used);
                        if(current.SequenceEqual("<!DOCTYPE"))throw budget.Unsupported();
                        if(current.SequenceEqual("<!--")){mode=Mode.Comment;tail=0;break;}
                        if(current.SequenceEqual("<![CDATA[")){mode=Mode.Cdata;tail=0;break;}
                        if(current.SequenceEqual("<?")){mode=Mode.Pi;tail=piTarget=declState=versionAt=0;targetXml=version11=true;break;}
                        if(!"<!DOCTYPE".AsSpan().StartsWith(current)&&!"<!--".AsSpan().StartsWith(current)&&!"<![CDATA[".AsSpan().StartsWith(current))
                        {mode=Mode.Tag;quote='\0';Tag(ch);}break;
                    case Mode.Tag:Tag(ch);break;
                    case Mode.Comment:if(ch=='>'&&tail>=2){mode=Mode.Text;tail=0;}else tail=ch=='-'?Math.Min(2,tail+1):0;break;
                    case Mode.Cdata:if(ch=='>'&&tail>=2){mode=Mode.Text;tail=0;}else tail=ch==']'?Math.Min(2,tail+1):0;break;
                    case Mode.Pi:
                        Declaration(ch);
                        if(ch=='>'&&tail==1){mode=Mode.Text;tail=0;}else tail=ch=='?'?1:0;break;
                }
            }
        }
        private void Tag(char ch)
        {if(quote!='\0'){if(ch==quote)quote='\0';}else if(ch is '\'' or '"')quote=ch;else if(ch=='>')mode=Mode.Text;}
        private void Declaration(char ch)
        {
            // XmlReader rejects 1.1 before exposing XmlDeclaration. Recognize its
            // mandatory first version attribute without parsing a second XML DOM
            // or mistaking literal text/comments/CDATA for a declaration.
            if(piTarget<3){if(ch!="xml"[piTarget])targetXml=false;piTarget++;return;}
            if(!targetXml)return;
            switch(declState)
            {
                case 0:if(White(ch))return;if(ch=='v'){declState=1;versionAt=1;}else targetXml=false;break;
                case 1:if(ch!="version"[versionAt++]){targetXml=false;break;}if(versionAt==7)declState=2;break;
                case 2:if(White(ch))return;if(ch=='=')declState=3;else targetXml=false;break;
                case 3:if(White(ch))return;if(ch is '\'' or '"'){versionQuote=ch;versionAt=0;version11=true;declState=4;}else targetXml=false;break;
                case 4:
                    if(ch==versionQuote){if(versionAt==3&&version11)throw budget.Unsupported();targetXml=false;}
                    else{if(versionAt>=3||ch!="1.1"[versionAt])version11=false;versionAt++;}break;
            }
        }
    }

    private sealed class Names(FormDataImportBudget budget) : XmlNameTable
    {
        private sealed record Entry(string Text,uint Hash,Entry? Next);
        private readonly Entry?[] buckets=budget.Array<Entry?>(256,IntPtr.Size);
        public override string Add(string value)=>Add(value.AsSpan(),value);
        public override string Add(char[] value,int start,int length)=>Add(value.AsSpan(start,length),null);
        public override string? Get(string value)=>Find(value.AsSpan(),Hash(value.AsSpan()));
        public override string? Get(char[] value,int start,int length){var span=value.AsSpan(start,length);return Find(span,Hash(span));}
        private string Add(ReadOnlySpan<char> text,string? existing)
        {
            if(text.IsEmpty)return string.Empty;long bytes=Utf8(text,budget);budget.Lexical(bytes);
            uint hash=Hash(text);var found=Find(text,hash);if(found is not null)return found;
            budget.Node();budget.Reserve(96L+2L*text.Length);string owned=existing??new string(text);
            int bucket=(int)(hash&255);buckets[bucket]=new(owned,hash,buckets[bucket]);return owned;
        }
        private uint Hash(ReadOnlySpan<char> text)
        {uint hash=2166136261;foreach(char ch in text){budget.Work();hash=unchecked((hash^ch)*16777619);}return hash;}
        private string? Find(ReadOnlySpan<char> text,uint hash)
        {
            if(text.IsEmpty)return string.Empty;
            for(var entry=buckets[(int)(hash&255)];entry is not null;entry=entry.Next)
            {budget.Work();if(entry.Hash!=hash||entry.Text.Length!=text.Length)continue;bool same=true;for(int i=0;i<text.Length;i++){budget.Work();if(text[i]!=entry.Text[i]){same=false;break;}}if(same)return entry.Text;}
            return null;
        }
    }
    private static bool White(char ch)=>ch is ' ' or '\t' or '\r' or '\n';
    private static long Utf8(ReadOnlySpan<char> text,FormDataImportBudget budget)
    {
        long bytes=0;
        for(int i=0;i<text.Length;i++)
        {
            budget.Work();int scalar=text[i];if(char.IsHighSurrogate(text[i])){budget.Work();if(++i>=text.Length||!char.IsLowSurrogate(text[i]))throw budget.Malformed();scalar=65536;}
            else if(char.IsLowSurrogate(text[i]))throw budget.Malformed();bytes+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
        }
        return bytes;
    }
}

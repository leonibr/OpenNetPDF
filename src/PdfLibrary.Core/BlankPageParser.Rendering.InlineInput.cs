using System.IO.Compression;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Owns only this image's bounded prefix, never a speculative remainder of
    // the content stream. Array initialization, copy and eventual clear prepaid.
    private sealed class InlineImageBytes(BlankPageParser owner,long origin,long limit,string limitName):IDisposable
    {
        private byte[] bytes=[];internal int Count;private long storage;
        internal ReadOnlyMemory<byte> Memory=>bytes.AsMemory(0,Count);
        internal void Add(int value)
        {
            owner.budget.Work(1,origin);
            if(value<0)throw owner.budget.Malformed(origin);
            if(Count>=limit||Count==System.Array.MaxLength)throw owner.budget.Limit(limitName,origin);
            if(Count==bytes.Length)
            {
                int capacity=(int)Math.Min(Math.Min(limit,System.Array.MaxLength),Math.Max(64L,2L*bytes.Length));
                long held=96L+capacity;owner.budget.Storage(held,origin);
                byte[]? next=null;
                try
                {
                    owner.InlineWork(2L*capacity,origin);next=new byte[capacity];
                    for(int at=0;at<Count;at+=1024)
                    {int count=Math.Min(1024,Count-at);owner.budget.Work(count,origin);bytes.AsSpan(at,count).CopyTo(next.AsSpan(at,count));}
                    owner.budget.Check(origin);System.Array.Clear(bytes);
                    long old=storage;bytes=next;next=null;storage=held;if(old!=0)owner.budget.ReleaseStorage(old);
                }
                catch{if(next is not null)System.Array.Clear(next);owner.budget.ReleaseStorage(held);throw;}
            }
            bytes[Count++]=(byte)value;
        }
        public void Dispose(){System.Array.Clear(bytes);bytes=[];Count=0;long held=storage;storage=0;if(held!=0)owner.budget.ReleaseStorage(held);}
    }
    private sealed class InlineImageInput(BlankPageParser owner,AsyncObjectTokens? tokens,bool asynchronous,long origin)
    {
        internal bool IsAsync=>asynchronous;
        private ReadOnlyMemory<byte> lookahead;private int at;
        internal void Replay(ReadOnlyMemory<byte> tail){lookahead=tail;at=0;}
        internal ValueTask<int> Peek()=>at<lookahead.Length?ValueTask.FromResult((int)lookahead.Span[at]):
            asynchronous?tokens!.PeekByteAsync():ValueTask.FromResult(owner.objectCursor?.PeekByte()??owner.InlineRawByte(false));
        internal ValueTask<int> Take()=>at<lookahead.Length?ValueTask.FromResult((int)lookahead.Span[at++]):
            asynchronous?tokens!.TakeAsync():ValueTask.FromResult(owner.objectCursor?.ReadByte()??owner.InlineRawByte(true));
        internal async ValueTask<int> Required(){int value=await Take().ConfigureAwait(false);if(value<0)throw owner.budget.Malformed(origin);return value;}
        internal async ValueTask EndImage()
        {
            int value=await Required().ConfigureAwait(false);if(!InlineWhite(value))throw owner.budget.Malformed(origin);
            while(InlineWhite(await Peek().ConfigureAwait(false)))_ =await Take().ConfigureAwait(false);
            if(await Required().ConfigureAwait(false)!='E'||await Required().ConfigureAwait(false)!='I')throw owner.budget.Malformed(origin);
            value=await Peek().ConfigureAwait(false);
            if(value>=0&&!InlineWhite(value)&&value is not('(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%'))throw owner.budget.Malformed(origin);
            // Prefix probes read at most the framing needed to disprove another
            // fax EOL. EI is consumed through this same lookahead, not rescanned.
            if(at!=lookahead.Length)throw owner.budget.Malformed(origin);
            lookahead=default;
        }
    }
    private int InlineRawByte(bool take)
    {
        if(lexer.Position>=lexer.End)return -1;
        var input=(IObjectTextInput)lexer;
        return take?input.TakeTextByte():input.PeekTextByte();
    }
    private void InlineWork(long amount,long origin)
    {while(amount>0){long count=Math.Min(1024,amount);budget.Work(count,origin);amount-=count;}}
    private byte[] InlineFilters(Dictionary dictionary,Reference identity,long origin,out TiffPrediction?[] predictions,out int terminal)
    {
        terminal=0;if(!TryGet(dictionary,"Filter",out var raw)||raw is Null){predictions=[];return [];}
        int count=raw is Array array?array.Items.Count:1;
        if(count==0)throw budget.Malformed(origin);
        if(count>budget.Limits.MaxFilterChainLength)throw budget.Limit("MaxFilterChainLength",origin);
        budget.Storage(192L+64L*count,origin);budget.Work(2L*count,origin);
        var kinds=new byte[count];predictions=new TiffPrediction?[count];
        TryGet(dictionary,"DecodeParms",out var parameters);
        if(raw is Array&&parameters is not(null or Null)&&parameters is not Array)throw budget.Malformed(origin);
        if(raw is Array&&parameters is Array aligned&&aligned.Items.Count!=count)throw budget.Malformed(origin);
        if(raw is not Array&&parameters is not(null or Null or Dictionary))throw budget.Malformed(origin);
        for(int i=0;i<count;i++)
        {
            budget.Work(1,origin);Value item=raw is Array list?list.Items[i]:raw;
            if(item is not Name name)throw budget.Malformed(origin);
            Value? slot=parameters is Array slots?slots.Items[i]:parameters;
            if(slot is not(null or Null or Dictionary))throw budget.Malformed(origin);
            byte kind=Matches(name.Bytes,"ASCIIHexDecode")?(byte)0:Matches(name.Bytes,"ASCII85Decode")?(byte)2:
                Matches(name.Bytes,"FlateDecode")?(byte)1:Matches(name.Bytes,"DCTDecode")?(byte)6:
                Matches(name.Bytes,"CCITTFaxDecode")?(byte)7:(byte)255;
            if(TryReadManagedFilterParameters(name,slot,origin,out byte managed,out var prediction))
            {kind=managed;predictions[i]=prediction;}
            else if(kind==1&&slot is Dictionary p)predictions[i]=ReadAsyncTiffPrediction(p,origin,true);
            else if(kind is 0 or 2&&slot is Dictionary{Items.Count:>0})throw ManagedFilterUnsupported(origin);
            if(kind==255)
            {
                if(Matches(name.Bytes,"JBIG2Decode")||Matches(name.Bytes,"JPXDecode"))throw budget.Malformed(origin);
                throw Unsupported("I48-inline-filter",identity,origin);
            }
            if(kind is 6 or 7){if(i!=count-1)throw budget.Malformed(origin);terminal=kind;}
            kinds[i]=kind;
        }
        if(terminal!=0)
        {
            budget.Storage(96L+Math.Max(0,count-1),origin);var upstream=new byte[count-1];
            budget.Work(count,origin);kinds.AsSpan(0,count-1).CopyTo(upstream);
            return upstream;
        }
        return kinds;
    }
    private async ValueTask ReadInlineEncoded(InlineImageInput input,InlineImageBytes output,byte kind,
        SourceImageCodecHeader? spec,Reference identity,long origin)
    {
        long produced=0;
        void Produced(int amount)
        {
            if(amount>budget.Limits.MaxContentBytesPerStream-produced)throw budget.Limit("MaxContentBytesPerStream",origin);
            if(amount>budget.Limits.MaxLifetimeContentBytes-budget.LifetimeContentBytes)throw budget.Limit("MaxLifetimeContentBytes",origin);
            budget.AcceptDecoded(amount,origin);produced+=amount;budget.LifetimeContentBytes+=amount;
        }
        if(kind==0)
        {for(;;){int value=await input.Required().ConfigureAwait(false);output.Add(value);if(value=='>')return;}}
        if(kind==2)
        {
            for(;;){int value=await input.Required().ConfigureAwait(false);output.Add(value);
                if(value=='~'){do{value=await input.Required().ConfigureAwait(false);output.Add(value);}while(InlineWhite(value));if(value!='>')throw budget.Malformed(origin);return;}}
        }
        if(kind==3)
        {
            for(;;){int value=await input.Required().ConfigureAwait(false);output.Add(value);if(value==128)return;
                int count=value<128?value+1:1;for(int i=0;i<count;i++)output.Add(await input.Required().ConfigureAwait(false));}
        }
        if(kind is 4 or 5)
        {
            using var stage=new ManagedLzwStage(budget,origin,kind==4?1:0);
            budget.Storage(192,origin);byte[] one=[0],scratch=new byte[1];
            try
            {
                while(!stage.EodSeen)
                {
                    int value=await input.Required().ConfigureAwait(false);output.Add(value);one[0]=(byte)value;
                    int remaining=1;
                    do
                    {
                        var status=stage.Step(one.AsSpan(1-remaining,remaining),scratch,false,out int consumed,out int written);
                        remaining-=consumed;if(written!=0)Produced(written);
                        if(status==ManagedStageStatus.NeedInput)break;
                    }while(!stage.EodSeen);
                    if(remaining!=0)throw budget.Malformed(origin);
                }
            }
            finally{System.Array.Clear(one);System.Array.Clear(scratch);budget.ReleaseStorage(192);}
            return;
        }
        if(kind==1)
        {
            budget.Check(origin);
            if(!LegacyPlatformZlibHost.IsSupported)
                throw new PdfException("UnsupportedFeature","Open",featureId:"PDF-002",sourceOffset:origin);
            budget.Storage(65536,origin);var stream=new InlineFlateInput(input,output,budget,origin);
            ZLibStream? codec=null;Exception? primary=null;byte[]? scratch=null;
            try
            {
                budget.Work(2048,origin);scratch=new byte[1024];codec=new ZLibStream(stream,CompressionMode.Decompress,true);
                int count;
                do
                {
                    count=stream.Asynchronous?await codec.ReadAsync(scratch,budget.Token).ConfigureAwait(false):codec.Read(scratch);
                    budget.Work(count,origin);Produced(count);
                }while(count!=0);
            }
            catch(InvalidDataException error) when(!ReferenceEquals(error,stream.SourceFailure))
            {primary=budget.Malformed(origin);throw primary;}
            catch(Exception error){primary=error;throw;}
            finally
            {
                try{if(codec is not null){if(stream.Asynchronous)await codec.DisposeAsync().ConfigureAwait(false);else codec.Dispose();}}
                catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}
                finally{if(scratch is not null)System.Array.Clear(scratch);budget.ReleaseStorage(65536);}
            }
            return;
        }
        if(kind==6){await ReadInlineJpeg(input,output,origin).ConfigureAwait(false);return;}
        if(kind==7){await ReadInlineFax(input,output,spec!,identity,origin).ConfigureAwait(false);return;}
        throw budget.Malformed(origin);
    }
    // The same guarded BCL zlib codec used by existing Core filter cursors.
    // One-byte reads prevent pulling the following content operator into zlib.
    private sealed class InlineFlateInput(InlineImageInput input,InlineImageBytes output,ReaderBudget budget,long origin):Stream
    {
        internal bool Asynchronous=>input.IsAsync;
        internal Exception? SourceFailure;
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {
            if(Asynchronous)throw new InvalidOperationException("Synchronous inline source read during async acquisition.");
            if(buffer.IsEmpty)return 0;var pending=input.Required();if(!pending.IsCompleted)throw new InvalidOperationException();
            try{int value=pending.GetAwaiter().GetResult();output.Add(value);buffer[0]=(byte)value;return 1;}
            catch(Exception error){SourceFailure=error;throw;}
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();budget.Check(origin);if(buffer.IsEmpty)return 0;
            try{int value=await input.Required().ConfigureAwait(false);output.Add(value);buffer.Span[0]=(byte)value;return 1;}
            catch(Exception error){SourceFailure=error;throw;}}
        public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token)=>ReadAsync(buffer.AsMemory(offset,count),token).AsTask();
        public override void Flush(){}public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}

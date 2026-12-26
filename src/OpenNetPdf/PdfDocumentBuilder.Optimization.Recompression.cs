namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class OptimizationEncodedSink(OptimizationPlan plan):Stream
    {
        private byte[] bytes=[];
        private long storage;
        internal int Count{get;private set;}
        public override bool CanRead=>false;
        public override bool CanWrite=>true;
        public override bool CanSeek=>false;
        public override long Length=>Count;
        public override long Position{get=>Count;set=>throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> fragment)
        {
            plan.Work(fragment.Length);if(fragment.Length>plan.Limits.Stream-Count)throw plan.Limit("MaxOptimizationStreamBytes");
            if(fragment.Length>Array.MaxLength-Count)throw plan.Limit("MaxOptimizationAccountedStorageBytes");
            plan.Encoded(fragment.Length);int required=checked(Count+fragment.Length);
            if(required>bytes.Length)
            {
                int capacity=(int)Math.Min(Math.Min(Array.MaxLength,plan.Limits.Stream),Math.Max(required,Math.Max(1024L,2L*bytes.Length)));
                long next=checked(64L+capacity);plan.Reserve(next);plan.Work(checked(2L*capacity+2L*bytes.Length+Count));
                var replacement=new byte[capacity];bytes.AsSpan(0,Count).CopyTo(replacement);Array.Clear(bytes);bytes=replacement;
                if(storage!=0)plan.Release(storage);storage=next;
            }
            fragment.CopyTo(bytes.AsSpan(Count));Count=required;
        }
        internal byte[] Take()
        {
            plan.Reserve(checked(64L+Count));plan.Work(3L*Count);var result=new byte[Count];bytes.AsSpan(0,Count).CopyTo(result);return result;
        }
        protected override void Dispose(bool disposing){Array.Clear(bytes);bytes=[];if(storage!=0){plan.Release(storage);storage=0;}base.Dispose(disposing);}
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }

    private void StageOptimizationRecompression(OptimizationPlan plan)
    {
        plan.Reserve(4096);var frames=new CopiedEmitFrame[CopiedEmitFrameCapacity];
        try
        {
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            foreach(var obj in batch.Objects)
            {
                plan.Work(1);if(!obj.SaveReachable||obj.ContentEditImage is not null||obj.FormFont is not null||plan.LossyCopiedImages.Contains(obj)||OptimizationStream(obj) is not { } original)continue;
                plan.Object();if(original.LongLength>plan.Limits.Stream)throw plan.Limit("MaxOptimizationStreamBytes");
                plan.Encoded(original.Length);
                var body=OptimizationValue(StructureObjectOutput(obj));
                var filter=Field(body,"Filter");filter=filter is null?null:Resolve(filter);
                var parameters=Field(body,"DecodeParms");parameters=parameters is null?null:Resolve(parameters);
                if(filter?.Kind==CopiedPdfKind.Null)filter=null;if(parameters?.Kind==CopiedPdfKind.Null)parameters=null;
                int count=filter is null?0:filter.Kind==CopiedPdfKind.Array?filter.Items.Length:1;
                if(obj.StreamKind==CopiedPdfStreamKind.ImageGlobals&&count==0)
                {plan.Notice(PdfOptimizationReason.TerminalCodecPreserved);continue;}
                int prefix=count;CopiedPdfValue? terminal=null,terminalParameters=null;bool eligible=true;
                for(int i=0;i<count;i++)
                {
                    plan.Edge();var name=Resolve(filter!.Kind==CopiedPdfKind.Array?filter.Items[i]:filter);
                    if(name.Kind!=CopiedPdfKind.Name){eligible=false;break;}
                    if(Lossless(name.Bytes))continue;
                    if(i==count-1&&Terminal(name.Bytes))
                    {prefix=i;terminal=filter.Kind==CopiedPdfKind.Array?filter.Items[i]:filter;terminalParameters=Slot(i);break;}
                    eligible=false;break;
                }
                if(!eligible){plan.Notice(PdfOptimizationReason.UnsupportedFilterPreserved);continue;}
                if(terminal is not null&&prefix==0){plan.Notice(PdfOptimizationReason.TerminalCodecPreserved);continue;}
                plan.Reserve(1024+64L*count);
                CopiedPdfValue? decodeFilter=filter,decodeParameters=parameters;
                if(terminal is not null)
                {
                    var selected=new CopiedPdfValue[prefix];var slots=parameters is null?null:new CopiedPdfValue[prefix];
                    var missing=slots is null?null:new CopiedPdfValue(CopiedPdfKind.Null);
                    for(int i=0;i<prefix;i++){plan.Edge();selected[i]=filter!.Items[i];if(slots is not null)slots[i]=Slot(i)??missing!;}
                    decodeFilter=new(CopiedPdfKind.Array,items:selected);decodeParameters=slots is null?null:new(CopiedPdfKind.Array,items:slots);
                }
                var decodeBody=Header(body,original.Length,decodeFilter,decodeParameters);
                var view=new CopiedPdfObject(-1,CopiedPdfStreamKind.EmbeddedFile){Value=decodeBody,Stream=original};
                byte[]? encoded=null;Exception? primary=null;AttachmentOwnedDecoder? decoder=null;
                try
                {
                    var acquired=new AttachmentOwnedDecoder(this,view,plan.Work,plan.Token,plan.Started,plan.Deadline,plan.Operation,
                        static(_,_,_)=>{},SignedStorage,Decoded,plan.Limits.Stream);
                    decoder=acquired;
                    using var sink=new OptimizationEncodedSink(plan);
                    var context=new CompressionContext(this,0,plan.Token,plan.Started,plan.Deadline,plan.Operation,plan.Work);
                    _=EncodePatternScopeStream(context,memory=>acquired.Read(memory.Span),sink,PdfContentCompression.Flate,
                        plan.Limits.Stream,SignedStorage,plan.Limits.Stream,static _=>{});
                    encoded=sink.Take();
                    var flate=Name("FlateDecode");
                    var resultFilter=terminal is null?flate:new CopiedPdfValue(CopiedPdfKind.Array,items:[flate,terminal]);
                    var resultParameters=terminal is null?null:terminalParameters is null?null:new CopiedPdfValue(CopiedPdfKind.Array,items:[new(CopiedPdfKind.Null),terminalParameters]);
                    plan.Reserve(512);var candidate=Header(body,encoded.Length,resultFilter,resultParameters);
                    long before=BodyBytes(body,original.Length),after=BodyBytes(candidate,encoded.Length);
                    if(after>=before){plan.Notice(PdfOptimizationReason.RecompressionNotSmaller);continue;}
                    // Committed stream/value identities remain intact. Emitters,
                    // exact comparisons and counts consume only this owned plan.
                    plan.Reserve(384);plan.Values[body]=candidate;plan.Values[obj.FormOutputValue??obj.Value]=candidate;
                    plan.Reserve(128);plan.RecompressedObjects.Add(obj);
                    plan.Streams.Add(obj,encoded);encoded=null;plan.Recompressed++;
                    plan.FinalStreams[obj.SaveObject]=sink.Count;
                }
                catch(PdfException error)when(error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-023")
                {plan.Notice(PdfOptimizationReason.UnsupportedFilterPreserved);}
                catch(Exception error){primary=error;throw;}
                finally
                {
                    if(encoded is not null){Array.Clear(encoded);plan.Release(checked(64L+encoded.Length));}
                    view.Value=null!;view.Stream=null;
                    try{decoder?.Dispose();}
                    catch(Exception)when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
                }
                CopiedPdfValue? Slot(int index)
                {
                    if(parameters is null)return null;
                    if(filter!.Kind==CopiedPdfKind.Array)
                    {if(parameters.Kind!=CopiedPdfKind.Array||parameters.Items.Length!=count)throw Profile();return parameters.Items[index];}
                    return parameters;
                }
            }
        }
        finally{Array.Clear(frames);plan.Release(4096);}

        void SignedStorage(long delta){if(delta>=0)plan.Reserve(delta);else plan.Release(-delta);}
        void Decoded(long amount)
        {
            plan.Decoded(amount);RequireCapacity(options.MaxLifetimeContentBytes-lifetimeContentBytes,amount,"MaxLifetimeContentBytes",plan.Operation);
            lifetimeContentBytes=checked(lifetimeContentBytes+amount);
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth=0;while(value.Kind==CopiedPdfKind.Reference)
            {plan.Edge();if(++depth>plan.Limits.Depth)throw plan.Limit("MaxOptimizationDepth");value=value.Target is { } target?OptimizationValue(target.FormOutputValue??target.Value):throw Profile();}return value;
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name)
        {
            dictionary=Resolve(dictionary);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            foreach(var entry in dictionary.Entries){plan.Edge();if(CopiedKey(entry.Name,name,plan.Work))return entry.Value;}return null;
        }
        bool Lossless(byte[] name)=>CopiedKey(name,"ASCIIHexDecode",plan.Work)||CopiedKey(name,"ASCII85Decode",plan.Work)
            ||CopiedKey(name,"RunLengthDecode",plan.Work)||CopiedKey(name,"LZWDecode",plan.Work)||CopiedKey(name,"FlateDecode",plan.Work);
        bool Terminal(byte[] name)=>CopiedKey(name,"DCTDecode",plan.Work)||CopiedKey(name,"JPXDecode",plan.Work)
            ||CopiedKey(name,"CCITTFaxDecode",plan.Work)||CopiedKey(name,"JBIG2Decode",plan.Work);
        CopiedPdfValue Name(string name)
        {plan.Reserve(128+name.Length);plan.Work(name.Length);var bytes=new byte[name.Length];for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)name[i];return new(CopiedPdfKind.Name,bytes:bytes);}
        CopiedPdfValue Header(CopiedPdfValue original,long length,CopiedPdfValue? filter,CopiedPdfValue? parameters,bool lengthOnly=false)
        {
            original=Resolve(original);if(original.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            plan.Reserve(checked(1024+32L*(original.Entries.Length+3)));var entries=new List<CopiedPdfEntry>(original.Entries.Length+3);
            foreach(var entry in original.Entries)
            {
                plan.Edge();if(CopiedKey(entry.Name,"Length",plan.Work)||(!lengthOnly&&(CopiedKey(entry.Name,"Filter",plan.Work)||CopiedKey(entry.Name,"DecodeParms",plan.Work))))continue;
                entries.Add(entry);
            }
            entries.Add(new("Length"u8.ToArray(),new(CopiedPdfKind.Number,integer:length,real:length)));
            if(filter is not null)entries.Add(new("Filter"u8.ToArray(),filter));
            if(parameters is not null)entries.Add(new("DecodeParms"u8.ToArray(),parameters));
            plan.Work(entries.Count);return new(CopiedPdfKind.Dictionary,entries:entries.ToArray());
        }
        long BodyBytes(CopiedPdfValue value,int length)
        {
            bool previous=plan.Capturing,previousPlaintext=saveEncryptionPlaintext,previousCounting=saveEncryptionCounting;
            try
            {
                long payload=length;
                if(saveEncryption is not null)
                {
                    if(saveEncryptionStreamDepth!=0)throw new InvalidOperationException("Physical stream size planning cannot nest in a protected payload.");
                    // Only this physical-size witness sees deterministic output
                    // extents. Decoding, candidate bytes and exact equality stay
                    // plaintext; typed string counting generates no IV or AES.
                    plan.Capturing=false;saveEncryptionPlaintext=false;saveEncryptionCounting=true;
                    plan.Work(8);payload=EncryptedStreamLength(length);
                    value=Header(value,payload,null,null,lengthOnly:true);
                }
                else plan.Capturing=true;
                long bytes=checked(8L+payload+10);
                EmitCopiedValue(value,0,text=>{plan.Work(text.Length);bytes=checked(bytes+text.Length);},plan.Work,frames);
                return bytes;
            }
            finally{plan.Capturing=previous;saveEncryptionPlaintext=previousPlaintext;saveEncryptionCounting=previousCounting;}
        }
        PdfException Profile()
        {var error=new PdfException("UnsupportedFeature",plan.Operation,featureId:"PDF-060");error.Data["PdfLibrary.OptimizationReason"]="I52-stream-filter-profile";return error;}
    }
}

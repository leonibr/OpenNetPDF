namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private OptimizationSettings? saveOptimization;
    private OptimizationPlan? optimizationPlan;
    private LossyImageSettings? saveLossyImages;
    private bool saveLosslessRequested;
    private PdfLossyImageOptimizationReport? saveLossyReport;

    private sealed class OptimizationPlan:IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        internal readonly OptimizationSettings Limits;
        private Action<long> parentWork;
        internal readonly string Operation;
        internal readonly CancellationToken Token;
        internal readonly long Started;
        internal readonly TimeSpan Deadline;
        private long storage,work,compared,edges,objects,decoded,encoded;
        internal int[] Aliases=[],FreeNext=[];
        internal readonly Dictionary<CopiedPdfObject,CopiedPdfObject> CopiedAliases;
        internal readonly HashSet<FontUse> FontAliases;
        internal readonly HashSet<ImageUse> ImageAliases;
        internal readonly Dictionary<PdfOptimizationReason,long> Notices;
        internal long Removed,RemovedBindings,Unreachable,NumberedUnreachable;
        internal readonly Dictionary<CopiedPdfValue,CopiedPdfValue> Values;
        internal readonly Dictionary<CopiedPdfObject,byte[]> Streams;
        internal readonly Dictionary<int,long> BaselineStreams,FinalStreams;
        internal readonly Dictionary<PdfImage,LossyImageReplacement> LossyImages;
        internal readonly List<PdfLossyImageOptimizationEntry> LossyEntries;
        internal readonly HashSet<CopiedPdfObject> RecompressedObjects;
        internal readonly HashSet<PdfImage> IdentityImages;
        internal readonly HashSet<CopiedPdfObject> LossyCopiedImages;
        internal readonly Dictionary<CopiedPdfObject,int> CopiedLossyEntries;
        internal long LossyChanged;
        internal long Recompressed;
        internal bool Capturing;
        internal OptimizationPlan(PdfDocumentBuilder owner,OptimizationSettings limits,int objectSlots,Action<long> charge,string operation,
            CancellationToken token=default,long started=0,TimeSpan deadline=default)
        {
            this.owner=owner;Limits=limits;parentWork=charge;Operation=operation;Token=token;Started=started;Deadline=deadline;
            long bytes=4096;Reserve(bytes);
            try
            {
                Work(64);Values=new(ReferenceEqualityComparer.Instance);Streams=new(ReferenceEqualityComparer.Instance);BaselineStreams=new();FinalStreams=new();
                CopiedAliases=new(ReferenceEqualityComparer.Instance);FontAliases=new(ReferenceEqualityComparer.Instance);
                ImageAliases=new(ReferenceEqualityComparer.Instance);Notices=new();
                LossyImages=new(ReferenceEqualityComparer.Instance);LossyEntries=new();RecompressedObjects=new(ReferenceEqualityComparer.Instance);
                IdentityImages=new(ReferenceEqualityComparer.Instance);
                LossyCopiedImages=new(ReferenceEqualityComparer.Instance);
                CopiedLossyEntries=new(ReferenceEqualityComparer.Instance);
                if(objectSlots!=0)AllocateAliases(objectSlots);
            }
            catch{Dispose();throw;}
        }
        internal void AllocateAliases(int count)
        {
            if(Aliases.Length!=0)throw new InvalidOperationException("Optimization numbering was already frozen.");
            Reserve(checked(128+8L*count));Work(4L*count);Aliases=new int[count];FreeNext=new int[count];
        }
        internal void RebindParentCharge(Action<long> charge)=>parentWork=charge;
        internal PdfException Limit(string name)=>new("ResourceLimitExceeded",Operation,name,"PDF-080");
        internal void Reserve(long bytes)
        {
            Work(8); // Bounded ownership bookkeeping and eventual collection retirement.
            if(bytes<0||bytes>Limits.Storage-storage)throw Limit("MaxOptimizationAccountedStorageBytes");
            RequireCapacity(owner.options.MaxAccountedStorageBytes-owner.liveStorage,bytes,"MaxAccountedStorageBytes",Operation);
            owner.liveStorage+=bytes;storage+=bytes;
        }
        internal void Release(long bytes)
        {if(bytes<0||bytes>storage)throw new InvalidOperationException("Invalid optimization storage release.");storage-=bytes;owner.liveStorage-=bytes;}
        internal void Work(long amount)
        {
            if(amount<0)throw new InvalidOperationException("Invalid optimization work.");
            if(amount>Limits.Work-work)throw Limit("MaxOptimizationWork");work+=amount;
            while(amount!=0){long n=Math.Min(1024,amount);parentWork(n);amount-=n;}
        }
        internal void Object(long count=1)
        {Work(count);if(count>Limits.Objects-objects)throw Limit("MaxOptimizationObjects");objects+=count;}
        internal void Edge()
        {Work(1);if(edges==Limits.Edges)throw Limit("MaxOptimizationEdges");edges++;}
        internal void Decoded(long count)
        {Work(count);if(count<0||count>Limits.Decoded-decoded)throw Limit("MaxOptimizationDecodedBytes");decoded+=count;}
        internal void Encoded(long count)
        {Work(count);if(count<0||count>Limits.Encoded-encoded)throw Limit("MaxOptimizationEncodedBytes");encoded+=count;}
        internal bool Bytes(ReadOnlySpan<byte> a,ReadOnlySpan<byte> b)
        {
            Work(1);if(a.Length!=b.Length)return false;
            if(a.Length>Limits.Compared-compared)throw Limit("MaxOptimizationComparedBytes");compared+=a.Length;
            for(int at=0;at<a.Length;at+=1024)
            {int n=Math.Min(1024,a.Length-at);Work(n);if(!a.Slice(at,n).SequenceEqual(b.Slice(at,n)))return false;}
            return true;
        }
        internal void Notice(PdfOptimizationReason reason)
        {
            Work(1);
            if(Notices.TryGetValue(reason,out long count)){Notices[reason]=checked(count+1);return;}
            if((long)Notices.Count+LossyEntries.Count>=Limits.Diagnostics)throw Limit("MaxOptimizationDiagnostics");
            Reserve(256);Notices.Add(reason,1);
        }
        internal int Canonical(int number)
        {
            while(number>0&&number<Aliases.Length&&Aliases[number]>0)
            {Work(1);number=Aliases[number];}
            if(number>0&&number<Aliases.Length&&Aliases[number]<0)throw new InvalidOperationException("A projected output references a removed physical object.");
            return number;
        }
        internal void Alias(int source,int target,int count)
        {
            Work(count);if(source<=0||target<=0||source>Aliases.Length-count||target>Aliases.Length-count)
                throw new InvalidOperationException("Optimization alias crosses its save plan.");
            for(int i=0;i<count;i++)
            {
                if(Aliases[source+i]!=0)throw new InvalidOperationException("An optimization alias was assigned twice.");
                Aliases[source+i]=Canonical(target+i);Removed++;
            }
        }
        internal PdfOptimizationReport Freeze()
        {
            // One freeze walk plus at most four final alias/xref lookups per
            // allocated physical slot across the count/emit wrappers. No new
            // optimization allowance is consumed during external writes.
            Work(checked(5L*Aliases.Length));int next=0;
            for(int i=Aliases.Length-1;i>0;i--)if(Aliases[i]!=0){if(Aliases[i]>0)Aliases[i]=Canonical(Aliases[i]);FreeNext[i]=next;next=i;}
            FreeNext[0]=next;
            Reserve(512+64L+128L*Notices.Count);Work(Notices.Count);
            var entries=new PdfOptimizationReportEntry[Notices.Count];int at=0;
            // Stable enum order, independent of hash-table iteration.
            foreach(var reason in Enum.GetValues<PdfOptimizationReason>())
            {Work(1);if(Notices.TryGetValue(reason,out long count))entries[at++]=new(reason,count);}
            long baseline=0,output=0;
            foreach(var stream in BaselineStreams){Work(1);baseline=checked(baseline+owner.OptimizationOutputStreamLength(stream.Key,stream.Value,baseline:true));}
            foreach(var stream in FinalStreams){Work(1);if(Aliases[stream.Key]==0)output=checked(output+owner.OptimizationOutputStreamLength(stream.Key,stream.Value));}
            long rewritten=0;foreach(var obj in RecompressedObjects){Work(1);if(obj.SaveReachable&&!CopiedAliases.ContainsKey(obj))rewritten++;}
            return new(checked(Aliases.Length-1L+Unreachable-NumberedUnreachable),Removed,entries,Limits.Deduplicate,Limits.RemoveUnused,RemovedBindings,Unreachable,
                Limits.Recompress,rewritten,baseline,output);
        }
        public void Dispose()
        {
            CopiedAliases?.Clear();FontAliases?.Clear();ImageAliases?.Clear();Notices?.Clear();Values?.Clear();
            if(Streams is not null){foreach(var bytes in Streams.Values)Array.Clear(bytes);Streams.Clear();}
            BaselineStreams?.Clear();FinalStreams?.Clear();
            if(LossyImages is not null){foreach(var replacement in LossyImages.Values)Array.Clear(replacement.Bytes);LossyImages.Clear();}
            LossyEntries?.Clear();RecompressedObjects?.Clear();IdentityImages?.Clear();LossyCopiedImages?.Clear();CopiedLossyEntries?.Clear();
            if(Aliases is not null)Array.Clear(Aliases);if(FreeNext is not null)Array.Clear(FreeNext);
            owner.liveStorage-=storage;storage=0;
        }
    }
    private CopiedPdfValue OptimizationValue(CopiedPdfValue value)=>optimizationPlan is { } plan&&plan.Values.TryGetValue(value,out var overlay)?overlay:value;
    private bool OptimizationPlaintextComparison=>optimizationPlan is {Capturing:true};
    private byte[]? OptimizationStream(CopiedPdfObject value)=>optimizationPlan is { } plan&&plan.Streams.TryGetValue(value,out var bytes)?bytes:value.FormSaveStream??value.Stream;
    private bool OptimizationFontAlias(SavedFont font)=>optimizationPlan is {Capturing:false} plan&&plan.FontAliases.Contains(font.Use);
    private bool OptimizationImageAlias(SavedImage image)=>optimizationPlan is {Capturing:false} plan&&plan.ImageAliases.Contains(image.Use);
    private bool OptimizationCopiedAlias(CopiedPdfObject obj)=>optimizationPlan?.CopiedAliases.ContainsKey(obj)==true;
    private void ReleaseOptimization()
    {optimizationPlan?.Dispose();optimizationPlan=null;saveOptimization=null;saveLossyImages=null;saveLossyReport=null;saveLosslessRequested=false;}
    private int FormatOptimizationOffset(Span<char> output,int number,long offset)
    {
        if(number==0)
        {
            int n=AppendNumber(output,0,optimizationPlan?.FreeNext[0]??0,"D10");
            return Append(output,n," 65535 f \n");
        }
        if(optimizationPlan is { } plan&&plan.Aliases[number]!=0)
        {
            int n=AppendNumber(output,0,plan.FreeNext[number],"D10");
            return Append(output,n," 00000 f \n");
        }
        int length=AppendNumber(output,0,offset,"D10");return Append(output,length," 00000 n \n");
    }
}

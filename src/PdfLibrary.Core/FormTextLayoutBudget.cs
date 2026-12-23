namespace PdfLibrary;

// One instance belongs to the entire unpublished form operation, including every
// widget, N/R/D state, fallback attempt, line candidate and font-size trial.
internal sealed class FormTextLayoutBudget : IDisposable
{
    private readonly ParagraphShapingSettings limits;
    private readonly Action<long> ownerWork,ownerReserve,ownerRelease;
    private readonly Action checkpoint;
    private readonly Func<string,Exception> limit;
    private long work,storage;
    private int fontTrials,glyphs,runs,lines;
    private bool disposed;
    private FormTextLayoutBudget(ParagraphShapingSettings limits,Action<long> work,Action<long> reserve,
        Action<long> release,Action checkpoint,Func<string,Exception> limit)
    {this.limits=limits;ownerWork=work;ownerReserve=reserve;ownerRelease=release;this.checkpoint=checkpoint;this.limit=limit;storage=512;}
    internal static FormTextLayoutBudget Create(ParagraphShapingSettings limits,Action<long> work,
        Action<long> reserve,Action<long> release,Action checkpoint,Func<string,Exception> limit)
    {
        ArgumentNullException.ThrowIfNull(limits);ArgumentNullException.ThrowIfNull(work);ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release);ArgumentNullException.ThrowIfNull(checkpoint);ArgumentNullException.ThrowIfNull(limit);
        checkpoint();if(limits.MaxStorage<512)throw limit("MaxAccountedStorageBytes");reserve(512);
        try{return new(limits,work,reserve,release,checkpoint,limit);}
        catch{release(512);throw;}
    }
    internal void Check(){ObjectDisposedException.ThrowIf(disposed,this);checkpoint();}
    internal void Work(long amount)
    {
        Check();if(amount<0)throw new ArgumentOutOfRangeException(nameof(amount));
        while(amount!=0)
        {long step=Math.Min(1024,amount);if(step>limits.MaxWork-work)throw limit("MaxWork");ownerWork(step);work+=step;amount-=step;checkpoint();}
    }
    internal void Reserve(long amount)
    {Check();if(amount<0)throw new ArgumentOutOfRangeException(nameof(amount));if(amount>limits.MaxStorage-storage)throw limit("MaxAccountedStorageBytes");ownerReserve(amount);storage+=amount;}
    internal void Release(long amount)
    {if(amount<0||amount>storage-512)throw new InvalidOperationException("Layout storage accounting mismatch.");ownerRelease(amount);storage-=amount;}
    internal void FontTrial()
    {Work(1);if(fontTrials>=limits.MaxFontTrials)throw limit("MaxFontTrials");fontTrials++;}
    internal void Observe(ParagraphShapingResult shaped)
    {
        Observe(shaped.Glyphs.Length,shaped.Runs.Length,shaped.Lines.Length);
    }
    internal void Observe(int g,int r,int l)
    {
        Work(3);if(g<0||r<0||l<0)throw new ArgumentOutOfRangeException(nameof(g));
        if(g>limits.MaxOutputGlyphs-glyphs)throw limit("MaxOutputGlyphs");
        if(r>limits.MaxRuns-runs)throw limit("MaxRuns");if(l>limits.MaxLines-lines)throw limit("MaxLines");
        glyphs+=g;runs+=r;lines+=l;
    }
    internal Exception Limit(string name)=>limit(name);
    public void Dispose()
    {
        if(disposed)return;
        if(storage!=512)throw new InvalidOperationException("Dispose all layout plans before their operation budget.");
        disposed=true;ownerRelease(512);storage=0;
    }
}

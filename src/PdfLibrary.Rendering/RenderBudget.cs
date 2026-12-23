using System.Diagnostics;

namespace PdfLibrary;

internal sealed class RenderBudget(PdfRenderLimits limits,string operation,CancellationToken token):IPdfRenderBudget
{
    private readonly long started=Stopwatch.GetTimestamp();
    private long work,storage,decoded,commands,segments,glyphs,points,fonts,invocations,functions;
    internal PdfRenderLimits Limits { get; }=limits;
    internal string Operation { get; }=operation;
    internal long WorkUsed=>work;
    public int MaxResourceDepth=>Limits.MaxResourceDepth;
    public int MaxGroupDepth=>Limits.MaxGroupDepth;
    public long RemainingFontProgramBytes=>Limits.MaxFontProgramBytes-fonts;
    public void Check()
    {token.ThrowIfCancellationRequested();if(Stopwatch.GetElapsedTime(started)>=Limits.Deadline)throw Limit("Deadline");}
    public void Work(long amount)
    {
        if(amount<0)throw new InvalidOperationException("Invalid render work charge.");
        while(amount!=0){Check();long step=Math.Min(amount,1024);Admit(ref work,step,Limits.MaxWork,"MaxWork");amount-=step;}
    }
    public void Reserve(long bytes){Check();Admit(ref storage,bytes,Limits.MaxAccountedStorageBytes,"MaxAccountedStorageBytes");}
    public void Release(long bytes){if(bytes<0||bytes>storage)throw new InvalidOperationException("Invalid render storage release.");storage-=bytes;}
    internal void ParserStorage(long delta){if(delta>=0)Reserve(delta);else Release(-delta);}
    public void Decoded(long bytes){Check();Admit(ref decoded,bytes,Limits.MaxDecodedBytes,"MaxDecodedBytes");}
    public void PathSegments(long count){Check();Admit(ref segments,count,Limits.MaxPathSegments,"MaxPathSegments");}
    public void Glyphs(long count){Check();Admit(ref glyphs,count,Limits.MaxGlyphs,"MaxGlyphs");}
    public void GlyphPoints(long count){Check();Admit(ref points,count,Limits.MaxGlyphPoints,"MaxGlyphPoints");}
    public void FontProgram(long bytes){Check();Admit(ref fonts,bytes,Limits.MaxFontProgramBytes,"MaxFontProgramBytes");}
    public void FunctionEvaluation(){Check();Admit(ref functions,1,Limits.MaxFunctionEvaluations,"MaxFunctionEvaluations");}
    public void Command(){Check();Admit(ref commands,1,Limits.MaxCommands,"MaxCommands");}
    public void ResourceInvocation(int depth){Check();if(depth<0||depth>Limits.MaxResourceDepth)throw Limit("MaxResourceDepth");Admit(ref invocations,1,Limits.MaxResourceInvocations,"MaxResourceInvocations");}
    public PdfException Limit(string name)=>new("ResourceLimitExceeded",Operation,limitName:name,featureId:"PDF-080");
    public PdfException Unsupported(string reason,PdfRenderSource source=default)
    {
        var error=new PdfException("UnsupportedFeature",Operation,featureId:"PDF-040",sourceOffset:source.Offset);
        error.Data["PdfLibrary.RenderReason"]=reason;
        if(source.ObjectNumber is { } number)error.Data["PdfLibrary.SourceObject"]=number;
        if(source.Generation is { } generation)error.Data["PdfLibrary.SourceGeneration"]=generation;
        return error;
    }
    private void Admit(ref long current,long count,long maximum,string name)
    {if(count<0)throw new InvalidOperationException("Invalid render charge.");if(count>maximum-current)throw Limit(name);current+=count;}
}

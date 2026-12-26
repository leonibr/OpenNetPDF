using System.Diagnostics;

namespace OpenNetPdf;

internal sealed class SvgImportBudget
{
    internal const long CommandBytes=192; // Conservative typed-command storage, including text/image/resource references.
    internal readonly PdfSvgImportOptions Options;
    internal readonly CancellationToken Token;
    internal readonly string Operation;
    private readonly long started=Stopwatch.GetTimestamp();
    private long work,storage,commandCount,segments;
    private long textUnits,glyphs,nodes;
    private long cssBytes,cssRules;
    internal void CssBytes(long n){if(n<0||n>Options.MaxCssBytes-cssBytes)throw Limit("MaxCssBytes");cssBytes+=n;}
    internal void CssRule(){if(cssRules>=Options.MaxCssRules)throw Limit("MaxCssRules");cssRules++;}
    internal void Node(){if(nodes>=Options.MaxNodes)throw Limit("MaxNodes");nodes++;}
    internal void Text(int n){Work(n);if(n>Options.MaxTextCodeUnits-textUnits)throw Limit("MaxTextCodeUnits");textUnits+=n;}
    internal void Glyphs(int n){Work(n);if(n>Options.MaxGlyphs-glyphs)throw Limit("MaxGlyphs");glyphs+=n;}
    internal double MaximumCoordinateRounding {get;private set;}
    internal int ExpandedInstances {get;private set;}
    internal int NonPaintingMetadata {get;set;}
    internal void Expand(){Work(1);if(ExpandedInstances>=Options.MaxExpandedInstances)throw Limit("MaxExpandedInstances");ExpandedInstances++;}
    internal bool Rounded => MaximumCoordinateRounding>0;
    internal SvgImportBudget(PdfSvgImportOptions options,CancellationToken token,string operation)
    {Options=options;Token=token;Operation=operation;Check();}
    internal void Check()
    {Token.ThrowIfCancellationRequested();if(Stopwatch.GetElapsedTime(started)>Options.Deadline)throw new PdfException("ResourceLimitExceeded",Operation,"Deadline","PDF-080");}
    internal void Work(long amount)
    {
        if(amount<0||amount>Options.MaxWork-work)throw Limit("MaxWork");
        while(amount>0){Check();long n=Math.Min(1024,amount);work+=n;amount-=n;}
    }
    internal void Reserve(long bytes)
    {Check();if(bytes<0||bytes>Options.MaxAccountedStorageBytes-storage)throw Limit("MaxAccountedStorageBytes");storage+=bytes;}
    internal void Release(long bytes){if(bytes<0||bytes>storage)throw new InvalidOperationException();storage-=bytes;}
    internal decimal Number(double value)
    {
        Work(8);if(!double.IsFinite(value)||value< -1000000||value>1000000)throw Unsupported("SvgCoordinateRange");
        decimal original=(decimal)value;decimal result=decimal.Round(original,6,MidpointRounding.AwayFromZero);
        MaximumCoordinateRounding=Math.Max(MaximumCoordinateRounding,Math.Abs((double)result-value));return result;
    }
    internal void Add(List<SvgNativeCommand> commands,SvgNativeCommand command)
    {
        Work(1);if(commandCount>=Options.MaxCommands)throw Limit("MaxCommands");
        if(command.Verb is SvgNativeVerb.Move or SvgNativeVerb.Line or SvgNativeVerb.Cubic or SvgNativeVerb.Close)
        {if(segments>=Options.MaxPathSegments)throw Limit("MaxPathSegments");segments++;}
        if(commands.Count==commands.Capacity)
        {
            int capacity=(int)Math.Min(Options.MaxCommands,Math.Max(4L,2L*commands.Capacity));
            long next=64L+CommandBytes*capacity,old=commands.Capacity==0?0:64L+CommandBytes*commands.Capacity;
            Reserve(next);Work(commands.Count);commands.Capacity=capacity;Release(old);
        }
        commands.Add(command);commandCount++;
    }
    internal PdfException Limit(string name)=>new("ResourceLimitExceeded",Operation,name,"PDF-080");
    internal PdfException Unsupported(string reason)=>Error("UnsupportedFeature",reason);
    internal PdfException Malformed(string reason)=>Error("MalformedInput",reason);
    private PdfException Error(string code,string reason)
    {var error=new PdfException(code,Operation,featureId:"PDF-070");error.Data["PdfLibrary.SvgReason"]=reason;return error;}
}

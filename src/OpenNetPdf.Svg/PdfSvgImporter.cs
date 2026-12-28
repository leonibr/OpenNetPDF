namespace OpenNetPdf;

public static class PdfSvgImporter
{
    public static PdfSvgDrawing Import(PdfDocumentBuilder builder,Stream source,PdfSvgImportOptions? options=null,CancellationToken cancellationToken=default)
        =>ImportCore(builder,source,options,cancellationToken,false).GetAwaiter().GetResult();
    public static Task<PdfSvgDrawing> ImportAsync(PdfDocumentBuilder builder,Stream source,PdfSvgImportOptions? options=null,CancellationToken cancellationToken=default)
        =>ImportCore(builder,source,options,cancellationToken,true).AsTask();

    private static async ValueTask<PdfSvgDrawing> ImportCore(PdfDocumentBuilder builder,Stream source,PdfSvgImportOptions? options,CancellationToken token,bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(builder);ArgumentNullException.ThrowIfNull(source);
        options??=new();options.Validate();
        var budget=new SvgImportBudget(options,token,asynchronous?"ImportSvgAsync":"ImportSvg");
        builder.SvgCheckAlive();if(!source.CanRead)throw new ArgumentException("Source must be readable.",nameof(source));
        // The reader's worst-case buffered token/character/name copies coexist
        // with the input. Reserve the envelope before source acquisition/reader construction.
        long envelope=checked(65536L+16L*options.MaxInputBytes+8L*options.MaxXmlCharacters);
        budget.Reserve(envelope);budget.Reserve(64L+options.MaxInputBytes);budget.Work(options.MaxInputBytes);
        byte[] bytes=new byte[options.MaxInputBytes];int length=0;Exception? primary=null;bool acquired=true;
        SvgParsedDrawing? parsed=null;PdfSvgDrawing? result=null;
        PdfSvgFontBinding[] bindings=[];int bindingCount=options.FontBindings.Length;
        try
        {
        try
        {
            // Snapshot explicit bindings before resource callbacks can run.
            budget.Reserve(64L+32L*bindingCount);budget.Work(2L*bindingCount);
            bindings=options.FontBindings.ToArray();
            foreach(var binding in bindings)
            {budget.Work(1);if(binding is null||binding.Family is null||binding.Font is null||binding.Weight is <100 or >900)throw new ArgumentException("Invalid font binding.",nameof(options));builder.SvgValidateTextBinding(binding.Font);}
            while(length<bytes.Length)
            {
                budget.Check();int size=Math.Min(1024,bytes.Length-length);budget.Work(size);
                int n=asynchronous?await source.ReadAsync(bytes.AsMemory(length,size),token).ConfigureAwait(false):source.Read(bytes,length,size);
                budget.Check();if(n<0||n>size)throw new IOException("Invalid SVG source read count.");if(n==0)break;length+=n;
            }
            if(length==bytes.Length)
            {
                budget.Work(1);budget.Reserve(65);byte[] probe=new byte[1];
                int n=asynchronous?await source.ReadAsync(probe.AsMemory(),token).ConfigureAwait(false):source.Read(probe,0,1);
                budget.Check();if(n<0||n>1)throw new IOException("Invalid SVG source read count.");if(n!=0)throw budget.Limit("MaxInputBytes");
            }
            parsed=await SvgXmlImport.Parse(bytes,length,budget,builder,bindings,asynchronous,envelope).ConfigureAwait(false);
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            if(acquired&&!options.LeaveOpen)
            {
                try{if(asynchronous)await source.DisposeAsync().ConfigureAwait(false);else source.Dispose();}
                catch(Exception)when(primary is not null){try{primary.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){}}
            }
        }
        budget.Release(64L+bytes.Length);bytes=[];Array.Clear(bindings);bindings=[];budget.Release(64L+32L*bindingCount);source=null!;
        budget.Check();
        // All source/cleanup failures precede any builder mutation.
        budget.Reserve(512);PdfPageBox? bounds=null;
        if(!parsed.Bounds.Empty)
        {
            var box=parsed.Bounds;
            double Outward(double value,bool lower)
            {
                budget.Work(8);if(!double.IsFinite(value)||value< -1000000||value>1000000)throw budget.Unsupported("SvgBoundsRange");
                return(double)((lower?decimal.Floor((decimal)value*1000000):decimal.Ceiling((decimal)value*1000000))/1000000);
            }
            bounds=new(Outward(box.Left,true),Outward(box.Bottom,true),Outward(box.Right,false),Outward(box.Top,false));
        }
        // Construct immutable report/result after all native resource facts exist,
        // before the single Core publication. Cleanup already completed above.
        budget.Work(parsed.Commands.Count); // Fund reference cleanup before publication; it cannot cancel afterward.
        builder.ImportSvgNativeResult(parsed.Commands,parsed.Width,parsed.Height,budget.Work,budget.Reserve,budget.Check,token,
            (group,coefficientError,transferError)=>
            {
                budget.Reserve(2048);
                var report=new PdfSvgImportReport(parsed.Elements,parsed.Commands.Count,budget.MaximumCoordinateRounding,
                    parsed.ExpandedInstances,parsed.Width==0||parsed.Height==0,bounds,coefficientError,transferError,parsed.Resources,parsed.ResourceBytes,parsed.ImagePixels,parsed.ImageDecodedBytes,bindingCount,budget.NonPaintingMetadata);
                result=new PdfSvgDrawing(builder,group,parsed.Width,parsed.Height,report);
            },bounds);
        return result!;
        }
        finally
        {
            // Neither a completed async operation nor a failure keeps source
            // snapshots, resolver authority or private image/command graphs alive.
            bytes=[];Array.Clear(bindings);bindings=[];parsed?.Commands.Clear();parsed=null;result=null;source=null!;options=null;budget=null!;
        }
    }
}

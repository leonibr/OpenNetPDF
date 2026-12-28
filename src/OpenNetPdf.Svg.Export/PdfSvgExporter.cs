using System.Runtime.ExceptionServices;

namespace OpenNetPdf;

public static class PdfSvgExporter
{
    /// <summary>Writes a bounded, self-contained visual SVG from original PDF paint operations.</summary>
    /// <remarks>The complete plan and source cleanup precede output. A destination
    /// write/cancellation/cleanup failure may leave a prefix. Visible unsupported
    /// content fails explicitly. Export requires effective extraction permission.</remarks>
    public static PdfSvgExportReport Export(PdfDocument document,int pageIndex,Stream destination,
        PdfSvgExportOptions? options=null,CancellationToken cancellationToken=default)
        =>ExportCore(document,pageIndex,destination,options,false,cancellationToken).GetAwaiter().GetResult();

    /// <summary>Awaits actual source reads, destination writes and matching disposal.</summary>
    public static Task<PdfSvgExportReport> ExportAsync(PdfDocument document,int pageIndex,Stream destination,
        PdfSvgExportOptions? options=null,CancellationToken cancellationToken=default)
        =>ExportCore(document,pageIndex,destination,options,true,cancellationToken).AsTask();

    private static async ValueTask<PdfSvgExportReport> ExportCore(PdfDocument document,int pageIndex,Stream destination,
        PdfSvgExportOptions? options,bool asynchronous,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(document);ArgumentNullException.ThrowIfNull(destination);token.ThrowIfCancellationRequested();
        string operation=asynchronous?"ExportSvgAsync":"ExportSvg";
        var settings=SvgExportSettings.Snapshot(options,operation);options=null;
        var budget=new SvgExportBudget(settings.Limits,token,operation);budget.Reserve(4096);
        SvgExportPlan? plan=null;SvgExportSink? sink=null;SvgRasterizedPage? raster=null;PdfSvgExportReport? report=null;bool acquired=false;
        SvgExportFontBindings? bindings=null;
        Exception? primary=null;
        try
        {
            bindings=SvgExportFontBindings.Snapshot(settings.Bindings,budget);settings=settings with{Bindings=[]};
            budget.Reserve(128);plan=new(budget);
            IPdfPageExecutionSink execution;
            if(settings.Mode==PdfSvgExportMode.RasterizedPage){raster=new(settings,budget,plan,pageIndex);execution=raster.Sink;}
            else{sink=new(settings,budget,plan,pageIndex);execution=sink;}
            await document.ExecuteSvgExport(pageIndex,execution,budget,bindings.Values,settings.Limits.Deadline,asynchronous,token,
                () =>
                {
                    if(!destination.CanWrite)throw new ArgumentException("Destination must be writable.",nameof(destination));
                    acquired=true;
                },
                async () =>
                {
                    if(raster is not null)
                    {
                        report=raster.Stage();raster.Dispose();raster=null;
                    }
                    else report=sink!.Report();
                    budget.Check();
                    await plan.Write(destination,asynchronous).ConfigureAwait(false);budget.Check();
                },
                async error =>
                {
                    Exception? cleanup=null;
                    try{sink?.Dispose();}catch(Exception failure){cleanup=failure;}
                    finally{sink=null;}
                    try{raster?.Dispose();}catch(Exception failure){if(cleanup is null)cleanup=failure;else MarkCleanup(cleanup);}
                    finally{raster=null;}
                    try{plan?.Dispose();}catch(Exception failure){if(cleanup is null)cleanup=failure;else MarkCleanup(cleanup);}
                    finally{plan=null;}
                    try{bindings?.Dispose();}catch(Exception failure){if(cleanup is null)cleanup=failure;else MarkCleanup(cleanup);}
                    finally{bindings=null;}
                    if(acquired&&!settings.LeaveOpen)
                        try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}
                        catch(Exception failure){if(cleanup is null)cleanup=failure;else MarkCleanup(cleanup);}
                    if(cleanup is not null)
                    {if(error is not null)MarkCleanup(error);else ExceptionDispatchInfo.Capture(cleanup).Throw();}
                },optionalState:settings.OptionalContentState,
                includeAppearances:settings.Appearances==PdfSvgAppearanceMode.Include,
                appearanceExcluded:source=>
                {
                    if(raster is not null)raster.AppearanceExcluded(source);
                    else sink!.AppearanceExcluded(source);
                },additionalRotation:settings.Rotation).ConfigureAwait(false);
            return report??throw new InvalidOperationException("A completed SVG export requires a report.");
        }
        catch(PdfException error)when(error.Code=="UnsupportedFeature"&&error.FeatureId!="PDF-070"&&error.RecoveryFailureReason is null)
        {
            var failure=budget.Unsupported(error.Data["PdfLibrary.RenderReason"] as string??"SvgSourceProfile",new(Offset:error.SourceOffset));
            failure.Data["PdfLibrary.SourceFeatureId"]=error.FeatureId;
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))MarkCleanup(failure);
            primary=failure;throw failure;
        }
        catch(PdfException error)when(error.Operation!=operation)
        {
            var failure=new PdfException(error.Code,operation,error.LimitName,error.FeatureId,error.SourceOffset,error.RecoveryFailureReason);
            foreach(System.Collections.DictionaryEntry entry in error.Data)
                if(entry.Key is string key&&key.StartsWith("PdfLibrary.",StringComparison.Ordinal))failure.Data[key]=entry.Value;
            primary=failure;throw failure;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            // Also covers failure before the Core guard was acquired.
            try{sink?.Dispose();}catch when(primary is not null){MarkCleanup(primary);}
            finally
            {
                sink=null;
                try{raster?.Dispose();}catch when(primary is not null){MarkCleanup(primary);}
                finally
                {
                    raster=null;
                    try{plan?.Dispose();}catch when(primary is not null){MarkCleanup(primary);}
                    finally
                    {
                        plan=null;
                        try{bindings?.Dispose();}catch when(primary is not null){MarkCleanup(primary);}
                        finally{bindings=null;settings=settings with{Bindings=[]};}
                    }
                }
            }
        }
    }
    private static void MarkCleanup(Exception error)
    {try{error.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){}}
}

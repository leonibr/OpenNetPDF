namespace PdfLibrary;

public sealed partial class PdfDocument
{
    // One owner guard covers original-source interpretation and the detached
    // output plan's writes/disposal. Export operation names enforce Extract,
    // including the later explicit rasterized-page mode.
    internal ValueTask ExecuteSvgExport(int pageIndex,IPdfPageExecutionSink sink,IPdfRenderBudget exportBudget,PdfRenderFontProgramBinding[] bindings,
        TimeSpan deadline,bool asynchronous,CancellationToken token,Action validated,
        Func<ValueTask> completed,Func<Exception?,ValueTask> cleanup,
        PdfOptionalContentState? optionalState=null,bool includeAppearances=true,
        Action<PdfRenderSource>? appearanceExcluded=null,int additionalRotation=0)
        =>ExecuteRendering(pageIndex,sink,exportBudget,bindings,deadline,asynchronous,token,
            asynchronous?"ExportSvgAsync":"ExportSvg",validated,completed,cleanup,
            optionalState,includeAppearances,appearanceExcluded,additionalRotation);
}

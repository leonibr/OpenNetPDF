using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private CopiedPdfBatch? NativeFormBatch
    {
        get { for(var batch=copiedBatches;batch is not null;batch=batch.Next)if(batch.FormRoot is not null)return batch;return null; }
    }
    private bool HasNativeForm => NativeFormBatch is not null;
    private PdfForm? FormSnapshotForOperation()=>formLifecycle?.Snapshot??NativeFormBatch?.FormSnapshot;
    public PdfForm? GetForm(CancellationToken cancellationToken=default)
    {
        EnterOperation(nameof(GetForm), AuthorizationAccess.Extract);long work=0;var started=Stopwatch.GetTimestamp();
        try
        {
            ThrowIfDisposed();EditBoundary("GetForm",cancellationToken,started,ref work);
            return FormSnapshotForOperation();
        }
        finally{ExitOperation();}
    }
    private void EmitFormCatalog(TextFragment emit,Action<long> charge)
    {
        var batch=NativeFormBatch;if(batch?.FormRoot?.Target is not { } root)return;
        Span<char> buffer=stackalloc char[64];charge(64);int n=Append(buffer,0," /AcroForm ");
        n=FormatColorPatternReference(buffer,n,CopiedOutputNumber(root,0),ColorPatternEmissionOrigin(true));n=Append(buffer,n," 0 R");emit(buffer[..n]);
    }
    private async ValueTask WriteFormCatalogAsync(BlankAsyncWriter writer)
    {
        var batch=NativeFormBatch;if(batch?.FormRoot?.Target is not { } root)return;
        writer.ChargeGeometry(64);int n=Append(writer.Characters!,0," /AcroForm ");
        n=FormatColorPatternReference(writer.Characters!,n,CopiedOutputNumber(root,0),writer.BytesWritten);n=Append(writer.Characters!,n," 0 R");
        await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,n))).ConfigureAwait(false);
    }
    private bool HasFormWidgets(Page page)
    {if(formLifecycle is null)return false;foreach(var part in formLifecycle.Parts)foreach(var w in part.Widgets)if(ReferenceEquals(w.Page,page))return true;return false;}
    private void EmitFormWidgetReferences(Page page,TextFragment emit,Action<long> charge)
    {
        if(formLifecycle is null)return;Span<char> buffer=stackalloc char[64];
        foreach(var part in formLifecycle.Parts)foreach(var item in part.Widgets)
        {charge(1);if(!ReferenceEquals(item.Page,page))continue;int n=FormatColorPatternReference(buffer,0,CopiedOutputNumber(item.Native,0),ColorPatternEmissionOrigin(true));n=Append(buffer,n," 0 R");emit(buffer[..n]);emit(" ");}
    }
    private async ValueTask WriteFormWidgetReferencesAsync(Page page,BlankAsyncWriter writer)
    {
        if(formLifecycle is null)return;
        foreach(var part in formLifecycle.Parts)foreach(var item in part.Widgets)
        {
            writer.ChargeGeometry(1);if(!ReferenceEquals(item.Page,page))continue;int n=FormatColorPatternReference(writer.Characters!,0,CopiedOutputNumber(item.Native,0),writer.BytesWritten);n=Append(writer.Characters!,n," 0 R");
            await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,n))).ConfigureAwait(false);await WriteAsyncLiteral(writer," ").ConfigureAwait(false);
        }
    }
}

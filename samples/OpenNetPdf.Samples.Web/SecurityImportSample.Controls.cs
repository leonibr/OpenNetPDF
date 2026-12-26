using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();
        Imported? initial=null;Opened? opened=null;SourceObservation? source=null;
        bool pending=control.StartsWith("pending-",StringComparison.Ordinal);
        if(pending||control=="destination-no-modify-attachments")
            initial=await ImportOne(builder,"user",control=="pending-owner-save"?-1036:-12,
                control=="pending-owner-save",Transfer.Pages,asynchronous,token);
        var transfer=control.EndsWith("navigation",StringComparison.Ordinal)?Transfer.Navigation
            :control.EndsWith("attachments",StringComparison.Ordinal)?Transfer.Attachments:Transfer.Pages;
        if(!pending)
        {
            int permissions=control.StartsWith("no-extract",StringComparison.Ordinal)?-20
                :control.StartsWith("no-assembly",StringComparison.Ordinal)?-1036:-4;
            string profile=transfer==Transfer.Attachments?"mixed-eff-aes":transfer==Transfer.Navigation?"import-navigation":"user";
            // Source construction and Open must succeed outside the expected import refusal.
            opened=await Acquire(profile,permissions,false,asynchronous,token);
        }
        await using var sourceOwnership=opened;
        var before=builder.GetAuthorizationInfo(token);
        using var cancelled=new CancellationTokenSource();
        if(control=="pre-cancel-import")cancelled.Cancel();
        var attempt=control=="pre-cancel-import"?cancelled.Token:token;
        string operation=pending?control=="pending-edit"?"SetDocumentInfo":asynchronous?"SaveAsync":"Save"
            :transfer==Transfer.Attachments?asynchronous?"ImportAttachmentsAsync":"ImportAttachments"
            :transfer==Transfer.Navigation?asynchronous?"ImportPagesWithNavigationAsync":"ImportPagesWithNavigation"
            :asynchronous?"ImportPagesAsync":"ImportPages";
        string? permission=control.StartsWith("no-extract",StringComparison.Ordinal)?"Extract"
            :control.StartsWith("no-assembly",StringComparison.Ordinal)?"AssembleOrModify"
            :control is "destination-no-modify-attachments" or "pending-edit"?"Modify"
            :control=="pending-save"?"UnrestrictedClearOutput":null;
        byte[] outputBytes=new byte[8192];object? refusal=null;long written=0;Exception? primary=null;
        try
        {
            await using var output=new Output(outputBytes,asynchronous);
            try
            {
                if(control=="pending-edit")builder.SetDocumentInfo(new(){Title="Fixed denied metadata edit"},attempt);
                else if(pending)
                {
                    var options=new PdfSaveOptions{MaxOutputBytes=8192,LeaveOpen=true,Deadline=TimeSpan.FromSeconds(30)};
                    if(asynchronous)await builder.SaveAsync(output,options,attempt);else builder.Save(output,options,attempt);
                }
                else await Apply(builder,opened!.Document,transfer,asynchronous,attempt);
            }
            catch(PdfException error) when(error.Operation==operation&&error.FeatureId=="PDF-050"&&(
                permission is not null&&error.Code=="PermissionDenied"&&(error.Data["PdfLibrary.Permission"] as string)==permission
                ||control=="pending-owner-save"&&error.Code=="UnsupportedFeature"&&(error.Data["PdfLibrary.SecurityReason"] as string)=="CleartextOutputConsentRequired"))
            {
                refusal=new {error.Code,error.FeatureId,error.Operation,permission=error.Data["PdfLibrary.Permission"] as string,
                    reason=error.Data["PdfLibrary.SecurityReason"] as string};
            }
            catch(OperationCanceledException error) when(control=="pre-cancel-import"&&error.CancellationToken==attempt)
            {refusal=new{cancelled=true,operation};}
            written=output.Written;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            CryptographicOperations.ZeroMemory(outputBytes);
            if(opened is not null)
            {
                await opened.CloseOwned(primary);
                source=new(opened.Security,opened.Input.Closed,opened.Input.AsyncReads,opened.Input.AsyncDisposed);
            }
        }
        if(refusal is null)throw new InvalidOperationException("The import/retained-authorization control unexpectedly succeeded.");
        token.ThrowIfCancellationRequested();
        return new {status=Status,control,asynchronous,initial,source,refusal,before,
            after=builder.GetAuthorizationInfo(token),outputBytesWritten=written,
            qualification="The source and actual authentication precede the narrow expected operation. Stable aliases now demonstrate actual policy: pending-edit is Modify denial, pending-save is restricted UnrestrictedClearOutput denial, pending-owner-save is CleartextOutputConsentRequired. Builder facts remain observable after source closure; no clear PDF is emitted by these controls. No control has run during implementation."};
    }
}

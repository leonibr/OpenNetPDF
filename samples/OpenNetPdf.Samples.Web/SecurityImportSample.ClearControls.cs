namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityImportSample
{
    internal static readonly string[] ClearControls=["default-user","default-owner","repeat-consent","restricted-user",
        "mixed-user-owner","mixed-owner-user","print-only","hq-print-only","accessibility-only","after-removal",
        "output-cap","pre-cancel","cancel-prefix","destination-failure","denial-leave-open","denial-dispose-failure",
        "successful-dispose-failure","failure-dispose-failure","policy-value"];

    internal static async Task<object> ClearControl(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(ClearControls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120));token=deadline.Token;
        using var builder=CreateBuilder();
        if(control=="after-removal")builder.AddPage(new(200,160));
        var sources=new List<Imported>(2);
        bool mixed=control is "mixed-user-owner" or "mixed-owner-user";
        if(mixed)
        {
            bool ownerFirst=control=="mixed-owner-user";
            sources.Add(await ImportOne(builder,"user",ownerFirst?-1036:-12,ownerFirst,Transfer.Pages,asynchronous,token));
            sources.Add(await ImportOne(builder,"user",ownerFirst?-12:-1036,!ownerFirst,Transfer.Pages,asynchronous,token));
        }
        else
        {
            int permissions=control switch{"restricted-user" or "after-removal" or "denial-leave-open" or "denial-dispose-failure"=>-12,
                "print-only"=>-8,"hq-print-only"=>-2052,"accessibility-only"=>-516,"default-owner"=>-1036,_=>-4};
            sources.Add(await ImportOne(builder,"user",permissions,control=="default-owner",Transfer.Pages,asynchronous,token));
        }
        if(control=="after-removal")builder.RemovePage(1,token);
        PdfSaveReport? earlier=null;
        if(control=="repeat-consent")
        {
            using var first=await SaveClear(builder,asynchronous,token);
            earlier=first.Report;
        }
        var before=builder.GetAuthorizationInfo(token);
        using var cancelled=CancellationTokenSource.CreateLinkedTokenSource(token);
        if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control is "pre-cancel" or "cancel-prefix"?cancelled.Token:token;
        bool consent=control is not ("default-user" or "default-owner" or "repeat-consent");
        bool restricted=control is "restricted-user" or "mixed-user-owner" or "mixed-owner-user" or "print-only"
            or "hq-print-only" or "accessibility-only" or "after-removal" or "denial-leave-open" or "denial-dispose-failure";
        bool failedWrite=control is "destination-failure" or "failure-dispose-failure";
        var destination=new ClearDestination(asynchronous,failedWrite?32:null,
            control is "denial-dispose-failure" or "successful-dispose-failure" or "failure-dispose-failure",
            control=="cancel-prefix"?cancelled:null);
        object? diagnostic=null;object? destinationObservation=null;PdfSaveReport? returned=null;
        Exception? primary=null;
        string operation=asynchronous?"SaveAsync":"Save";
        try
        {
            // All successful source acquisition/import and optional earlier save precede this narrow catch.
            try
            {
                var options=control=="policy-value"?new PdfSaveOptions{CleartextOutput=(PdfCleartextOutputPolicy)99,
                    MaxOutputBytes=ClearOutputLimit,LeaveOpen=false,Deadline=TimeSpan.FromSeconds(30)}
                    :ClearSaveOptions(consent,control=="output-cap"?1:ClearOutputLimit,control=="denial-leave-open");
                returned=await SaveTo(builder,destination,options,asynchronous,attempt);
                if(control!="successful-dispose-failure")throw new InvalidOperationException("The fixed clear-output refusal did not occur.");
                if(returned.Security is null)throw new InvalidOperationException("An actual save omitted security facts.");
                diagnostic=new{kind="SaveReturnedWithCleanupObservation",returned.CleanupFailed};
            }
            catch(PdfException error) when(error.Operation==operation&&(
                restricted&&error.Code=="PermissionDenied"&&error.FeatureId=="PDF-050"
                    &&error.Data["PdfLibrary.Permission"] as string=="UnrestrictedClearOutput"
                ||!consent&&error.Code=="UnsupportedFeature"&&error.FeatureId=="PDF-050"
                    &&error.Data["PdfLibrary.SecurityReason"] as string=="CleartextOutputConsentRequired"
                ||control=="output-cap"&&error.Code=="ResourceLimitExceeded"&&error.LimitName=="MaxOutputBytes"))
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.LimitName,
                permission=error.Data["PdfLibrary.Permission"] as string,reason=error.Data["PdfLibrary.SecurityReason"] as string,
                cleanupFailed=error.Data["PdfLibrary.CleanupFailed"] is true};}
            catch(OperationCanceledException error) when((control is "pre-cancel" or "cancel-prefix")&&error.CancellationToken==attempt)
            {diagnostic=new{cancelled=true,operation,tokenPreserved=error.CancellationToken==attempt,
                cleanupFailed=error.Data["PdfLibrary.CleanupFailed"] is true};}
            catch(IOException error) when(failedWrite&&ReferenceEquals(error,destination.WriteFailure))
            {diagnostic=new{kind="FixedDestinationWriteFailure",operation,cleanupFailed=error.Data["PdfLibrary.CleanupFailed"] is true};}
            catch(ArgumentOutOfRangeException error) when(control=="policy-value"&&error.ParamName=="CleartextOutput")
            {diagnostic=new{kind="InvalidPolicy",error.ParamName};}
            destinationObservation=destination.Observe();
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try{await destination.DisposeAsync();}
            catch(Exception) when(primary is not null){primary.Data["PdfLibrary.CleanupFailed"]=true;}
            finally{destination.Release();}
        }
        if(diagnostic is null)throw new InvalidOperationException("The fixed clear-output control produced no observation.");
        token.ThrowIfCancellationRequested();
        return new{status=ClearStatus,control,asynchronous,sources,before,after=builder.GetAuthorizationInfo(token),
            earlier,returned,diagnostic,destination=destinationObservation,
            qualification="Restricted input refuses even with consent; Owner cannot raise another User's restrictions. Default and repeat-consent cases omit consent only on the attempted save. Destination facts are captured before sample cleanup: LeaveOpen=false closes on owned denials, LeaveOpen=true remains open, invalid policy fails before ownership. Prefix failures are actual partial writes/cancellation, not rollback. Successful destination-disposal failure follows the existing CleanupFailed report convention; primary failures keep bounded cleanup facts. These are unexecuted consumer routes, not passing checks. No clear payload or secrets are returned."};
    }
}

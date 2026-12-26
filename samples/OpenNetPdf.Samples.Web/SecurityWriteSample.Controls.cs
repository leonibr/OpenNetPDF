namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityWriteSample
{
    internal static readonly string[] Controls=["missing-user","empty-user-refused","mapped-empty","empty-owner","equal-raw",
        "equal-prepared","equal-truncated","prohibited","clear-policy-conflict","password-cap","rounds-cap","values-cap",
        "string-cap","stream-cap","encrypted-bytes-cap","random-cap","encryption-storage-cap","encryption-work-cap",
        "output-cap","wrong-password","missing-password","restricted-widen","restricted-known-owner",
        "destination-open","destination-close","destination-cleanup","primary-cleanup","pre-cancel","restricted-normalized-widen"];
    internal static async Task<object> Control(string control,bool asynchronous,CancellationToken token)
    {
        if(Array.IndexOf(Controls,control)<0)throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(300));token=deadline.Token;
        using var credentials=new Credentials(control);using var builder=Builder();
        var setup=await Populate(builder,control,asynchronous,token).ConfigureAwait(false);
        bool writeFailure=control is "destination-open" or "destination-close" or "primary-cleanup";
        bool prefix=control is not("wrong-password" or "missing-password");
        var destination=new Destination(asynchronous,writeFailure?64:null,control is "destination-cleanup" or "primary-cleanup",prefix:prefix);
        using var cancelled=new CancellationTokenSource();if(control=="pre-cancel")cancelled.Cancel();
        var attempt=control=="pre-cancel"?cancelled.Token:token;
        object? refusal=null;PdfSaveReport? successful=null;Exception? outerPrimary=null;
        string operation=asynchronous?"SaveAsync":"Save";
        string? limit=control switch{
            "password-cap"=>"MaxPasswordCodeUnits","rounds-cap"=>"MaxPasswordHashRounds","values-cap"=>"MaxEncryptedValues",
            "string-cap"=>"MaxEncryptedStringBytes","stream-cap"=>"MaxEncryptedStreamBytes","encrypted-bytes-cap"=>"MaxEncryptedBytes",
            "random-cap"=>"MaxRandomBytes","encryption-storage-cap"=>"MaxEncryptionAccountedStorageBytes",
            "encryption-work-cap"=>"MaxEncryptionWork","output-cap"=>"MaxOutputBytes",_=>null};
        bool credential=control is "missing-user" or "empty-user-refused" or "mapped-empty" or "empty-owner" or "equal-raw"
            or "equal-prepared" or "equal-truncated" or "prohibited" or "clear-policy-conflict";
        try
        {
            if(control is "wrong-password" or "missing-password")
            {
                // A valid production encrypted save is outside the narrow
                // authentication catch. No handcrafted crypto is the backend.
                await Save(builder,destination,Options(control,credentials),asynchronous,token).ConfigureAwait(false);
                var input=new Input(destination.Buffer,destination.Count,asynchronous,false);
                PdfDocument? document=null;Exception? primary=null;
                try
                {
                    try
                    {
                        ReadOnlyMemory<char>? password=control=="missing-password"?null:"incorrect-teaching-value".AsMemory();
                        document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(password),token).ConfigureAwait(false):PdfDocument.Open(input,OpenOptions(password),token);
                    }
                    catch(PdfException error)when(error.Operation==(asynchronous?"OpenAsync":"Open")&&error.FeatureId=="PDF-050"
                        &&error.Code==(control=="missing-password"?"PasswordRequired":"InvalidPassword"))
                    {refusal=new{error.Code,error.FeatureId,error.Operation};}
                }
                catch(Exception error){primary=error;throw;}
                finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
            }
            else
            {
                try{successful=await Save(builder,destination,Options(control,credentials,control),asynchronous,attempt).ConfigureAwait(false);}
                catch(ArgumentException error)when(credential&&error.ParamName=="options")
                {refusal=new{code="ArgumentException",error.ParamName};}
                catch(PdfException error)when(limit is not null&&error.Code=="ResourceLimitExceeded"&&error.FeatureId=="PDF-080"&&error.Operation==operation&&error.LimitName==limit)
                {refusal=new{error.Code,error.FeatureId,error.Operation,error.LimitName};}
                catch(PdfException error)when(control is "restricted-widen" or "restricted-normalized-widen"&&error.Code=="PermissionDenied"&&error.FeatureId=="PDF-050"&&error.Operation==operation
                    &&(error.Data["PdfLibrary.Permission"] as string)=="PreservedEncryptedOutput")
                {refusal=new{error.Code,error.FeatureId,error.Operation,permission="PreservedEncryptedOutput"};}
                catch(PdfException error)when(control=="restricted-known-owner"&&error.Code=="PermissionDenied"&&error.FeatureId=="PDF-050"&&error.Operation==operation
                    &&(error.Data["PdfLibrary.Permission"] as string)=="PreservedEncryptedOutput"
                    &&(error.Data["PdfLibrary.SecurityReason"] as string)=="RestrictedOriginOwnerCredentialUnavailable")
                {refusal=new{error.Code,error.FeatureId,error.Operation,permission="PreservedEncryptedOutput",reason="RestrictedOriginOwnerCredentialUnavailable"};}
                catch(OperationCanceledException error)when(control=="pre-cancel"&&error.CancellationToken==attempt)
                {refusal=new{code="OperationCanceled",originalToken=true};}
                catch(IOException error)when(writeFailure&&ReferenceEquals(error,destination.Failure))
                {refusal=new{code="IOException",callerExceptionPreserved=true,cleanupFailed=error.Data.Contains("PdfLibrary.CleanupFailed")};}
            }
            if(refusal is null&&control!="destination-cleanup")throw new InvalidOperationException("The fixed encrypted-output control unexpectedly succeeded.");
            token.ThrowIfCancellationRequested();
            return new{status=control is "restricted-widen" or "restricted-normalized-widen"?RestrictedStatus:Status,control,asynchronous,setup,refusal,successful,
                destinationBytes=destination.Count,originalPrefixRetained=prefix?(bool?)destination.PrefixIntact:null,noBytesAppended=destination.Count==(prefix?1:0),
                destination.Closed,destination.AsyncWrites,destination.AsyncDisposed,
                qualification="Fixed caller credentials never enter reports. Valid source/import setup is outside exact Save/Open catches. The caller's fixed byte42 prefix is an observation, not an output comparison. Argument rejection precedes ownership; owned denial honors LeaveOpen. Later I/O may leave a prefix; successful cleanup failure uses the actual report convention. No provider failure injection, crypto, save or control execution ran."};
        }
        catch(Exception error){outerPrimary=error;throw;}
        finally{try{try{await Close(destination,asynchronous).ConfigureAwait(false);}catch when(outerPrimary is not null){outerPrimary.Data["PdfLibrary.CleanupFailed"]=true;}}finally{destination.Release();}}
    }
}

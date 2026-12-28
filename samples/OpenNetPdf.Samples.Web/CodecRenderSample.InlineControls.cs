namespace OpenNetPdf.Samples.Web;

internal static partial class CodecRenderSample
{
    private static async Task<object> InlineControl(string control,bool asynchronous,CancellationToken token)
    {
        bool unsupported=control=="inline-unknown-filter";
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;token.ThrowIfCancellationRequested();
        // Construction and caller-input setup stay outside the source-admission
        // catch: this consumer must not rename fixture/provider failures.
        var input=new CodecInput(await InlineSource("inline-gray",asynchronous,token,control).ConfigureAwait(false),asynchronous);
        string operation=asynchronous?"OpenAsync":"Open";
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        try
        {
            try
            {
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                    :PdfDocument.Open(input,OpenOptions(),token);
            }
            catch(PdfException error) when(error.Operation==operation&&error.LimitName is null
                &&error.Code==(unsupported?"UnsupportedFeature":"MalformedInput")
                &&error.FeatureId==(unsupported?"PDF-040":"PDF-001")
                &&(!unsupported||error.Data["PdfLibrary.RenderReason"] is string reason&&reason=="I48-inline-filter"))
            {
                diagnostic=new{error.Operation,error.Code,error.FeatureId,error.LimitName,error.SourceOffset,
                    renderReason=error.Data["PdfLibrary.RenderReason"] as string};
            }
            if(diagnostic is null)throw new InvalidOperationException("The fixed inline source control unexpectedly succeeded.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=Status,control,asynchronous,stage=operation,diagnostic,sourceClosed=input.Closed,
            qualification="Fixed native inline-image source-admission refusal only. PDF1.7 forbids inline JPX/JBIG2; unknown filter names have an explicit unsupported reason. Unrelated source, provider, I/O, cancellation and runtime failures propagate. No source construction, request, render or check has run."};
    }
}

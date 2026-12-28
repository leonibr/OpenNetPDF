namespace OpenNetPdf.Samples.Web;

internal static partial class LayerRenderSample
{
    private static async Task<object> SourceControl(string control,bool asynchronous,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));token=deadline.Token;token.ThrowIfCancellationRequested();
        var input=new LayerInput(Source(control,token),asynchronous);
        PdfDocument? document=null;Exception? primary=null;object? diagnostic=null;
        string code=control=="hidden-unknown-operator"?"UnsupportedFeature":"MalformedInput";
        string feature=control switch{"hidden-unknown-operator"=>"PDF-030","hidden-form-cycle"=>"PDF-001",
            "hidden-image-dimensions"=>"PDF-016",_=>"PDF-023"};
        string operation=asynchronous?"OpenAsync":"Open";
        try{
            try{
                document=asynchronous?await PdfDocument.OpenAsync(input,OpenOptions(),token).ConfigureAwait(false)
                    :PdfDocument.Open(input,OpenOptions(),token);
            }
            catch(PdfException error) when(error.Code==code&&error.FeatureId==feature&&error.Operation==operation)
            {diagnostic=new{error.Code,error.FeatureId,error.Operation,error.SourceOffset};}
            if(diagnostic is null)throw new InvalidOperationException("The fixed hidden-resource source refusal did not occur.");
        }
        catch(Exception error){primary=error;throw;}
        finally{await Close(document,input,asynchronous,primary).ConfigureAwait(false);}
        token.ThrowIfCancellationRequested();
        return new{status=Status,control,asynchronous,diagnostic,sourceClosed=input.Closed,
            qualification="Original fixed hidden-content source. Native construction precedes the narrow admission catch. Unknown syntax, an active Form cycle, invalid image dimensions or an unclosed marker retain their actual source diagnostic. Hidden content is not a structural validation bypass. No construction or verification has run."};
    }
}

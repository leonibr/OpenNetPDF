namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private FormContext? formAppearanceContext;
    private async ValueTask AdmitFormAppearanceResource(Reference reference,bool asynchronous)
    {
        var c=formAppearanceContext;if(c is null)return;c.Node();
        var header=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
        if(!header.Stream||header.Value is not Dictionary dictionary||await c.Get(dictionary,"Subtype").ConfigureAwait(false) is not Name subtype||!Matches(subtype.Bytes,"Form"))return;
        byte[]? payload=null;long held=0;
        try
        {
            payload=asynchronous?await ReadImageCodecPayloadAsync(reference,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormAppearanceBytes-c.AppearanceBytes,useImageLimit:false,limitName:"MaxFormAppearanceBytes").ConfigureAwait(false)
                :ReadImageCodecPayload(reference,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormAppearanceBytes-c.AppearanceBytes,useImageLimit:false,limitName:"MaxFormAppearanceBytes");
            held=ImageCodecArrayStorage(payload.Length);c.Appearance(payload.Length);
        }
        finally{RetireSecurityPayload(payload);payload=null;budget.ReleaseStorage(held);}
    }
}

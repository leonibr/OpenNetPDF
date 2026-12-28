namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingIccCache(Reference Identity,PdfRenderIccProgram Program,RenderingIccCache? Next);
    private RenderingIccCache? renderingIccPrograms;
    private int renderingIccCount;
    private async ValueTask<PdfRenderIccProgram> AcquireRenderingIcc(SourceColorSpaceDefinition node,long origin,bool asynchronous)
    {
        var identity=node.ProfileReference??throw MalformedColor(origin);
        for(var old=renderingIccPrograms;old is not null;old=old.Next)
        {budget.Work(1,origin);if(old.Identity==identity)return old.Program;}
        var limits=ColorResourceLimits.From(budget.Limits,budget.ImportColorLimits);
        if(renderingIccCount>=limits.MaxIccProfiles)throw budget.Limit("MaxIccProfiles",origin);
        RenderingColorStorage(2048);renderingIccCount++;
        byte[]? bytes=null;bool adopted=false;
        try
        {
            bytes=asynchronous?await ReadColorProfilePayloadAsync(identity,origin).ConfigureAwait(false):ReadColorProfilePayload(identity,origin);
            // The decoder has already reserved this exact array. Transfer its
            // floor; do not allocate a second profile snapshot.
            renderingColorStorage=checked(renderingColorStorage+ImageCodecArrayStorage(bytes.Length));
            renderingColorBuffers=new(bytes,renderingColorBuffers);adopted=true;
            var policy=new IccProfileLimits{MaxIccProfileBytes=limits.MaxIccProfileBytes,MaxIccTags=limits.MaxIccTags,
                MaxIccCurveSamples=limits.MaxIccCurveSamples,MaxIccTableEntries=limits.MaxIccTableEntries,MaxColorSpaceDepth=limits.MaxColorSpaceDepth};
            var validation=new IccProfileBudget(policy,n=>budget.Work(n,origin),()=>budget.Check(origin),
                n=>{if(n>=0)budget.Storage(n,origin);else budget.ReleaseStorage(-n);},budget.OperationName,origin);
            var program=IccProfileData.ReadRenderProgram(bytes,validation,RenderingColorStorage,
                array=>renderingColorBuffers=new(array,renderingColorBuffers),new(identity.Object,identity.Generation,origin));
            renderingIccPrograms=new(identity,program,renderingIccPrograms);return program;
        }
        finally
        {if(!adopted&&bytes is not null){System.Array.Clear(bytes);budget.ReleaseStorage(ImageCodecArrayStorage(bytes.Length));}}
    }
}

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<bool> IsAsyncDctImage(Dictionary header)
    {
        if(!TryGet(header,"Filter",out var filter)) return false;
        filter=await ResolveAsyncResourceValue(filter).ConfigureAwait(false);
        if(filter is Array {Items.Count:1} values) filter=await ResolveAsyncResourceValue(values.Items[0]).ConfigureAwait(false);
        return filter is Name name && Matches(name.Bytes,"DCTDecode");
    }

    private async ValueTask ReadAsyncPngImage(AsyncRawVectorLease header, Reference identity, PngImageHeader? parent=null)
    {
        budget.Storage(4096);AsyncRawVectorLease? lease=header;Exception? primary=null;
        try
        {
            var origin=header.HeaderOrigin;
            if(!header.IsImage) throw budget.Malformed(origin);
            var dictionary=await ResolveImageHeaderAsync(header.ReplayHeader!,origin).ConfigureAwait(false);
            var spec=ReadPngImageHeader(dictionary,identity,origin,parent,resolvedHeader:true);
            if(parent is null) budget.CheckImageResource(identity.Object,identity.Generation,origin);
            header.ReplayHeader=dictionary;
            lease=await OpenAsyncVectorLease(identity,allowAsciiHex:true,allowAscii85:true,allowFlate:true,
                allowPrediction:true,allowPng:true,allowChain:true,allowNativeChain:true,allowUpstreamNative:true,
                allowTwoNative:true,allowTwoUpstream:true,allowThreeNative:true,allowThreeUpstream:true,
                allowActualNativeCount:true,allowChainPrediction:true,allowChainPng:true,preparedLease:header,imageContext:true).ConfigureAwait(false);
            budget.AdmitPixels(checked(spec.Width * spec.Height), origin);
            for(long at=0;at<spec.Decoded;at+=1024)
            {
                var count=(int)Math.Min(1024,spec.Decoded-at);
                for(var i=0;i<count;i++)
                {budget.Work(1,lease.Start);if(await ByteAsync(false).ConfigureAwait(false)<0) throw budget.Malformed(lease.Start);DebitSampledImageByte(spec,at+i,lease.Start);}
            }
            if(await ByteAsync(true).ConfigureAwait(false)!=-1) throw budget.Malformed(lease.Start);
            lease.CompleteDecoder();
            await lease.SealAsync().ConfigureAwait(false);lease=null;
            if(parent is null) budget.AdmitImage(identity.Object,identity.Generation,origin);
            else budget.AdmitImageMask(identity.Object,identity.Generation,origin);
            if(spec.Mask is {} mask)
            {
                var maskHeader=await ReadAsyncXObjectHeader(mask).ConfigureAwait(false);
                await ReadAsyncPngImage(maskHeader,mask,spec).ConfigureAwait(false);
            }
        }
        catch(Exception error) {primary=error;throw;}
        finally
        {
            try {if(lease is not null && !lease.IsClosed) await lease.CloseAsync(true,primary).ConfigureAwait(false);}
            catch(Exception) when(primary is not null) {MarkAsyncDecoderCleanupFailed(primary);}
            finally {lease=null;header=null!;identity=null!;budget.ReleaseStorage(4096);}
        }
        async ValueTask<int> ByteAsync(bool completion)
        {
            if(lease!.Chain is {} chain) return await chain.ReadByteAsync(completion:completion).ConfigureAwait(false);
            if(lease.Flate is {} flate) return await flate.ReadByteAsync(completion:completion).ConfigureAwait(false);
            if(lease.Hex is {} hex) return await hex.ReadByteAsync(completion:completion).ConfigureAwait(false);
            if(lease.Base85 is {} base85) return await base85.ReadByteAsync(completion:completion).ConfigureAwait(false);
            budget.Work(1,lease.Start);if(lease.Consumed==lease.Length) return -1;
            var result=await asyncLexer!.AtAsync(lease.Start+lease.Consumed).ConfigureAwait(false);lease.Consumed++;return result;
        }
    }
}

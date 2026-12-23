namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<SourceImageCodecHeader?> ReadRenderingImageCodecHeader(Dictionary dictionary,
        Reference identity,long origin,bool asynchronous)
    {
        long storage=768L+64L*dictionary.Items.Count;budget.Storage(storage,origin);
        try
        {
            bool stencil=false;
            if(TryGet(dictionary,"ImageMask",out var raw))
            {
                var value=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
                if(value is Boolean flag)stencil=flag.IsTrue;
                else if(value is not Null)throw budget.Malformed(origin);
            }
            var items=new SortedDictionary<byte[],Value>(dictionary.Items.Comparer);
            foreach(var field in dictionary.Items)
            {
                budget.Work(1,origin);
                if(Matches(field.Key,"Mask")||Matches(field.Key,"SMask")||Matches(field.Key,"Matte")
                    ||Matches(field.Key,"ImageMask")||Matches(field.Key,"Decode")||Matches(field.Key,"Interpolate"))continue;
                if(stencil&&(Matches(field.Key,"ColorSpace")||Matches(field.Key,"BitsPerComponent")))continue;
                items.Add(field.Key,field.Value);
            }
            if(stencil)
            {
                items.Add("ColorSpace"u8.ToArray(),new Name("DeviceGray"u8.ToArray()));
                items.Add("BitsPerComponent"u8.ToArray(),new Number(1,1));
            }
            // This view describes codec transport only; the original dictionary
            // supplies all role, mask, stencil, Decode and appearance semantics.
            // Do not reinsert its optional canonical slot at this boundary.
            return await ReadSourceImageCodecHeaderCore(new Dictionary(items),identity,origin,asynchronous,canonicalize:false).ConfigureAwait(false);
        }
        finally {budget.ReleaseStorage(storage);}
    }

    private void CreateRenderingIntrinsicAlpha(RenderingImageData parent,Reference identity,long origin)
    {
        parent.Reserve(256);
        var mask=new RenderingImageData(this){Width=parent.Width,Height=parent.Height,
            Components=1,Precision=parent.Precision,Interpolate=parent.Interpolate};
        parent.Mask=mask;
        int bytes=parent.Precision<=8?1:2;mask.RowBytes=checked(parent.Width*bytes);
        int count=checked(mask.RowBytes*mask.Height);
        mask.Reserve(96L+count);budget.Work(2L*count,origin);mask.Samples=new byte[count];
        mask.Reserve(112);budget.Work(4,origin);mask.Decode=new double[]{0,1};
        mask.Reserve(256);
        mask.Plane=new(mask.Width,mask.Height,1,mask.Precision,mask.RowBytes,mask.Samples,mask.Decode,
            false,mask.Interpolate,ReadOnlyMemory<int>.Empty,ReadOnlyMemory<double>.Empty,null,
            new(identity.Object,identity.Generation,origin));
    }

    private static void CopyRenderingAlphaRow(RenderingImageData image,int row,ReadOnlySpan<byte> source,
        Span<byte> colors,ImageCodecBudget context)
    {
        int bytes=image.Precision<=8?1:2,colorBytes=image.Components*bytes,stride=colorBytes+bytes;
        Span<byte> alpha=image.IntrinsicAlpha?image.Mask!.Samples.AsSpan(row*image.Mask.RowBytes,image.Mask.RowBytes):default;
        for(int x=0;x<image.Width;x++)
        {
            // Copying is work/storage, not another decoded-byte production.
            // The decoder already charges every color AND alpha sample, even
            // when SMaskInData0 discards alpha after this bounded row read.
            context.Work(2L*stride);
            source.Slice(x*stride,colorBytes).CopyTo(colors.Slice(x*colorBytes,colorBytes));
            if(image.IntrinsicAlpha)source.Slice(x*stride+colorBytes,bytes).CopyTo(alpha.Slice(x*bytes,bytes));
        }
    }
}

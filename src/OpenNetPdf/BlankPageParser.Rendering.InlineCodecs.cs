namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask ReadInlineFax(InlineImageInput input,InlineImageBytes bytes,SourceImageCodecHeader spec,Reference identity,long origin)
    {
        using var context=SourceImageCodecBudget(origin);
        using var framing=context.WithoutProduction();
        using var decoder=CcittDecoder.Open(ReadOnlyMemory<byte>.Empty,spec.Fax!,framing);
        long storage=192L+spec.Width;budget.Storage(storage,origin);byte[]? row=null;int[]? ends=null;
        try
        {
            InlineWork(2L*spec.Width+8,origin);row=new byte[spec.Width];ends=new int[4];
            decoder.SupplyInlinePrefix(bytes.Memory);
            for(int y=0;y<spec.Height;y++)
                for(;;)
                {
                    try{if(!decoder.ReadRow(row))throw budget.Malformed(origin);break;}
                    catch(CcittDecoder.InlineNeedInput)
                    {if(bytes.Count>=ImageCodecEncodedLimit)throw budget.Limit("MaxImageEncodedBytes",origin);
                        bytes.Add(await input.Required().ConfigureAwait(false));decoder.SupplyInlinePrefix(bytes.Memory);}
                }
            for(;;)
            {
                try
                {
                    int count=decoder.InlinePrefixEnds(ends);int best=-1,endpoint=-1;
                    for(int i=0;i<count;i++)
                    {
                        budget.Work(1,origin);int end=await EndAt(ends[i]).ConfigureAwait(false);
                        if(end<0)continue;
                        if(endpoint>=0&&endpoint!=end)throw Unsupported("I48-inline-boundary-ambiguity",identity,origin);
                        endpoint=end;if(best<0||ends[i]<best)best=ends[i];
                    }
                    if(best<0)throw budget.Malformed(origin);
                    // Canonical extent is the shortest zero-padded codec end
                    // whose exact separator/EI grammar reaches this same end.
                    input.Replay(bytes.Memory.Slice(best));bytes.Count=best;return;
                }
                catch(CcittDecoder.InlineNeedInput){bytes.Add(await input.Required().ConfigureAwait(false));decoder.SupplyInlinePrefix(bytes.Memory);}
            }
        }
        finally{if(row is not null)System.Array.Clear(row);if(ends is not null)System.Array.Clear(ends);budget.ReleaseStorage(storage);}

        async ValueTask<int> At(int at)
        {
            budget.Work(1,origin);
            if(at<bytes.Count)return bytes.Memory.Span[at];
            int value=await input.Take().ConfigureAwait(false);if(value<0)return -1;bytes.Add(value);return value;
        }
        async ValueTask<int> EndAt(int at)
        {
            int value=await At(at++).ConfigureAwait(false);if(!InlineWhite(value))return -1;
            do{value=await At(at++).ConfigureAwait(false);}while(InlineWhite(value));
            if(value!='E'||await At(at++).ConfigureAwait(false)!='I')return -1;
            value=at<bytes.Count?bytes.Memory.Span[at]:await input.Peek().ConfigureAwait(false);
            return value<0||InlineWhite(value)||value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%'?at:-1;
        }
    }
    private async ValueTask ReadInlineJpeg(InlineImageInput input,InlineImageBytes bytes,long origin)
    {
        async ValueTask<int> Take(){int value=await input.Required().ConfigureAwait(false);bytes.Add(value);return value;}
        if(await Take().ConfigureAwait(false)!=255||await Take().ConfigureAwait(false)!=216)throw budget.Malformed(origin);
        bool entropy=false;int markers=0;
        for(;;)
        {
            budget.Work(1,origin);int value=await Take().ConfigureAwait(false);
            if(entropy)
            {
                if(value!=255)continue;
                do{value=await Take().ConfigureAwait(false);}while(value==255);
                if(value==0||value is >=208 and <=215)continue;
            }
            else
            {
                if(value!=255)throw budget.Malformed(origin);
                do{value=await Take().ConfigureAwait(false);}while(value==255);
            }
            if(++markers>budget.Limits.MaxImageMarkers)throw budget.Limit("MaxImageMarkers",origin);
            if(value==217)return;
            if(value==1)continue; // TEM is standalone; the real codec owns its named profile refusal.
            if(value is 0 or 216 or >=208 and <=215)throw budget.Malformed(origin);
            int high=await Take().ConfigureAwait(false),low=await Take().ConfigureAwait(false),length=(high<<8)|low;
            if(length<2)throw budget.Malformed(origin);
            for(int i=2;i<length;i++)_ =await Take().ConfigureAwait(false);
            entropy=value==218;
        }
    }
    private ValueTask DecodeRenderingInline(RenderingImageData data,ReadOnlyMemory<byte> payload,
        SourceImageCodecHeader? spec,Reference identity,long origin,bool pixels=true)
    {
        using var context=SourceImageCodecBudget(origin);IImageRowDecoder? decoder=null;Exception? primary=null;
        try
        {
            if(spec is not null)
            {
                spec.EncodedLength=payload.Length;AdmitSourceImageCodecHeader(spec,origin);
                decoder=spec.Kind==PdfImageKind.Jpeg?JpegDecoder.Open(payload,context,spec.ColorTransform):CcittDecoder.Open(payload,spec.Fax!,context);
                ValidateSourceImageCodecFacts(spec,decoder,origin);
            }
            else
            {
                long packed=checked(((long)data.Width*data.Components*data.Precision+7)/8*data.Height);
                if(payload.Length!=packed)throw budget.Malformed(origin);
                var facts=new PngImageHeader(data.Width,data.Height,data.Components,packed,null,identity,data.Precision);
                // Same admitted canonical sample production, including packed
                // precision expansion. No second decode of this native plane.
                if(pixels)for(int at=0;at<payload.Length;at++){budget.Work(1,origin);DebitSampledImageByte(facts,at,origin);}
                decoder=new AssetSampleRows(payload,facts,context);
            }
            if(decoder.Width!=data.Width||decoder.Height!=data.Height||decoder.Components!=data.Components||decoder.Precision!=data.Precision||decoder.HasAlpha)
                throw budget.Malformed(origin);
            if(!pixels)return ValueTask.CompletedTask;
            int count=checked(data.RowBytes*data.Height);data.Reserve(96L+count);InlineWork(2L*count,origin);data.Samples=new byte[count];
            for(int y=0;y<data.Height;y++)
            {
                context.Check();var row=data.Samples.AsSpan(y*data.RowBytes,data.RowBytes);
                if(!decoder.ReadRow(row))throw context.Malformed();
                if(spec?.Fax is {BlackIs1:true})
                    for(int x=0;x<row.Length;x++){context.Work(1);row[x]=(byte)(1-row[x]);}
            }
            decoder.Complete();decoder.Dispose();decoder=null;
            data.Reserve(256);data.Plane=new(data.Width,data.Height,data.Components,data.Precision,data.RowBytes,data.Samples,data.Decode,
                data.Stencil,data.Interpolate,ReadOnlyMemory<int>.Empty,ReadOnlyMemory<double>.Empty,null,new(identity.Object,identity.Generation,origin))
                {ColorSpace=data.ColorSpace,RenderingIntent=data.Intent};
            return ValueTask.CompletedTask;
        }
        catch(Exception error){primary=error;throw;}
        finally{try{decoder?.Dispose();}catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}}
    }
}

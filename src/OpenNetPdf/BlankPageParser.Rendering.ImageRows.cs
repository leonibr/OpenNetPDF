namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<RenderingImageData> ReadRenderingImageData(Reference identity,bool asynchronous,
        int role=0,int parentComponents=0,int depth=1,int parentWidth=0,int parentHeight=0,PdfRenderColorSpace? parentColor=null,bool pixels=true)
    {
        budget.Check();if(depth>2||depth>budget.Limits.MaxImageCodecDepth)throw budget.Limit("MaxImageCodecDepth");
        renderingBudget?.ResourceInvocation(depth);budget.Storage(8448);
        var data=new RenderingImageData(this){Storage=256,Identity=new(identity.Object,identity.Generation)};bool transferred=false,cleanupFailed=false;
        byte[]? payload=null,globals=null,rowScratch=null;IImageRowDecoder? decoder=null;ImageCodecBudget? context=null;Exception? primary=null;long rowStorage=0;
        Reference? globalsIdentity=null;bool invertFaxSamples=false;
        try
        {
            var source=asynchronous?await ReadImportObjectAsync(identity).ConfigureAwait(false):ReadImportObject(identity);
            if(!source.Stream||source.Value is not Dictionary dictionary)throw budget.Malformed();
            long origin=source.Start;
            if(role==0)budget.CheckImageResource(identity.Object,identity.Generation,origin);
            else budget.CheckImageMask(identity.Object,identity.Generation,origin);
            context=SourceImageCodecBudget(origin);
            var filter=await GeneralSampledFilter(dictionary,origin,asynchronous).ConfigureAwait(false);
            SourceImageCodecHeader? spec=null;
            if(filter.TerminalCodec)
            {
                // JPX's color and precision may be supplied solely by its
                // admitted codestream/container. Acquire codec facts first;
                // original appearance properties are still validated before
                // row allocation or submission to the canvas.
                spec=await ReadRenderingImageCodecHeader(dictionary,identity,origin,asynchronous).ConfigureAwait(false);
                if(spec is null||spec.Kind is not (PdfImageKind.Jpeg or PdfImageKind.Ccitt or PdfImageKind.Jbig2 or PdfImageKind.Jpeg2000))
                    throw Unsupported("I47-image-codec",identity,origin);
                AdmitSourceImageCodecHeader(spec,origin);
                if(pixels&&renderingBudget is IPdfRenderImageAcquisitionBudget codecPixels)
                    codecPixels.ImagePixels(spec.Width,spec.Height,new(identity.Object,identity.Generation,origin));
                payload=asynchronous?await ReadImageCodecPayloadAsync(identity,origin).ConfigureAwait(false):ReadImageCodecPayload(identity,origin);
                budget.Work(payload.Length,origin);
                if(spec.Globals is { } globalReference)
                {
                    globalsIdentity=globalReference;
                    globals=asynchronous?await ReadImageCodecGlobalsAsync(globalReference,origin,
                        ImageCodecEncodedLimit-spec.EncodedLength,ImageCodecEncodedLimit-payload.Length).ConfigureAwait(false)
                        :ReadImageCodecGlobals(globalReference,origin,
                            ImageCodecEncodedLimit-spec.EncodedLength,ImageCodecEncodedLimit-payload.Length);
                }
                // Fax's reusable decoder reports visual gray (black0/white1),
                // independently of the PDF BlackIs1 transport convention.
                // Restore native PDF samples before Decode/color-key/stencil.
                invertFaxSamples=spec.Fax is { BlackIs1:true };
                decoder=!pixels&&spec.Kind==PdfImageKind.Jbig2?Jbig2Decoder.Open(payload,globals??System.Array.Empty<byte>(),context,inspectOnly:true)
                    :OpenSourceImageCodec(spec,payload,globals,context);
                ValidateSourceImageCodecFacts(spec,decoder,origin);
                if(spec.Kind==PdfImageKind.Jpeg2000)AdmitSourceImageCodecHeader(spec,origin);
            }
            await ReadRenderingImageProperties(data,dictionary,identity,origin,asynchronous,role,parentComponents,parentColor,
                spec?.Kind==PdfImageKind.Jpeg2000?decoder:null).ConfigureAwait(false);
            if(redactionOperation is not null&&data.IntrinsicAlpha&&decoder is Jpeg2000Decoder intrinsicJpx
                &&!intrinsicJpx.HasUnassociatedAlpha)
                throw ImageRedactionUnsupported("I64-image-mask");
            data.DecodeWasIgnored=spec?.Kind==PdfImageKind.Jpeg2000&&!data.Stencil;
            if(data.Matte.Length!=0&&(data.Width!=parentWidth||data.Height!=parentHeight))throw budget.Malformed(origin);
            if(!filter.TerminalCodec)
            {
                if(pixels&&renderingBudget is IPdfRenderImageAcquisitionBudget sampledPixels)
                    sampledPixels.ImagePixels(data.Width,data.Height,new(identity.Object,identity.Generation,origin));
                long packed=checked(((long)data.Width*data.Components*data.Precision+7)/8*data.Height);
                if(packed>GeneralSampledDecodedLimit)throw budget.Limit("MaxImageDecodedBytes",origin);
                var facts=new PngImageHeader(data.Width,data.Height,data.Components,packed,null,identity,data.Precision);
                payload=asynchronous?await ReadImageCodecPayloadAsync(identity,origin,terminal:false,
                    maximumBytes:packed,useImageLimit:false,limitName:"MaxImageDecodedBytes",decodedByte:Produced).ConfigureAwait(false)
                    :ReadImageCodecPayload(identity,origin,terminal:false,maximumBytes:packed,useImageLimit:false,
                        limitName:"MaxImageDecodedBytes",decodedByte:Produced);
                if(payload.LongLength!=packed)throw budget.Malformed(origin);
                budget.Work(payload.Length,origin);decoder=new AssetSampleRows(payload,facts,context);
                void Produced(long offset)
                {if(offset>=packed)throw budget.Malformed(origin);if(pixels)DebitSampledImageByte(facts,offset,origin);}
            }
            if(decoder is null||decoder.Width!=data.Width||decoder.Height!=data.Height||decoder.Components!=data.Components
                ||decoder.Precision!=data.Precision||decoder.HasAlpha&&spec?.Kind!=PdfImageKind.Jpeg2000)throw budget.Malformed(origin);
            PdfRenderSampleGrid? grid = null;
            if(pixels)
            {
            if (role == 0 && decoder is JpegDecoder jpeg && SelectJpegSamples(data) is { } selected)
            {
                jpeg.SelectSamples(selected);
                grid = selected;
            }
            int stride = grid is null ? data.RowBytes : checked(grid.Width * data.Components);
            int sampleBytes = checked(stride * (grid?.Height ?? data.Height));
            data.Reserve(96L+sampleBytes);budget.Work(2L*sampleBytes,origin);data.Samples=new byte[sampleBytes];
            if(decoder.HasAlpha)
            {
                int bytes=SourceImageCodecRowBytes(decoder,origin);long needed=ImageCodecArrayStorage(bytes);
                context.Reserve(needed);rowStorage=needed;context.Work(2L*bytes);rowScratch=new byte[bytes];
                if(data.IntrinsicAlpha)CreateRenderingIntrinsicAlpha(data,identity,origin);
            }
            for(int row=0;row<data.Height;row++)
            {
                context.Check();
                int target = grid is null ? row : grid.Rows[row] - 1;
                var output = target < 0 ? Span<byte>.Empty : data.Samples.AsSpan(target * stride, stride);
                if(rowScratch is not null)
                {
                    if(!decoder.ReadRow(rowScratch))throw context.Malformed();
                    CopyRenderingAlphaRow(data,row,rowScratch,output,context);
                }
                else if(!decoder.ReadRow(output))throw context.Malformed();
                if(invertFaxSamples)
                    for(int start=0;start<output.Length;)
                    {
                        int count=Math.Min(1024,output.Length-start);context.Work(count);
                        for(int x=start;x<start+count;x++)output[x]=(byte)(1-output[x]);
                        start+=count;
                    }
            }
            decoder.Complete();decoder.Dispose();decoder=null;
            }
            if(globalsIdentity is { } admittedGlobals)budget.AdmitImageMask(admittedGlobals.Object,admittedGlobals.Generation,origin);
            budget.AdmitPixels((long)data.Width*data.Height,origin);
            if(role==0&&!data.Stencil)
            {
                var soft=await Auxiliary("SMask").ConfigureAwait(false);
                if(soft.Stream is { } softIdentity)
                {
                    if(softIdentity==identity)throw budget.Malformed(origin);
                    data.Mask=await ReadRenderingImageData(softIdentity,asynchronous,2,data.Components,depth+1,data.Width,data.Height,data.ColorSpace,pixels).ConfigureAwait(false);
                    if(data.Mask.Matte.Length!=0&&(data.Mask.Width!=data.Width||data.Mask.Height!=data.Height))throw budget.Malformed(origin);
                }
                else if(soft.Scalar is not null)throw budget.Malformed(origin);
                else if(!data.IntrinsicAlpha)
                {
                    // Table89: an actual SMask replaces Mask, including its
                    // painting semantics. Do not decode an ignored Mask graph.
                    var mask=await Auxiliary("Mask").ConfigureAwait(false);
                    if(mask.Stream is { } explicitIdentity)
                    {
                        if(explicitIdentity==identity)throw budget.Malformed(origin);
                        data.Mask=await ReadRenderingImageData(explicitIdentity,asynchronous,1,data.Components,depth+1,pixels:pixels).ConfigureAwait(false);
                    }
                    else if(mask.Scalar is { } key)
                    {
                        if(key is not Array values||values.Items.Count!=2*data.Components)throw budget.Malformed(origin);
                        data.Reserve(96L+8L*data.Components);budget.Work(4L*data.Components,origin);data.ColorKey=new int[2*data.Components];
                        int maximum=(1<<data.Precision)-1;
                        for(int i=0;i<data.ColorKey.Length;i++)
                        {
                            budget.Work(1,origin);var actual=asynchronous?await ResolveAsyncResourceValue(values.Items[i]).ConfigureAwait(false):ResolveTextValue(values.Items[i]);
                            if(actual is not Number{Integer:>=0} number||number.Integer>maximum)throw budget.Malformed(origin);
                            data.ColorKey[i]=(int)number.Integer!.Value;
                            if(i%2!=0&&data.ColorKey[i]<data.ColorKey[i-1])throw budget.Malformed(origin);
                        }
                    }
                }
            }
            if(pixels){data.Reserve(256);data.Plane=new(data.Width,data.Height,data.Components,data.Precision,data.RowBytes,data.Samples,data.Decode,
                data.Stencil,data.Interpolate,data.ColorKey,data.Matte,data.Mask?.Plane,new(identity.Object,identity.Generation,origin)){ColorSpace=data.ColorSpace,RenderingIntent=data.Intent,Grid=grid};
            }
            if(role==0)budget.AdmitImage(identity.Object,identity.Generation,origin);else budget.AdmitImageMask(identity.Object,identity.Generation,origin);
            budget.Check();transferred=true;return data;

            async ValueTask<(Reference? Stream,Value? Scalar)> Auxiliary(string key)
            {
                if(!TryGet(dictionary,key,out var raw)||raw is Null)return default;
                if(raw is Reference reference)
                {
                    var value=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
                    return value.Stream?(reference,null):value.Value is Null?default:(null,value.Value);
                }
                var scalar=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
                return scalar is Null?default:(null,scalar);
            }
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try{decoder?.Dispose();}
            catch(Exception cleanup)
            {cleanupFailed=true;if(primary is null){primary=cleanup;throw;}MarkAsyncDecoderCleanupFailed(primary);}
            finally
            {
                try
                {
                    if(rowScratch is not null){System.Array.Clear(rowScratch);rowScratch=null;}
                    if(rowStorage!=0){context!.Release(rowStorage);rowStorage=0;}
                    if(payload is not null){System.Array.Clear(payload);budget.ReleaseStorage(ImageCodecArrayStorage(payload.Length));payload=null;}
                    if(globals is not null){System.Array.Clear(globals);budget.ReleaseStorage(ImageCodecArrayStorage(globals.Length));globals=null;}
                    context?.Dispose();
                }
                catch(Exception cleanup)
                {cleanupFailed=true;if(primary is null){primary=cleanup;throw;}MarkAsyncDecoderCleanupFailed(primary);}
                finally
                {
                    try{if(!transferred||cleanupFailed)data.Dispose();}
                    catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}
                    finally{budget.ReleaseStorage(8192);}
                }
            }
        }
    }
    private PdfException Unsupported(string reason,Reference identity,long origin)
    {
        if(renderingBudget is not null)return renderingBudget.Unsupported(reason,new(identity.Object,identity.Generation,origin));
        var error=new PdfException("UnsupportedFeature",budget.OperationName,featureId:"PDF-040",sourceOffset:origin);
        error.Data["PdfLibrary.RenderReason"]=reason;error.Data["PdfLibrary.SourceObject"]=identity.Object;
        error.Data["PdfLibrary.SourceGeneration"]=identity.Generation;return error;
    }
}

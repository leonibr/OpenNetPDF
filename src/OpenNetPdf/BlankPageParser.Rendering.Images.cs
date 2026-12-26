namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool renderingImagePending;
    private PdfRenderMatrix renderingImageMatrix;
    private SourceTransparency renderingImageTransparency;
    private PdfRenderSource renderingImageSource;

    private bool TryReadRenderingImageAdmission(Dictionary dictionary,Reference identity,long origin)
    {
        var pending=TryReadRenderingImageAdmissionCore(dictionary,identity,origin,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous render image acquisition suspended.");
        return pending.GetAwaiter().GetResult();
    }
    private async ValueTask<bool> TryReadRenderingImageAdmissionCore(Dictionary dictionary,Reference identity,long origin,bool asynchronous)
    {
        bool paint=RenderingObserving&&renderingImagePending;
        bool inspect=renderingSink is not null&&!paint;
        if(!paint&&!inspect&&!StructuralRenderingResourceAdmission)return false;
        if(!paint&&!inspect)
        {
            bool jpx=await IsJpx().ConfigureAwait(false),extra=false;
            foreach(var field in dictionary.Items)
            {
                budget.Work(1,origin);
                if(Matches(field.Key,"ColorSpace")&&await Resolve(field.Value).ConfigureAwait(false) is Name colorName
                    &&!Matches(colorName.Bytes,"DeviceGray")&&!Matches(colorName.Bytes,"DeviceRGB")&&!Matches(colorName.Bytes,"DeviceCMYK"))extra=true;
                if(field.Value is not Null&&(Matches(field.Key,"Mask")||Matches(field.Key,"SMask")
                    ||Matches(field.Key,"ImageMask")&&field.Value is not Boolean{IsTrue:false}))extra=true;
            }
            if(!extra&&!jpx)return false;
            // Keep all previously admitted advanced-color/codec profiles on
            // their existing structural paths. This adds the new Gray/RGB
            // masking domain without narrowing ordinary source admission.
            if(!jpx&&!await IsSelectedImageColor().ConfigureAwait(false))return false;
            var filters=await GeneralSampledFilter(dictionary,origin,asynchronous).ConfigureAwait(false);
            if(filters.TerminalCodec&&!await IsSelectedCodec().ConfigureAwait(false))return false;
        }
        RenderingImageData? data=null;Exception? primary=null;
        try
        {
            bool visible=paint&&await RenderingObjectVisible(dictionary,origin,asynchronous).ConfigureAwait(false);
            data=await ReadRenderingImageData(identity,asynchronous,pixels:visible||renderingSink is null).ConfigureAwait(false);
            if(visible)
            {
                var plane=data.Plane!;var state=renderingImageTransparency;
                if(plane.IsStencil||plane.Mask is not null||!plane.ColorKey.IsEmpty)state=state with{MaskGroup=null,RenderMask=null}; // Intrinsic/own image masks suppress the gs mask.
                await MaterializeRenderingPaint(state,renderingImageSource,asynchronous,plane.IsStencil,false).ConfigureAwait(false);
                RequireRenderingPaint(true,false,state,renderingImageSource,patterns:plane.IsStencil);
                renderingSink!.Image(plane,renderingImageMatrix,renderingImageSource);
            }
            return true;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            if(paint)renderingImagePending=false;
            try{data?.Dispose();if(renderingSink is null)ClearRenderingColors();}
            catch when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}
        }

        ValueTask<Value> Resolve(Value raw)=>asynchronous?ResolveAsyncResourceValue(raw):ValueTask.FromResult(ResolveTextValue(raw));
        async ValueTask<bool> IsSelectedImageColor()
        {
            if(TryGet(dictionary,"ImageMask",out var stencil)&&await Resolve(stencil).ConfigureAwait(false) is Boolean{IsTrue:true})return true;
            if(!TryGet(dictionary,"ColorSpace",out var raw))return false;
            if(await Resolve(raw).ConfigureAwait(false) is Name name&&!Matches(name.Bytes,"DeviceGray")&&!Matches(name.Bytes,"DeviceRGB")&&!Matches(name.Bytes,"DeviceCMYK"))
                raw=asynchronous?await FindPatternNamedResourceAsync(name,sourceImageColorResources??textResources,"ColorSpace",origin).ConfigureAwait(false)
                    :FindPatternNamedResource(name,sourceImageColorResources??textResources,"ColorSpace",origin);
            var color=asynchronous?await ReadSourceColorSpaceAsync(raw,origin).ConfigureAwait(false)
                :ReadSourceColorSpace(raw,origin);
            return color.Kind is SourceColorSpaceKind.Gray or SourceColorSpaceKind.Rgb or SourceColorSpaceKind.Cmyk
                or SourceColorSpaceKind.CalGray or SourceColorSpaceKind.CalRgb or SourceColorSpaceKind.Lab
                or SourceColorSpaceKind.Indexed or SourceColorSpaceKind.IccBased or SourceColorSpaceKind.Separation or SourceColorSpaceKind.DeviceN;
        }
        async ValueTask<bool> IsSelectedCodec()
        {
            if(!TryGet(dictionary,"Filter",out var raw))return false;
            var filters=await Resolve(raw).ConfigureAwait(false);
            if(filters is Array array){if(array.Items.Count==0)return false;filters=await Resolve(array.Items[^1]).ConfigureAwait(false);}
            return filters is Name name&&(Matches(name.Bytes,"DCTDecode")
                ||Matches(name.Bytes,"CCITTFaxDecode")||Matches(name.Bytes,"JBIG2Decode")||Matches(name.Bytes,"JPXDecode"));
        }
        async ValueTask<bool> IsJpx()
        {
            if(!TryGet(dictionary,"Filter",out var raw))return false;
            var filters=await Resolve(raw).ConfigureAwait(false);
            if(filters is Array array){if(array.Items.Count==0)return false;filters=await Resolve(array.Items[^1]).ConfigureAwait(false);}
            return filters is Name name&&Matches(name.Bytes,"JPXDecode");
        }
    }
}

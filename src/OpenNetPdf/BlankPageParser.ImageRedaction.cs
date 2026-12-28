namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private readonly HashSet<PdfRedactionSourceIdentity> redactionImageAcquisitions=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,byte[]> redactionImageSamples=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,byte[]> redactionImageIntrinsicAlphaSamples=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,PdfRedactionImageHardMask> redactionImageHardMasks=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,int> redactionImageBlackHighMasks=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,double[]> redactionImageDecodePairs=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,bool> redactionImageDecodeWasIgnored=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,bool> redactionImageStencil=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,bool> redactionImageColorKeyMasksBlack=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,PdfRedactionImageSoftMask> redactionImageSoftMasks=[];
    private async ValueTask AdmitImageRedactionCopy(Reference image,Dictionary dictionary,long encodedBytes,bool asynchronous)
    {
        if(redactionOperation is not {} operation)return;
        var identity=new PdfRedactionSourceIdentity(image.Object,image.Generation);
        if(redactionImageAcquisitions.Contains(identity))return;
        await ValidateImageRedactionDictionary(dictionary,0,asynchronous).ConfigureAwait(false);
        bool stencil=await ImageRedactionStencil(dictionary,asynchronous,0).ConfigureAwait(false);
        int width=await Dimension("Width").ConfigureAwait(false),height=await Dimension("Height").ConfigureAwait(false);
        bool intrinsicAlpha=await ImageRedactionHasJpxIntrinsicAlpha(dictionary,asynchronous,0).ConfigureAwait(false);
        int precision=intrinsicAlpha?8:stencil&&!TryGet(dictionary,"BitsPerComponent",out _)?1:await Dimension("BitsPerComponent").ConfigureAwait(false);
        if(!intrinsicAlpha&&precision is not(1 or 2 or 4 or 8 or 16))throw operation.Unsupported("I64-image-profile");
        var raw=TryGet(dictionary,"ColorSpace",out var color)?await Resolve(color).ConfigureAwait(false):null;
        if(stencil&&(precision!=1||raw is not null))throw budget.Malformed(0);
        int components=stencil?1:raw is Name name?Matches(name.Bytes,"DeviceGray")?1:Matches(name.Bytes,"DeviceRGB")?3:Matches(name.Bytes,"DeviceCMYK")?4:0:0;
        if(components==0)throw operation.Unsupported("I64-image-color");
        if(intrinsicAlpha&&components is not(1 or 3))throw operation.Unsupported("I64-image-profile");
        if(intrinsicAlpha)
        {
            ImageOperation().AdmitImageGrid(width,height,checked(components+1),precision);
            ImageOperation().ImageEncodedBytes(encodedBytes);
        }
        else ImageOperation().AdmitImage(width,height,components,precision,encodedBytes);
        operation.Reserve(128);redactionImageAcquisitions.Add(identity);
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<int> Dimension(string key)
        {if(!TryGet(dictionary,key,out var value)||await Resolve(value).ConfigureAwait(false) is not Number{Integer:>0 and <=int.MaxValue} number)throw operation.Unsupported("I64-image-profile");return (int)number.Integer!.Value;}
    }

    private async ValueTask<bool> ImageRedactionHasJpxIntrinsicAlpha(Dictionary dictionary,bool asynchronous,long origin)
    {
        if(!TryGet(dictionary,"SMaskInData",out var rawAlpha))return false;
        var alpha=asynchronous?await ResolveAsyncResourceValue(rawAlpha).ConfigureAwait(false):ResolveTextValue(rawAlpha);
        if(alpha is Number{Integer:0})return false;
        if(alpha is not Number{Integer:1})throw ImageRedactionUnsupported("I64-image-mask");

        if(!TryGet(dictionary,"Filter",out var rawFilters))throw ImageRedactionUnsupported("I64-image-mask");
        var filters=asynchronous?await ResolveAsyncResourceValue(rawFilters).ConfigureAwait(false):ResolveTextValue(rawFilters);
        int count=filters is Array filterArray?filterArray.Items.Count:1;
        if(count==0)throw budget.Malformed(origin);
        if(count>budget.Limits.MaxFilterChainLength)throw budget.Limit("MaxFilterChainLength",origin);
        for(int index=0;index<count;index++)
        {
            var rawFilter=filters is Array array?array.Items[index]:filters;
            var resolved=asynchronous?await ResolveAsyncResourceValue(rawFilter).ConfigureAwait(false):ResolveTextValue(rawFilter);
            if(resolved is not Name filter)throw ImageRedactionUnsupported("I64-image-profile");
            if(index==count-1)
            {
                if(!Matches(filter.Bytes,"JPXDecode"))throw ImageRedactionUnsupported("I64-image-codec");
            }
            else if(Matches(filter.Bytes,"DCTDecode")||Matches(filter.Bytes,"CCITTFaxDecode")
                ||Matches(filter.Bytes,"JBIG2Decode")||Matches(filter.Bytes,"JPXDecode")
                ||!Matches(filter.Bytes,"FlateDecode")&&!Matches(filter.Bytes,"ASCIIHexDecode")
                &&!Matches(filter.Bytes,"ASCII85Decode")&&!Matches(filter.Bytes,"LZWDecode")
                &&!Matches(filter.Bytes,"RunLengthDecode"))
                throw ImageRedactionUnsupported("I64-image-profile");
        }
        if(TryGet(dictionary,"DecodeParms",out var rawParameters))
        {
            var parameters=asynchronous?await ResolveAsyncResourceValue(rawParameters).ConfigureAwait(false):ResolveTextValue(rawParameters);
            if(parameters is not Null)
            {
                if(filters is Array)
                {
                    if(parameters is not Array values||values.Items.Count!=count)throw budget.Malformed(origin);
                    foreach(var item in values.Items)
                    {
                        var resolved=asynchronous?await ResolveAsyncResourceValue(item).ConfigureAwait(false):ResolveTextValue(item);
                        if(resolved is not Null&&resolved is not Dictionary)throw budget.Malformed(origin);
                        if(resolved is Dictionary settings&&settings.Items.Count!=0)
                            throw ImageRedactionUnsupported("I64-image-profile");
                    }
                }
                else if(parameters is not Dictionary singleSettings)throw budget.Malformed(origin);
                else if(singleSettings.Items.Count!=0)throw ImageRedactionUnsupported("I64-image-profile");
            }
        }

        if(TryGet(dictionary,"Mask",out var rawMask)
            &&(asynchronous?await ResolveAsyncResourceValue(rawMask).ConfigureAwait(false):ResolveTextValue(rawMask)) is not Null
            ||TryGet(dictionary,"SMask",out var rawSoftMask)
            &&(asynchronous?await ResolveAsyncResourceValue(rawSoftMask).ConfigureAwait(false):ResolveTextValue(rawSoftMask)) is not Null
            ||TryGet(dictionary,"Matte",out var rawMatte)
            &&(asynchronous?await ResolveAsyncResourceValue(rawMatte).ConfigureAwait(false):ResolveTextValue(rawMatte)) is not Null)
            throw ImageRedactionUnsupported("I64-image-mask");
        if(TryGet(dictionary,"ImageMask",out var rawImageMask)
            &&(asynchronous?await ResolveAsyncResourceValue(rawImageMask).ConfigureAwait(false):ResolveTextValue(rawImageMask)) is Boolean{IsTrue:true})
            throw ImageRedactionUnsupported("I64-image-mask");

        if(!TryGet(dictionary,"ColorSpace",out var rawProfileColor))
            throw ImageRedactionUnsupported("I64-image-profile");
        var profileColor=asynchronous?await ResolveAsyncResourceValue(rawProfileColor).ConfigureAwait(false):ResolveTextValue(rawProfileColor);
        if(profileColor is not Name profileName||!Matches(profileName.Bytes,"DeviceGray")&&!Matches(profileName.Bytes,"DeviceRGB"))
            throw ImageRedactionUnsupported("I64-image-profile");

        if(TryGet(dictionary,"Decode",out var rawDecode))
        {
            var decode=asynchronous?await ResolveAsyncResourceValue(rawDecode).ConfigureAwait(false):ResolveTextValue(rawDecode);
            if(decode is not Null)
            {
                int components=Matches(profileName.Bytes,"DeviceGray")?1:3;
                if(decode is not Array values||components==0||values.Items.Count!=2*components)
                    throw budget.Malformed(origin);
                foreach(var item in values.Items)
                {
                    var number=asynchronous?await ResolveAsyncResourceValue(item).ConfigureAwait(false):ResolveTextValue(item);
                    if(number is not Number value||!double.IsFinite(value.Real))throw budget.Malformed(origin);
                }
            }
        }
        return true;
    }
    // Called only after the existing interpreter identifies the actual Do target
    // as an Image, before that acquired invocation is released.
    private async ValueTask ObserveImageRedactionXObject(Reference image, byte[] resourceName,
        Reference? program, long position, TextMatrix matrix, int depth, long origin, bool asynchronous)
    {
        if (redactionOperation is not { } operation) return;
        RequireImageRedactionSource(program, depth);
        var source = asynchronous ? await ReadImportObjectAsync(image).ConfigureAwait(false) : ReadImportObject(image);
        if (!source.Stream || source.Value is not Dictionary dictionary) throw budget.Malformed(origin);
        await ValidateImageRedactionDictionary(dictionary, origin, asynchronous).ConfigureAwait(false);
        bool intrinsicAlpha=await ImageRedactionHasJpxIntrinsicAlpha(dictionary,asynchronous,origin).ConfigureAwait(false);
        bool hasSoftMask=TryGet(dictionary,"SMask",out var rawSoftMask)&&rawSoftMask is not Null;
        var hardMaskIdentity=await ImageRedactionHardMaskIdentity(dictionary,asynchronous).ConfigureAwait(false);
        int width = await Dimension("Width").ConfigureAwait(false), height = await Dimension("Height").ConfigureAwait(false);
        bool stencil=await ImageRedactionStencil(dictionary,asynchronous,origin).ConfigureAwait(false);
        int precision=intrinsicAlpha?8:stencil&&!TryGet(dictionary,"BitsPerComponent",out _)?1:await Dimension("BitsPerComponent").ConfigureAwait(false);
        if (!intrinsicAlpha&&precision is not (1 or 2 or 4 or 8 or 16)) throw operation.Unsupported("I64-image-profile");
        var raw = TryGet(dictionary, "ColorSpace", out var color) ? await Resolve(color).ConfigureAwait(false) : null;
        if(stencil&&(precision!=1||raw is not null))throw budget.Malformed(origin);
        int components = stencil?1:raw is Name name ? Matches(name.Bytes, "DeviceGray") ? 1 : Matches(name.Bytes, "DeviceRGB") ? 3 : Matches(name.Bytes, "DeviceCMYK") ? 4 : 0 : 0;
        if(intrinsicAlpha&&components is not(1 or 3))throw operation.Unsupported("I64-image-profile");
        if(RedactionPatternCellIdentity is not null
            &&(!TryGet(dictionary,"Interpolate",out var rawInterpolate)
                ||await Resolve(rawInterpolate).ConfigureAwait(false) is not Boolean{IsTrue:false}))
            throw operation.Unsupported("I64-image-pattern-closure");
        bool sampleTouches=ImageOperation().ImageSampleReplacementTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        bool stencilTouches=ImageOperation().ImageStencilErasureTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        bool cropTouches=ImageOperation().ImageCropTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        if(RedactionPatternCellIdentity is not null&&(sampleTouches||stencilTouches||cropTouches))
            throw operation.Unsupported("I64-image-pattern-closure");
        if(hardMaskIdentity is not null&&stencilTouches)throw operation.Unsupported("I64-image-mask");
        if(hardMaskIdentity is not null&&(sampleTouches||cropTouches))
            await ValidateImageRedactionHardMaskEditProfile(dictionary,hardMaskIdentity.Value,width,height,components,precision,stencil,asynchronous,origin).ConfigureAwait(false);
        if(intrinsicAlpha&&stencilTouches)throw operation.Unsupported("I64-image-mask");
        if(intrinsicAlpha&&(sampleTouches||cropTouches)&&(components is not(1 or 3)))throw operation.Unsupported("I64-image-profile");
        if(stencil&&sampleTouches)throw operation.Unsupported("I64-image-mask");
        if(stencilTouches&&!stencil)throw operation.Unsupported("I64-image-mask");
        if (components == 0) throw operation.Unsupported("I64-image-color");
        await AdmitImageRedactionCopy(image,dictionary,source.Length,asynchronous).ConfigureAwait(false);
        operation.Reserve(checked(384L + resourceName.Length)); operation.Work(checked(2L * resourceName.Length));
        byte[] nameOwner = resourceName.ToArray();
        byte[]? samples=null;byte[]? intrinsicAlphaSamples=null;PdfRedactionImageHardMask? hardMask=null;int blackHighMask=0;double[]? decodePairs=null;bool decodeWasIgnored=false,stencilSamples=false;PdfRedactionImageSoftMask? softMask=null;var identity=new PdfRedactionSourceIdentity(image.Object,image.Generation);
        bool samplesWereCached=redactionImageSamples.ContainsKey(identity);
        try
        {
            if(sampleTouches||stencilTouches||cropTouches)
            {var acquired=await AcquireImageRedactionSamples(image,dictionary,asynchronous,sampleTouches).ConfigureAwait(false);samples=acquired.Samples;intrinsicAlphaSamples=acquired.IntrinsicAlphaSamples;hardMask=acquired.HardMask;blackHighMask=acquired.BlackHighMask;decodePairs=acquired.DecodePairs;decodeWasIgnored=acquired.DecodeWasIgnored;stencilSamples=acquired.Stencil;softMask=acquired.SoftMask;}
            bool interpolate=TryGet(dictionary,"Interpolate",out var interpolateValue)
                &&await Resolve(interpolateValue).ConfigureAwait(false) is Boolean{IsTrue:true};
        var fact = new PdfRedactionImage(identity, width, height, components, precision, nameOwner, [],samples,interpolate,blackHighMask,decodePairs,decodeWasIgnored,stencilSamples,SoftMask:softMask,HasSoftMask:hasSoftMask,HardMaskIdentity:hardMaskIdentity,HasIntrinsicAlpha:intrinsicAlpha,IntrinsicAlphaSamples:intrinsicAlphaSamples,HardMask:hardMask);
        redactionObserver!(new(redactionPage, program!.Object, program.Generation, position, "Do", [], -1, null,
                new(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F))
                { Image = fact with { HardMaskIdentity=hardMaskIdentity }, FormInvocation = redactionFormInvocation,
                    PatternCellIdentity = RedactionPatternCellIdentity, AppearanceAnnotationIdentity = redactionAppearanceAnnotation });
        }
        catch
        {
            System.Array.Clear(nameOwner);
            if(samples is not null&&!samplesWereCached)
            {
                redactionImageSamples.Remove(identity);redactionImageBlackHighMasks.Remove(identity);redactionImageDecodePairs.Remove(identity);redactionImageDecodeWasIgnored.Remove(identity);redactionImageStencil.Remove(identity);redactionImageColorKeyMasksBlack.Remove(identity);
                redactionImageIntrinsicAlphaSamples.Remove(identity);
                if(redactionImageSoftMasks.Remove(identity,out var mask)){System.Security.Cryptography.CryptographicOperations.ZeroMemory(mask.Samples);System.Array.Clear(mask.DecodePairs);}
                if(redactionImageHardMasks.Remove(identity,out var hardMaskCache)){System.Security.Cryptography.CryptographicOperations.ZeroMemory(hardMaskCache.Samples);System.Array.Clear(hardMaskCache.DecodePairs);}
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);if(intrinsicAlphaSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(intrinsicAlphaSamples);if(decodePairs is not null)System.Array.Clear(decodePairs);
            }
            throw;
        }

        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<int> Dimension(string key)
        {
            if (!TryGet(dictionary, key, out var value) || await Resolve(value).ConfigureAwait(false) is not Number { Integer: { } n }
                || n <= 0 || n > int.MaxValue) throw operation.Unsupported("I64-image-profile");
            return (int)n;
        }
    }

    private async ValueTask<(byte[] Samples,byte[]? IntrinsicAlphaSamples,PdfRedactionImageHardMask? HardMask,int BlackHighMask,double[] DecodePairs,bool DecodeWasIgnored,bool Stencil,PdfRedactionImageSoftMask? SoftMask)> AcquireImageRedactionSamples(Reference image,Dictionary parentDictionary,bool asynchronous,bool requireOpaqueBlack)
    {
        var identity=new PdfRedactionSourceIdentity(image.Object,image.Generation);
        if(redactionOperation is not { } operation)throw new InvalidOperationException("Image sample replacement has no active redaction operation.");
        if(redactionImageSamples.TryGetValue(identity,out var prior))
        {
            if(!redactionImageBlackHighMasks.TryGetValue(identity,out int priorBlackHighMask)
                ||!redactionImageDecodePairs.TryGetValue(identity,out var priorDecodePairs)
                ||!redactionImageDecodeWasIgnored.TryGetValue(identity,out bool priorDecodeWasIgnored)
                ||!redactionImageStencil.TryGetValue(identity,out bool priorStencil)
                ||!redactionImageColorKeyMasksBlack.TryGetValue(identity,out bool priorColorKeyMasksBlack))throw operation.Unsupported("I64-image-closure");
            if(requireOpaqueBlack&&priorColorKeyMasksBlack)throw operation.Unsupported("I64-image-mask");
            redactionImageSoftMasks.TryGetValue(identity,out var priorSoftMask);
            redactionImageIntrinsicAlphaSamples.TryGetValue(identity,out var priorIntrinsicAlpha);
            redactionImageHardMasks.TryGetValue(identity,out var priorHardMask);
            return (prior,priorIntrinsicAlpha,priorHardMask,priorBlackHighMask,priorDecodePairs,priorDecodeWasIgnored,priorStencil,priorSoftMask);
        }
        RenderingImageData? data=null;byte[]? samples=null;byte[]? intrinsicAlphaSamples=null;PdfRedactionImageHardMask? hardMask=null;byte[]? hardSamples=null;double[]? hardDecode=null;double[]? decodePairs=null;byte[]? softSamples=null;double[]? softDecode=null;bool colorKeyMasksBlack=false;PdfRedactionImageSoftMask? softMask=null;
        try
        {
            data=await ReadRenderingImageData(image,asynchronous,pixels:true).ConfigureAwait(false);
            int blackHighMask=0;
            if(data.IntrinsicAlpha)
            {
                if(data.Components is not(1 or 3)||data.Precision!=8||data.Interpolate||data.Mask is not{ } alpha
                    ||alpha.Width!=data.Width||alpha.Height!=data.Height||alpha.Components!=1||alpha.Precision!=8
                    ||alpha.Samples.LongLength!=checked((long)data.Width*data.Height))
                    throw operation.Unsupported(data.Components is not(1 or 3)||data.Precision!=8?"I64-image-profile":"I64-image-mask");
            }
            if(data.Stencil)
            {
                if(data.Components!=1||data.Precision!=1||data.IntrinsicAlpha||data.Mask is not null||data.Decode.Length!=2
                    ||data.DecodeWasIgnored||!ImageRedactionStencilDecodePairs(data.Decode))throw operation.Unsupported("I64-image-mask");
            }
            else
            {
                if(data.Components is not(1 or 3 or 4)||data.Precision is not(1 or 2 or 4 or 8 or 16)||data.IntrinsicAlpha&&data.Components is not(1 or 3)
                    ||data.Decode.Length!=2*data.Components)throw operation.Unsupported("I64-image-profile");
                blackHighMask=ImageRedactionBlackHighMask(data.Decode,data.Components,operation);
                colorKeyMasksBlack=ImageRedactionColorKeyMasksBlack(data.ColorKey,data.Components,data.Precision,blackHighMask);
                if(requireOpaqueBlack&&colorKeyMasksBlack)throw operation.Unsupported("I64-image-mask");
                if(data.Mask is {Stencil:true} hardMaskData)
                {
                    if(!TryGet(parentDictionary,"Mask",out var rawHardMask)||rawHardMask is not Reference hardReference
                        ||hardMaskData.Components!=1||hardMaskData.Precision!=1||hardMaskData.Interpolate
                        ||hardMaskData.Width!=data.Width||hardMaskData.Height!=data.Height
                        ||hardMaskData.Samples.LongLength!=checked((long)hardMaskData.RowBytes*data.Height)
                        ||hardMaskData.Decode.Length!=2
                        ||!(hardMaskData.Decode[0]==0&&hardMaskData.Decode[1]==1
                            ||hardMaskData.Decode[0]==1&&hardMaskData.Decode[1]==0))
                        throw operation.Unsupported("I64-image-mask");
                    var maskSource=asynchronous?await ReadImportObjectAsync(hardReference).ConfigureAwait(false):ReadImportObject(hardReference);
                    if(!maskSource.Stream||maskSource.Value is not Dictionary)throw operation.Unsupported("I64-image-mask");
                    long maskCells=checked((long)data.Width*data.Height);
                    if(maskCells>System.Array.MaxLength)throw operation.Limit("MaxImagePixels");
                    ImageOperation().ImageSampleReplacementBytes(maskCells);
                    operation.Reserve(checked(128L+maskCells+hardMaskData.Samples.Length+8L*hardMaskData.Decode.Length));
                    operation.Work(checked(2L*maskCells+hardMaskData.Samples.Length+hardMaskData.Decode.Length));
                    hardSamples=new byte[(int)maskCells];int hardMaskRowBytes=hardMaskData.RowBytes;
                    for(int row=0;row<data.Height;row++)for(int column=0;column<data.Width;column++)
                        hardSamples[row*data.Width+column]=(byte)((hardMaskData.Samples[row*hardMaskRowBytes+column/8]>>(7-column%8))&1);
                    for(int cell=0;cell<hardSamples.Length;cell++)
                    {operation.Work(1);if(hardSamples[cell]>1)throw budget.Malformed(maskSource.Start);}
                    hardDecode=hardMaskData.Decode.ToArray();
                    hardMask=new(new(hardReference.Object,hardReference.Generation),hardMaskData.Width,hardMaskData.Height,
                        hardSamples,hardDecode,hardMaskData.Interpolate);
                    redactionImageHardMasks.Add(identity,hardMask);
                }
                else if(data.Mask is { } mask)
                {
                    bool hasHardMask=TryGet(parentDictionary,"Mask",out var rawHardMask)
                        &&(asynchronous?await ResolveAsyncResourceValue(rawHardMask).ConfigureAwait(false):ResolveTextValue(rawHardMask)) is not Null;
                    if(!TryGet(parentDictionary,"SMask",out var rawSoftMask)
                        ||rawSoftMask is not Reference maskReference
                        ||hasHardMask
                        ||mask.Stencil||mask.Precision!=8||mask.Components!=1||mask.Width!=data.Width||mask.Height!=data.Height
                        ||mask.ColorSpace?.Kind!=PdfRenderColorSpaceKind.DeviceGray||mask.Decode.Length!=2
                        ||!(mask.Decode[0]==0&&mask.Decode[1]==1||mask.Decode[0]==1&&mask.Decode[1]==0)
                        ||mask.Interpolate||mask.IntrinsicAlpha||mask.Matte.Length!=0||mask.Mask is not null)
                        throw operation.Unsupported("I64-image-mask");
                    var maskSource=asynchronous?await ReadImportObjectAsync(maskReference).ConfigureAwait(false):ReadImportObject(maskReference);
                    if(!maskSource.Stream||maskSource.Value is not Dictionary maskDictionary)
                        throw operation.Unsupported("I64-image-mask");
                    await ValidateImageRedactionSoftMaskDictionary(maskDictionary,maskSource.Start,asynchronous).ConfigureAwait(false);
                    ImageOperation().ImageSampleReplacementBytes(mask.Samples.LongLength);
                    operation.Reserve(checked(128L+mask.Samples.Length+16L*mask.Decode.Length));
                    operation.Work(checked(2L*mask.Samples.Length+mask.Decode.Length));
                    softSamples=mask.Samples.ToArray();softDecode=mask.Decode.ToArray();
                    softMask=new(mask.Identity,mask.Width,mask.Height,softSamples,softDecode,mask.Interpolate);
                }
                else if(TryGet(parentDictionary,"SMask",out var rawMask)
                    &&rawMask is not Null)
                    throw operation.Unsupported("I64-image-mask");
            }
            ImageOperation().ImageSampleReplacementBytes(data.Samples.LongLength);
            operation.Reserve(checked(112L+data.Samples.Length+16L*data.Decode.Length));operation.Work(checked(2L*data.Samples.Length+data.Decode.Length));
            samples=data.Samples.ToArray();decodePairs=data.Decode.ToArray();redactionImageSamples.Add(identity,samples);
            redactionImageBlackHighMasks.Add(identity,blackHighMask);redactionImageDecodePairs.Add(identity,decodePairs);
            redactionImageDecodeWasIgnored.Add(identity,data.DecodeWasIgnored);redactionImageStencil.Add(identity,data.Stencil);
            redactionImageColorKeyMasksBlack.Add(identity,colorKeyMasksBlack);
            if(softMask is not null)redactionImageSoftMasks.Add(identity,softMask);
            if(data.IntrinsicAlpha)
            {
                var alpha=data.Mask!.Samples;ImageOperation().ImageSampleReplacementBytes(alpha.LongLength);
                operation.Reserve(checked(64L+alpha.Length));operation.Work(checked(2L*alpha.Length));
                intrinsicAlphaSamples=alpha.ToArray();redactionImageIntrinsicAlphaSamples.Add(identity,intrinsicAlphaSamples);
            }
            return (samples,intrinsicAlphaSamples,hardMask,blackHighMask,decodePairs,data.DecodeWasIgnored,data.Stencil,softMask);
        }
        catch
        {
            redactionImageSamples.Remove(identity);redactionImageBlackHighMasks.Remove(identity);redactionImageDecodePairs.Remove(identity);redactionImageDecodeWasIgnored.Remove(identity);redactionImageStencil.Remove(identity);redactionImageColorKeyMasksBlack.Remove(identity);
            redactionImageSoftMasks.Remove(identity);
            redactionImageIntrinsicAlphaSamples.Remove(identity);
            redactionImageHardMasks.Remove(identity);
            if(samples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
            if(intrinsicAlphaSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(intrinsicAlphaSamples);
            if(hardSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(hardSamples);
            if(hardDecode is not null)System.Array.Clear(hardDecode);
            if(decodePairs is not null)System.Array.Clear(decodePairs);
            if(softSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(softSamples);
            if(softDecode is not null)System.Array.Clear(softDecode);
            throw;
        }
        finally { data?.Dispose(); }

    }

    // Dictionary and encoded are the existing inline reader's exact admitted
    // header and boundary-delimited outer-filter bytes, never an EI search.
    private async ValueTask ObserveImageRedactionInline(Dictionary dictionary, ReadOnlyMemory<byte> encoded,
        ReadOnlyMemory<byte> payload,RenderingImageData data,SourceImageCodecHeader? spec,Reference? program,TextMatrix matrix,
        long origin, long position, int depth, bool asynchronous)
    {
        if (redactionOperation is not { } operation) return;
        RequireImageRedactionSource(program, depth);
        await ValidateImageRedactionDictionary(dictionary, origin, asynchronous).ConfigureAwait(false);
        bool sampleTouches=ImageOperation().ImageSampleReplacementTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        bool stencilTouches=ImageOperation().ImageStencilErasureTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        bool cropTouches=ImageOperation().ImageCropTouches(redactionPage,matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F);
        if(RedactionPatternCellIdentity is not null&&(sampleTouches||stencilTouches||cropTouches))
            throw operation.Unsupported("I64-image-pattern-closure");
        if (data.Components is not (1 or 3 or 4)) throw operation.Unsupported("I64-image-color");
        if(data.Stencil&&sampleTouches)throw operation.Unsupported("I64-image-mask");
        if(stencilTouches&&!data.Stencil)throw operation.Unsupported("I64-image-mask");
        if(data.Stencil&&(TryGet(dictionary,"ColorSpace",out _)||TryGet(dictionary,"Mask",out _)||TryGet(dictionary,"SMask",out _)))
            throw operation.Unsupported("I64-image-mask");
        ImageOperation().ImageEncodedBytes(encoded.Length);
        long length = 0; byte[]? body = null; int offset = 0;
        Emit(text => { operation.Work(text.Length); length = checked(length + text.Length); });
        length = checked(length + encoded.Length);
        if (length > operation.MaximumDecodedBytes || length > System.Array.MaxLength) throw operation.Limit("MaxDecodedBytes");
        operation.Reserve(checked(384L + length)); operation.Work(checked(2L * length));
        body = new byte[(int)length];byte[]? samples=null;double[]? inlineDecodePairs=null;int[]? inlineColorKey=null;int inlineBlackHighMask=0;
        try
        {
            Emit(text => { foreach (char ch in text) body[offset++] = checked((byte)ch); });
            // Both passes use the same typed formatter and payload insertion.
            if (offset != body.Length) throw new InvalidOperationException("Inline redaction extent changed.");
            if(sampleTouches||stencilTouches||cropTouches)
            {
                if(stencilTouches||cropTouches&&data.Stencil)
                {
                    if(data.Precision!=1||data.Components!=1||data.IntrinsicAlpha||data.Mask is not null
                        ||data.Decode.Length!=2||data.DecodeWasIgnored||!ImageRedactionStencilDecodePairs(data.Decode))throw operation.Unsupported("I64-image-mask");
                }
                else
                {
                    if(data.Precision is not(1 or 2 or 4 or 8 or 16)||data.Stencil||data.IntrinsicAlpha||data.Mask is not null
                        ||data.Decode.Length!=2*data.Components)throw operation.Unsupported("I64-image-profile");
                    inlineBlackHighMask=ImageRedactionBlackHighMask(data.Decode,data.Components,operation);
                    if(sampleTouches&&await ImageRedactionColorKeyMasksBlack(dictionary,data.Components,data.Precision,inlineBlackHighMask,asynchronous).ConfigureAwait(false))
                        throw operation.Unsupported("I64-image-mask");
                }
                await DecodeRenderingInline(data,payload,spec,new(program!.Object,program.Generation),origin,pixels:true).ConfigureAwait(false);
                ImageOperation().ImageSampleReplacementBytes(data.Samples.LongLength);
                operation.Reserve(checked(80L+data.Samples.Length+16L*data.Decode.Length));operation.Work(checked(2L*data.Samples.Length+data.Decode.Length));
                samples=data.Samples.ToArray();inlineDecodePairs=data.Decode.ToArray();
                if(data.ColorKey is { } colorKey){operation.Reserve(checked(64L+4L*colorKey.Length));operation.Work(colorKey.Length);inlineColorKey=colorKey.ToArray();}
            }
            var fact = new PdfRedactionImage(null,data.Width,data.Height,data.Components,data.Precision,[],body,samples,data.Interpolate,inlineBlackHighMask,inlineDecodePairs,data.DecodeWasIgnored,data.Stencil&&(stencilTouches||cropTouches),inlineColorKey);
            redactionObserver!(new(redactionPage, program!.Object, program.Generation, position, "BI", [], -1, null,
                new(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F))
                { Image = fact, FormInvocation = redactionFormInvocation });
        }
        catch { System.Array.Clear(body);if(samples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);if(inlineDecodePairs is not null)System.Array.Clear(inlineDecodePairs);if(inlineColorKey is not null)System.Array.Clear(inlineColorKey);throw; }

        void Emit(PdfRedactionTextFragment text)
        {
            text("BI\n");
            foreach (var item in dictionary.Items)
            {
                operation.Work(1);
                if (Matches(item.Key, "Length") || Matches(item.Key, "Subtype") || Matches(item.Key, "Type")) continue;
                Name(item.Key, text); text(" "); Value(item.Value, text, 0); text("\n");
            }
            text("ID\n");
            if (bodyPass()) { encoded.Span.CopyTo(body!.AsSpan(offset)); offset += encoded.Length; }
            text("\nEI\n");
        }
        // During the extent pass no body exists. No raw payload is converted
        // into text and arbitrary 0..255 samples retain their exact byte values.
        bool bodyPass() => body is not null;
        void Name(byte[] bytes, PdfRedactionTextFragment text)
        {
            const string hex = "0123456789ABCDEF"; text("/");
            Span<char> chars = stackalloc char[3];
            foreach (byte b in bytes)
            {
                operation.Work(1); chars[0] = '#'; chars[1] = hex[b >> 4]; chars[2] = hex[b & 15]; text(chars);
            }
            chars.Clear();
        }
        void Value(Value value, PdfRedactionTextFragment text, int nesting)
        {
            operation.Work(1); if (nesting > operation.MaximumDepth) throw operation.Limit("MaxDepth");
            switch (value)
            {
                case Null: text("null"); break;
                case Boolean flag: text(flag.IsTrue ? "true" : "false"); break;
                case Number number:
                    Span<char> digits = stackalloc char[384];
                    try { int count = NavigationNumberData.Format(number.Real, digits, operation.Work); text(digits[..count]); }
                    finally { digits.Clear(); }
                    break;
                case Name name: Name(name.Bytes, text); break;
                case Array array:
                    text("["); foreach (var item in array.Items) { Value(item, text, nesting + 1); text(" "); } text("]"); break;
                case Dictionary map:
                    text("<<"); foreach (var item in map.Items) { Name(item.Key, text); text(" "); Value(item.Value, text, nesting + 1); text(" "); } text(">>"); break;
                default: throw operation.Unsupported("I64-image-profile");
            }
        }
    }

    private static int ImageRedactionBlackHighMask(double[] decode,int components,IPdfRedactionOperation operation)
    {
        if(decode.Length!=2*components)throw operation.Unsupported("I64-image-profile");
        int highMask=0;
        for(int i=0;i<components;i++)
        {
            operation.Work(1);
            double target=components==4&&i==3?1:0,low=decode[2*i],high=decode[2*i+1];
            if(!double.IsFinite(low)||!double.IsFinite(high))throw operation.Unsupported("I64-image-profile");
            if(low==target)continue;
            if(high==target){highMask|=1<<i;continue;}
            throw operation.Unsupported("I64-image-profile");
        }
        return highMask;
    }

    private static bool ImageRedactionStencilDecodePairs(double[] decode)
        =>decode.Length==2&&(decode[0]==0&&decode[1]==1||decode[0]==1&&decode[1]==0);

    private static bool ImageRedactionColorKeyMasksBlack(int[] ranges,int components,int precision,int blackHighMask)
    {
        if(ranges.Length==0)return false;
        if(ranges.Length!=2*components)throw new InvalidOperationException("Admitted image color-key range extent changed.");
        int maximum=(1<<precision)-1;
        for(int component=0;component<components;component++)
        {
            int black=((blackHighMask>>component)&1)!=0?maximum:0;
            if(black<ranges[2*component]||black>ranges[2*component+1])return false;
        }
        return true;
    }

    private async ValueTask<bool> ImageRedactionColorKeyMasksBlack(Dictionary dictionary,int components,int precision,
        int blackHighMask,bool asynchronous)
    {
        if(!TryGet(dictionary,"Mask",out var rawMask))return false;
        var value=asynchronous?await ResolveAsyncResourceValue(rawMask).ConfigureAwait(false):ResolveTextValue(rawMask);
        if(value is not Array ranges)return false;
        var operation=redactionOperation!;int maximum=(1<<precision)-1;
        for(int component=0;component<components;component++)
        {
            operation.Work(2);
            var lowRaw=asynchronous?await ResolveAsyncResourceValue(ranges.Items[2*component]).ConfigureAwait(false):ResolveTextValue(ranges.Items[2*component]);
            var highRaw=asynchronous?await ResolveAsyncResourceValue(ranges.Items[2*component+1]).ConfigureAwait(false):ResolveTextValue(ranges.Items[2*component+1]);
            if(lowRaw is not Number{Integer:>=0} low||highRaw is not Number{Integer:>=0} high)
                throw operation.Unsupported("I64-image-mask");
            int black=((blackHighMask>>component)&1)!=0?maximum:0;
            if(black<low.Integer||black>high.Integer)return false;
        }
        return true;
    }

    private async ValueTask<bool> ImageRedactionStencil(Dictionary dictionary,bool asynchronous,long origin)
    {
        if(!TryGet(dictionary,"ImageMask",out var raw))return false;
        var value=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
        if(value is Boolean flag)
        {
            if(flag.IsTrue&&(TryGet(dictionary,"Mask",out _)||TryGet(dictionary,"SMask",out _)))throw budget.Malformed(origin);
            return flag.IsTrue;
        }
        throw budget.Malformed(origin);
    }

    private IPdfImageRedactionOperation ImageOperation()
        => redactionOperation as IPdfImageRedactionOperation ?? throw redactionOperation!.Unsupported("I63-image-required");
    private PdfException ImageRedactionUnsupported(string reason)
    {
        _ = ImageOperation();
        return redactionOperation!.Unsupported(reason);
    }
    private void RequireImageRedactionSource(Reference? program, int depth)
    {
        var operation = redactionOperation!;
        if (program is null || depth > 0 && redactionFormInvocation is null || currentTransparencyResource is not null)
            throw operation.Unsupported("I64-image-profile");
    }
    private async ValueTask ValidateImageRedactionDictionary(Dictionary dictionary, long origin, bool asynchronous)
    {
        var operation = redactionOperation!;
        foreach (var item in dictionary.Items)
        {
            operation.Work(1);
            if(Matches(item.Key,"SMask"))
            {
                if(item.Value is Null)continue;
                if(item.Value is not Reference softReference)throw operation.Unsupported("I64-image-mask");
                var soft=asynchronous?await ReadImportObjectAsync(softReference).ConfigureAwait(false):ReadImportObject(softReference);
                if(!soft.Stream||soft.Value is not Dictionary softDictionary)throw operation.Unsupported("I64-image-mask");
                await ValidateImageRedactionSoftMaskDictionary(softDictionary,soft.Start,asynchronous).ConfigureAwait(false);
                continue;
            }
            if(Matches(item.Key,"Mask")&&item.Value is Reference hardMaskReference)
            {
                var referenced=asynchronous?await ReadImportObjectAsync(hardMaskReference).ConfigureAwait(false):ReadImportObject(hardMaskReference);
                if(!referenced.Stream&&referenced.Value is Array ranges)
                {await ValidateImageRedactionColorKey(dictionary,ranges,origin,asynchronous).ConfigureAwait(false);continue;}
                if(TryGet(dictionary,"SMask",out var rawSoftMask)&&rawSoftMask is not Null)
                    throw operation.Unsupported("I64-image-mask");
                await ValidateImageRedactionHardMask(hardMaskReference,origin,asynchronous).ConfigureAwait(false);
                continue;
            }
            if (Matches(item.Key, "Length") || Matches(item.Key, "Type") || Matches(item.Key, "Subtype")
                || Matches(item.Key, "Width") || Matches(item.Key, "Height") || Matches(item.Key, "BitsPerComponent")
                || Matches(item.Key, "ColorSpace") || Matches(item.Key, "Decode") || Matches(item.Key, "Interpolate")
                || Matches(item.Key, "Intent") || Matches(item.Key, "Filter") || Matches(item.Key, "DecodeParms")) continue;
            var value = asynchronous ? await ResolveAsyncResourceValue(item.Value).ConfigureAwait(false) : ResolveTextValue(item.Value);
            if (Matches(item.Key, "ImageMask") && value is Boolean) continue;
            if (Matches(item.Key, "SMaskInData") && value is Number { Integer: 0 or 1 }) continue;
            if (Matches(item.Key, "Mask") && value is Array)
            { await ValidateImageRedactionColorKey(dictionary, value, origin, asynchronous).ConfigureAwait(false); continue; }
            if (value is Null && (Matches(item.Key, "Mask") || Matches(item.Key, "SMask") || Matches(item.Key, "Matte") || Matches(item.Key, "OC"))) continue;
            throw operation.Unsupported(Matches(item.Key, "Mask") || Matches(item.Key, "SMask") || Matches(item.Key, "Matte")
                || Matches(item.Key, "SMaskInData") || Matches(item.Key, "ImageMask") ? "I64-image-mask" : "I64-image-closure");
        }
    }

    private async ValueTask<PdfRedactionSourceIdentity?> ImageRedactionHardMaskIdentity(Dictionary dictionary,bool asynchronous)
    {
        if(!TryGet(dictionary,"Mask",out var value)||value is not Reference reference)return null;
        var source=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
        if(!source.Stream||source.Value is not Dictionary)return null;
        await ValidateImageRedactionHardMask(reference,0,asynchronous).ConfigureAwait(false);
        return new(reference.Object,reference.Generation);
    }

    private async ValueTask ValidateImageRedactionHardMaskEditProfile(Dictionary parent,PdfRedactionSourceIdentity maskIdentity,
        int width,int height,int components,int precision,bool stencil,bool asynchronous,long origin)
    {
        var operation=redactionOperation!;
        if(stencil||components is not(1 or 3 or 4)||precision!=8)throw operation.Unsupported("I64-image-profile");
        string colorName=components==1?"DeviceGray":components==3?"DeviceRGB":"DeviceCMYK";
        if(!TryGet(parent,"ColorSpace",out var rawColor)||rawColor is not Name color
            ||!Matches(color.Bytes,colorName))throw operation.Unsupported("I64-image-profile");
        if(!TryGet(parent,"Mask",out var rawMask)||rawMask is not Reference maskReference
            ||maskReference.Object!=maskIdentity.Object||maskReference.Generation!=maskIdentity.Generation)
            throw operation.Unsupported("I64-image-mask");
        if(TryGet(parent,"SMask",out var rawSoftMask)
            &&(asynchronous?await ResolveAsyncResourceValue(rawSoftMask).ConfigureAwait(false):ResolveTextValue(rawSoftMask)) is not Null
            ||TryGet(parent,"Matte",out var rawMatte)
            &&(asynchronous?await ResolveAsyncResourceValue(rawMatte).ConfigureAwait(false):ResolveTextValue(rawMatte)) is not Null)
            throw operation.Unsupported("I64-image-mask");
        if(TryGet(parent,"SMaskInData",out var rawAlpha))
        {
            var alpha=asynchronous?await ResolveAsyncResourceValue(rawAlpha).ConfigureAwait(false):ResolveTextValue(rawAlpha);
            if(alpha is not Number{Integer:0})throw operation.Unsupported("I64-image-mask");
        }
        if(TryGet(parent,"Interpolate",out var rawInterpolate)
            &&(asynchronous?await ResolveAsyncResourceValue(rawInterpolate).ConfigureAwait(false):ResolveTextValue(rawInterpolate))
                is not Boolean{IsTrue:false})throw operation.Unsupported("I64-image-mask");
        if(TryGet(parent,"Decode",out var rawDecode))
        {
            var decode=asynchronous?await ResolveAsyncResourceValue(rawDecode).ConfigureAwait(false):ResolveTextValue(rawDecode);
            if(decode is not Array values||values.Items.Count!=2*components)throw operation.Unsupported("I64-image-mask");
            for(int component=0;component<components;component++)
            {
                var low=asynchronous?await ResolveAsyncResourceValue(values.Items[2*component]).ConfigureAwait(false):ResolveTextValue(values.Items[2*component]);
                var high=asynchronous?await ResolveAsyncResourceValue(values.Items[2*component+1]).ConfigureAwait(false):ResolveTextValue(values.Items[2*component+1]);
                if(low is not Number{Real:0}||high is not Number{Real:1})throw operation.Unsupported("I64-image-profile");
            }
        }
        var parentSourceFilter=await GeneralSampledFilter(parent,origin,asynchronous).ConfigureAwait(false);
        if(parentSourceFilter.TerminalCodec)throw operation.Unsupported("I64-image-codec");
        var maskSource=asynchronous?await ReadImportObjectAsync(maskReference).ConfigureAwait(false):ReadImportObject(maskReference);
        if(!maskSource.Stream||maskSource.Value is not Dictionary maskDictionary)throw operation.Unsupported("I64-image-mask");
        int maskWidth=await MaskDimension("Width").ConfigureAwait(false),maskHeight=await MaskDimension("Height").ConfigureAwait(false);
        if(maskWidth!=width||maskHeight!=height)throw operation.Unsupported("I64-image-profile");
        if(TryGet(maskDictionary,"Interpolate",out var rawMaskInterpolate)
            &&(asynchronous?await ResolveAsyncResourceValue(rawMaskInterpolate).ConfigureAwait(false):ResolveTextValue(rawMaskInterpolate))
                is not Boolean{IsTrue:false})throw operation.Unsupported("I64-image-mask");
        var maskSourceFilter=await GeneralSampledFilter(maskDictionary,maskSource.Start,asynchronous).ConfigureAwait(false);
        if(maskSourceFilter.TerminalCodec)throw operation.Unsupported("I64-image-codec");
        ImageOperation().AdmitImage(maskWidth,maskHeight,1,1,maskSource.Length);
        if(width<=0||height<=0)throw operation.Unsupported("I64-image-profile");

        async ValueTask<int> MaskDimension(string key)
        {
            if(!TryGet(maskDictionary,key,out var raw))throw operation.Unsupported("I64-image-mask");
            var value=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
            if(value is not Number{Integer:>0 and <=int.MaxValue} dimension)throw operation.Unsupported("I64-image-mask");
            return (int)dimension.Integer!.Value;
        }
    }

    private async ValueTask ValidateImageRedactionHardMask(Reference reference,long origin,bool asynchronous)
    {
        var operation=redactionOperation!;
        var source=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
        if(!source.Stream||source.Value is not Dictionary dictionary)throw operation.Unsupported("I64-image-mask");
        if(!await ImageRedactionStencil(dictionary,asynchronous,origin).ConfigureAwait(false)
            ||TryGet(dictionary,"ColorSpace",out _))throw operation.Unsupported("I64-image-mask");
        if(TryGet(dictionary,"BitsPerComponent",out var rawBits))
        {
            var bits=asynchronous?await ResolveAsyncResourceValue(rawBits).ConfigureAwait(false):ResolveTextValue(rawBits);
            if(bits is not Number{Integer:1})throw operation.Unsupported("I64-image-mask");
        }
        if(TryGet(dictionary,"Decode",out var rawDecode))
        {
            var decode=asynchronous?await ResolveAsyncResourceValue(rawDecode).ConfigureAwait(false):ResolveTextValue(rawDecode);
            if(decode is not Array{Items.Count:2} pairs)throw operation.Unsupported("I64-image-mask");
            var low=asynchronous?await ResolveAsyncResourceValue(pairs.Items[0]).ConfigureAwait(false):ResolveTextValue(pairs.Items[0]);
            var high=asynchronous?await ResolveAsyncResourceValue(pairs.Items[1]).ConfigureAwait(false):ResolveTextValue(pairs.Items[1]);
            if(low is not Number lo||high is not Number hi||!double.IsFinite(lo.Real)||!double.IsFinite(hi.Real)
                ||!(lo.Real==0&&hi.Real==1||lo.Real==1&&hi.Real==0))throw operation.Unsupported("I64-image-mask");
        }
        foreach(var item in dictionary.Items)
        {
            operation.Work(1);
            if(Matches(item.Key,"Length")||Matches(item.Key,"Type")||Matches(item.Key,"Subtype")
                ||Matches(item.Key,"Width")||Matches(item.Key,"Height")||Matches(item.Key,"BitsPerComponent")
                ||Matches(item.Key,"ImageMask")||Matches(item.Key,"Decode")||Matches(item.Key,"Interpolate")
                ||Matches(item.Key,"Intent")||Matches(item.Key,"Filter")||Matches(item.Key,"DecodeParms"))continue;
            throw operation.Unsupported("I64-image-mask");
        }
        if(!TryGet(dictionary,"Width",out var rawWidth)||!TryGet(dictionary,"Height",out var rawHeight))
            throw operation.Unsupported("I64-image-mask");
        var width=asynchronous?await ResolveAsyncResourceValue(rawWidth).ConfigureAwait(false):ResolveTextValue(rawWidth);
        var height=asynchronous?await ResolveAsyncResourceValue(rawHeight).ConfigureAwait(false):ResolveTextValue(rawHeight);
        if(width is not Number{Integer:>0 and <=int.MaxValue}||height is not Number{Integer:>0 and <=int.MaxValue})
            throw operation.Unsupported("I64-image-mask");
    }

    private ValueTask ValidateImageRedactionSoftMaskDictionary(Dictionary dictionary,long origin,bool asynchronous)
    {
        var operation=redactionOperation!;
        foreach(var item in dictionary.Items)
        {
            operation.Work(1);
            if(Matches(item.Key,"Length")||Matches(item.Key,"Type")||Matches(item.Key,"Subtype")
                ||Matches(item.Key,"Width")||Matches(item.Key,"Height")||Matches(item.Key,"BitsPerComponent")
                ||Matches(item.Key,"ColorSpace")||Matches(item.Key,"Decode")||Matches(item.Key,"Interpolate")
                ||Matches(item.Key,"Filter")||Matches(item.Key,"DecodeParms"))continue;
            throw operation.Unsupported("I64-image-mask");
        }
        return ValueTask.CompletedTask;
    }

    private async ValueTask ValidateImageRedactionColorKey(Dictionary dictionary, Value mask, long origin, bool asynchronous)
    {
        var operation = redactionOperation!;
        if (mask is not Array ranges || !TryGet(dictionary, "ColorSpace", out var rawColor))
            throw operation.Unsupported("I64-image-mask");
        var color = asynchronous ? await ResolveAsyncResourceValue(rawColor).ConfigureAwait(false) : ResolveTextValue(rawColor);
        int components = color is Name name && Matches(name.Bytes, "DeviceGray") ? 1
            : color is Name rgb && Matches(rgb.Bytes, "DeviceRGB") ? 3
            : color is Name cmyk && Matches(cmyk.Bytes, "DeviceCMYK") ? 4 : 0;
        if (components == 0 || !TryGet(dictionary, "BitsPerComponent", out var rawBits))
            throw operation.Unsupported("I64-image-mask");
        var bits = asynchronous ? await ResolveAsyncResourceValue(rawBits).ConfigureAwait(false) : ResolveTextValue(rawBits);
        if (bits is not Number { Integer: 1 or 2 or 4 or 8 or 16 } precision || ranges.Items.Count != 2 * components)
            throw operation.Unsupported("I64-image-mask");
        int maximum = (1 << (int)precision.Integer!.Value) - 1;
        int low = 0;
        for (int i = 0; i < ranges.Items.Count; i++)
        {
            operation.Work(1);
            var item = asynchronous ? await ResolveAsyncResourceValue(ranges.Items[i]).ConfigureAwait(false) : ResolveTextValue(ranges.Items[i]);
            if (item is not Number { Integer: >= 0 } number || number.Integer > maximum || i % 2 == 1 && number.Integer < low)
                throw operation.Unsupported("I64-image-mask");
            low = (int)number.Integer!.Value;
        }
    }
}

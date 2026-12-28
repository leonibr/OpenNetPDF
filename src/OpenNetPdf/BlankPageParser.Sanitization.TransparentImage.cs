namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationTransparentImagePageProgram =
        "q 1 0 0 1 72 72 cm /Im Do Q"u8.ToArray();
    private bool AdmitSanitizationTransparentImage(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference contentReference
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Im", out var rawImage) || rawImage is not Reference imageReference)
            return false;

        var image = ReadImportObject(imageReference);
        if (!image.Stream || image.Value is not Dictionary imageDictionary) return false;
        bool hasSoftMask = TryGet(imageDictionary, "SMask", out var rawSoftMask);
        bool hasColorKeyMask = TryGet(imageDictionary, "Mask", out var rawColorKeyMask);
        if (!hasSoftMask && !hasColorKeyMask) return false;
        if (hasSoftMask == hasColorKeyMask) throw UnsupportedSanitizationTransparentImage();
        budget.Work(imageDictionary.Items.Count, image.Start);
        var content = ReadImportObject(contentReference);
        if (!content.Stream || content.Value is not Dictionary contentDictionary)
            throw UnsupportedSanitizationTransparentImage();
        budget.Work(contentDictionary.Items.Count, content.Start);
        if (contentDictionary.Items.Count != 1
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: 27 }
            || !SanitizationStreamBodyMatches(content.Start, content.Length, sanitizationTransparentImagePageProgram))
            throw UnsupportedSanitizationTransparentImage();

        budget.Work(page.Items.Count + resources.Items.Count + xObjects.Items.Count, content.Start);
        if (depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == imageReference || contentReference == pageParent || imageReference == pageParent)
            throw UnsupportedSanitizationTransparentImage();

        if (!TryGet(imageDictionary, "Width", out var imageWidthValue)
            || imageWidthValue is not Number { Integer: > 0 }
            || !TryGet(imageDictionary, "Height", out var imageHeightValue)
            || imageHeightValue is not Number { Integer: > 0 })
            throw UnsupportedSanitizationTransparentImage();
        long imageWidth = ((Number)imageWidthValue).Integer!.Value;
        long imageHeight = ((Number)imageHeightValue).Integer!.Value;
        if (!TryGet(imageDictionary, "ColorSpace", out var rawImageColorSpace)
            || rawImageColorSpace is not Name imageColorSpace)
            throw UnsupportedSanitizationTransparentImage();
        int imageComponents = SanitizationTransparentImageComponentCount(imageColorSpace);
        if (imageComponents == 0) throw UnsupportedSanitizationTransparentImage();
        SanitizationTransparentImagePixelCount(imageWidth, imageHeight, image.Start);
        if (!TryGet(imageDictionary, "BitsPerComponent", out var rawImageBits)
            || rawImageBits is not Number imageBitsNumber)
            throw UnsupportedSanitizationTransparentImage();
        long imageBitsValue = imageBitsNumber.Integer.GetValueOrDefault();
        if (imageBitsValue != 1 && imageBitsValue != 2 && imageBitsValue != 4 && imageBitsValue != 8 && imageBitsValue != 16)
            throw UnsupportedSanitizationTransparentImage();
        long imageRowBits = imageWidth * imageComponents * imageBitsValue;
        long imageRowBytes = (imageRowBits + 7) / 8;
        long imageBytes = SanitizationTransparentImageStreamByteLength(imageRowBytes, imageHeight, image.Start);
        bool hasImageFilter = TryGet(imageDictionary, "Filter", out var rawImageFilter);
        bool filterArrayForm = hasImageFilter && rawImageFilter is Array;
        Name? imageFilterName = null;
        bool supportedFilter = hasImageFilter && (!filterArrayForm || hasColorKeyMask)
            && SanitizationTransparentImageTryGetSingleFilterName(rawImageFilter, image.Start, out imageFilterName);
        bool flateImage = supportedFilter && Matches(imageFilterName!.Bytes, "FlateDecode");
        bool asciiHexImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "ASCIIHexDecode");
        bool ascii85Image = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "ASCII85Decode");
        bool runLengthImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "RunLengthDecode");
        bool lzwImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "LZWDecode");
        if (hasImageFilter && !flateImage && !asciiHexImage && !ascii85Image && !runLengthImage && !lzwImage) throw UnsupportedSanitizationTransparentImage();
        bool hasImageDecodeParameters = TryGet(imageDictionary, "DecodeParms", out var rawImageDecodeParameters);
        if (hasImageDecodeParameters)
        {
            if (!SanitizationTransparentImageTryGetDecodeParameters(rawImageDecodeParameters,
                    filterArrayForm, image.Start, out var imageDecodeParameters))
                throw UnsupportedSanitizationTransparentImage();
            budget.Work(imageDecodeParameters.Items.Count, image.Start);
            bool flatePredictorOne = flateImage && imageDecodeParameters.Items.Count == 1
                && TryGet(imageDecodeParameters, "Predictor", out var rawImagePredictor)
                && rawImagePredictor is Number { Integer: 1 };
            bool lzwEarlyChangeSupported = lzwImage && imageDecodeParameters.Items.Count == 1
                && TryGet(imageDecodeParameters, "EarlyChange", out var rawEarlyChange)
                && rawEarlyChange is Number { Integer: 0 or 1 };
            if (!flatePredictorOne && !lzwEarlyChangeSupported)
                throw UnsupportedSanitizationTransparentImage();
        }
        long primarySampleLimit = flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage
            ? budget.Limits.MaxImageDecodedBytes : budget.Limits.MaxImageEncodedBytes;
        if (imageBytes > primarySampleLimit)
            throw budget.Limit(flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage ? "MaxImageDecodedBytes" : "MaxImageEncodedBytes", image.Start);
        if (imageDictionary.Items.Count != 8 + (hasImageFilter ? 1 : 0) + (hasImageDecodeParameters ? 1 : 0)
            || !TryGet(imageDictionary, "Type", out var imageTypeValue)
            || imageTypeValue is not Name imageType || !Matches(imageType.Bytes, "XObject")
            || !TryGet(imageDictionary, "Subtype", out var imageSubtypeValue)
            || imageSubtypeValue is not Name imageSubtype || !Matches(imageSubtype.Bytes, "Image")
            || !TryGet(imageDictionary, "Length", out var imageLength)
            || imageLength is not Number { Integer: var imageLengthValue } || imageLengthValue != image.Length
            || image.Length > budget.Limits.MaxImageEncodedBytes
            || (!flateImage && !asciiHexImage && !ascii85Image && !runLengthImage && !lzwImage && image.Length != imageBytes))
            throw UnsupportedSanitizationTransparentImage();

        if (hasColorKeyMask)
        {
            if (rawColorKeyMask is not Array colorKeyMask
                || colorKeyMask.Items.Count != imageComponents * 2)
                throw UnsupportedSanitizationTransparentImage();
            budget.Work(colorKeyMask.Items.Count, image.Start);
            long maximumColorKeySample = (1L << (int)imageBitsValue) - 1;
            bool fullRange = true;
            for (int i = 0; i < colorKeyMask.Items.Count; i += 2)
            {
                if (colorKeyMask.Items[i] is not Number { Integer: long minimum }
                    || colorKeyMask.Items[i + 1] is not Number { Integer: long maximum }
                    || minimum < 0 || maximum < minimum || maximum > maximumColorKeySample)
                    throw UnsupportedSanitizationTransparentImage();
                if (minimum != 0 || maximum != maximumColorKeySample) fullRange = false;
            }
            if (!fullRange)
            {
                bool samplesMatch = flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage
                    ? SanitizationTransparentImageFilteredColorKeySamplesAre(imageReference, image.Start,
                        imageRowBytes, imageWidth, imageHeight, imageComponents, (int)imageBitsValue, colorKeyMask)
                    : !hasImageFilter && !hasImageDecodeParameters
                        && SanitizationTransparentImageColorKeySamplesAre(image.Start, imageRowBytes,
                            imageWidth, imageHeight, imageComponents, (int)imageBitsValue, colorKeyMask);
                if (!samplesMatch) throw UnsupportedSanitizationTransparentImage();
            }
            CaptureSanitizationTransparentImage(contentReference, imageReference, null);
            return true;
        }

        if (rawSoftMask is not Reference maskReference)
            throw UnsupportedSanitizationTransparentImage();

        if (maskReference == contentReference || maskReference == imageReference || maskReference == pageParent)
            throw UnsupportedSanitizationTransparentImage();
        var mask = ReadImportObject(maskReference);
        if (!mask.Stream || mask.Value is not Dictionary maskDictionary)
            throw UnsupportedSanitizationTransparentImage();
        budget.Work(maskDictionary.Items.Count, mask.Start);
        if (!SanitizationTransparentImageMatteIsValid(maskDictionary, imageComponents, mask.Start,
                out var hasMaskMatte))
            throw UnsupportedSanitizationTransparentImage();
        var hasMaskDecode = TryGet(maskDictionary, "Decode", out var rawMaskDecode);
        bool constantZeroMaskDecode = false;
        if (hasMaskDecode)
        {
            budget.Work(2, mask.Start);
            if (rawMaskDecode is not Array { Items.Count: 2 } maskDecode)
                throw UnsupportedSanitizationTransparentImage();
            constantZeroMaskDecode = maskDecode.Items[0] is Number { Value: 0 }
                && maskDecode.Items[1] is Number { Value: 0 };
            bool invertedMaskDecode = maskDecode.Items[0] is Number { Integer: 1 }
                && maskDecode.Items[1] is Number { Integer: 0 };
            if (!constantZeroMaskDecode && !invertedMaskDecode)
                throw UnsupportedSanitizationTransparentImage();
        }
        if (!TryGet(maskDictionary, "BitsPerComponent", out var rawMaskBits)
            || rawMaskBits is not Number maskBitsNumber)
            throw UnsupportedSanitizationTransparentImage();
        long maskBitsValue = maskBitsNumber.Integer.GetValueOrDefault();
        if (maskBitsValue != 1 && maskBitsValue != 2 && maskBitsValue != 4 && maskBitsValue != 8 && maskBitsValue != 16)
            throw UnsupportedSanitizationTransparentImage();
        int maskBitsPerComponent = (int)maskBitsValue;
        long maskRowBits = imageWidth * maskBitsPerComponent;
        long maskRowBytes = (maskRowBits + 7) / 8;
        long maskByteLength = SanitizationTransparentImageMaskByteLength(maskRowBytes, imageHeight, mask.Start);
        bool hasMaskFilter = TryGet(maskDictionary, "Filter", out var rawMaskFilter);
        Name? maskFilterName = null;
        bool singleMaskFilter = hasMaskFilter
            && SanitizationTransparentImageTryGetSingleFilterName(rawMaskFilter, mask.Start, out maskFilterName);
        bool flateMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "FlateDecode");
        bool asciiHexMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "ASCIIHexDecode");
        bool ascii85Mask = singleMaskFilter && Matches(maskFilterName!.Bytes, "ASCII85Decode");
        bool runLengthMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "RunLengthDecode");
        bool lzwMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "LZWDecode");
        bool filteredMask = flateMask || asciiHexMask || ascii85Mask || runLengthMask || lzwMask;
        if (hasMaskFilter && !filteredMask) throw UnsupportedSanitizationTransparentImage();
        bool hasMaskDecodeParameters = TryGet(maskDictionary, "DecodeParms", out var rawMaskDecodeParameters);
        if (hasMaskDecodeParameters)
        {
            bool flatePredictorOne = false;
            bool lzwEarlyChange = false;
            if (rawMaskDecodeParameters is Dictionary maskDecodeParameters)
            {
                budget.Work(maskDecodeParameters.Items.Count, mask.Start);
                flatePredictorOne = flateMask && maskDecodeParameters.Items.Count == 1
                    && TryGet(maskDecodeParameters, "Predictor", out var rawMaskPredictor)
                    && rawMaskPredictor is Number { Integer: 1 };
                lzwEarlyChange = lzwMask && SanitizationTransparentImageHasLzwEarlyChange(maskDecodeParameters);
            }
            else if ((flateMask || lzwMask) && rawMaskDecodeParameters is Array { Items.Count: 1 } maskParameterArray
                && maskParameterArray.Items[0] is Dictionary maskArrayParameters)
            {
                budget.Work(maskParameterArray.Items.Count + maskArrayParameters.Items.Count, mask.Start);
                flatePredictorOne = flateMask && maskArrayParameters.Items.Count == 1
                    && TryGet(maskArrayParameters, "Predictor", out var rawArrayPredictor)
                    && rawArrayPredictor is Number { Integer: 1 };
                lzwEarlyChange = lzwMask && SanitizationTransparentImageHasLzwEarlyChange(maskArrayParameters);
            }
            else throw UnsupportedSanitizationTransparentImage();
            if (!flatePredictorOne && !lzwEarlyChange)
                throw UnsupportedSanitizationTransparentImage();
        }
        if (maskDictionary.Items.Count != (hasMaskDecode ? 8 : 7) + (hasMaskFilter ? 1 : 0)
            + (hasMaskDecodeParameters ? 1 : 0) + (hasMaskMatte ? 1 : 0)
            || !TryGet(maskDictionary, "Type", out var maskTypeValue)
            || maskTypeValue is not Name maskType || !Matches(maskType.Bytes, "XObject")
            || !TryGet(maskDictionary, "Subtype", out var maskSubtypeValue)
            || maskSubtypeValue is not Name maskSubtype || !Matches(maskSubtype.Bytes, "Image")
            || !TryGet(maskDictionary, "Width", out var maskWidth)
            || maskWidth is not Number { Integer: var maskWidthValue } || maskWidthValue != imageWidth
            || !TryGet(maskDictionary, "Height", out var maskHeight)
            || maskHeight is not Number { Integer: var maskHeightValue } || maskHeightValue != imageHeight
            || !TryGet(maskDictionary, "ColorSpace", out var maskColor)
            || maskColor is not Name maskColorName || !Matches(maskColorName.Bytes, "DeviceGray")
            || !TryGet(maskDictionary, "Length", out var maskLength)
            || maskLength is not Number { Integer: var maskLengthValue } || maskLengthValue != mask.Length
            || (!filteredMask && mask.Length != maskByteLength)
            || mask.Length > budget.Limits.MaxImageEncodedBytes - image.Length)
            throw UnsupportedSanitizationTransparentImage();

        if (filteredMask)
        {
            if (maskByteLength > budget.Limits.MaxImageDecodedBytes)
                throw budget.Limit("MaxImageDecodedBytes", mask.Start);
            if (!SanitizationTransparentImageFilteredMaskSamplesAre(maskReference, mask.Start,
                maskRowBits, maskRowBytes, imageHeight, hasMaskDecode, !constantZeroMaskDecode))
                throw UnsupportedSanitizationTransparentImage();
        }
        else if (!constantZeroMaskDecode && !SanitizationTransparentImageMaskSamplesAre(mask.Start,
            maskRowBits, maskRowBytes, imageHeight, hasMaskDecode))
            throw UnsupportedSanitizationTransparentImage();

        CaptureSanitizationTransparentImage(contentReference, imageReference, maskReference);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationTransparentImageAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || pageIndex != 0 || importSelection is not { Length: 1 }
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference contentReference
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "XObject", out var rawXObjects)
            || rawXObjects is not Dictionary xObjects || xObjects.Items.Count != 1
            || !TryGet(xObjects, "Im", out var rawImage) || rawImage is not Reference imageReference)
            return false;

        var image = await ReadImportObjectAsync(imageReference).ConfigureAwait(false);
        if (!image.Stream || image.Value is not Dictionary imageDictionary) return false;
        bool hasSoftMask = TryGet(imageDictionary, "SMask", out var rawSoftMask);
        bool hasColorKeyMask = TryGet(imageDictionary, "Mask", out var rawColorKeyMask);
        if (!hasSoftMask && !hasColorKeyMask) return false;
        if (hasSoftMask == hasColorKeyMask) throw UnsupportedSanitizationTransparentImage();
        budget.Work(imageDictionary.Items.Count, image.Start);
        var content = await ReadImportObjectAsync(contentReference).ConfigureAwait(false);
        if (!content.Stream || content.Value is not Dictionary contentDictionary)
            throw UnsupportedSanitizationTransparentImage();
        budget.Work(contentDictionary.Items.Count, content.Start);
        if (contentDictionary.Items.Count != 1
            || !TryGet(contentDictionary, "Length", out var contentLength)
            || contentLength is not Number { Integer: 27 }
            || !await SanitizationStreamBodyMatchesAsync(content.Start, content.Length,
                sanitizationTransparentImagePageProgram).ConfigureAwait(false))
            throw UnsupportedSanitizationTransparentImage();

        budget.Work(page.Items.Count + resources.Items.Count + xObjects.Items.Count, content.Start);
        if (depth != 1 || parent is null || parent.Parent is not null || page.Items.Count != 5
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || contentReference == imageReference || contentReference == pageParent || imageReference == pageParent)
            throw UnsupportedSanitizationTransparentImage();

        if (!TryGet(imageDictionary, "Width", out var imageWidthValue)
            || imageWidthValue is not Number { Integer: > 0 }
            || !TryGet(imageDictionary, "Height", out var imageHeightValue)
            || imageHeightValue is not Number { Integer: > 0 })
            throw UnsupportedSanitizationTransparentImage();
        long imageWidth = ((Number)imageWidthValue).Integer!.Value;
        long imageHeight = ((Number)imageHeightValue).Integer!.Value;
        if (!TryGet(imageDictionary, "ColorSpace", out var rawImageColorSpace)
            || rawImageColorSpace is not Name imageColorSpace)
            throw UnsupportedSanitizationTransparentImage();
        int imageComponents = SanitizationTransparentImageComponentCount(imageColorSpace);
        if (imageComponents == 0) throw UnsupportedSanitizationTransparentImage();
        SanitizationTransparentImagePixelCount(imageWidth, imageHeight, image.Start);
        if (!TryGet(imageDictionary, "BitsPerComponent", out var rawImageBits)
            || rawImageBits is not Number imageBitsNumber)
            throw UnsupportedSanitizationTransparentImage();
        long imageBitsValue = imageBitsNumber.Integer.GetValueOrDefault();
        if (imageBitsValue != 1 && imageBitsValue != 2 && imageBitsValue != 4 && imageBitsValue != 8 && imageBitsValue != 16)
            throw UnsupportedSanitizationTransparentImage();
        long imageRowBits = imageWidth * imageComponents * imageBitsValue;
        long imageRowBytes = (imageRowBits + 7) / 8;
        long imageBytes = SanitizationTransparentImageStreamByteLength(imageRowBytes, imageHeight, image.Start);
        bool hasImageFilter = TryGet(imageDictionary, "Filter", out var rawImageFilter);
        bool filterArrayForm = hasImageFilter && rawImageFilter is Array;
        Name? imageFilterName = null;
        bool supportedFilter = hasImageFilter && (!filterArrayForm || hasColorKeyMask)
            && SanitizationTransparentImageTryGetSingleFilterName(rawImageFilter, image.Start, out imageFilterName);
        bool flateImage = supportedFilter && Matches(imageFilterName!.Bytes, "FlateDecode");
        bool asciiHexImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "ASCIIHexDecode");
        bool ascii85Image = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "ASCII85Decode");
        bool runLengthImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "RunLengthDecode");
        bool lzwImage = hasColorKeyMask && supportedFilter && Matches(imageFilterName!.Bytes, "LZWDecode");
        if (hasImageFilter && !flateImage && !asciiHexImage && !ascii85Image && !runLengthImage && !lzwImage) throw UnsupportedSanitizationTransparentImage();
        bool hasImageDecodeParameters = TryGet(imageDictionary, "DecodeParms", out var rawImageDecodeParameters);
        if (hasImageDecodeParameters)
        {
            if (!SanitizationTransparentImageTryGetDecodeParameters(rawImageDecodeParameters,
                    filterArrayForm, image.Start, out var imageDecodeParameters))
                throw UnsupportedSanitizationTransparentImage();
            budget.Work(imageDecodeParameters.Items.Count, image.Start);
            bool flatePredictorOne = flateImage && imageDecodeParameters.Items.Count == 1
                && TryGet(imageDecodeParameters, "Predictor", out var rawImagePredictor)
                && rawImagePredictor is Number { Integer: 1 };
            bool lzwEarlyChangeSupported = lzwImage && imageDecodeParameters.Items.Count == 1
                && TryGet(imageDecodeParameters, "EarlyChange", out var rawEarlyChange)
                && rawEarlyChange is Number { Integer: 0 or 1 };
            if (!flatePredictorOne && !lzwEarlyChangeSupported)
                throw UnsupportedSanitizationTransparentImage();
        }
        long primarySampleLimit = flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage
            ? budget.Limits.MaxImageDecodedBytes : budget.Limits.MaxImageEncodedBytes;
        if (imageBytes > primarySampleLimit)
            throw budget.Limit(flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage ? "MaxImageDecodedBytes" : "MaxImageEncodedBytes", image.Start);
        if (imageDictionary.Items.Count != 8 + (hasImageFilter ? 1 : 0) + (hasImageDecodeParameters ? 1 : 0)
            || !TryGet(imageDictionary, "Type", out var imageTypeValue)
            || imageTypeValue is not Name imageType || !Matches(imageType.Bytes, "XObject")
            || !TryGet(imageDictionary, "Subtype", out var imageSubtypeValue)
            || imageSubtypeValue is not Name imageSubtype || !Matches(imageSubtype.Bytes, "Image")
            || !TryGet(imageDictionary, "Length", out var imageLength)
            || imageLength is not Number { Integer: var imageLengthValue } || imageLengthValue != image.Length
            || image.Length > budget.Limits.MaxImageEncodedBytes
            || (!flateImage && !asciiHexImage && !ascii85Image && !runLengthImage && !lzwImage && image.Length != imageBytes))
            throw UnsupportedSanitizationTransparentImage();

        if (hasColorKeyMask)
        {
            if (rawColorKeyMask is not Array colorKeyMask
                || colorKeyMask.Items.Count != imageComponents * 2)
                throw UnsupportedSanitizationTransparentImage();
            budget.Work(colorKeyMask.Items.Count, image.Start);
            long maximumColorKeySample = (1L << (int)imageBitsValue) - 1;
            bool fullRange = true;
            for (int i = 0; i < colorKeyMask.Items.Count; i += 2)
            {
                if (colorKeyMask.Items[i] is not Number { Integer: long minimum }
                    || colorKeyMask.Items[i + 1] is not Number { Integer: long maximum }
                    || minimum < 0 || maximum < minimum || maximum > maximumColorKeySample)
                    throw UnsupportedSanitizationTransparentImage();
                if (minimum != 0 || maximum != maximumColorKeySample) fullRange = false;
            }
            if (!fullRange)
            {
                bool samplesMatch = flateImage || asciiHexImage || ascii85Image || runLengthImage || lzwImage
                    ? await SanitizationTransparentImageFilteredColorKeySamplesAreAsync(imageReference, image.Start,
                        imageRowBytes, imageWidth, imageHeight, imageComponents, (int)imageBitsValue, colorKeyMask)
                        .ConfigureAwait(false)
                    : !hasImageFilter && !hasImageDecodeParameters
                        && await SanitizationTransparentImageColorKeySamplesAreAsync(image.Start, imageRowBytes,
                            imageWidth, imageHeight, imageComponents, (int)imageBitsValue, colorKeyMask)
                            .ConfigureAwait(false);
                if (!samplesMatch) throw UnsupportedSanitizationTransparentImage();
            }
            CaptureSanitizationTransparentImage(contentReference, imageReference, null);
            return true;
        }

        if (rawSoftMask is not Reference maskReference)
            throw UnsupportedSanitizationTransparentImage();

        if (maskReference == contentReference || maskReference == imageReference || maskReference == pageParent)
            throw UnsupportedSanitizationTransparentImage();
        var mask = await ReadImportObjectAsync(maskReference).ConfigureAwait(false);
        if (!mask.Stream || mask.Value is not Dictionary maskDictionary)
            throw UnsupportedSanitizationTransparentImage();
        budget.Work(maskDictionary.Items.Count, mask.Start);
        if (!SanitizationTransparentImageMatteIsValid(maskDictionary, imageComponents, mask.Start,
                out var hasMaskMatte))
            throw UnsupportedSanitizationTransparentImage();
        var hasMaskDecode = TryGet(maskDictionary, "Decode", out var rawMaskDecode);
        bool constantZeroMaskDecode = false;
        if (hasMaskDecode)
        {
            budget.Work(2, mask.Start);
            if (rawMaskDecode is not Array { Items.Count: 2 } maskDecode)
                throw UnsupportedSanitizationTransparentImage();
            constantZeroMaskDecode = maskDecode.Items[0] is Number { Value: 0 }
                && maskDecode.Items[1] is Number { Value: 0 };
            bool invertedMaskDecode = maskDecode.Items[0] is Number { Integer: 1 }
                && maskDecode.Items[1] is Number { Integer: 0 };
            if (!constantZeroMaskDecode && !invertedMaskDecode)
                throw UnsupportedSanitizationTransparentImage();
        }
        if (!TryGet(maskDictionary, "BitsPerComponent", out var rawMaskBits)
            || rawMaskBits is not Number maskBitsNumber)
            throw UnsupportedSanitizationTransparentImage();
        long maskBitsValue = maskBitsNumber.Integer.GetValueOrDefault();
        if (maskBitsValue != 1 && maskBitsValue != 2 && maskBitsValue != 4 && maskBitsValue != 8 && maskBitsValue != 16)
            throw UnsupportedSanitizationTransparentImage();
        int maskBitsPerComponent = (int)maskBitsValue;
        long maskRowBits = imageWidth * maskBitsPerComponent;
        long maskRowBytes = (maskRowBits + 7) / 8;
        long maskByteLength = SanitizationTransparentImageMaskByteLength(maskRowBytes, imageHeight, mask.Start);
        bool hasMaskFilter = TryGet(maskDictionary, "Filter", out var rawMaskFilter);
        Name? maskFilterName = null;
        bool singleMaskFilter = hasMaskFilter
            && SanitizationTransparentImageTryGetSingleFilterName(rawMaskFilter, mask.Start, out maskFilterName);
        bool flateMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "FlateDecode");
        bool asciiHexMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "ASCIIHexDecode");
        bool ascii85Mask = singleMaskFilter && Matches(maskFilterName!.Bytes, "ASCII85Decode");
        bool runLengthMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "RunLengthDecode");
        bool lzwMask = singleMaskFilter && Matches(maskFilterName!.Bytes, "LZWDecode");
        bool filteredMask = flateMask || asciiHexMask || ascii85Mask || runLengthMask || lzwMask;
        if (hasMaskFilter && !filteredMask) throw UnsupportedSanitizationTransparentImage();
        bool hasMaskDecodeParameters = TryGet(maskDictionary, "DecodeParms", out var rawMaskDecodeParameters);
        if (hasMaskDecodeParameters)
        {
            bool flatePredictorOne = false;
            bool lzwEarlyChange = false;
            if (rawMaskDecodeParameters is Dictionary maskDecodeParameters)
            {
                budget.Work(maskDecodeParameters.Items.Count, mask.Start);
                flatePredictorOne = flateMask && maskDecodeParameters.Items.Count == 1
                    && TryGet(maskDecodeParameters, "Predictor", out var rawMaskPredictor)
                    && rawMaskPredictor is Number { Integer: 1 };
                lzwEarlyChange = lzwMask && SanitizationTransparentImageHasLzwEarlyChange(maskDecodeParameters);
            }
            else if ((flateMask || lzwMask) && rawMaskDecodeParameters is Array { Items.Count: 1 } maskParameterArray
                && maskParameterArray.Items[0] is Dictionary maskArrayParameters)
            {
                budget.Work(maskParameterArray.Items.Count + maskArrayParameters.Items.Count, mask.Start);
                flatePredictorOne = flateMask && maskArrayParameters.Items.Count == 1
                    && TryGet(maskArrayParameters, "Predictor", out var rawArrayPredictor)
                    && rawArrayPredictor is Number { Integer: 1 };
                lzwEarlyChange = lzwMask && SanitizationTransparentImageHasLzwEarlyChange(maskArrayParameters);
            }
            else throw UnsupportedSanitizationTransparentImage();
            if (!flatePredictorOne && !lzwEarlyChange)
                throw UnsupportedSanitizationTransparentImage();
        }
        if (maskDictionary.Items.Count != (hasMaskDecode ? 8 : 7) + (hasMaskFilter ? 1 : 0)
            + (hasMaskDecodeParameters ? 1 : 0) + (hasMaskMatte ? 1 : 0)
            || !TryGet(maskDictionary, "Type", out var maskTypeValue)
            || maskTypeValue is not Name maskType || !Matches(maskType.Bytes, "XObject")
            || !TryGet(maskDictionary, "Subtype", out var maskSubtypeValue)
            || maskSubtypeValue is not Name maskSubtype || !Matches(maskSubtype.Bytes, "Image")
            || !TryGet(maskDictionary, "Width", out var maskWidth)
            || maskWidth is not Number { Integer: var maskWidthValue } || maskWidthValue != imageWidth
            || !TryGet(maskDictionary, "Height", out var maskHeight)
            || maskHeight is not Number { Integer: var maskHeightValue } || maskHeightValue != imageHeight
            || !TryGet(maskDictionary, "ColorSpace", out var maskColor)
            || maskColor is not Name maskColorName || !Matches(maskColorName.Bytes, "DeviceGray")
            || !TryGet(maskDictionary, "Length", out var maskLength)
            || maskLength is not Number { Integer: var maskLengthValue } || maskLengthValue != mask.Length
            || (!filteredMask && mask.Length != maskByteLength)
            || mask.Length > budget.Limits.MaxImageEncodedBytes - image.Length)
            throw UnsupportedSanitizationTransparentImage();

        if (filteredMask)
        {
            if (maskByteLength > budget.Limits.MaxImageDecodedBytes)
                throw budget.Limit("MaxImageDecodedBytes", mask.Start);
            if (!await SanitizationTransparentImageFilteredMaskSamplesAreAsync(maskReference, mask.Start,
                maskRowBits, maskRowBytes, imageHeight, hasMaskDecode, !constantZeroMaskDecode).ConfigureAwait(false))
                throw UnsupportedSanitizationTransparentImage();
        }
        else if (!constantZeroMaskDecode && !await SanitizationTransparentImageMaskSamplesAreAsync(
            mask.Start, maskRowBits, maskRowBytes, imageHeight, hasMaskDecode).ConfigureAwait(false))
            throw UnsupportedSanitizationTransparentImage();

        CaptureSanitizationTransparentImage(contentReference, imageReference, maskReference);
        return true;
    }

    private void CaptureSanitizationTransparentImage(Reference content, Reference image, Reference? mask)
    {
        if (redactionOperation is not IPdfSanitizationOperation sanitization
            || sanitizationTransparentImage is not null || sanitizationTransparentImageStorage != 0
            || sanitization.MaximumSanitizationReferences < (mask is null ? 2 : 3))
            throw budget.Limit("MaxReferences");
        const long storage = 128;
        budget.Storage(storage);
        sanitizationTransparentImage = (content, image, mask);
        sanitizationTransparentImageStorage = storage;
    }

    private int SanitizationTransparentImageComponentCount(Name colorSpace)
        => Matches(colorSpace.Bytes, "DeviceGray") ? 1
            : Matches(colorSpace.Bytes, "DeviceRGB") ? 3
            : Matches(colorSpace.Bytes, "DeviceCMYK") ? 4
            : 0;

    private long SanitizationTransparentImagePixelCount(long width, long height, long origin)
    {
        if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension)
            throw budget.Limit("MaxImageDimension", origin);
        if (width > budget.Limits.MaxImagePixels / height)
            throw budget.Limit("MaxImagePixels", origin);
        return width * height;
    }

    private long SanitizationTransparentImageStreamByteLength(long rowBytes, long height, long origin)
    {
        if (height <= 0 || rowBytes > long.MaxValue / height)
            throw budget.Limit("MaxImageDecodedBytes", origin);
        return rowBytes * height;
    }

    private long SanitizationTransparentImageMaskByteLength(long rowBytes, long height, long origin)
    {
        if (height <= 0 || rowBytes > long.MaxValue / height)
            throw budget.Limit("MaxImageDecodedBytes", origin);
        return rowBytes * height;
    }

    private bool SanitizationTransparentImageColorKeySamplesAre(long start, long rowBytes,
        long width, long height, int components, int bitsPerComponent, Array ranges)
    {
        long length = rowBytes * height;
        budget.AcceptDecoded(length, start);
        if (rowBytes > long.MaxValue / 8) throw budget.Limit("MaxImageDecodedBytes", start);
        long rowBitStride = rowBytes * 8;
        int sampleMask = (1 << bitsPerComponent) - 1;
        for (long row = 0; row < height; row++)
        for (long x = 0; x < width; x++)
        for (int component = 0; component < components; component++)
        {
            long bitOffset = row * rowBitStride + (x * components + component) * bitsPerComponent;
            long byteOffset = bitOffset >> 3;
            int shift = 8 - bitsPerComponent - (int)(bitOffset & 7);
            budget.Work(bitsPerComponent == 16 ? 2 : 1, start + byteOffset);
            int value = lexer.At(start + byteOffset);
            if (bitsPerComponent == 16) value = (value << 8) | lexer.At(start + byteOffset + 1);
            else value = (value >> shift) & sampleMask;
            long minimum = ((Number)ranges.Items[component * 2]).Integer!.Value;
            long maximum = ((Number)ranges.Items[component * 2 + 1]).Integer!.Value;
            if (value < minimum || value > maximum) return false;
        }
        return true;
    }

    private async ValueTask<bool> SanitizationTransparentImageColorKeySamplesAreAsync(long start,
        long rowBytes, long width, long height, int components, int bitsPerComponent, Array ranges)
    {
        long length = rowBytes * height;
        budget.AcceptDecoded(length, start);
        if (rowBytes > long.MaxValue / 8) throw budget.Limit("MaxImageDecodedBytes", start);
        long rowBitStride = rowBytes * 8;
        int sampleMask = (1 << bitsPerComponent) - 1;
        for (long row = 0; row < height; row++)
        for (long x = 0; x < width; x++)
        for (int component = 0; component < components; component++)
        {
            long bitOffset = row * rowBitStride + (x * components + component) * bitsPerComponent;
            long byteOffset = bitOffset >> 3;
            int shift = 8 - bitsPerComponent - (int)(bitOffset & 7);
            budget.Work(bitsPerComponent == 16 ? 2 : 1, start + byteOffset);
            int value = await asyncLexer!.AtAsync(start + byteOffset).ConfigureAwait(false);
            if (bitsPerComponent == 16)
                value = (value << 8) | (await asyncLexer!.AtAsync(start + byteOffset + 1).ConfigureAwait(false));
            else value = (value >> shift) & sampleMask;
            long minimum = ((Number)ranges.Items[component * 2]).Integer!.Value;
            long maximum = ((Number)ranges.Items[component * 2 + 1]).Integer!.Value;
            if (value < minimum || value > maximum) return false;
        }
        return true;
    }

    private bool SanitizationTransparentImageFilteredColorKeySamplesAre(Reference reference, long origin,
        long rowBytes, long width, long height, int components, int bitsPerComponent, Array ranges)
    {
        long expectedLength = rowBytes * height;
        budget.AcceptDecoded(expectedLength, origin);
        int sampleMask = (1 << bitsPerComponent) - 1;
        ContentLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = new ContentLease(this, reference, patternResource: true);
            bool matches = true;
            for (long row = 0; row < height; row++)
            {
                int currentByte = 0;
                int bitsRemaining = 0;
                for (long sample = 0; sample < width * components; sample++)
                {
                    int value;
                    if (bitsPerComponent == 16)
                    {
                        int high = lease.ReadByte();
                        int low = lease.ReadByte();
                        if (high < 0 || low < 0)
                        {
                            lease.Close(null, seal: true);
                            lease = null;
                            return false;
                        }
                        value = (high << 8) | low;
                    }
                    else
                    {
                        if (bitsRemaining == 0)
                        {
                            currentByte = lease.ReadByte();
                            if (currentByte < 0)
                            {
                                lease.Close(null, seal: true);
                                lease = null;
                                return false;
                            }
                            bitsRemaining = 8;
                        }
                        bitsRemaining -= bitsPerComponent;
                        value = (currentByte >> bitsRemaining) & sampleMask;
                    }
                    budget.Work(bitsPerComponent == 16 ? 2 : 1, origin + lease.SourceDecodedPosition);
                    int component = (int)(sample % components);
                    long minimum = ((Number)ranges.Items[component * 2]).Integer!.Value;
                    long maximum = ((Number)ranges.Items[component * 2 + 1]).Integer!.Value;
                    if (value < minimum || value > maximum) matches = false;
                }
            }
            if (lease.ReadByte() != -1) matches = false;
            lease.Close(null, seal: true);
            lease = null;
            return matches;
        }
        catch (Exception error) { primary = error; throw; }
        finally { lease?.Close(primary, seal: false); }
    }

    private bool SanitizationTransparentImageTryGetSingleFilterName(Value filter, long origin, out Name? name)
    {
        if (filter is Name directName)
        {
            name = directName;
            return true;
        }
        if (filter is not Array { Items.Count: 1 } filters || filters.Items[0] is not Name arrayName)
        {
            name = null;
            return false;
        }
        budget.Work(1, origin);
        name = arrayName;
        return true;
    }

    private bool SanitizationTransparentImageTryGetDecodeParameters(Value value, bool filterArrayForm,
        long origin, out Dictionary parameters)
    {
        if (value is Dictionary directParameters)
        {
            parameters = directParameters;
            return true;
        }
        if (filterArrayForm && value is Array { Items.Count: 1 } parameterArray
            && parameterArray.Items[0] is Dictionary arrayParameters)
        {
            budget.Work(1, origin);
            parameters = arrayParameters;
            return true;
        }
        parameters = null!;
        return false;
    }

    private bool SanitizationTransparentImageHasLzwEarlyChange(Dictionary parameters)
        => parameters.Items.Count == 1
            && TryGet(parameters, "EarlyChange", out var rawEarlyChange)
            && rawEarlyChange is Number { Integer: 0 or 1 };

    private bool SanitizationTransparentImageMatteIsValid(Dictionary mask, int parentComponents,
        long origin, out bool hasMatte)
    {
        hasMatte = TryGet(mask, "Matte", out var rawMatte);
        if (!hasMatte) return true;
        budget.Work(1, origin);
        if (rawMatte is not Array matte || matte.Items.Count != parentComponents)
            return false;
        budget.Work(matte.Items.Count, origin);
        foreach (var item in matte.Items)
        {
            if (item is not Number number || number.ProfileError is not null
                || !double.IsFinite(number.Value) || number.Value < 0 || number.Value > 1)
                return false;
        }
        return true;
    }

    private async ValueTask<bool> SanitizationTransparentImageFilteredColorKeySamplesAreAsync(Reference reference,
        long origin, long rowBytes, long width, long height, int components, int bitsPerComponent, Array ranges)
    {
        long expectedLength = rowBytes * height;
        budget.AcceptDecoded(expectedLength, origin);
        int sampleMask = (1 << bitsPerComponent) - 1;
        AsyncRawVectorLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true, allowPrediction: true,
                patternResource: true).ConfigureAwait(false);
            bool matches = true;
            for (long row = 0; row < height; row++)
            {
                int currentByte = 0;
                int bitsRemaining = 0;
                for (long sample = 0; sample < width * components; sample++)
                {
                    int value;
                    if (bitsPerComponent == 16)
                    {
                        int high = await ReadByte().ConfigureAwait(false);
                        int low = await ReadByte().ConfigureAwait(false);
                        if (high < 0 || low < 0)
                        {
                            await lease.SealAsync().ConfigureAwait(false);
                            lease = null;
                            return false;
                        }
                        value = (high << 8) | low;
                    }
                    else
                    {
                        if (bitsRemaining == 0)
                        {
                            currentByte = await ReadByte().ConfigureAwait(false);
                            if (currentByte < 0)
                            {
                                await lease.SealAsync().ConfigureAwait(false);
                                lease = null;
                                return false;
                            }
                            bitsRemaining = 8;
                        }
                        bitsRemaining -= bitsPerComponent;
                        value = (currentByte >> bitsRemaining) & sampleMask;
                    }
                    budget.Work(bitsPerComponent == 16 ? 2 : 1, origin + lease.Consumed);
                    int component = (int)(sample % components);
                    long minimum = ((Number)ranges.Items[component * 2]).Integer!.Value;
                    long maximum = ((Number)ranges.Items[component * 2 + 1]).Integer!.Value;
                    if (value < minimum || value > maximum) matches = false;
                }
            }
            if (await ReadByte().ConfigureAwait(false) != -1) matches = false;
            await lease.SealAsync().ConfigureAwait(false);
            lease = null;
            return matches;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (lease is not null && !lease.IsClosed)
            {
                try { await lease.CloseAsync(true, primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            }
        }

        async ValueTask<int> ReadByte()
        {
            if (lease!.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (lease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (lease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            if (lease.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            budget.Check();
            budget.Work(1, origin);
            if (lease.Consumed == lease.Length) return -1;
            int result = await asyncLexer!.AtAsync(lease.Start + lease.Consumed).ConfigureAwait(false);
            lease.Consumed++;
            return result;
        }
    }

    private bool SanitizationTransparentImageFilteredMaskSamplesAre(Reference reference, long origin,
        long rowBits, long rowBytes, long height, bool allOneSamples, bool inspectSamples)
    {
        long expectedLength = rowBytes * height;
        budget.AcceptDecoded(expectedLength, origin);
        ContentLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = new ContentLease(this, reference, patternResource: true);
            bool matches = true;
            for (long at = 0; at < expectedLength; at++)
            {
                int value = lease.ReadByte();
                if (value < 0)
                {
                    lease.Close(null, seal: true);
                    lease = null;
                    return false;
                }
                if (inspectSamples)
                {
                    long bitOffset = (at % rowBytes) * 8;
                    int sampleBits = (int)Math.Min(8, rowBits - bitOffset);
                    byte sampleMask = (byte)(0xff << (8 - sampleBits));
                    byte expected = allOneSamples ? sampleMask : (byte)0;
                    if (((byte)value & sampleMask) != expected) matches = false;
                    budget.Work(1, origin + at);
                }
            }
            if (lease.ReadByte() != -1) return false;
            lease.Close(null, seal: true);
            lease = null;
            return matches;
        }
        catch (Exception error) { primary = error; throw; }
        finally { lease?.Close(primary, seal: false); }
    }

    private async ValueTask<bool> SanitizationTransparentImageFilteredMaskSamplesAreAsync(Reference reference,
        long origin, long rowBits, long rowBytes, long height, bool allOneSamples, bool inspectSamples)
    {
        long expectedLength = rowBytes * height;
        budget.AcceptDecoded(expectedLength, origin);
        AsyncRawVectorLease? lease = null;
        Exception? primary = null;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                patternResource: true).ConfigureAwait(false);
            bool matches = true;
            for (long at = 0; at < expectedLength; at++)
            {
                int value = await ReadByte().ConfigureAwait(false);
                if (value < 0)
                {
                    await lease.SealAsync().ConfigureAwait(false);
                    lease = null;
                    return false;
                }
                if (inspectSamples)
                {
                    long bitOffset = (at % rowBytes) * 8;
                    int sampleBits = (int)Math.Min(8, rowBits - bitOffset);
                    byte sampleMask = (byte)(0xff << (8 - sampleBits));
                    byte expected = allOneSamples ? sampleMask : (byte)0;
                    if (((byte)value & sampleMask) != expected) matches = false;
                    budget.Work(1, origin + at);
                }
            }
            if (await ReadByte().ConfigureAwait(false) != -1) return false;
            await lease.SealAsync().ConfigureAwait(false);
            lease = null;
            return matches;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (lease is not null && !lease.IsClosed)
            {
                try { await lease.CloseAsync(true, primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            }
        }

        async ValueTask<int> ReadByte()
        {
            if (lease!.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (lease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (lease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            if (lease.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            budget.Check();
            budget.Work(1, origin);
            if (lease.Consumed == lease.Length) return -1;
            int value = await asyncLexer!.AtAsync(lease.Start + lease.Consumed).ConfigureAwait(false);
            lease.Consumed++;
            return value;
        }
    }

    private bool SanitizationTransparentImageMaskSamplesAre(long start, long rowBits, long rowBytes,
        long height, bool allOneSamples)
    {
        long length = rowBytes * height;
        budget.AcceptDecoded(length, start);
        for (long row = 0; row < height; row++)
        {
            long rowOffset = start + row * rowBytes;
            for (long column = 0; column < rowBytes; column++)
            {
                long bitOffset = column * 8;
                int sampleBits = (int)Math.Min(8, rowBits - bitOffset);
                byte sampleMask = (byte)(0xff << (8 - sampleBits));
                long offset = rowOffset + column;
                byte value = (byte)lexer.At(offset);
                byte expected = allOneSamples ? sampleMask : (byte)0;
                budget.Work(1, offset);
                if ((value & sampleMask) != expected) return false;
            }
        }
        return true;
    }

    private async ValueTask<bool> SanitizationTransparentImageMaskSamplesAreAsync(long start, long rowBits,
        long rowBytes, long height, bool allOneSamples)
    {
        long length = rowBytes * height;
        budget.AcceptDecoded(length, start);
        for (long row = 0; row < height; row++)
        {
            long rowOffset = start + row * rowBytes;
            for (long column = 0; column < rowBytes; column++)
            {
                long bitOffset = column * 8;
                int sampleBits = (int)Math.Min(8, rowBits - bitOffset);
                byte sampleMask = (byte)(0xff << (8 - sampleBits));
                long offset = rowOffset + column;
                byte value = (byte)await asyncLexer!.AtAsync(offset).ConfigureAwait(false);
                byte expected = allOneSamples ? sampleMask : (byte)0;
                budget.Work(1, offset);
                if ((value & sampleMask) != expected) return false;
            }
        }
        return true;
    }

    private PdfException UnsupportedSanitizationTransparentImage()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-transparent-smask-image-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}

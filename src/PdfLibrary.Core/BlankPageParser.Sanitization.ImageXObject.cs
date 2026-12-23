namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationImagePageProgram = "q 1 0 0 1 72 72 cm /Im Do Q"u8.ToArray();

    private void AdmitSanitizationImageXmpForPage(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        if (PatternResolve(rawResources) is not Dictionary resources
            || !TryGet(resources, "XObject", out var rawXObjects)
            || PatternResolve(rawXObjects) is not Dictionary xobjects) return;

        Reference? imageReference = null;
        Reference? metadataReference = null;
        Dictionary? image = null;
        foreach (var entry in xobjects.Items)
        {
            budget.Work(1);
            if (entry.Value is not Reference reference) continue;
            var header = ReadImportObject(reference);
            if (!header.Stream || header.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Metadata", out var rawMetadata)) continue;
            if (TryGet(dictionary, "Subtype", out var candidateSubtype)
                && candidateSubtype is Name candidateName && Matches(candidateName.Bytes, "Form")) continue;
            if (imageReference is not null || rawMetadata is not Reference metadata
                || !TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name name
                || !Matches(name.Bytes, "Image")) throw UnsupportedImageXmp();
            imageReference = reference;
            metadataReference = metadata;
            image = dictionary;
        }
        if (imageReference is not { } imageIdentity) return;
        if (image is null || metadataReference is not { } metadataIdentity)
            throw UnsupportedImageXmp();

        var onlyXObject = xobjects.Items.First();
        if (pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null || TryGet(page, "Annots", out _)
            || rawResources is not Dictionary || rawXObjects is not Dictionary
            || sanitizationPageMetadataOwnerOccurrences != 0
            || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0 || sanitizationFormXmp is not null
            || metadataIdentity == imageIdentity
            || resources.Items.Count != 1 || xobjects.Items.Count != 1
            || !Matches(onlyXObject.Key, "Im") || onlyXObject.Value is not Reference xobjectReference
            || xobjectReference != imageReference
            || !SanitizationImageDictionary(image)
            || !SanitizationImageStreamBody(imageReference)
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == imageReference || pageContent == metadataIdentity
            || !SanitizationImagePageContentStream(pageContent)) throw UnsupportedImageXmp();

        CaptureSanitizationImageXmpMetadata(imageReference, metadataIdentity, pageContent, lexer.Position);
        importCopier?.SelectSanitizationImageXmp(imageReference);
    }

    private async ValueTask AdmitSanitizationImageXmpForPageAsync(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        Value resolvedResources = await PatternResolveAsync(rawResources).ConfigureAwait(false);
        if (resolvedResources is not Dictionary resources
            || !TryGet(resources, "XObject", out var rawXObjects)) return;
        Value resolvedXObjects = await PatternResolveAsync(rawXObjects).ConfigureAwait(false);
        if (resolvedXObjects is not Dictionary xobjects) return;

        Reference? imageReference = null;
        Reference? metadataReference = null;
        Dictionary? image = null;
        foreach (var entry in xobjects.Items)
        {
            budget.Work(1);
            if (entry.Value is not Reference reference) continue;
            var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (!header.Stream || header.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Metadata", out var rawMetadata)) continue;
            if (TryGet(dictionary, "Subtype", out var candidateSubtype)
                && candidateSubtype is Name candidateName && Matches(candidateName.Bytes, "Form")) continue;
            if (imageReference is not null || rawMetadata is not Reference metadata
                || !TryGet(dictionary, "Subtype", out var subtype) || subtype is not Name name
                || !Matches(name.Bytes, "Image")) throw UnsupportedImageXmp();
            imageReference = reference;
            metadataReference = metadata;
            image = dictionary;
        }
        if (imageReference is null) return;
        Reference imageIdentity = imageReference;

        var onlyXObject = xobjects.Items.First();
        if (pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null || TryGet(page, "Annots", out _)
            || rawResources is not Dictionary || rawXObjects is not Dictionary
            || sanitizationPageMetadataOwnerOccurrences != 0
            || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0 || sanitizationFormXmp is not null
            || image is null || metadataReference is not { } metadataIdentity
            || metadataIdentity == imageReference
            || resources.Items.Count != 1 || xobjects.Items.Count != 1
            || !Matches(onlyXObject.Key, "Im") || onlyXObject.Value is not Reference xobjectReference
            || xobjectReference != imageIdentity
            || !SanitizationImageDictionary(image)
            || !await SanitizationImageStreamBodyAsync(imageIdentity).ConfigureAwait(false))
            throw UnsupportedImageXmp();

        if (!TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == imageIdentity || pageContent == metadataIdentity
            || !await SanitizationImagePageContentStreamAsync(pageContent).ConfigureAwait(false))
            throw UnsupportedImageXmp();

        CaptureSanitizationImageXmpMetadata(imageIdentity, metadataIdentity, pageContent, asyncLexer!.Position);
        importCopier?.SelectSanitizationImageXmp(imageIdentity);
    }

    private bool SanitizationImageDictionary(Dictionary image)
    {
        foreach (var entry in image.Items)
            if (!Matches(entry.Key, "Type") && !Matches(entry.Key, "Subtype")
                && !Matches(entry.Key, "Width") && !Matches(entry.Key, "Height")
                && !Matches(entry.Key, "ColorSpace") && !Matches(entry.Key, "BitsPerComponent")
                && !Matches(entry.Key, "Metadata") && !Matches(entry.Key, "Length")) return false;
        int components = SanitizationImageComponents(image);
        return image.Items.Count == 8 && (components == 1 || components == 3 || components == 4)
            && TryGet(image, "Type", out var type) && type is Name typeName && Matches(typeName.Bytes, "XObject")
            && TryGet(image, "Subtype", out var subtype) && subtype is Name subtypeName && Matches(subtypeName.Bytes, "Image")
            && TryGet(image, "Width", out var width) && width is Number { Integer: 1 }
            && TryGet(image, "Height", out var height) && height is Number { Integer: 1 }
            && TryGet(image, "BitsPerComponent", out var bits) && bits is Number { Integer: 8 }
            && TryGet(image, "Metadata", out var metadata) && metadata is Reference
            && TryGet(image, "Length", out var length) && length is Number lengthNumber
            && lengthNumber.Integer == components;
    }

    private int SanitizationImageComponents(Dictionary image)
    {
        if (!TryGet(image, "ColorSpace", out var colorSpace) || colorSpace is not Name colorName) return 0;
        if (Matches(colorName.Bytes, "DeviceGray")) return 1;
        if (Matches(colorName.Bytes, "DeviceRGB")) return 3;
        if (Matches(colorName.Bytes, "DeviceCMYK")) return 4;
        return 0;
    }

    private bool SanitizationImageStreamBody(Reference reference)
    {
        var source = ReadImportObject(reference);
        if (source.Value is not Dictionary dictionary || !source.Stream
            || source.Length != SanitizationImageComponents(dictionary)) return false;
        budget.AcceptDecoded(source.Length, source.Start);
        budget.Work(source.Length, source.Start);
        if (!SanitizationImageDictionary(dictionary)) return false;
        for (long offset = 0; offset < source.Length; offset++)
            if (lexer.At(source.Start + offset) != 0x7f) return false;
        return true;
    }

    private async ValueTask<bool> SanitizationImageStreamBodyAsync(Reference reference)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (source.Value is not Dictionary dictionary || !source.Stream
            || source.Length != SanitizationImageComponents(dictionary)) return false;
        budget.AcceptDecoded(source.Length, source.Start);
        budget.Work(source.Length, source.Start);
        if (!SanitizationImageDictionary(dictionary)) return false;
        for (long offset = 0; offset < source.Length; offset++)
            if (await asyncLexer!.AtAsync(source.Start + offset).ConfigureAwait(false) != 0x7f) return false;
        return true;
    }

    private bool SanitizationImagePageContentStream(Reference reference)
    {
        var source = ReadImportObject(reference);
        return source.Stream && source.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out _) && SanitizationStreamBodyMatches(source.Start, source.Length, sanitizationImagePageProgram);
    }

    private async ValueTask<bool> SanitizationImagePageContentStreamAsync(Reference reference)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return source.Stream && source.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out _)
            && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length, sanitizationImagePageProgram).ConfigureAwait(false);
    }

    private PdfException UnsupportedImageXmp()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-image-xobject-xmp-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}

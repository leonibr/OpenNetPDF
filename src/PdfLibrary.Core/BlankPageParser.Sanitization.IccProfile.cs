namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationIccGrayPageProgram = "q /CS cs 0.5 scn 0 0 72 72 re f Q"u8.ToArray();
    private static readonly byte[] sanitizationIccRgbPageProgram = "q /CS cs 0.25 0.5 0.75 scn 0 0 72 72 re f Q"u8.ToArray();
    private static readonly byte[] sanitizationIccCmykPageProgram = "q /CS cs 0.1 0.2 0.4 0.1 scn 0 0 72 72 re f Q"u8.ToArray();

    private void AdmitSanitizationIccXmpForPage(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        if (PatternResolve(rawResources) is not Dictionary resources || !TryGet(resources, "ColorSpace", out var rawColorSpaces)
            || PatternResolve(rawColorSpaces) is not Dictionary colorSpaces || !TryGet(colorSpaces, "CS", out var rawColorSpace)) return;
        if (PatternResolve(rawColorSpace) is not Array { Items.Count: 2 } sourceArray
            || PatternResolve(sourceArray.Items[0]) is not Name sourceKind || !Matches(sourceKind.Bytes, "ICCBased")) return;
        var color = ReadSourceColorSpace(rawColorSpace, lexer.Position);
        if (color.Kind != SourceColorSpaceKind.IccBased || color.Dictionary is not { } profile
            || !TryGet(profile, "Metadata", out var rawMetadata)) return;
        if (color.Components is not (1 or 3 or 4) || !color.ProfileFacts.SourceCapability
            || color.ProfileReference is not { } profileReference || !SanitizationIccProfileDictionary(profile, color.Components)
            || rawMetadata is not Reference metadataReference || resources.Items.Count != 1
            || colorSpaces.Items.Count != 1 || rawResources is not Dictionary || rawColorSpaces is not Dictionary
            || colorSpaces.Items.First().Key is not { Length: 2 } colorKey || !colorKey.AsSpan().SequenceEqual("CS"u8)
            || metadataReference == profileReference || pageIndex != 0 || importSelection is not { Length: 1 }
            || depth != 1 || parent is null || parent.Parent is not null || TryGet(page, "Annots", out _)
            || sanitizationPageMetadataOwnerOccurrences != 0 || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0 || sanitizationFormXmp is not null
            || sanitizationImageXmp is not null
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == profileReference || pageContent == metadataReference
            || !SanitizationIccPageContentStream(pageContent, color.Components)) throw UnsupportedIccXmp();

        CaptureSanitizationIccXmpMetadata(profileReference, metadataReference, pageContent, color.Components, lexer.Position);
        importCopier?.SelectSanitizationIccXmp(profileReference);
    }

    private async ValueTask AdmitSanitizationIccXmpForPageAsync(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        Value resolvedResources = await PatternResolveAsync(rawResources).ConfigureAwait(false);
        if (resolvedResources is not Dictionary resources || !TryGet(resources, "ColorSpace", out var rawColorSpaces)) return;
        Value resolvedColorSpaces = await PatternResolveAsync(rawColorSpaces).ConfigureAwait(false);
        if (resolvedColorSpaces is not Dictionary colorSpaces || !TryGet(colorSpaces, "CS", out var rawColorSpace)) return;
        Value resolvedColorSpace = await PatternResolveAsync(rawColorSpace).ConfigureAwait(false);
        if (resolvedColorSpace is not Array { Items.Count: 2 } sourceArray
            || await PatternResolveAsync(sourceArray.Items[0]).ConfigureAwait(false) is not Name sourceKind
            || !Matches(sourceKind.Bytes, "ICCBased")) return;
        var color = await ReadSourceColorSpaceAsync(rawColorSpace, asyncLexer!.Position).ConfigureAwait(false);
        if (color.Kind != SourceColorSpaceKind.IccBased || color.Dictionary is not { } profile
            || !TryGet(profile, "Metadata", out var rawMetadata)) return;
        if (color.Components is not (1 or 3 or 4) || !color.ProfileFacts.SourceCapability
            || color.ProfileReference is not { } profileReference || !SanitizationIccProfileDictionary(profile, color.Components)
            || rawMetadata is not Reference metadataReference || resources.Items.Count != 1
            || colorSpaces.Items.Count != 1 || rawResources is not Dictionary || rawColorSpaces is not Dictionary
            || !Matches(colorSpaces.Items.First().Key, "CS")
            || metadataReference == profileReference || pageIndex != 0 || importSelection is not { Length: 1 }
            || depth != 1 || parent is null || parent.Parent is not null || TryGet(page, "Annots", out _)
            || sanitizationPageMetadataOwnerOccurrences != 0 || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0 || sanitizationFormXmp is not null
            || sanitizationImageXmp is not null
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == profileReference || pageContent == metadataReference
            || !await SanitizationIccPageContentStreamAsync(pageContent, color.Components).ConfigureAwait(false)) throw UnsupportedIccXmp();

        CaptureSanitizationIccXmpMetadata(profileReference, metadataReference, pageContent, color.Components, asyncLexer!.Position);
        importCopier?.SelectSanitizationIccXmp(profileReference);
    }

    private bool SanitizationIccProfileDictionary(Dictionary profile, int components)
    {
        foreach (var entry in profile.Items)
            if (!Matches(entry.Key, "N") && !Matches(entry.Key, "Filter")
                && !Matches(entry.Key, "Length") && !Matches(entry.Key, "Metadata")) return false;
        return profile.Items.Count == 4
            && TryGet(profile, "N", out var n) && n is Number number && number.Integer == components
            && TryGet(profile, "Filter", out var filter) && filter is Name filterName && Matches(filterName.Bytes, "ASCIIHexDecode")
            && TryGet(profile, "Length", out var length) && length is Number { Integer: > 1 }
            && TryGet(profile, "Metadata", out var metadata) && metadata is Reference;
    }

    private bool SanitizationIccPageContentStream(Reference reference, int components)
    {
        var source = ReadImportObject(reference);
        return source.Stream && source.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out _) && SanitizationStreamBodyMatches(source.Start, source.Length, SanitizationIccPageProgram(components));
    }

    private async ValueTask<bool> SanitizationIccPageContentStreamAsync(Reference reference, int components)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return source.Stream && source.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out _)
            && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length, SanitizationIccPageProgram(components)).ConfigureAwait(false);
    }

    private static byte[] SanitizationIccPageProgram(int components) => components switch
    {
        1 => sanitizationIccGrayPageProgram,
        3 => sanitizationIccRgbPageProgram,
        4 => sanitizationIccCmykPageProgram,
        _ => []
    };

    private PdfException UnsupportedIccXmp()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-icc-profile-xmp-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}

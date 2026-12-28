namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationFormProgram = "0 0 72 72 re f"u8.ToArray();
    private static readonly byte[] sanitizationPageProgram = "q 1 0 0 1 72 72 cm /Fm Do Q"u8.ToArray();
    private void AdmitSanitizationFormXmpForPage(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        Value resolvedResources = PatternResolve(rawResources);
        if (resolvedResources is not Dictionary resources) throw UnsupportedFormXmp();
        if (!TryGet(resources, "XObject", out var rawXObjects)) return;
        Value resolvedXObjects = PatternResolve(rawXObjects);
        if (resolvedXObjects is not Dictionary xobjects) throw UnsupportedFormXmp();

        Reference? formReference = null;
        Reference? metadataReferenceCaptured = null;
        Dictionary? form = null;
        int metadataOwners = 0;
        foreach (var entry in xobjects.Items)
        {
            budget.Work(1);
            if (entry.Value is not Reference reference) continue;
            var header = ReadImportObject(reference);
            if (!header.Stream || header.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Metadata", out var metadata)) continue;
            if (TryGet(dictionary, "Subtype", out var candidateSubtype)
                && candidateSubtype is Name candidateName && Matches(candidateName.Bytes, "Image")) continue;
            metadataOwners++;
            if (formReference is not null || metadata is not Reference capturedMetadataReference
                || !TryGet(dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Form"))
                throw UnsupportedFormXmp();
            formReference = reference;
            form = dictionary;
            metadataReferenceCaptured = capturedMetadataReference;
        }
        if (metadataOwners == 0) return;

        var onlyXObject = xobjects.Items.First();
        if (metadataOwners != 1 || formReference is null || form is null
            || pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null
            || TryGet(page, "Annots", out _)
            || rawResources is not Dictionary || rawXObjects is not Dictionary
            || sanitizationPageMetadataOwnerOccurrences != 0
            || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0
            || metadataReferenceCaptured is not { } metadataReference
            || metadataReference == formReference
            || resources.Items.Count != 1 || xobjects.Items.Count != 1
            || !Matches(onlyXObject.Key, "Fm") || onlyXObject.Value is not Reference xobjectReference
            || xobjectReference != formReference
            || !TryGet(form, "Type", out var rawType) || rawType is not Name type || !Matches(type.Bytes, "XObject")
            || !TryGet(form, "Subtype", out var rawFormSubtype) || rawFormSubtype is not Name formSubtype || !Matches(formSubtype.Bytes, "Form")
            || !TryGet(form, "BBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 72 } || box.Items[3] is not Number { Integer: 72 }
            || !TryGet(form, "Resources", out var rawFormResources) || rawFormResources is not Dictionary { Items.Count: 0 }
            || !TryGet(form, "Metadata", out var rawMetadata) || rawMetadata is not Reference formMetadata
            || formMetadata != metadataReference
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == formReference || pageContent == metadataReference
            || !SanitizationFormStreamDictionary(form)
            || !SanitizationFormStreamBody(formReference)
            || !SanitizationPageContentStream(pageContent))
            throw UnsupportedFormXmp();

        CaptureSanitizationFormXmpMetadata(formReference, metadataReference, pageContent, lexer.Position);
        importCopier?.SelectSanitizationFormXmp(formReference);
    }

    private async ValueTask AdmitSanitizationFormXmpForPageAsync(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationMetadataSelected || !TryGet(page, "Resources", out var rawResources)) return;
        Value resolvedResources = await PatternResolveAsync(rawResources).ConfigureAwait(false);
        if (resolvedResources is not Dictionary resources) throw UnsupportedFormXmp();
        if (!TryGet(resources, "XObject", out var rawXObjects)) return;
        Value resolvedXObjects = await PatternResolveAsync(rawXObjects).ConfigureAwait(false);
        if (resolvedXObjects is not Dictionary xobjects) throw UnsupportedFormXmp();

        Reference? formReference = null;
        Reference? metadataReferenceCaptured = null;
        Dictionary? form = null;
        int metadataOwners = 0;
        foreach (var entry in xobjects.Items)
        {
            budget.Work(1);
            if (entry.Value is not Reference reference) continue;
            var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (!header.Stream || header.Value is not Dictionary dictionary
                || !TryGet(dictionary, "Metadata", out var metadata)) continue;
            if (TryGet(dictionary, "Subtype", out var candidateSubtype)
                && candidateSubtype is Name candidateName && Matches(candidateName.Bytes, "Image")) continue;
            metadataOwners++;
            if (formReference is not null || metadata is not Reference capturedMetadataReference
                || !TryGet(dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Form"))
                throw UnsupportedFormXmp();
            formReference = reference;
            form = dictionary;
            metadataReferenceCaptured = capturedMetadataReference;
        }
        if (metadataOwners == 0) return;

        var onlyXObject = xobjects.Items.First();
        if (metadataOwners != 1 || formReference is null || form is null
            || pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null
            || TryGet(page, "Annots", out _)
            || rawResources is not Dictionary || rawXObjects is not Dictionary
            || sanitizationPageMetadataOwnerOccurrences != 0
            || sanitizationAnnotationMetadataOwnerOccurrences != 0
            || sanitizationFormFieldMetadataOwnerOccurrences != 0
            || metadataReferenceCaptured is not { } metadataReference
            || metadataReference == formReference
            || resources.Items.Count != 1 || xobjects.Items.Count != 1
            || !Matches(onlyXObject.Key, "Fm") || onlyXObject.Value is not Reference xobjectReference
            || xobjectReference != formReference
            || !TryGet(form, "Type", out var rawType) || rawType is not Name type || !Matches(type.Bytes, "XObject")
            || !TryGet(form, "Subtype", out var rawFormSubtype) || rawFormSubtype is not Name formSubtype || !Matches(formSubtype.Bytes, "Form")
            || !TryGet(form, "BBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 72 } || box.Items[3] is not Number { Integer: 72 }
            || !TryGet(form, "Resources", out var rawFormResources) || rawFormResources is not Dictionary { Items.Count: 0 }
            || !TryGet(form, "Metadata", out var rawMetadata) || rawMetadata is not Reference formMetadata
            || formMetadata != metadataReference
            || !TryGet(page, "Contents", out var rawContents) || rawContents is not Reference pageContent
            || pageContent == formReference || pageContent == metadataReference
            || !SanitizationFormStreamDictionary(form)
            || !await SanitizationFormStreamBodyAsync(formReference).ConfigureAwait(false)
            || !await SanitizationPageContentStreamAsync(pageContent).ConfigureAwait(false))
            throw UnsupportedFormXmp();

        CaptureSanitizationFormXmpMetadata(formReference, metadataReference, pageContent, asyncLexer!.Position);
        importCopier?.SelectSanitizationFormXmp(formReference);
    }

    private bool SanitizationFormStreamDictionary(Dictionary form)
    {
        foreach (var entry in form.Items)
            if (!Matches(entry.Key, "Type") && !Matches(entry.Key, "Subtype") && !Matches(entry.Key, "BBox")
                && !Matches(entry.Key, "Resources") && !Matches(entry.Key, "Metadata") && !Matches(entry.Key, "Length"))
                return false;
        return form.Items.Count == 6;
    }

    private bool SanitizationFormStreamBody(Reference reference)
    {
        var source = ReadImportObject(reference);
        return source.Stream && source.Value is Dictionary dictionary
            && SanitizationFormStreamDictionary(dictionary)
            && SanitizationStreamBodyMatches(source.Start, source.Length, sanitizationFormProgram);
    }

    private async ValueTask<bool> SanitizationFormStreamBodyAsync(Reference reference)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return source.Stream && source.Value is Dictionary dictionary
            && SanitizationFormStreamDictionary(dictionary)
            && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length, sanitizationFormProgram).ConfigureAwait(false);
    }

    private bool SanitizationPageContentStream(Reference reference)
    {
        var source = ReadImportObject(reference);
        return source.Stream && source.Value is Dictionary dictionary
            && dictionary.Items.Count == 1 && TryGet(dictionary, "Length", out _)
            && SanitizationStreamBodyMatches(source.Start, source.Length, sanitizationPageProgram);
    }

    private async ValueTask<bool> SanitizationPageContentStreamAsync(Reference reference)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return source.Stream && source.Value is Dictionary dictionary
            && dictionary.Items.Count == 1 && TryGet(dictionary, "Length", out _)
            && await SanitizationStreamBodyMatchesAsync(source.Start, source.Length, sanitizationPageProgram).ConfigureAwait(false);
    }

    private bool SanitizationStreamBodyMatches(long start, long length, ReadOnlySpan<byte> expected)
    {
        if (length != expected.Length) return false;
        budget.AcceptDecoded(length, start);
        for (int i = 0; i < expected.Length; i++)
        {
            budget.Work(1, start + i);
            if (lexer.At(start + i) != expected[i]) return false;
        }
        return true;
    }

    private async ValueTask<bool> SanitizationStreamBodyMatchesAsync(long start, long length, byte[] expected)
    {
        if (length != expected.Length) return false;
        budget.AcceptDecoded(length, start);
        for (int i = 0; i < expected.Length; i++)
        {
            budget.Work(1, start + i);
            if (await asyncLexer!.AtAsync(start + i).ConfigureAwait(false) != expected[i]) return false;
        }
        return true;
    }

    private PdfException UnsupportedFormXmp()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-form-xobject-xmp-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}

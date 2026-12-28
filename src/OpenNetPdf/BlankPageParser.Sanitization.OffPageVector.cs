namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[] sanitizationOffPageVectorProgram =
        "q 300 300 20 20 re f Q"u8.ToArray();
    private static readonly byte[] sanitizationTranslatedOffPageVectorProgram =
        "q 1 0 0 1 300 300 cm 0 0 20 20 re f Q"u8.ToArray();
    private static readonly byte[] sanitizationOffPagePolygonVectorProgram =
        "q 300 300 m 320 300 l 320 320 l 300 320 l h f Q"u8.ToArray();
    private static readonly byte[] sanitizationOffPageCubicVectorProgram =
        "q 300 300 m 320 300 320 320 300 320 c h f Q"u8.ToArray();
    private static readonly byte[] sanitizationOffPageCubicVVectorProgram =
        "q 300 300 m 320 300 300 320 v h f Q"u8.ToArray();
    private static readonly byte[] sanitizationOffPageCubicYVectorProgram =
        "q 300 300 m 320 300 300 320 y h f Q"u8.ToArray();

    private bool AdmitSanitizationOffPageVectorContent(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        if (!TrySanitizationOffPageVectorContents(rawContents, out var contentReference,
                out var companionReference, out var arrayReference)) return false;
        if (pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null || parent.Crop is not null
            || !SanitizationOffPageVectorRootMatches(parent.Reference)
            || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 0 || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || contentReference == pageParent || companionReference == pageParent || arrayReference == pageParent)
            throw UnsupportedOffPageVectorContent();

        CaptureSanitizationOffPageVectorContent(contentReference, companionReference, arrayReference);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationOffPageVectorContentAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        if (await TrySanitizationOffPageVectorContentsAsync(rawContents).ConfigureAwait(false) is not { } recognized)
            return false;
        var (contentReference, companionReference, arrayReference) = recognized;
        if (pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1
            || parent is null || parent.Parent is not null || parent.Crop is not null
            || !await SanitizationOffPageVectorRootMatchesAsync(parent.Reference).ConfigureAwait(false)
            || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 0 || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || contentReference == pageParent || companionReference == pageParent || arrayReference == pageParent)
            throw UnsupportedOffPageVectorContent();

        CaptureSanitizationOffPageVectorContent(contentReference, companionReference, arrayReference);
        return true;
    }

    private bool TrySanitizationOffPageVectorContents(Value rawContents, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Reference? content,
        out Reference? companion, out Reference? arrayIdentity)
    {
        content = default;
        companion = null;
        arrayIdentity = null;
        Value entries = rawContents;
        if (rawContents is Reference contentsReference)
        {
            var resolved = ReadImportObject(contentsReference);
            if (resolved.Stream)
            {
                if (!SanitizationOffPageVectorContentMatches(resolved)) return false;
                content = contentsReference;
                return true;
            }
            if (resolved.Value is not Array) return false;
            entries = resolved.Value;
            arrayIdentity = contentsReference;
        }
        if (entries is not Array contentArray || contentArray.Items.Count == 0) return false;

        Reference? target = null, first = null, second = null;
        bool invalidEntry = false;
        for (int i = 0; i < contentArray.Items.Count; i++)
        {
            if (contentArray.Items[i] is not Reference itemReference)
            {
                invalidEntry = true;
                continue;
            }
            if (i == 0) first = itemReference;
            if (i == 1) second = itemReference;
            if (SanitizationOffPageVectorContentMatches(itemReference))
            {
                if (target is not null) throw UnsupportedOffPageVectorContent();
                target = itemReference;
            }
        }
        if (target is null) return false;
        if (invalidEntry || contentArray.Items.Count > 2)
            throw UnsupportedOffPageVectorContent();
        if (contentArray.Items.Count == 2)
        {
            var other = first == target ? second! : first!;
            if (other == target || !SanitizationOffPageVectorEmptyCompanionMatches(other))
                throw UnsupportedOffPageVectorContent();
            companion = other;
        }
        content = target;
        return true;
    }

    private async ValueTask<(Reference Content, Reference? Companion, Reference? ArrayIdentity)?>
        TrySanitizationOffPageVectorContentsAsync(Value rawContents)
    {
        Reference? arrayIdentity = null;
        Value entries = rawContents;
        if (rawContents is Reference contentsReference)
        {
            var resolved = await ReadImportObjectAsync(contentsReference).ConfigureAwait(false);
            if (resolved.Stream)
            {
                if (!await SanitizationOffPageVectorContentMatchesAsync(resolved).ConfigureAwait(false)) return null;
                return (contentsReference, null, null);
            }
            if (resolved.Value is not Array) return null;
            entries = resolved.Value;
            arrayIdentity = contentsReference;
        }
        if (entries is not Array contentArray || contentArray.Items.Count == 0) return null;

        Reference? target = null, first = null, second = null;
        bool invalidEntry = false;
        for (int i = 0; i < contentArray.Items.Count; i++)
        {
            if (contentArray.Items[i] is not Reference itemReference)
            {
                invalidEntry = true;
                continue;
            }
            if (i == 0) first = itemReference;
            if (i == 1) second = itemReference;
            if (await SanitizationOffPageVectorContentMatchesAsync(itemReference).ConfigureAwait(false))
            {
                if (target is not null) throw UnsupportedOffPageVectorContent();
                target = itemReference;
            }
        }
        if (target is null) return null;
        if (invalidEntry || contentArray.Items.Count > 2)
            throw UnsupportedOffPageVectorContent();
        Reference? companion = null;
        if (contentArray.Items.Count == 2)
        {
            var other = first == target ? second! : first!;
            if (other == target || !await SanitizationOffPageVectorEmptyCompanionMatchesAsync(other).ConfigureAwait(false))
                throw UnsupportedOffPageVectorContent();
            companion = other;
        }
        return (target, companion, arrayIdentity);
    }

    private bool SanitizationOffPageVectorContentMatches(Reference reference)
        => SanitizationOffPageVectorContentMatches(ReadImportObject(reference));

    private bool SanitizationOffPageVectorContentMatches((Value Value, long Start, long Length, bool Stream) content)
        => content.Stream && content.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out var length) && length is Number number
            && number.Integer == content.Length
            && SanitizationOffPageVectorProgramMatches(content.Start, content.Length);

    private bool SanitizationOffPageVectorProgramMatches(long start, long length)
        => length == sanitizationOffPageVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationOffPageVectorProgram)
            || length == sanitizationTranslatedOffPageVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationTranslatedOffPageVectorProgram)
            || length == sanitizationOffPagePolygonVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationOffPagePolygonVectorProgram)
            || length == sanitizationOffPageCubicVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationOffPageCubicVectorProgram)
            || length == sanitizationOffPageCubicVVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationOffPageCubicVVectorProgram)
            || length == sanitizationOffPageCubicYVectorProgram.Length
            && SanitizationStreamBodyMatches(start, length, sanitizationOffPageCubicYVectorProgram);

    private bool SanitizationOffPageVectorEmptyCompanionMatches(Reference reference)
    {
        var content = ReadImportObject(reference);
        return content.Stream && content.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out var length) && length is Number { Integer: 0 }
            && content.Length == 0 && SanitizationStreamBodyMatches(content.Start, 0, []);
    }

    private async ValueTask<bool> SanitizationOffPageVectorContentMatchesAsync(Reference reference)
        => await SanitizationOffPageVectorContentMatchesAsync(await ReadImportObjectAsync(reference).ConfigureAwait(false)).ConfigureAwait(false);

    private async ValueTask<bool> SanitizationOffPageVectorContentMatchesAsync(
        (Value Value, long Start, long Length, bool Stream) content)
        => content.Stream && content.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out var length) && length is Number number
            && number.Integer == content.Length
            && await SanitizationOffPageVectorProgramMatchesAsync(content.Start, content.Length).ConfigureAwait(false);

    private async ValueTask<bool> SanitizationOffPageVectorProgramMatchesAsync(long start, long length)
        => length == sanitizationOffPageVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationOffPageVectorProgram).ConfigureAwait(false)
            || length == sanitizationTranslatedOffPageVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationTranslatedOffPageVectorProgram).ConfigureAwait(false)
            || length == sanitizationOffPagePolygonVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationOffPagePolygonVectorProgram).ConfigureAwait(false)
            || length == sanitizationOffPageCubicVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationOffPageCubicVectorProgram).ConfigureAwait(false)
            || length == sanitizationOffPageCubicVVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationOffPageCubicVVectorProgram).ConfigureAwait(false)
            || length == sanitizationOffPageCubicYVectorProgram.Length
            && await SanitizationStreamBodyMatchesAsync(start, length, sanitizationOffPageCubicYVectorProgram).ConfigureAwait(false);

    private async ValueTask<bool> SanitizationOffPageVectorEmptyCompanionMatchesAsync(Reference reference)
    {
        var content = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return content.Stream && content.Value is Dictionary dictionary && dictionary.Items.Count == 1
            && TryGet(dictionary, "Length", out var length) && length is Number { Integer: 0 }
            && content.Length == 0 && await SanitizationStreamBodyMatchesAsync(content.Start, 0, [])
                .ConfigureAwait(false);
    }

    private bool SanitizationOffPageVectorRootMatches(Reference reference)
    {
        var root = ReadImportObject(reference);
        return !root.Stream && root.Value is Dictionary dictionary && dictionary.Items.Count == 3
            && TryGet(dictionary, "Type", out var rawType) && rawType is Name type && Matches(type.Bytes, "Pages")
            && TryGet(dictionary, "Kids", out var rawKids) && rawKids is Array { Items.Count: 1 }
            && TryGet(dictionary, "Count", out var rawCount) && rawCount is Number { Integer: 1 };
    }

    private async ValueTask<bool> SanitizationOffPageVectorRootMatchesAsync(Reference reference)
    {
        var root = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        return !root.Stream && root.Value is Dictionary dictionary && dictionary.Items.Count == 3
            && TryGet(dictionary, "Type", out var rawType) && rawType is Name type && Matches(type.Bytes, "Pages")
            && TryGet(dictionary, "Kids", out var rawKids) && rawKids is Array { Items.Count: 1 }
            && TryGet(dictionary, "Count", out var rawCount) && rawCount is Number { Integer: 1 };
    }

    private void CaptureSanitizationOffPageVectorContent(Reference content, Reference? companion,
        Reference? arrayIdentity)
    {
        if (sanitizationOffPageVectorContent is not null) throw UnsupportedOffPageVectorContent();
        long storage = 64 + (companion is null ? 0 : 64) + (arrayIdentity is null ? 0 : 64);
        budget.Storage(storage);
        sanitizationOffPageVectorContent = (content, companion, arrayIdentity);
        sanitizationOffPageVectorContentStorage = storage;
    }

    private PdfException UnsupportedOffPageVectorContent()
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization("I65-off-page-vector-content-unsupported")
            : new PdfException("UnsupportedFeature", metadataOperation, featureId: "PDF-054");
}

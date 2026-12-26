namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static readonly byte[][] sanitizationHiddenPageVectorPrograms =
    [
        "q /GS0 gs 10 10 20 20 re f Q"u8.ToArray(),
        "q /GS0 gs 10 10 m 30 30 l S Q"u8.ToArray(),
        "q /GS0 gs 10 10 20 20 re B Q"u8.ToArray()
    ];

    private bool AdmitSanitizationHiddenPageVectorContent(int pageIndex, int depth, Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        if (rawContents is not Reference contentReference)
        {
            if (rawContents is Array { Items.Count: > 0 } contentArray)
                foreach (var item in contentArray.Items)
                    if (item is Reference candidate && SanitizationHiddenPageVectorContentMatches(candidate))
                        throw UnsupportedHiddenPageText();
            return false;
        }

        if (!SanitizationHiddenPageVectorContentMatches(contentReference, out var programIndex)) return false;
        string alphaKey = programIndex switch { 0 => "ca", 1 => "CA", _ => "ca+CA" };
        if (sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1 || parent is null
            || parent.Parent is not null || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "ExtGState", out var rawGraphicsStates)
            || rawGraphicsStates is not Dictionary graphicsStates || graphicsStates.Items.Count != 1
            || !TryGet(graphicsStates, "GS0", out var rawGraphicsState)
            || rawGraphicsState is not Reference graphicsStateReference
            || contentReference == pageParent || graphicsStateReference == contentReference || graphicsStateReference == pageParent
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || !SanitizationHiddenPageVectorGraphicsState(graphicsStateReference, alphaKey))
            throw UnsupportedHiddenPageText();

        CaptureSanitizationHiddenPageVectorContent(contentReference, graphicsStateReference);
        return true;
    }

    private async ValueTask<bool> AdmitSanitizationHiddenPageVectorContentAsync(int pageIndex, int depth,
        Frame? parent, Dictionary page)
    {
        if (!sanitizationHiddenContentSelected || !TryGet(page, "Contents", out var rawContents)) return false;
        if (rawContents is not Reference contentReference)
        {
            if (rawContents is Array { Items.Count: > 0 } contentArray)
                foreach (var item in contentArray.Items)
                    if (item is Reference candidate
                        && (await SanitizationHiddenPageVectorContentMatchesAsync(candidate).ConfigureAwait(false)).Matches)
                        throw UnsupportedHiddenPageText();
            return false;
        }

        var match = await SanitizationHiddenPageVectorContentMatchesAsync(contentReference).ConfigureAwait(false);
        if (!match.Matches) return false;
        string alphaKey = match.ProgramIndex switch { 0 => "ca", 1 => "CA", _ => "ca+CA" };
        if (sanitizationMetadataSelected || sanitizationAttachmentsSelected || sanitizationActionsSelected
            || pageIndex != 0 || importSelection is not { Length: 1 } || depth != 1 || parent is null
            || parent.Parent is not null || page.Items.Count != 5
            || !TryGet(page, "Type", out var rawType) || rawType is not Name pageType || !Matches(pageType.Bytes, "Page")
            || !TryGet(page, "Parent", out var rawParent) || rawParent is not Reference pageParent || pageParent != parent.Reference
            || !TryGet(page, "MediaBox", out var rawBox) || rawBox is not Array { Items.Count: 4 } box
            || box.Items[0] is not Number { Integer: 0 } || box.Items[1] is not Number { Integer: 0 }
            || box.Items[2] is not Number { Integer: 200 } || box.Items[3] is not Number { Integer: 100 }
            || !TryGet(page, "Resources", out var rawResources) || rawResources is not Dictionary resources
            || resources.Items.Count != 1 || !TryGet(resources, "ExtGState", out var rawGraphicsStates)
            || rawGraphicsStates is not Dictionary graphicsStates || graphicsStates.Items.Count != 1
            || !TryGet(graphicsStates, "GS0", out var rawGraphicsState)
            || rawGraphicsState is not Reference graphicsStateReference
            || contentReference == pageParent || graphicsStateReference == contentReference || graphicsStateReference == pageParent
            || TryGet(page, "Annots", out _) || TryGet(page, "Group", out _)
            || TryGet(page, "Metadata", out _) || TryGet(page, "PieceInfo", out _)
            || !await SanitizationHiddenPageVectorGraphicsStateAsync(graphicsStateReference, alphaKey).ConfigureAwait(false))
            throw UnsupportedHiddenPageText();

        CaptureSanitizationHiddenPageVectorContent(contentReference, graphicsStateReference);
        return true;
    }

    private bool SanitizationHiddenPageVectorContentMatches(Reference reference)
        => SanitizationHiddenPageVectorContentMatches(reference, out _);

    private bool SanitizationHiddenPageVectorContentMatches(Reference reference, out int programIndex)
    {
        var source = ReadImportObject(reference);
        programIndex = -1;
        if (!SanitizationHiddenPageTextStreamHeader(source.Value) || !source.Stream
            || source.Value is not Dictionary dictionary || dictionary.Items.Count != 1
            || source.Length > 128) return false;
        for (var index = 0; index < sanitizationHiddenPageVectorPrograms.Length; index++)
        {
            budget.Work(1, source.Start);
            var expected = sanitizationHiddenPageVectorPrograms[index];
            if (source.Length != expected.Length || !SanitizationStreamBodyMatches(source.Start, source.Length, expected)) continue;
            programIndex = index;
            return true;
        }
        return false;
    }

    private async ValueTask<(bool Matches, int ProgramIndex)> SanitizationHiddenPageVectorContentMatchesAsync(Reference reference)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (!SanitizationHiddenPageTextStreamHeader(source.Value) || !source.Stream
            || source.Value is not Dictionary dictionary || dictionary.Items.Count != 1
            || source.Length > 128) return (false, -1);
        for (var index = 0; index < sanitizationHiddenPageVectorPrograms.Length; index++)
        {
            budget.Work(1, source.Start);
            var expected = sanitizationHiddenPageVectorPrograms[index];
            if (source.Length != expected.Length || !await SanitizationStreamBodyMatchesAsync(source.Start, source.Length, expected).ConfigureAwait(false)) continue;
            return (true, index);
        }
        return (false, -1);
    }

    private bool SanitizationHiddenPageVectorGraphicsState(Reference reference, string alphaKey)
    {
        var source = ReadImportObject(reference);
        if (source.Stream || source.Value is not Dictionary dictionary
            || dictionary.Items.Count != (alphaKey == "ca+CA" ? 3 : 2)
            || !TryGet(dictionary, "Type", out var rawType) || rawType is not Name type || !Matches(type.Bytes, "ExtGState")) return false;
        return alphaKey switch
        {
            "ca" => TryGet(dictionary, "ca", out var ca) && ca is Number { Value: 0 },
            "CA" => TryGet(dictionary, "CA", out var bigCa) && bigCa is Number { Value: 0 },
            _ => TryGet(dictionary, "ca", out var fill) && fill is Number { Value: 0 }
                && TryGet(dictionary, "CA", out var stroke) && stroke is Number { Value: 0 }
        };
    }

    private async ValueTask<bool> SanitizationHiddenPageVectorGraphicsStateAsync(Reference reference, string alphaKey)
    {
        var source = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (source.Stream || source.Value is not Dictionary dictionary
            || dictionary.Items.Count != (alphaKey == "ca+CA" ? 3 : 2)
            || !TryGet(dictionary, "Type", out var rawType) || rawType is not Name type || !Matches(type.Bytes, "ExtGState")) return false;
        return alphaKey switch
        {
            "ca" => TryGet(dictionary, "ca", out var ca) && ca is Number { Value: 0 },
            "CA" => TryGet(dictionary, "CA", out var bigCa) && bigCa is Number { Value: 0 },
            _ => TryGet(dictionary, "ca", out var fill) && fill is Number { Value: 0 }
                && TryGet(dictionary, "CA", out var stroke) && stroke is Number { Value: 0 }
        };
    }

    private void CaptureSanitizationHiddenPageVectorContent(Reference content, Reference graphicsState)
    {
        if (sanitizationHiddenPageVectorContent is not null) throw UnsupportedHiddenPageText();
        budget.Storage(128);
        sanitizationHiddenPageVectorContent = (content, graphicsState);
    }
}

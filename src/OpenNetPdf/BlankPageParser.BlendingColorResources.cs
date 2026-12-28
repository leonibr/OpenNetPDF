namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private SourceColorSpaceDefinition ReadSourceBlendingColorSpace(Value raw, long origin)
        => AdmitSourceBlendingColorSpace(ReadSourceColorSpace(raw, origin), origin);

    private async ValueTask<SourceColorSpaceDefinition> ReadSourceBlendingColorSpaceAsync(Value raw, long origin)
    {
        budget.Check(origin); budget.Storage(256, origin);
        SourceColorSpaceDefinition? space = null;
        try
        {
            space = await ReadSourceColorSpaceAsync(raw, origin).ConfigureAwait(false);
            return AdmitSourceBlendingColorSpace(space, origin);
        }
        finally { raw = null!; space = null; budget.ReleaseStorage(256); }
    }

    private SourceColorSpaceDefinition AdmitSourceBlendingColorSpace(SourceColorSpaceDefinition space, long origin)
    {
        budget.Work(1, origin);
        if (space.Kind is not (SourceColorSpaceKind.Gray or SourceColorSpaceKind.Rgb or SourceColorSpaceKind.Cmyk
            or SourceColorSpaceKind.CalGray or SourceColorSpaceKind.CalRgb or SourceColorSpaceKind.IccBased))
            throw UnsupportedColor(origin);
        if (space.Kind == SourceColorSpaceKind.IccBased
            && (!space.ProfileFacts.SourceCapability || !space.ProfileFacts.DestinationCapability))
            throw UnsupportedColor(origin);
        // Blending selects this intrinsic descriptor. Lexical device defaults
        // and any device color conversions are not applied to the group CS.
        return space;
    }

    private int SourceBlendingComponents(Value raw, long origin)
        => ReadSourceBlendingColorSpace(raw, origin).Components;

    private async ValueTask<int> SourceBlendingComponentsAsync(Value raw, long origin)
    {
        budget.Check(origin); budget.Storage(256, origin);
        try { return (await ReadSourceBlendingColorSpaceAsync(raw, origin).ConfigureAwait(false)).Components; }
        finally { raw = null!; budget.ReleaseStorage(256); }
    }
}

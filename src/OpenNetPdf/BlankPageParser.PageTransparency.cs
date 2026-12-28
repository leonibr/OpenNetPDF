namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfPageTransparencyGroup ReadPageTransparencyGroup(Value raw, long origin)
    {
        _ = ReadTransparencyGroup(raw, origin, true);
        var dictionary = RequireDictionary(ResolveTextValue(raw));
        bool? isolated = TryGet(dictionary, "I", out var i) ? TransparencyBoolean(ResolveTextValue(i), origin) : null;
        bool? knockout = TryGet(dictionary, "K", out var k) ? TransparencyBoolean(ResolveTextValue(k), origin) : null;
        PdfBlendingColorSpace? space = null;
        int? components = null; string? model = null;
        if (TryGet(dictionary, "CS", out var cs))
        {
            var color = ReadSourceBlendingColorSpace(cs, origin);
            components = color.Components; model = color.Kind.ToString();
            space = color.Kind == SourceColorSpaceKind.Gray ? PdfBlendingColorSpace.DeviceGray
                : color.Kind == SourceColorSpaceKind.Rgb ? PdfBlendingColorSpace.DeviceRgb
                : color.Kind == SourceColorSpaceKind.Cmyk ? PdfBlendingColorSpace.DeviceCmyk : null;
        }
        budget.Check(); budget.Storage(128, origin); budget.Work(1, origin);
        return new(isolated, knockout, space, components, model);
    }

    private async ValueTask<PdfPageTransparencyGroup> ReadPageTransparencyGroupAsync(Value raw, long origin)
    {
        budget.Check(); budget.Storage(1024, origin);
        Dictionary? dictionary = null;
        try
        {
            _ = await ReadTransparencyGroupAsync(raw, origin, true).ConfigureAwait(false);
            dictionary = RequireDictionary(await ResolveAsyncResourceValue(raw).ConfigureAwait(false));
            bool? isolated = TryGet(dictionary, "I", out var i) ? TransparencyBoolean(await ResolveAsyncResourceValue(i).ConfigureAwait(false), origin) : null;
            bool? knockout = TryGet(dictionary, "K", out var k) ? TransparencyBoolean(await ResolveAsyncResourceValue(k).ConfigureAwait(false), origin) : null;
            PdfBlendingColorSpace? space = null;
            int? components = null; string? model = null;
            if (TryGet(dictionary, "CS", out var cs))
            {
                var color = await ReadSourceBlendingColorSpaceAsync(cs, origin).ConfigureAwait(false);
                components = color.Components; model = color.Kind.ToString();
                space = color.Kind == SourceColorSpaceKind.Gray ? PdfBlendingColorSpace.DeviceGray
                    : color.Kind == SourceColorSpaceKind.Rgb ? PdfBlendingColorSpace.DeviceRgb
                    : color.Kind == SourceColorSpaceKind.Cmyk ? PdfBlendingColorSpace.DeviceCmyk : null;
            }
            budget.Check(); budget.Storage(128, origin); budget.Work(1, origin);
            return new(isolated, knockout, space, components, model);
        }
        finally { raw = null!; dictionary = null; budget.ReleaseStorage(1024); }
    }
}

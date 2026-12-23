namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void PreflightTransparencyResources(SavedFont[]? fonts, SavedImage[]? images, int firstCopied,
        CopiedEmitFrame[]? copiedFrames, PdfContentCompression compression, Action<long> charge, string operation)
    {
        bool pageResources = false;
        for (var page = 0; page < pageCount; page++)
        {
            var current = pages[page];
            var requiresResources = current.UsesTransparency || current.UsesOptionalContent
                || HasOptionalInventoryAnchors(current, false) || current.DefaultColors is not null
                || current.Copied is not null;
            if (!requiresResources) continue;
            charge(1);
            pageResources = true;
        }
        bool transparencyResources = transparencyStates is not null || softMasks is not null
            || transparencyGroups is not null;
        if (!transparencyResources && !pageResources)
        {
            PreflightPatternObjects(fonts, images, compression, charge, operation);
            return;
        }

        const long storage = 2048;
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage;
        try
        {
            Span<char> buffer = stackalloc char[1024];
            for (var state = transparencyStates; state is not null; state = state.Next)
            { charge(1); if (state.Used) charge(FormatTransparencyState(state, buffer)); }
            for (var mask = softMasks; mask is not null; mask = mask.Next)
            { charge(1); if (mask.Used) charge(FormatMaskDefinition(mask, buffer)); }
            for (var group = transparencyGroups; group is not null; group = group.Next)
            {
                charge(1); if (!group.Used) continue;
                long total = FormatGroupHeader(group, buffer, compression); charge(total);
                EmitTransparencyResources(group, fonts, images, Count, charge);
                total = checked(total + " >>\nstream\n".Length + EncryptedStreamLength(group.Content?.Bytes ?? 0) + "\nendstream\nendobj\n".Length);
                group.ObjectBytes = total;
                if (compression == PdfContentCompression.None)
                {
                    var rawBytes = group.Content?.Bytes ?? 0; charge(1);
                    RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, rawBytes, "MaxLifetimeContentBytes", operation);
                    lifetimeContentBytes += rawBytes;
                }
                void Count(ReadOnlySpan<char> fragment) { charge(fragment.Length); total = checked(total + fragment.Length); }
            }
            PreflightPatternObjects(fonts, images, compression, charge, operation);
            for (var page = 0; page < pageCount; page++)
            {
                if (!pages[page].UsesTransparency && !pages[page].UsesOptionalContent && !HasOptionalInventoryAnchors(pages[page], false) && pages[page].DefaultColors is null && pages[page].Copied is null) continue;
                var objectBase = pages[page].Copied is { } copied ? CopiedObjectBase(copied.Batch, firstCopied, charge) : 0;
                EmitTransparencyResources(pages[page], fonts, images, CountPage, charge, objectBase, copiedFrames);
            }
            void CountPage(ReadOnlySpan<char> fragment) => charge(fragment.Length);
        }
        finally { liveStorage -= storage; }
    }
}

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Ordinary extraction/import opts in here. Appearance admission also reuses
    // validated fonts in an exact lexical scope, subject to the exclusions below.
    internal bool ReuseUnicodeFontMetadata { get; init; }
    private UnicodeFontMetadataEntry? unicodeFontMetadata;

    private sealed class UnicodeFontMetadataEntry(Dictionary font, Dictionary scope,
        int codeBytes, UnicodeCidFont? metadata, UnicodeFontMetadataEntry? next)
    {
        internal Dictionary? Font = font, Scope = scope;
        internal readonly int CodeBytes = codeBytes;
        internal UnicodeCidFont? Metadata = metadata;
        internal TextFont? Complete;
        internal UnicodeFontMetadataEntry? Next = next;
    }

    private bool CanReuseUnicodeFontMetadata(Dictionary? scope)
        => (ReuseUnicodeFontMetadata || formAppearanceContext is not null || annotationGeometryObserver is not null)
            && scope is not null && renderingBudget is null
            && assetPage < 0 && redactionOperation is null && budget.Security is null
            && !budget.SanitizationSource && !budget.SanitizationActions && !budget.SanitizationMetadata
            && !sanitizationMetadataSelected && !sanitizationAttachmentsSelected
            && !sanitizationActionsSelected && !sanitizationHiddenContentSelected;

    // This probe never acquires an object or inspects a stream. Match the normal
    // resolver's effective entry/generation checks before borrowing its dictionary.
    private Dictionary? FindResolvedAsyncFontDictionary(Value value)
    {
        budget.Work(1);
        if (value is Dictionary direct) return direct;
        if (value is not Reference reference) return null;
        budget.Work(2);
        if (!TryAsyncEntry(reference.Object, out var entry) || entry.Generation != reference.Generation)
            return null;
        if (entry.Kind != EntryKind.Ordinary) return null;
        return resolved.TryGetValue(reference.Object, out var cached) ? cached as Dictionary : null;
    }

    private Dictionary? FindResolvedAsyncTextFont(Name name, Dictionary? scope)
    {
        if (!CanReuseUnicodeFontMetadata(scope)) return null;
        budget.Check();
        if (!TryGet(scope!, "Font", out var value)
            || FindResolvedAsyncFontDictionary(value) is not { } fonts) return null;
        budget.Work(1);
        if (!fonts.Items.TryGetValue(name.Bytes, out var identity)
            || FindResolvedAsyncFontDictionary(identity) is not { } selected) return null;
        RecordAssetFontSelection(selected, identity);
        RecordRedactionFontSelection(selected, identity, name.Bytes);
        return selected;
    }

    private TextFont? FindCompleteUnicodeTextFont(Dictionary font, Dictionary? scope)
    {
        if (!CanReuseUnicodeFontMetadata(scope)) return null;
        budget.Check();
        for (var entry = unicodeFontMetadata; entry is not null; entry = entry.Next)
        {
            budget.Work(1);
            if (!ReferenceEquals(entry.Font, font) || !ReferenceEquals(entry.Scope, scope)
                || entry.Complete is not { } complete) continue;
            if (entry.CodeBytes == 1)
            {
                // A fully validated basic CFF font is immutable in this exact
                // lexical scope. Each Tf use still pays its map admission caps.
                int count = complete.Map.Count; long units = 0;
                foreach (var item in complete.Map) { budget.Work(1); units += item.Value.Length / 2; }
                if (count > extractionLimits.MaxCMapEntries - mappingEntries) throw budget.Limit("MaxCMapEntries");
                if (units > extractionLimits.MaxCMapCodeUnits - mappingCodeUnits) throw budget.Limit("MaxCMapCodeUnits");
                mappingEntries += count; mappingCodeUnits += units;
                return complete;
            }
            // Tf stays lazy. First Show after each selection pays the existing
            // per-use map admissions even when all font metadata is already owned.
            if (!ReferenceEquals(complete.Unicode, entry.Metadata)
                || !TryGet(font, "ToUnicode", out var value) || value is not Reference reference) return null;
            return FindUnicodeTextMap(reference, complete.CodeBytes, font, scope, complete.Map) is not null ? complete : null;
        }
        return null;
    }

    private void CacheCompleteUnicodeTextFont(Dictionary font, Dictionary? scope, TextFont complete)
    {
        if (!CanReuseUnicodeFontMetadata(scope)) return;
        bool basicCff = complete.CodeBytes == 1 && TryGet(font, "Subtype", out var subtype)
            && subtype is Name name && Matches(name.Bytes, "Type1");
        if (complete.Unicode is null && !basicCff) return;
        budget.Check();
        for (var entry = unicodeFontMetadata; entry is not null; entry = entry.Next)
        {
            budget.Work(1);
            if (!ReferenceEquals(entry.Font, font) || !ReferenceEquals(entry.Scope, scope)
                || entry.CodeBytes != complete.CodeBytes || !ReferenceEquals(entry.Metadata, complete.Unicode)) continue;
            entry.Complete ??= complete;
            return;
        }
        if (basicCff)
        {
            budget.Storage(96);
            unicodeFontMetadata = new(font, scope!, complete.CodeBytes, null, unicodeFontMetadata) { Complete = complete };
        }
    }

    private async ValueTask<UnicodeCidFont?> ReadReusableUnicodeCidFont(Dictionary font,
        Dictionary descendant, Dictionary descriptor, SortedDictionary<int, double> widths,
        double defaultWidth, SortedDictionary<int, byte[]> unicode, bool asynchronous,
        Dictionary? scope, int codeBytes)
    {
        UnicodeCidFont? admitted = null;
        try
        {
            var reuse = CanReuseUnicodeFontMetadata(scope);
            if (reuse)
            {
                budget.Check();
                for (var entry = unicodeFontMetadata; entry is not null; entry = entry.Next)
                {
                    budget.Work(1);
                    if (ReferenceEquals(entry.Font, font) && ReferenceEquals(entry.Scope, scope)
                        && entry.CodeBytes == codeBytes)
                        return entry.Metadata;
                }
            }

            // Await completion includes the core reader's temporary-program and
            // validator cleanup. Failed, pending and implicit-Identity loads never enter.
            admitted = await ReadUnicodeCidFontCore(font, descendant, descriptor,
                widths, defaultWidth, unicode, asynchronous).ConfigureAwait(false);
            if (reuse && admitted is not null)
            {
                budget.Check();
                budget.Storage(96);
                unicodeFontMetadata = new(font, scope!, codeBytes, admitted, unicodeFontMetadata);
            }
            return admitted;
        }
        finally
        {
            admitted = null;
            font = descendant = descriptor = null!;
            scope = null; widths = null!; unicode = null!;
        }
    }

    private void ClearUnicodeFontMetadata()
    {
        ClearValidatedReadCffFonts();
        while (unicodeFontMetadata is { } entry)
        {
            unicodeFontMetadata = entry.Next;
            entry.Next = null;
            entry.Font = entry.Scope = null;
            entry.Complete = null;
            entry.Metadata = null;
        }
        // Terminal storage restoration owns all retained entry/map charges.
    }
}

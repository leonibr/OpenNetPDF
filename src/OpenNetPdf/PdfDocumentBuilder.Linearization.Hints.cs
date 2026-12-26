using System.Security.Cryptography;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // All locations below are conceptual offsets with the WHOLE primary hint
    // object omitted, as required by Annex F.4. Object lengths include syntax.
    private readonly record struct LinearizationSharedUse(int Identifier, byte Numerator);
    private readonly record struct LinearizationPageHint(uint Objects, uint Offset, uint Length,
        uint ContentOffset, uint ContentLength, LinearizationSharedUse[] Shared);
    private readonly record struct LinearizationGroupHint(uint FirstObject, uint Offset, uint Objects, uint Length);

    private sealed class LinearizationHintData(PdfLinearizationBudget budget, byte[] bytes,
        long sharedOffset, long? infoOffset, LinearizationCatalogOffsets catalogOffsets, long storage) : IDisposable
    {
        internal readonly byte[] Bytes = bytes;
        internal readonly long SharedOffset = sharedOffset;
        internal readonly long? InfoOffset = infoOffset;
        internal readonly LinearizationCatalogOffsets CatalogOffsets = catalogOffsets;
        private long held = storage;
        public void Dispose()
        {
            if (held == 0) return;
            CryptographicOperations.ZeroMemory(Bytes); budget.Release(held); held = 0;
        }
    }

    private static LinearizationHintData BuildLinearizationHints(PdfLinearizationBudget budget,
        LinearizationPageHint[] pages, LinearizationGroupHint[] groups, int firstPageGroups,
        LinearizationGroupHint? info, LinearizationCatalogPlan catalog)
    {
        if (pages.Length == 0 || pages.Length > budget.Settings.Pages)
            throw budget.Limit("MaxLinearizationPages");
        if (firstPageGroups <= 0 || firstPageGroups > groups.Length)
            throw budget.Unsupported("I54-layout-profile");
        if (groups.Length > budget.Settings.Objects) throw budget.Limit("MaxLinearizationObjects");
        long references = 0;
        for (int page = 0; page < pages.Length; page++)
        {
            budget.Work(1);
            var row = pages[page];
            if (row.Objects == 0 || row.ContentLength == 0 || row.ContentOffset > row.Length
                || row.ContentLength > row.Length - row.ContentOffset || page == 0 && row.Shared.Length != 0)
                throw budget.Unsupported("I54-layout-profile");
            if (row.Shared.LongLength > budget.Settings.SharedReferences - references)
                throw budget.Limit("MaxLinearizationSharedReferences");
            references += row.Shared.Length;
            foreach (var use in row.Shared)
            {
                budget.Work(1);
                if ((uint)use.Identifier >= groups.Length || use.Numerator > 2)
                    throw budget.Unsupported("I54-layout-profile");
            }
        }
        foreach (var group in groups)
        {
            budget.Work(1);
            if (group.Objects == 0 || group.Length == 0) throw budget.Unsupported("I54-layout-profile");
        }
        for (int family = 0; family < catalog.Count; family++)
        {
            budget.Work(1); var value = catalog.Families[family];
            if (value.Key is not ("V" or "C" or "B")) continue;
            if (value.Shared.LongLength > budget.Settings.SharedReferences - references)
                throw budget.Limit("MaxLinearizationSharedReferences");
            references += value.Shared.Length;
            foreach (int reference in value.Shared)
            { budget.Work(1); if ((uint)reference >= groups.Length) throw budget.Unsupported("I54-catalog-hint-profile"); }
        }
        var counter = new LinearizationHintBits(budget, Span<byte>.Empty, counting: true);
        WriteLinearizationHints(ref counter, pages, groups, firstPageGroups, info, catalog, out var shared, out var infoOffset, out var catalogOffsets);
        long length = counter.Bytes;
        if (length > Array.MaxLength) throw budget.Limit("MaxLinearizationHintBytes");
        long storage = checked(192 + length); budget.Reserve(storage, wipe: true);
        byte[]? bytes = null;
        try
        {
            bytes = new byte[(int)length];
            var output = new LinearizationHintBits(budget, bytes, counting: false);
            WriteLinearizationHints(ref output, pages, groups, firstPageGroups, info, catalog, out var writtenShared, out var writtenInfo, out var writtenCatalog);
            if (output.Bytes != length || writtenShared != shared || writtenInfo != infoOffset || writtenCatalog != catalogOffsets)
                throw new InvalidOperationException("Linearization hint count mismatch.");
            return new LinearizationHintData(budget, bytes, shared, infoOffset, catalogOffsets, storage);
        }
        catch
        {
            if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
            budget.Release(storage); throw;
        }
    }

    private static int LinearizationBits(uint value)
    {
        int bits = 0;
        while (value != 0) { bits++; value >>= 1; }
        return bits;
    }

    private static void WriteLinearizationHints(ref LinearizationHintBits bits,
        LinearizationPageHint[] pages, LinearizationGroupHint[] groups, int firstPageGroups,
        LinearizationGroupHint? info, LinearizationCatalogPlan catalog, out long sharedOffset, out long? infoOffset,
        out LinearizationCatalogOffsets catalogOffsets)
    {
        uint minObjects = uint.MaxValue, maxObjects = 0, minLength = uint.MaxValue, maxLength = 0,
            minContentOffset = uint.MaxValue, maxContentOffset = 0, minContentLength = uint.MaxValue,
            maxContentLength = 0, maxReferences = 0, maxIdentifier = 0, maxNumerator = 0;
        foreach (var page in pages)
        {
            bits.Work(1);
            minObjects = Math.Min(minObjects, page.Objects); maxObjects = Math.Max(maxObjects, page.Objects);
            minLength = Math.Min(minLength, page.Length); maxLength = Math.Max(maxLength, page.Length);
            minContentOffset = Math.Min(minContentOffset, page.ContentOffset); maxContentOffset = Math.Max(maxContentOffset, page.ContentOffset);
            minContentLength = Math.Min(minContentLength, page.ContentLength); maxContentLength = Math.Max(maxContentLength, page.ContentLength);
            maxReferences = Math.Max(maxReferences, (uint)page.Shared.Length);
            foreach (var use in page.Shared)
            {
                bits.Work(1); maxIdentifier = Math.Max(maxIdentifier, (uint)use.Identifier);
                maxNumerator = Math.Max(maxNumerator, use.Numerator);
            }
        }
        for (int family = 0; family < catalog.Count; family++)
        {
            bits.Work(1); var value = catalog.Families[family];
            if (value.Key is not ("V" or "C" or "B")) continue;
            foreach (int identifier in value.Shared) { bits.Work(1); maxIdentifier = Math.Max(maxIdentifier, (uint)identifier); }
        }
        int objectBits = LinearizationBits(maxObjects - minObjects), lengthBits = LinearizationBits(maxLength - minLength),
            contentOffsetBits = LinearizationBits(maxContentOffset - minContentOffset),
            contentLengthBits = LinearizationBits(maxContentLength - minContentLength),
            referenceBits = LinearizationBits(maxReferences), identifierBits = LinearizationBits(maxIdentifier),
            numeratorBits = LinearizationBits(maxNumerator);
        bits.Put(minObjects, 32); bits.Put(pages[0].Offset, 32); bits.Put((uint)objectBits, 16);
        bits.Put(minLength, 32); bits.Put((uint)lengthBits, 16);
        bits.Put(minContentOffset, 32); bits.Put((uint)contentOffsetBits, 16);
        bits.Put(minContentLength, 32); bits.Put((uint)contentLengthBits, 16);
        bits.Put((uint)referenceBits, 16); bits.Put((uint)identifierBits, 16);
        bits.Put((uint)numeratorBits, 16); bits.Put(1, 16); // Coarse actual content/auxiliary dependency scheduling.
        foreach (var page in pages) bits.Put(page.Objects - minObjects, objectBits);
        foreach (var page in pages) bits.Put(page.Length - minLength, lengthBits);
        foreach (var page in pages) bits.Put((uint)page.Shared.Length, referenceBits);
        foreach (var page in pages) foreach (var use in page.Shared) bits.Put((uint)use.Identifier, identifierBits);
        foreach (var page in pages) foreach (var use in page.Shared) bits.Put(use.Numerator, numeratorBits);
        foreach (var page in pages) bits.Put(page.ContentOffset - minContentOffset, contentOffsetBits);
        foreach (var page in pages) bits.Put(page.ContentLength - minContentLength, contentLengthBits);
        bits.Align(); sharedOffset = bits.Bytes;
        uint leastGroupLength = uint.MaxValue, greatestGroupLength = 0, greatestGroupObjects = 0;
        foreach (var group in groups)
        {
            bits.Work(1); leastGroupLength = Math.Min(leastGroupLength, group.Length);
            greatestGroupLength = Math.Max(greatestGroupLength, group.Length);
            greatestGroupObjects = Math.Max(greatestGroupObjects, group.Objects);
        }
        int groupLengthBits = LinearizationBits(greatestGroupLength - leastGroupLength), groupObjectBits = LinearizationBits(greatestGroupObjects);
        bits.Put(firstPageGroups < groups.Length ? groups[firstPageGroups].FirstObject : 0, 32);
        bits.Put(firstPageGroups < groups.Length ? groups[firstPageGroups].Offset : 0, 32);
        bits.Put((uint)firstPageGroups, 32); bits.Put((uint)groups.Length, 32);
        bits.Put((uint)groupObjectBits, 16); bits.Put(leastGroupLength, 32); bits.Put((uint)groupLengthBits, 16);
        // The two sequences are independently field-major (F.4.2), not interleaved records.
        WriteGroups(ref bits, groups.AsSpan(0, firstPageGroups), groupLengthBits, groupObjectBits, leastGroupLength);
        WriteGroups(ref bits, groups.AsSpan(firstPageGroups), groupLengthBits, groupObjectBits, leastGroupLength);
        bits.Align(); infoOffset = info is null ? null : bits.Bytes;
        if (info is { } information)
        {
            WriteLinearizationGenericHint(ref bits, information); bits.Align();
        }
        catalogOffsets = WriteLinearizationCatalogHints(ref bits, catalog, identifierBits);
    }

    private static void WriteGroups(ref LinearizationHintBits bits, ReadOnlySpan<LinearizationGroupHint> groups,
        int lengthBits, int objectBits, uint leastLength)
    {
        foreach (var group in groups) bits.Put(group.Length - leastLength, lengthBits);
        foreach (var group in groups) bits.Put(0, 1); // No optional MD5 signatures.
        foreach (var group in groups) bits.Put(group.Objects - 1, objectBits);
    }

    private ref struct LinearizationHintBits
    {
        private readonly PdfLinearizationBudget budget;
        private readonly Span<byte> output;
        private readonly bool counting;
        private long position;
        internal LinearizationHintBits(PdfLinearizationBudget budget, Span<byte> output, bool counting)
        { this.budget = budget; this.output = output; this.counting = counting; position = 0; }
        internal readonly long Bytes => position / 8 + (position % 8 == 0 ? 0 : 1);
        internal void Work(long amount) => budget.Work(amount);
        internal void Put(uint value, int width)
        {
            if ((uint)width > 32 || width == 0 && value != 0 || width < 32 && width != 0 && value >> width != 0)
                throw budget.Unsupported("I54-offset-profile");
            if (position > long.MaxValue - width) throw budget.Limit("MaxLinearizationHintBytes");
            long end = position + width;
            if (end / 8 + (end % 8 == 0 ? 0 : 1) > budget.Settings.HintBytes)
                throw budget.Limit("MaxLinearizationHintBytes");
            budget.Work(width + 1L);
            if (!counting)
                for (int bit = width - 1; bit >= 0; bit--)
                {
                    if (((value >> bit) & 1) != 0) output[checked((int)(position / 8))] |= (byte)(1 << (7 - (int)(position % 8)));
                    position++;
                }
            else position = end;
        }
        internal void Align()
        {
            int pad = (int)((8 - position % 8) % 8);
            Put(0, pad);
        }
    }
}
